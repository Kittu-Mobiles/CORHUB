using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// The five business groups the catalogue is split into (approved 13 Nov 2026),
/// each with its own way of doing business:
///
///   home          Property &amp; Construction   — listings, site visits, rooms by the bed
///   home-services Home Services &amp; Repairs   — book a visit, team, live tracking
///   education     Education &amp; Careers       — the Education module
///   events        Events, Travel &amp; Lifestyle — date bookings, packages, quotes
///   services      Business, Finance &amp; Dealers — enquiries and quotes
///
/// The ids "home", "education" and "services" were kept from the three-group
/// days so that what is tied to them (property and rooms to "home", the
/// Education module to "education") keeps working unchanged.
///
/// <see cref="ApplyAsync"/> moves a database from three groups to five, once:
/// groups, sections, categories, the group copied onto listings and leads,
/// each owner's type, and plans for the two new types.
/// </summary>
public static class FiveGroups
{
    public const string Property = "home";
    public const string HomeServices = "home-services";
    public const string Education = "education";
    public const string Events = "events";
    public const string Business = "services";

    private const string Marker = "catalogue.five-groups";

    public sealed record GroupDef(
        string Id, string Name, string Short, string Blurb, string Icon, string Colour, int Sort);

    public static readonly GroupDef[] Groups =
    [
        new(Property, "Property & Construction", "Property",
            "Buy, sell and rent property, PGs and hostels, builders, architects and interiors.", "home", "green", 0),
        new(HomeServices, "Home Services & Repairs", "Home Services",
            "Cleaning, movers, repairs, painting, pest control, domestic help and care at home.", "wrench", "lavender", 1),
        new(Education, "Education & Careers", "Education",
            "Playschools to colleges, tuitions, coaching, studying abroad and careers.", "book", "amethyst", 2),
        new(Events, "Events, Travel & Lifestyle", "Events & Lifestyle",
            "Weddings and parties, caterers, photographers, venues, beauty, fitness and travel.", "calendar", "magenta", 3),
        new(Business, "Business, Finance & Dealers", "Business",
            "Loans, accountants, lawyers, security, product dealers and rentals.", "briefcase", "rust", 4),
    ];

    /// <summary>Where each category that changes group goes: new group and the section inside it.</summary>
    private static readonly (string Category, string Group, string Section)[] Moves =
    [
        // Home → Home Services & Repairs
        ("packers-movers", HomeServices, "Home Services"),
        ("domestic-help", HomeServices, "Home Services"),
        ("patient-care", HomeServices, "Home Services"),
        ("cleaning", HomeServices, "Home Services"),
        ("pest-control", HomeServices, "Home Services"),
        ("painting", HomeServices, "Home Services"),
        ("appliance-repair", HomeServices, "Repair & Service"),
        ("electronics-repair", HomeServices, "Repair & Service"),
        ("other-repair", HomeServices, "Repair & Service"),
        // Home → Business, Finance & Dealers
        ("appliance-dealers", Business, "Product Dealers"),
        ("product-dealers", Business, "Product Dealers"),
        ("other-dealers", Business, "Product Dealers"),
        ("rental-services", Business, "Product Dealers"),
        // Services → Events, Travel & Lifestyle
        ("catering", Events, "Wedding & Events"),
        ("event-organisers", Events, "Wedding & Events"),
        ("photographers", Events, "Wedding & Events"),
        ("venues", Events, "Wedding & Events"),
        ("beauty", Events, "Personal Services"),
        ("vehicle-rentals", Events, "Personal Services"),
        ("tour-operators", Events, "Personal Services"),
        ("fitness", Events, "Personal Services"),
    ];

    /// <summary>The group's display name, or "every" for no group.</summary>
    public static string NameOf(string? id) =>
        Groups.FirstOrDefault(g => g.Id == id)?.Name ?? "every";

    public static async Task ApplyAsync(EstateHubContext db, CancellationToken ct = default)
    {
        // Names, colours and order are kept in step on every start (cheap, and
        // a colour change here then reaches databases already moved).
        await StyleGroupsAsync(db, ct);

        if (await db.PlatformSettings.AnyAsync(s => s.Key == Marker, ct))
        {
            return;
        }

        // No transaction (the retrying execution strategy does not allow one):
        // every step below can safely run again, and the marker is written
        // last, so a start that fails part-way simply finishes on the next.
        await MoveAsync(db, ct);
    }

    /// <summary>The five groups, with their names, colours and order. Saves only when something differs.</summary>
    private static async Task StyleGroupsAsync(EstateHubContext db, CancellationToken ct)
    {
        var groups = await db.ServiceGroups.ToListAsync(ct);
        foreach (var d in Groups)
        {
            var g = groups.FirstOrDefault(x => x.Id == d.Id);
            if (g is null)
            {
                g = new ServiceGroup { Id = d.Id };
                db.ServiceGroups.Add(g);
            }
            g.Name = d.Name;
            g.Blurb = d.Blurb;
            g.Icon = d.Icon;
            g.Accent = $"var(--{d.Colour})";
            g.Tint = $"var(--{d.Colour}-bg)";
            g.LineColour = $"var(--{d.Colour}-line)";
            g.SortOrder = d.Sort;
        }
        await db.SaveChangesAsync(ct);
    }

    private static async Task MoveAsync(EstateHubContext db, CancellationToken ct)
    {
        // 2. Categories into their new group and section.
        var sections = await db.ServiceSections.ToListAsync(ct);
        var categories = await db.ServiceCategories.ToListAsync(ct);
        var sort = sections.Count == 0 ? 0 : sections.Max(s => s.SortOrder) + 1;
        var moved = 0;

        foreach (var (categoryId, groupId, sectionName) in Moves)
        {
            var category = categories.FirstOrDefault(c => c.Id == categoryId);
            if (category is null)
            {
                continue;
            }

            var section = sections.FirstOrDefault(s => s.GroupId == groupId && s.Name == sectionName);
            if (section is null)
            {
                section = new ServiceSection { GroupId = groupId, Name = sectionName, SortOrder = sort++ };
                db.ServiceSections.Add(section);
                sections.Add(section);
                await db.SaveChangesAsync(ct);
            }

            if (category.GroupId != groupId || category.SectionId != section.Id)
            {
                category.GroupId = groupId;
                category.SectionId = section.Id;
                moved++;
            }
        }
        await db.SaveChangesAsync(ct);

        // Sections left with nothing in them ("Home Services" under Property, and so on).
        var used = await db.ServiceCategories.Select(c => c.SectionId).Distinct().ToListAsync(ct);
        var empty = await db.ServiceSections.Where(s => !used.Contains(s.Id)).ToListAsync(ct);
        db.ServiceSections.RemoveRange(empty);
        await db.SaveChangesAsync(ct);

        // 3. Listings and leads carry a copy of their category's group.
        await db.Database.ExecuteSqlRawAsync(
            """
            UPDATE l SET l.[GroupId] = c.[GroupId]
            FROM [service_listing] l JOIN [service_category] c ON c.[Id] = l.[CategoryId]
            WHERE l.[GroupId] <> c.[GroupId];
            UPDATE l SET l.[GroupId] = c.[GroupId]
            FROM [lead] l JOIN [service_category] c ON c.[Id] = l.[CategoryId]
            WHERE l.[GroupId] IS NULL OR l.[GroupId] <> c.[GroupId];
            """, ct);

        // 4. Each Home or Services owner takes the group most of their chosen
        //    services are now in. A tie keeps the type they had.
        var owners = await db.Businesses
            .Where(b => b.GroupId == Property || b.GroupId == Business)
            .Select(b => new { Business = b, Groups = b.Categories.Select(c => c.Category!.GroupId).ToList() })
            .ToListAsync(ct);

        foreach (var o in owners)
        {
            if (o.Groups.Count == 0)
            {
                continue;
            }
            var counts = o.Groups.GroupBy(g => g).ToDictionary(g => g.Key, g => g.Count());
            var best = counts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First();
            var mine = counts.GetValueOrDefault(o.Business.GroupId!);
            if (best.Key != o.Business.GroupId && best.Value > mine)
            {
                o.Business.GroupId = best.Key;
            }
        }
        await db.SaveChangesAsync(ct);

        // 5. Plans for the two new types, copied from the type their owners
        //    came from so nobody is left with nothing to buy. The Super Admin
        //    can reprice them on the Plans screen.
        await CopyPlansAsync(db, Property, HomeServices, ct);
        await CopyPlansAsync(db, Business, Events, ct);

        // 6. A new group starts as its old group was: stopped if that was stopped.
        await CopySwitchAsync(db, Property, HomeServices, ct);
        await CopySwitchAsync(db, Business, Events, ct);

        db.PlatformSettings.Add(new PlatformSetting { Key = Marker, Value = $"done, {moved} categories moved" });
        await db.SaveChangesAsync(ct);
    }

    private static async Task CopyPlansAsync(EstateHubContext db, string from, string to, CancellationToken ct)
    {
        if (await db.SubscriptionPlans.AnyAsync(p => p.GroupId == to, ct))
        {
            return;
        }

        var source = await db.SubscriptionPlans.AsNoTracking()
            .Include(p => p.Features)
            .Where(p => p.Audience == PlanAudience.Owner && p.GroupId == from)
            .ToListAsync(ct);

        var last = await db.SubscriptionPlans
            .Where(p => p.Audience == PlanAudience.Owner)
            .MaxAsync(p => (int?)p.SortOrder, ct) ?? 0;

        foreach (var p in source)
        {
            var code = $"{p.Code}-{to}";
            if (code.Length > 64)
            {
                code = code[..64];
            }
            db.SubscriptionPlans.Add(new SubscriptionPlan
            {
                Audience = p.Audience,
                GroupId = to,
                Name = p.Name,
                Code = code,
                Tagline = p.Tagline,
                Price = p.Price,
                Period = p.Period,
                WasPrice = p.WasPrice,
                MaxServiceTypes = p.MaxServiceTypes,
                MaxServiceListings = p.MaxServiceListings,
                MaxProperties = p.MaxProperties,
                MaxRooms = p.MaxRooms,
                Highlighted = p.Highlighted,
                Active = p.Active,
                SortOrder = ++last,
                Features = p.Features
                    .OrderBy(f => f.SortOrder)
                    .Select(f => new SubscriptionPlanFeature { Text = f.Text, SortOrder = f.SortOrder })
                    .ToList()
            });
        }
        await db.SaveChangesAsync(ct);
    }

    private static async Task CopySwitchAsync(EstateHubContext db, string from, string to, CancellationToken ct)
    {
        var fromKey = $"group.{from}.enabled";
        var toKey = $"group.{to}.enabled";
        var stopped = await db.PlatformSettings.AnyAsync(s => s.Key == fromKey && s.Value == "false", ct);
        if (stopped && !await db.PlatformSettings.AnyAsync(s => s.Key == toKey, ct))
        {
            db.PlatformSettings.Add(new PlatformSetting { Key = toKey, Value = "false" });
            await db.SaveChangesAsync(ct);
        }
    }
}
