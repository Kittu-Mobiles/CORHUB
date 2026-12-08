using EstateHub.BusinessLayer.Interfaces;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Paying the Super Admin directly by UPI or bank transfer, then telling them.
/// The customer's half is any signed-in account; deciding is the Super Admin's.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/payments/direct")]
[Authorize]
public class DirectPaymentsController(IDirectPaymentService direct, IBankStatementService bank) : ApiControllerBase
{
    /* ------------------------------- customer ------------------------------ */

    /// <summary>Where to send the money, and where this account's last claim stands.</summary>
    [HttpGet]
    public async Task<ActionResult<DirectPayInfoDto>> Info(CancellationToken ct) =>
        AccountId is { } id ? Ok(await direct.InfoAsync(id, ct)) : Unauthorized();

    /// <summary>
    /// The transaction id. Saved as waiting; if a bank statement already
    /// uploaded shows the full amount against it, the plan goes on right now.
    /// </summary>
    [HttpPost("claim")]
    public async Task<ActionResult<DirectClaimDto>> Claim(
        SubmitDirectClaimRequest req, CancellationToken ct)
    {
        if (AccountId is not { } id)
        {
            return Unauthorized();
        }
        if (RazorpayOnly)
        {
            return BadRequest(new { error = RazorpayOnlyMessage });
        }

        var result = await direct.SubmitAsync(id, req, ct);
        if (!result.Ok)
        {
            return Render(result);
        }

        await bank.MatchAsync(ct);
        var now = (await direct.InfoAsync(id, ct)).LatestClaim;
        return Ok(now is not null && now.Id == result.Value!.Id ? now : result.Value);
    }

    /// <summary>
    /// The transaction id with the payment receipt (a screenshot) and the text
    /// the payer's device read from it. If the receipt checks out the plan goes
    /// on now; the bank statement confirms it later.
    /// </summary>
    [HttpPost("receipt")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<ActionResult<DirectClaimDto>> Receipt(
        [FromForm] Guid planId,
        [FromForm] string? method,
        [FromForm] string? reference,
        [FromForm] string? receiptText,
        IFormFile file,
        CancellationToken ct)
    {
        if (AccountId is not { } id)
        {
            return Unauthorized();
        }
        if (RazorpayOnly)
        {
            return BadRequest(new { error = RazorpayOnlyMessage });
        }
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "Upload the screenshot of your payment receipt." });
        }
        if (file.Length > 10 * 1024 * 1024)
        {
            return BadRequest(new { error = "That image is over 10 MB. Upload a normal screenshot." });
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);

        var result = await direct.SubmitReceiptAsync(
            id,
            new SubmitDirectClaimRequest(planId, method ?? "upi", reference ?? ""),
            receiptText,
            buffer.ToArray(),
            file.FileName ?? "receipt.png",
            file.ContentType ?? "image/png",
            ct);
        if (!result.Ok)
        {
            return Render(result);
        }

        // A statement already uploaded may confirm it on the spot.
        await bank.MatchAsync(ct);
        var now = (await direct.InfoAsync(id, ct)).LatestClaim;
        return Ok(now is not null && now.Id == result.Value!.Id ? now : result.Value);
    }

    /* ------------------------------ super admin ---------------------------- */

    [HttpGet("claims")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<IEnumerable<DirectClaimDto>>> Claims(
        [FromQuery] string? status, CancellationToken ct) =>
        Ok(await direct.ClaimsAsync(status, ct));

    [HttpPost("approve")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<DirectClaimDto>> Approve(
        DecideDirectClaimRequest req, CancellationToken ct) =>
        Render(await direct.ApproveAsync(req.PaymentId, ct));

    [HttpPost("reject")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<DirectClaimDto>> Reject(
        DecideDirectClaimRequest req, CancellationToken ct) =>
        Render(await direct.RejectAsync(req.PaymentId, req.Reason, ct));

    [HttpGet("settings")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<PayeeDetailsDto>> Settings(CancellationToken ct) =>
        Ok(await direct.PayeeAsync(ct));

    [HttpPost("settings")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<PayeeDetailsDto>> SaveSettings(
        SavePayeeDetailsRequest req, CancellationToken ct) =>
        AccountId is { } id ? Render(await direct.SavePayeeAsync(req, id, ct)) : Unauthorized();

    /* ------------------------------- plumbing ------------------------------ */

    /// <summary>
    /// Plans are paid through Razorpay only (26 Nov 2026). New UPI / bank
    /// claims are refused; the Super Admin can still settle the ones already sent.
    /// </summary>
    private static readonly bool RazorpayOnly = true;

    private const string RazorpayOnlyMessage =
        "Plans are now paid online through Razorpay. Choose the plan and press Pay — UPI, cards, "
        + "net banking and wallets all work there.";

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
