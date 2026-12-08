using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="IDirectPaymentService"/>
public partial class DirectPaymentService(
    EstateHubContext db,
    ISubscriptionService subscriptions,
    IMediaService media,
    PushQueue push) : IDirectPaymentService
{
    /// <summary>A receipt screenshot sent with a transaction id: the image and the text read from it.</summary>
    private sealed record ReceiptInput(string? Text, byte[] Image, string FileName, string ContentType);

    /// <summary>A receipt older than this is not a payment for today's plan.</summary>
    private const int ReceiptMaxAgeDays = 3;

    private static readonly TimeSpan Ist = TimeSpan.FromHours(5.5);

    private const string UpiIdKey = "pay.upi.id";
    private const string UpiNameKey = "pay.upi.name";
    private const string BankHolderKey = "pay.bank.holder";
    private const string BankAccountKey = "pay.bank.account";
    private const string BankIfscKey = "pay.bank.ifsc";
    private const string BankNameKey = "pay.bank.name";
    private const string QrUrlKey = "pay.qr.url";

    /* --------------------------------- payee ------------------------------- */

    public async Task<PayeeDetailsDto> PayeeAsync(CancellationToken ct)
    {
        var s = await db.PlatformSettings.AsNoTracking()
            .Where(x => x.Key.StartsWith("pay."))
            .ToDictionaryAsync(x => x.Key, x => x.Value, ct);

        string? Get(string k) => s.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v) ? v : null;

        return new PayeeDetailsDto(
            Get(UpiIdKey), Get(UpiNameKey),
            Get(BankHolderKey), Get(BankAccountKey), Get(BankIfscKey), Get(BankNameKey),
            Get(QrUrlKey));
    }

    public async Task<Result<PayeeDetailsDto>> SavePayeeAsync(
        SavePayeeDetailsRequest req, Guid adminId, CancellationToken ct)
    {
        var upiId = Clean(req.UpiId)?.ToLowerInvariant();
        var upiName = Clean(req.UpiName);
        var holder = Clean(req.BankHolder);
        var account = Clean(req.BankAccount)?.Replace(" ", "");
        var ifsc = Clean(req.BankIfsc)?.ToUpperInvariant();
        var bank = Clean(req.BankName);
        var qr = Clean(req.QrUrl) is { } q ? MediaCleanup.Normalise(q).Url : null;

        if (upiId is not null)
        {
            if (!UpiIdPattern().IsMatch(upiId))
            {
                return Result<PayeeDetailsDto>.Invalid("That UPI ID does not look right — it should be like name@okhdfcbank.");
            }
            if (upiName is null)
            {
                return Result<PayeeDetailsDto>.Invalid("Add the name the UPI ID is registered to — payers see it in their app.");
            }
        }

        // Bank details are all or nothing: half an account sends money nowhere.
        if (holder is not null || account is not null || ifsc is not null || bank is not null)
        {
            if (holder is null || account is null || ifsc is null || bank is null)
            {
                return Result<PayeeDetailsDto>.Invalid("Fill in all four bank fields, or leave all four empty.");
            }
            if (!AccountPattern().IsMatch(account))
            {
                return Result<PayeeDetailsDto>.Invalid("An account number is 9 to 18 digits.");
            }
            if (!IfscPattern().IsMatch(ifsc))
            {
                return Result<PayeeDetailsDto>.Invalid("That IFSC does not look right — it is like HDFC0001234.");
            }
        }

        var values = new Dictionary<string, string?>
        {
            [UpiIdKey] = upiId,
            [UpiNameKey] = upiId is null ? null : upiName,
            [BankHolderKey] = holder,
            [BankAccountKey] = account,
            [BankIfscKey] = ifsc,
            [BankNameKey] = bank,
            [QrUrlKey] = qr
        };

        var rows = await db.PlatformSettings.Where(x => x.Key.StartsWith("pay.")).ToListAsync(ct);

        foreach (var (key, value) in values)
        {
            var row = rows.FirstOrDefault(r => r.Key == key);
            if (value is null)
            {
                if (row is not null)
                {
                    db.PlatformSettings.Remove(row);
                }
                continue;
            }
            if (row is null)
            {
                row = new PlatformSetting { Key = key };
                db.PlatformSettings.Add(row);
            }
            row.Value = value;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = adminId;
        }

        await db.SaveChangesAsync(ct);
        return Result<PayeeDetailsDto>.Success(await PayeeAsync(ct));
    }

    /* ------------------------------- customer ------------------------------ */

    public async Task<DirectPayInfoDto> InfoAsync(Guid accountId, CancellationToken ct)
    {
        var payee = await PayeeAsync(ct);

        var latest = await Claims()
            .Where(p => p.AccountId == accountId)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(ct);

        return new DirectPayInfoDto(
            payee,
            payee.UpiId is not null || payee.QrUrl is not null,
            payee.BankAccount is not null,
            // The statement notes are for the Super Admin, not the customer.
            latest is null ? null : ToDto(latest) with { BankNote = null });
    }

    public Task<Result<DirectClaimDto>> SubmitAsync(
        Guid accountId, SubmitDirectClaimRequest req, CancellationToken ct) =>
        SubmitCoreAsync(accountId, req, null, ct);

    public Task<Result<DirectClaimDto>> SubmitReceiptAsync(
        Guid accountId, SubmitDirectClaimRequest req, string? receiptText,
        byte[] image, string fileName, string contentType, CancellationToken ct) =>
        SubmitCoreAsync(accountId, req, new ReceiptInput(receiptText, image, fileName, contentType), ct);

    private async Task<Result<DirectClaimDto>> SubmitCoreAsync(
        Guid accountId, SubmitDirectClaimRequest req, ReceiptInput? receipt, CancellationToken ct)
    {
        var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accountId, ct);
        if (account is null)
        {
            return Result<DirectClaimDto>.NotFound("That account no longer exists.");
        }
        if (account.Role == AccountRole.SuperAdmin)
        {
            return Result<DirectClaimDto>.Invalid("The Super Admin does not pay for plans.");
        }

        var plan = await db.SubscriptionPlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == req.PlanId, ct);
        if (plan is null || !plan.Active)
        {
            return Result<DirectClaimDto>.Invalid("That plan is not on sale.");
        }
        if (plan.Price <= 0)
        {
            return Result<DirectClaimDto>.Invalid("That plan is free — choose it directly, there is nothing to pay.");
        }
        var wanted = account.Role == AccountRole.Owner ? PlanAudience.Owner : PlanAudience.User;
        if (plan.Audience != wanted)
        {
            return Result<DirectClaimDto>.Invalid($"That plan is for {plan.Audience.ToString().ToLowerInvariant()}s.");
        }
        // Nobody should pay for a plan priced for another type of business.
        if (account.Role == AccountRole.Owner
            && OfferRules.PlanProblem(plan, await OfferRules.TypeOfAccountAsync(db, account.Id, ct)) is { } wrongType)
        {
            return Result<DirectClaimDto>.Invalid(wrongType);
        }

        var payee = await PayeeAsync(ct);
        var method = (req.Method ?? "").Trim().ToLowerInvariant();
        var channel = method switch
        {
            "upi" when payee.UpiId is not null || payee.QrUrl is not null => SubscriptionPaymentChannel.Upi,
            "bank" when payee.BankAccount is not null => SubscriptionPaymentChannel.BankTransfer,
            _ => (SubscriptionPaymentChannel?)null
        };
        if (channel is null)
        {
            return Result<DirectClaimDto>.Invalid("That way of paying is not offered.");
        }

        // The automatic checks. Each one is something a real transaction id
        // always passes and a copied or invented one often does not.
        var upi = channel == SubscriptionPaymentChannel.Upi;
        var reference = TransactionIds.Normalise(req.Reference);
        if (reference is null)
        {
            return Result<DirectClaimDto>.Invalid(
                "Enter the transaction ID from your payment app or bank — the 12-digit UPI transaction ID, or the UTR.");
        }
        if (TransactionIds.FormatProblem(reference, upi) is { } shape)
        {
            return Result<DirectClaimDto>.Invalid(shape);
        }
        if (TransactionIds.LooksMadeUp(reference))
        {
            return Result<DirectClaimDto>.Invalid(TransactionIds.MadeUpMessage);
        }

        if (await db.SubscriptionPayments.AnyAsync(
                p => p.AccountId == accountId && p.Status == SubscriptionPaymentStatus.Submitted, ct))
        {
            return Result<DirectClaimDto>.Invalid(
                "You already have a payment waiting to be checked. You will hear as soon as it is.");
        }

        // Every payment gets a brand-new transaction id from the bank, so one
        // that is already anywhere in the database — a plan payment of any
        // status, or a room advance — can only be a copy. Never accepted.
        if (await TransactionIds.AlreadyUsedAsync(db, reference, ct))
        {
            return Result<DirectClaimDto>.Invalid(TransactionIds.UsedMessage);
        }

        // With a receipt: read it and check it says what the payer claims —
        // this id, at least the plan's price, paid to CorHub, recently, and
        // not a receipt used before. Only then can the plan go on straight away.
        string? receiptUrl = null, receiptHash = null;
        ReceiptFacts? facts = null;
        if (receipt is not null)
        {
            receiptHash = Convert.ToHexString(SHA256.HashData(receipt.Image));
            if (await db.SubscriptionPayments.AnyAsync(p => p.ReceiptHash == receiptHash, ct))
            {
                return Result<DirectClaimDto>.Invalid(
                    "This receipt has already been used for a payment. Upload the receipt of this payment.");
            }

            facts = ReceiptReader.Read(receipt.Text);
            if (ReceiptProblem(facts, reference, plan, payee) is { } wrong)
            {
                return Result<DirectClaimDto>.Invalid(wrong);
            }

            var saved = await media.SaveAsync(
                new UploadedFile(receipt.FileName, receipt.ContentType, receipt.Image.Length, new MemoryStream(receipt.Image)),
                "receipt", null, accountId, ct);
            if (!saved.Ok || saved.Value is null)
            {
                return Result<DirectClaimDto>.Invalid(saved.Error ?? "The receipt could not be saved. Try again.");
            }
            receiptUrl = saved.Value.Url;
        }

        // Without a receipt nothing is switched on here: a transaction id
        // proves nothing about how much was paid, so the payment waits until
        // the Super Admin's bank statement shows the full amount against it
        // (BankStatementService), or the Super Admin approves it by hand.
        var payment = new SubscriptionPayment
        {
            AccountId = accountId,
            PlanId = plan.Id,
            Channel = channel.Value,
            Status = SubscriptionPaymentStatus.Submitted,
            // Always the plan's own price. The browser never says how much.
            Amount = plan.Price,
            Currency = "INR",
            PaymentRef = reference,
            ReceiptUrl = receiptUrl,
            ReceiptHash = receiptHash,
            // The check passed only if the receipt shows the exact price.
            ReceiptAmount = facts is null ? null : plan.Price,
            ReceiptText = receipt?.Text is { } t ? (t.Length > 2000 ? t[..2000] : t) : null
        };
        db.SubscriptionPayments.Add(payment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The unique index: somebody else sent the same id a moment ago.
            db.Entry(payment).State = EntityState.Detached;
            return Result<DirectClaimDto>.Invalid(TransactionIds.UsedMessage);
        }

        var admins = await db.Accounts.AsNoTracking()
            .Where(a => a.Role == AccountRole.SuperAdmin && a.IsActive)
            .Select(a => a.Id)
            .ToListAsync(ct);

        // A receipt that passed puts the plan on now — unless this account
        // has given a reason not to: a payment of theirs was found not
        // received before, or one switched on from a receipt is still not
        // confirmed by the bank. Then it waits for the bank check like any
        // other, so nobody can stack up plans with edited screenshots.
        var activated = false;
        if (receipt is not null)
        {
            var flagged = await db.SubscriptionPayments.AnyAsync(
                p => p.AccountId == accountId
                     && (p.Channel == SubscriptionPaymentChannel.Upi || p.Channel == SubscriptionPaymentChannel.BankTransfer)
                     && p.Status == SubscriptionPaymentStatus.Rejected, ct);
            var unconfirmed = await db.SubscriptionPayments.AnyAsync(
                p => p.AccountId == accountId
                     && p.Id != payment.Id
                     && (p.Channel == SubscriptionPaymentChannel.Upi || p.Channel == SubscriptionPaymentChannel.BankTransfer)
                     && p.Status == SubscriptionPaymentStatus.Paid
                     && p.CheckedAt == null, ct);
            if (!flagged && !unconfirmed)
            {
                activated = (await ActivateAsync(payment, plan.Period, checkedNow: false, ct)).Ok;
            }
        }

        var how = upi ? "UPI" : "bank transfer";
        foreach (var admin in admins)
        {
            push.Enqueue(activated
                ? new PushNote(
                    admin,
                    $"₹{plan.Price:0.##} receipt accepted — plan on",
                    $"{account.FullName} · {plan.Name} · {how} · ref {reference}. "
                    + "Your bank statement upload will confirm the money.",
                    "/admin/payments",
                    "direct-payments")
                : new PushNote(
                    admin,
                    $"₹{plan.Price:0.##} payment waiting for bank check",
                    $"{account.FullName} paid for {plan.Name} by {how} · ref {reference}. "
                    + "Upload your bank statement to confirm it.",
                    "/admin/payments",
                    "direct-payments"));
        }

        return Result<DirectClaimDto>.Success(ToDto(await Claims().FirstAsync(p => p.Id == payment.Id, ct)));
    }

    /* ------------------------------ super admin ---------------------------- */

    public async Task<IReadOnlyList<DirectClaimDto>> ClaimsAsync(string? status, CancellationToken ct)
    {
        var query = Claims();
        switch ((status ?? "").Trim().ToLowerInvariant())
        {
            case "submitted":
                query = query.Where(p => p.Status == SubscriptionPaymentStatus.Submitted);
                break;
            case "unchecked":
                // Switched on automatically, not yet found in the bank.
                query = query.Where(p => p.Status == SubscriptionPaymentStatus.Paid && p.CheckedAt == null);
                break;
            case "paid":
                query = query.Where(p => p.Status == SubscriptionPaymentStatus.Paid && p.CheckedAt != null);
                break;
            case "rejected":
                query = query.Where(p => p.Status == SubscriptionPaymentStatus.Rejected);
                break;
        }

        var rows = await query
            // Waiting first, then the unchecked ones: the queue exists to be cleared.
            .OrderBy(p => p.Status == SubscriptionPaymentStatus.Submitted ? 0
                : p.Status == SubscriptionPaymentStatus.Paid && p.CheckedAt == null ? 1 : 2)
            .ThenByDescending(p => p.CreatedAt)
            .Take(200)
            .ToListAsync(ct);

        // The bank statement line each one was matched to, if any.
        var ids = rows.Select(r => r.Id).ToList();
        var bank = (await db.BankStatementLines.AsNoTracking()
                .Where(l => l.MatchedPaymentId != null && ids.Contains(l.MatchedPaymentId.Value))
                .ToListAsync(ct))
            .GroupBy(l => l.MatchedPaymentId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        return rows.Select(r => ToDto(r, bank.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<Result<DirectClaimDto>> ApproveAsync(Guid paymentId, CancellationToken ct)
    {
        var payment = await Claims(tracked: true).FirstOrDefaultAsync(p => p.Id == paymentId, ct);
        if (payment is null)
        {
            return Result<DirectClaimDto>.NotFound("That payment no longer exists.");
        }

        // Already switched on automatically: this is the Super Admin saying
        // the money is really there. Nothing changes for the customer.
        if (payment.Status == SubscriptionPaymentStatus.Paid && payment.CheckedAt is null)
        {
            payment.FailureReason = null;
            payment.CheckedAt = DateTimeOffset.UtcNow;
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Result<DirectClaimDto>.Success(ToDto(payment));
        }

        if (payment.Status != SubscriptionPaymentStatus.Submitted)
        {
            return Result<DirectClaimDto>.Invalid("That payment has already been decided.");
        }

        // The plan first: if it cannot go on, the claim stays waiting so it can
        // be sorted out, rather than being marked paid with nothing to show.
        var period = payment.Plan?.Period ?? BillingPeriod.Monthly;
        var applied = await ActivateAsync(payment, period, checkedNow: true, ct);
        if (!applied.Ok)
        {
            return Result<DirectClaimDto>.Invalid(applied.Error ?? "The plan could not be applied.");
        }

        push.Enqueue(new PushNote(
            payment.AccountId,
            "Payment confirmed",
            $"₹{payment.Amount:0.##} received — you are on {payment.Plan?.Name ?? "your new plan"}.",
            "/subscribe",
            "direct-payment"));

        return Result<DirectClaimDto>.Success(ToDto(payment));
    }

    public async Task<Result<DirectClaimDto>> RejectAsync(
        Guid paymentId, string? reason, CancellationToken ct)
    {
        var why = Clean(reason);
        if (why is null)
        {
            return Result<DirectClaimDto>.Invalid("Say why — the customer reads this and needs to know what to fix.");
        }
        if (why.Length > 300)
        {
            why = why[..300];
        }

        var payment = await Claims(tracked: true).FirstOrDefaultAsync(p => p.Id == paymentId, ct);
        if (payment is null)
        {
            return Result<DirectClaimDto>.NotFound("That payment no longer exists.");
        }

        var undo = payment.Status == SubscriptionPaymentStatus.Paid && payment.CheckedAt is null;
        if (payment.Status != SubscriptionPaymentStatus.Submitted && !undo)
        {
            return Result<DirectClaimDto>.Invalid(payment.Status == SubscriptionPaymentStatus.Paid
                ? "That payment was already confirmed as received."
                : "That payment has already been decided.");
        }

        if (undo)
        {
            await UndoPlanAsync(payment, ct);
        }

        payment.Status = SubscriptionPaymentStatus.Rejected;
        payment.FailureReason = why;
        payment.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        push.Enqueue(new PushNote(
            payment.AccountId,
            undo ? "Payment not received — plan switched off" : "Payment not confirmed",
            why,
            "/subscribe",
            "direct-payment"));

        return Result<DirectClaimDto>.Success(ToDto(payment));
    }

    /* ------------------------------ activation ----------------------------- */

    /// <summary>
    /// Puts the payment's plan on the account and marks the payment paid,
    /// remembering what the subscription looked like first so it can be
    /// undone. Renewing the same plan early keeps the days already paid for.
    /// </summary>
    private async Task<Result<bool>> ActivateAsync(
        SubscriptionPayment payment, BillingPeriod period, bool checkedNow, CancellationToken ct)
    {
        var before = await db.Subscriptions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.AccountId == payment.AccountId, ct);

        var applied = await subscriptions.ApplyPlanAsync(payment.AccountId, payment.PlanId, null, ct);
        if (!applied.Ok)
        {
            return Result<bool>.Invalid(applied.Error ?? "The plan could not be applied.");
        }

        var now = DateTimeOffset.UtcNow;

        if (before is { PlanId: { } was, EndsAt: { } ends }
            && was == payment.PlanId
            && ends > now
            && before.Status != SubscriptionStatus.Expired
            && Add(ends, period, 1) is { } longer)
        {
            var row = await db.Subscriptions.FirstAsync(s => s.AccountId == payment.AccountId, ct);
            row.EndsAt = longer;
            row.UpdatedAt = now;
        }

        payment.PrevPlanId = before?.PlanId;
        payment.PrevStatus = before?.Status;
        payment.PrevStartedAt = before?.StartedAt;
        payment.PrevEndsAt = before?.EndsAt;
        payment.Status = SubscriptionPaymentStatus.Paid;
        payment.FailureReason = null;
        payment.PaidAt = now;
        payment.CheckedAt = checkedNow ? now : null;
        payment.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        return Result<bool>.Success(true);
    }

    /// <summary>
    /// "Not received": takes back what this payment gave. Put back exactly as
    /// it was when nothing has been paid since; when a later payment is on
    /// top of it, only this payment's time comes off.
    /// </summary>
    private async Task UndoPlanAsync(SubscriptionPayment payment, CancellationToken ct)
    {
        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.AccountId == payment.AccountId, ct);
        if (row is null)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var paidAt = payment.PaidAt ?? payment.UpdatedAt;
        var later = await db.SubscriptionPayments.AnyAsync(
            p => p.AccountId == payment.AccountId
                 && p.Id != payment.Id
                 && p.Status == SubscriptionPaymentStatus.Paid
                 && p.PaidAt > paidAt, ct);

        if (!later)
        {
            row.PlanId = payment.PrevPlanId;
            row.Status = payment.PrevStatus ?? SubscriptionStatus.Expired;
            row.StartedAt = payment.PrevStartedAt ?? row.StartedAt;
            row.EndsAt = payment.PrevStatus is null ? now : payment.PrevEndsAt;
        }
        else if (row.PlanId == payment.PlanId
                 && row.EndsAt is { } ends
                 && Add(ends, payment.Plan?.Period ?? BillingPeriod.Monthly, -1) is { } shorter)
        {
            row.EndsAt = shorter > now ? shorter : now;
        }

        row.UpdatedAt = now;
    }

    private static DateTimeOffset? Add(DateTimeOffset from, BillingPeriod period, int times) => period switch
    {
        BillingPeriod.Monthly => from.AddMonths(times),
        BillingPeriod.Quarterly => from.AddMonths(3 * times),
        BillingPeriod.Yearly => from.AddYears(times),
        _ => null
    };

    /* -------------------------------- receipts ----------------------------- */

    /// <summary>What is wrong with a receipt for this payment, or null when it checks out.</summary>
    private static string? ReceiptProblem(
        ReceiptFacts facts, string reference, SubscriptionPlan plan, PayeeDetailsDto payee)
    {
        if (facts.Flat.Length < 20)
        {
            return "The receipt could not be read. Upload a clear screenshot of the payment's success screen.";
        }
        if (facts.LooksFailed)
        {
            return "This receipt shows a failed or pending payment. Upload the screenshot of a successful payment.";
        }
        if (!facts.Ids.Contains(reference, StringComparer.OrdinalIgnoreCase))
        {
            return $"Transaction ID {reference} is not on this receipt. Upload the receipt of this payment, "
                   + "or check the ID you entered.";
        }
        var price = plan.Price.ToString("#,##0.##", CultureInfo.InvariantCulture);
        if (facts.Readings.Count == 0)
        {
            return "The amount could not be read on this receipt. Upload the full screenshot of the "
                   + "“Transaction successful” screen, not a cropped part of it.";
        }
        // The amount paid must be exactly the plan's price.
        if (!ReceiptReader.Shows(facts, plan.Price))
        {
            var seen = facts.Amount is { } guess
                ? $" (it looks like ₹{guess.ToString("#,##0.##", CultureInfo.InvariantCulture)})"
                : "";
            return $"This receipt does not show a payment of ₹{price}{seen}. {plan.Name} costs ₹{price} — "
                   + $"pay exactly ₹{price} and upload that receipt.";
        }
        if (!PaidToUs(facts, payee))
        {
            return "This receipt is not a payment to CorHub. Pay to the UPI ID or bank account shown here, "
                   + "then upload that receipt.";
        }
        if (facts.Date is { } date)
        {
            var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(Ist).DateTime);
            if (date > today.AddDays(1))
            {
                return "The date on this receipt is in the future.";
            }
            if (date < today.AddDays(-ReceiptMaxAgeDays))
            {
                return $"This receipt is from {date.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)}. "
                       + $"Only payments from the last {ReceiptMaxAgeDays} days are accepted.";
            }
        }
        return null;
    }

    /// <summary>The receipt names CorHub's UPI ID, or the name on it, or the bank account holder.</summary>
    private static bool PaidToUs(ReceiptFacts facts, PayeeDetailsDto payee)
    {
        if (payee.UpiId is { } id)
        {
            var upi = id.ToLowerInvariant().Replace(" ", "");
            if (facts.Squashed.Contains(upi))
            {
                return true;
            }
            // Google Pay and others mask it: "••••3582@ybl".
            var at = upi.IndexOf('@');
            if (at >= 4 && facts.Squashed.Contains(upi[(at - 4)..]))
            {
                return true;
            }
        }

        bool AllWords(string? name)
        {
            var words = (name ?? "").ToLowerInvariant()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(w => w.Length >= 3)
                .ToList();
            return words.Count > 0 && words.All(w => facts.Flat.Contains(w));
        }

        return AllWords(payee.UpiName) || AllWords(payee.BankHolder);
    }

    /* -------------------------------- helpers ------------------------------ */

    private IQueryable<SubscriptionPayment> Claims(bool tracked = false)
    {
        var q = db.SubscriptionPayments
            .Include(p => p.Account)
            .Include(p => p.Plan)
            .Where(p => p.Channel == SubscriptionPaymentChannel.Upi
                        || p.Channel == SubscriptionPaymentChannel.BankTransfer);
        return tracked ? q : q.AsNoTracking();
    }

    private static DirectClaimDto ToDto(SubscriptionPayment p) => ToDto(p, null);

    private static DirectClaimDto ToDto(SubscriptionPayment p, BankStatementLine? bank) => new(
        p.Id,
        p.AccountId,
        p.Account?.FullName ?? "",
        p.Account?.Email ?? "",
        (p.Account?.Role ?? AccountRole.User).ToString().ToLowerInvariant(),
        p.PlanId,
        p.Plan?.Name ?? "",
        p.Amount,
        p.Channel == SubscriptionPaymentChannel.Upi ? "upi" : "bank",
        p.PaymentRef ?? "",
        p.Status.ToString().ToLowerInvariant(),
        p.Status == SubscriptionPaymentStatus.Rejected ? p.FailureReason : null,
        p.CreatedAt,
        p.Status == SubscriptionPaymentStatus.Submitted ? null : p.PaidAt ?? p.UpdatedAt,
        p.CheckedAt is not null,
        bank?.Amount,
        bank?.TxnDate,
        p.Status == SubscriptionPaymentStatus.Rejected ? null : p.FailureReason,
        p.ReceiptUrl,
        p.ReceiptAmount);

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    [GeneratedRegex(@"^[a-z0-9.\-_]{2,256}@[a-z][a-z0-9]{1,63}$")]
    private static partial Regex UpiIdPattern();

    [GeneratedRegex(@"^\d{9,18}$")]
    private static partial Regex AccountPattern();

    [GeneratedRegex(@"^[A-Z]{4}0[A-Z0-9]{6}$")]
    private static partial Regex IfscPattern();
}
