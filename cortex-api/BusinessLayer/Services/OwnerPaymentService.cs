using System.Text.Json;
using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Every payment from a user to an owner goes through CorHub's Razorpay
/// (26 Nov 2026): room booking advances, service booking advances and
/// education registration fees. CorHub holds the money and the Super Admin
/// pays each owner from the Pay owners list — or refunds the user when the
/// booking falls through.
///
/// The price always comes from the booking or application on the server; the
/// browser only says which one it is paying for. A booking or fee is marked
/// paid only after the Razorpay signature has been checked here (or the
/// signed webhook has said so).
/// </summary>
public sealed class OwnerPaymentService(
    EstateHubContext db,
    RazorpayGateway gateway,
    IRoomBookingService rooms,
    IServiceBookingService services,
    EducationApplicationService applications,
    ILogger<OwnerPaymentService> log)
{
    public const string Room = "room";
    public const string ServiceAdvance = "service-advance";
    public const string EducationFee = "education-fee";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /* ------------------------------- the user ------------------------------- */

    public async Task<Result<PaymentOrderDto>> StartAsync(
        Guid accountId, StartOwnerPaymentRequest req, CancellationToken ct)
    {
        if (!gateway.Configured)
        {
            return Result<PaymentOrderDto>.Invalid("Online payments are not switched on yet. Ask CorHub to set them up.");
        }

        var kind = (req.Kind ?? "").Trim().ToLowerInvariant();
        Result<OwnerChargeQuote> quote = kind switch
        {
            Room when req.Room is not null => await rooms.QuoteAsync(accountId, req.Room, ct),
            ServiceAdvance when req.RefId is { } b => await services.AdvanceQuoteAsync(accountId, b, ct),
            EducationFee when req.RefId is { } a => await applications.FeeQuoteAsync(accountId, a, ct),
            _ => Result<OwnerChargeQuote>.Invalid("Say what is being paid for."),
        };
        if (!quote.Ok || quote.Value is null)
        {
            return Result<PaymentOrderDto>.Invalid(quote.Error ?? "That cannot be paid right now.");
        }

        var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accountId, ct);
        if (account is null)
        {
            return Result<PaymentOrderDto>.NotFound("That account no longer exists.");
        }

        var q = quote.Value;
        var row = new OwnerPayment
        {
            Kind = kind,
            RefId = kind == Room ? null : req.RefId,
            Payload = kind == Room ? JsonSerializer.Serialize(req.Room, Json) : null,
            BusinessId = q.BusinessId,
            AccountId = accountId,
            Title = q.Title.Length > 200 ? q.Title[..200] : q.Title,
            Amount = q.Amount,
            Currency = CurrencyRules.Base,
        };
        db.OwnerPayments.Add(row);
        await db.SaveChangesAsync(ct);

        var paise = CurrencyRules.MinorUnits(q.Amount, CurrencyRules.Base);
        var (orderId, error) = await gateway.CreateOrderAsync(paise, CurrencyRules.Base, row.Id.ToString(),
            new Dictionary<string, string>
            {
                ["kind"] = kind,
                ["ownerPaymentId"] = row.Id.ToString(),
                ["businessId"] = q.BusinessId.ToString(),
            }, ct);

        if (orderId is null)
        {
            row.Status = SubscriptionPaymentStatus.Failed;
            row.FailureReason = error;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Result<PaymentOrderDto>.Invalid(error ?? "That payment could not be started.");
        }

        row.OrderId = orderId;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return Result<PaymentOrderDto>.Success(new PaymentOrderDto(
            row.Id, orderId, gateway.KeyId, paise, CurrencyRules.Base,
            row.Title, CurrencyRules.Money(q.Amount, CurrencyRules.Base),
            account.FullName, account.Email, account.Phone));
    }

    public async Task<Result<OwnerPaymentResultDto>> ConfirmAsync(
        Guid accountId, VerifyPaymentRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.RazorpayOrderId)
            || string.IsNullOrWhiteSpace(req.RazorpayPaymentId)
            || string.IsNullOrWhiteSpace(req.RazorpaySignature))
        {
            return Result<OwnerPaymentResultDto>.Invalid("That payment was not complete.");
        }

        var row = await db.OwnerPayments.FirstOrDefaultAsync(p => p.OrderId == req.RazorpayOrderId, ct);
        if (row is null)
        {
            return Result<OwnerPaymentResultDto>.NotFound("We have no record of that payment.");
        }
        if (row.AccountId != accountId)
        {
            return Result<OwnerPaymentResultDto>.Forbidden("That payment is not yours.");
        }

        if (row.Status != SubscriptionPaymentStatus.Paid
            && !gateway.Verify(req.RazorpayOrderId, req.RazorpayPaymentId, req.RazorpaySignature))
        {
            row.Status = SubscriptionPaymentStatus.Failed;
            row.FailureReason = "Signature did not match.";
            row.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            log.LogWarning("Bad owner-payment signature for order {Order}", req.RazorpayOrderId);
            return Result<OwnerPaymentResultDto>.Invalid(
                "That payment could not be verified, so nothing has been changed. "
                + "If money has left your account, contact CorHub and we will sort it out.");
        }

        row.Signature = req.RazorpaySignature;
        return await ApplyAsync(row, req.RazorpayPaymentId, ct);
    }

    /// <summary>The signed webhook's path in: Razorpay says an order was paid. Null when it is not one of ours.</summary>
    public async Task<string?> ApplyFromWebhookAsync(string orderId, string? paymentRef, CancellationToken ct)
    {
        var row = await db.OwnerPayments.FirstOrDefaultAsync(p => p.OrderId == orderId, ct);
        if (row is null)
        {
            return null;
        }
        if (row.Status == SubscriptionPaymentStatus.Paid)
        {
            return "Already applied.";
        }
        var result = await ApplyAsync(row, paymentRef ?? "", ct);
        return result.Ok ? $"Applied owner payment {row.Id}." : result.Error;
    }

    /// <summary>
    /// Marks it paid and books / settles what it was for. Safe to run twice:
    /// the checkout and the webhook usually both arrive.
    /// </summary>
    private async Task<Result<OwnerPaymentResultDto>> ApplyAsync(OwnerPayment row, string paymentRef, CancellationToken ct)
    {
        var first = row.Status != SubscriptionPaymentStatus.Paid;
        if (first)
        {
            row.Status = SubscriptionPaymentStatus.Paid;
            row.PaymentRef = paymentRef;
            row.PaidAt = DateTimeOffset.UtcNow;
            row.FailureReason = null;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }

        object? result = null;
        string message;
        switch (row.Kind)
        {
            case Room:
            {
                if (row.RefId is { } existing)
                {
                    message = "Paid. Your bed is booked — the owner will confirm.";
                    result = (await rooms.MineAsync(row.AccountId, ct)).FirstOrDefault(b => b.Id == existing);
                    break;
                }
                var req = JsonSerializer.Deserialize<CreateRoomBookingRequest>(row.Payload ?? "null", Json);
                var booked = req is null
                    ? Result<RoomBookingDto>.Invalid("The booking details were lost.")
                    : await rooms.CreatePaidAsync(row.AccountId, req, row.PaymentRef ?? paymentRef, ct);
                if (booked.Ok && booked.Value is not null)
                {
                    row.RefId = booked.Value.Id;
                    result = booked.Value;
                    message = "Paid. Your bed is booked — the owner will confirm.";
                }
                else
                {
                    // Money taken but the bed went to somebody else meanwhile:
                    // held for the Super Admin to refund.
                    row.Problem = Cap("Paid, but the booking could not be made: " + (booked.Error ?? "unknown reason"), 300);
                    message = "Your payment went through, but that bed was taken meanwhile. CorHub will refund you in full.";
                }
                break;
            }
            case ServiceAdvance:
            {
                var paid = await services.MarkAdvancePaidOnlineAsync(row.AccountId, row.RefId!.Value, row.PaymentRef ?? paymentRef, ct);
                result = paid.Value;
                message = paid.Ok ? "Advance paid. The provider has been told." : paid.Error ?? "The advance could not be recorded.";
                if (!paid.Ok)
                {
                    row.Problem = Cap("Paid, but could not be recorded on the booking: " + paid.Error, 300);
                }
                break;
            }
            case EducationFee:
            {
                var paid = await applications.MarkFeePaidOnlineAsync(row.AccountId, row.RefId!.Value, row.PaymentRef ?? paymentRef, ct);
                result = paid.Value;
                message = paid.Ok ? "Registration fee paid. The institute will confirm your admission." : paid.Error ?? "The fee could not be recorded.";
                if (!paid.Ok)
                {
                    row.Problem = Cap("Paid, but could not be recorded on the application: " + paid.Error, 300);
                }
                break;
            }
            default:
                message = "Paid.";
                break;
        }

        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Result<OwnerPaymentResultDto>.Success(new OwnerPaymentResultDto(row.Id, row.Kind, row.RefId, message, result));
    }

    /* ---------------------------- the Super Admin ---------------------------- */

    /// <summary>Every paid payment to an owner, grouped by owner, with where to send the money.</summary>
    public async Task<IReadOnlyList<OwnerPayoutGroupDto>> PayoutsAsync(Guid? businessId, CancellationToken ct)
    {
        var paid = await db.OwnerPayments.AsNoTracking()
            .Where(p => p.Status == SubscriptionPaymentStatus.Paid && (businessId == null || p.BusinessId == businessId))
            .OrderByDescending(p => p.PaidAt)
            .ToListAsync(ct);
        if (paid.Count == 0)
        {
            return [];
        }

        var refunds = await RefundDueAsync(paid, ct);
        var bizIds = paid.Select(p => p.BusinessId).Distinct().ToList();
        var businesses = await db.Businesses.AsNoTracking()
            .Where(b => bizIds.Contains(b.Id))
            .Select(b => new { b.Id, b.TradeName, b.Phone })
            .ToListAsync(ct);
        var payerIds = paid.Select(p => p.AccountId).Distinct().ToList();
        var payers = await db.Accounts.AsNoTracking()
            .Where(a => payerIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.FullName, ct);

        var groups = new List<OwnerPayoutGroupDto>();
        foreach (var g in paid.GroupBy(p => p.BusinessId))
        {
            var biz = businesses.FirstOrDefault(b => b.Id == g.Key);
            var rows = g.Select(p =>
            {
                var state = p.Payout is "sent" or "refunded" ? p.Payout : refunds.Contains(p.Id) ? "refund-due" : "owed";
                return new OwnerPayoutDto(
                    p.Id, p.Kind, p.Title, payers.GetValueOrDefault(p.AccountId) ?? "Removed account",
                    p.Amount, p.PaidAt, p.PaymentRef, state, p.PayoutRef, p.PayoutAt, p.Problem);
            }).ToList();

            groups.Add(new OwnerPayoutGroupDto(
                g.Key,
                biz?.TradeName ?? "Removed business",
                biz?.Phone,
                await rooms.PayoutAsync(g.Key, ct),
                rows.Where(r => r.Payout == "owed").Sum(r => r.Amount),
                rows.Where(r => r.Payout == "refund-due").Sum(r => r.Amount),
                rows.Where(r => r.Payout == "sent").Sum(r => r.Amount),
                rows));
        }

        return groups
            .OrderByDescending(x => x.Owed + x.RefundDue)
            .ThenBy(x => x.BusinessName)
            .ToList();
    }

    /// <summary>The Super Admin has sent these to the owner; the reference is the UPI / bank transfer's.</summary>
    public async Task<Result<int>> MarkSentAsync(MarkPayoutSentRequest req, Guid adminId, CancellationToken ct)
    {
        var reference = (req.Reference ?? "").Trim();
        if (reference.Length < 4)
        {
            return Result<int>.Invalid("Enter the UPI transaction ID or bank UTR of the money you sent the owner.");
        }
        var ids = req.PaymentIds ?? [];
        var rows = await db.OwnerPayments
            .Where(p => ids.Contains(p.Id) && p.Status == SubscriptionPaymentStatus.Paid && p.Payout == "owed")
            .ToListAsync(ct);

        var refunds = await RefundDueAsync(rows, ct);
        if (rows.Any(r => refunds.Contains(r.Id)))
        {
            return Result<int>.Invalid("One of these has to be refunded to the user instead — its booking was cancelled.");
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var r in rows)
        {
            r.Payout = "sent";
            r.PayoutRef = reference.Length > 100 ? reference[..100] : reference;
            r.PayoutAt = now;
            r.PayoutBy = adminId;
            r.UpdatedAt = now;
        }
        await db.SaveChangesAsync(ct);
        return Result<int>.Success(rows.Count);
    }

    /// <summary>Refunds the user in full through Razorpay.</summary>
    public async Task<Result<string>> RefundAsync(Guid paymentId, Guid adminId, CancellationToken ct)
    {
        var row = await db.OwnerPayments.FirstOrDefaultAsync(p => p.Id == paymentId, ct);
        if (row is null || row.Status != SubscriptionPaymentStatus.Paid)
        {
            return Result<string>.NotFound("That payment no longer exists.");
        }
        if (row.Payout != "owed")
        {
            return Result<string>.Invalid(row.Payout == "sent"
                ? "This money has already been sent to the owner, so it cannot be refunded from here."
                : "This payment has already been refunded.");
        }
        if (string.IsNullOrWhiteSpace(row.PaymentRef))
        {
            return Result<string>.Invalid("This payment has no Razorpay payment id to refund.");
        }

        var (refundId, error) = await gateway.RefundAsync(row.PaymentRef, ct);
        if (refundId is null)
        {
            return Result<string>.Invalid(error ?? "The refund did not go through.");
        }

        row.Payout = "refunded";
        row.PayoutRef = refundId;
        row.PayoutAt = DateTimeOffset.UtcNow;
        row.PayoutBy = adminId;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Result<string>.Success($"Refunded ₹{row.Amount:N0} to the user (Razorpay {refundId}).");
    }

    /* ------------------------------- plumbing ------------------------------- */

    /// <summary>
    /// Payments whose booking or application fell through after paying — the
    /// owner rejected it, the user cancelled, or it could not be made — so the
    /// money goes back to the user, not on to the owner.
    /// </summary>
    private async Task<HashSet<Guid>> RefundDueAsync(IReadOnlyCollection<OwnerPayment> rows, CancellationToken ct)
    {
        var due = new HashSet<Guid>();
        var owed = rows.Where(r => r.Payout == "owed").ToList();

        foreach (var r in owed.Where(r => r.Kind == Room && r.RefId is null))
        {
            due.Add(r.Id); // paid, but the bed could not be booked
        }

        var roomIds = owed.Where(r => r.Kind == Room && r.RefId != null).Select(r => r.RefId!.Value).ToList();
        if (roomIds.Count > 0)
        {
            var dead = await db.RoomBookings.AsNoTracking()
                .Where(b => roomIds.Contains(b.Id)
                            && (b.Status == RoomBookingStatus.Rejected || b.Status == RoomBookingStatus.Cancelled))
                .Select(b => b.Id).ToListAsync(ct);
            foreach (var r in owed.Where(r => r.Kind == Room && r.RefId is { } id && dead.Contains(id)))
            {
                due.Add(r.Id);
            }
        }

        var serviceIds = owed.Where(r => r.Kind == ServiceAdvance && r.RefId != null).Select(r => r.RefId!.Value).ToList();
        if (serviceIds.Count > 0)
        {
            var dead = await db.ServiceBookings.AsNoTracking()
                .Where(b => serviceIds.Contains(b.Id)
                            && (b.Status == ServiceBookingStatus.Rejected || b.Status == ServiceBookingStatus.Cancelled))
                .Select(b => b.Id).ToListAsync(ct);
            foreach (var r in owed.Where(r => r.Kind == ServiceAdvance && r.RefId is { } id && dead.Contains(id)))
            {
                due.Add(r.Id);
            }
        }

        var appIds = owed.Where(r => r.Kind == EducationFee && r.RefId != null).Select(r => r.RefId!.Value).ToList();
        if (appIds.Count > 0)
        {
            var dead = await db.EducationApplications.AsNoTracking()
                .Where(a => appIds.Contains(a.Id) && (a.Status == "rejected" || a.Status == "withdrawn"))
                .Select(a => a.Id).ToListAsync(ct);
            foreach (var r in owed.Where(r => r.Kind == EducationFee && r.RefId is { } id && dead.Contains(id)))
            {
                due.Add(r.Id);
            }
        }

        foreach (var r in owed.Where(r => r.Problem is not null))
        {
            due.Add(r.Id);
        }
        return due;
    }

    private static string Cap(string s, int max) => s.Length <= max ? s : s[..max];
}
