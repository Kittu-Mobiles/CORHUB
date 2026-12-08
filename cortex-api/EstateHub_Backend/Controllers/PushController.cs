using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Browser notifications: a pop-up on the person's own computer or phone when
/// somebody messages them, even with this site closed.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/push")]
public class PushController(IPushService push, PushQueue queue, FirebaseMessaging firebase) : ApiControllerBase
{
    /* ------------------------- the CorHub mobile app ------------------------- */

    /// <summary>
    /// The app's Firebase (FCM) token, after sign-in, on start and when it
    /// changes. { "token": "...", "platform": "android" | "ios" }. Expo push
    /// tokens are refused: the app must send the native device token.
    /// </summary>
    [HttpPost("fcm/register")]
    [Authorize]
    public async Task<IActionResult> RegisterPhone(FcmRegisterRequest req, CancellationToken ct)
    {
        if (AccountId is not { } accountId)
        {
            return Unauthorized();
        }
        var result = await push.RegisterPhoneAsync(accountId, req.Token, req.Platform, ct);
        return result.Ok ? NoContent() : BadRequest(new { error = result.Error });
    }

    /// <summary>On sign-out or "turn off alerts" in the app. { "token": "..." }</summary>
    [HttpPost("fcm/unregister")]
    [Authorize]
    public async Task<IActionResult> UnregisterPhone(FcmUnregisterRequest req, CancellationToken ct)
    {
        if (AccountId is not { } accountId)
        {
            return Unauthorized();
        }
        await push.UnregisterPhoneAsync(accountId, req.Token ?? "", ct);
        return NoContent();
    }

    /// <summary>What the website and the app need to know: the browser key, and whether phones get pop-ups.</summary>
    [HttpGet("config")]
    [AllowAnonymous]
    public ActionResult<object> Config() =>
        Ok(new { webPushKey = push.PublicKey, firebaseEnabled = firebase.Enabled, androidChannel = FirebaseMessaging.Channel });

    /// <summary>
    /// What the browser subscribes with. 404 means notifications are off on
    /// this server, and the app does not offer them.
    /// </summary>
    [HttpGet("public-key")]
    [AllowAnonymous]
    public ActionResult<PushKeyDto> PublicKey() =>
        push.PublicKey is { } key ? Ok(new PushKeyDto(key)) : NotFound();

    [HttpPost("subscribe")]
    [Authorize]
    public async Task<IActionResult> Subscribe(PushSubscribeRequest req, CancellationToken ct)
    {
        if (AccountId is not { } accountId)
        {
            return Unauthorized();
        }

        // The Origin header is set by the browser, not by the page, so it is the site the person is really on.
        var result = await push.SubscribeAsync(req, accountId, Request.Headers.Origin.ToString(), ct);
        return result.Ok ? NoContent() : BadRequest(new { error = result.Error });
    }

    /// <summary>
    /// Sends the signed-in person a notification to every device they turned
    /// notifications on for — the quickest way to see it working.
    /// </summary>
    [HttpPost("test")]
    [Authorize]
    public async Task<ActionResult<PushTestDto>> Test(CancellationToken ct)
    {
        if (AccountId is not { } accountId)
        {
            return Unauthorized();
        }

        var (browsers, phones) = await push.DevicesAsync(accountId, ct);
        queue.Enqueue(new PushNote(
            accountId,
            "Notifications are working",
            "You will get new messages, bookings, payment updates and plan reminders here — even with CorHub closed.",
            "/account",
            "push-test"));

        var browserOk = browsers > 0 && push.PublicKey is not null;
        var phoneOk = phones > 0 && firebase.Enabled;
        var message = (browserOk, phoneOk) switch
        {
            (true, true) => $"Sent to {browsers} browser(s) and {phones} phone(s). It should pop up in a few seconds.",
            (true, false) => $"Sent to {browsers} browser(s). It should pop up in a few seconds.",
            (false, true) => $"Sent to {phones} phone(s) with the CorHub app. It should pop up in a few seconds.",
            _ => "Saved to your notification list.",
        };
        if (phones > 0 && !firebase.Enabled)
        {
            message += " Phones get no pop-up yet: Firebase is not set up on the server (Integrations → Firebase).";
        }
        else if (phones == 0 && browsers == 0)
        {
            message += " No browser or CorHub app is set up for pop-ups on this account yet.";
        }
        return Ok(new PushTestDto(browsers, phones, push.PublicKey is not null, firebase.Enabled, message));
    }

    [HttpPost("unsubscribe")]
    [Authorize]
    public async Task<IActionResult> Unsubscribe(PushUnsubscribeRequest req, CancellationToken ct)
    {
        if (AccountId is not { } accountId)
        {
            return Unauthorized();
        }

        await push.UnsubscribeAsync(req.Endpoint, accountId, ct);
        return NoContent();
    }
}
