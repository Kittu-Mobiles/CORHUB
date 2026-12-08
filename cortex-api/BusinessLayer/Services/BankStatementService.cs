using System.Globalization;

using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="IBankStatementService"/>
public class BankStatementService(EstateHubContext db, IDirectPaymentService direct) : IBankStatementService
{
    /// <summary>Payment dates are compared in India time, as the bank prints them.</summary>
    private static readonly TimeSpan Ist = TimeSpan.FromHours(5.5);

    /// <summary>
    /// People pay and then enter the id — the same day or within a few days —
    /// so the money is dated at most this many days before the id was entered.
    /// A line dated earlier than that is an old payment passed off as new.
    /// (A line dated later is fine: a transfer the bank credited late.)
    /// </summary>
    private const int DaysBefore = 3;

    /// <summary>
    /// A payment missing from the statement is only marked not received when
    /// an uploaded statement runs from <see cref="DaysBefore"/> days before it
    /// to this many days after — so money still on its way is not held against
    /// anybody, and a period never uploaded is never judged.
    /// </summary>
    private const int GraceDays = 2;

    /// <summary>The date ranges every statement uploaded so far covers, merged.</summary>
    private const string RangesKey = "bank.statement.ranges";

    /// <summary>
    /// One upload or check at a time. Two at once could both pick the same
    /// waiting payment and switch its plan on twice.
    /// </summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");

    /* --------------------------------- upload -------------------------------- */

    public async Task<Result<BankUploadResultDto>> UploadAsync(
        byte[] file, string fileName, Guid adminId, CancellationToken ct)
    {
        var read = BankStatementParser.Read(file, fileName);
        if (read.Error is { } why)
        {
            return Result<BankUploadResultDto>.Invalid(why);
        }
        if (read.Credits.Count == 0)
        {
            return Result<BankUploadResultDto>.Invalid(
                "No money-received lines were found in this statement. Check it is the account customers pay into.");
        }

        var from = read.Credits.Min(c => c.Date);
        var to = read.Credits.Max(c => c.Date);

        var name = Path.GetFileName(fileName);
        if (name.Length > 200)
        {
            name = name[..200];
        }

        await Gate.WaitAsync(ct);
        try
        {
            // Lines already uploaded from an earlier statement covering the same days.
            var known = (await db.BankStatementLines.AsNoTracking()
                    .Where(l => l.TxnDate >= from && l.TxnDate <= to)
                    .Select(l => l.LineKey)
                    .ToListAsync(ct))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var fresh = read.Credits.Where(c => !known.Contains(c.Key)).ToList();
            foreach (var c in fresh)
            {
                db.BankStatementLines.Add(new BankStatementLine
                {
                    LineKey = c.Key,
                    TxnDate = c.Date,
                    Amount = c.Amount,
                    Refs = c.Refs.Count == 0 ? null : string.Join(' ', c.Refs),
                    Narration = string.IsNullOrWhiteSpace(c.Narration) ? null : c.Narration,
                    FileName = name,
                    UploadedBy = adminId
                });
            }

            await RememberRangeAsync(from, to, adminId, ct);
            await db.SaveChangesAsync(ct);

            var match = await MatchCoreAsync(ct);
            return Result<BankUploadResultDto>.Success(
                new BankUploadResultDto(name, read.Credits.Count, fresh.Count, from, to, match));
        }
        finally
        {
            Gate.Release();
        }
    }

    /* --------------------------------- match --------------------------------- */

    public async Task<BankMatchResultDto> MatchAsync(CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            return await MatchCoreAsync(ct);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<BankMatchResultDto> MatchCoreAsync(CancellationToken ct)
    {
        // Every direct payment not yet settled against the bank: switched on
        // automatically and unchecked, or waiting for the Super Admin.
        var pending = await db.SubscriptionPayments
            .Include(p => p.Account)
            .Include(p => p.Plan)
            .Where(p => (p.Channel == SubscriptionPaymentChannel.Upi || p.Channel == SubscriptionPaymentChannel.BankTransfer)
                        && p.PaymentRef != null
                        && (p.Status == SubscriptionPaymentStatus.Submitted
                            || (p.Status == SubscriptionPaymentStatus.Paid && p.CheckedAt == null)))
            .OrderBy(p => p.CreatedAt)
            .ToListAsync(ct);

        var notes = new List<string>();
        int received = 0, shortPaid = 0, notFound = 0, waiting = 0;

        if (pending.Count > 0)
        {
            var pendingIds = pending.Select(p => p.Id).ToList();
            var earliest = DateOnly.FromDateTime(pending[0].CreatedAt.ToOffset(Ist).DateTime).AddDays(-400);

            // Lines free to use — plus any already tied to one of these payments
            // (a match whose approval did not go through last time).
            var open = await db.BankStatementLines
                .Where(l => l.Refs != null
                            && l.TxnDate >= earliest
                            && (l.MatchedPaymentId == null || pendingIds.Contains(l.MatchedPaymentId.Value)))
                .ToListAsync(ct);

            var byRef = new Dictionary<string, List<BankStatementLine>>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in open)
            {
                foreach (var r in line.Refs!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!byRef.TryGetValue(r, out var list))
                    {
                        byRef[r] = list = [];
                    }
                    list.Add(line);
                }
            }

            var ranges = await RangesAsync(ct);
            var missing = new List<(SubscriptionPayment Payment, DateOnly Day)>();

            foreach (var p in pending)
            {
                var day = DateOnly.FromDateTime(p.CreatedAt.ToOffset(Ist).DateTime);
                var who = p.Account?.FullName ?? "Removed account";
                var plan = p.Plan?.Name ?? "the plan";
                byRef.TryGetValue(p.PaymentRef!, out var lines);

                bool Free(BankStatementLine l) => l.MatchedPaymentId == null || l.MatchedPaymentId == p.Id;

                var line = lines?
                    .Where(l => Free(l) && l.TxnDate >= day.AddDays(-DaysBefore))
                    .OrderBy(l => l.TxnDate)
                    .FirstOrDefault();

                if (line is null)
                {
                    var old = lines?.FirstOrDefault(l => Free(l) && l.TxnDate < day.AddDays(-DaysBefore));
                    if (old is null)
                    {
                        missing.Add((p, day));
                        continue;
                    }

                    // The id is real but the money arrived long before it was
                    // entered: an old payment passed off as a new one.
                    old.MatchedPaymentId = p.Id;
                    await db.SaveChangesAsync(ct);

                    var oldWhy = $"Transaction ID {p.PaymentRef} is a payment from {D(old.TxnDate)}, "
                                 + $"not a new payment for {plan}.";
                    if ((await direct.RejectAsync(p.Id, oldWhy, ct)).Ok)
                    {
                        notFound++;
                        notes.Add($"✗ {who} — {plan}: old transaction ({D(old.TxnDate)}). Plan switched off.");
                    }
                    continue;
                }

                line.MatchedPaymentId = p.Id;
                await db.SaveChangesAsync(ct);

                if (line.Amount >= p.Amount)
                {
                    p.FailureReason = null;
                    var ok = await direct.ApproveAsync(p.Id, ct);
                    if (ok.Ok)
                    {
                        received++;
                        notes.Add($"✓ {who} — {Rs(line.Amount)} received for {plan}.");
                    }
                    else
                    {
                        // The line stays tied to this payment, so the next check finds it again.
                        waiting++;
                        notes.Add($"! {who} — {Rs(line.Amount)} received for {plan}, but: {ok.Error}");
                    }
                }
                else
                {
                    var shortWhy = $"Only {Rs(line.Amount)} was received for {plan}, which costs {Rs(p.Amount)}. "
                                   + "Pay the full amount as a new payment and enter its transaction ID.";
                    if ((await direct.RejectAsync(p.Id, shortWhy, ct)).Ok)
                    {
                        shortPaid++;
                        notes.Add($"✗ {who} — only {Rs(line.Amount)} received for {plan} ({Rs(p.Amount)}). Plan switched off.");
                    }
                }
            }

            foreach (var (p, day) in missing)
            {
                var who = p.Account?.FullName ?? "Removed account";
                var plan = p.Plan?.Name ?? "the plan";
                var from = day.AddDays(-DaysBefore);
                var until = day.AddDays(GraceDays);

                // Judged only when one uploaded statement spans the whole window.
                var covering = ranges
                    .Where(r => r.From <= from && r.To >= until)
                    .Select(r => ((DateOnly From, DateOnly To)?)r)
                    .FirstOrDefault();
                if (covering is { } span)
                {
                    var why = $"No payment with transaction ID {p.PaymentRef} has reached our account "
                              + $"(bank statement checked from {D(span.From)} to {D(span.To)}).";
                    if ((await direct.RejectAsync(p.Id, why, ct)).Ok)
                    {
                        notFound++;
                        notes.Add($"✗ {who} — {plan}: ID {p.PaymentRef} not in the bank. Plan switched off.");
                    }
                    continue;
                }

                var latest = ranges.Count == 0 ? (DateOnly?)null : ranges.Max(r => r.To);
                p.FailureReason = latest is { } upTo
                    ? $"Not in the bank statement yet (uploaded statements reach {D(upTo)})."
                    : null;
                waiting++;
            }

            await db.SaveChangesAsync(ct);
        }

        await LinkConfirmedAsync(ct);

        var unclaimed = await UnclaimedLinesAsync(includeIgnored: false, ct);
        return new BankMatchResultDto(received, shortPaid, notFound, waiting, unclaimed.Count, notes.Take(200).ToList());
    }

    /// <summary>
    /// Payments the Super Admin already confirmed by hand still own their
    /// money: tie those bank lines to them, so they are not listed as
    /// "paid, not claimed".
    /// </summary>
    private async Task LinkConfirmedAsync(CancellationToken ct)
    {
        var since = DateTimeOffset.UtcNow.AddDays(-400);
        var confirmed = await db.SubscriptionPayments.AsNoTracking()
            .Where(p => (p.Channel == SubscriptionPaymentChannel.Upi || p.Channel == SubscriptionPaymentChannel.BankTransfer)
                        && p.Status == SubscriptionPaymentStatus.Paid
                        && p.CheckedAt != null
                        && p.PaymentRef != null
                        && p.CreatedAt >= since)
            .Select(p => new { p.Id, p.PaymentRef })
            .ToListAsync(ct);
        if (confirmed.Count == 0)
        {
            return;
        }

        var linked = (await db.BankStatementLines.AsNoTracking()
                .Where(l => l.MatchedPaymentId != null)
                .Select(l => l.MatchedPaymentId!.Value)
                .ToListAsync(ct))
            .ToHashSet();

        var unlinked = confirmed.Where(p => !linked.Contains(p.Id)).ToList();
        if (unlinked.Count == 0)
        {
            return;
        }

        var free = await db.BankStatementLines
            .Where(l => l.MatchedPaymentId == null && l.Refs != null)
            .ToListAsync(ct);

        var changed = false;
        foreach (var p in unlinked)
        {
            var line = free.FirstOrDefault(l => l.MatchedPaymentId == null
                                                && l.Refs!.Split(' ').Contains(p.PaymentRef!, StringComparer.OrdinalIgnoreCase));
            if (line is not null)
            {
                line.MatchedPaymentId = p.Id;
                changed = true;
            }
        }
        if (changed)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    /* ------------------------------- reading ------------------------------- */

    public async Task<BankSummaryDto> SummaryAsync(CancellationToken ct)
    {
        var lastUpload = await db.BankStatementLines.MaxAsync(l => (DateTimeOffset?)l.UploadedAt, ct);
        var ranges = await RangesAsync(ct);
        DateOnly? coveredTo = ranges.Count == 0 ? null : ranges.Max(r => r.To);

        var toCheck = await db.SubscriptionPayments.AsNoTracking()
            .Where(p => (p.Channel == SubscriptionPaymentChannel.Upi || p.Channel == SubscriptionPaymentChannel.BankTransfer)
                        && p.Status == SubscriptionPaymentStatus.Paid
                        && p.CheckedAt == null)
            .Select(p => p.Amount)
            .ToListAsync(ct);

        var waiting = await db.SubscriptionPayments.AsNoTracking()
            .CountAsync(p => p.Status == SubscriptionPaymentStatus.Submitted, ct);

        var unclaimed = await UnclaimedLinesAsync(includeIgnored: false, ct);

        return new BankSummaryDto(
            lastUpload,
            coveredTo,
            toCheck.Count,
            toCheck.Sum(),
            waiting,
            unclaimed.Count,
            unclaimed.Sum(l => l.Amount));
    }

    public async Task<IReadOnlyList<BankLineDto>> UnclaimedAsync(CancellationToken ct) =>
        (await UnclaimedLinesAsync(includeIgnored: true, ct))
            .OrderBy(l => l.Ignored)
            .ThenByDescending(l => l.TxnDate)
            .Take(300)
            .Select(l => new BankLineDto(l.Id, l.TxnDate, l.Amount, l.Refs, l.Narration, l.Ignored))
            .ToList();

    public async Task<Result<bool>> IgnoreAsync(Guid lineId, bool ignored, CancellationToken ct)
    {
        var line = await db.BankStatementLines.FirstOrDefaultAsync(l => l.Id == lineId, ct);
        if (line is null)
        {
            return Result<bool>.NotFound("That bank line no longer exists.");
        }
        line.Ignored = ignored;
        await db.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }

    /// <summary>
    /// Money in the bank that no payment has claimed, of exactly some plan's
    /// price — the rest of a statement (salary, refunds, transfers between own
    /// accounts) is not CorHub's business and is left out.
    /// </summary>
    private async Task<List<BankStatementLine>> UnclaimedLinesAsync(bool includeIgnored, CancellationToken ct)
    {
        var prices = await db.SubscriptionPlans.AsNoTracking()
            .Where(p => p.Price > 0)
            .Select(p => p.Price)
            .Distinct()
            .ToListAsync(ct);

        if (prices.Count == 0)
        {
            return [];
        }

        return await db.BankStatementLines.AsNoTracking()
            .Where(l => l.MatchedPaymentId == null
                        && (includeIgnored || !l.Ignored)
                        && prices.Contains(l.Amount))
            .ToListAsync(ct);
    }

    /* ------------------------ statement date ranges ------------------------ */

    /// <summary>The periods uploaded statements cover, as "from:to;from:to" in one setting.</summary>
    private async Task<List<(DateOnly From, DateOnly To)>> RangesAsync(CancellationToken ct)
    {
        var raw = await db.PlatformSettings.AsNoTracking()
            .Where(s => s.Key == RangesKey)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);
        return ParseRanges(raw);
    }

    private async Task RememberRangeAsync(DateOnly from, DateOnly to, Guid adminId, CancellationToken ct)
    {
        var row = await db.PlatformSettings.FirstOrDefaultAsync(s => s.Key == RangesKey, ct);
        var ranges = ParseRanges(row?.Value);
        ranges.Add((from, to));

        // Merge overlapping or touching periods, newest kept if it gets long.
        var merged = new List<(DateOnly From, DateOnly To)>();
        foreach (var r in ranges.OrderBy(r => r.From))
        {
            if (merged.Count > 0 && r.From <= merged[^1].To.AddDays(1))
            {
                var last = merged[^1];
                merged[^1] = (last.From, r.To > last.To ? r.To : last.To);
            }
            else
            {
                merged.Add(r);
            }
        }
        var value = string.Join(';', merged.TakeLast(16).Select(r => $"{r.From:yyyy-MM-dd}:{r.To:yyyy-MM-dd}"));

        if (row is null)
        {
            db.PlatformSettings.Add(new PlatformSetting { Key = RangesKey, Value = value, UpdatedBy = adminId });
        }
        else
        {
            row.Value = value;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = adminId;
        }
    }

    private static List<(DateOnly From, DateOnly To)> ParseRanges(string? raw)
    {
        var list = new List<(DateOnly From, DateOnly To)>();
        foreach (var part in (raw ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var bits = part.Split(':');
            if (bits.Length == 2
                && DateOnly.TryParseExact(bits[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
                && DateOnly.TryParseExact(bits[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
            {
                list.Add((f, t));
            }
        }
        return list;
    }

    /* -------------------------------- wording ------------------------------- */

    private static string D(DateOnly d) => d.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);

    private static string Rs(decimal amount) => "₹" + amount.ToString("#,##0.##", India);
}
