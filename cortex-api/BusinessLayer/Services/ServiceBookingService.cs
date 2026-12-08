using System.Globalization;
using System.Security.Cryptography;
using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="IServiceBookingService"/>
public class ServiceBookingService(
    EstateHubContext db,
    PushQueue push,
    IMediaService media,
    IRoomBookingService payouts) : IServiceBookingService
{
    /// <summary>How far ahead a visit can be booked.</summary>
    private const int MaxDaysAhead = 180;

    /* --------------------------------- user -------------------------------- */

    public async Task<Result<ServiceBookingDto>> CreateAsync(
        Guid accountId, CreateServiceBookingRequest req, CancellationToken ct)
    {
        var listing = await db.ServiceListings.AsNoTracking()
            .Include(l => l.Business)
            .FirstOrDefaultAsync(l => l.Id == req.ListingId
                && l.Status == ModerationStatus.Approved
                && l.State == ListingState.Live, ct);

        if (listing is null || !await OwnerVisibility.IsLiveAsync(db, listing.BusinessId, ct))
        {
            return Result<ServiceBookingDto>.NotFound("That service is no longer on offer.");
        }
        if (listing.Business?.OwnerId == accountId)
        {
            return Result<ServiceBookingDto>.Invalid("This is your own service.");
        }

        var name = Blank(req.CustomerName);
        var phone = Blank(req.CustomerPhone);
        var address = Blank(req.Address);

        if (name is null || name.Length < 2)
        {
            return Result<ServiceBookingDto>.Invalid("Enter your name.");
        }
        if (phone is null || phone.Count(char.IsDigit) < 6)
        {
            return Result<ServiceBookingDto>.Invalid("Enter a phone number the provider can reach you on.");
        }
        if (address is null || address.Length < 8)
        {
            return Result<ServiceBookingDto>.Invalid("Enter the address the service is needed at.");
        }

        var now = DateTimeOffset.UtcNow;
        if (req.ScheduledAt <= now)
        {
            return Result<ServiceBookingDto>.Invalid("Choose a day and time that has not passed.");
        }
        if (req.ScheduledAt > now.AddDays(MaxDaysAhead))
        {
            return Result<ServiceBookingDto>.Invalid("Choose a day within the next six months.");
        }
        if (!ValidPoint(req.Lat, req.Lng, optional: true))
        {
            return Result<ServiceBookingDto>.Invalid("That map position is not a real place.");
        }

        var row = new ServiceBooking
        {
            ListingId = listing.Id,
            ListingTitle = Cap(listing.Title, 200)!,
            BusinessId = listing.BusinessId,
            AccountId = accountId,
            CustomerName = Cap(name, 120)!,
            CustomerPhone = Cap(phone, 24)!,
            Address = Cap(address, 300)!,
            Lat = req.Lat,
            Lng = req.Lng,
            ScheduledAt = req.ScheduledAt,
            Note = Cap(Blank(req.Note), 500),
            // Fixed at the moment of booking: what the listing asked for then.
            AdvanceAmount = listing.AdvanceAmount is > 0 ? listing.AdvanceAmount : null
        };

        db.ServiceBookings.Add(row);
        await db.SaveChangesAsync(ct);

        if (listing.Business is { } business)
        {
            push.Enqueue(new PushNote(
                business.OwnerId,
                $"New booking: {row.ListingTitle}",
                PushQueue.Preview($"{row.CustomerName} wants it on {When(row.ScheduledAt)}. Confirm or decline."),
                "/owner/service-bookings",
                $"visit-{row.Id}"));
        }

        return Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: false, ct));
    }

    public async Task<IReadOnlyList<ServiceBookingDto>> MineAsync(Guid accountId, CancellationToken ct)
    {
        var rows = await db.ServiceBookings.AsNoTracking()
            .Where(b => b.AccountId == accountId)
            .OrderByDescending(b => b.CreatedAt)
            .ToListAsync(ct);

        return await ToDtosAsync(rows, forOwner: false, ct);
    }

    public async Task<Result<ServiceBookingDto>> GetAsync(
        Guid accountId, Guid bookingId, CancellationToken ct)
    {
        var row = await db.ServiceBookings.AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == bookingId && b.AccountId == accountId, ct);

        return row is null
            ? Result<ServiceBookingDto>.NotFound("That booking no longer exists.")
            : Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: false, ct));
    }

    public async Task<Result<ServiceBookingDto>> CancelAsync(
        Guid accountId, Guid bookingId, CancellationToken ct)
    {
        var row = await db.ServiceBookings
            .FirstOrDefaultAsync(b => b.Id == bookingId && b.AccountId == accountId, ct);

        if (row is null)
        {
            return Result<ServiceBookingDto>.NotFound("That booking no longer exists.");
        }
        if (row.Status is not (ServiceBookingStatus.Requested or ServiceBookingStatus.Confirmed))
        {
            return Result<ServiceBookingDto>.Invalid(
                row.Status == ServiceBookingStatus.OnTheWay
                    ? "They are already on the way. Call the provider to stop the visit."
                    : "This booking is already closed.");
        }

        var wasConfirmed = row.Status == ServiceBookingStatus.Confirmed;
        await CloseAsync(row, ServiceBookingStatus.Cancelled, ct);
        await db.SaveChangesAsync(ct);

        if (await OwnerOfAsync(row.BusinessId, ct) is { } ownerId)
        {
            push.Enqueue(new PushNote(
                ownerId,
                $"Booking cancelled: {row.ListingTitle}",
                PushQueue.Preview(wasConfirmed
                    ? $"{row.CustomerName} called off the visit on {When(row.ScheduledAt)}."
                    : $"{row.CustomerName} withdrew the request for {When(row.ScheduledAt)}."),
                "/owner/service-bookings",
                $"visit-{row.Id}"));
        }

        return Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: false, ct));
    }

    public async Task<Result<ServiceBookingDto>> ShareLocationAsync(
        Guid accountId, Guid bookingId, decimal? lat, decimal? lng, CancellationToken ct)
    {
        var row = await db.ServiceBookings
            .FirstOrDefaultAsync(b => b.Id == bookingId && b.AccountId == accountId, ct);

        if (row is null)
        {
            return Result<ServiceBookingDto>.NotFound("That booking no longer exists.");
        }

        if (lat is null || lng is null)
        {
            // Stopping is always allowed, whatever state the booking is in.
            row.CustomerLat = row.CustomerLng = null;
            row.CustomerAt = null;
        }
        else
        {
            if (row.Status is not (ServiceBookingStatus.Confirmed or ServiceBookingStatus.OnTheWay))
            {
                return Result<ServiceBookingDto>.Invalid(
                    "Your location can be shared once the booking is confirmed, until the visit is done.");
            }
            if (!ValidPoint(lat, lng, optional: false))
            {
                return Result<ServiceBookingDto>.Invalid("That map position is not a real place.");
            }

            row.CustomerLat = Round(lat.Value);
            row.CustomerLng = Round(lng.Value);
            row.CustomerAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(ct);
        return Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: false, ct));
    }

    /* ------------------------------ the advance ---------------------------- */

    public async Task<Result<ServiceAdvanceInfoDto>> AdvanceInfoAsync(
        Guid accountId, Guid bookingId, CancellationToken ct)
    {
        var row = await db.ServiceBookings.AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == bookingId && b.AccountId == accountId, ct);

        if (row is null)
        {
            return Result<ServiceAdvanceInfoDto>.NotFound("That booking no longer exists.");
        }

        var owner = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == row.BusinessId)
            .Select(b => b.TradeName)
            .FirstOrDefaultAsync(ct) ?? "";

        // The same UPI ID, QR code and bank account the owner set up for room
        // advances — one place to keep them, one place to change them.
        var payee = PayoutDto.Hidden;

        // Paid through CorHub's Razorpay: the owner's UPI details are only
        // needed for CorHub to pay them, not for the customer to pay.
        var reason = AdvanceBlocked(row, owner);

        return Result<ServiceAdvanceInfoDto>.Success(new ServiceAdvanceInfoDto(
            row.Id, row.ListingTitle, owner, row.AdvanceAmount ?? 0, payee, reason is null, reason));
    }

    public async Task<Result<ServiceBookingDto>> PayAdvanceAsync(
        Guid accountId, Guid bookingId, string method, string reference,
        byte[] receipt, string fileName, string contentType, CancellationToken ct)
    {
        var row = await db.ServiceBookings
            .FirstOrDefaultAsync(b => b.Id == bookingId && b.AccountId == accountId, ct);

        if (row is null)
        {
            return Result<ServiceBookingDto>.NotFound("That booking no longer exists.");
        }

        var business = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == row.BusinessId)
            .Select(b => new { b.OwnerId, b.TradeName })
            .FirstOrDefaultAsync(ct);

        if (AdvanceBlocked(row, business?.TradeName ?? "The provider") is { } blocked)
        {
            return Result<ServiceBookingDto>.Invalid(blocked);
        }

        var how = (method ?? "").Trim().ToLowerInvariant();
        if (how is not ("upi" or "bank"))
        {
            return Result<ServiceBookingDto>.Invalid("Say whether you paid by UPI or by bank transfer.");
        }

        var id = TransactionIds.Normalise(reference);
        if (id is null)
        {
            return Result<ServiceBookingDto>.Invalid("Enter the transaction ID of your payment.");
        }
        if (TransactionIds.FormatProblem(id, upi: how == "upi") is { } shape)
        {
            return Result<ServiceBookingDto>.Invalid(shape);
        }
        if (TransactionIds.LooksMadeUp(id))
        {
            return Result<ServiceBookingDto>.Invalid(TransactionIds.MadeUpMessage);
        }
        if (await TransactionIds.AlreadyUsedAsync(db, id, ct))
        {
            return Result<ServiceBookingDto>.Invalid(TransactionIds.UsedMessage);
        }

        if (receipt.Length == 0)
        {
            return Result<ServiceBookingDto>.Invalid("Upload the screenshot of your payment receipt.");
        }

        // One receipt, one payment: the same screenshot cannot settle two bookings.
        var hash = Convert.ToHexString(SHA256.HashData(receipt));
        if (await db.ServiceBookings.AnyAsync(b => b.AdvanceReceiptHash == hash, ct))
        {
            return Result<ServiceBookingDto>.Invalid(
                "This receipt has already been used for a payment. Upload the receipt of this payment.");
        }

        var saved = await media.SaveAsync(
            new UploadedFile(fileName, contentType, receipt.Length, new MemoryStream(receipt)),
            "receipt", null, accountId, ct);
        if (!saved.Ok || saved.Value is null)
        {
            return Result<ServiceBookingDto>.Invalid(saved.Error ?? "The receipt could not be saved. Try again.");
        }

        var amount = row.AdvanceAmount!.Value;
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.ToOffset(Ist).DateTime);

        // The owner's bill for it, raised here so they never have to type one
        // up: one line, already settled by the payment the customer reported.
        var invoice = new Invoice
        {
            BusinessId = row.BusinessId,
            Number = await NextInvoiceNumberAsync(row.BusinessId, ct),
            CustomerName = row.CustomerName,
            CustomerPhone = InvoicePhone(row.CustomerPhone),
            CustomerAddress = Cap(row.Address, 400),
            Note = Cap(
                $"Advance for the booking on {When(row.ScheduledAt)}. Paid by "
                + $"{(how == "upi" ? "UPI" : "bank transfer")}, transaction {id}. "
                + "Raised automatically from the customer's payment receipt.", 600),
            IssuedOn = today,
            Status = InvoiceStatus.Paid
        };
        invoice.Lines.Add(new InvoiceLine
        {
            Description = Cap($"Advance — {row.ListingTitle}", 300)!,
            Quantity = 1,
            Rate = amount
        });
        invoice.Payments.Add(new Payment
        {
            Amount = amount,
            Method = how == "upi" ? PaymentMethod.Upi : PaymentMethod.BankTransfer,
            Reference = id,
            ReceivedOn = today
        });
        db.Invoices.Add(invoice);

        row.AdvanceMethod = how;
        row.AdvanceRef = id;
        row.AdvanceReceiptUrl = saved.Value.Url;
        row.AdvanceReceiptHash = hash;
        row.AdvancePaidAt = now;
        row.AdvanceInvoiceId = invoice.Id;
        row.UpdatedAt = now;

        // The bill and the booking go in together, or neither does.
        await db.SaveChangesAsync(ct);

        if (business is not null)
        {
            push.Enqueue(new PushNote(
                business.OwnerId,
                $"Advance paid: ₹{amount:N0} for {row.ListingTitle}",
                PushQueue.Preview(
                    $"{row.CustomerName} reports transaction {id}. Bill {invoice.Number} has been raised — "
                    + "check the money has reached you."),
                "/owner/service-bookings",
                $"visit-advance-{row.Id}"));
        }

        return Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: false, ct));
    }

    /// <summary>What the advance is, if it can be paid now. Asked before the Razorpay checkout opens.</summary>
    public async Task<Result<OwnerChargeQuote>> AdvanceQuoteAsync(Guid accountId, Guid bookingId, CancellationToken ct)
    {
        var row = await db.ServiceBookings.AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == bookingId && b.AccountId == accountId, ct);
        if (row is null)
        {
            return Result<OwnerChargeQuote>.NotFound("That booking no longer exists.");
        }
        var owner = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == row.BusinessId).Select(b => b.TradeName).FirstOrDefaultAsync(ct) ?? "The provider";
        if (AdvanceBlocked(row, owner) is { } blocked)
        {
            return Result<OwnerChargeQuote>.Invalid(blocked);
        }
        return Result<OwnerChargeQuote>.Success(new OwnerChargeQuote(
            row.BusinessId, row.AdvanceAmount!.Value, $"Advance — {row.ListingTitle}"));
    }

    /// <summary>
    /// Marks the advance paid once Razorpay has confirmed it, and raises the
    /// owner's bill for it — the same as a reported payment used to.
    /// </summary>
    public async Task<Result<ServiceBookingDto>> MarkAdvancePaidOnlineAsync(
        Guid accountId, Guid bookingId, string razorpayRef, CancellationToken ct)
    {
        var row = await db.ServiceBookings
            .FirstOrDefaultAsync(b => b.Id == bookingId && b.AccountId == accountId, ct);
        if (row is null)
        {
            return Result<ServiceBookingDto>.NotFound("That booking no longer exists.");
        }
        if (row.AdvancePaidAt is not null)
        {
            return Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: false, ct));
        }

        var business = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == row.BusinessId)
            .Select(b => new { b.OwnerId, b.TradeName })
            .FirstOrDefaultAsync(ct);

        var amount = row.AdvanceAmount ?? 0;
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.ToOffset(Ist).DateTime);

        var invoice = new Invoice
        {
            BusinessId = row.BusinessId,
            Number = await NextInvoiceNumberAsync(row.BusinessId, ct),
            CustomerName = row.CustomerName,
            CustomerPhone = InvoicePhone(row.CustomerPhone),
            CustomerAddress = Cap(row.Address, 400),
            Note = Cap(
                $"Advance for the booking on {When(row.ScheduledAt)}. Paid online through CorHub (Razorpay {razorpayRef}). "
                + "CorHub sends this money to you.", 600),
            IssuedOn = today,
            Status = InvoiceStatus.Paid
        };
        invoice.Lines.Add(new InvoiceLine
        {
            Description = Cap($"Advance — {row.ListingTitle}", 300)!,
            Quantity = 1,
            Rate = amount
        });
        invoice.Payments.Add(new Payment
        {
            Amount = amount,
            Method = PaymentMethod.Card,
            Reference = razorpayRef,
            ReceivedOn = today
        });
        db.Invoices.Add(invoice);

        row.AdvanceMethod = "razorpay";
        row.AdvanceRef = razorpayRef;
        row.AdvancePaidAt = now;
        row.AdvanceInvoiceId = invoice.Id;
        row.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        if (business is not null)
        {
            push.Enqueue(new PushNote(
                business.OwnerId,
                $"Advance paid: ₹{amount:N0} for {row.ListingTitle}",
                PushQueue.Preview(
                    $"{row.CustomerName} paid online through CorHub. Bill {invoice.Number} has been raised — "
                    + "CorHub sends the money to you."),
                "/owner/service-bookings",
                $"visit-advance-{row.Id}"));
        }

        return Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: false, ct));
    }

    /// <summary>Why this booking's advance cannot be paid right now, or null when it can.</summary>
    private static string? AdvanceBlocked(ServiceBooking row, string owner)
    {
        if (row.AdvanceAmount is not > 0)
        {
            return "This booking has no advance to pay.";
        }
        if (row.AdvancePaidAt is not null)
        {
            return "The advance for this booking has already been paid.";
        }

        // Only once the owner has agreed to come: money paid against a time
        // they then turn down would have to be chased back.
        return row.Status switch
        {
            ServiceBookingStatus.Confirmed or ServiceBookingStatus.OnTheWay => null,
            ServiceBookingStatus.Requested =>
                $"{owner} has not confirmed this booking yet. The advance is paid once they do.",
            _ => "This booking is closed, so there is nothing to pay."
        };
    }

    /// <summary>EH-0001, EH-0002 — the same sequence the owner's own bills use.</summary>
    private async Task<string> NextInvoiceNumberAsync(Guid businessId, CancellationToken ct)
    {
        var used = await db.Invoices
            .Where(i => i.BusinessId == businessId)
            .Select(i => i.Number)
            .ToListAsync(ct);

        var highest = used
            .Select(n => int.TryParse(n.AsSpan(n.LastIndexOf('-') + 1), out var v) ? v : 0)
            .DefaultIfEmpty(0)
            .Max();

        return $"EH-{highest + 1:0000}";
    }

    /// <summary>Digits and a leading +, the shape a bill's WhatsApp link wants.</summary>
    private static string InvoicePhone(string raw)
    {
        var trimmed = raw.Trim();
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());
        return Cap((trimmed.StartsWith('+') ? "+" : "") + digits, 24)!;
    }

    /* --------------------------------- owner ------------------------------- */

    public async Task<IReadOnlyList<ServiceBookingDto>> ForBusinessAsync(
        Guid businessId, CancellationToken ct)
    {
        var rows = await db.ServiceBookings.AsNoTracking()
            .Where(b => b.BusinessId == businessId)
            // What needs doing first: waiting, then in progress, then the rest.
            .OrderBy(b => b.Status == ServiceBookingStatus.Requested ? 0
                : b.Status == ServiceBookingStatus.OnTheWay ? 1
                : b.Status == ServiceBookingStatus.Confirmed ? 2 : 3)
            .ThenByDescending(b => b.ScheduledAt)
            .ToListAsync(ct);

        return await ToDtosAsync(rows, forOwner: true, ct);
    }

    public async Task<Result<ServiceBookingDto>> DecideAsync(
        Guid businessId, DecideServiceBookingRequest req, CancellationToken ct)
    {
        var row = await Owned(businessId, req.BookingId, ct);
        if (row is null)
        {
            return Result<ServiceBookingDto>.NotFound("That booking no longer exists.");
        }
        if (row.Status != ServiceBookingStatus.Requested)
        {
            return Result<ServiceBookingDto>.Invalid("This booking has already been answered.");
        }

        var note = Cap(Blank(req.Note), 500);
        var business = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => b.TradeName)
            .FirstOrDefaultAsync(ct) ?? "The provider";

        if (!req.Accept)
        {
            await CloseAsync(row, ServiceBookingStatus.Rejected, ct);
            row.OwnerNote = note;
            await db.SaveChangesAsync(ct);

            push.Enqueue(new PushNote(
                row.AccountId,
                $"Booking declined: {row.ListingTitle}",
                PushQueue.Preview(note ?? $"{business} cannot take this booking."),
                LinkFor(row),
                $"visit-{row.Id}"));
        }
        else
        {
            var now = DateTimeOffset.UtcNow;
            if (row.ScheduledAt <= now)
            {
                return Result<ServiceBookingDto>.Invalid(
                    "The time asked for has already passed. Decline it and ask the customer to book again.");
            }

            row.Status = ServiceBookingStatus.Confirmed;
            row.OwnerNote = note;
            row.UpdatedAt = now;

            // Booked for within a day: this confirmation is the reminder, so
            // the day-before one would only say the same thing again.
            var soon = row.ScheduledAt <= now.AddHours(VisitReminderDispatcher.HoursAhead);
            if (soon)
            {
                row.ReminderSentAt = now;
            }

            await db.SaveChangesAsync(ct);

            push.Enqueue(new PushNote(
                row.AccountId,
                $"Booking confirmed: {row.ListingTitle}",
                PushQueue.Preview(ConfirmedText(row, business)
                    + (soon ? "" : " You will be reminded the day before.")),
                LinkFor(row),
                $"visit-{row.Id}"));
        }

        return Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: true, ct));
    }

    public async Task<Result<ServiceBookingDto>> AssignAsync(
        Guid businessId, AssignVisitRequest req, CancellationToken ct)
    {
        var row = await Owned(businessId, req.BookingId, ct);
        if (row is null)
        {
            return Result<ServiceBookingDto>.NotFound("That booking no longer exists.");
        }
        if (row.Status is not (ServiceBookingStatus.Confirmed or ServiceBookingStatus.OnTheWay))
        {
            return Result<ServiceBookingDto>.Invalid(
                row.Status == ServiceBookingStatus.Requested
                    ? "Confirm the booking first, then say who will go."
                    : "This booking is already closed.");
        }
        if (!Travels(row))
        {
            return Result<ServiceBookingDto>.Invalid(
                "Nobody travels for this booking — the customer comes to you, or it is by phone or online.");
        }

        // Who is going: people picked from the owner's saved team, in the
        // order they were picked — or, without a team, one name typed in.
        var wanted = new List<(Guid? MemberId, string Name, string? Phone, string? Role)>();

        if (req.MemberIds is { Count: > 0 })
        {
            var ids = req.MemberIds.Distinct().ToList();
            if (ids.Count > MaxTeam)
            {
                return Result<ServiceBookingDto>.Invalid($"A visit can have up to {MaxTeam} people on it.");
            }

            var team = await db.TeamMembers.AsNoTracking()
                .Where(t => t.BusinessId == businessId && t.IsActive && ids.Contains(t.Id))
                .ToListAsync(ct);

            if (team.Count != ids.Count)
            {
                return Result<ServiceBookingDto>.Invalid(
                    "One of those people is no longer on your team. Refresh the page and choose again.");
            }

            wanted = ids
                .Select(id => team.First(t => t.Id == id))
                .Select(t => ((Guid?)t.Id, t.Name, t.Phone, t.Role))
                .ToList();
        }
        else
        {
            var name = Blank(req.Name);
            var phone = Blank(req.Phone);
            if (name is null || name.Length < 2)
            {
                return Result<ServiceBookingDto>.Invalid("Choose who will go from your team.");
            }
            if (phone is not null && phone.Count(char.IsDigit) < 6)
            {
                return Result<ServiceBookingDto>.Invalid("That phone number looks too short.");
            }
            wanted.Add((null, name, phone, null));
        }

        // One of them leads: the name the customer is told, and the dot they
        // are shown first. The first one picked, unless the owner says otherwise.
        var lead = Math.Max(0, wanted.FindIndex(w => w.MemberId is not null && w.MemberId == req.LeadId));

        var existing = await db.ServiceBookingMembers
            .Where(m => m.BookingId == row.Id)
            .ToListAsync(ct);

        // Whoever is no longer going loses their link — they can no longer see
        // the customer or the address. Whoever stays keeps theirs, so a link
        // already sent keeps working.
        foreach (var gone in existing.Where(e =>
                     e.TeamMemberId is null || wanted.All(w => w.MemberId != e.TeamMemberId)))
        {
            db.ServiceBookingMembers.Remove(gone);
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            var w = wanted[i];
            var member = w.MemberId is null
                ? null
                : existing.FirstOrDefault(e => e.TeamMemberId == w.MemberId);

            if (member is null)
            {
                member = new ServiceBookingMember
                {
                    BookingId = row.Id,
                    TeamMemberId = w.MemberId,
                    TrackToken = NewToken()
                };
                db.ServiceBookingMembers.Add(member);
            }

            member.Name = Cap(w.Name.Trim(), 120)!;
            member.Phone = Cap(Blank(w.Phone), 24);
            member.Role = Cap(Blank(w.Role), 80);
            member.IsLead = i == lead;
        }

        row.AgentName = Cap(wanted[lead].Name.Trim(), 120);
        row.AgentPhone = Cap(Blank(wanted[lead].Phone), 24);
        // Links now belong to each person going, not to the booking.
        row.TrackToken = null;
        row.ProposedAt = null;
        row.ProposedNote = null;
        row.AgentLat = row.AgentLng = null;
        row.AgentAt = null;
        row.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);

        var others = wanted.Count - 1;
        push.Enqueue(new PushNote(
            row.AccountId,
            others == 0
                ? $"{row.AgentName} will come for {row.ListingTitle}"
                : $"{row.AgentName} and {others} other{(others == 1 ? "" : "s")} will come for {row.ListingTitle}",
            PushQueue.Preview($"On {When(row.ScheduledAt)}. You can follow them live once they set out."),
            LinkFor(row),
            $"visit-{row.Id}"));

        return Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: true, ct));
    }

    public async Task<Result<ServiceBookingDto>> ProgressAsync(
        Guid businessId, Guid bookingId, string step, CancellationToken ct)
    {
        var row = await Owned(businessId, bookingId, ct);
        if (row is null)
        {
            return Result<ServiceBookingDto>.NotFound("That booking no longer exists.");
        }

        var refused = await MoveAsync(row, step, null, ct);
        return refused is null
            ? Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: true, ct))
            : Result<ServiceBookingDto>.Invalid(refused);
    }

    /* ------------------------------ education ------------------------------ */

    /// <summary>Whether somebody travels to the customer for this booking — the only kind that is tracked.</summary>
    internal static bool Travels(ServiceBooking row) => row.Place is null or "customer";

    /// <summary>Where a tap on a notification about this booking should land for the customer.</summary>
    internal static string LinkFor(ServiceBooking row) => row.Purpose is null ? "/bookings" : "/my-education";

    /// <summary>What the customer is told once it is confirmed, by where it happens.</summary>
    internal static string ConfirmedText(ServiceBooking row, string business) => row.Place switch
    {
        "provider" => $"{business} is expecting you on {When(row.ScheduledAt)}.",
        "phone" => $"{business} will call you on {When(row.ScheduledAt)}.",
        "online" => $"Your online session with {business} is on {When(row.ScheduledAt)}.",
        _ => $"{business} will come on {When(row.ScheduledAt)}."
    };

    /// <summary>The same, as the day-before reminder says it.</summary>
    internal static string ReminderText(ServiceBooking row, string who) => row.Place switch
    {
        "provider" => $"You are expected at {who} on {When(row.ScheduledAt)}"
                      + (string.IsNullOrWhiteSpace(row.Address) ? "." : $", {row.Address}."),
        "phone" => $"{who} will call you on {When(row.ScheduledAt)}.",
        "online" => $"Your online session with {who} is on {When(row.ScheduledAt)}."
                    + (row.MeetingLink is null ? "" : " The link is in the booking."),
        _ => $"{who} will come on {When(row.ScheduledAt)}, to {row.Address}."
    };

    private static string PurposeName(string purpose) => purpose switch
    {
        "visit" => "Campus visit",
        "demo" => "Demo class",
        _ => "Counselling"
    };

    public async Task<Result<ServiceBookingDto>> CreateEducationAsync(
        Guid accountId, CreateEducationBookingRequest req, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking().FirstOrDefaultAsync(b => b.Id == req.BusinessId, ct);
        var profile = await db.EducationProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.BusinessId == req.BusinessId, ct);

        if (business is null || profile is null || !profile.IsPublished
            || !await OwnerVisibility.IsLiveAsync(db, req.BusinessId, ct))
        {
            return Result<ServiceBookingDto>.NotFound("That provider is not taking bookings right now.");
        }
        if (business.OwnerId == accountId)
        {
            return Result<ServiceBookingDto>.Invalid("This is your own page.");
        }

        // What can be booked depends on how the provider works: a campus is
        // visited, a tutor gives a demo class, a consultant gives counselling.
        string[] purposes = profile.ProviderType switch
        {
            EducationKinds.Tutor => ["demo"],
            EducationKinds.Consultant => ["counselling"],
            _ => ["visit", "demo"]
        };
        var purpose = (req.Purpose ?? "").Trim().ToLowerInvariant();
        if (purpose.Length == 0)
        {
            purpose = purposes[0];
        }
        if (!purposes.Contains(purpose))
        {
            return Result<ServiceBookingDto>.Invalid(
                $"{business.TradeName} cannot be booked for that. Choose {string.Join(" or ", purposes.Select(p => PurposeName(p).ToLowerInvariant()))}.");
        }

        // And where it happens. Only a tutor comes to the student.
        string[] places = (profile.ProviderType, purpose) switch
        {
            (EducationKinds.Tutor, _) => profile.Kind == "online-tutor" ? ["online", "customer"] : ["customer", "online"],
            (EducationKinds.Consultant, _) => ["provider", "phone", "online"],
            (_, "visit") => ["provider"],
            _ => ["provider", "online"]
        };
        var place = (req.Place ?? "").Trim().ToLowerInvariant();
        if (place.Length == 0)
        {
            place = places[0];
        }
        if (!places.Contains(place))
        {
            return Result<ServiceBookingDto>.Invalid("Choose where it will take place.");
        }

        var name = Blank(req.CustomerName);
        var phone = Blank(req.CustomerPhone);
        if (name is null || name.Length < 2)
        {
            return Result<ServiceBookingDto>.Invalid("Enter your name.");
        }
        if (phone is null || phone.Count(char.IsDigit) < 6)
        {
            return Result<ServiceBookingDto>.Invalid("Enter a phone number the provider can reach you on.");
        }

        var now = DateTimeOffset.UtcNow;
        if (req.ScheduledAt <= now)
        {
            return Result<ServiceBookingDto>.Invalid("Choose a day and time that has not passed.");
        }
        if (req.ScheduledAt > now.AddDays(MaxDaysAhead))
        {
            return Result<ServiceBookingDto>.Invalid("Choose a day within the next six months.");
        }

        // The address is the student's only when the tutor travels. For a
        // visit it is the campus or office, so reminders can say where to go.
        string address;
        decimal? lat, lng;
        if (place == "customer")
        {
            var given = Blank(req.Address);
            if (given is null || given.Length < 8)
            {
                return Result<ServiceBookingDto>.Invalid("Enter the address the tutor should come to.");
            }
            if (!ValidPoint(req.Lat, req.Lng, optional: true))
            {
                return Result<ServiceBookingDto>.Invalid("That map position is not a real place.");
            }
            (address, lat, lng) = (given, req.Lat, req.Lng);
        }
        else if (place == "provider")
        {
            (address, lat, lng) = (business.Address ?? "", profile.Lat, profile.Lng);
        }
        else
        {
            (address, lat, lng) = ("", null, null);
        }

        int? visitors = null;
        if (purpose == "visit")
        {
            visitors = req.Visitors ?? 1;
            if (visitors is < 1 or > 20)
            {
                return Result<ServiceBookingDto>.Invalid("Enter how many people are coming, from 1 to 20.");
            }
        }

        string? courseName = null, batchName = null;
        Guid? courseId = null;
        if (req.CourseId is not null)
        {
            var course = await db.EducationCourses.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == req.CourseId && c.BusinessId == req.BusinessId && c.IsActive, ct);
            if (course is null)
            {
                return Result<ServiceBookingDto>.Invalid("That course is no longer offered. Choose another.");
            }
            (courseId, courseName) = (course.Id, course.Name);

            if (req.BatchId is not null)
            {
                batchName = await db.EducationBatches.AsNoTracking()
                    .Where(b => b.Id == req.BatchId && b.CourseId == course.Id && b.IsActive)
                    .Select(b => b.Name)
                    .FirstOrDefaultAsync(ct);
            }
        }

        var title = purpose == "visit"
            ? $"Campus visit — {business.TradeName}"
            : $"{PurposeName(purpose)} — {courseName ?? business.TradeName}";

        var row = new ServiceBooking
        {
            // No listing: the booking is with the provider itself.
            ListingId = Guid.Empty,
            ListingTitle = Cap(title, 200)!,
            BusinessId = business.Id,
            AccountId = accountId,
            CustomerName = Cap(name, 120)!,
            CustomerPhone = Cap(phone, 24)!,
            Address = Cap(address, 300)!,
            Lat = lat,
            Lng = lng,
            ScheduledAt = req.ScheduledAt,
            Note = Cap(Blank(req.Note), 500),
            Purpose = purpose,
            Place = place,
            CourseId = courseId,
            CourseName = courseName,
            BatchName = Cap(batchName, 120),
            StudentName = Cap(Blank(req.StudentName) ?? name, 120),
            ParentName = Cap(Blank(req.ParentName), 120),
            Visitors = visitors
        };

        db.ServiceBookings.Add(row);
        await db.SaveChangesAsync(ct);

        push.Enqueue(new PushNote(
            business.OwnerId,
            $"New request: {PurposeName(purpose).ToLowerInvariant()}",
            PushQueue.Preview($"{row.CustomerName} asks for {When(row.ScheduledAt)}"
                + (courseName is null ? "." : $", for {courseName}.") + " Confirm, decline or offer another time."),
            "/owner/service-bookings",
            $"visit-{row.Id}"));

        return Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: false, ct));
    }

    /// <summary>
    /// The provider offers a different day or time. Nothing moves until the
    /// customer says yes: a booking is an agreement, and one side changing it
    /// alone would leave somebody waiting at the wrong hour.
    /// </summary>
    public async Task<Result<ServiceBookingDto>> RescheduleAsync(
        Guid businessId, RescheduleBookingRequest req, CancellationToken ct)
    {
        var row = await Owned(businessId, req.BookingId, ct);
        if (row is null)
        {
            return Result<ServiceBookingDto>.NotFound("That booking no longer exists.");
        }
        if (row.Status is not (ServiceBookingStatus.Requested or ServiceBookingStatus.Confirmed))
        {
            return Result<ServiceBookingDto>.Invalid("Only a booking that is waiting or confirmed can be moved.");
        }

        var now = DateTimeOffset.UtcNow;
        if (req.ProposedAt <= now)
        {
            return Result<ServiceBookingDto>.Invalid("Choose a day and time that has not passed.");
        }
        if (req.ProposedAt > now.AddDays(MaxDaysAhead))
        {
            return Result<ServiceBookingDto>.Invalid("Choose a day within the next six months.");
        }
        if (Math.Abs((req.ProposedAt - row.ScheduledAt).TotalMinutes) < 1)
        {
            return Result<ServiceBookingDto>.Invalid("That is the time it is already booked for.");
        }

        row.ProposedAt = req.ProposedAt;
        row.ProposedNote = Cap(Blank(req.Note), 300);
        row.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        var business = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => b.TradeName)
            .FirstOrDefaultAsync(ct) ?? "The provider";

        push.Enqueue(new PushNote(
            row.AccountId,
            $"New time offered: {row.ListingTitle}",
            PushQueue.Preview($"{business} asks to move it to {When(req.ProposedAt)}. Tap to accept or keep your time."),
            LinkFor(row),
            $"visit-{row.Id}"));

        return Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: true, ct));
    }

    public async Task<Result<ServiceBookingDto>> AnswerRescheduleAsync(
        Guid accountId, Guid bookingId, bool accept, CancellationToken ct)
    {
        var row = await db.ServiceBookings.FirstOrDefaultAsync(b => b.Id == bookingId && b.AccountId == accountId, ct);
        if (row is null)
        {
            return Result<ServiceBookingDto>.NotFound("That booking no longer exists.");
        }
        if (row.ProposedAt is null
            || row.Status is not (ServiceBookingStatus.Requested or ServiceBookingStatus.Confirmed))
        {
            return Result<ServiceBookingDto>.Invalid("There is no new time waiting for your answer.");
        }

        var now = DateTimeOffset.UtcNow;
        var offered = row.ProposedAt.Value;
        var ownerId = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == row.BusinessId)
            .Select(b => (Guid?)b.OwnerId)
            .FirstOrDefaultAsync(ct);

        if (accept)
        {
            if (offered <= now)
            {
                return Result<ServiceBookingDto>.Invalid("That time has already passed. Ask the provider for another.");
            }

            row.ScheduledAt = offered;
            // Both sides have now agreed a time, which is what confirmed means.
            row.Status = ServiceBookingStatus.Confirmed;
            // A reminder already sent was for the old time.
            row.ReminderSentAt = offered <= now.AddHours(VisitReminderDispatcher.HoursAhead) ? now : null;
        }

        row.ProposedAt = null;
        row.ProposedNote = null;
        row.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        if (ownerId is not null)
        {
            push.Enqueue(new PushNote(
                ownerId.Value,
                accept ? $"New time accepted: {row.ListingTitle}" : $"New time not accepted: {row.ListingTitle}",
                PushQueue.Preview(accept
                    ? $"{row.CustomerName} agreed to {When(row.ScheduledAt)}. It is confirmed."
                    : $"{row.CustomerName} would rather keep {When(row.ScheduledAt)}."),
                "/owner/service-bookings",
                $"visit-{row.Id}"));
        }

        return Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: false, ct));
    }

    public async Task<Result<ServiceBookingDto>> SetMeetingLinkAsync(
        Guid businessId, Guid bookingId, string? link, CancellationToken ct)
    {
        var row = await Owned(businessId, bookingId, ct);
        if (row is null)
        {
            return Result<ServiceBookingDto>.NotFound("That booking no longer exists.");
        }
        if (row.Status is not (ServiceBookingStatus.Requested or ServiceBookingStatus.Confirmed))
        {
            return Result<ServiceBookingDto>.Invalid("This booking is already closed.");
        }
        if (row.Place is not ("online" or "phone"))
        {
            return Result<ServiceBookingDto>.Invalid("A link is only for a session held online or by phone.");
        }

        var clean = Blank(link);
        if (clean is not null)
        {
            if (clean.Any(char.IsWhiteSpace) || !clean.Contains('.'))
            {
                return Result<ServiceBookingDto>.Invalid("Paste the full meeting link, for example https://meet.google.com/abc-defg-hij.");
            }
            if (!clean.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                && !clean.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                clean = "https://" + clean;
            }
            if (clean.Length > 400)
            {
                return Result<ServiceBookingDto>.Invalid("That link is too long.");
            }
        }

        var added = clean is not null && clean != row.MeetingLink;
        row.MeetingLink = clean;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        if (added)
        {
            push.Enqueue(new PushNote(
                row.AccountId,
                $"Link added: {row.ListingTitle}",
                PushQueue.Preview($"The link for {When(row.ScheduledAt)} is ready. Tap to open your booking."),
                LinkFor(row),
                $"visit-{row.Id}"));
        }

        return Result<ServiceBookingDto>.Success(await ToDtoAsync(row, forOwner: true, ct));
    }

    /* ------------------------- the people on the way ----------------------- */

    public async Task<Result<VisitJobDto>> JobAsync(string token, CancellationToken ct)
    {
        var found = await ByToken(token, track: false, ct);
        return found is null
            ? Result<VisitJobDto>.NotFound("This link is no longer in use.")
            : Result<VisitJobDto>.Success(await ToJobAsync(found.Value.Booking, found.Value.Member, ct));
    }

    public async Task<Result<VisitJobDto>> JobLocationAsync(
        string token, decimal lat, decimal lng, CancellationToken ct)
    {
        var found = await ByToken(token, track: true, ct);
        if (found is null)
        {
            return Result<VisitJobDto>.NotFound("This link is no longer in use.");
        }

        var (row, member) = found.Value;

        if (row.Status is not (ServiceBookingStatus.Confirmed or ServiceBookingStatus.OnTheWay))
        {
            return Result<VisitJobDto>.Invalid("This visit is over, so your location is no longer shared.");
        }
        if (!ValidPoint(lat, lng, optional: false))
        {
            return Result<VisitJobDto>.Invalid("That map position is not a real place.");
        }

        member.Lat = Round(lat);
        member.Lng = Round(lng);
        member.At = DateTimeOffset.UtcNow;

        // "Almost there" — told to the customer once, the first time anybody
        // on the visit comes within a few hundred metres of where they are
        // going: the customer themselves if they are sharing, else the pin.
        // "Reached" — the visit moves on by itself once anybody on it is
        // within a hundred metres, about the size of a building and its gate.
        var arriving = false;
        var reached = false;
        var destLat = row.CustomerLat ?? row.Lat;
        var destLng = row.CustomerLng ?? row.Lng;
        if (row.Status == ServiceBookingStatus.OnTheWay && destLat is { } dLat && destLng is { } dLng)
        {
            var metres = MetresBetween((double)member.Lat.Value, (double)member.Lng.Value, (double)dLat, (double)dLng);
            if (row.ArrivingNotifiedAt is null && metres <= ArrivingMetres)
            {
                row.ArrivingNotifiedAt = member.At;
                arriving = true;
            }
            if (row.ReachedAt is null && metres <= ReachedMetres)
            {
                row.ReachedAt = member.At;
                reached = true;
            }
        }

        await db.SaveChangesAsync(ct);

        if (reached)
        {
            NotifyReached(row, member.Name);
        }
        else if (arriving)
        {
            push.Enqueue(new PushNote(
                row.AccountId,
                $"{member.Name} is almost there",
                PushQueue.Preview($"A minute or two away, for {row.ListingTitle}."),
                $"/track/{row.Id}",
                $"visit-{row.Id}"));
        }

        return Result<VisitJobDto>.Success(await ToJobAsync(row, member, ct));
    }

    public async Task<Result<VisitJobDto>> JobProgressAsync(
        string token, string step, CancellationToken ct)
    {
        var found = await ByToken(token, track: true, ct);
        if (found is null)
        {
            return Result<VisitJobDto>.NotFound("This link is no longer in use.");
        }

        var (row, member) = found.Value;
        var refused = await MoveAsync(row, step, member.Name, ct);
        return refused is null
            ? Result<VisitJobDto>.Success(await ToJobAsync(row, member, ct))
            : Result<VisitJobDto>.Invalid(refused);
    }

    /* ------------------------------- plumbing ------------------------------ */

    /// <summary>The most people one visit can carry — a crew, not a workforce.</summary>
    private const int MaxTeam = 8;

    /// <summary>How close counts as "almost there".</summary>
    private const double ArrivingMetres = 300;

    /// <summary>How close counts as "reached" — phone GPS is good to a few tens of metres.</summary>
    private const double ReachedMetres = 100;

    /// <summary>Tells the customer that somebody is at the door.</summary>
    private void NotifyReached(ServiceBooking row, string who)
    {
        push.Enqueue(new PushNote(
            row.AccountId,
            $"{who} has reached your location",
            PushQueue.Preview($"For {row.ListingTitle}."),
            $"/track/{row.Id}",
            $"visit-{row.Id}"));
    }

    private static string NewToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    /// <summary>Straight-line distance over the ground, in metres.</summary>
    private static double MetresBetween(double lat1, double lng1, double lat2, double lng2)
    {
        const double EarthRadius = 6371000;
        static double Rad(double deg) => deg * Math.PI / 180;

        var dLat = Rad(lat2 - lat1);
        var dLng = Rad(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return 2 * EarthRadius * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>
    /// Setting out, reaching the door, or finishing. The same steps whether the
    /// owner presses the button or somebody on the visit does. Returns why not, or null.
    /// </summary>
    /// <param name="by">Who pressed it, when it was one of the people going.</param>
    private async Task<string?> MoveAsync(
        ServiceBooking row, string step, string? by, CancellationToken ct)
    {
        var who = by ?? row.AgentName ?? await db.Businesses.AsNoTracking()
            .Where(b => b.Id == row.BusinessId)
            .Select(b => b.TradeName)
            .FirstOrDefaultAsync(ct) ?? "The provider";

        switch ((step ?? "").Trim().ToLowerInvariant())
        {
            case "ontheway":
                if (row.Status == ServiceBookingStatus.OnTheWay)
                {
                    return null;
                }
                if (row.Status != ServiceBookingStatus.Confirmed)
                {
                    return "Only a confirmed booking can be started.";
                }
                if (!Travels(row))
                {
                    return "Nobody travels for this booking, so there is nothing to start. Mark it done when it is over.";
                }

                row.Status = ServiceBookingStatus.OnTheWay;
                row.UpdatedAt = DateTimeOffset.UtcNow;
                // Whatever the day-before reminder would have said is now out of date.
                row.ReminderSentAt ??= row.UpdatedAt;
                await db.SaveChangesAsync(ct);

                push.Enqueue(new PushNote(
                    row.AccountId,
                    $"{who} is on the way",
                    PushQueue.Preview($"For {row.ListingTitle}. Tap to follow them live on the map."),
                    $"/track/{row.Id}",
                    $"visit-{row.Id}"));
                return null;

            // For when the position cannot say so: no pin on the booking, or GPS off.
            case "reached":
                if (row.ReachedAt is not null)
                {
                    return null;
                }
                if (row.Status != ServiceBookingStatus.OnTheWay)
                {
                    return "Start the journey first, then mark it as reached.";
                }

                row.ReachedAt = DateTimeOffset.UtcNow;
                row.UpdatedAt = row.ReachedAt.Value;
                await db.SaveChangesAsync(ct);

                NotifyReached(row, who);
                return null;

            case "completed":
                if (row.Status == ServiceBookingStatus.Completed)
                {
                    return null;
                }
                if (row.Status is not (ServiceBookingStatus.Confirmed or ServiceBookingStatus.OnTheWay))
                {
                    return "Only a confirmed booking can be marked done.";
                }

                await CloseAsync(row, ServiceBookingStatus.Completed, ct);
                await db.SaveChangesAsync(ct);

                push.Enqueue(new PushNote(
                    row.AccountId,
                    $"Visit completed: {row.ListingTitle}",
                    Travels(row) ? "Location sharing has stopped on both sides." : "It has been marked as completed. Thank you.",
                    LinkFor(row),
                    $"visit-{row.Id}"));
                return null;

            default:
                return "Unknown step.";
        }
    }

    /// <summary>
    /// Ends a booking and forgets where everybody was: every link stops
    /// working and every position is wiped. A position is only ever kept for
    /// as long as it is useful to the visit it belongs to. The names of who
    /// went stay, as a record.
    /// </summary>
    private async Task CloseAsync(ServiceBooking row, ServiceBookingStatus status, CancellationToken ct)
    {
        row.Status = status;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        row.TrackToken = null;
        row.AgentLat = row.AgentLng = null;
        row.AgentAt = null;
        row.CustomerLat = row.CustomerLng = null;
        row.CustomerAt = null;

        foreach (var member in await db.ServiceBookingMembers
                     .Where(m => m.BookingId == row.Id)
                     .ToListAsync(ct))
        {
            member.TrackToken = null;
            member.Lat = member.Lng = null;
            member.At = null;
        }
    }

    private Task<ServiceBooking?> Owned(Guid businessId, Guid bookingId, CancellationToken ct) =>
        db.ServiceBookings.FirstOrDefaultAsync(
            b => b.Id == bookingId && b.BusinessId == businessId, ct);

    /// <summary>The person a link belongs to, and the visit they are on.</summary>
    private async Task<(ServiceBooking Booking, ServiceBookingMember Member)?> ByToken(
        string token, bool track, CancellationToken ct)
    {
        var clean = (token ?? "").Trim().ToLowerInvariant();
        if (clean.Length < 32)
        {
            return null;
        }

        var members = track ? db.ServiceBookingMembers : db.ServiceBookingMembers.AsNoTracking();
        var member = await members.FirstOrDefaultAsync(m => m.TrackToken == clean, ct);
        if (member is null)
        {
            return null;
        }

        var bookings = track ? db.ServiceBookings : db.ServiceBookings.AsNoTracking();
        var booking = await bookings.FirstOrDefaultAsync(b => b.Id == member.BookingId, ct);

        return booking is null ? null : (booking, member);
    }

    private Task<Guid?> OwnerOfAsync(Guid businessId, CancellationToken ct) =>
        db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => (Guid?)b.OwnerId)
            .FirstOrDefaultAsync(ct);

    private async Task<ServiceBookingDto> ToDtoAsync(
        ServiceBooking row, bool forOwner, CancellationToken ct) =>
        (await ToDtosAsync([row], forOwner, ct))[0];

    private async Task<IReadOnlyList<ServiceBookingDto>> ToDtosAsync(
        IReadOnlyList<ServiceBooking> rows, bool forOwner, CancellationToken ct)
    {
        var ids = rows.Select(r => r.BusinessId).Distinct().ToList();
        var businesses = await db.Businesses.AsNoTracking()
            .Where(b => ids.Contains(b.Id))
            .Select(b => new { b.Id, b.TradeName, b.Phone })
            .ToDictionaryAsync(b => b.Id, ct);

        var bookingIds = rows.Select(r => r.Id).ToList();
        var crews = (await db.ServiceBookingMembers.AsNoTracking()
                .Where(m => bookingIds.Contains(m.BookingId))
                .OrderByDescending(m => m.IsLead)
                .ThenBy(m => m.Id)
                .ToListAsync(ct))
            .ToLookup(m => m.BookingId);

        return rows.Select(b =>
        {
            businesses.TryGetValue(b.BusinessId, out var business);
            var crew = crews[b.Id].ToList();

            // Once the owner has said yes, the two sides may ring each other.
            var agreed = b.Status is ServiceBookingStatus.Confirmed
                or ServiceBookingStatus.OnTheWay
                or ServiceBookingStatus.Completed;

            // The customer watches the visit, not the working day around it:
            // nothing is shown until whoever is coming has actually set out.
            var showAgent = forOwner || b.Status == ServiceBookingStatus.OnTheWay;

            // The dot the customer follows: the lead if they are sharing,
            // otherwise whoever on the visit reported in most recently.
            var shown = crew.FirstOrDefault(m => m.IsLead && m.At is not null)
                        ?? crew.Where(m => m.At is not null).OrderByDescending(m => m.At).FirstOrDefault();

            return new ServiceBookingDto(
                b.Id,
                b.ListingId,
                b.ListingTitle,
                b.BusinessId,
                business?.TradeName ?? "",
                forOwner || agreed ? business?.Phone : null,
                b.AccountId,
                b.CustomerName,
                b.CustomerPhone,
                b.Address,
                b.Lat,
                b.Lng,
                b.ScheduledAt,
                b.Status.ToString().ToLowerInvariant(),
                b.Note,
                b.OwnerNote,
                b.AgentName,
                forOwner || agreed ? b.AgentPhone : null,
                // Each person going has a link of their own now; see Team.
                null,
                showAgent && shown is not null ? Point(shown.Lat, shown.Lng, shown.At) : null,
                Point(b.CustomerLat, b.CustomerLng, b.CustomerAt),
                b.CreatedAt)
            {
                Purpose = b.Purpose,
                Place = b.Purpose is null ? null : b.Place ?? "customer",
                CourseName = b.CourseName,
                BatchName = b.BatchName,
                StudentName = b.StudentName,
                ParentName = b.ParentName,
                Visitors = b.Visitors,
                MeetingLink = b.MeetingLink,
                ProposedAt = b.ProposedAt,
                ProposedNote = b.ProposedNote,
                AdvanceAmount = b.AdvanceAmount,
                AdvancePaid = b.AdvancePaidAt is not null,
                AdvanceMethod = b.AdvanceMethod,
                AdvanceRef = b.AdvanceRef,
                AdvanceReceiptUrl = b.AdvanceReceiptUrl,
                AdvancePaidAt = b.AdvancePaidAt,
                AdvanceInvoiceId = forOwner ? b.AdvanceInvoiceId : null,
                ReachedAt = b.ReachedAt,
                Team = crew
                    .Select(m => new VisitMemberDto(
                        m.Id,
                        m.TeamMemberId,
                        m.Name,
                        forOwner || agreed ? m.Phone : null,
                        m.Role,
                        m.IsLead,
                        forOwner ? m.TrackToken : null,
                        showAgent ? Point(m.Lat, m.Lng, m.At) : null))
                    .ToList()
            };
        }).ToList();
    }

    private async Task<VisitJobDto> ToJobAsync(
        ServiceBooking b, ServiceBookingMember me, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking()
            .Where(x => x.Id == b.BusinessId)
            .Select(x => x.TradeName)
            .FirstOrDefaultAsync(ct) ?? "";

        var others = await db.ServiceBookingMembers.AsNoTracking()
            .Where(m => m.BookingId == b.Id && m.Id != me.Id)
            .OrderByDescending(m => m.IsLead)
            .ThenBy(m => m.Id)
            .Select(m => m.Name)
            .ToListAsync(ct);

        return new VisitJobDto(
            b.ListingTitle,
            business,
            me.Name,
            b.CustomerName,
            b.CustomerPhone,
            b.Address,
            b.Lat,
            b.Lng,
            b.ScheduledAt,
            b.Status.ToString().ToLowerInvariant(),
            b.Note,
            Point(b.CustomerLat, b.CustomerLng, b.CustomerAt),
            me.At)
        {
            Teammates = others,
            ReachedAt = b.ReachedAt
        };
    }

    private static LivePointDto? Point(decimal? lat, decimal? lng, DateTimeOffset? at) =>
        lat is { } la && lng is { } lo && at is { } when ? new LivePointDto(la, lo, when) : null;

    private static bool ValidPoint(decimal? lat, decimal? lng, bool optional)
    {
        if (lat is null && lng is null)
        {
            return optional;
        }
        return lat is >= -90 and <= 90 && lng is >= -180 and <= 180;
    }

    /// <summary>Six decimal places is about ten centimetres — and what the column holds.</summary>
    private static decimal Round(decimal v) => Math.Round(v, 6);

    private static readonly TimeSpan Ist = TimeSpan.FromHours(5.5);

    /// <summary>"7 Oct, 10:30 AM", in Indian time — where every visit takes place.</summary>
    internal static string When(DateTimeOffset at) =>
        at.ToOffset(Ist).ToString("d MMM, h:mm tt", CultureInfo.InvariantCulture);

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string? Cap(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}

/// <summary>
/// Reminds both sides the day before a confirmed visit: the customer that
/// somebody is coming, the owner that somebody is expecting them.
///
/// "The day before" is taken as "once it is within 24 hours", checked every
/// few minutes, so a 10 am visit is announced at 10 am the day before rather
/// than at whatever hour a nightly job happens to run. A visit booked and
/// confirmed inside that window is not reminded twice — the confirmation
/// already said when.
/// </summary>
public sealed class VisitReminderDispatcher(
    IServiceScopeFactory scopes,
    PushQueue push,
    ILogger<VisitReminderDispatcher> log) : BackgroundService
{
    public const int HoursAhead = 24;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Let the API finish starting (and the database patches run) first.
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        do
        {
            try
            {
                await RunRoundAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // A reminder is a courtesy; a failed round must not stop the next.
                log.LogWarning(ex, "Visit reminders failed this round.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunRoundAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstateHubContext>();

        var now = DateTimeOffset.UtcNow;
        var until = now.AddHours(HoursAhead);

        // Admission interviews are reminded about the same way, a day ahead.
        await EducationApplicationService.RemindInterviewsAsync(db, push, now, HoursAhead, ct);

        var due = await db.ServiceBookings
            .Where(b => b.Status == ServiceBookingStatus.Confirmed
                && b.ReminderSentAt == null
                && b.ScheduledAt > now
                && b.ScheduledAt <= until)
            .ToListAsync(ct);

        if (due.Count == 0)
        {
            return;
        }

        var businessIds = due.Select(b => b.BusinessId).Distinct().ToList();
        var businesses = await db.Businesses.AsNoTracking()
            .Where(b => businessIds.Contains(b.Id))
            .Select(b => new { b.Id, b.OwnerId, b.TradeName })
            .ToDictionaryAsync(b => b.Id, ct);

        foreach (var b in due)
        {
            businesses.TryGetValue(b.BusinessId, out var business);
            var when = ServiceBookingService.When(b.ScheduledAt);
            var who = b.AgentName ?? business?.TradeName ?? "The provider";

            push.Enqueue(new PushNote(
                b.AccountId,
                $"Reminder: {b.ListingTitle} tomorrow",
                PushQueue.Preview(ServiceBookingService.ReminderText(b, who)),
                ServiceBookingService.LinkFor(b),
                $"visit-remind-{b.Id}"));

            if (business is not null)
            {
                push.Enqueue(new PushNote(
                    business.OwnerId,
                    $"Visit tomorrow: {b.ListingTitle}",
                    PushQueue.Preview(ServiceBookingService.Travels(b)
                        ? $"{b.CustomerName}, {when}, at {b.Address}."
                          + (b.AgentName is null ? " Nobody has been appointed yet." : $" {b.AgentName} is going.")
                        : $"{b.CustomerName}, {when}"
                          + (b.Place == "provider" ? ", at your place." : b.Place == "phone" ? ", by phone." : ", online.")),
                    "/owner/service-bookings",
                    $"visit-remind-{b.Id}"));
            }

            b.ReminderSentAt = now;
        }

        await db.SaveChangesAsync(ct);
    }
}
