using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Text;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Reminds owners and users that their plan or free trial is running out.
///
/// Notifications on the devices they allowed: every morning and every evening
/// (India time) for the last three days, and once more when it has ended.
///
/// Email (27 Nov 2026): exactly two, each once per trial or plan — one about a
/// day before ("Your COR HUB account expires tomorrow") and one when it has
/// ended. A renewal moves the end date, so the next period is warned again.
///
/// Owners are told their services will be hidden from users; users that they
/// will not be able to contact owners or book rooms.
/// </summary>
public sealed class PlanReminderDispatcher(
    IServiceScopeFactory scopes,
    PushQueue push,
    EmailOptions email,
    ILogger<PlanReminderDispatcher> log) : BackgroundService
{
    private static readonly TimeSpan Ist = TimeSpan.FromHours(5.5);

    /// <summary>The morning round goes out from 9 am, the evening round from 6 pm.</summary>
    private const int MorningFrom = 9, MorningTo = 13, EveningFrom = 18, EveningTo = 22;

    /// <summary>How close to the end the reminders start.</summary>
    private const int DaysAhead = 3;

    /// <summary>Remembers the last round sent ("2026-09-30-am"), so a restart never sends one twice.</summary>
    private const string LastRoundKey = "reminders.plan.last-round";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Let the API finish starting (and the database patches run) first.
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
        do
        {
            try
            {
                await RunRoundAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // A reminder is a courtesy; a failed round must not stop the next.
                log.LogWarning(ex, "Plan reminders failed this round.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunRoundAsync(CancellationToken ct)
    {
        var nowIst = DateTimeOffset.UtcNow.ToOffset(Ist);
        var slot = nowIst.Hour >= MorningFrom && nowIst.Hour < MorningTo ? "am"
            : nowIst.Hour >= EveningFrom && nowIst.Hour < EveningTo ? "pm"
            : null;
        if (slot is null)
        {
            return;
        }
        var round = $"{nowIst:yyyy-MM-dd}-{slot}";

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstateHubContext>();

        // Claim the round before sending, so a crash part-way never repeats it.
        var marker = await db.PlatformSettings.FirstOrDefaultAsync(s => s.Key == LastRoundKey, ct);
        if (marker?.Value == round)
        {
            return;
        }
        if (marker is null)
        {
            db.PlatformSettings.Add(new PlatformSetting { Key = LastRoundKey, Value = round });
        }
        else
        {
            marker.Value = round;
            marker.UpdatedAt = DateTimeOffset.UtcNow;
        }
        await db.SaveChangesAsync(ct);

        var now = DateTimeOffset.UtcNow;
        var soon = now.AddDays(DaysAhead);
        // "Has ended" goes out in the first round or two after the end.
        var lately = now.AddHours(-12);

        var due = await (
                from s in db.Subscriptions.AsNoTracking()
                join a in db.Accounts.AsNoTracking() on s.AccountId equals a.Id
                join p in db.SubscriptionPlans.AsNoTracking() on s.PlanId equals p.Id into plans
                from p in plans.DefaultIfEmpty()
                where a.IsActive
                      && a.Role != AccountRole.SuperAdmin
                      && ((s.Status == SubscriptionStatus.Trialing
                           && s.TrialEndsAt > lately && s.TrialEndsAt <= soon)
                          || ((s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled)
                              && s.EndsAt != null && s.EndsAt > lately && s.EndsAt <= soon))
                select new Due(
                    s.Id,
                    s.ExpiryWarnedFor,
                    s.ExpiredMailedFor,
                    a.Id,
                    a.FullName,
                    a.Email,
                    a.Role == AccountRole.Owner,
                    s.Status == SubscriptionStatus.Trialing,
                    s.Status == SubscriptionStatus.Trialing ? s.TrialEndsAt : s.EndsAt!.Value,
                    p == null ? null : p.Name))
            .ToListAsync(ct);

        var mailed = 0;
        foreach (var d in due)
        {
            var note = Compose(d, nowIst);
            push.Enqueue(new PushNote(d.AccountId, note.Title, note.Body, "/subscribe", "plan-reminder"));

            // One email a day before, one when it has ended — never more per period.
            var ended = d.EndsAt <= now;
            var warnNow = !ended && d.EndsAt - now <= WarnWithin && d.WarnedFor != d.EndsAt;
            var endNow = ended && d.EndedMailedFor != d.EndsAt;
            if ((warnNow || endNow) && await SendEmailAsync(d, ct))
            {
                var mine = db.Subscriptions.Where(x => x.Id == d.SubscriptionId);
                if (warnNow)
                {
                    await mine.ExecuteUpdateAsync(u => u.SetProperty(x => x.ExpiryWarnedFor, d.EndsAt), ct);
                }
                else
                {
                    await mine.ExecuteUpdateAsync(u => u.SetProperty(x => x.ExpiredMailedFor, d.EndsAt), ct);
                }
                mailed++;
            }
        }
        if (mailed > 0)
        {
            log.LogInformation("Expiry emails ({Round}) sent to {Count} accounts.", round, mailed);
        }

        if (due.Count > 0)
        {
            log.LogInformation("Plan reminders ({Round}) sent to {Count} accounts.", round, due.Count);
        }
    }

    /// <summary>
    /// How close to the end the "expires tomorrow" email goes. Rounds run morning and
    /// evening, so 30 hours means it arrives roughly a day before, never days early.
    /// </summary>
    private static readonly TimeSpan WarnWithin = TimeSpan.FromHours(30);

    private sealed record Due(
        Guid SubscriptionId, DateTimeOffset? WarnedFor, DateTimeOffset? EndedMailedFor,
        Guid AccountId, string Name, string Email, bool IsOwner, bool IsTrial, DateTimeOffset EndsAt, string? PlanName);

    private sealed record Note(string Title, string Body);

    private static Note Compose(Due d, DateTimeOffset nowIst)
    {
        var endIst = d.EndsAt.ToOffset(Ist);
        // "Quarterly Plan" must not become "Your Quarterly Plan plan".
        var what = d.IsTrial ? "Your free trial"
            : d.PlanName is { } n
                ? (n.TrimEnd().EndsWith("plan", StringComparison.OrdinalIgnoreCase) ? $"Your {n.Trim()}" : $"Your {n.Trim()} plan")
                : "Your plan";
        var act = d.IsTrial ? "Choose a plan" : "Renew";

        if (d.EndsAt <= DateTimeOffset.UtcNow)
        {
            return new Note(
                $"{what} has ended",
                d.IsOwner
                    ? "Your services are now hidden from users. Choose a plan to show them again — nothing was deleted."
                    : "Choose a plan to keep contacting providers, sending enquiries and making bookings.");
        }

        var days = endIst.Date.Subtract(nowIst.Date).Days;
        var when = days <= 0 ? "ends today" : days == 1 ? "ends tomorrow" : $"ends in {days} days";
        var at = endIst.ToString("d MMM, h:mm tt", CultureInfo.InvariantCulture) + " (India time)";

        return new Note(
            $"{what} {when}",
            d.IsOwner
                ? $"{act} before {at} so your services stay visible to customers."
                : $"{act} before {at} to keep contacting providers, sending enquiries and making bookings.");
    }

    /// <summary>The expiry email: plain words, when exactly, what happens, and one green button.</summary>
    private (string Subject, string Html) ExpiryEmail(Due d)
    {
        var name = WebUtility.HtmlEncode(d.Name);
        var ended = d.EndsAt <= DateTimeOffset.UtcNow;
        var endIst = d.EndsAt.ToOffset(Ist);
        var at = endIst.ToString("dddd, d MMMM yyyy 'at' h:mm tt", CultureInfo.InvariantCulture) + " (India time)";
        var what = d.IsTrial ? "free trial" : d.PlanName is { } n ? WebUtility.HtmlEncode(n.Trim()) : "plan";
        var whenWord = endIst.Date == DateTimeOffset.UtcNow.ToOffset(Ist).Date ? "today" : "tomorrow";

        string subject, title, lead, after;
        if (ended)
        {
            subject = "Your COR HUB account has expired";
            title = "Your account has expired";
            lead = $"Your COR HUB {what} ended on <strong>{at}</strong>.";
            after = d.IsOwner
                ? "Your services and listings are now hidden from customers, and new enquiries and bookings cannot reach you. Nothing was deleted: choose a plan and everything shows again straight away."
                : "You can still look around, but contacting providers, sending enquiries and making bookings are paused. Choose a plan to carry on.";
        }
        else
        {
            subject = $"Your COR HUB account expires {whenWord}";
            title = $"Your account expires {whenWord}";
            lead = $"Your COR HUB {what} ends on <strong>{at}</strong>.";
            after = d.IsOwner
                ? "After that your services and listings are hidden from customers until you renew. Renew now and nothing stops."
                : "After that you cannot contact providers, send enquiries or make bookings until you choose a plan. Renew now and nothing stops.";
        }

        var body = $"""
            <p style="margin:0">Hi <strong>{name}</strong>,</p>
            {WelcomeDispatcher.Callout($"{(ended ? "&#9888;&#65039;" : "&#9200;")} <strong>{title}.</strong><br>{lead}", ended ? "red" : "orange")}
            <p style="margin:14px 0 0">{after}</p>
            <p style="margin:14px 0 0">Open <strong>Your plan</strong> in COR HUB; it takes a minute and you pay securely online.</p>
            {WelcomeDispatcher.Button(email.Link("/subscribe"), d.IsTrial ? "Choose a plan" : "Renew my plan")}
            """;
        var html = WelcomeDispatcher.Layout(email, title, body,
            "We email you once the day before your trial or plan ends, and once when it has ended.");
        return (subject, html);
    }

    /// <summary>Sends the expiry email. True when the mail server took it.</summary>
    private async Task<bool> SendEmailAsync(Due d, CancellationToken ct)
    {
        if (!email.Enabled || string.IsNullOrWhiteSpace(d.Email))
        {
            return false;
        }

        try
        {
            var (subject, html) = ExpiryEmail(d);
            using var message = new MailMessage
            {
                From = new MailAddress(email.FromAddress, email.FromName),
                Subject = subject,
                Body = html,
                IsBodyHtml = true,
                BodyEncoding = Encoding.UTF8,
                SubjectEncoding = Encoding.UTF8
            };
            message.To.Add(new MailAddress(d.Email, d.Name));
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
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Expiry email to {Email} failed.", d.Email);
            return false;
        }
    }
}
