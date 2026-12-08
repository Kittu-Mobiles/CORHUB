using EstateHub.BusinessLayer.Interfaces;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Booking a bed in a PG, hostel or shared room, with the advance paid straight
/// to the owner by UPI, QR or bank transfer — and the owner's side of it.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/bookings")]
[Authorize]
public class BookingsController(
    IRoomBookingService bookings,
    IBusinessResolver businesses,
    ISubscriptionService subscriptions) : ApiControllerBase
{
    /* --------------------------------- user -------------------------------- */

    /// <summary>The owner's UPI / QR / bank details for one room, and the deposit.</summary>
    [HttpGet("rooms/{roomId:guid}/pay-info")]
    public async Task<ActionResult<BookingPayInfoDto>> PayInfo(Guid roomId, CancellationToken ct) =>
        Render(await bookings.PayInfoAsync(roomId, ct));

    /// <summary>Books a bed after the advance has been paid. The bed is held at once.</summary>
    [HttpPost]
    public async Task<ActionResult<RoomBookingDto>> Create(
        CreateRoomBookingRequest req, CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized();
        }

        // A customer on the free trial can look, not book. Ask for a plan.
        var blocked = await subscriptions.UserBlockedFromActingAsync(AccountId, ct);
        if (blocked is not null)
        {
            return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked, needPlan = true });
        }

        return Render(await bookings.CreateAsync(AccountId.Value, req, ct));
    }

    /// <summary>Everything this person has booked, newest first.</summary>
    [HttpGet("mine")]
    public async Task<ActionResult<IEnumerable<RoomBookingDto>>> Mine(CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Ok(await bookings.MineAsync(AccountId.Value, ct));

    [HttpPost("cancel")]
    public async Task<ActionResult<RoomBookingDto>> Cancel(BookingIdRequest req, CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Render(await bookings.CancelAsync(AccountId.Value, req.BookingId, ct));

    /* --------------------------------- owner ------------------------------- */

    /// <summary>Bookings for this owner's rooms. Waiting ones first.</summary>
    [HttpGet("owner")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<IEnumerable<RoomBookingDto>>> ForOwner(CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        return businessId is null
            ? Ok(Array.Empty<RoomBookingDto>())
            : Ok(await bookings.ForBusinessAsync(businessId.Value, ct));
    }

    /// <summary>Confirm (money received) or reject a booking.</summary>
    [HttpPost("owner/decide")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<RoomBookingDto>> Decide(DecideBookingRequest req, CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        return Render(await bookings.DecideAsync(businessId ?? Guid.Empty, req, IsSuperAdmin, ct));
    }

    /// <summary>The owner's UPI ID, QR code and bank details.</summary>
    [HttpGet("owner/payout")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<PayoutDto>> Payout(CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        return businessId is null
            ? Ok(new PayoutDto(null, null, null, null, null, null, null, false, false))
            : Ok(await bookings.PayoutAsync(businessId.Value, ct));
    }

    [HttpPost("owner/payout")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<PayoutDto>> SavePayout(SavePayoutRequest req, CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        if (businessId is null)
        {
            return BadRequest(new { error = "Fill in your business profile first." });
        }

        var result = await bookings.SavePayoutAsync(businessId.Value, req, ct);
        return result.Ok ? Ok(result.Value) : BadRequest(new { error = result.Error });
    }

    /* ------------------------------- plumbing ------------------------------ */

    private Task<Guid?> CallerAsync(CancellationToken ct) =>
        businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);

    private ActionResult<T> Render<T>(Result<T> result) =>
        result.Ok
            ? Ok(result.Value)
            : result.Code switch
            {
                ResultCode.NotFound => NotFound(new { error = result.Error }),
                ResultCode.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.Error }),
                _ => BadRequest(new { error = result.Error })
            };
}
