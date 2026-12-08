using EstateHub.BusinessLayer.Interfaces;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Booking a service for a day and time, the owner's side of it, and the live
/// position of whoever is on the way.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/service-bookings")]
[Authorize]
public class ServiceBookingsController(
    IServiceBookingService bookings,
    IBusinessResolver businesses,
    ISubscriptionService subscriptions) : ApiControllerBase
{
    /* --------------------------------- user -------------------------------- */

    [HttpPost]
    public async Task<ActionResult<ServiceBookingDto>> Create(
        CreateServiceBookingRequest req, CancellationToken ct)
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

    /// <summary>A campus visit, a demo class or a counselling session with an education provider.</summary>
    [HttpPost("education")]
    public async Task<ActionResult<ServiceBookingDto>> CreateEducation(
        CreateEducationBookingRequest req, CancellationToken ct)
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

        return Render(await bookings.CreateEducationAsync(AccountId.Value, req, ct));
    }

    /// <summary>The customer accepts, or does not accept, a new time the provider offered.</summary>
    [HttpPost("reschedule/answer")]
    public async Task<ActionResult<ServiceBookingDto>> AnswerReschedule(
        AnswerRescheduleRequest req, CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Render(await bookings.AnswerRescheduleAsync(AccountId.Value, req.BookingId, req.Accept, ct));

    [HttpGet("mine")]
    public async Task<ActionResult<IEnumerable<ServiceBookingDto>>> Mine(CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Ok(await bookings.MineAsync(AccountId.Value, ct));

    /// <summary>One booking, read again every few seconds by the tracking screen.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ServiceBookingDto>> Get(Guid id, CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Render(await bookings.GetAsync(AccountId.Value, id, ct));

    [HttpPost("cancel")]
    public async Task<ActionResult<ServiceBookingDto>> Cancel(
        ServiceBookingIdRequest req, CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Render(await bookings.CancelAsync(AccountId.Value, req.BookingId, ct));

    /// <summary>The user's own position, shared by choice. Send no coordinates to stop.</summary>
    [HttpPost("share-location")]
    public async Task<ActionResult<ServiceBookingDto>> ShareLocation(
        ShareVisitLocationRequest req, CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Render(await bookings.ShareLocationAsync(
                AccountId.Value, req.BookingId, req.Lat, req.Lng, ct));

    /* ------------------------------ the advance ---------------------------- */

    /// <summary>How much the advance is, and the owner's UPI / QR / bank details.</summary>
    [HttpGet("{id:guid}/advance")]
    public async Task<ActionResult<ServiceAdvanceInfoDto>> Advance(Guid id, CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Render(await bookings.AdvanceInfoAsync(AccountId.Value, id, ct));

    /// <summary>
    /// The transaction id and the receipt screenshot, after paying the owner
    /// directly. Marks the advance paid and raises the owner's bill for it.
    /// </summary>
    [HttpPost("pay-advance")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<ActionResult<ServiceBookingDto>> PayAdvance(
        [FromForm] Guid bookingId,
        [FromForm] string? method,
        [FromForm] string? reference,
        IFormFile file,
        CancellationToken ct)
    {
        if (AccountId is not { } accountId)
        {
            return Unauthorized();
        }
        // Advances are paid through CorHub's Razorpay now (POST api/payments/owner/order).
        if (accountId != Guid.Empty)
        {
            return BadRequest(new { error = "Payments are made online through Razorpay now. Press Pay on the screen — UPI, cards, net banking and wallets all work there." });
        }
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "Upload the screenshot of your payment receipt." });
        }
        if (file.Length > 10 * 1024 * 1024)
        {
            return BadRequest(new { error = "That image is over 10 MB. Upload a normal screenshot." });
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);

        return Render(await bookings.PayAdvanceAsync(
            accountId,
            bookingId,
            method ?? "upi",
            reference ?? "",
            buffer.ToArray(),
            file.FileName ?? "receipt.png",
            file.ContentType ?? "image/png",
            ct));
    }

    /* --------------------------------- owner ------------------------------- */

    [HttpGet("owner")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<IEnumerable<ServiceBookingDto>>> ForOwner(CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        return businessId is null
            ? Ok(Array.Empty<ServiceBookingDto>())
            : Ok(await bookings.ForBusinessAsync(businessId.Value, ct));
    }

    [HttpPost("owner/decide")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<ServiceBookingDto>> Decide(
        DecideServiceBookingRequest req, CancellationToken ct) =>
        Render(await bookings.DecideAsync(await CallerAsync(ct) ?? Guid.Empty, req, ct));

    /// <summary>Says who will go, and returns the private link they share their position from.</summary>
    [HttpPost("owner/assign")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<ServiceBookingDto>> Assign(
        AssignVisitRequest req, CancellationToken ct) =>
        Render(await bookings.AssignAsync(await CallerAsync(ct) ?? Guid.Empty, req, ct));

    [HttpPost("owner/progress")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<ServiceBookingDto>> Progress(
        VisitProgressRequest req, CancellationToken ct) =>
        Render(await bookings.ProgressAsync(
            await CallerAsync(ct) ?? Guid.Empty, req.BookingId, req.Step, ct));

    /// <summary>Offers the customer a different day or time. Nothing moves until they accept.</summary>
    [HttpPost("owner/reschedule")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<ServiceBookingDto>> Reschedule(
        RescheduleBookingRequest req, CancellationToken ct) =>
        Render(await bookings.RescheduleAsync(await CallerAsync(ct) ?? Guid.Empty, req, ct));

    /// <summary>Adds, changes or clears the link for a session held online or by phone.</summary>
    [HttpPost("owner/link")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<ServiceBookingDto>> MeetingLink(
        MeetingLinkRequest req, CancellationToken ct) =>
        Render(await bookings.SetMeetingLinkAsync(
            await CallerAsync(ct) ?? Guid.Empty, req.BookingId, req.Link, ct));

    /* ------------------------- the person on the way ----------------------- */

    /*
     * Open to anyone holding the link. The token is 48 random characters, it
     * reaches one job, and it is thrown away when the job ends or somebody
     * else is appointed.
     */

    [HttpGet("job/{token}")]
    [AllowAnonymous]
    public async Task<ActionResult<VisitJobDto>> Job(string token, CancellationToken ct) =>
        Render(await bookings.JobAsync(token, ct));

    [HttpPost("job/location")]
    [AllowAnonymous]
    public async Task<ActionResult<VisitJobDto>> JobLocation(
        VisitJobLocationRequest req, CancellationToken ct) =>
        Render(await bookings.JobLocationAsync(req.Token, req.Lat, req.Lng, ct));

    [HttpPost("job/progress")]
    [AllowAnonymous]
    public async Task<ActionResult<VisitJobDto>> JobProgress(
        VisitJobProgressRequest req, CancellationToken ct) =>
        Render(await bookings.JobProgressAsync(req.Token, req.Step, ct));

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
