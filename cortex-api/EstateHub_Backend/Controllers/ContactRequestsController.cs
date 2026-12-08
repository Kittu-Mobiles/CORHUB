using EstateHub.BusinessLayer.Interfaces;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Permission to contact an owner.
///
/// Nothing here is open to a visitor. The whole point is that an owner decides
/// who gets their number, and that needs a person on the other side who can be
/// named, judged, and told the answer — which a signed-out session cannot be.
///
/// Every write is a POST with its target in the body, like the rest of this
/// API: the deployment target rejects PUT, DELETE and PATCH.
/// </summary>
[Route("api/contact-requests")]
[Authorize]
public class ContactRequestsController(
    IContactRequestService requests,
    IBusinessResolver businesses,
    ISubscriptionService subscriptions) : ApiControllerBase
{
    /* ------------------------------ the user ------------------------------- */

    /// <summary>
    /// Asks an owner to be let through to their phone or WhatsApp. Named "Ask"
    /// rather than "Request" so it does not shadow ControllerBase.Request, the
    /// HttpRequest for the call being served.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<ContactRequestDto>> Ask(
        RequestContactRequest req, CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized(new { error = "Sign in to ask for an owner's contact." });
        }

        // A customer on the free trial can look, not contact. Ask for a plan.
        var blocked = await subscriptions.UserBlockedFromActingAsync(AccountId, ct);
        if (blocked is not null)
        {
            return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked, needPlan = true });
        }

        return Render(await requests.RequestAsync(req, AccountId.Value, ct));
    }

    /// <summary>What this user has asked for, and what came back.</summary>
    [HttpGet("mine")]
    public async Task<ActionResult<IEnumerable<ContactRequestDto>>> Mine(CancellationToken ct) =>
        AccountId is null
            ? Ok(Array.Empty<ContactRequestDto>())
            : Ok(await requests.MineAsync(AccountId.Value, ct));

    /// <summary>The user's badge: answers they have not read yet.</summary>
    [HttpGet("mine/counts")]
    public async Task<ActionResult<ContactRequestCountsDto>> MyCounts(CancellationToken ct) =>
        AccountId is null
            ? Ok(new ContactRequestCountsDto(0, 0, 0))
            : Ok(await requests.RequesterCountsAsync(AccountId.Value, ct));

    /// <summary>Reading the answers clears the badge.</summary>
    [HttpPost("mine/seen")]
    public async Task<IActionResult> MySeen(CancellationToken ct)
    {
        if (AccountId is not null)
        {
            await requests.MarkSeenByRequesterAsync(AccountId.Value, ct);
        }
        return NoContent();
    }

    /// <summary>
    /// One business's contact panel for this caller: the numbers they may see,
    /// and where each request stands if they may not.
    /// </summary>
    [HttpGet("access/{businessId:guid}")]
    public async Task<ActionResult<ContactAccessDto>> Access(
        Guid businessId, CancellationToken ct) =>
        Ok(await requests.AccessAsync(businessId, AccountId, IsSuperAdmin, ct));

    /* ------------------------------ the owner ------------------------------ */

    /// <summary>Who is asking to reach this business.</summary>
    [HttpGet("inbox")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<IEnumerable<ContactRequestDto>>> Inbox(CancellationToken ct)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        return businessId is null
            ? Ok(Array.Empty<ContactRequestDto>())
            : Ok(await requests.InboxAsync(businessId.Value, ct));
    }

    /// <summary>The owner's badge: requests waiting on them.</summary>
    [HttpGet("counts")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<ContactRequestCountsDto>> Counts(CancellationToken ct)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        return businessId is null
            ? Ok(new ContactRequestCountsDto(0, 0, 0))
            : Ok(await requests.OwnerCountsAsync(businessId.Value, ct));
    }

    /// <summary>Accepts or refuses. A refusal must say why — the user reads it.</summary>
    [HttpPost("decide")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<ContactRequestDto>> Decide(
        DecideContactRequest req, CancellationToken ct)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        return businessId is null
            ? BadRequest(new { error = "Fill in your business profile first." })
            : Render(await requests.DecideAsync(req, businessId.Value, ct));
    }

    /// <summary>Opening the queue clears the owner's badge.</summary>
    [HttpPost("seen")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<IActionResult> Seen(CancellationToken ct)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        if (businessId is not null)
        {
            await requests.MarkSeenByOwnerAsync(businessId.Value, ct);
        }
        return NoContent();
    }

    /* ------------------------------- plumbing ------------------------------ */

    private ActionResult<T> Render<T>(Result<T> result) => result.Ok
        ? Ok(result.Value)
        : result.Code switch
        {
            ResultCode.NotFound => NotFound(new { error = result.Error }),
            ResultCode.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.Error }),
            _ => BadRequest(new { error = result.Error })
        };
}
