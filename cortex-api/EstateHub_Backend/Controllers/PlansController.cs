using EstateHub.BusinessLayer.Interfaces;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Subscription plans — what the platform sells to owners and to users.
///
/// Reading the live price list is open to anyone: a pricing page is public by
/// definition. Everything that changes it is Super Admin only.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/plans")]
public class PlansController(ISubscriptionPlanService plans) : ApiControllerBase
{
    /* -------------------------------- reading ------------------------------ */

    /// <summary>
    /// The live price list for one side: `?audience=owner` or `?audience=user`.
    /// Active plans only, in the order the Super Admin arranged them.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<IEnumerable<SubscriptionPlanDto>>> Public(
        [FromQuery] string audience, [FromQuery] string? type, [FromQuery] string? country, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(audience)
            ? BadRequest(new { error = "Say which audience: owner or user." })
            : Ok(await plans.PublicAsync(audience, type, country, ct));

    /// <summary>
    /// The countries plans are sold in and the currency each pays in, for the
    /// plans page's "Prices in" switcher. Public, like the price list.
    /// </summary>
    [HttpGet("countries")]
    [AllowAnonymous]
    public async Task<ActionResult<IEnumerable<SellingCountryDto>>> Countries(CancellationToken ct) =>
        Ok(await plans.SellingCountriesAsync(ct));

    /// <summary>
    /// Every plan, active or not, for the admin screen. Optionally one
    /// audience with `?audience=owner`.
    /// </summary>
    [HttpGet("all")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<IEnumerable<SubscriptionPlanDto>>> All(
        [FromQuery] string? audience, CancellationToken ct) =>
        Ok(await plans.AllAsync(audience, ct));

    [HttpGet("{id:guid}")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<SubscriptionPlanDto>> Get(Guid id, CancellationToken ct)
    {
        var row = await plans.GetAsync(id, ct);
        return row is null ? NotFound() : Ok(row);
    }

    /* -------------------------------- writing ------------------------------ */

    /// <summary>
    /// Creates a plan, or replaces one when the body carries its id. One
    /// endpoint for both, so the screen does not have to know which it is doing.
    /// </summary>
    [HttpPost("save")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<SubscriptionPlanDto>> Save(
        SavePlanRequest req, CancellationToken ct) =>
        Render(await plans.SaveAsync(req, ct));

    /// <summary>Takes a plan off sale, or puts it back.</summary>
    [HttpPost("set-active")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<SubscriptionPlanDto>> SetActive(
        SetPlanActiveRequest req, CancellationToken ct) =>
        Render(await plans.SetActiveAsync(req.PlanId, req.Active, ct));

    /// <summary>Moves a plan along its audience's pricing table.</summary>
    [HttpPost("reorder")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<SubscriptionPlanDto>> Reorder(
        ReorderPlanRequest req, CancellationToken ct) =>
        Render(await plans.ReorderAsync(req.PlanId, req.SortOrder, ct));

    /// <summary>
    /// Deletes for good. Deactivating is almost always what is wanted — this
    /// is for clearing a plan created by mistake.
    /// </summary>
    [HttpPost("remove")]
    [Authorize(Roles = "superadmin")]
    public async Task<IActionResult> Remove(PlanIdRequest req, CancellationToken ct)
    {
        var result = await plans.DeleteAsync(req.PlanId, ct);
        return result.Ok
            ? NoContent()
            : result.Code switch
            {
                ResultCode.NotFound => NotFound(new { error = result.Error }),
                _ => BadRequest(new { error = result.Error })
            };
    }

    /* ------------------------------- plumbing ------------------------------ */

    private ActionResult<SubscriptionPlanDto> Render(Result<SubscriptionPlanDto> result) =>
        result.Ok
            ? Ok(result.Value)
            : result.Code switch
            {
                ResultCode.NotFound => NotFound(new { error = result.Error }),
                ResultCode.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.Error }),
                _ => BadRequest(new { error = result.Error })
            };
}
