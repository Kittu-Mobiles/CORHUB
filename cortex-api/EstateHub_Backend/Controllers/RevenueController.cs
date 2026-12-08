using EstateHub.DataAccess.Context;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// The Super Admin's payments report: every confirmed plan payment from owners
/// and users, by month and by year. The money itself was paid straight to the
/// Super Admin (UPI, QR or bank); this is the record of it.
/// </summary>
[Route("api/admin/revenue")]
[Authorize(Roles = "superadmin")]
public class RevenueController(EstateHubContext db) : ApiControllerBase
{
    /// <summary>India time, so a payment at 11 pm on the 31st lands in the right month.</summary>
    private static readonly TimeSpan Ist = TimeSpan.FromHours(5.5);

    private static readonly string[] MonthLabels =
        ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    /// <summary>`?year=2026` for the whole year, `&month=9` for one month of it.</summary>
    [HttpGet]
    public async Task<ActionResult<RevenueReportDto>> Report(
        [FromQuery] int? year, [FromQuery] int? month, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow.ToOffset(Ist);
        var y = year ?? now.Year;
        if (y < 2000 || y > 2100)
        {
            return BadRequest(new { error = "Pick a year between 2000 and 2100." });
        }
        if (month is < 1 or > 12)
        {
            return BadRequest(new { error = "Pick a month from 1 to 12." });
        }

        var yearStart = new DateTimeOffset(y, 1, 1, 0, 0, 0, Ist);
        var yearEnd = yearStart.AddYears(1);

        // Every confirmed payment in the year, whatever the channel.
        var paid = await db.SubscriptionPayments.AsNoTracking()
            .Include(p => p.Account)
            .Include(p => p.Plan)
            .Where(p => p.Status == SubscriptionPaymentStatus.Paid
                        && (p.PaidAt ?? p.UpdatedAt) >= yearStart
                        && (p.PaidAt ?? p.UpdatedAt) < yearEnd)
            .ToListAsync(ct);

        var rows = paid
            .Select(p =>
            {
                var at = (p.PaidAt ?? p.UpdatedAt).ToOffset(Ist);
                return new
                {
                    At = at,
                    Dto = new RevenuePaymentDto(
                        p.Id,
                        at,
                        p.AccountId,
                        p.Account?.FullName ?? "Removed account",
                        p.Account?.Email ?? "",
                        (p.Account?.Role ?? AccountRole.User).ToString().ToLowerInvariant(),
                        p.Plan?.Name ?? "Plan",
                        (p.Plan?.Period ?? BillingPeriod.Monthly).ToString().ToLowerInvariant(),
                        p.Amount,
                        p.Channel.ToString().ToLowerInvariant(),
                        p.PaymentRef,
                        // A direct payment switched on automatically is not in
                        // the bank until the statement (or the Super Admin) says so.
                        p.CheckedAt is not null
                        || (p.Channel != SubscriptionPaymentChannel.Upi
                            && p.Channel != SubscriptionPaymentChannel.BankTransfer)),
                    Audience = p.Plan?.Audience.ToString().ToLowerInvariant() ?? "user"
                };
            })
            .ToList();

        var byMonth = Enumerable.Range(1, 12)
            .Select(m =>
            {
                var inMonth = rows.Where(r => r.At.Month == m).ToList();
                return new RevenueMonthDto(
                    m,
                    MonthLabels[m - 1],
                    inMonth.Sum(r => r.Dto.Amount),
                    inMonth.Count,
                    inMonth.Where(r => r.Dto.Role == "owner").Sum(r => r.Dto.Amount),
                    inMonth.Where(r => r.Dto.Role != "owner").Sum(r => r.Dto.Amount));
            })
            .ToList();

        var chosen = month is null ? rows : rows.Where(r => r.At.Month == month).ToList();

        var byPlan = chosen
            .GroupBy(r => new { r.Dto.PlanName, r.Audience, r.Dto.Period })
            .Select(g => new RevenuePlanDto(
                g.Key.PlanName, g.Key.Audience, g.Key.Period, g.Count(), g.Sum(r => r.Dto.Amount)))
            .OrderByDescending(p => p.Amount)
            .ToList();

        // Payments reported but not yet confirmed, in the same period, so the
        // Super Admin can see what is still to check.
        var periodStart = month is null ? yearStart : new DateTimeOffset(y, month.Value, 1, 0, 0, 0, Ist);
        var periodEnd = month is null ? yearEnd : periodStart.AddMonths(1);
        var waiting = await db.SubscriptionPayments.AsNoTracking()
            .Where(p => p.Status == SubscriptionPaymentStatus.Submitted
                        && p.CreatedAt >= periodStart && p.CreatedAt < periodEnd)
            .Select(p => p.Amount)
            .ToListAsync(ct);

        return Ok(new RevenueReportDto(
            y,
            month,
            chosen.Sum(r => r.Dto.Amount),
            chosen.Count,
            chosen.Where(r => r.Dto.Role == "owner").Sum(r => r.Dto.Amount),
            chosen.Where(r => r.Dto.Role != "owner").Sum(r => r.Dto.Amount),
            waiting.Count,
            waiting.Sum(),
            byMonth,
            byPlan,
            chosen.OrderByDescending(r => r.At).Select(r => r.Dto).ToList(),
            chosen.Where(r => r.Dto.InBank).Sum(r => r.Dto.Amount),
            chosen.Count(r => !r.Dto.InBank),
            chosen.Where(r => !r.Dto.InBank).Sum(r => r.Dto.Amount)));
    }

    /// <summary>The last twelve months, oldest first, for the dashboard chart.</summary>
    [HttpGet("last-12-months")]
    public async Task<ActionResult<IEnumerable<RevenueMonthDto>>> LastTwelve(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow.ToOffset(Ist);
        var start = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, Ist).AddMonths(-11);

        var paid = (await db.SubscriptionPayments.AsNoTracking()
                .Include(p => p.Account)
                .Where(p => p.Status == SubscriptionPaymentStatus.Paid && (p.PaidAt ?? p.UpdatedAt) >= start)
                .ToListAsync(ct))
            .Select(p => new
            {
                At = p.PaidAt ?? p.UpdatedAt,
                p.Amount,
                Role = p.Account?.Role ?? AccountRole.User
            })
            .ToList();

        var months = Enumerable.Range(0, 12)
            .Select(i =>
            {
                var m = start.AddMonths(i);
                var inMonth = paid
                    .Where(p =>
                    {
                        var at = p.At.ToOffset(Ist);
                        return at.Year == m.Year && at.Month == m.Month;
                    })
                    .ToList();
                return new RevenueMonthDto(
                    m.Month,
                    $"{MonthLabels[m.Month - 1]} {m.Year % 100:00}",
                    inMonth.Sum(p => p.Amount),
                    inMonth.Count,
                    inMonth.Where(p => p.Role == AccountRole.Owner).Sum(p => p.Amount),
                    inMonth.Where(p => p.Role != AccountRole.Owner).Sum(p => p.Amount));
            })
            .ToList();

        return Ok(months);
    }
}
