using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// The mailbox welcome emails go out from. The password is a secret: it lives
/// in user-secrets locally and in the environment on a host. Until it is set,
/// email is simply off.
/// </summary>
public class EmailOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromAddress { get; set; } = "";
    public string FromName { get; set; } = "COR HUB";

    /// <summary>
    /// The CorHub website, for the buttons in emails ("https://corhub.cortracker360.com").
    /// Empty leaves the buttons out.
    /// </summary>
    public string SiteUrl { get; set; } = "";

    /// <summary>A page of the site ("/subscribe"), or null when no site is set. The app uses hash routes.</summary>
    public string? Link(string path) =>
        string.IsNullOrWhiteSpace(SiteUrl) ? null : SiteUrl.TrimEnd('/') + "/#" + path;

    // A login with no password is a mailbox that will refuse every send.
    public bool Enabled =>
        !string.IsNullOrWhiteSpace(Host)
        && !string.IsNullOrWhiteSpace(FromAddress)
        && (string.IsNullOrWhiteSpace(UserName) || !string.IsNullOrWhiteSpace(Password));
}

/// <summary>
/// The Twilio account welcome texts go out from. AuthToken is a secret. Leave
/// AccountSid, AuthToken or From empty and SMS is simply off.
/// </summary>
public class SmsOptions
{
    /// <summary>The Twilio account the texts are sent from (AC…). Always needed: it is in the address.</summary>
    public string AccountSid { get; set; } = "";

    /// <summary>
    /// An API Key SID (SK…), when signing in with an API Key rather than the
    /// account's own Auth Token. Its secret then goes in <see cref="AuthToken"/>.
    /// </summary>
    public string ApiKeySid { get; set; } = "";

    /// <summary>The account's Auth Token — or, with an API Key, the key's secret.</summary>
    public string AuthToken { get; set; } = "";

    /// <summary>The Twilio number, in E.164 form (+15005550006), or a Messaging Service SID (MG…).</summary>
    public string From { get; set; } = "";

    /// <summary>Who Twilio is told is signing in: the API Key when one is set, otherwise the account.</summary>
    public string Username => string.IsNullOrWhiteSpace(ApiKeySid) ? AccountSid : ApiKeySid;
    /// <summary>Put in front of a bare ten-digit number, which is how people type an Indian mobile.</summary>
    public string DefaultCountryCode { get; set; } = "+91";

    public bool Enabled =>
        !string.IsNullOrWhiteSpace(AccountSid)
        && !string.IsNullOrWhiteSpace(AuthToken)
        && !string.IsNullOrWhiteSpace(From);
}

/// <summary>Sends one text through Twilio, with the account's Auth Token or an API Key.</summary>
public static class TwilioSms
{
    public static async Task<(bool Ok, int Status, string Detail)> SendAsync(
        HttpClient http, SmsOptions sms, string to, string body, CancellationToken ct)
    {
        var form = new Dictionary<string, string> { ["To"] = to, ["Body"] = body };
        // A Messaging Service (MG…) picks the sending number itself.
        if (sms.From.StartsWith("MG", StringComparison.Ordinal))
        {
            form["MessagingServiceSid"] = sms.From;
        }
        else
        {
            form["From"] = sms.From;
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://api.twilio.com/2010-04-01/Accounts/{Uri.EscapeDataString(sms.AccountSid)}/Messages.json")
        {
            Content = new FormUrlEncodedContent(form)
        };
        request.Headers.Authorization = Auth(sms);

        using var response = await http.SendAsync(request, ct);
        var detail = response.IsSuccessStatusCode ? "" : await response.Content.ReadAsStringAsync(ct);
        return (response.IsSuccessStatusCode, (int)response.StatusCode, detail);
    }

    /// <summary>Basic auth: the API Key (or the account) and its secret (or Auth Token).</summary>
    public static AuthenticationHeaderValue Auth(SmsOptions sms) =>
        new("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes($"{sms.Username}:{sms.AuthToken}")));
}

/// <summary>
/// Someone who has just signed up, and where to greet them. TrialEndsAt is
/// null when the Super Admin has switched free trials off for their side.
/// BusinessType is the provider's type (home / education / services); null for a user.
/// </summary>
public sealed record WelcomeNote(
    string Name, string Email, string? Phone, string Role,
    DateTimeOffset? TrialEndsAt = null, string? BusinessType = null);

/// <summary>
/// Hands new sign-ups from the register request to <see cref="WelcomeDispatcher"/>,
/// so a slow mail server or SMS gateway never holds up creating the account.
/// </summary>
public sealed class WelcomeQueue
{
    private readonly Channel<WelcomeNote> channel = Channel.CreateBounded<WelcomeNote>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropOldest });

    public void Enqueue(WelcomeNote note) => channel.Writer.TryWrite(note);

    internal IAsyncEnumerable<WelcomeNote> ReadAllAsync(CancellationToken ct) =>
        channel.Reader.ReadAllAsync(ct);
}

/// <summary>Sends each new account a welcome email and, when it gave a number, a text.</summary>
public sealed class WelcomeDispatcher(
    WelcomeQueue queue,
    EmailOptions email,
    SmsOptions sms,
    ILogger<WelcomeDispatcher> log) : BackgroundService
{
    private const string Brand = "COR HUB";

    // One client for the life of the app; the pooled lifetime keeps DNS fresh.
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    });

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!email.Enabled)
        {
            log.LogInformation("Welcome emails are off: Email:Password (or Email:Host / Email:FromAddress) is not set.");
        }
        if (!sms.Enabled)
        {
            log.LogInformation("Welcome texts are off: Sms:AccountSid / Sms:AuthToken / Sms:From are not set.");
        }

        await foreach (var note in queue.ReadAllAsync(stoppingToken))
        {
            // Each channel on its own: a bad phone number must not cost the email.
            await Try(() => SendEmailAsync(note, stoppingToken), "email", note.Email, stoppingToken);
            await Try(() => SendSmsAsync(note, stoppingToken), "text", note.Phone, stoppingToken);
        }
    }

    private async Task Try(Func<Task> send, string what, string? to, CancellationToken ct)
    {
        try
        {
            await send();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // A welcome is a courtesy. Losing one must never stop the rest.
            log.LogWarning(ex, "Welcome {What} to {To} failed.", what, to);
        }
    }

    /* --------------------------------- email -------------------------------- */

    private async Task SendEmailAsync(WelcomeNote note, CancellationToken ct)
    {
        if (!email.Enabled)
        {
            return;
        }

        using var message = new MailMessage
        {
            From = new MailAddress(email.FromAddress, email.FromName),
            Subject = note.Role == "Owner"
                ? $"Welcome to {Brand} — your business account is ready"
                : $"Welcome to {Brand} — your account is ready",
            Body = EmailHtml(note, email),
            IsBodyHtml = true,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8
        };
        message.To.Add(new MailAddress(note.Email, note.Name));
        MailLogo.Attach(message);

        using var client = new SmtpClient(email.Host, email.Port)
        {
            EnableSsl = email.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network
        };
        if (!string.IsNullOrWhiteSpace(email.UserName))
        {
            client.Credentials = new NetworkCredential(email.UserName, email.Password);
        }

        await client.SendMailAsync(message, ct);
        log.LogInformation("Welcome email sent to {Email}.", note.Email);
    }

    private static readonly TimeSpan Ist = TimeSpan.FromHours(5.5);

    /// <summary>"16 Nov 2026, 10:30 AM" in India time.</summary>
    internal static string IstText(DateTimeOffset at) =>
        at.ToOffset(Ist).ToString("d MMM yyyy, h:mm tt", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The brand's colours, as in the logo: COR red, button green.</summary>
    internal const string BrandRed = "#d7141a";
    internal const string ActionGreen = "#16a34a";

    /// <summary>
    /// A green button, or nothing when the site address is not set. Built as a
    /// table cell, which is how a button stays a button in Outlook too.
    /// </summary>
    internal static string Button(string? href, string text) =>
        href is null
            ? ""
            : $"""
              <table role="presentation" cellpadding="0" cellspacing="0" border="0" align="center" style="margin:26px auto 8px">
                <tr><td align="center" bgcolor="{ActionGreen}" style="border-radius:10px">
                  <a href="{WebUtility.HtmlEncode(href)}" style="display:inline-block;padding:13px 34px;font-family:Segoe UI,Arial,sans-serif;font-size:15px;font-weight:700;color:#ffffff;text-decoration:none;border-radius:10px;background:{ActionGreen}">{WebUtility.HtmlEncode(text)} &rarr;</a>
                </td></tr>
              </table>
              """;

    /// <summary>
    /// The logo, carried inside the email itself (cid:corhub-logo). Mail apps such as Zoho
    /// and Gmail block pictures loaded from a website, so a linked logo shows as a broken
    /// image; an attached one always shows. Send every email through <see cref="MailLogo.Attach"/>.
    /// </summary>
    private static string Logo(EmailOptions email, int width) =>
        $"""<img src="cid:{MailLogo.ContentId}" width="{width}" alt="COR HUB" style="display:block;margin:0 auto;border:0;outline:none;width:{width}px;height:auto">""";

    /// <summary>A step number in the brand red, for the owner's three steps.</summary>
    private static string Step(int n) => $"""<span style="font-family:Segoe UI,Arial,sans-serif;font-size:15px;font-weight:800;color:{BrandRed}">{n}</span>""";

    /// <summary>
    /// A soft coloured box for the one thing that matters most in an email:
    /// "green" good news, "orange" a date to watch, "red" something ended,
    /// "blue" plain information.
    /// </summary>
    internal static string Callout(string html, string tone = "blue")
    {
        var (bg, border, ink) = tone switch
        {
            "green" => ("#f0fdf4", "#bbf7d0", "#15803d"),
            "orange" => ("#fff7ed", "#fed7aa", "#7c2d12"),
            "red" => ("#fef2f2", "#fecaca", "#991b1b"),
            _ => ("#eff6ff", "#bfdbfe", "#1e3a8a"),
        };
        return $"""
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="margin:16px 0 4px">
              <tr><td style="background:{bg};border:1px solid {border};border-radius:12px;padding:14px 16px;font-family:Segoe UI,Arial,sans-serif;font-size:14.5px;line-height:1.55;color:{ink}">
                {html}
              </td></tr>
            </table>
            """;
    }

    /// <summary>One small row: an icon in a soft circle, a bold label and a line of text.</summary>
    private static string Feature(string icon, string title, string text) => $"""
        <tr>
          <td width="44" valign="top" style="padding:7px 0">
            <div style="width:34px;height:34px;line-height:34px;border-radius:50%;background:#fef2f2;text-align:center;font-size:17px">{icon}</div>
          </td>
          <td valign="top" style="padding:7px 0 7px 6px;font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#374151;line-height:1.45">
            <strong style="color:#111827">{title}</strong><br>{text}
          </td>
        </tr>
        """;

    /// <summary>
    /// The CorHub email card: logo, a red heading, the body, and a footer with
    /// the logo and a line about the company. Every style is inline and the
    /// layout is tables, because that is what Gmail, Outlook and phone mail
    /// apps all draw the same way.
    /// </summary>
    internal static string Layout(EmailOptions email, string heading, string bodyHtml, string? footnote = null)
    {
        footnote ??= "If you did not create this account, reply to this email and we will look into it.";
        var site = string.IsNullOrWhiteSpace(email.SiteUrl) ? null : email.SiteUrl.TrimEnd('/');
        var siteName = site is null ? "" : WebUtility.HtmlEncode(new Uri(site).Host);
        return $"""
            <!DOCTYPE html>
            <html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"></head>
            <body style="margin:0;padding:0;background:#f3f4f6">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background:#f3f4f6">
              <tr><td align="center" style="padding:24px 12px">
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="max-width:560px;background:#ffffff;border-radius:16px;overflow:hidden;border-top:5px solid {BrandRed}">
                  <tr><td align="center" style="padding:28px 28px 6px">{Logo(email, 150)}</td></tr>
                  <tr><td align="center" style="padding:6px 28px 0;font-family:Segoe UI,Arial,sans-serif">
                    <h1 style="margin:0;font-size:26px;line-height:1.25;font-weight:800;color:{BrandRed}">{heading}</h1>
                  </td></tr>
                  <tr><td style="padding:18px 30px 28px;font-family:Segoe UI,Arial,sans-serif;font-size:15px;line-height:1.6;color:#1f2937">
                    {bodyHtml}
                  </td></tr>
                  <tr><td style="padding:0 30px"><div style="border-top:1px solid #e5e7eb;font-size:0;line-height:0">&nbsp;</div></td></tr>
                  <tr><td align="center" style="padding:22px 30px 26px;font-family:Segoe UI,Arial,sans-serif">
                    {Logo(email, 96)}
                    <p style="margin:12px 0 4px;font-size:13px;line-height:1.55;color:#4b5563">
                      <strong style="color:#111827">COR HUB</strong> brings home services, property and rooms, education,
                      events and business services in your city together in one place — find trusted providers,
                      compare, book and pay securely.
                    </p>
                    {(site is null ? "" : $"""<p style="margin:6px 0 0;font-size:13px"><a href="{WebUtility.HtmlEncode(site)}" style="color:{BrandRed};font-weight:600;text-decoration:none">{siteName}</a></p>""")}
                    <p style="margin:14px 0 0;font-size:11.5px;line-height:1.5;color:#9ca3af">
                      {footnote}<br>
                      &copy; {DateTime.UtcNow.Year} COR HUB. All rights reserved.
                    </p>
                  </td></tr>
                </table>
              </td></tr>
            </table>
            </body></html>
            """;
    }

    private static string EmailHtml(WelcomeNote note, EmailOptions email)
    {
        var name = WebUtility.HtmlEncode(FirstName(note.Name));
        var address = WebUtility.HtmlEncode(note.Email);
        var owner = note.Role == "Owner";
        var ends = note.TrialEndsAt is { } t ? IstText(t) : null;

        // "✓ created successfully", the first thing they read after their name.
        var created = $"""
            <table role="presentation" cellpadding="0" cellspacing="0" border="0" style="margin:14px 0 6px">
              <tr><td style="background:#f0fdf4;border:1px solid #bbf7d0;border-radius:12px;padding:8px 14px;font-size:14px;color:#15803d;font-weight:600">
                &#10003;&nbsp; Your {(owner ? "business account" : "account")} has been created successfully
              </td></tr>
            </table>
            """;

        // The free trial, in a soft box of its own.
        string TrialBox(string text) => $"""
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="margin:18px 0 4px">
              <tr><td style="background:#fff7ed;border:1px solid #fed7aa;border-radius:12px;padding:14px 16px;font-size:14px;line-height:1.55;color:#7c2d12">
                {text}
              </td></tr>
            </table>
            """;

        string body;
        if (owner)
        {
            var kind = FiveGroups.Groups.FirstOrDefault(g => g.Id == note.BusinessType)?.Name;
            var trial = ends is not null
                ? TrialBox($"<strong>&#127873; Free trial until {ends}</strong> (India time).<br>"
                           + "Your listings are shown to customers during the trial. Choose a plan before it ends to keep them visible — we will remind you by email.")
                : TrialBox("To show your services to customers, choose a plan after signing in.");

            body = $"""
                <p style="margin:0">Hi <strong>{name}</strong>,</p>
                {created}
                <p style="margin:10px 0 6px">Welcome aboard{(kind is null ? "" : $" — your business is listed under <strong>{kind}</strong>")}. Three steps to your first customer:</p>
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0">
                  {Feature(Step(1), "Complete your business profile", "Photos, the cities and areas you serve, and your payment details.")}
                  {Feature(Step(2), "Add your listings", "Choose your services and put up what you offer.")}
                  {Feature(Step(3), "Answer enquiries and bookings", "Turn on notifications so you never miss one.")}
                </table>
                {trial}
                {Button(email.Link("/owner/dashboard"), "Open my dashboard")}
                <p style="margin:14px 0 0;font-size:13.5px;color:#4b5563;text-align:center">Sign in any time with <strong>{address}</strong> and the password you chose.</p>
                """;
        }
        else
        {
            var trial = ends is not null
                ? TrialBox($"<strong>&#127873; Free trial until {ends}</strong> (India time).<br>"
                           + "Browse and search everything. To contact providers, send enquiries and book, choose a plan — we will remind you before the trial ends.")
                : TrialBox("Browse and search everything. To contact providers, send enquiries and book, choose a plan.");

            body = $"""
                <p style="margin:0">Hi <strong>{name}</strong>,</p>
                {created}
                <p style="margin:10px 0 6px">Everything you need in your city, in one place:</p>
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0">
                  {Feature("&#127968;", "Home services &amp; repairs", "Cleaning, repairs, painting, movers and more.")}
                  {Feature("&#127970;", "Property &amp; rooms", "Homes to buy or rent, PGs, hostels and shared rooms.")}
                  {Feature("&#127891;", "Education &amp; more", "Schools, tutors and courses, events and business services.")}
                </table>
                {trial}
                {Button(email.Link("/services"), "Start exploring")}
                <p style="margin:14px 0 0;font-size:13.5px;color:#4b5563;text-align:center">Sign in any time with <strong>{address}</strong> and the password you chose.</p>
                """;
        }

        return Layout(email, $"Welcome to {Brand}", body);
    }

    /* ---------------------------------- SMS --------------------------------- */

    private async Task SendSmsAsync(WelcomeNote note, CancellationToken ct)
    {
        if (!sms.Enabled || string.IsNullOrWhiteSpace(note.Phone))
        {
            return;
        }

        var to = ToE164(note.Phone, sms.DefaultCountryCode);
        if (to is null)
        {
            log.LogWarning("Welcome text skipped: {Phone} is not a phone number.", note.Phone);
            return;
        }

        var body = $"Hi {FirstName(note.Name)}, your {Brand} account was created successfully. "
                   + $"Welcome to {Brand}! Sign in with {note.Email}.";

        var (ok, status, detail) = await TwilioSms.SendAsync(Http, sms, to, body, ct);
        if (!ok)
        {
            // Twilio explains itself in the body: unverified number on a trial, bad From, and so on.
            log.LogWarning("Twilio refused the welcome text to {To}: {Status} {Detail}", to, status, detail);
            return;
        }

        log.LogInformation("Welcome text sent to {To}.", to);
    }

    /// <summary>"98765 43210" → "+919876543210"; "+1 (415) 555-0100" → "+14155550100".</summary>
    internal static string? ToE164(string phone, string defaultCountryCode)
    {
        var plus = phone.TrimStart().StartsWith('+');
        var digits = new string(phone.Where(char.IsDigit).ToArray());

        if (plus)
        {
            return digits.Length is >= 8 and <= 15 ? "+" + digits : null;
        }
        if (digits.Length == 11 && digits[0] == '0')
        {
            digits = digits[1..]; // 09876543210, the trunk-prefixed Indian form
        }
        if (digits.Length == 10)
        {
            return defaultCountryCode.Trim() + digits;
        }
        return digits.Length is >= 11 and <= 15 ? "+" + digits : null;
    }

    private static string FirstName(string name) =>
        name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
}

/// <summary>Puts the COR HUB logo inside an HTML email as an inline picture.</summary>
public static class MailLogo
{
    public const string ContentId = "corhub-logo";

    private static readonly Lazy<byte[]> Png = new(() =>
    {
        using var s = typeof(MailLogo).Assembly.GetManifestResourceStream("corhub-logo-light.png")
            ?? throw new InvalidOperationException("Logo resource missing.");
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    });

    /// <summary>Moves the message's HTML body into an HTML view that carries the logo.</summary>
    public static void Attach(MailMessage message)
    {
        var html = message.Body;
        if (string.IsNullOrEmpty(html) || !html.Contains("cid:" + ContentId))
        {
            return;
        }

        message.Body = "";
        var view = AlternateView.CreateAlternateViewFromString(html, Encoding.UTF8, "text/html");
        view.LinkedResources.Add(new LinkedResource(new MemoryStream(Png.Value), "image/png")
        {
            ContentId = ContentId,
            TransferEncoding = System.Net.Mime.TransferEncoding.Base64
        });
        message.AlternateViews.Add(view);
    }
}
