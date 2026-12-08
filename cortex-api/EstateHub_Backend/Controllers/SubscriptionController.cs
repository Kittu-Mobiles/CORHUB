using EstateHub.BusinessLayer.Interfaces;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// What the signed-in account is entitled to, and how it changes that.
///
/// The price list is <c>/api/plans</c>; this is the account's own standing
/// against it — the trial, the plan, the limits and how much of them is used.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/subscription")]
[Authorize]
public class SubscriptionController(ISubscriptionService subscriptions) : ApiControllerBase
{
    /// <summary>
    /// Where this account stands: status, days left, plan, limits and usage.
    /// One call, because a screen showing "3 of 5 listings" needs all of it.
    /// </summary>
    [HttpGet("me")]
    public async Task<ActionResult<EntitlementDto>> Me(CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Ok(await subscriptions.ForAccountAsync(AccountId.Value, ct));

    /// <summary>
    /// Puts this account on a free plan. Paid plans are refused here: they go
    /// on through a payment (direct UPI/bank claim or Razorpay), never on the
    /// caller's say-so.
    /// </summary>
    [HttpPost("subscribe")]
    public async Task<ActionResult<EntitlementDto>> Subscribe(
        SubscribeRequest req, CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Render(await subscriptions.ChooseFreePlanAsync(AccountId.Value, req.PlanId, ct));

    /// <summary>
    /// Stops the plan renewing. It runs to the end of the period first —
    /// somebody who has paid for the month keeps the month.
    /// </summary>
    [HttpPost("cancel")]
    public async Task<ActionResult<EntitlementDto>> Cancel(CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Render(await subscriptions.CancelAsync(AccountId.Value, ct));

    /// <summary>
    /// Which of the four trades this owner works in. The plan says how many;
    /// this says which.
    /// </summary>
    [HttpPost("service-types")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<EntitlementDto>> SetServiceTypes(
        SetServiceTypesRequest req, CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Render(await subscriptions.SetServiceTypesAsync(AccountId.Value, req.Types, ct));

    /* ------------------------------ Super Admin ---------------------------- */

    /*
     * Who is subscribed to what, and the two levers for putting it right by
     * hand. Super Admin only — these read every account on the platform and
     * hand out paid time, which is nobody else's business.
     *
     * They sit under this controller rather than /api/admin because they are
     * about subscriptions, and the rules they have to keep — what an audience
     * means, when a row has quietly lapsed — live in the same service as the
     * self-serve path. Split across two services those rules drift apart.
     */

    /// <summary>
    /// What each side gets for free today: how many days, and whether the
    /// trial is running at all.
    /// </summary>
    [HttpGet("admin/trials")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<TrialPolicyDto>> Trials(CancellationToken ct) =>
        Ok(await subscriptions.TrialPolicyAsync(ct));

    /// <summary>
    /// Changes one side's free trial, or stops it.
    ///
    /// It decides what the next person to register gets. Nobody already on a
    /// trial is affected — time that has been given stays given, which is why
    /// this is a setting rather than a sweep.
    /// </summary>
    [HttpPost("admin/trials/set")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<TrialPolicyDto>> SetTrial(
        SetTrialRequest req, CancellationToken ct) =>
        Render(await subscriptions.SetTrialAsync(req.Role, req.Days, req.Enabled, ct));

    /// <summary>
    /// Both sides tallied by standing, and every plan with the number of
    /// accounts on it. The cards at the top of the screen.
    /// </summary>
    [HttpGet("admin/overview")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<SubscriptionOverviewDto>> Overview(CancellationToken ct) =>
        Ok(await subscriptions.OverviewAsync(ct));

    /// <summary>
    /// The subscriber list, optionally narrowed by <c>?role=</c>,
    /// <c>?status=</c> or a name or email fragment in <c>?q=</c>.
    /// </summary>
    [HttpGet("admin/subscribers")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<IEnumerable<SubscriberDto>>> Subscribers(
        [FromQuery] string? role,
        [FromQuery] string? status,
        [FromQuery] string? q,
        CancellationToken ct) =>
        Ok(await subscriptions.SubscribersAsync(role, status, q, ct));

    /// <summary>
    /// Adds days to one account's end date. For a goodwill extension, or to
    /// cover a stretch somebody has already paid for.
    /// </summary>
    [HttpPost("admin/extend")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<SubscriberDto>> Extend(
        ExtendSubscriptionRequest req, CancellationToken ct) =>
        Render(await subscriptions.ExtendAsync(req.AccountId, req.Days, ct));

    /// <summary>
    /// Puts an account on a plan by hand, for money taken outside the
    /// platform — a transfer, cash, a cheque.
    /// </summary>
    [HttpPost("admin/apply-plan")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<SubscriberDto>> ApplyPlan(
        ApplyPlanRequest req, CancellationToken ct) =>
        Render(await subscriptions.ApplyPlanAsync(req.AccountId, req.PlanId, req.Months, ct));

    /// <summary>Ends one account's trial or plan now.</summary>
    [HttpPost("admin/stop")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<SubscriberDto>> Stop(
        StopSubscriptionRequest req, CancellationToken ct) =>
        Render(await subscriptions.StopAsync(req.AccountId, ct));

    /* ------------------------------- plumbing ------------------------------ */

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
