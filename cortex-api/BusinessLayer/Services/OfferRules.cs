using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// What a business offers, and the rules about it.
///
/// An owner's account works in one type — one of the five groups in
/// <see cref="FiveGroups"/> — and
/// inside it offers a handful of services: 4 on the free trial, 6 on a paid
/// plan, any number on Unlimited. A "service" here is one of the catalogue's
/// categories (Packers and Movers, Home Tuitions, Catering Services), ticked
/// when the account is created and changed later from "My services".
///
/// Three things an owner can list are not service listings at all, so each is
/// tied to the category that stands for it: property for sale, property for
/// rent, and rooms let by the bed. Ticking the category is what allows them.
/// </summary>
public static class OfferRules
{
    public const string SaleCategory = "buy-sell";
    public const string RentCategory = "rent";
    public const string RoomsCategory = "other-accommodation";

    /// <summary>The five types, as the catalogue's group ids (see <see cref="FiveGroups"/>).</summary>
    public static readonly string[] Types = FiveGroups.Groups.Select(g => g.Id).ToArray();

    public static string TypeName(string? type) => FiveGroups.NameOf(type);

    public static string CategoryFor(ListingType kind) =>
        kind == ListingType.Sale ? SaleCategory : RentCategory;

    /// <summary>One service a business has said it offers.</summary>
    public sealed record Declared(string CategoryId, string GroupId, string Name);

    public static Task<List<Declared>> DeclaredAsync(
        EstateHubContext db, Guid businessId, CancellationToken ct) =>
        db.BusinessCategories.AsNoTracking()
            .Where(c => c.BusinessId == businessId)
            .Select(c => new Declared(c.CategoryId, c.Category!.GroupId, c.Category.Name))
            .ToListAsync(ct);

    /// <summary>
    /// The type a set of services makes a business. Null when it has chosen
    /// nothing yet. A business from before this rule may hold services of
    /// more than one type; it is taken to be whichever it has most of.
    /// </summary>
    public static string? TypeOf(IEnumerable<Declared> declared) =>
        declared
            .GroupBy(d => d.GroupId)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key)
            .Select(g => g.Key)
            .FirstOrDefault();

    public static async Task<string?> TypeOfAccountAsync(
        EstateHubContext db, Guid accountId, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking()
            .Where(b => b.OwnerId == accountId)
            .Select(b => new { b.Id, b.GroupId })
            .FirstOrDefaultAsync(ct);

        if (business is null)
        {
            return null;
        }

        // What was chosen when the account was made comes first. A business
        // from before that was stored is whatever its services make it.
        return Known(business.GroupId) ?? TypeOf(await DeclaredAsync(db, business.Id, ct));
    }

    /// <summary>The type stored on a business, or null when none was — or it is not one of the three.</summary>
    public static async Task<string?> StoredTypeAsync(
        EstateHubContext db, Guid businessId, CancellationToken ct) =>
        Known(await db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => b.GroupId)
            .FirstOrDefaultAsync(ct));

    /// <summary>A stored type, kept only when it is one of the three.</summary>
    public static string? Known(string? type) =>
        type is not null && Types.Contains(type) ? type : null;

    /// <summary>
    /// A business's type from what is already loaded: the stored type, or else
    /// the group most of its services are in. The same rule as
    /// <see cref="TypeOfAccountAsync"/>, for lists of businesses.
    /// </summary>
    public static string? TypeOf(string? stored, IEnumerable<string> serviceGroups) =>
        Known(stored) ?? serviceGroups
            .GroupBy(g => g)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key)
            .Select(g => g.Key)
            .FirstOrDefault();

    /// <summary>Every owner's type of business, by account id. Owners with none chosen are left out.</summary>
    public static async Task<Dictionary<Guid, string>> OwnerTypesAsync(
        EstateHubContext db, CancellationToken ct)
    {
        var rows = await db.Businesses.AsNoTracking()
            .Select(b => new
            {
                b.OwnerId,
                b.GroupId,
                Groups = b.Categories.Select(c => c.Category!.GroupId).ToList()
            })
            .ToListAsync(ct);

        var types = new Dictionary<Guid, string>();
        foreach (var r in rows)
        {
            var type = TypeOf(r.GroupId, r.Groups);
            if (type is not null)
            {
                types.TryAdd(r.OwnerId, type);
            }
        }
        return types;
    }

    /// <summary>
    /// Why this plan cannot be taken by a business of this type, or null when
    /// it can. A plan with no type is for every owner. A business that has not
    /// chosen its services yet can take any plan.
    /// </summary>
    public static string? PlanProblem(SubscriptionPlan plan, string? type) =>
        plan.GroupId is null || type is null || plan.GroupId == type
            ? null
            : $"That plan is for {TypeName(plan.GroupId)} businesses, and this one is in "
              + $"{TypeName(type)}. Choose a plan for {TypeName(type)}.";

    /// <summary>"home" / "education" / "services", or null for "every owner". Null when it is none of those.</summary>
    public static (bool Ok, string? Type) ParseType(string? raw)
    {
        var clean = (raw ?? "").Trim().ToLowerInvariant();
        if (clean.Length == 0 || clean == "all")
        {
            return (true, null);
        }
        return Types.Contains(clean) ? (true, clean) : (false, null);
    }

    /// <summary>
    /// Businesses that were listing before services had to be chosen have
    /// chosen them in effect: whatever they already list is what they offer.
    /// This writes that down — the category of every listing still on offer,
    /// and the categories standing for property and rooms — so nobody is
    /// locked out of their own listings by a rule that came after them.
    /// Adds only what is missing; run on start-up, it changes nothing twice.
    /// </summary>
    public static async Task BackfillAsync(EstateHubContext db, CancellationToken ct = default)
    {
        var known = (await db.ServiceCategories.AsNoTracking().Select(c => c.Id).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var have = (await db.BusinessCategories.AsNoTracking()
                .Select(c => new { c.BusinessId, c.CategoryId })
                .ToListAsync(ct))
            .Select(c => (c.BusinessId, c.CategoryId))
            .ToHashSet();

        var implied = new HashSet<(Guid BusinessId, string CategoryId)>();

        foreach (var l in await db.ServiceListings.AsNoTracking()
                     .Where(l => l.State != ListingState.Removed)
                     .Select(l => new { l.BusinessId, l.CategoryId })
                     .Distinct()
                     .ToListAsync(ct))
        {
            implied.Add((l.BusinessId, l.CategoryId));
        }

        foreach (var p in await db.Properties.AsNoTracking()
                     .Where(p => p.State != ListingState.Removed)
                     .Select(p => new { p.BusinessId, p.Listing })
                     .Distinct()
                     .ToListAsync(ct))
        {
            implied.Add((p.BusinessId, CategoryFor(p.Listing)));
        }

        foreach (var businessId in await db.RoomListings.AsNoTracking()
                     .Where(r => r.State != ListingState.Removed)
                     .Select(r => r.BusinessId)
                     .Distinct()
                     .ToListAsync(ct))
        {
            implied.Add((businessId, RoomsCategory));
        }

        var missing = implied
            .Where(i => known.Contains(i.CategoryId) && !have.Contains(i))
            .ToList();

        if (missing.Count > 0)
        {
            db.BusinessCategories.AddRange(missing.Select(m => new BusinessCategory
            {
                BusinessId = m.BusinessId,
                CategoryId = m.CategoryId
            }));
            await db.SaveChangesAsync(ct);
        }

        await BackfillTypesAsync(db, ct);
    }

    /// <summary>
    /// A business from before its type was stored is given the type its
    /// services make it — so its owner's screens are kept to that type like
    /// everybody else's. Only businesses with no type yet are touched.
    /// </summary>
    private static async Task BackfillTypesAsync(EstateHubContext db, CancellationToken ct)
    {
        var untyped = await db.Businesses.Where(b => b.GroupId == null).ToListAsync(ct);
        if (untyped.Count == 0)
        {
            return;
        }

        var ids = untyped.Select(b => b.Id).ToList();
        var declared = await db.BusinessCategories.AsNoTracking()
            .Where(c => ids.Contains(c.BusinessId))
            .Select(c => new { c.BusinessId, Declared = new Declared(c.CategoryId, c.Category!.GroupId, c.Category.Name) })
            .ToListAsync(ct);

        var changed = false;
        foreach (var business in untyped)
        {
            var type = Known(TypeOf(declared.Where(d => d.BusinessId == business.Id).Select(d => d.Declared)));
            if (type is not null)
            {
                business.GroupId = type;
                changed = true;
            }
        }

        if (changed)
        {
            await db.SaveChangesAsync(ct);
        }
    }
}
