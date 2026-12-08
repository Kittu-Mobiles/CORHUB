using System.Text.RegularExpressions;

using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="IRoomBookingService"/>
public partial class RoomBookingService(EstateHubContext db, PushQueue? push = null) : IRoomBookingService
{
    /* ------------------------------ owner setup ---------------------------- */

    public async Task<PayoutDto> PayoutAsync(Guid businessId, CancellationToken ct)
    {
        var row = await db.BusinessPayouts.AsNoTracking()
            .FirstOrDefaultAsync(p => p.BusinessId == businessId, ct);
        return ToDto(row);
    }

    [GeneratedRegex(@"^[a-zA-Z0-9.\-_]{2,256}@[a-zA-Z]{2,64}$")]
    private static partial Regex UpiPattern();

    [GeneratedRegex(@"^[A-Z]{4}0[A-Z0-9]{6}$")]
    private static partial Regex IfscPattern();

    public async Task<Result<PayoutDto>> SavePayoutAsync(
        Guid businessId, SavePayoutRequest req, CancellationToken ct)
    {
        var upi = Blank(req.UpiId);
        var account = Blank(req.BankAccount)?.Replace(" ", "");
        var ifsc = Blank(req.BankIfsc)?.ToUpperInvariant();

        if (upi is not null && !UpiPattern().IsMatch(upi))
        {
            return Result<PayoutDto>.Invalid("That UPI ID does not look right. It looks like name@okaxis.");
        }
        if (account is not null && (account.Length < 6 || account.Length > 20 || !account.All(char.IsDigit)))
        {
            return Result<PayoutDto>.Invalid("A bank account number is 6 to 20 digits.");
        }
        if (ifsc is not null && !IfscPattern().IsMatch(ifsc))
        {
            return Result<PayoutDto>.Invalid("That IFSC does not look right. It is 11 characters, like SBIN0001234.");
        }
        if ((account is null) != (ifsc is null))
        {
            return Result<PayoutDto>.Invalid("For bank transfers, fill in both the account number and the IFSC.");
        }

        var row = await db.BusinessPayouts.FirstOrDefaultAsync(p => p.BusinessId == businessId, ct);
        if (row is null)
        {
            row = new BusinessPayout { BusinessId = businessId };
            db.BusinessPayouts.Add(row);
        }

        row.UpiId = upi;
        row.UpiName = Cap(Blank(req.UpiName), 120);
        row.QrUrl = Blank(req.QrUrl) is { } qr ? MediaCleanup.Normalise(qr).Url : null;
        row.BankHolder = Cap(Blank(req.BankHolder), 120);
        row.BankAccount = account;
        row.BankIfsc = ifsc;
        row.BankName = Cap(Blank(req.BankName), 120);
        row.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return Result<PayoutDto>.Success(ToDto(row));
    }

    /* --------------------------------- user -------------------------------- */

    public async Task<Result<BookingPayInfoDto>> PayInfoAsync(Guid roomId, CancellationToken ct)
    {
        var room = await db.RoomListings.AsNoTracking()
            .Include(r => r.Business)
            .FirstOrDefaultAsync(r => r.Id == roomId, ct);

        if (room is null || room.State != ListingState.Live)
        {
            return Result<BookingPayInfoDto>.NotFound("That room is no longer listed.");
        }

        var payee = PayoutDto.Hidden;
        // Paid through CorHub's Razorpay, so the owner's own UPI details are
        // not needed for the user to pay — only for CorHub to pay the owner.
        var canBook = true;

        return Result<BookingPayInfoDto>.Success(new BookingPayInfoDto(
            room.Id,
            room.Title,
            room.Business?.TradeName ?? "",
            room.Deposit is > 0 ? room.Deposit : null,
            payee,
            canBook,
            canBook
                ? null
                : "This owner has not added UPI or bank details yet, so the advance cannot be paid here. Message them instead."));
    }

    public Task<Result<RoomBookingDto>> CreateAsync(
        Guid accountId, CreateRoomBookingRequest req, CancellationToken ct) =>
        CreateCoreAsync(accountId, req, null, false, ct);

    /// <summary>
    /// What the advance for this booking will be, after every check a booking
    /// makes — asked before the Razorpay checkout opens.
    /// </summary>
    public async Task<Result<OwnerChargeQuote>> QuoteAsync(
        Guid accountId, CreateRoomBookingRequest req, CancellationToken ct)
    {
        var check = await CreateCoreAsync(accountId, req, null, true, ct);
        if (!check.Ok)
        {
            return Result<OwnerChargeQuote>.Invalid(check.Error ?? "That bed cannot be booked.");
        }

        var room = await db.RoomListings.AsNoTracking().Include(r => r.Beds)
            .FirstAsync(r => r.Id == req.RoomId, ct);
        var bed = room.Beds.First(b => b.Id == req.BedId);
        var amount = AdvanceFor(room, bed.Rent ?? room.RentPerBed);
        if (amount <= 0)
        {
            return Result<OwnerChargeQuote>.Invalid("This room has no advance to pay. Message the owner instead.");
        }
        return Result<OwnerChargeQuote>.Success(new OwnerChargeQuote(
            room.BusinessId, amount, $"Advance — {bed.Label}, {room.Title}"));
    }

    /// <summary>Books the bed once Razorpay has confirmed the advance.</summary>
    public Task<Result<RoomBookingDto>> CreatePaidAsync(
        Guid accountId, CreateRoomBookingRequest req, string razorpayRef, CancellationToken ct) =>
        CreateCoreAsync(accountId, req, razorpayRef, false, ct);

    private async Task<Result<RoomBookingDto>> CreateCoreAsync(
        Guid accountId, CreateRoomBookingRequest req, string? razorpayRef, bool quoteOnly, CancellationToken ct)
    {
        var room = await db.RoomListings
            .Include(r => r.Beds)
            .Include(r => r.Business)
            .Include(r => r.City)
            .Include(r => r.Images)
            .FirstOrDefaultAsync(r => r.Id == req.RoomId, ct);

        if (room is null || room.State != ListingState.Live)
        {
            return Result<RoomBookingDto>.NotFound("That room is no longer listed.");
        }
        if (room.Business?.OwnerId == accountId)
        {
            return Result<RoomBookingDto>.Invalid("This is your own room, so you cannot book it.");
        }

        var bed = room.Beds.FirstOrDefault(b => b.Id == req.BedId);
        if (bed is null)
        {
            return Result<RoomBookingDto>.NotFound("That bed is no longer in this room.");
        }
        if (bed.Status != BedStatus.Available)
        {
            return Result<RoomBookingDto>.Invalid("Sorry — somebody has just taken that bed. Pick another one.");
        }

        var name = Blank(req.GuestName);
        if (name is null || name.Length < 2)
        {
            return Result<RoomBookingDto>.Invalid("Enter the name of the person moving in.");
        }
        var phone = Blank(req.GuestPhone);
        if (phone is null || phone.Count(char.IsDigit) < 10)
        {
            return Result<RoomBookingDto>.Invalid("Enter a 10-digit phone number the owner can call.");
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5.5));
        if (req.MoveInDate < today.AddDays(-1) || req.MoveInDate > today.AddDays(180))
        {
            return Result<RoomBookingDto>.Invalid("Pick a move-in date between today and six months from now.");
        }

        if (quoteOnly)
        {
            return Result<RoomBookingDto>.Success(null!);
        }

        // Every advance is paid online through CorHub's Razorpay (26 Nov 2026);
        // CorHub then pays the owner. Paying the owner directly is no longer offered.
        if (razorpayRef is null)
        {
            return Result<RoomBookingDto>.Invalid(
                "Advances are paid online through Razorpay now. Press Pay on the booking screen.");
        }
        var method = "razorpay";
        var reference = razorpayRef;

        var rent = bed.Rent ?? room.RentPerBed;
        var booking = new RoomBooking
        {
            RoomListingId = room.Id,
            BedId = bed.Id,
            BedLabel = bed.Label,
            BusinessId = room.BusinessId,
            AccountId = accountId,
            GuestName = Cap(name, 120)!,
            GuestPhone = Cap(phone, 24)!,
            MoveInDate = req.MoveInDate,
            MonthlyRent = rent,
            AdvanceAmount = AdvanceFor(room, rent),
            Status = RoomBookingStatus.PaymentSubmitted,
            PaymentMethod = method,
            PaymentRef = reference,
            Note = Cap(Blank(req.Note), 500)
        };
        db.RoomBookings.Add(booking);

        // Held from now on, so nobody else can book it while the owner checks.
        bed.Status = BedStatus.Reserved;
        bed.OccupantName = Cap(name, 120);
        bed.OccupantPhone = Cap(phone, 24);
        bed.OccupiedFrom = req.MoveInDate;
        bed.AvailableFrom = null;
        bed.UpdatedAt = DateTimeOffset.UtcNow;
        room.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);

        // The bed is held and an advance is waiting to be checked.
        if (room.Business is { } host)
        {
            push?.Enqueue(new PushNote(
                host.OwnerId,
                $"New room booking: {room.Title}",
                PushQueue.Preview(
                    $"{booking.GuestName} booked {booking.BedLabel} and paid the ₹{booking.AdvanceAmount:0.##} advance "
                    + "online through CorHub. Confirm the booking — CorHub sends you the money."),
                "/owner/bookings",
                $"room-booking-{booking.Id}"));
        }

        return Result<RoomBookingDto>.Success(ToDto(booking, room));
    }

    public async Task<IReadOnlyList<RoomBookingDto>> MineAsync(Guid accountId, CancellationToken ct)
    {
        var rows = await Full.AsNoTracking()
            .Where(b => b.AccountId == accountId)
            .OrderByDescending(b => b.CreatedAt)
            .ToListAsync(ct);
        return rows.Select(b => ToDto(b, b.Room)).ToList();
    }

    public async Task<Result<RoomBookingDto>> CancelAsync(
        Guid accountId, Guid bookingId, CancellationToken ct)
    {
        var booking = await Full.FirstOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null || booking.AccountId != accountId)
        {
            return Result<RoomBookingDto>.NotFound("That booking no longer exists.");
        }
        if (booking.Status != RoomBookingStatus.PaymentSubmitted)
        {
            return Result<RoomBookingDto>.Invalid(
                "Only a booking the owner has not confirmed yet can be cancelled here. Message the owner.");
        }

        booking.Status = RoomBookingStatus.Cancelled;
        booking.UpdatedAt = DateTimeOffset.UtcNow;
        booking.DecidedAt = DateTimeOffset.UtcNow;
        await FreeBedAsync(booking, ct);

        await db.SaveChangesAsync(ct);

        if (booking.Room?.Business is { } host)
        {
            push?.Enqueue(new PushNote(
                host.OwnerId,
                $"Room booking cancelled: {booking.Room.Title}",
                PushQueue.Preview($"{booking.GuestName} cancelled {booking.BedLabel}. The bed is free again."),
                "/owner/bookings",
                $"room-booking-{booking.Id}"));
        }

        return Result<RoomBookingDto>.Success(ToDto(booking, booking.Room));
    }

    /* --------------------------------- owner ------------------------------- */

    public async Task<IReadOnlyList<RoomBookingDto>> ForBusinessAsync(Guid businessId, CancellationToken ct)
    {
        var rows = await Full.AsNoTracking()
            .Where(b => b.BusinessId == businessId)
            .ToListAsync(ct);

        // Waiting for a decision first, then newest.
        return rows
            .OrderBy(b => b.Status == RoomBookingStatus.PaymentSubmitted ? 0 : 1)
            .ThenByDescending(b => b.CreatedAt)
            .Select(b => ToDto(b, b.Room))
            .ToList();
    }

    public async Task<Result<RoomBookingDto>> DecideAsync(
        Guid businessId, DecideBookingRequest req, bool isSuperAdmin, CancellationToken ct)
    {
        var booking = await Full.FirstOrDefaultAsync(b => b.Id == req.BookingId, ct);
        if (booking is null || (!isSuperAdmin && booking.BusinessId != businessId))
        {
            return Result<RoomBookingDto>.NotFound("That booking no longer exists.");
        }
        if (booking.Status != RoomBookingStatus.PaymentSubmitted)
        {
            return Result<RoomBookingDto>.Invalid("This booking has already been decided.");
        }

        var note = Cap(Blank(req.Note), 500);
        if (!req.Accept && note is null)
        {
            return Result<RoomBookingDto>.Invalid(
                "Say why — for example, the payment has not arrived. The person who booked sees this.");
        }

        booking.Status = req.Accept ? RoomBookingStatus.Confirmed : RoomBookingStatus.Rejected;
        booking.OwnerNote = note;
        booking.DecidedAt = DateTimeOffset.UtcNow;
        booking.UpdatedAt = DateTimeOffset.UtcNow;

        if (!req.Accept)
        {
            await FreeBedAsync(booking, ct);
        }

        await db.SaveChangesAsync(ct);

        var place = booking.Room?.Title ?? "your room";
        push?.Enqueue(new PushNote(
            booking.AccountId,
            req.Accept ? $"Booking confirmed: {place}" : $"Booking not confirmed: {place}",
            PushQueue.Preview(req.Accept
                ? note ?? $"{booking.BedLabel} is yours. Call the owner to arrange your move-in."
                : note ?? "The owner could not confirm this booking."),
            "/bookings",
            $"room-booking-{booking.Id}"));

        return Result<RoomBookingDto>.Success(ToDto(booking, booking.Room));
    }

    /* -------------------------------- helpers ------------------------------ */

    private IQueryable<RoomBooking> Full => db.RoomBookings
        .Include(b => b.Room).ThenInclude(r => r!.Business)
        .Include(b => b.Room).ThenInclude(r => r!.City)
        .Include(b => b.Room).ThenInclude(r => r!.Images);

    /// <summary>
    /// The advance: the room's deposit when the owner has set one, otherwise
    /// one month's rent for the bed.
    /// </summary>
    private static decimal AdvanceFor(RoomListing room, decimal rent) =>
        room.Deposit is > 0 ? room.Deposit.Value : rent;

    /// <summary>
    /// Puts the bed back on offer — but only if it is still held for this
    /// booking. An owner who has since let it to somebody else keeps that.
    /// </summary>
    private async Task FreeBedAsync(RoomBooking booking, CancellationToken ct)
    {
        var bed = await db.RoomBeds.FirstOrDefaultAsync(b => b.Id == booking.BedId, ct);
        if (bed is null || bed.Status != BedStatus.Reserved || bed.OccupantName != booking.GuestName)
        {
            return;
        }

        bed.Status = BedStatus.Available;
        bed.OccupantName = null;
        bed.OccupantPhone = null;
        bed.OccupiedFrom = null;
        bed.AvailableFrom = null;
        bed.UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static PayoutDto ToDto(BusinessPayout? p) => new(
        p?.UpiId,
        p?.UpiName,
        p?.QrUrl,
        p?.BankHolder,
        p?.BankAccount,
        p?.BankIfsc,
        p?.BankName,
        UpiOn: p is not null && (p.UpiId is not null || p.QrUrl is not null),
        BankOn: p is not null && p.BankAccount is not null && p.BankIfsc is not null);

    private static RoomBookingDto ToDto(RoomBooking b, RoomListing? room) => new(
        b.Id,
        b.RoomListingId,
        room?.Title ?? "Room",
        room?.PropertyName,
        room?.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(),
        room?.City?.Name ?? room?.CityId ?? "",
        room?.Locality,
        b.BedId,
        b.BedLabel,
        b.BusinessId,
        room?.Business?.TradeName ?? "",
        b.Status == RoomBookingStatus.Confirmed ? room?.Business?.Phone : null,
        b.AccountId,
        b.GuestName,
        b.GuestPhone,
        b.MoveInDate,
        b.MonthlyRent,
        b.AdvanceAmount,
        b.Status.ToString().ToLowerInvariant(),
        b.PaymentMethod,
        b.PaymentRef,
        b.Note,
        b.OwnerNote,
        b.CreatedAt,
        b.DecidedAt);

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string? Cap(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}
