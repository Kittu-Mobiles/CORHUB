using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Sites, houses and co-working space — what an owner lists and what a buyer
/// or tenant browses.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/properties")]
public class PropertiesController(
    IPropertyService properties,
    IBusinessResolver businesses,
    IContactRequestService contacts,
    ISubscriptionService subscriptions) : ApiControllerBase
{
    /// <summary>
    /// Blanks the owner's number out of every property this caller has not
    /// been let through to. See <see cref="ContactMask"/> for why this cannot
    /// be left to the template.
    /// </summary>
    private async Task<IReadOnlyList<PropertyDto>> MaskAsync(
        IReadOnlyList<PropertyDto> rows, CancellationToken ct) =>
        IsSuperAdmin
            ? rows
            : rows.HidePhone(
                await contacts.GrantedBusinessesAsync(AccountId, ContactChannel.Phone, ct));

    private async Task<PropertyDto> MaskAsync(PropertyDto row, CancellationToken ct) =>
        IsSuperAdmin
            ? row
            : row.HidePhone(
                await contacts.GrantedBusinessesAsync(AccountId, ContactChannel.Phone, ct));

    /* -------------------------------- reading ------------------------------ */

    /// <summary>
    /// What users browse: approved and still on the market. Filter with any of
    /// category, listing, city or a search term.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<IEnumerable<PropertyDto>>> Browse(
        [FromQuery] string? category,
        [FromQuery] string? listing,
        [FromQuery] string? city,
        [FromQuery] string? q,
        CancellationToken ct = default) =>
        Ok(await MaskAsync(await properties.BrowseAsync(category, listing, city, q, ct), ct));

    /// <summary>How many live properties there are in each category.</summary>
    [HttpGet("counts")]
    [AllowAnonymous]
    public async Task<ActionResult<IEnumerable<CategoryCountDto>>> Counts(
        [FromQuery] string? city, CancellationToken ct) =>
        Ok(await properties.PublicCountsAsync(city, ct));

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<PropertyDto>> Get(Guid id, CancellationToken ct)
    {
        var row = await properties.GetAsync(id, BusinessId, IsSuperAdmin, ct);
        return row is null ? NotFound() : Ok(await MaskAsync(row, ct));
    }

    /// <summary>
    /// The caller's whole book. `?state=live|sold|rented|removed` picks one of
    /// the tabs on My properties.
    /// </summary>
    [HttpGet("mine")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<IEnumerable<PropertyDto>>> Mine(
        [FromQuery] string? state, CancellationToken ct = default)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        if (businessId is null)
        {
            return Ok(Array.Empty<PropertyDto>());
        }

        ListingState? wanted =
            Enum.TryParse<ListingState>(state, ignoreCase: true, out var s) ? s : null;

        return Ok(await properties.MineAsync(businessId.Value, wanted, ct));
    }

    /// <summary>Counts for the Live / Sold / Rented / Removed tabs.</summary>
    [HttpGet("mine/counts")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<StateCountsDto>> MineCounts(CancellationToken ct)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        return businessId is null
            ? Ok(new StateCountsDto(0, 0, 0, 0, 0))
            : Ok(await properties.CountsAsync(businessId.Value, ct));
    }

    /* -------------------------------- writing ------------------------------ */

    [HttpPost]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<PropertyDto>> Create(
        CreatePropertyRequest req, CancellationToken ct)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        if (businessId is null)
        {
            return BadRequest(new { error = "Fill in your business profile first." });
        }

        // The plan decides whether there is room for one more. A super admin
        // looking in is not the one being billed, so they are not stopped.
        if (!IsSuperAdmin && AccountId is not null)
        {
            var blocked = await subscriptions.BlockedFromAddingPropertyAsync(
                AccountId.Value, req.Listing, ct);
            if (blocked is not null)
            {
                return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked });
            }
        }

        return Render(await properties.CreateAsync(req, businessId.Value, ct));
    }

    [HttpPost("update")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<PropertyDto>> Update(
        UpdatePropertyRequest req, CancellationToken ct)
    {
        // Moving a property between sale and rent can start a service the
        // owner did not offer before, which needs a place in the allowance.
        if (!IsSuperAdmin && AccountId is not null)
        {
            var blocked = await subscriptions.BlockedFromSwitchingPropertyAsync(
                AccountId.Value, req.PropertyId, req.Listing, ct);

            if (blocked is not null)
            {
                return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked });
            }
        }

        // The business is looked up rather than read off the token, so an
        // owner who filled in their profile after signing in can still edit.
        return Render(await properties.UpdateAsync(req, await CallerAsync(ct), IsSuperAdmin, ct));
    }

    /// <summary>Marks it sold, rented out, withdrawn, or back on the market.</summary>
    [HttpPost("set-state")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<PropertyDto>> SetState(
        SetListingStateRequest req, CancellationToken ct)
    {
        if (!Enum.TryParse<ListingState>(req.State, ignoreCase: true, out var state))
        {
            return BadRequest(new { error = "Unknown state." });
        }

        if (state == ListingState.Live && !IsSuperAdmin && AccountId is not null)
        {
            var blocked = await subscriptions.BlockedFromRelistingAsync(
                AccountId.Value, ModeratedEntity.Property, req.Id, ct);

            if (blocked is not null)
            {
                return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked });
            }
        }

        return Render(await properties.SetStateAsync(
            req.Id, state, req.ClosedAmount, await CallerAsync(ct), IsSuperAdmin, ct));
    }

    /// <summary>Deletes for good. Withdrawing with set-state is usually wanted.</summary>
    [HttpPost("remove")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<IActionResult> Remove(RemovePropertyRequest req, CancellationToken ct)
    {
        var result = await properties.DeleteAsync(req.PropertyId, await CallerAsync(ct), IsSuperAdmin, ct);
        return result.Ok ? NoContent() : Fail(result.Code, result.Error);
    }

    /* ------------------------------- plumbing ------------------------------ */

    private Task<Guid?> CallerAsync(CancellationToken ct) =>
        businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);

    private ActionResult<PropertyDto> Render(Result<PropertyDto> result) =>
        result.Ok ? Ok(result.Value) : Fail(result.Code, result.Error);

    private ActionResult Fail(ResultCode code, string? error) => code switch
    {
        ResultCode.NotFound => NotFound(new { error }),
        ResultCode.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error }),
        _ => BadRequest(new { error })
    };
}
