using EstateHub.BusinessLayer.Interfaces;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Messages from a customer to a business about one listing.
///
/// Sending is open to anyone, signed in or not: the whole reason this exists
/// is a customer who could not get through on the phone, and making them
/// register first would defeat it. Reading an inbox needs the owner.
/// </summary>
[Route("api/messages")]
public class MessagesController(
    IMessageService messages,
    IBusinessResolver businesses,
    ISubscriptionService subscriptions)
    : ApiControllerBase
{
    /// <summary>Sends a message from a property or service page.</summary>
    [HttpPost("send")]
    [Authorize]
    public async Task<ActionResult<MessageThreadDto>> Send(
        SendMessageRequest req, CancellationToken ct)
    {
        // A customer on the free trial can look, not write. Ask for a plan.
        var blocked = await subscriptions.UserBlockedFromActingAsync(AccountId, ct);
        if (blocked is not null)
        {
            return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked, needPlan = true });
        }

        return Render(await messages.SendAsync(req, AccountId, ct));
    }

    /// <summary>The owner's inbox. `?unread=true` for just the new ones.</summary>
    [HttpGet("inbox")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<IEnumerable<MessageThreadDto>>> Inbox(
        [FromQuery] bool unread = false, CancellationToken ct = default)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        return businessId is null
            ? Ok(Array.Empty<MessageThreadDto>())
            : Ok(await messages.InboxAsync(businessId.Value, unread, ct));
    }

    /// <summary>What the notification bell shows.</summary>
    [HttpGet("unread-count")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<UnreadCountDto>> Unread(CancellationToken ct)
    {
        var businessId = await businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);
        return businessId is null
            ? Ok(new UnreadCountDto(0, 0))
            : Ok(await messages.UnreadAsync(businessId.Value, ct));
    }

    [HttpGet("{id:guid}")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<MessageThreadDto>> Thread(Guid id, CancellationToken ct)
    {
        var row = await messages.ThreadAsync(id, BusinessId, IsSuperAdmin, ct);
        return row is null ? NotFound() : Ok(row);
    }

    /// <summary>The owner answers. Answering also marks the thread read.</summary>
    [HttpPost("reply")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<MessageThreadDto>> Reply(
        ReplyMessageRequest req, CancellationToken ct) =>
        Render(await messages.ReplyAsync(req.ThreadId, req.Body, BusinessId, IsSuperAdmin, ct));

    /// <summary>Clears the notification without writing back.</summary>
    [HttpPost("mark-read")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<IActionResult> MarkRead(ThreadIdRequest req, CancellationToken ct)
    {
        var result = await messages.MarkReadAsync(req.ThreadId, BusinessId, IsSuperAdmin, ct);
        return result.Ok ? NoContent() : Fail(result.Code, result.Error);
    }

    /* ------------------------------ the customer --------------------------- */

    /// <summary>
    /// The other side of the same conversations. Any signed-in account can
    /// read its own — an owner is somebody else's customer too.
    /// </summary>
    [HttpGet("mine")]
    [Authorize]
    public async Task<ActionResult<IEnumerable<MessageThreadDto>>> MyThreads(
        [FromQuery] bool unread = false, CancellationToken ct = default) =>
        AccountId is null
            ? Ok(Array.Empty<MessageThreadDto>())
            : Ok(await messages.CustomerThreadsAsync(AccountId.Value, unread, ct));

    /// <summary>What the bell shows a customer: replies they have not read.</summary>
    [HttpGet("mine/unread-count")]
    [Authorize]
    public async Task<ActionResult<UnreadCountDto>> MyUnread(CancellationToken ct) =>
        AccountId is null
            ? Ok(new UnreadCountDto(0, 0))
            : Ok(await messages.CustomerUnreadAsync(AccountId.Value, ct));

    [HttpGet("mine/{id:guid}")]
    [Authorize]
    public async Task<ActionResult<MessageThreadDto>> MyThread(Guid id, CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized();
        }

        var row = await messages.CustomerThreadAsync(id, AccountId.Value, ct);
        return row is null ? NotFound() : Ok(row);
    }

    /// <summary>The customer writes again. This also marks the replies read.</summary>
    [HttpPost("mine/reply")]
    [Authorize]
    public async Task<ActionResult<MessageThreadDto>> MyReply(
        CustomerReplyRequest req, CancellationToken ct)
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

        return Render(await messages.CustomerReplyAsync(req.ThreadId, req.Body, AccountId.Value, ct));
    }

    /// <summary>Clears the customer's notification without writing back.</summary>
    [HttpPost("mine/mark-read")]
    [Authorize]
    public async Task<IActionResult> MyMarkRead(ThreadIdRequest req, CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized();
        }

        var result = await messages.CustomerMarkReadAsync(req.ThreadId, AccountId.Value, ct);
        return result.Ok ? NoContent() : Fail(result.Code, result.Error);
    }

    /* ------------------------------- plumbing ------------------------------ */

    private ActionResult<MessageThreadDto> Render(Result<MessageThreadDto> result) =>
        result.Ok ? Ok(result.Value) : Fail(result.Code, result.Error);

    private ActionResult Fail(ResultCode code, string? error) => code switch
    {
        ResultCode.NotFound => NotFound(new { error }),
        ResultCode.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error }),
        _ => BadRequest(new { error })
    };
}
