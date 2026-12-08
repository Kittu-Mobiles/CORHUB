using System.Net;
using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Logging;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Emails a password-reset code to the address on the account, through the
/// same mailbox as the welcome emails (<see cref="EmailOptions"/>).
///
/// The code is never handed back to whoever asked for it: only the owner of
/// the inbox can read it, which is the whole point of a reset code. While the
/// Email settings are empty, nothing is sent and resets cannot be completed.
/// </summary>
public sealed class PasswordResetMailer(EmailOptions email, ILogger<PasswordResetMailer> log)
{
    private const string Brand = "COR HUB";

    /// <summary>True when an email can actually go out.</summary>
    public bool Enabled => email.Enabled;

    /// <summary>
    /// Sends in the background, so the reply to the request takes the same
    /// time whether or not the address has an account.
    /// </summary>
    public void Send(string to, string name, string code, int minutes)
    {
        if (!email.Enabled)
        {
            log.LogWarning("Password reset asked for {Email}, but email is off (Email settings are empty).", to);
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                using var message = new MailMessage
                {
                    From = new MailAddress(email.FromAddress, email.FromName),
                    Subject = $"Your {Brand} password reset code",
                    Body = Html(email, name, code, minutes),
                    IsBodyHtml = true,
                    BodyEncoding = Encoding.UTF8,
                    SubjectEncoding = Encoding.UTF8
                };
                message.To.Add(new MailAddress(to, name));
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

                await client.SendMailAsync(message);
                log.LogInformation("Password reset code sent to {Email}.", to);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Password reset email to {Email} failed.", to);
            }
        });
    }

    private static string Html(EmailOptions email, string name, string code, int minutes)
    {
        var first = WebUtility.HtmlEncode(
            (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "there");
        var digits = WebUtility.HtmlEncode(code);

        // The code itself, big and easy to copy, in a dashed red box.
        var codeBox = $"""
            <table role="presentation" cellpadding="0" cellspacing="0" border="0" align="center" style="margin:20px auto 10px">
              <tr><td align="center" style="border:2px dashed {WelcomeDispatcher.BrandRed};border-radius:14px;background:#fff5f5;padding:14px 30px;font-family:Consolas,Menlo,monospace;font-size:34px;font-weight:800;letter-spacing:10px;color:#111827">{digits}</td></tr>
            </table>
            """;

        var body = $"""
            <p style="margin:0">Hi <strong>{first}</strong>,</p>
            <p style="margin:12px 0 0">Someone asked to reset the password on your {Brand} account. Enter this code on the reset screen:</p>
            {codeBox}
            <p style="margin:0;text-align:center;font-size:13.5px;color:#4b5563">It works once and expires in <strong>{minutes} minutes</strong>.</p>
            {WelcomeDispatcher.Callout("&#128274; <strong>Keep this code to yourself.</strong> COR HUB will never ask you for it by phone, chat or email.", "blue")}
            {WelcomeDispatcher.Button(email.Link("/forgot-password"), "Reset my password")}
            """;

        return WelcomeDispatcher.Layout(email, "Reset your password", body,
            "If you did not ask for this, ignore this email — your password stays as it is.");
    }
}
