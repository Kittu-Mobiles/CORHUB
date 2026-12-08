using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// Booking a bed and paying the advance straight to the owner.
///
/// The platform never touches the money: the user pays the owner's UPI ID, QR
/// code or bank account from their own app, then reports the transaction id
/// here. The bed is held from that moment; the owner checks their account and
/// confirms or rejects.
/// </summary>
public interface IRoomBookingService
{
    /* ------------------------------ owner setup ---------------------------- */

    Task<PayoutDto> PayoutAsync(Guid businessId, CancellationToken ct);

    Task<Result<PayoutDto>> SavePayoutAsync(
        Guid businessId, SavePayoutRequest req, CancellationToken ct);

    /* --------------------------------- user -------------------------------- */

    /// <summary>The owner's payment details for one room, for the booking screen.</summary>
    Task<Result<BookingPayInfoDto>> PayInfoAsync(Guid roomId, CancellationToken ct);

    /// <summary>The advance a booking will cost, after the same checks a booking makes.</summary>
    Task<Result<OwnerChargeQuote>> QuoteAsync(Guid accountId, CreateRoomBookingRequest req, CancellationToken ct);

    /// <summary>Books the bed once Razorpay has confirmed the advance.</summary>
    Task<Result<RoomBookingDto>> CreatePaidAsync(
        Guid accountId, CreateRoomBookingRequest req, string razorpayRef, CancellationToken ct);

    Task<Result<RoomBookingDto>> CreateAsync(
        Guid accountId, CreateRoomBookingRequest req, CancellationToken ct);

    Task<IReadOnlyList<RoomBookingDto>> MineAsync(Guid accountId, CancellationToken ct);

    /// <summary>Calls off a booking the owner has not confirmed yet. Frees the bed.</summary>
    Task<Result<RoomBookingDto>> CancelAsync(Guid accountId, Guid bookingId, CancellationToken ct);

    /* --------------------------------- owner ------------------------------- */

    Task<IReadOnlyList<RoomBookingDto>> ForBusinessAsync(Guid businessId, CancellationToken ct);

    /// <summary>Confirms (money received) or rejects a booking. Rejecting frees the bed.</summary>
    Task<Result<RoomBookingDto>> DecideAsync(
        Guid businessId, DecideBookingRequest req, bool isSuperAdmin, CancellationToken ct);
}
