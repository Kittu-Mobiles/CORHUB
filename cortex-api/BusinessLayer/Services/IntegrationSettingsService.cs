using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// The phone-calling provider's account. Saved from the Integrations screen so
/// the keys are ready; CorHub does not place calls through it yet.
/// </summary>
public class CallingOptions
{
    /// <summary>"Exotel", "Twilio Voice", "Knowlarity" or "Other".</summary>
    public string Provider { get; set; } = "";
    public string AccountSid { get; set; } = "";
    public string AuthToken { get; set; } = "";
    /// <summary>The number customers see when CorHub calls them.</summary>
    public string CallerId { get; set; } = "";

    public bool Enabled =>
        !string.IsNullOrWhiteSpace(Provider)
        && !string.IsNullOrWhiteSpace(AccountSid)
        && !string.IsNullOrWhiteSpace(AuthToken);
}

/// <summary>Where the key that locks saved secrets comes from.</summary>
public class IntegrationOptions
{
    /// <summary>
    /// Any long random text. Every copy of the API must have the same one, or a
    /// secret saved through one copy cannot be read by another. Empty falls
    /// back to Jwt:Key.
    /// </summary>
    public string EncryptionKey { get; set; } = "";
}

/// <summary>
/// The Super Admin's keys for Razorpay, SMTP email, Twilio SMS and calling.
///
/// The server's appsettings.json still gives the starting values. Anything
/// saved on the Integrations screen is kept in <c>platform_setting</c> under
/// <c>int.*</c> and wins over the file. Secrets are encrypted there (AES-GCM),
/// so a copy of the database alone does not give the keys away, and they are
/// never sent back to a browser.
///
/// The settings objects the rest of the API already reads (<see cref="EmailOptions"/>,
/// <see cref="SmsOptions"/>, <see cref="RazorpayOptions"/>, <see cref="CallingOptions"/>)
/// are singletons, so a save is applied by writing into those same objects —
/// no restart. Every copy of the API reloads once a minute, so a save made
/// through one copy reaches the others too.
/// </summary>
public sealed class IntegrationSettingsService
{
    private const string Prefix = "int.";
    private const string Encrypted = "enc:v1:";
    private const int MaxPlain = 300;
    // The Firebase service-account file is about 2,400 characters.
    private const int MaxSecret = 6000;

    private readonly IServiceScopeFactory scopes;
    private readonly ILogger<IntegrationSettingsService> log;
    private readonly byte[] key;
    private readonly object gate = new();
    private readonly Integration[] all;
    private readonly FirebaseMessaging fcm;

    /// <summary>What was last read from the database, by key. Values decrypted.</summary>
    private Dictionary<string, Stored> stored = new();

    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    })
    { Timeout = TimeSpan.FromSeconds(20) };

    public IntegrationSettingsService(
        IServiceScopeFactory scopes,
        IntegrationOptions options,
        JwtOptions jwt,
        RazorpayOptions razorpay,
        EmailOptions email,
        SmsOptions sms,
        CallingOptions calling,
        FirebaseOptions firebase,
        FirebaseMessaging fcm,
        ILogger<IntegrationSettingsService> log)
    {
        this.scopes = scopes;
        this.log = log;
        this.fcm = fcm;

        var secret = string.IsNullOrWhiteSpace(options.EncryptionKey) ? jwt.Key : options.EncryptionKey;
        key = SHA256.HashData(Encoding.UTF8.GetBytes("corhub-integrations|" + secret));

        all =
        [
            new Integration(
                "razorpay", "Razorpay",
                "Card, UPI and net-banking checkout for subscription plans.",
                razorpay, Copy(razorpay),
                [
                    new("keyId", "Key ID", "text", "rzp_live_xxxxxxxxxxxxxx",
                        "From Razorpay Dashboard → Account & Settings → API Keys. Starts with rzp_live_ (real money) or rzp_test_.",
                        o => ((RazorpayOptions)o).KeyId, (o, v) => ((RazorpayOptions)o).KeyId = v),
                    new("keySecret", "Key secret", "secret", null,
                        "Shown once by Razorpay when the key is made. Anyone with it can take payments in your name.",
                        o => ((RazorpayOptions)o).KeySecret, (o, v) => ((RazorpayOptions)o).KeySecret = v),
                    new("webhookSecret", "Webhook secret", "secret", null,
                        "The secret you type when adding the webhook in Razorpay. Lets CorHub trust Razorpay's \"payment captured\" message.",
                        o => ((RazorpayOptions)o).WebhookSecret, (o, v) => ((RazorpayOptions)o).WebhookSecret = v),
                ],
                o => ((RazorpayOptions)o).Configured,
                o => ((RazorpayOptions)o).KeySecret = "",
                [
                    "Webhook address to add in Razorpay: https://scm.cortracker360.com/api/payments/webhook (events: payment.captured, order.paid).",
                    "With Key ID and Key secret filled and this switched on, the card checkout appears on the plans page.",
                ],
                CanTest: true),

            new Integration(
                "smtp", "Email (SMTP)",
                "Welcome emails, password reset codes and plan reminders.",
                email, Copy(email),
                [
                    new("host", "SMTP server", "text", "smtp.zoho.in", null,
                        o => ((EmailOptions)o).Host, (o, v) => ((EmailOptions)o).Host = v),
                    new("port", "Port", "number", "587", "587 with SSL/TLS on is usual. 465 is not supported by .NET's mail sender — use 587.",
                        o => ((EmailOptions)o).Port.ToString(), (o, v) => ((EmailOptions)o).Port = int.TryParse(v, out var p) ? p : 587),
                    new("enableSsl", "Use SSL / TLS", "toggle", null, null,
                        o => ((EmailOptions)o).EnableSsl ? "true" : "false", (o, v) => ((EmailOptions)o).EnableSsl = v != "false"),
                    new("userName", "Login (mailbox)", "text", "noreply@yourdomain.com", null,
                        o => ((EmailOptions)o).UserName, (o, v) => ((EmailOptions)o).UserName = v),
                    new("password", "Password", "secret", null,
                        "For Zoho use an app-specific password (Zoho Mail → Settings → Security → App passwords) and turn on SMTP access.",
                        o => ((EmailOptions)o).Password, (o, v) => ((EmailOptions)o).Password = v),
                    new("fromAddress", "From address", "text", "noreply@yourdomain.com", "Usually the same as the login.",
                        o => ((EmailOptions)o).FromAddress, (o, v) => ((EmailOptions)o).FromAddress = v),
                    new("fromName", "From name", "text", "COR HUB", null,
                        o => ((EmailOptions)o).FromName, (o, v) => ((EmailOptions)o).FromName = v),
                ],
                o => ((EmailOptions)o).Enabled,
                o => ((EmailOptions)o).Host = "",
                ["Test sends one short email to the address you give, so you can see it arrive."],
                CanTest: true),

            new Integration(
                "twilio", "Twilio SMS",
                "Welcome text messages to new accounts that give a phone number.",
                sms, Copy(sms),
                [
                    new("accountSid", "Account SID", "text", "ACxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx",
                        "Twilio Console home → Account Info. Starts with AC. Needed with an API Key too.",
                        o => ((SmsOptions)o).AccountSid, (o, v) => ((SmsOptions)o).AccountSid = v),
                    new("apiKeySid", "API Key SID (optional)", "text", "SKxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx",
                        "Only when using an API Key (Twilio Console → API keys & tokens). Starts with SK. Leave empty to use the Auth Token.",
                        o => ((SmsOptions)o).ApiKeySid, (o, v) => ((SmsOptions)o).ApiKeySid = v),
                    new("authToken", "Auth token, or the API Key's secret", "secret", null,
                        "With an API Key: the key's secret (shown once when the key was made). Without: the account's Auth Token.",
                        o => ((SmsOptions)o).AuthToken, (o, v) => ((SmsOptions)o).AuthToken = v),
                    new("from", "From number (or Messaging Service SID)", "text", "+15005550006",
                        "Your Twilio phone number with country code, e.g. +1… — or a Messaging Service SID starting with MG.",
                        o => ((SmsOptions)o).From, (o, v) => ((SmsOptions)o).From = v),
                    new("defaultCountryCode", "Country code for 10-digit numbers", "text", "+91", null,
                        o => ((SmsOptions)o).DefaultCountryCode, (o, v) => ((SmsOptions)o).DefaultCountryCode = v),
                ],
                o => ((SmsOptions)o).Enabled,
                o => ((SmsOptions)o).AuthToken = "",
                ["Test checks the keys with Twilio. Type a phone number next to Test to also send one real test text."],
                CanTest: true),

            new Integration(
                "firebase", "Firebase (mobile app pop-ups)",
                "Pop-ups on phones through the CorHub mobile app — bookings, messages, payments, plan reminders.",
                firebase, Copy(firebase),
                [
                    new("serviceAccount", "Service-account file (JSON)", "secret", null,
                        "Firebase console → Project settings → Service accounts → Generate new private key. Open the downloaded .json file and paste ALL of it here.",
                        o => ((FirebaseOptions)o).ServiceAccountJson, (o, v) => ((FirebaseOptions)o).ServiceAccountJson = v),
                ],
                o => ((FirebaseOptions)o).Enabled,
                o => ((FirebaseOptions)o).ServiceAccountJson = "",
                [
                    "The CorHub app must use the google-services.json of the SAME Firebase project, and create the Android channel \"" + FirebaseMessaging.Channel + "\" with MAX importance.",
                    "Browser pop-ups keep working without this; it is only for the mobile app.",
                ],
                CanTest: true),

            new Integration(
                "calling", "Calling",
                "Phone calls between customers and businesses through a calling provider.",
                calling, Copy(calling),
                [
                    new("provider", "Provider", "select", null, null,
                        o => ((CallingOptions)o).Provider, (o, v) => ((CallingOptions)o).Provider = v,
                        Options: ["Exotel", "Twilio Voice", "Knowlarity", "Other"]),
                    new("accountSid", "Account SID / API key", "text", null, null,
                        o => ((CallingOptions)o).AccountSid, (o, v) => ((CallingOptions)o).AccountSid = v),
                    new("authToken", "API token", "secret", null, null,
                        o => ((CallingOptions)o).AuthToken, (o, v) => ((CallingOptions)o).AuthToken = v),
                    new("callerId", "Caller number", "text", "+91…", "The number customers see when a call comes from CorHub.",
                        o => ((CallingOptions)o).CallerId, (o, v) => ((CallingOptions)o).CallerId = v),
                ],
                o => ((CallingOptions)o).Enabled,
                o => ((CallingOptions)o).AuthToken = "",
                ["Keys are saved and kept safe here. CorHub does not place calls yet — the Call buttons still open the phone's dialler."],
                CanTest: false),
        ];
    }

    /* --------------------------------- reading -------------------------------- */

    public IReadOnlyList<IntegrationDto> List()
    {
        lock (gate)
        {
            return all.Select(ToDto).ToList();
        }
    }

    /// <summary>Reads every saved key from the database and applies it. Safe to call often.</summary>
    public async Task ReloadAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstateHubContext>();

        var rows = await db.PlatformSettings.AsNoTracking()
            .Where(x => x.Key.StartsWith(Prefix))
            .ToListAsync(ct);

        var next = new Dictionary<string, Stored>();
        foreach (var row in rows)
        {
            if (row.Value.StartsWith(Encrypted))
            {
                var plain = Decrypt(row.Value[Encrypted.Length..]);
                next[row.Key] = plain is null
                    ? new Stored("", row.UpdatedAt, Unreadable: true)
                    : new Stored(plain, row.UpdatedAt, Unreadable: false);
            }
            else
            {
                next[row.Key] = new Stored(row.Value, row.UpdatedAt, Unreadable: false);
            }
        }

        lock (gate)
        {
            stored = next;
            foreach (var i in all)
            {
                Apply(i);
            }
        }
    }

    /* --------------------------------- saving --------------------------------- */

    public async Task<Result<IntegrationDto>> SaveAsync(
        SaveIntegrationRequest req, Guid adminId, CancellationToken ct)
    {
        var integration = all.FirstOrDefault(i => i.Id == (req.Id ?? "").Trim().ToLowerInvariant());
        if (integration is null)
        {
            return Result<IntegrationDto>.NotFound("There is no such integration.");
        }

        var values = req.Values ?? new Dictionary<string, string?>();
        var clear = (req.Clear ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var writes = new Dictionary<string, string>(); // key -> value as stored

        foreach (var f in integration.Fields)
        {
            var dbKey = KeyOf(integration, f);

            if (f.Kind == "secret")
            {
                if (clear.Contains(f.Key))
                {
                    writes[dbKey] = ""; // removed on purpose: wins over the file
                    continue;
                }
                if (values.TryGetValue(f.Key, out var s) && !string.IsNullOrWhiteSpace(s))
                {
                    s = s.Trim();
                    if (s.Length > MaxSecret)
                    {
                        return Result<IntegrationDto>.Invalid($"{f.Label} is too long.");
                    }
                    if (integration.Id == "firebase" && FirebaseOptions.Parse(s) is null)
                    {
                        return Result<IntegrationDto>.Invalid(
                            "That is not a Firebase service-account file. Paste the whole .json file — it has project_id, client_email and private_key in it.");
                    }
                    writes[dbKey] = Encrypted + Encrypt(s);
                }
                continue;
            }

            if (!values.TryGetValue(f.Key, out var raw))
            {
                continue;
            }

            var v = (raw ?? "").Trim();
            if (v.Length > MaxPlain)
            {
                return Result<IntegrationDto>.Invalid($"{f.Label} is too long.");
            }
            if (Check(integration.Id, f, v) is { } problem)
            {
                return Result<IntegrationDto>.Invalid(problem);
            }
            writes[dbKey] = v;
        }

        writes[Prefix + integration.Id + ".enabled"] = req.Enabled ? "true" : "false";

        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstateHubContext>();
            var keys = writes.Keys.ToList();
            var rows = await db.PlatformSettings.Where(x => keys.Contains(x.Key)).ToListAsync(ct);

            foreach (var (k, value) in writes)
            {
                var row = rows.FirstOrDefault(r => r.Key == k);
                if (row is null)
                {
                    row = new PlatformSetting { Key = k };
                    db.PlatformSettings.Add(row);
                }
                row.Value = value;
                row.UpdatedAt = DateTimeOffset.UtcNow;
                row.UpdatedBy = adminId;
            }

            await db.SaveChangesAsync(ct);
        }

        // Names only, never values.
        log.LogInformation("Integration {Id} saved by {Admin}: {Fields}",
            integration.Id, adminId, string.Join(", ", writes.Keys));

        await ReloadAsync(ct);

        lock (gate)
        {
            return Result<IntegrationDto>.Success(ToDto(integration));
        }
    }

    /* --------------------------------- testing -------------------------------- */

    public async Task<IntegrationTestDto> TestAsync(TestIntegrationRequest req, string? adminEmail, CancellationToken ct)
    {
        var id = (req.Id ?? "").Trim().ToLowerInvariant();
        var integration = all.FirstOrDefault(i => i.Id == id);
        if (integration is null)
        {
            return new(false, "There is no such integration.");
        }

        try
        {
            return id switch
            {
                "razorpay" => await TestRazorpayAsync((RazorpayOptions)integration.Target, ct),
                "smtp" => await TestEmailAsync((EmailOptions)integration.Target, req.To, adminEmail, ct),
                "twilio" => await TestTwilioAsync((SmsOptions)integration.Target, req.To, ct),
                "firebase" => await TestFirebaseAsync(ct),
                _ => new(false, "This one cannot be tested from here yet.")
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new(false, "Could not reach the provider from the server: " + ex.Message);
        }
    }

    private static async Task<IntegrationTestDto> TestRazorpayAsync(RazorpayOptions o, CancellationToken ct)
    {
        if (!o.Configured)
        {
            return new(false, "Switch it on and fill in Key ID and Key secret first, then Save.");
        }

        // A read that changes nothing: list at most one order.
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(o.BaseUrl), "orders?count=1"));
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{o.KeyId}:{o.KeySecret}")));

        using var response = await Http.SendAsync(request, ct);
        if (response.IsSuccessStatusCode)
        {
            var mode = o.KeyId.StartsWith("rzp_live_") ? "live mode — real payments" : "test mode";
            var webhook = string.IsNullOrWhiteSpace(o.WebhookSecret)
                ? " Webhook secret is still empty, so a payment whose browser closes early is not picked up automatically."
                : "";
            return new(true, $"Razorpay accepted these keys ({mode}).{webhook}");
        }

        return response.StatusCode == HttpStatusCode.Unauthorized
            ? new(false, "Razorpay refused these keys. Check the Key ID and Key secret are a matching pair.")
            : new(false, $"Razorpay answered {(int)response.StatusCode}. Try again in a minute.");
    }

    private static async Task<IntegrationTestDto> TestEmailAsync(
        EmailOptions o, string? to, string? adminEmail, CancellationToken ct)
    {
        if (!o.Enabled)
        {
            return new(false, "Switch it on and fill in the server, From address and password first, then Save.");
        }

        var target = string.IsNullOrWhiteSpace(to) ? adminEmail : to.Trim();
        if (string.IsNullOrWhiteSpace(target) || !MailAddress.TryCreate(target, out _))
        {
            return new(false, "Give an email address to send the test to.");
        }

        using var message = new MailMessage
        {
            From = new MailAddress(o.FromAddress, o.FromName),
            Subject = "COR HUB test email",
            Body = WelcomeDispatcher.Layout(o, "Email is working",
                WelcomeDispatcher.Callout("&#10003; <strong>This is a test from the COR HUB Integrations screen.</strong><br>"
                    + "If you can read it, welcome emails, password reset codes and plan reminders will reach your users.", "green"),
                "Sent from Super Admin → Integrations → Email (SMTP)."),
            IsBodyHtml = true,
            BodyEncoding = System.Text.Encoding.UTF8,
            SubjectEncoding = System.Text.Encoding.UTF8,
        };
        message.To.Add(target);
        MailLogo.Attach(message);

        using var client = new SmtpClient(o.Host, o.Port)
        {
            EnableSsl = o.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = 20000
        };
        if (!string.IsNullOrWhiteSpace(o.UserName))
        {
            client.Credentials = new NetworkCredential(o.UserName, o.Password);
        }

        try
        {
            await client.SendMailAsync(message, ct);
            return new(true, $"Test email sent to {target}. Check the inbox (and spam).");
        }
        catch (SmtpException ex)
        {
            var hint = ex.Message.Contains("535") || ex.Message.Contains("uthentication")
                ? " The mail server refused the login: check the password (Zoho needs an app-specific password and SMTP access switched on)."
                : "";
            return new(false, "The mail server said: " + ex.Message + hint);
        }
    }

    private async Task<IntegrationTestDto> TestFirebaseAsync(CancellationToken ct)
    {
        var (ok, message) = await fcm.TestAsync(ct);
        return new(ok, message);
    }

    private static async Task<IntegrationTestDto> TestTwilioAsync(SmsOptions o, string? to, CancellationToken ct)
    {
        if (!o.Enabled)
        {
            return new(false, "Switch it on and fill in Account SID, the Auth token (or API Key + secret) and From number first, then Save.");
        }
        var withKey = !string.IsNullOrWhiteSpace(o.ApiKeySid);

        // A read that changes nothing, and works for an API Key as well as the
        // Auth Token: the account's own phone numbers.
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.twilio.com/2010-04-01/Accounts/{Uri.EscapeDataString(o.AccountSid)}/IncomingPhoneNumbers.json?PageSize=50");
        request.Headers.Authorization = TwilioSms.Auth(o);

        using var response = await Http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var (code, said) = TwilioError(await response.Content.ReadAsStringAsync(ct));

            // The whole account is locked until Twilio approves the business (KYC).
            if (code == 20003 && said.Contains("compliance", StringComparison.OrdinalIgnoreCase))
            {
                return new(false, KycMessage);
            }

            // A Restricted API Key may send texts without being allowed to read
            // the phone numbers. The only honest check is then a real test text.
            if (withKey && said.Contains("assertions", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(to))
                {
                    return new(false,
                        "This is a Restricted API Key: it is not allowed to read your phone numbers, so the keys cannot be checked that way. "
                        + "Type your mobile number next to Test to send one real test text — that shows whether it can send. "
                        + "(The key needs the Messaging → Messages → Create permission in Twilio.)");
                }
                return await SendTestTextAsync(o, to, "the API Key", "", ct);
            }

            return response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? new(false, withKey
                    ? $"Twilio refused this API Key ({said}). Check the SK key and its secret, and that the key was made in the account whose Account SID (AC…) is above."
                    : $"Twilio refused these keys ({said}). Check the Account SID and Auth token.")
                : new(false, $"Twilio answered {(int)response.StatusCode}: {said}");
        }

        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement;
        var numbers = root.TryGetProperty("incoming_phone_numbers", out var list)
            ? list.EnumerateArray()
                .Select(x => x.TryGetProperty("phone_number", out var p) ? p.GetString() : null)
                .Where(x => x is not null)
                .Select(x => x!)
                .ToList()
            : [];
        var how = withKey ? "the API Key" : "the Auth Token";
        var fromNote = o.From.StartsWith("MG", StringComparison.Ordinal)
            ? " Texts go out through your Messaging Service."
            : numbers.Contains(o.From)
                ? $" {o.From} is one of your Twilio numbers."
                : $" Warning: {o.From} is not one of this account's numbers ({(numbers.Count == 0 ? "it has none" : string.Join(", ", numbers))}) — texts will be refused.";

        if (string.IsNullOrWhiteSpace(to))
        {
            return new(true, $"Twilio accepted {how}.{fromNote}");
        }

        return await SendTestTextAsync(o, to, how, fromNote, ct);
    }

    private const string KycMessage =
        "Twilio has locked this account until its business verification is approved (error 20003). "
        + "In the Twilio console open Trust Hub → Customer Profiles, complete the Primary Customer Profile and wait for approval. "
        + "Nothing in CorHub needs changing — texts start as soon as Twilio approves.";

    /// <summary>Sends one real test text and says plainly what happened.</summary>
    private static async Task<IntegrationTestDto> SendTestTextAsync(
        SmsOptions o, string to, string how, string fromNote, CancellationToken ct)
    {
        var phone = WelcomeDispatcher.ToE164(to, o.DefaultCountryCode);
        if (phone is null)
        {
            return new(false, $"\"{to}\" is not a phone number, so no test text was sent.");
        }
        var (ok, status, detail) = await TwilioSms.SendAsync(Http, o,
            phone, "COR HUB test message — SMS is working.", ct);
        if (ok)
        {
            return new(true, $"Twilio accepted {how} and sent a test text to {phone}.{fromNote}");
        }
        var (code, said) = TwilioError(detail);
        if (code == 20003 && said.Contains("compliance", StringComparison.OrdinalIgnoreCase))
        {
            return new(false, KycMessage);
        }
        var hint = code switch
        {
            21608 or 21211 when said.Contains("unverified", StringComparison.OrdinalIgnoreCase) =>
                " On a trial account, verify this number first: Phone Numbers → Manage → Verified Caller IDs.",
            21606 or 21659 or 21212 => " Check the From number: it must be one of your Twilio numbers that can send SMS.",
            20003 => " Check the key, its secret and the Account SID; a Restricted key needs Messaging → Messages → Create.",
            _ => ""
        };
        return new(false, $"Twilio refused the test text ({status}{(code is null ? "" : $", error {code}")}): {said}.{hint}");
    }

    /// <summary>Twilio's error code and its own words (unverified number on a trial, bad From…).</summary>
    private static (int? Code, string Message) TwilioError(string body)
    {
        try
        {
            var root = JsonDocument.Parse(body).RootElement;
            int? code = root.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : null;
            var message = root.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
            return (code, message.TrimEnd('.'));
        }
        catch (JsonException)
        {
            return (null, body.Length > 200 ? body[..200] : body);
        }
    }

    /* -------------------------------- plumbing -------------------------------- */

    private void Apply(Integration i)
    {
        foreach (var f in i.Fields)
        {
            var value = stored.TryGetValue(KeyOf(i, f), out var s) && !s.Unreadable
                ? s.Value
                : f.Read(i.Baseline);
            f.Write(i.Target, value);
        }

        if (!IsEnabled(i))
        {
            i.SwitchOff(i.Target);
        }
    }

    private bool IsEnabled(Integration i) =>
        !stored.TryGetValue(Prefix + i.Id + ".enabled", out var s) || s.Value != "false";

    private IntegrationDto ToDto(Integration i)
    {
        var enabled = IsEnabled(i);
        var ready = enabled && i.Ready(i.Target);
        var status = ready ? "ready" : enabled ? "incomplete" : "off";

        var fields = i.Fields.Select(f =>
        {
            stored.TryGetValue(KeyOf(i, f), out var s);
            var source = s is { Unreadable: true } ? "unreadable"
                : s is not null ? "saved"
                : !string.IsNullOrEmpty(f.Read(i.Baseline)) ? "file"
                : "none";

            // The effective value, worked out the same way Apply does, but
            // before the off switch blanks anything.
            var value = s is { Unreadable: false } ? s.Value : f.Read(i.Baseline);
            var has = !string.IsNullOrEmpty(value);
            var secret = f.Kind == "secret";

            return new IntegrationFieldDto(
                f.Key, f.Label, f.Kind,
                secret ? null : value,
                has,
                secret && has
                    ? (f.Key == "serviceAccount" && FirebaseOptions.Parse(value) is { } sa
                        ? $"project {sa.ProjectId}"
                        : Mask(value))
                    : null,
                has || source == "unreadable" ? source : "none",
                f.Placeholder, f.Help, f.Options);
        }).ToList();

        var updated = stored
            .Where(kv => kv.Key.StartsWith(Prefix + i.Id + "."))
            .Select(kv => (DateTimeOffset?)kv.Value.UpdatedAt)
            .DefaultIfEmpty(null)
            .Max();

        return new IntegrationDto(i.Id, i.Name, i.Purpose, enabled, ready, status, i.CanTest, i.Notes, fields, updated);
    }

    private static string KeyOf(Integration i, Field f) => Prefix + i.Id + "." + f.Key;

    /// <summary>Only the last four characters, and only when there are enough to hide the rest.</summary>
    private static string Mask(string v) => v.Length <= 8 ? "••••••" : "••••" + v[^4..];

    private static string? Check(string integration, Field f, string v)
    {
        if (v.Length == 0)
        {
            return null; // empty is allowed: it simply leaves that part off
        }

        return (integration, f.Key) switch
        {
            ("razorpay", "keyId") when !RazorpayKeyId().IsMatch(v) =>
                "The Razorpay Key ID starts with rzp_live_ or rzp_test_.",
            ("smtp", "port") when !int.TryParse(v, out var p) || p is < 1 or > 65535 =>
                "The port is a number such as 587.",
            ("smtp", "enableSsl") when v is not ("true" or "false") =>
                "SSL must be on or off.",
            ("smtp", "fromAddress") when !MailAddress.TryCreate(v, out _) =>
                "The From address is not an email address.",
            ("twilio", "accountSid") when !TwilioSid().IsMatch(v) =>
                "A Twilio Account SID starts with AC and is 34 characters long.",
            ("twilio", "apiKeySid") when !TwilioKey().IsMatch(v) =>
                "A Twilio API Key SID starts with SK and is 34 characters long.",
            ("twilio", "from") when !PhoneNumber().IsMatch(v) && !TwilioService().IsMatch(v) =>
                "From is your Twilio phone number with its country code (+1…), or a Messaging Service SID starting with MG.",
            ("calling", "callerId") when !PhoneNumber().IsMatch(v) =>
                $"{f.Label} must be a phone number with its country code, like +919876543210.",
            ("twilio", "defaultCountryCode") when !CountryCode().IsMatch(v) =>
                "The country code looks like +91.",
            ("calling", "provider") when f.Options is { } opts && !opts.Contains(v) =>
                "Choose a provider from the list.",
            _ => null
        };
    }

    private string Encrypt(string plain)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var data = Encoding.UTF8.GetBytes(plain);
        var cipher = new byte[data.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, data, cipher, tag);
        return Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
    }

    private string? Decrypt(string packed)
    {
        try
        {
            var bytes = Convert.FromBase64String(packed);
            var nonce = bytes[..12];
            var tag = bytes[12..28];
            var cipher = bytes[28..];
            var plain = new byte[cipher.Length];
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(nonce, cipher, tag, plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
        {
            // Saved by a copy of the API with a different Integrations:EncryptionKey.
            return null;
        }
    }

    /// <summary>A detached copy of the settings as the server file gave them.</summary>
    private static T Copy<T>(T value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;

    private sealed record Stored(string Value, DateTimeOffset UpdatedAt, bool Unreadable);

    private sealed record Field(
        string Key, string Label, string Kind, string? Placeholder, string? Help,
        Func<object, string> Read, Action<object, string> Write,
        IReadOnlyList<string>? Options = null);

    private sealed record Integration(
        string Id, string Name, string Purpose,
        object Target, object Baseline,
        Field[] Fields,
        Func<object, bool> Ready,
        Action<object> SwitchOff,
        IReadOnlyList<string> Notes,
        bool CanTest);

    private static Regex RazorpayKeyId() => new(@"^rzp_(live|test)_[A-Za-z0-9]+$");
    private static Regex TwilioSid() => new(@"^AC[0-9a-fA-F]{32}$");
    private static Regex TwilioKey() => new(@"^SK[0-9a-fA-F]{32}$");
    private static Regex TwilioService() => new(@"^MG[0-9a-fA-F]{32}$");
    private static Regex PhoneNumber() => new(@"^\+[1-9][0-9]{6,14}$");
    private static Regex CountryCode() => new(@"^\+[1-9][0-9]{0,3}$");
}

/// <summary>Loads the saved keys at start, then once a minute so every copy of the API agrees.</summary>
public sealed class IntegrationSettingsLoader(
    IntegrationSettingsService settings,
    ILogger<IntegrationSettingsLoader> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                await settings.ReloadAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Until it can be read, the server file's values stay in use.
                log.LogWarning(ex, "Could not read the saved integration keys.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
