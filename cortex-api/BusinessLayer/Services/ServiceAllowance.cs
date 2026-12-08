using System.Text.RegularExpressions;

using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Enums;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// How many services an owner may offer at once.
///
/// <see cref="Standard"/> (4) on the free trial straight after signing up
/// (and on a free plan); <see cref="Pro"/> (6) — two more — on any paid plan:
/// Monthly, Quarterly, Pro. Any services, from any group: Home, Education or
/// Services — the owner chooses which, but never all of them.
///
/// It is one total, of the services the owner has chosen — catalogue
/// categories, all from the one type their business works in. Property for
/// sale, property for rent and rooms each have a category that stands for
/// them. The rules are in <c>OfferRules</c>.
///
/// A plan with "unlimited" in its name or code (the ₹1,399 yearly plan) has no
/// cap at all: every Home service, room sharing, properties — as many as the
/// owner likes.
/// </summary>
public static partial class ServiceAllowance
{
    public const int Standard = 4;
    public const int Pro = 6;

    [GeneratedRegex(@"\bpro", RegexOptions.IgnoreCase)]
    private static partial Regex ProWord();

    [GeneratedRegex(@"unlimited", RegexOptions.IgnoreCase)]
    private static partial Regex UnlimitedWord();

    public static bool IsPro(SubscriptionPlan? plan) =>
        plan is not null && ProWord().IsMatch($"{plan.Name} {plan.Code}");

    public static bool IsUnlimited(SubscriptionPlan? plan) =>
        plan is not null && UnlimitedWord().IsMatch($"{plan.Name} {plan.Code}");

    /// <summary>
    /// The number of services an owner on this plan (or on no plan yet) may
    /// offer. Null means no limit.
    /// </summary>
    public static int? For(SubscriptionPlan? plan) =>
        IsUnlimited(plan) ? null : plan is { Price: > 0 } ? Pro : Standard;

    /// <summary>
    /// What a plan row should store. Owner plans follow the rule above; user
    /// plans do not sell listings, so whatever was entered is kept.
    /// </summary>
    public static int? Stored(SubscriptionPlan plan, int? entered) =>
        plan.Audience == PlanAudience.Owner ? For(plan) : entered;
}
