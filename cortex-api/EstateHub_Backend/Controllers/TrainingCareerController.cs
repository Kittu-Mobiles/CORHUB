using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// My Training & Career APIs: Placement / Recruitment job vacancies,
/// candidate job applications, and Career Counselling / Resume & Interview
/// service requests. Uses GET and POST only.
/// </summary>
[Route("api/training-career")]
public class TrainingCareerController(
    TrainingCareerService service,
    IBusinessResolver businesses) : ApiControllerBase
{
    private const string OwnerRoles = "owner,superadmin";

    private async Task<(Guid BusinessId, ActionResult? Problem)> OwnerBusinessAsync(CancellationToken ct)
    {
        var id = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        if (id is null)
            return (Guid.Empty, BadRequest(new { error = "No business is linked to this account yet." }));
        return (id.Value, null);
    }

    /* ------------------------------ owner reads ------------------------------ */

    [HttpGet("summary")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<TrainingCareerSummaryDto>> Summary(CancellationToken ct)
    {
        var (bizId, problem) = await OwnerBusinessAsync(ct);
        if (problem is not null) return problem;
        return Ok(await service.SummaryAsync(bizId, ct));
    }

    [HttpGet("jobs")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<IReadOnlyList<JobVacancyDto>>> OwnerJobs(CancellationToken ct)
    {
        var (bizId, problem) = await OwnerBusinessAsync(ct);
        if (problem is not null) return problem;
        return Ok(await service.OwnerJobsAsync(bizId, ct));
    }

    [HttpPost("jobs/save")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<JobVacancyDto>> SaveJob(SaveJobVacancyRequest req, CancellationToken ct)
    {
        var (bizId, problem) = await OwnerBusinessAsync(ct);
        if (problem is not null) return problem;
        var (data, error) = await service.SaveJobAsync(bizId, req, ct);
        return error is not null ? BadRequest(new { error }) : Ok(data);
    }

    [HttpPost("jobs/status")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<IActionResult> SetJobStatus(SetJobStatusRequest req, CancellationToken ct)
    {
        var (bizId, problem) = await OwnerBusinessAsync(ct);
        if (problem is not null) return problem;
        var error = await service.SetJobStatusAsync(bizId, req.Id, req.Status, ct);
        return error is not null ? BadRequest(new { error }) : NoContent();
    }

    [HttpPost("jobs/remove")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<IActionResult> RemoveJob(RemoveJobRequest req, CancellationToken ct)
    {
        var (bizId, problem) = await OwnerBusinessAsync(ct);
        if (problem is not null) return problem;
        var error = await service.RemoveJobAsync(bizId, req.Id, ct);
        return error is not null ? BadRequest(new { error }) : NoContent();
    }

    [HttpGet("job-applications")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<IReadOnlyList<JobApplicationDto>>> OwnerJobApplications(CancellationToken ct)
    {
        var (bizId, problem) = await OwnerBusinessAsync(ct);
        if (problem is not null) return problem;
        return Ok(await service.OwnerJobApplicationsAsync(bizId, ct));
    }

    [HttpPost("job-applications/status")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<IActionResult> UpdateJobApplicationStatus(UpdateJobApplicationStatusRequest req, CancellationToken ct)
    {
        var (bizId, problem) = await OwnerBusinessAsync(ct);
        if (problem is not null) return problem;
        var error = await service.UpdateJobApplicationStatusAsync(bizId, req, ct);
        return error is not null ? BadRequest(new { error }) : NoContent();
    }

    [HttpGet("career-requests")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<IReadOnlyList<CareerServiceRequestDto>>> OwnerCareerRequests(CancellationToken ct)
    {
        var (bizId, problem) = await OwnerBusinessAsync(ct);
        if (problem is not null) return problem;
        return Ok(await service.OwnerCareerRequestsAsync(bizId, ct));
    }

    [HttpPost("career-requests/status")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<IActionResult> UpdateCareerRequestStatus(UpdateCareerRequestStatusRequest req, CancellationToken ct)
    {
        var (bizId, problem) = await OwnerBusinessAsync(ct);
        if (problem is not null) return problem;
        var error = await service.UpdateCareerRequestStatusAsync(bizId, req, ct);
        return error is not null ? BadRequest(new { error }) : NoContent();
    }

    /* -------------------------- user / public flows -------------------------- */

    [HttpGet("public/jobs")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<JobVacancyDto>>> PublicJobs(
        [FromQuery] string? categoryId,
        [FromQuery] string? city,
        [FromQuery] string? jobType,
        [FromQuery] string? workMode,
        [FromQuery] string? q,
        CancellationToken ct) =>
        Ok(await service.PublicJobsAsync(categoryId, city, jobType, workMode, q, ct));

    [HttpPost("public/jobs/apply")]
    [Authorize]
    public async Task<ActionResult<JobApplicationDto>> ApplyForJob(SubmitJobApplicationRequest req, CancellationToken ct)
    {
        var (data, error) = await service.SubmitJobApplicationAsync(AccountId!.Value, req, ct);
        return error is not null ? BadRequest(new { error }) : Ok(data);
    }

    [HttpGet("mine/job-applications")]
    [Authorize]
    public async Task<ActionResult<IReadOnlyList<JobApplicationDto>>> MyJobApplications(CancellationToken ct) =>
        Ok(await service.UserJobApplicationsAsync(AccountId!.Value, ct));

    [HttpPost("public/career-requests")]
    [Authorize]
    public async Task<ActionResult<CareerServiceRequestDto>> SubmitCareerRequest(SubmitCareerServiceRequest req, CancellationToken ct)
    {
        var (data, error) = await service.SubmitCareerRequestAsync(AccountId!.Value, req, ct);
        return error is not null ? BadRequest(new { error }) : Ok(data);
    }

    [HttpGet("mine/career-requests")]
    [Authorize]
    public async Task<ActionResult<IReadOnlyList<CareerServiceRequestDto>>> MyCareerRequests(CancellationToken ct) =>
        Ok(await service.UserCareerRequestsAsync(AccountId!.Value, ct));
}
