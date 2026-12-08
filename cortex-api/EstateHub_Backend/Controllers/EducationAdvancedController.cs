using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// An owner's placements by year and success stories. They are read as part
/// of the provider's page, so there is nothing to GET here.
///
/// Writes are POST with the target in the body. The deployment target rejects
/// PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/education/mine")]
[Authorize(Roles = "owner,superadmin")]
public class EducationAdvancedController(
    EducationAdvancedService advanced,
    EducationService education,
    IBusinessResolver businesses) : ApiControllerBase
{
    /// <summary>Adds a year when the body has no id; changes it when it has.</summary>
    [HttpPost("placements/save")]
    public async Task<ActionResult<EducationPlacementDto>> SavePlacement(
        SaveEducationPlacementRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await OwnerAsync(ct);
        return problem ?? Render(await advanced.SavePlacementAsync(businessId, req, ct));
    }

    [HttpPost("placements/remove")]
    public async Task<IActionResult> RemovePlacement(EducationIdRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await OwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        var error = await advanced.RemovePlacementAsync(businessId, req.Id, ct);
        return error is null ? NoContent() : NotFound(new { error });
    }

    [HttpPost("stories/save")]
    public async Task<ActionResult<EducationStoryDto>> SaveStory(SaveEducationStoryRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await OwnerAsync(ct);
        return problem ?? Render(await advanced.SaveStoryAsync(businessId, req, ct));
    }

    [HttpPost("stories/remove")]
    public async Task<IActionResult> RemoveStory(EducationIdRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await OwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        var error = await advanced.RemoveStoryAsync(businessId, req.Id, ct);
        return error is null ? NoContent() : NotFound(new { error });
    }

    /// <summary>
    /// The caller's business, when it is an Education one. A Home or Services
    /// business is told plainly that these screens are not for it.
    /// </summary>
    private async Task<(Guid BusinessId, ActionResult? Problem)> OwnerAsync(CancellationToken ct)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        if (businessId is null)
        {
            return (Guid.Empty, BadRequest(new { error = "Fill in your business profile first." }));
        }

        if (!await education.IsEducationAsync(businessId.Value, ct))
        {
            return (Guid.Empty, BadRequest(new
            {
                error = "This is for Education businesses. Your account offers another type of service."
            }));
        }

        return (businessId.Value, null);
    }

    private ActionResult<T> Render<T>(EducationService.Outcome<T> outcome) =>
        outcome.Error is null ? Ok(outcome.Value) : BadRequest(new { error = outcome.Error });
}

/// <summary>
/// The Super Admin checks the proof an institution uploaded for a placement
/// year, and marks the year verified or sends it back.
/// </summary>
[Route("api/admin/education/placements")]
[Authorize(Roles = "superadmin")]
public class AdminEducationPlacementsController(EducationAdvancedService advanced) : ApiControllerBase
{
    /// <param name="filter">"pending" for the ones waiting; nothing for every year with proof.</param>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<AdminPlacementDto>>> List(
        [FromQuery] string? filter, CancellationToken ct) =>
        Ok(await advanced.AdminPlacementsAsync(filter, ct));

    [HttpPost("set-verified")]
    public async Task<IActionResult> SetVerified(PlacementVerifyRequest req, CancellationToken ct)
    {
        var error = await advanced.AdminVerifyAsync(req, AccountId, ct);
        return error is null ? NoContent() : BadRequest(new { error });
    }
}
