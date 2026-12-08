using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>An education provider's own numbers: views, enquiries, visits, applications, admissions.</summary>
[Route("api/education/mine/report")]
[Authorize(Roles = "owner,superadmin")]
public class EducationReportsController(
    EducationReportService reports,
    EducationService education,
    IBusinessResolver businesses) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<EducationOwnerReportDto>> Mine(CancellationToken ct)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        if (businessId is null)
        {
            return BadRequest(new { error = "Fill in your business profile first." });
        }
        if (!await education.IsEducationAsync(businessId.Value, ct))
        {
            return BadRequest(new { error = "This is for Education businesses. Your account offers another type of service." });
        }

        return Ok(await reports.ForBusinessAsync(businessId.Value, ct));
    }
}

/// <summary>Education across the platform, by type of provider and by city, for the Super Admin.</summary>
[Route("api/admin/education/report")]
[Authorize(Roles = "superadmin")]
public class AdminEducationReportController(EducationReportService reports) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<EducationAdminReportDto>> Platform(CancellationToken ct) =>
        Ok(await reports.ForPlatformAsync(ct));
}
