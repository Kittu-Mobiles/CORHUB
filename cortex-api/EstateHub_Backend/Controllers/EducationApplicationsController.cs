using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Admission applications: a parent or student applies and pays the
/// registration fee; the institute moves the application along and confirms
/// the fee has arrived.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/education/applications")]
[Authorize]
public class EducationApplicationsController(
    EducationApplicationService applications,
    IBusinessResolver businesses,
    ISubscriptionService subscriptions) : ApiControllerBase
{
    private const string OwnerRoles = "owner,superadmin";

    /* ----------------------------- the applicant ---------------------------- */

    [HttpGet("mine")]
    public async Task<ActionResult<IEnumerable<EducationApplicationDto>>> Mine(CancellationToken ct) =>
        AccountId is null ? Unauthorized() : Ok(await applications.MineAsync(AccountId.Value, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<EducationApplicationDto>> Get(Guid id, CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized();
        }
        var row = await applications.GetAsync(AccountId.Value, id, ct);
        return row is null ? NotFound(new { error = "That application no longer exists." }) : Ok(row);
    }

    /// <summary>Starts a draft when the body has no id; saves the draft when it has.</summary>
    [HttpPost("save")]
    public async Task<ActionResult<EducationApplicationDto>> Save(SaveApplicationRequest req, CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized();
        }

        // A customer on the free trial can look, not apply. Ask for a plan.
        var blocked = await subscriptions.UserBlockedFromActingAsync(AccountId, ct);
        if (blocked is not null)
        {
            return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked, needPlan = true });
        }

        return Render(await applications.SaveAsync(AccountId.Value, req, ct));
    }

    /// <summary>
    /// Attaches a file. Multipart: `applicationId`, `kind` ("photo", "marks",
    /// "id", "transfer" or "other") and the file in `file`.
    /// </summary>
    [HttpPost("documents/add")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<ActionResult<EducationApplicationDto>> AddDocument(
        [FromForm] Guid applicationId, [FromForm] string? kind, IFormFile file, CancellationToken ct)
    {
        if (AccountId is not { } accountId)
        {
            return Unauthorized();
        }
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "Choose a file to upload." });
        }
        if (file.Length > 8 * 1024 * 1024)
        {
            return BadRequest(new { error = "That file is over 8 MB. Use a smaller scan or photo." });
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);

        return Render(await applications.AddDocumentAsync(
            accountId, applicationId, kind, buffer.ToArray(),
            file.FileName ?? "document", file.ContentType ?? "application/octet-stream", ct));
    }

    [HttpPost("documents/remove")]
    public async Task<ActionResult<EducationApplicationDto>> RemoveDocument(
        ApplicationDocumentRemoveRequest req, CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Render(await applications.RemoveDocumentAsync(AccountId.Value, req.Id, req.DocumentId, ct));

    [HttpPost("submit")]
    public async Task<ActionResult<EducationApplicationDto>> Submit(ApplicationIdRequest req, CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized();
        }

        var blocked = await subscriptions.UserBlockedFromActingAsync(AccountId, ct);
        if (blocked is not null)
        {
            return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked, needPlan = true });
        }

        return Render(await applications.SubmitAsync(AccountId.Value, req.Id, ct));
    }

    [HttpPost("withdraw")]
    public async Task<ActionResult<EducationApplicationDto>> Withdraw(ApplicationIdRequest req, CancellationToken ct) =>
        AccountId is null ? Unauthorized() : Render(await applications.WithdrawAsync(AccountId.Value, req.Id, ct));

    /// <summary>Throws away a draft that was never submitted.</summary>
    [HttpPost("remove")]
    public async Task<IActionResult> Remove(ApplicationIdRequest req, CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized();
        }
        var error = await applications.RemoveDraftAsync(AccountId.Value, req.Id, ct);
        return error is null ? NoContent() : BadRequest(new { error });
    }

    /* ---------------------------- the registration fee --------------------- */

    /// <summary>How much is due, and the institute's UPI ID or bank account to send it to.</summary>
    [HttpGet("{id:guid}/fee")]
    public async Task<ActionResult<ApplicationFeeInfoDto>> Fee(Guid id, CancellationToken ct) =>
        AccountId is null ? Unauthorized() : Render(await applications.FeeInfoAsync(AccountId.Value, id, ct));

    /// <summary>
    /// The transaction id and the receipt screenshot, after paying the
    /// institute directly. Multipart: `applicationId`, `method`, `reference`
    /// and the receipt in `file`.
    /// </summary>
    [HttpPost("pay")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<ActionResult<EducationApplicationDto>> Pay(
        [FromForm] Guid applicationId,
        [FromForm] string? method,
        [FromForm] string? reference,
        IFormFile file,
        CancellationToken ct)
    {
        if (AccountId is not { } accountId)
        {
            return Unauthorized();
        }
        // Registration fees are paid through CorHub's Razorpay now (POST api/payments/owner/order).
        if (accountId != Guid.Empty)
        {
            return BadRequest(new { error = "Payments are made online through Razorpay now. Press Pay on the screen — UPI, cards, net banking and wallets all work there." });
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

        return Render(await applications.PayAsync(
            accountId, applicationId, method ?? "upi", reference ?? "", buffer.ToArray(),
            file.FileName ?? "receipt.png", file.ContentType ?? "image/png", ct));
    }

    /* -------------------------------- the institute ------------------------ */

    [HttpGet("owner")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<IEnumerable<EducationApplicationDto>>> ForOwner(CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        return businessId is null
            ? Ok(Array.Empty<EducationApplicationDto>())
            : Ok(await applications.ForBusinessAsync(businessId.Value, ct));
    }

    /// <summary>Moves an application along, sets an interview, or declines it.</summary>
    [HttpPost("owner/set-status")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<EducationApplicationDto>> SetStatus(ApplicationStatusRequest req, CancellationToken ct) =>
        Render(await applications.SetStatusAsync(await CallerAsync(ct) ?? Guid.Empty, req, ct));

    /// <summary>Says whether the registration fee has arrived. Yes admits the student and raises the bill.</summary>
    [HttpPost("owner/confirm-payment")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<EducationApplicationDto>> ConfirmPayment(
        ApplicationPaymentRequest req, CancellationToken ct) =>
        Render(await applications.ConfirmPaymentAsync(await CallerAsync(ct) ?? Guid.Empty, req, ct));

    private Task<Guid?> CallerAsync(CancellationToken ct) =>
        businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);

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

/// <summary>Every submitted application, for the Super Admin to look things up when somebody asks for help. Read-only.</summary>
[Route("api/admin/education/applications")]
[Authorize(Roles = "superadmin")]
public class AdminEducationApplicationsController(EducationApplicationService applications) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<EducationApplicationDto>>> List([FromQuery] string? q, CancellationToken ct) =>
        Ok(await applications.AdminListAsync(q, ct));
}
