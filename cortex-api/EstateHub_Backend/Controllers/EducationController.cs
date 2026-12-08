using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// The Education module: schools, colleges, coaching and training institutes,
/// tutors and consultants. Anybody can search and read a provider's page; an
/// owner keeps their own profile, courses and batches.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/education")]
public class EducationController(
    EducationService education,
    IBusinessResolver businesses,
    ISubscriptionService subscriptions) : ApiControllerBase
{
    private const string OwnerRoles = "owner,superadmin";

    /* ------------------------------- reading ------------------------------- */

    /// <summary>The kinds of provider and the lists the forms and filters are built from.</summary>
    [HttpGet("meta")]
    [AllowAnonymous]
    public async Task<ActionResult<EducationMetaDto>> Meta(CancellationToken ct) =>
        Ok(await education.MetaAsync(ct));

    [HttpGet("search")]
    [AllowAnonymous]
    public async Task<ActionResult<EducationSearchDto>> Search(
        [FromQuery] EducationSearchQuery query, CancellationToken ct) =>
        Ok(await education.SearchAsync(query, ct));

    [HttpGet("providers/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<EducationProfileDto>> Provider(Guid id, CancellationToken ct)
    {
        var page = await education.ProviderAsync(id, AccountId, IsSuperAdmin, ct);
        return page is null
            ? NotFound(new { error = "That provider is not on CorHub, or is not open to the public right now." })
            : Ok(page);
    }

    /* ------------------------------- the user ------------------------------ */

    /// <summary>An admission enquiry to one provider. It lands in that owner's Leads.</summary>
    [HttpPost("enquiry")]
    [Authorize]
    public async Task<ActionResult<EducationEnquiryDto>> Enquire(EducationEnquiryRequest req, CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized();
        }

        // A customer on the free trial can look, not send enquiries. Ask for a plan.
        var blocked = await subscriptions.UserBlockedFromActingAsync(AccountId, ct);
        if (blocked is not null)
        {
            return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked, needPlan = true });
        }

        return Render(await education.EnquireAsync(AccountId.Value, req, ct));
    }

    /// <summary>The caller's own education enquiries, with where each stands.</summary>
    [HttpGet("my/enquiries")]
    [Authorize]
    public async Task<ActionResult<IEnumerable<EducationEnquiryDto>>> MyEnquiries(CancellationToken ct) =>
        AccountId is null ? Unauthorized() : Ok(await education.MyEnquiriesAsync(AccountId.Value, ct));

    [HttpGet("saved")]
    [Authorize]
    public async Task<ActionResult<IEnumerable<EducationCardDto>>> Saved(CancellationToken ct) =>
        AccountId is null ? Unauthorized() : Ok(await education.SavedAsync(AccountId.Value, ct));

    /// <summary>Saves a provider, or takes it off the list if it was already saved.</summary>
    [HttpPost("saved/toggle")]
    [Authorize]
    public async Task<ActionResult<EducationSavedDto>> ToggleSaved(EducationSaveRequest req, CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Render(await education.ToggleSavedAsync(AccountId.Value, req.BusinessId, ct));

    /* ------------------------------ the owner ------------------------------ */

    [HttpGet("mine")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<EducationMineDto>> Mine(CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        var mine = businessId is null ? null : await education.MineAsync(businessId.Value, ct);
        return mine is null
            ? BadRequest(new { error = "Fill in your business profile first." })
            : Ok(mine);
    }

    [HttpPost("mine/profile")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<EducationMineDto>> SaveProfile(
        SaveEducationProfileRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await EducationOwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        return Render(await education.SaveProfileAsync(businessId, req, ct));
    }

    /// <summary>
    /// An older Education owner answering, once, which of the three Education
    /// categories they are. After that only the Super Admin changes it.
    /// </summary>
    [HttpPost("mine/track")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<IActionResult> SetTrack(SetEduTrackRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await EducationOwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        var error = await education.SetTrackAsync(businessId, req.Track, bySuperAdmin: false, ct);
        return error is null ? NoContent() : BadRequest(new { error });
    }

    /// <summary>
    /// A Schools, Colleges & Tuitions owner choosing School, College / University,
    /// Tuition Centre, or Individual Tutor.
    /// </summary>
    [HttpPost("mine/subtype")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<IActionResult> SetSubType(SetEduSubTypeRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await EducationOwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        var error = await education.SetSubTypeAsync(businessId, req.SubType, bySuperAdmin: false, ct);
        return error is null ? NoContent() : BadRequest(new { error });
    }

    [HttpPost("mine/publish")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<EducationMineDto>> Publish(PublishEducationRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await EducationOwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        // Taking the page down is always allowed; putting it up needs a trial or a plan.
        if (req.Publish && await EndedAsync(ct) is { } ended)
        {
            return BadRequest(new { error = ended });
        }

        return Render(await education.PublishAsync(businessId, req.Publish, ct));
    }

    [HttpPost("mine/courses/save")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<EducationCourseDto>> SaveCourse(
        SaveEducationCourseRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await EducationOwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        // Adding needs a trial or a plan; what is already there can still be edited.
        if (req.Id is null && await EndedAsync(ct) is { } ended)
        {
            return BadRequest(new { error = ended });
        }

        // Picked from the full list of services, as a Home owner picks one: a
        // service that is not among the owner's choices yet is added to them
        // on save, when the plan has room for one more.
        if (req.Id is null && !IsSuperAdmin && AccountId is not null && req.CatalogueServiceId is { } serviceId)
        {
            var blocked = await subscriptions.BlockedFromAddingListingAsync(AccountId.Value, serviceId, ct);
            if (blocked is not null)
            {
                return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked });
            }
        }

        return Render(await education.SaveCourseAsync(businessId, req, ct));
    }

    [HttpPost("mine/courses/remove")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<IActionResult> RemoveCourse(EducationIdRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await EducationOwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        var error = await education.RemoveCourseAsync(businessId, req.Id, ct);
        return error is null ? NoContent() : NotFound(new { error });
    }

    [HttpPost("mine/batches/save")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<EducationBatchDto>> SaveBatch(
        SaveEducationBatchRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await EducationOwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        return Render(await education.SaveBatchAsync(businessId, req, ct));
    }

    [HttpPost("mine/batches/remove")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<IActionResult> RemoveBatch(EducationIdRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await EducationOwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        var error = await education.RemoveBatchAsync(businessId, req.Id, ct);
        return error is null ? NoContent() : NotFound(new { error });
    }

    [HttpPost("mine/staff/save")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<EducationStaffDto>> SaveStaff(SaveEducationStaffRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await EducationOwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        return Render(await education.SaveStaffAsync(businessId, req, ct));
    }

    [HttpPost("mine/staff/remove")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<IActionResult> RemoveStaff(EducationIdRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await EducationOwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        var error = await education.RemoveStaffAsync(businessId, req.Id, ct);
        return error is null ? NoContent() : NotFound(new { error });
    }

    [HttpPost("mine/results/save")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<EducationResultDto>> SaveResult(SaveEducationResultRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await EducationOwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        return Render(await education.SaveResultAsync(businessId, req, ct));
    }

    [HttpPost("mine/results/remove")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<IActionResult> RemoveResult(EducationIdRequest req, CancellationToken ct)
    {
        var (businessId, problem) = await EducationOwnerAsync(ct);
        if (problem is not null)
        {
            return problem;
        }

        var error = await education.RemoveResultAsync(businessId, req.Id, ct);
        return error is null ? NoContent() : NotFound(new { error });
    }

    /* -------------------------------- helpers ------------------------------ */

    private Task<Guid?> CallerAsync(CancellationToken ct) =>
        businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);

    /// <summary>
    /// The caller's business, when it is an Education one. A Home or Services
    /// business is told plainly that these screens are not for it.
    /// </summary>
    private async Task<(Guid BusinessId, ActionResult? Problem)> EducationOwnerAsync(CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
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

    /// <summary>Why the caller cannot add or publish right now, or null when they can.</summary>
    private async Task<string?> EndedAsync(CancellationToken ct)
    {
        if (IsSuperAdmin || AccountId is null)
        {
            return null;
        }

        return await subscriptions.CanWriteAsync(AccountId.Value, ct)
            ? null
            : "Your free trial or plan has ended. Choose a plan to add courses and publish your page.";
    }

    private ActionResult<T> Render<T>(EducationService.Outcome<T> outcome) =>
        outcome.Error is null ? Ok(outcome.Value) : BadRequest(new { error = outcome.Error });
}
