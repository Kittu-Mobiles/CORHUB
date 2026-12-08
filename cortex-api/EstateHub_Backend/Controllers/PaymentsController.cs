using EstateHub.BusinessLayer.Interfaces;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Paying for a plan.
///
/// Three endpoints, and the split between them matters. Opening an order and
/// confirming one are the signed-in customer's own actions. The webhook is
/// Razorpay talking to the server with nobody signed in, so it is anonymous to
/// ASP.NET and authenticated by a signature over its body instead.
///
/// Nothing here decides whether a payment is real. That is
/// <see cref="IPaymentService"/>, which recomputes the signature from the
/// secret — so a forged POST to /verify gets the same answer as a forged
/// anything else.
///
/// Reads are GET, writes are POST. The deployment target rejects PUT, DELETE
/// and PATCH, so this API never uses them.
/// </summary>
[Route("api/payments")]
[Authorize]
public class PaymentsController(IPaymentService payments) : ApiControllerBase
{
    /// <summary>
    /// Whether card payments are switched on. The screens ask before they show
    /// a Pay button, so a missing key reads as "not set up yet" rather than as
    /// a checkout that fails to open.
    /// </summary>
    [HttpGet("status")]
    public ActionResult<object> Status() => Ok(new { configured = payments.Configured });

    /// <summary>
    /// Opens an order for one plan. The amount comes from the plan as stored,
    /// never from the browser.
    /// </summary>
    [HttpPost("order")]
    public async Task<ActionResult<PaymentOrderDto>> Order(
        CreateOrderRequest req, CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Render(await payments.CreateOrderAsync(AccountId.Value, req.PlanId, req.CountryId, ct));

    /// <summary>
    /// What the checkout handed back. Verified here; the plan goes live only if
    /// the signature holds.
    /// </summary>
    [HttpPost("verify")]
    public async Task<ActionResult<EntitlementDto>> Verify(
        VerifyPaymentRequest req, CancellationToken ct) =>
        AccountId is null
            ? Unauthorized()
            : Render(await payments.ConfirmAsync(AccountId.Value, req, ct));

    /// <summary>
    /// Razorpay's own callback — the path that survives a closed tab.
    ///
    /// Anonymous because Razorpay has no session here, and read as raw text
    /// because the signature covers the exact bytes that were sent: parsing and
    /// re-serialising would change the whitespace and never match.
    /// </summary>
    [HttpPost("webhook")]
    [AllowAnonymous]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync(ct);

        var signature = Request.Headers["X-Razorpay-Signature"].FirstOrDefault();
        var result = await payments.HandleWebhookAsync(body, signature, ct);

        // 200 on anything we have understood, including events we ignore —
        // Razorpay retries on a non-2xx, and retrying an event this platform
        // has no use for would go on for days. A signature that does not match
        // is the one case worth refusing outright.
        return result.Ok
            ? Ok(new { status = result.Value })
            : BadRequest(new { error = result.Error });
    }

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
