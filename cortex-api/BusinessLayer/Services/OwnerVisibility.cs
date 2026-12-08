using EstateHub.DataAccess.Context;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Whose listings users may see.
///
/// An owner's services, rooms and properties are shown only while the owner
/// is on their free trial or on a paid plan that has not run out. When it
/// runs out they drop off the site — nothing is deleted, the owner still sees
/// and edits them — and they come straight back the moment the owner pays.
/// Listings the Super Admin posted are always shown.
/// </summary>
public static class OwnerVisibility
{
    /// <summary>The businesses whose listings are on the site right now.</summary>
    public static IQueryable<Guid> LiveBusinessIds(EstateHubContext db)
    {
        var now = DateTimeOffset.UtcNow;
        return from b in db.Businesses
               join a in db.Accounts on b.OwnerId equals a.Id
               where a.Role == AccountRole.SuperAdmin
                     || db.Subscriptions.Any(s =>
                         s.AccountId == a.Id
                         && ((s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt > now)
                             || ((s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled)
                                 && (s.EndsAt == null || s.EndsAt > now))))
               select b.Id;
    }

    /// <summary>Whether one business's listings are on the site right now.</summary>
    public static Task<bool> IsLiveAsync(EstateHubContext db, Guid businessId, CancellationToken ct) =>
        LiveBusinessIds(db).AnyAsync(id => id == businessId, ct);
}
