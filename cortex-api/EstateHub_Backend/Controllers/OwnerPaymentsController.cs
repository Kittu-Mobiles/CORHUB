using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Payments to owners through CorHub's Razorpay — room and service booking
/// advances, education registration fees — and the Super Admin's payouts.
///
/// Reads are GET, writes are POST. The deployment target rejects PUT, DELETE
/// and PATCH, so this API never uses them.
/// </summary>
[Route("api/payments/owner")]
[Authorize]
public class OwnerPaymentsController(
    OwnerPaymentService payments,
    ISubscriptionService subscriptions,
    IBusinessResolver businesses) : ApiControllerBase
{
    /* -------------------------------- the user ------------------------------ */

    /// <summary>Opens a Razorpay order for an advance or fee. The amount comes from the booking, not the browser.</summary>
    [HttpPost("order")]
    public async Task<ActionResult<PaymentOrderDto>> Order(StartOwnerPaymentRequest req, CancellationToken ct)
    {
        if (AccountId is not { } id)
        {
            return Unauthorized();
        }

        // A customer on the free trial can look, not book — the same rule as before.
        if (req.Kind == OwnerPaymentService.Room
            && await subscriptions.UserBlockedFromActingAsync(id, ct) is { } blocked)
        {
            return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked, needPlan = true });
        }

        return Render(await payments.StartAsync(id, req, ct));
    }

    /// <summary>What the checkout handed back. Verified here; only then is the booking or fee marked paid.</summary>
    [HttpPost("verify")]
    public async Task<ActionResult<OwnerPaymentResultDto>> Verify(VerifyPaymentRequest req, CancellationToken ct) =>
        AccountId is { } id ? Render(await payments.ConfirmAsync(id, req, ct)) : Unauthorized();

    /* -------------------------------- the owner ----------------------------- */

    /// <summary>What CorHub holds for this owner, and what it has sent.</summary>
    [HttpGet("mine")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<IReadOnlyList<OwnerPayoutGroupDto>>> Mine(CancellationToken ct)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        return businessId is null
            ? Ok(Array.Empty<OwnerPayoutGroupDto>())
            : Ok(await payments.PayoutsAsync(businessId, ct));
    }

    /* ----------------------------- the Super Admin -------------------------- */

    /// <summary>Every owner CorHub owes money to, or has paid.</summary>
    [HttpGet("payouts")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<IReadOnlyList<OwnerPayoutGroupDto>>> Payouts(CancellationToken ct) =>
        Ok(await payments.PayoutsAsync(null, ct));

    [HttpPost("payouts/sent")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<object>> Sent(MarkPayoutSentRequest req, CancellationToken ct)
    {
        if (AccountId is not { } id)
        {
            return Unauthorized();
        }
        var result = await payments.MarkSentAsync(req, id, ct);
        return result.Ok ? Ok(new { marked = result.Value }) : BadRequest(new { error = result.Error });
    }

    [HttpPost("payouts/refund")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<object>> Refund(OwnerPaymentIdRequest req, CancellationToken ct)
    {
        if (AccountId is not { } id)
        {
            return Unauthorized();
        }
        var result = await payments.RefundAsync(req.PaymentId, id, ct);
        if (result.Ok)
        {
            return Ok(new { message = result.Value });
        }
        return result.Code == ResultCode.NotFound
            ? NotFound(new { error = result.Error })
            : BadRequest(new { error = result.Error });
    }

    /* -------------------------------- plumbing ------------------------------ */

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
