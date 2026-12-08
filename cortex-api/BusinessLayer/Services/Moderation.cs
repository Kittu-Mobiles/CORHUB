using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// One Super Admin decision, applied the same way to every kind of submission.
///
/// Two things are written, and both matter. The row itself carries the current
/// answer — status, who decided, when, and the reason if it was refused — so a
/// list screen can show where something stands without a second query. The
/// <see cref="ModerationEvent"/> carries the history, so "why is this live?"
/// has an answer even after a later decision overwrites the row.
/// </summary>
public static class Moderation
{
    /// <summary>The three outcomes a reviewer may choose between.</summary>
    public static bool TryParse(string? raw, out ModerationStatus status) =>
        Enum.TryParse(raw, ignoreCase: true, out status);

    /// <summary>
    /// Why this decision cannot be recorded, or null when it can.
    ///
    /// A refusal must say why: the owner is shown the text, and "rejected" with
    /// nothing beside it is the single most useless thing a platform can tell
    /// somebody who has just filled in a long form.
    /// </summary>
    public static string? Problem(ModerationStatus status, string? reason) =>
        status == ModerationStatus.Rejected && string.IsNullOrWhiteSpace(reason)
            ? "Say why it is being rejected. The owner is shown this."
            : null;

    /// <summary>
    /// Stamps the decision onto the row and queues the audit entry. The caller
    /// still owns the transaction — nothing is saved here.
    /// </summary>
    public static void Apply(
        EstateHubContext db,
        IModerated row,
        ModeratedEntity kind,
        Guid id,
        ModerationStatus status,
        string? reason,
        Guid? actorId)
    {
        var trimmed = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        db.ModerationEvents.Add(new ModerationEvent
        {
            Entity = kind,
            EntityId = id,
            FromStatus = row.Status,
            ToStatus = status,
            ActorId = actorId,
            Reason = trimmed
        });

        row.Status = status;
        row.ReviewedAt = DateTimeOffset.UtcNow;
        row.ReviewedBy = actorId;
        // Clearing this on approval matters: an owner who fixed what was wrong
        // should not still be reading last week's complaint.
        row.RejectionReason = status == ModerationStatus.Rejected ? trimmed : null;
        row.UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// The Pending / Approved / Rejected split for one set of rows, in a single
    /// round trip rather than three counts.
    /// </summary>
    public static async Task<ModerationCountsDto> CountAsync<T>(
        IQueryable<T> rows, CancellationToken ct)
        where T : class, IModerated
    {
        var byStatus = await rows
            .GroupBy(r => r.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        int n(ModerationStatus s) => byStatus.FirstOrDefault(x => x.Status == s)?.Count ?? 0;

        return new ModerationCountsDto(
            n(ModerationStatus.Pending),
            n(ModerationStatus.Approved),
            n(ModerationStatus.Rejected),
            byStatus.Sum(x => x.Count));
    }
}
