using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Business rules put into the database once, on API start-up, so a fresh or
/// existing CorHub database picks them up without anyone running SQL by hand.
/// Each step checks first, so running it again changes nothing — and anything
/// the Super Admin changes afterwards is left alone.
/// </summary>
public static class PlatformDefaults
{
    /// <summary>The ₹1,399 yearly owner plan with no limits.</summary>
    public const string UnlimitedPlanCode = "owner-unlimited-yearly";

    /// <summary>Marks that the 3-day trial rule has been written, so it is written only once.</summary>
    private const string TrialMarker = "defaults.trial-3-days";

    public static async Task ApplyAsync(EstateHubContext db, CancellationToken ct = default)
    {
        await ThreeDayTrialsAsync(db, ct);
        await UnlimitedPlanAsync(db, ct);
        // Saved between steps so each new plan's position is worked out from
        // the ones already added.
        await db.SaveChangesAsync(ct);
        await QuarterlyPlansAsync(db, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// New owners and new users both get 3 free days. Written once; after that
    /// the Super Admin can change it on the Subscriptions screen as before.
    /// </summary>
    private static async Task ThreeDayTrialsAsync(EstateHubContext db, CancellationToken ct)
    {
        if (await db.PlatformSettings.AnyAsync(s => s.Key == TrialMarker, ct))
        {
            return;
        }

        await SetAsync(db, "trial.owner.days", "3", ct);
        await SetAsync(db, "trial.user.days", "3", ct);
        await SetAsync(db, "trial.owner.enabled", "true", ct);
        await SetAsync(db, "trial.user.enabled", "true", ct);

        db.PlatformSettings.Add(new PlatformSetting { Key = TrialMarker, Value = "done" });
    }

    /// <summary>
    /// ₹1,399 a year: unlimited Home services, room sharing and properties for
    /// an owner. Added once if it is not there; the Super Admin can edit its
    /// wording or price on the Plans screen afterwards.
    /// </summary>
    private static async Task UnlimitedPlanAsync(EstateHubContext db, CancellationToken ct)
    {
        if (await db.SubscriptionPlans.AnyAsync(p => p.Code == UnlimitedPlanCode, ct))
        {
            return;
        }

        var last = await db.SubscriptionPlans
            .Where(p => p.Audience == PlanAudience.Owner)
            .MaxAsync(p => (int?)p.SortOrder, ct) ?? 0;

        var features = new[]
        {
            "Unlimited Home services",
            "Unlimited room sharing — PGs, hostels, shared rooms",
            "Unlimited property listings",
            "Services from every group",
            "One payment for the whole year"
        };

        db.SubscriptionPlans.Add(new SubscriptionPlan
        {
            Audience = PlanAudience.Owner,
            Name = "Unlimited Yearly",
            Code = UnlimitedPlanCode,
            Tagline = "Everything, with no limits, for a whole year.",
            Price = 1399m,
            Period = BillingPeriod.Yearly,
            MaxServiceTypes = 4,
            MaxServiceListings = null,
            MaxProperties = null,
            MaxRooms = null,
            Highlighted = false,
            Active = true,
            SortOrder = last + 1,
            Features = features
                .Select((text, i) => new SubscriptionPlanFeature { Text = text, SortOrder = i })
                .ToList()
        });
    }

    public const string OwnerQuarterlyCode = "owner-quarterly";
    public const string UserQuarterlyCode = "user-quarterly";

    /// <summary>
    /// Three-month plans: ₹499 for owners, ₹399 for users. Added once each if
    /// missing; the Super Admin can change them on the Plans screen afterwards.
    /// </summary>
    private static async Task QuarterlyPlansAsync(EstateHubContext db, CancellationToken ct)
    {
        await AddPlanAsync(db, OwnerQuarterlyCode, PlanAudience.Owner, "Quarterly Plan", 499m,
            "Three months, one payment.",
            new[]
            {
                "Any 4 services, from any group",
                "Room sharing and property listings",
                "Room bookings with advance paid to you",
                "Valid for 3 months"
            },
            maxServiceListings: 4, ct);
        await db.SaveChangesAsync(ct);

        await AddPlanAsync(db, UserQuarterlyCode, PlanAudience.User, "Quarterly Plan", 399m,
            "Three months of full access.",
            new[]
            {
                "Message owners and get their numbers",
                "Send enquiries and get quotes",
                "Book PG, hostel and shared rooms",
                "Valid for 3 months"
            },
            maxServiceListings: null, ct);
    }

    private static async Task AddPlanAsync(
        EstateHubContext db,
        string code,
        PlanAudience audience,
        string name,
        decimal price,
        string tagline,
        string[] features,
        int? maxServiceListings,
        CancellationToken ct)
    {
        if (await db.SubscriptionPlans.AnyAsync(p => p.Code == code, ct))
        {
            return;
        }

        var last = await db.SubscriptionPlans
            .Where(p => p.Audience == audience)
            .MaxAsync(p => (int?)p.SortOrder, ct) ?? 0;

        db.SubscriptionPlans.Add(new SubscriptionPlan
        {
            Audience = audience,
            Name = name,
            Code = code,
            Tagline = tagline,
            Price = price,
            Period = BillingPeriod.Quarterly,
            MaxServiceTypes = audience == PlanAudience.Owner ? 4 : 0,
            MaxServiceListings = maxServiceListings,
            MaxProperties = null,
            MaxRooms = null,
            Highlighted = false,
            Active = true,
            SortOrder = last + 1,
            Features = features
                .Select((text, i) => new SubscriptionPlanFeature { Text = text, SortOrder = i })
                .ToList()
        });
    }

    private static async Task SetAsync(EstateHubContext db, string key, string value, CancellationToken ct)
    {
        var row = await db.PlatformSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (row is null)
        {
            db.PlatformSettings.Add(new PlatformSetting { Key = key, Value = value });
        }
        else
        {
            row.Value = value;
            row.UpdatedAt = DateTimeOffset.UtcNow;
        }
    }
}
