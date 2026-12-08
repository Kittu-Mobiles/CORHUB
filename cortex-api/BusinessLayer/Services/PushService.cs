using System.Net;
using System.Text.Json;
using System.Threading.Channels;
using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WebPush;
using PushRow = EstateHub.DataAccess.Entities.PushSubscription;
using AppNotification = EstateHub.DataAccess.Entities.AppNotification;
using FcmToken = EstateHub.DataAccess.Entities.FcmToken;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// The VAPID key pair that proves to Google, Mozilla, Microsoft and Apple that
/// a push really comes from this server. The private key is a secret: it lives
/// in user-secrets locally and in the environment on a host. Leave both empty
/// and push is simply off — nothing else depends on it.
/// </summary>
public class PushOptions
{
    public string PublicKey { get; set; } = "";
    public string PrivateKey { get; set; } = "";
    /// <summary>A contact the push services can reach if this server misbehaves.</summary>
    public string Subject { get; set; } = "mailto:admin@estatehub.local";

    /// <summary>
    /// The address of the website this copy of the API serves, e.g.
    /// https://corhub.cortracker360.com. Notifications go only to browsers
    /// that subscribed on that site: a notification belongs to the site it was
    /// allowed on, and a click opens that site — so one sent to a browser that
    /// subscribed on a developer's localhost would open localhost. Empty means
    /// every browser of the account is sent to, as before.
    /// </summary>
    public string Site { get; set; } = "";

    public bool Enabled =>
        !string.IsNullOrWhiteSpace(PublicKey) && !string.IsNullOrWhiteSpace(PrivateKey);

    /// <summary><see cref="Site"/> in the form origins are stored in, or null when none is set.</summary>
    public string? SiteOrigin => CleanOrigin(Site);

    /// <summary>"https://Example.com/" and "https://example.com" are the same site.</summary>
    public static string? CleanOrigin(string? origin)
    {
        var clean = (origin ?? "").Trim().TrimEnd('/').ToLowerInvariant();
        return clean.Length is 0 or > 200 ? null : clean;
    }
}

/// <summary>One notification for every browser an account has allowed.</summary>
/// <param name="Tag">Notifications with the same tag replace each other rather than piling up.</param>
public sealed record PushNote(Guid AccountId, string Title, string Body, string Url, string? Tag)
{
    /// <summary>
    /// Set for an announcement to a whole city rather than to one person: it
    /// goes to every customer's browser set to this city, and
    /// <see cref="AccountId"/> is then the one account left out — whoever
    /// posted the listing does not need telling about it.
    /// </summary>
    public string? CityId { get; init; }

    /// <summary>A new listing, for every customer browsing the city it is in.</summary>
    public static PushNote ToCity(
        string cityId, Guid postedBy, string title, string body, string url, string? tag) =>
        new(postedBy, title, body, url, tag) { CityId = cityId };
}

/// <summary>
/// Hands notifications from a request to <see cref="PushDispatcher"/>. The
/// request that sent a message returns at once; the push services are called
/// afterwards, so their latency — or an outage — never reaches the sender.
/// </summary>
public sealed class PushQueue(PushOptions options)
{
    // Bounded, dropping the oldest: if the push services were down for hours,
    // a notification about a message from this morning is worth nothing.
    private readonly Channel<PushNote> channel = Channel.CreateBounded<PushNote>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropOldest });

    /// <summary>
    /// Always queued now: every note is saved to the person's notification
    /// list, then sent to browsers (when Web Push keys are set) and phones
    /// (when Firebase is set up). options is kept for the browser keys.
    /// </summary>
    public void Enqueue(PushNote note)
    {
        _ = options;
        channel.Writer.TryWrite(note);
    }

    internal IAsyncEnumerable<PushNote> ReadAllAsync(CancellationToken ct) =>
        channel.Reader.ReadAllAsync(ct);

    /// <summary>"Hi, is the room still free? I can visit…" — enough to know what it is about.</summary>
    public static string Preview(string text)
    {
        var clean = text.ReplaceLineEndings(" ").Trim();
        return clean.Length <= 120 ? clean : clean[..117] + "…";
    }
}

/// <summary>
/// Sends queued notifications to every browser the account has allowed, and
/// forgets a browser once its push service says it is gone for good.
/// </summary>
public sealed class PushDispatcher(
    PushQueue queue,
    PushOptions options,
    FirebaseMessaging firebase,
    IServiceScopeFactory scopes,
    ILogger<PushDispatcher> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            log.LogInformation("Browser pop-ups are off: Push:PublicKey / Push:PrivateKey are not set.");
        }
        log.LogInformation(firebase.Enabled
            ? "Firebase Cloud Messaging is on: the CorHub mobile app gets pop-ups."
            : "Firebase Cloud Messaging is OFF: add the service-account file on Integrations → Firebase.");

        var vapid = options.Enabled ? new VapidDetails(options.Subject, options.PublicKey, options.PrivateKey) : null;
        using var client = new WebPushClient();

        await foreach (var note in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                // 1. Saved, so the bell list is complete even if a pop-up fails.
                var badge = await SaveAsync(note, stoppingToken);

                // 2. Browsers (Web Push).
                if (vapid is not null)
                {
                    await SendAsync(client, vapid, options.SiteOrigin, note, stoppingToken);
                }

                // 3. Phones (Firebase) — the CorHub mobile app.
                if (firebase.Enabled && note.CityId is null)
                {
                    await SendToPhonesAsync(note, badge, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // A notification is a courtesy. Losing one must never stop the rest.
                log.LogWarning(ex, "Push to {Target} failed.",
                    note.CityId is null ? $"account {note.AccountId}" : $"city {note.CityId}");
            }
        }
    }

    /// <summary>Keeps a personal notification for the bell list; returns the person's unread count.</summary>
    private async Task<int> SaveAsync(PushNote note, CancellationToken ct)
    {
        if (note.AccountId == Guid.Empty && note.CityId is null)
        {
            return 0;
        }

        // A new listing in a city goes in the bell list of every customer whose
        // device is set to that city (the person who posted it is left out).
        if (note.CityId is { } cityId)
        {
            using var cityScope = scopes.CreateScope();
            var cityDb = cityScope.ServiceProvider.GetRequiredService<EstateHubContext>();
            var customers = await cityDb.PushSubscriptions.AsNoTracking()
                .Where(s => s.CityId == cityId
                    && s.AccountId != note.AccountId
                    && s.Account!.Role == AccountRole.User
                    && s.Account.IsActive)
                .Select(s => s.AccountId)
                .Distinct()
                .ToListAsync(ct);
            foreach (var customer in customers)
            {
                cityDb.AppNotifications.Add(new AppNotification
                {
                    AccountId = customer,
                    Title = Cap(note.Title, 200),
                    Body = Cap(note.Body, 1000),
                    Url = Cap(string.IsNullOrWhiteSpace(note.Url) ? "/account" : note.Url, 300),
                    Tag = note.Tag is null ? null : Cap(note.Tag, 120),
                });
            }
            if (customers.Count > 0)
            {
                await cityDb.SaveChangesAsync(ct);
            }
            return 0;
        }

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstateHubContext>();
        db.AppNotifications.Add(new AppNotification
        {
            AccountId = note.AccountId,
            Title = Cap(note.Title, 200),
            Body = Cap(note.Body, 1000),
            Url = Cap(string.IsNullOrWhiteSpace(note.Url) ? "/account" : note.Url, 300),
            Tag = note.Tag is null ? null : Cap(note.Tag, 120),
        });
        await db.SaveChangesAsync(ct);
        return await db.AppNotifications.CountAsync(n => n.AccountId == note.AccountId && n.ReadAt == null, ct);
    }

    /// <summary>Every CorHub app install the person signed in on; uninstalled ones are forgotten.</summary>
    private async Task SendToPhonesAsync(PushNote note, int badge, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstateHubContext>();
        var phones = await db.FcmTokens.Where(t => t.AccountId == note.AccountId).ToListAsync(ct);
        if (phones.Count == 0)
        {
            return;
        }

        var sent = 0;
        var gone = new List<FcmToken>();
        foreach (var phone in phones)
        {
            var result = await firebase.SendAsync(phone.Token, note.Title, note.Body, note.Url, note.Tag, badge, ct);
            if (result == FcmResult.Sent)
            {
                sent++;
            }
            else if (result == FcmResult.Gone)
            {
                gone.Add(phone);
            }
        }
        if (gone.Count > 0)
        {
            db.FcmTokens.RemoveRange(gone);
            await db.SaveChangesAsync(ct);
        }
        log.LogInformation("Notification \"{Title}\": Firebase sent to {Sent} of {Total} app(s) of {Account}",
            note.Title, sent, phones.Count, note.AccountId);
    }

    private static string Cap(string s, int max) => s.Length <= max ? s : s[..max];

    private async Task SendAsync(
        WebPushClient client, VapidDetails vapid, string? site, PushNote note, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstateHubContext>();

        // Only the browsers that subscribed on this server's own website.
        var browsers = site is null
            ? db.PushSubscriptions
            : db.PushSubscriptions.Where(s => s.Origin == site);

        var rows = note.CityId is { } cityId
            // Customers only: an owner or an admin has a city set too, from
            // looking around, but came here to work rather than to be sold to.
            ? await browsers
                .Where(s => s.CityId == cityId
                    && s.AccountId != note.AccountId
                    && s.Account!.Role == AccountRole.User
                    && s.Account.IsActive)
                .ToListAsync(ct)
            : await browsers
                .Where(s => s.AccountId == note.AccountId)
                .ToListAsync(ct);

        if (rows.Count == 0)
        {
            return;
        }

        var payload = JsonSerializer.Serialize(new
        {
            title = note.Title,
            body = note.Body,
            url = note.Url,
            tag = note.Tag
        });

        var gone = new List<PushRow>();

        // "high" asks the phone's push service to deliver now rather than at
        // its next convenient moment — without it Android holds a message back
        // while the phone is asleep, and a reply shows up when the screen is
        // next switched on. A day is how long it keeps trying a phone that is
        // off: after that the news is old and is better not delivered at all.
        var options = new Dictionary<string, object>
        {
            ["vapidDetails"] = vapid,
            ["TTL"] = 24 * 60 * 60,
            ["headers"] = new Dictionary<string, object> { ["Urgency"] = "high" }
        };

        foreach (var row in rows)
        {
            try
            {
                await client.SendNotificationAsync(
                    new WebPush.PushSubscription(row.Endpoint, row.P256dh, row.Auth),
                    payload,
                    options,
                    ct);
            }
            catch (WebPushException ex)
                when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
            {
                // The person turned notifications off, or cleared the site's data.
                gone.Add(row);
            }
            catch (WebPushException ex)
            {
                log.LogWarning("Push service refused a notification: {Status} {Message}",
                    (int)ex.StatusCode, ex.Message);
            }
        }

        if (gone.Count > 0)
        {
            db.PushSubscriptions.RemoveRange(gone);
            await db.SaveChangesAsync(ct);
        }
    }
}

/// <summary>
/// Tells the customers browsing a city that something new has been listed in
/// it — a property, a service or a room — by name.
/// </summary>
public static class NewListing
{
    /// <param name="kind">"property", "service" or "room", as it reads in a sentence.</param>
    /// <param name="url">Where a tap lands: the listing's own page.</param>
    public static async Task AnnounceAsync(
        EstateHubContext db, PushQueue? push, Guid businessId, string cityId,
        string kind, string title, string url, CancellationToken ct)
    {
        if (push is null || string.IsNullOrWhiteSpace(cityId))
        {
            return;
        }

        // An owner whose plan has run out can still add listings, but nobody
        // browsing sees them — so there is nothing to announce yet.
        if (!await OwnerVisibility.IsLiveAsync(db, businessId, ct))
        {
            return;
        }

        var business = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => new { b.OwnerId, b.TradeName })
            .FirstOrDefaultAsync(ct);
        var city = await db.Cities.AsNoTracking()
            .Where(c => c.Id == cityId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync(ct);

        if (business is null || city is null)
        {
            return;
        }

        var by = string.IsNullOrWhiteSpace(business.TradeName) ? "" : $" by {business.TradeName.Trim()}";

        // The Super Admin hears about every new listing too.
        await AdminNotify.SendAsync(db, push, $"New {kind} listed",
            PushQueue.Preview($"{title.Trim()}{by} · {city}"), "/admin/owners", $"admin-new-{url}", ct);

        push.Enqueue(PushNote.ToCity(
            cityId,
            business.OwnerId,
            $"New {kind} in {city}",
            PushQueue.Preview($"{title.Trim()}{by}"),
            url,
            // Its own tag, so two listings added together both show.
            $"new-{url}"));
    }
}

/// <summary>Tells every active Super Admin something has happened that needs a look.</summary>
public static class AdminNotify
{
    public static async Task SendAsync(
        EstateHubContext db, PushQueue? push, string title, string body, string url, string tag, CancellationToken ct)
    {
        if (push is null)
        {
            return;
        }
        var admins = await db.Accounts.AsNoTracking()
            .Where(a => a.Role == AccountRole.SuperAdmin && a.IsActive)
            .Select(a => a.Id)
            .ToListAsync(ct);
        foreach (var admin in admins)
        {
            push.Enqueue(new PushNote(admin, title, body, url, tag));
        }
    }
}

/// <inheritdoc cref="IPushService"/>
public class PushService(EstateHubContext db, PushOptions options) : IPushService
{
    public async Task<Result<bool>> RegisterPhoneAsync(Guid accountId, string token, string? platform, CancellationToken ct)
    {
        token = (token ?? "").Trim();
        if (token.StartsWith("ExponentPushToken", StringComparison.Ordinal) || token.StartsWith("ExpoPushToken", StringComparison.Ordinal))
        {
            return Result<bool>.Invalid(
                "That is an Expo push token, not a Firebase (FCM) token. In the app use getDevicePushTokenAsync(), not getExpoPushTokenAsync().");
        }
        if (token.Length is < 20 or > 400)
        {
            return Result<bool>.Invalid("That is not a Firebase (FCM) token.");
        }
        var os = (platform ?? "android").Trim().ToLowerInvariant() is "ios" ? "ios" : "android";

        // One token is one install: if somebody else was signed in on this phone, it is theirs no more.
        var row = await db.FcmTokens.FirstOrDefaultAsync(t => t.Token == token, ct);
        if (row is null)
        {
            row = new FcmToken { Token = token };
            db.FcmTokens.Add(row);
        }
        row.AccountId = accountId;
        row.Platform = os;
        row.LastSeenAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }

    public async Task UnregisterPhoneAsync(Guid accountId, string token, CancellationToken ct)
    {
        var rows = await db.FcmTokens.Where(t => t.Token == token && t.AccountId == accountId).ToListAsync(ct);
        if (rows.Count > 0)
        {
            db.FcmTokens.RemoveRange(rows);
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<(int Browsers, int Phones)> DevicesAsync(Guid accountId, CancellationToken ct)
    {
        var site = options.SiteOrigin;
        var browsers = await db.PushSubscriptions
            .CountAsync(s => s.AccountId == accountId && (site == null || s.Origin == site), ct);
        var phones = await db.FcmTokens.CountAsync(t => t.AccountId == accountId, ct);
        return (browsers, phones);
    }

    /// <summary>
    /// The browsers' own push services. The server posts to whatever address a
    /// browser registers, so anything else is refused — otherwise a signed-in
    /// account could point it at an internal address and have this server
    /// call it every time somebody wrote to them.
    /// </summary>
    private static readonly string[] PushHosts =
    [
        "fcm.googleapis.com",              // Chrome, Edge on Android, Opera, Samsung
        "android.googleapis.com",          // older Chrome
        "updates.push.services.mozilla.com", // Firefox
        ".notify.windows.com",             // Edge on Windows
        ".push.apple.com"                  // Safari, and iPhone home-screen apps
    ];

    public string? PublicKey => options.Enabled ? options.PublicKey : null;

    public async Task<Result<bool>> SubscribeAsync(
        PushSubscribeRequest req, Guid accountId, string? origin, CancellationToken ct)
    {
        if (!options.Enabled)
        {
            return Result<bool>.Invalid("Notifications are not switched on for this server.");
        }

        var endpoint = (req.Endpoint ?? "").Trim();
        if (!IsPushService(endpoint))
        {
            return Result<bool>.Invalid("That is not a browser push address.");
        }
        if (string.IsNullOrWhiteSpace(req.Keys?.P256dh) || string.IsNullOrWhiteSpace(req.Keys?.Auth))
        {
            return Result<bool>.Invalid("The browser did not send its keys.");
        }

        var row = await db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == endpoint, ct);
        if (row is null)
        {
            row = new PushRow { Endpoint = endpoint };
            db.PushSubscriptions.Add(row);
        }

        // Whoever is signed in on this browser now gets its notifications.
        row.AccountId = accountId;
        row.P256dh = req.Keys.P256dh.Trim();
        row.Auth = req.Keys.Auth.Trim();
        row.Origin = PushOptions.CleanOrigin(origin);

        // Sent again whenever the city is changed, so the browser always hears
        // about the place it is actually looking at. A city that is not one of
        // ours is dropped rather than refused: the messages still matter.
        var cityId = (req.CityId ?? "").Trim();
        row.CityId = cityId.Length > 0 && await db.Cities.AnyAsync(c => c.Id == cityId, ct)
            ? cityId
            : null;

        await db.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }

    public async Task UnsubscribeAsync(string endpoint, Guid accountId, CancellationToken ct)
    {
        var clean = (endpoint ?? "").Trim();

        // Only your own: signing out must not switch off someone else's device.
        await db.PushSubscriptions
            .Where(s => s.Endpoint == clean && s.AccountId == accountId)
            .ExecuteDeleteAsync(ct);
    }

    private static bool IsPushService(string endpoint)
    {
        if (endpoint.Length is 0 or > 800
            || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        var host = uri.Host.ToLowerInvariant();
        return PushHosts.Any(h => h.StartsWith('.') ? host.EndsWith(h) : host == h);
    }
}
