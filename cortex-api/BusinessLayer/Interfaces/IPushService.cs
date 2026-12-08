using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// Which browsers may show an account's notifications. Sending is not here —
/// that goes through <see cref="Services.PushQueue"/>, so a slow push service
/// never holds up the request that caused it.
/// </summary>
public interface IPushService
{
    /// <summary>The VAPID public key the browser subscribes with. Null when push is off.</summary>
    string? PublicKey { get; }

    /// <summary>Saves this browser against the account, taking it over from anyone who had it.</summary>
    /// <param name="origin">The website the browser is on, as the browser itself reports it.</param>
    Task<Result<bool>> SubscribeAsync(PushSubscribeRequest req, Guid accountId, string? origin, CancellationToken ct);

    /// <summary>Stops this browser getting the account's notifications, on sign-out.</summary>
    Task UnsubscribeAsync(string endpoint, Guid accountId, CancellationToken ct);

    /// <summary>Saves the CorHub mobile app's Firebase token for this account (after sign-in, on start, on refresh).</summary>
    Task<Result<bool>> RegisterPhoneAsync(Guid accountId, string token, string? platform, CancellationToken ct);

    /// <summary>Forgets a phone on sign-out or "turn off alerts".</summary>
    Task UnregisterPhoneAsync(Guid accountId, string token, CancellationToken ct);

    /// <summary>How many browsers and phones this account will get pop-ups on.</summary>
    Task<(int Browsers, int Phones)> DevicesAsync(Guid accountId, CancellationToken ct);
}
