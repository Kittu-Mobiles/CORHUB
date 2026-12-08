using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Rooms let by the bed — PGs, hostels, shared flats.
///
/// The unit is a bed. A room with three beds and two taken stays listed and
/// shows one going, which is what somebody looking for a place needs to see.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/rooms")]
public class RoomsController(
    IRoomService rooms,
    IBusinessResolver businesses,
    IContactRequestService contacts,
    ISubscriptionService subscriptions) : ApiControllerBase
{
    /// <summary>
    /// Blanks the owner's number out of every room this caller has not been let
    /// through to. See <see cref="ContactMask"/> for why the template cannot be
    /// trusted to do this.
    /// </summary>
    private async Task<IReadOnlyList<RoomListingDto>> MaskAsync(
        IReadOnlyList<RoomListingDto> rows, CancellationToken ct) =>
        IsSuperAdmin
            ? rows
            : rows.HidePhone(
                await contacts.GrantedBusinessesAsync(AccountId, ContactChannel.Phone, ct));

    private async Task<RoomListingDto> MaskAsync(RoomListingDto row, CancellationToken ct) =>
        IsSuperAdmin
            ? row
            : row.HidePhone(
                await contacts.GrantedBusinessesAsync(AccountId, ContactChannel.Phone, ct));

    /* -------------------------------- reading ------------------------------ */

    /// <summary>
    /// What someone looking for a bed browses. Filter by city, type, who it is
    /// for and a rent ceiling, and search with `?q=`. `?includeFull=true`
    /// also returns rooms with nothing free, for anyone happy to join a
    /// waiting list.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<IEnumerable<RoomListingDto>>> Browse(
        [FromQuery] string? city,
        [FromQuery] string? type,
        [FromQuery] string? gender,
        [FromQuery] decimal? maxRent,
        [FromQuery] string? q,
        [FromQuery] bool includeFull = false,
        CancellationToken ct = default) =>
        // Who sleeps in a taken bed is the tenant's business, not a browser's.
        Ok((await MaskAsync(
            await rooms.BrowseAsync(city, type, gender, maxRent, !includeFull, q, ct), ct))
            .HideOccupants());

    /// <summary>Rooms, beds and free beds — the headline figures.</summary>
    [HttpGet("counts")]
    [AllowAnonymous]
    public async Task<ActionResult<RoomCountsDto>> Counts(
        [FromQuery] string? city, CancellationToken ct) =>
        Ok(await rooms.CountsAsync(city, ct));

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<RoomListingDto>> Get(Guid id, CancellationToken ct)
    {
        var caller = await CallerAsync(ct);
        var row = await rooms.GetAsync(id, caller, IsSuperAdmin, ct);
        if (row is null)
        {
            return NotFound();
        }

        // The business letting the room, and an administrator, see who is in
        // each bed; anyone else only sees that it is taken.
        var masked = await MaskAsync(row, ct);
        return Ok(IsSuperAdmin || (caller is not null && row.BusinessId == caller)
            ? masked
            : masked.HideOccupants());
    }

    /// <summary>Everything the calling business lets out, at any state.</summary>
    [HttpGet("mine")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<IEnumerable<RoomListingDto>>> Mine(CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        return businessId is null
            ? Ok(Array.Empty<RoomListingDto>())
            : Ok(await rooms.MineAsync(businessId.Value, ct));
    }

    /// <summary>Every room on the platform, for the approval queue.</summary>
    [HttpGet("all")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<IEnumerable<RoomListingDto>>> All(
        [FromQuery] string? status, CancellationToken ct) =>
        Ok(await rooms.AllAsync(status, ct));

    /* -------------------------------- writing ------------------------------ */

    [HttpPost]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<RoomListingDto>> Create(CreateRoomRequest req, CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        if (businessId is null)
        {
            return BadRequest(new { error = "Fill in your business profile first." });
        }

        // The plan decides whether there is room for one more. A super admin
        // looking in is not the one being billed, so they are not stopped.
        if (!IsSuperAdmin && AccountId is not null)
        {
            var blocked = await subscriptions.BlockedFromAddingAsync(
                AccountId.Value, OwnerServiceType.Rooms, ct);

            if (blocked is not null)
            {
                return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked });
            }
        }

        return Render(await rooms.CreateAsync(req, businessId.Value, ct));
    }

    [HttpPost("update")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<RoomListingDto>> Update(
        UpdateRoomRequest req, CancellationToken ct) =>
        Render(await rooms.UpdateAsync(req, await CallerAsync(ct), IsSuperAdmin, ct));

    /// <summary>Takes a room off the market, or puts it back.</summary>
    [HttpPost("set-state")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<RoomListingDto>> SetState(
        SetListingStateRequest req, CancellationToken ct)
    {
        if (!Enum.TryParse<ListingState>(req.State, ignoreCase: true, out var state))
        {
            return BadRequest(new { error = "Unknown state." });
        }

        if (state == ListingState.Live && !IsSuperAdmin && AccountId is not null)
        {
            var blocked = await subscriptions.BlockedFromRelistingAsync(
                AccountId.Value, ModeratedEntity.Room, req.Id, ct);

            if (blocked is not null)
            {
                return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked });
            }
        }

        return Render(
            await rooms.SetStateAsync(req.Id, state, await CallerAsync(ct), IsSuperAdmin, ct));
    }

    /// <summary>
    /// Approves or rejects a room. Nobody browsing sees it until it is
    /// approved — the rule properties and service listings live under too.
    /// </summary>
    [HttpPost("set-status")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<RoomListingDto>> SetStatus(
        ModerateRequest req, CancellationToken ct)
    {
        if (!Enum.TryParse<ModerationStatus>(req.Status, ignoreCase: true, out var status))
        {
            return BadRequest(new { error = "Unknown status." });
        }

        return Render(await rooms.ModerateAsync(req.Id, status, req.Reason, AccountId!.Value, ct));
    }

    /* --------------------------------- beds -------------------------------- */

    /// <summary>
    /// Marks one bed free, held or taken. The everyday action: somebody moves
    /// in, somebody leaves.
    /// </summary>
    [HttpPost("beds/set-status")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<RoomListingDto>> SetBedStatus(
        SetBedStatusRequest req, CancellationToken ct) =>
        Render(await rooms.SetBedStatusAsync(req, await CallerAsync(ct), IsSuperAdmin, ct));

    [HttpPost("beds/add")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<RoomListingDto>> AddBeds(AddBedsRequest req, CancellationToken ct) =>
        Render(await rooms.AddBedsAsync(
            req.RoomId, req.Count, await CallerAsync(ct), IsSuperAdmin, ct));

    [HttpPost("beds/remove")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<RoomListingDto>> RemoveBed(
        RemoveBedRequest req, CancellationToken ct) =>
        Render(await rooms.RemoveBedAsync(req.BedId, await CallerAsync(ct), IsSuperAdmin, ct));

    /// <summary>Deletes for good. Taking it down with set-state is usually wanted.</summary>
    [HttpPost("remove")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<IActionResult> Remove(RoomIdRequest req, CancellationToken ct)
    {
        var result = await rooms.DeleteAsync(req.RoomId, await CallerAsync(ct), IsSuperAdmin, ct);
        return result.Ok ? NoContent() : Fail(result.Code, result.Error);
    }

    /* ------------------------------- plumbing ------------------------------ */

    /// <summary>
    /// The business this caller acts as. Resolved rather than read straight off
    /// the token: an owner who created their profile after signing in carries a
    /// token with no business on it, and their own rooms must still be theirs.
    /// </summary>
    private Task<Guid?> CallerAsync(CancellationToken ct) =>
        businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);

    private ActionResult<RoomListingDto> Render(Result<RoomListingDto> result) =>
        result.Ok ? Ok(result.Value) : Fail(result.Code, result.Error);

    private ActionResult Fail(ResultCode code, string? error) => code switch
    {
        ResultCode.NotFound => NotFound(new { error }),
        ResultCode.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error }),
        _ => BadRequest(new { error })
    };
}
