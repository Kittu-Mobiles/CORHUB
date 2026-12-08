using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Home, Education and Services listings — what a business advertises and what
/// a user browses.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
///
/// The controller does no work of its own: it reads the caller off the token,
/// hands over to <see cref="IServiceListingService"/>, and turns the answer
/// into an HTTP status.
/// </summary>
[Route("api/service-listings")]
public class ServiceListingsController(
    IServiceListingService listings,
    IBusinessResolver businesses,
    IContactRequestService contacts,
    ISubscriptionService subscriptions) : ApiControllerBase
{
    /// <summary>
    /// Blanks the owner's number out of every listing this caller has not been
    /// let through to. An administrator sees the lot; everyone else sees only
    /// the businesses that have accepted their request — see
    /// <see cref="ContactMask"/> for why this cannot be left to the template.
    /// </summary>
    private async Task<IReadOnlyList<ServiceListingDto>> MaskAsync(
        IReadOnlyList<ServiceListingDto> rows, CancellationToken ct) =>
        IsSuperAdmin
            ? rows
            : rows.HidePhone(
                await contacts.GrantedBusinessesAsync(AccountId, ContactChannel.Phone, ct));

    private async Task<ServiceListingDto> MaskAsync(ServiceListingDto row, CancellationToken ct) =>
        IsSuperAdmin
            ? row
            : row.HidePhone(
                await contacts.GrantedBusinessesAsync(AccountId, ContactChannel.Phone, ct));

    /* -------------------------------- reading ------------------------------ */

    /// <summary>
    /// What users browse: approved and still offered. Filter with any of
    /// group, category, city or service — for Home, `?group=home`.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<IEnumerable<ServiceListingDto>>> Browse(
        [FromQuery] string? group,
        [FromQuery] string? category,
        [FromQuery] string? city,
        [FromQuery] long? service,
        [FromQuery] string? q,
        CancellationToken ct = default) =>
        Ok(await MaskAsync(await listings.BrowseAsync(group, category, city, service, ct, q), ct));

    /// <summary>
    /// How many live listings each category of a group has. This is what the
    /// Home landing page counts.
    /// </summary>
    [HttpGet("counts")]
    [AllowAnonymous]
    public async Task<ActionResult<IEnumerable<CategoryCountDto>>> Counts(
        [FromQuery] string group,
        [FromQuery] string? city,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(group))
        {
            return BadRequest(new { error = "Name the group: home, education or services." });
        }
        return Ok(await listings.CountsByCategoryAsync(group, city, ct));
    }

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<ServiceListingDto>> Get(Guid id, CancellationToken ct)
    {
        var row = await listings.GetAsync(id, await CallerAsync(ct), IsSuperAdmin, ct);
        return row is null ? NotFound() : Ok(await MaskAsync(row, ct));
    }

    /// <summary>Everything the calling business has listed, at any status.</summary>
    [HttpGet("mine")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<IEnumerable<ServiceListingDto>>> Mine(CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        return businessId is null
            ? Ok(Array.Empty<ServiceListingDto>())
            : Ok(await listings.MineAsync(businessId.Value, ct));
    }

    /* -------------------------------- writing ------------------------------ */

    /// <summary>Advertises a service. It waits for approval before users see it.</summary>
    [HttpPost]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<ServiceListingDto>> Create(
        CreateServiceListingRequest req, CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        if (businessId is null)
        {
            return BadRequest(new { error = "This account has no business profile yet." });
        }

        // The plan decides whether there is room for one more. A super admin
        // looking in is not the one being billed, so they are not stopped.
        if (!IsSuperAdmin && AccountId is not null)
        {
            var blocked = await subscriptions.BlockedFromAddingListingAsync(
                AccountId.Value, req.ServiceId, ct);

            if (blocked is not null)
            {
                return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked });
            }
        }

        return Render(await listings.CreateAsync(req, businessId.Value, ct));
    }

    /// <summary>Replaces a listing's details and photographs.</summary>
    [HttpPost("update")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<ServiceListingDto>> Update(
        UpdateServiceListingRequest req, CancellationToken ct)
    {
        // Pointing a listing at a different service is offering something
        // new, so it needs a place in the allowance like adding one does.
        if (!IsSuperAdmin && AccountId is not null)
        {
            var blocked = await subscriptions.BlockedFromSwitchingListingAsync(
                AccountId.Value, req.ListingId, req.ServiceId, ct);

            if (blocked is not null)
            {
                return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked });
            }
        }

        return Render(await listings.UpdateAsync(req, await CallerAsync(ct), IsSuperAdmin, ct));
    }

    /// <summary>Withdraws a listing, or puts it back on offer.</summary>
    [HttpPost("set-state")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<ServiceListingDto>> SetState(
        SetListingStateRequest req, CancellationToken ct)
    {
        if (!Enum.TryParse<ListingState>(req.State, ignoreCase: true, out var state))
        {
            return BadRequest(new { error = "Unknown state." });
        }

        if (state == ListingState.Live && !IsSuperAdmin && AccountId is not null)
        {
            var blocked = await subscriptions.BlockedFromRelistingAsync(
                AccountId.Value, ModeratedEntity.ServiceListing, req.Id, ct);

            if (blocked is not null)
            {
                return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked });
            }
        }

        return Render(
            await listings.SetStateAsync(req.Id, state, await CallerAsync(ct), IsSuperAdmin, ct));
    }

    /// <summary>
    /// Deletes for good, with its photographs. Withdrawing with set-state is
    /// what an owner normally wants; this is for clearing a mistake.
    /// </summary>
    [HttpPost("remove")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<IActionResult> Remove(RemoveServiceListingRequest req, CancellationToken ct)
    {
        var result = await listings.DeleteAsync(
            req.ListingId, await CallerAsync(ct), IsSuperAdmin, ct);
        return result.Ok ? NoContent() : Fail(result.Code, result.Error);
    }

    /* ------------------------------- plumbing ------------------------------ */

    /// <summary>
    /// The business this caller acts as. Resolved rather than read straight off
    /// the token: an owner who created their profile after signing in carries a
    /// token with no business on it, and their own listings must still be theirs.
    /// </summary>
    private Task<Guid?> CallerAsync(CancellationToken ct) =>
        businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);

    private ActionResult<ServiceListingDto> Render(Result<ServiceListingDto> result) =>
        result.Ok ? Ok(result.Value) : Fail(result.Code, result.Error);

    /// <summary>The one place a business-layer refusal becomes an HTTP status.</summary>
    private ActionResult Fail(ResultCode code, string? error) => code switch
    {
        ResultCode.NotFound => NotFound(new { error }),
        ResultCode.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error }),
        _ => BadRequest(new { error })
    };
}
