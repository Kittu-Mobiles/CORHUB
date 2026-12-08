using EstateHub.BusinessLayer.Interfaces;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// The Super Admin's bank statement: upload it, and every plan payment is
/// checked against the money that really arrived.
///
/// Reads are GET, writes are POST — the deployment target rejects PUT,
/// DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/admin/bank-statement")]
[Authorize(Roles = "superadmin")]
public class BankStatementController(IBankStatementService bank) : ApiControllerBase
{
    private const int MaxBytes = 10 * 1024 * 1024;

    /// <summary>The statement as downloaded from internet banking: .xlsx, .csv, or a bank's HTML ".xls".</summary>
    [HttpPost("upload")]
    [RequestSizeLimit(MaxBytes + 64 * 1024)]
    public async Task<ActionResult<BankUploadResultDto>> Upload(IFormFile file, CancellationToken ct)
    {
        if (AccountId is not { } id)
        {
            return Unauthorized();
        }
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "Choose the statement file to upload." });
        }
        if (file.Length > MaxBytes)
        {
            return BadRequest(new { error = "That file is over 10 MB. Download a shorter period — a month at a time is plenty." });
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);

        var result = await bank.UploadAsync(buffer.ToArray(), file.FileName ?? "statement", id, ct);
        return result.Ok ? Ok(result.Value) : BadRequest(new { error = result.Error });
    }

    /// <summary>Checks the waiting payments again against the lines already uploaded.</summary>
    [HttpPost("match")]
    public async Task<ActionResult<BankMatchResultDto>> Match(CancellationToken ct) =>
        Ok(await bank.MatchAsync(ct));

    [HttpGet("summary")]
    public async Task<ActionResult<BankSummaryDto>> Summary(CancellationToken ct) =>
        Ok(await bank.SummaryAsync(ct));

    [HttpGet("unclaimed")]
    public async Task<ActionResult<IEnumerable<BankLineDto>>> Unclaimed(CancellationToken ct) =>
        Ok(await bank.UnclaimedAsync(ct));

    [HttpPost("ignore")]
    public async Task<ActionResult> Ignore(IgnoreBankLineRequest req, CancellationToken ct)
    {
        var result = await bank.IgnoreAsync(req.LineId, req.Ignored, ct);
        return result.Ok ? Ok(new { ok = true }) : NotFound(new { error = result.Error });
    }
}
