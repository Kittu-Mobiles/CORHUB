using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Ratings and reviews. Anybody can read a business's reviews; a customer who
/// really dealt with the business can write one; the owner can reply and can
/// report a review for the Super Admin to look at.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/reviews")]
public class ReviewsController(
    ReviewService reviews,
    IBusinessResolver businesses,
    ISubscriptionService subscriptions) : ApiControllerBase
{
    private const string OwnerRoles = "owner,superadmin";

    /* -------------------------------- reading ------------------------------ */

    [HttpGet("business/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<ReviewPageDto>> ForBusiness(
        Guid id, [FromQuery] int page = 1, CancellationToken ct = default)
    {
        var result = await reviews.ForBusinessAsync(id, AccountId, page, ct);
        return result is null ? NotFound(new { error = "That business is not on CorHub." }) : Ok(result);
    }

    /// <summary>Whether the caller may review this business, and what they wrote if they already have.</summary>
    [HttpGet("can-review/{id:guid}")]
    [Authorize]
    public async Task<ActionResult<CanReviewDto>> CanReview(Guid id, CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized();
        }
        var result = await reviews.CanReviewAsync(AccountId.Value, id, ct);
        return result is null ? NotFound(new { error = "That business is not on CorHub." }) : Ok(result);
    }

    [HttpGet("mine")]
    [Authorize]
    public async Task<ActionResult<IEnumerable<ReviewDto>>> Mine(CancellationToken ct) =>
        AccountId is null ? Unauthorized() : Ok(await reviews.MineAsync(AccountId.Value, ct));

    /* -------------------------------- writing ------------------------------ */

    /// <summary>Writes the caller's review, or changes the one they wrote.</summary>
    [HttpPost("save")]
    [Authorize]
    public async Task<ActionResult<ReviewDto>> Save(SaveReviewRequest req, CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized();
        }

        // A customer on the free trial can look, not review. Ask for a plan.
        var blocked = await subscriptions.UserBlockedFromActingAsync(AccountId, ct);
        if (blocked is not null)
        {
            return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked, needPlan = true });
        }

        return Render(await reviews.SaveAsync(AccountId.Value, req, ct));
    }

    /* -------------------------------- the owner ---------------------------- */

    [HttpGet("owner")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<ReviewPageDto>> ForOwner(CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        return businessId is null
            ? BadRequest(new { error = "Fill in your business profile first." })
            : Ok(await reviews.ForOwnerAsync(businessId.Value, ct));
    }

    [HttpPost("owner/reply")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<ReviewDto>> Reply(ReviewReplyRequest req, CancellationToken ct) =>
        Render(await reviews.ReplyAsync(await CallerAsync(ct) ?? Guid.Empty, req, ct));

    /// <summary>Asks the Super Admin to look at a review. An owner cannot hide one.</summary>
    [HttpPost("owner/report")]
    [Authorize(Roles = OwnerRoles)]
    public async Task<ActionResult<ReviewDto>> Report(ReviewReportRequest req, CancellationToken ct) =>
        Render(await reviews.ReportAsync(await CallerAsync(ct) ?? Guid.Empty, req, ct));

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

/// <summary>
/// The Super Admin's side of reviews: every review, the ones an owner has
/// reported, and hiding or restoring one.
/// </summary>
[Route("api/admin/reviews")]
[Authorize(Roles = "superadmin")]
public class AdminReviewsController(ReviewService reviews) : ApiControllerBase
{
    /// <param name="filter">"reported", "hidden", or nothing for all.</param>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ReviewDto>>> List(
        [FromQuery] string? filter, [FromQuery] string? q, CancellationToken ct) =>
        Ok(await reviews.AdminListAsync(filter, q, ct));

    /// <summary>Hides a review or puts it back, which also closes any report on it.</summary>
    [HttpPost("set-status")]
    public async Task<ActionResult<ReviewDto>> SetStatus(ReviewStatusRequest req, CancellationToken ct)
    {
        var result = await reviews.AdminSetStatusAsync(req, ct);
        return result.Ok
            ? Ok(result.Value)
            : result.Code == ResultCode.NotFound
                ? NotFound(new { error = result.Error })
                : BadRequest(new { error = result.Error });
    }
}
