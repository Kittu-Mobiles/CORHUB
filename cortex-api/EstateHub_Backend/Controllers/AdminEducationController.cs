using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// The Super Admin's side of Education: every institution, tutor and
/// consultant in one list, and the lists — boards, entrance exams, facilities
/// — that the owners' forms and the users' filters are built from.
///
/// Giving or removing the Verified badge is the same action as for any other
/// business, so it stays where it is: POST api/admin/businesses/set-verified.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/admin/education")]
[Authorize(Roles = "superadmin")]
public class AdminEducationController(EducationService education) : ApiControllerBase
{
    /* -------------------------------- providers ------------------------------ */

    [HttpGet("providers")]
    public async Task<ActionResult<IEnumerable<AdminEducationProviderDto>>> Providers(CancellationToken ct) =>
        Ok(await education.AdminProvidersAsync(ct));

    /// <summary>Takes a provider's page down, or puts it back.</summary>
    [HttpPost("providers/set-published")]
    public async Task<IActionResult> SetPublished(AdminPublishEducationRequest req, CancellationToken ct)
    {
        var error = await education.AdminSetPublishedAsync(req.BusinessId, req.Publish, ct);
        return error is null ? NoContent() : BadRequest(new { error });
    }

    /// <summary>Moves an Education business to another of the three Education categories.</summary>
    [HttpPost("set-track")]
    public async Task<IActionResult> SetTrack(AdminSetEduTrackRequest req, CancellationToken ct)
    {
        var error = await education.SetTrackAsync(req.BusinessId, req.Track, bySuperAdmin: true, ct);
        return error is null ? NoContent() : BadRequest(new { error });
    }

    /* --------------------------------- the lists ----------------------------- */

    [HttpGet("options")]
    public async Task<ActionResult<IEnumerable<AdminEducationOptionDto>>> Options(CancellationToken ct) =>
        Ok(await education.AdminOptionsAsync(ct));

    /// <summary>Adds an entry when the body has no id; renames it when it has.</summary>
    [HttpPost("options/save")]
    public async Task<ActionResult<AdminEducationOptionDto>> SaveOption(
        SaveEducationOptionRequest req, CancellationToken ct)
    {
        var outcome = await education.SaveOptionAsync(req, ct);
        return outcome.Error is null ? Ok(outcome.Value) : BadRequest(new { error = outcome.Error });
    }

    [HttpPost("options/set-active")]
    public async Task<IActionResult> SetOptionActive(EducationOptionActiveRequest req, CancellationToken ct)
    {
        var error = await education.SetOptionActiveAsync(req.Id, req.Active, ct);
        return error is null ? NoContent() : NotFound(new { error });
    }

    [HttpPost("options/move")]
    public async Task<IActionResult> MoveOption(MoveEducationOptionRequest req, CancellationToken ct)
    {
        var error = await education.MoveOptionAsync(req.Id, req.Up, ct);
        return error is null ? NoContent() : NotFound(new { error });
    }

    [HttpPost("options/remove")]
    public async Task<IActionResult> RemoveOption(EducationOptionIdRequest req, CancellationToken ct)
    {
        var error = await education.RemoveOptionAsync(req.Id, ct);
        return error is null ? NoContent() : BadRequest(new { error });
    }
}
