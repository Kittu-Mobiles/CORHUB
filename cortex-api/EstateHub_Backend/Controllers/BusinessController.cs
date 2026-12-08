using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// The owner's business profile — the card a customer reads before deciding
/// to call, and what decides which directories the business appears in.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/business")]
public class BusinessController(
    IBusinessService businesses,
    IBusinessResolver resolver,
    IContactRequestService contacts) : ApiControllerBase
{
    /// <summary>
    /// A profile carries both the phone number and the WhatsApp number, and
    /// they are granted separately, so each is checked against its own channel
    /// before the card leaves the server.
    /// </summary>
    private async Task<BusinessDto> MaskAsync(BusinessDto row, CancellationToken ct) =>
        IsSuperAdmin
            ? row
            : row.HideContact(
                await contacts.GrantedBusinessesAsync(AccountId, ContactChannel.Phone, ct),
                await contacts.GrantedBusinessesAsync(AccountId, ContactChannel.Whatsapp, ct));

    /* -------------------------------- reading ------------------------------ */

    /// <summary>
    /// The caller's own profile. Null-ish rather than 404 on a first visit:
    /// having no profile yet is a normal state, not an error.
    /// </summary>
    [HttpGet("mine")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<BusinessDto>> Mine(CancellationToken ct)
    {
        var businessId = await resolver.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        if (businessId is not null)
        {
            var byId = await businesses.GetAsync(businessId.Value, ct);
            if (byId is not null)
            {
                return Ok(byId);
            }
        }

        if (AccountId is null)
        {
            return NoContent();
        }

        var mine = await businesses.ForOwnerAsync(AccountId.Value, ct);
        return mine is null ? NoContent() : Ok(mine);
    }

    /// <summary>One business's public profile, for the card on a listing.</summary>
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<BusinessDto>> Get(Guid id, CancellationToken ct)
    {
        var row = await businesses.GetAsync(id, ct);
        if (row is null)
        {
            return NotFound();
        }

        var masked = await MaskAsync(row, ct);
        // Verification papers (GST, ID) and the owner's email are for the owner and
        // the Super Admin only, never on the public card (27 Nov 2026).
        if (!IsSuperAdmin && BusinessId != id)
        {
            masked = masked with { Documents = [], Email = null };
        }
        return Ok(masked);
    }

    /* -------------------------------- writing ------------------------------ */

    /// <summary>
    /// Saves the profile. Creates it on the first call and updates it after
    /// that, so the screen does not have to know which it is doing.
    /// </summary>
    [HttpPost("save")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<BusinessDto>> Save(SaveBusinessRequest req, CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized();
        }

        // A super admin editing the demo business acts as its real owner, so
        // ownership never silently changes hands.
        var businessId = await resolver.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        var ownerId = AccountId.Value;

        if (IsSuperAdmin && businessId is not null)
        {
            var existing = await businesses.GetAsync(businessId.Value, ct);
            if (existing is not null)
            {
                ownerId = existing.OwnerId;
            }
        }

        return Render(await businesses.SaveAsync(req, ownerId, businessId, ct));
    }

    /// <summary>Replaces the categories and services the business covers.</summary>
    [HttpPost("categories")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<BusinessDto>> Categories(
        SaveCategoriesRequest req, CancellationToken ct) =>
        await WithBusiness(ct, id => businesses.SaveCategoriesAsync(req, id, ct));

    /// <summary>Adds work photos, already uploaded through /api/media.</summary>
    [HttpPost("photos")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<BusinessDto>> AddPhotos(
        AddBusinessPhotosRequest req, CancellationToken ct) =>
        await WithBusiness(ct, id => businesses.AddPhotosAsync(req.Urls, id, ct));

    [HttpPost("photos/remove")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<BusinessDto>> RemovePhoto(
        RemoveBusinessPhotoRequest req, CancellationToken ct) =>
        await WithBusiness(ct, id => businesses.RemovePhotoAsync(req.PhotoId, id, ct));

    /// <summary>Adds verification papers, already uploaded through /api/media.</summary>
    [HttpPost("documents")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<BusinessDto>> AddDocuments(
        AddBusinessDocumentsRequest req, CancellationToken ct) =>
        await WithBusiness(ct, id => businesses.AddDocumentsAsync(req.Documents, id, ct));

    [HttpPost("documents/remove")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<BusinessDto>> RemoveDocument(
        RemoveBusinessDocumentRequest req, CancellationToken ct) =>
        await WithBusiness(ct, id => businesses.RemoveDocumentAsync(req.DocumentId, id, ct));

    /* ------------------------------- plumbing ------------------------------ */

    /// <summary>
    /// Everything except the first save needs a profile to already exist, and
    /// says so in the same words rather than each endpoint inventing its own.
    /// </summary>
    private async Task<ActionResult<BusinessDto>> WithBusiness(
        CancellationToken ct, Func<Guid, Task<Result<BusinessDto>>> work)
    {
        var businessId = await resolver.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        if (businessId is null)
        {
            return BadRequest(new { error = "Fill in your business profile first." });
        }

        return Render(await work(businessId.Value));
    }

    private ActionResult<BusinessDto> Render(Result<BusinessDto> result) =>
        result.Ok ? Ok(result.Value) : Fail(result.Code, result.Error);

    private ActionResult Fail(ResultCode code, string? error) => code switch
    {
        ResultCode.NotFound => NotFound(new { error }),
        ResultCode.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error }),
        _ => BadRequest(new { error })
    };
}
