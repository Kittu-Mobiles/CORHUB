using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// An owner asks CorHub to approve their business, once. Until it is
/// approved, a coaching or training institute can fill everything in but
/// cannot publish its page.
///
/// Reads are GET, writes are POST. The deployment target rejects PUT, DELETE
/// and PATCH, so this API never uses them.
/// </summary>
[Route("api/education/mine/approval")]
[Authorize(Roles = "owner,superadmin")]
public class BusinessApprovalController(
    BusinessApprovalService approvals,
    IBusinessResolver businesses) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<BusinessApprovalStateDto>> State(CancellationToken ct)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        var state = businessId is null ? null : await approvals.StateAsync(businessId.Value, ct);
        return state is null ? BadRequest(new { error = "Fill in your business profile first." }) : Ok(state);
    }

    /// <summary>Sends the business profile and its documents to the Super Admin.</summary>
    [HttpPost("submit")]
    public async Task<ActionResult<BusinessApprovalStateDto>> Submit(CancellationToken ct)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        if (businessId is null || AccountId is null)
        {
            return BadRequest(new { error = "Fill in your business profile first." });
        }

        var result = await approvals.SubmitAsync(businessId.Value, AccountId.Value, ct);
        return result.Ok
            ? Ok(result.Value)
            : result.Code == ResultCode.NotFound
                ? NotFound(new { error = result.Error })
                : BadRequest(new { error = result.Error });
    }
}

/// <summary>
/// The Super Admin's side: the businesses waiting, and the one decision each
/// needs — approve, or reject with a reason. An approved business can later
/// be suspended and reactivated.
/// </summary>
[Route("api/admin/education/approvals")]
[Authorize(Roles = "superadmin")]
public class AdminBusinessApprovalsController(BusinessApprovalService approvals) : ApiControllerBase
{
    /// <param name="filter">"pending", "approved", "rejected", "suspended", or nothing for all.</param>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<BusinessApprovalDto>>> List(
        [FromQuery] string? filter, CancellationToken ct) =>
        Ok(await approvals.ListAsync(filter, ct));

    [HttpPost("decide")]
    public async Task<IActionResult> Decide(BusinessApprovalDecisionRequest req, CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized();
        }
        var error = await approvals.DecideAsync(req, AccountId.Value, ct);
        return error is null ? NoContent() : BadRequest(new { error });
    }
}
