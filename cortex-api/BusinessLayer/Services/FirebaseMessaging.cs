using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// The Firebase service account that lets CorHub send pop-ups to the CorHub
/// mobile app (Firebase Cloud Messaging). Pasted whole on Super Admin →
/// Integrations → Firebase: the JSON file Firebase downloads from Project
/// settings → Service accounts → Generate new private key. It is a password.
/// </summary>
public class FirebaseOptions
{
    /// <summary>The downloaded service-account JSON, as it is.</summary>
    public string ServiceAccountJson { get; set; } = "";

    /// <summary>Google's addresses. Only changed for a local test against a stand-in server.</summary>
    public string FcmBaseUrl { get; set; } = "https://fcm.googleapis.com";
    public string TokenUrl { get; set; } = "https://oauth2.googleapis.com/token";

    public bool Enabled => Parse(ServiceAccountJson) is not null;

    /// <summary>The project, the account and its key, or null when the text is not a service-account file.</summary>
    public static ServiceAccount? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }
        try
        {
            var root = JsonDocument.Parse(json).RootElement;
            string? Get(string name) => root.TryGetProperty(name, out var v) ? v.GetString() : null;
            var project = Get("project_id");
            var email = Get("client_email");
            var key = Get("private_key")?.Replace("\\n", "\n");
            return string.IsNullOrWhiteSpace(project) || string.IsNullOrWhiteSpace(email)
                   || key is null || !key.Contains("PRIVATE KEY")
                ? null
                : new ServiceAccount(project!, email!, key);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public sealed record ServiceAccount(string ProjectId, string ClientEmail, string PrivateKey);
}

/// <summary>What Firebase said about one phone.</summary>
public enum FcmResult
{
    Sent,
    /// <summary>The app was uninstalled or the token belongs to another Firebase project: forget it.</summary>
    Gone,
    Failed
}

/// <summary>
/// Sends one pop-up to one phone through Firebase Cloud Messaging HTTP v1.
///
/// The message matches the X-Zone guide the user provided (26 Nov 2026):
/// HIGH priority so a sleeping phone wakes, the "corhub_alerts" channel the
/// app creates with MAX importance (that is what makes Android show a
/// heads-up pop-up), the full text on the lock screen, the unread number on
/// the app icon, and data.url for the screen to open on tap.
/// </summary>
public sealed class FirebaseMessaging(FirebaseOptions options, ILogger<FirebaseMessaging> log)
{
    /// <summary>The Android channel the CorHub app must create (importance MAX).</summary>
    public const string Channel = "corhub_alerts";

    private const string Scope = "https://www.googleapis.com/auth/firebase.messaging";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    private readonly SemaphoreSlim gate = new(1, 1);
    private string? accessToken;
    private string? tokenFor;
    private DateTimeOffset tokenUntil;

    public bool Enabled => options.Enabled;

    /// <summary>Signs in to Google with the service account. Used by Integrations → Test.</summary>
    public async Task<(bool Ok, string Message)> TestAsync(CancellationToken ct)
    {
        var account = FirebaseOptions.Parse(options.ServiceAccountJson);
        if (account is null)
        {
            return (false, "Paste the Firebase service-account JSON file first, switch it on and Save.");
        }
        var token = await AccessTokenAsync(account, ct);
        return token.Token is null
            ? (false, token.Error ?? "Google refused the service-account key.")
            : (true, $"Google accepted the key. Pop-ups go out for Firebase project \"{account.ProjectId}\".");
    }

    public async Task<FcmResult> SendAsync(
        string deviceToken, string title, string body, string url, string? tag, int badge, CancellationToken ct)
    {
        var account = FirebaseOptions.Parse(options.ServiceAccountJson);
        if (account is null)
        {
            return FcmResult.Failed;
        }
        var token = await AccessTokenAsync(account, ct);
        if (token.Token is null)
        {
            log.LogWarning("Firebase is not usable: {Error}", token.Error);
            return FcmResult.Failed;
        }

        var collapse = string.IsNullOrWhiteSpace(tag) ? null : tag;
        var message = new
        {
            message = new
            {
                token = deviceToken,
                notification = new { title, body },
                data = new Dictionary<string, string>
                {
                    ["url"] = url,
                    ["tag"] = collapse ?? "",
                    ["badge"] = badge.ToString(),
                },
                android = new
                {
                    priority = "HIGH",
                    ttl = "86400s",
                    notification = new
                    {
                        channel_id = Channel,
                        sound = "default",
                        tag = collapse,
                        default_vibrate_timings = true,
                        default_light_settings = true,
                        notification_priority = "PRIORITY_MAX",
                        visibility = "PUBLIC",
                        notification_count = badge,
                    },
                },
                apns = new
                {
                    headers = new Dictionary<string, string> { ["apns-priority"] = "10", ["apns-push-type"] = "alert" },
                    payload = new
                    {
                        aps = new Dictionary<string, object>
                        {
                            ["sound"] = "default",
                            ["badge"] = badge,
                            ["thread-id"] = "corhub",
                            ["interruption-level"] = "active",
                        },
                    },
                },
            },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{options.FcmBaseUrl.TrimEnd('/')}/v1/projects/{Uri.EscapeDataString(account.ProjectId)}/messages:send")
        {
            Content = JsonContent.Create(message, options: new JsonSerializerOptions
            {
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
            })
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token.Token);

        try
        {
            using var response = await Http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                return FcmResult.Sent;
            }
            var text = await response.Content.ReadAsStringAsync(ct);
            // Uninstalled app, a token from another project, or not a token at all: forget it.
            if (text.Contains("UNREGISTERED") || text.Contains("SENDER_ID_MISMATCH")
                || (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                || text.Contains("registration token", StringComparison.OrdinalIgnoreCase))
            {
                return FcmResult.Gone;
            }
            log.LogWarning("Firebase refused a notification: {Status} {Body}", (int)response.StatusCode, text);
            return FcmResult.Failed;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            log.LogWarning(e, "Firebase could not be reached.");
            return FcmResult.Failed;
        }
    }

    /// <summary>A Google access token for the service account, kept until shortly before it expires.</summary>
    private async Task<(string? Token, string? Error)> AccessTokenAsync(FirebaseOptions.ServiceAccount account, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            // Kept per key, not per email: a new key pasted for the same account must sign in afresh.
            var keyId = account.ClientEmail + "|" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(account.PrivateKey)));
            if (accessToken is not null && tokenFor == keyId && DateTimeOffset.UtcNow < tokenUntil)
            {
                return (accessToken, null);
            }

            string assertion;
            try
            {
                assertion = SignedJwt(account, options.TokenUrl);
            }
            catch (Exception e) when (e is CryptographicException or ArgumentException)
            {
                return (null, "The private key in the service-account file could not be read. Paste the file again.");
            }

            using var response = await Http.PostAsync(options.TokenUrl, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = assertion,
            }), ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                accessToken = null;
                return (null, $"Google refused the service-account key ({(int)response.StatusCode}). Generate a new key in Firebase and paste it again.");
            }
            var root = JsonDocument.Parse(text).RootElement;
            accessToken = root.GetProperty("access_token").GetString();
            var seconds = root.TryGetProperty("expires_in", out var e2) ? e2.GetInt32() : 3600;
            tokenFor = keyId;
            tokenUntil = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, seconds - 300));
            return (accessToken, null);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            return (null, "Google could not be reached to sign in to Firebase: " + e.Message);
        }
        finally
        {
            gate.Release();
        }
    }

    private static string SignedJwt(FirebaseOptions.ServiceAccount account, string tokenUrl)
    {
        static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var header = B64(Encoding.UTF8.GetBytes("""{"alg":"RS256","typ":"JWT"}"""));
        var claims = B64(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = account.ClientEmail,
            scope = Scope,
            aud = tokenUrl,
            iat = now,
            exp = now + 3600,
        }));
        using var rsa = RSA.Create();
        rsa.ImportFromPem(account.PrivateKey);
        var signature = rsa.SignData(Encoding.ASCII.GetBytes($"{header}.{claims}"), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{header}.{claims}.{B64(signature)}";
    }
}
