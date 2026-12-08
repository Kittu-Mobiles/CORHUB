using System.Text.Json;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Enums;
using EstateHub.Utility.Security;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.DataAccess.Seed;

/// <summary>
/// Reference data plus the three demo accounts.
///
/// The catalogue is not typed out here — it is generated from the Angular
/// <c>services-catalog.ts</c> into <c>Data/seed/catalogue.json</c>, so the
/// front end and the database cannot drift apart. Regenerate that file
/// whenever the catalogue changes.
/// </summary>
public static class Seed
{
    private sealed record CatalogueFile(
        List<GroupSeed> Groups,
        List<SectionSeed> Sections,
        List<CategorySeed> Categories);

    private sealed record GroupSeed(
        string Id, string Name, string? Blurb, string? Icon,
        string? Accent, string? Tint, string? Line, int Sort);

    private sealed record SectionSeed(string Group, string Name, int Sort);

    private sealed record CategorySeed(
        string Id, string Group, string Section, string Name, string? Tagline,
        string? Icon, bool Featured, string? TileLabel, string? Route, int Sort,
        List<string> Services);

    /// <summary>
    /// Applies pending migrations. Schema changes on a shared server should be
    /// a deliberate act, so callers opt in — see Database:MigrateOnStart.
    /// </summary>
    public static Task MigrateAsync(EstateHubContext db, CancellationToken ct = default) =>
        db.Database.MigrateAsync(ct);

    /// <summary>
    /// Inserts reference data and the demo accounts. Every step checks whether
    /// its table is already populated, so this is idempotent: it adds what is
    /// missing and touches nothing that exists.
    /// </summary>
    public static async Task RunAsync(EstateHubContext db, CancellationToken ct = default)
    {
        await SeedCitiesAsync(db, ct);
        await SeedLocationsAsync(db, ct);
        await SeedCatalogueAsync(db, ct);
        await TopUpCatalogueAsync(db, ct);
        await SeedAccountsAsync(db, ct);
        await SeedDemoBusinessAsync(db, ct);
        await NormaliseListingStatesAsync(db, ct);
    }

    /// <summary>
    /// Rows written before listing states existed carry a blank State, which
    /// matches none of the enum names. An approved listing like that is live in
    /// the database and invisible to every user, with nothing on screen to say
    /// why. Anything unrecognised is treated as on the market.
    ///
    /// One UPDATE that matches nothing on a healthy database.
    /// </summary>
    private static async Task NormaliseListingStatesAsync(EstateHubContext db, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE service_listing SET State = 'Live' " +
            "WHERE State IS NULL OR State NOT IN ('Live','Sold','Rented','Removed');", ct);

        await db.Database.ExecuteSqlRawAsync(
            "UPDATE property SET State = 'Live' " +
            "WHERE State IS NULL OR State NOT IN ('Live','Sold','Rented','Removed');", ct);
    }

    /* ------------------------------- cities -------------------------------- */

    /// <summary>
    /// The country and its states, and the state each city belongs to.
    ///
    /// Runs whether or not the cities are already there: a database seeded
    /// before locations had three levels has cities carrying a state *name*
    /// and no state row, and this is what joins the two up.
    /// </summary>
    private static async Task SeedLocationsAsync(EstateHubContext db, CancellationToken ct)
    {
        if (!await db.Countries.AnyAsync(ct))
        {
            db.Countries.Add(new Country
            {
                Id = "india",
                Name = "India",
                Code = "IN",
                Currency = "INR",
                SortOrder = 0
            });
            await db.SaveChangesAsync(ct);
        }

        // Named after the states the seeded cities actually sit in, so nothing
        // is left pointing at a state that does not exist.
        (string id, string name)[] states =
        [
            ("telangana", "Telangana"),
            ("karnataka", "Karnataka"),
            ("tamil-nadu", "Tamil Nadu"),
            ("maharashtra", "Maharashtra"),
            ("delhi", "Delhi"),
            ("west-bengal", "West Bengal"),
            ("gujarat", "Gujarat"),
            ("kerala", "Kerala"),
            ("rajasthan", "Rajasthan"),
            ("uttar-pradesh", "Uttar Pradesh")
        ];

        var existing = await db.States.Select(s => s.Id).ToListAsync(ct);
        var order = 0;

        foreach (var (id, name) in states)
        {
            if (!existing.Contains(id))
            {
                db.States.Add(new State { Id = id, CountryId = "india", Name = name, SortOrder = order });
            }
            order++;
        }

        await db.SaveChangesAsync(ct);

        // Join any city that has a state name but no state row. Matched on the
        // name, which is the only link a pre-hierarchy database has.
        var loose = await db.Cities.Where(c => c.StateId == null).ToListAsync(ct);
        if (loose.Count > 0)
        {
            var byName = await db.States.ToDictionaryAsync(s => s.Name, s => s.Id, ct);
            foreach (var city in loose)
            {
                if (byName.TryGetValue(city.State, out var stateId))
                {
                    city.StateId = stateId;
                }
            }
            await db.SaveChangesAsync(ct);
        }
    }

    private static async Task SeedCitiesAsync(EstateHubContext db, CancellationToken ct)
    {
        if (await db.Cities.AnyAsync(ct))
        {
            return;
        }

        (string id, string name, string state, string landmark)[] rows =
        [
            ("hyderabad", "Hyderabad", "Telangana", "arch"),
            ("bangalore", "Bangalore", "Karnataka", "dome"),
            ("chennai", "Chennai", "Tamil Nadu", "tower"),
            ("mumbai", "Mumbai", "Maharashtra", "gateway"),
            ("delhi", "Delhi NCR", "Delhi", "arch"),
            ("pune", "Pune", "Maharashtra", "fort"),
            ("kolkata", "Kolkata", "West Bengal", "dome"),
            ("ahmedabad", "Ahmedabad", "Gujarat", "temple"),
            ("coimbatore", "Coimbatore", "Tamil Nadu", "temple"),
            ("kochi", "Kochi", "Kerala", "tower"),
            ("jaipur", "Jaipur", "Rajasthan", "fort"),
            ("lucknow", "Lucknow", "Uttar Pradesh", "dome")
        ];

        var order = 0;
        foreach (var (id, name, state, landmark) in rows)
        {
            db.Cities.Add(new City
            {
                Id = id,
                Name = name,
                State = state,
                Landmark = landmark,
                SortOrder = order++
            });
        }
        await db.SaveChangesAsync(ct);
    }

    /* ------------------------------ catalogue ------------------------------ */

    private static async Task SeedCatalogueAsync(
        EstateHubContext db, CancellationToken ct)
    {
        if (await db.ServiceCategories.AnyAsync(ct))
        {
            return;
        }

        // Sits beside the compiled assembly, copied there by the csproj.
        var path = Path.Combine(AppContext.BaseDirectory, "Seed", "catalogue.json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                "catalogue.json is missing. Regenerate it from services-catalog.ts.", path);
        }

        var json = await File.ReadAllTextAsync(path, ct);
        var file = JsonSerializer.Deserialize<CatalogueFile>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? throw new InvalidOperationException("catalogue.json could not be read.");

        foreach (var g in file.Groups)
        {
            db.ServiceGroups.Add(new ServiceGroup
            {
                Id = g.Id,
                Name = g.Name,
                Blurb = g.Blurb,
                Icon = g.Icon,
                Accent = g.Accent,
                Tint = g.Tint,
                LineColour = g.Line,
                SortOrder = g.Sort
            });
        }
        await db.SaveChangesAsync(ct);

        var sections = new Dictionary<string, ServiceSection>();
        foreach (var s in file.Sections)
        {
            var section = new ServiceSection { GroupId = s.Group, Name = s.Name, SortOrder = s.Sort };
            db.ServiceSections.Add(section);
            sections[s.Group + "::" + s.Name] = section;
        }
        await db.SaveChangesAsync(ct);

        foreach (var c in file.Categories)
        {
            var section = sections[c.Group + "::" + c.Section];
            var category = new ServiceCategory
            {
                Id = c.Id,
                GroupId = c.Group,
                SectionId = section.Id,
                Name = c.Name,
                Tagline = c.Tagline,
                Icon = c.Icon,
                IsFeatured = c.Featured,
                TileLabel = c.TileLabel,
                Route = c.Route,
                SortOrder = c.Sort
            };
            db.ServiceCategories.Add(category);

            var order = 0;
            foreach (var name in c.Services)
            {
                db.CatalogueServices.Add(new CatalogueService
                {
                    CategoryId = c.Id,
                    Name = name,
                    SortOrder = order++
                });
            }
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Adds whatever the catalogue file has that the database does not: new
    /// sections, new categories, and the services of those new categories.
    ///
    /// <see cref="SeedCatalogueAsync"/> only fills an empty database, so a
    /// category added to the file later would never reach a database that is
    /// already running. This brings it in. Nothing that exists is changed or
    /// removed, and once everything is there it reads two lists and stops.
    /// </summary>
    private static async Task TopUpCatalogueAsync(EstateHubContext db, CancellationToken ct)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Seed", "catalogue.json");
        if (!File.Exists(path))
        {
            return;
        }

        var file = JsonSerializer.Deserialize<CatalogueFile>(
            await File.ReadAllTextAsync(path, ct),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (file is null)
        {
            return;
        }

        var have = (await db.ServiceCategories.AsNoTracking().Select(c => c.Id).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var groups = (await db.ServiceGroups.AsNoTracking().Select(g => g.Id).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missing = file.Categories
            .Where(c => !have.Contains(c.Id) && groups.Contains(c.Group))
            .ToList();
        if (missing.Count == 0)
        {
            return;
        }

        var sections = new Dictionary<string, ServiceSection>();
        foreach (var s in await db.ServiceSections.ToListAsync(ct))
        {
            sections.TryAdd(s.GroupId + "::" + s.Name, s);
        }

        foreach (var c in missing)
        {
            var key = c.Group + "::" + c.Section;
            if (!sections.TryGetValue(key, out var section))
            {
                section = new ServiceSection
                {
                    GroupId = c.Group,
                    Name = c.Section,
                    SortOrder = file.Sections
                        .FirstOrDefault(s => s.Group == c.Group && s.Name == c.Section)?.Sort ?? 100
                };
                db.ServiceSections.Add(section);
                // Saved now: the category below needs the section's id.
                await db.SaveChangesAsync(ct);
                sections[key] = section;
            }

            db.ServiceCategories.Add(new ServiceCategory
            {
                Id = c.Id,
                GroupId = c.Group,
                SectionId = section.Id,
                Name = c.Name,
                Tagline = c.Tagline,
                Icon = c.Icon,
                IsFeatured = c.Featured,
                TileLabel = c.TileLabel,
                Route = c.Route,
                SortOrder = c.Sort
            });

            var order = 0;
            foreach (var name in c.Services)
            {
                db.CatalogueServices.Add(new CatalogueService
                {
                    CategoryId = c.Id,
                    Name = name,
                    SortOrder = order++
                });
            }
        }

        await db.SaveChangesAsync(ct);
    }

    /* ------------------------------- accounts ------------------------------ */

    private static async Task SeedAccountsAsync(EstateHubContext db, CancellationToken ct)
    {
        if (await db.Accounts.AnyAsync(ct))
        {
            return;
        }

        // Demo credentials, matching the prototype's sign-in screen. Passwords
        // are hashed here even though they are published — the point is that
        // the column never holds plaintext.
        (string email, string password, string name, AccountRole role, string phone, string initials, string colour)[] rows =
        [
            ("superadmin@estate.com", "Super@123", "Arjun Reddy", AccountRole.SuperAdmin, "+91 98490 11001", "AR", "#23211d"),
            ("owner@estate.com", "Owner@123", "Ramesh Varma", AccountRole.Owner, "+91 98490 22002", "RV", "#2c62b6"),
            ("user@estate.com", "User@123", "Sneha Iyer", AccountRole.User, "+91 98490 33003", "SI", "#2f7a55")
        ];

        foreach (var (email, password, name, role, phone, initials, colour) in rows)
        {
            db.Accounts.Add(new Account
            {
                Email = email,
                PasswordHash = PasswordHasher.Hash(password),
                FullName = name,
                Role = role,
                Phone = phone,
                Initials = initials,
                Colour = colour
            });
        }
        await db.SaveChangesAsync(ct);
    }

    /* --------------------------- the demo business ------------------------- */

    private static async Task SeedDemoBusinessAsync(EstateHubContext db, CancellationToken ct)
    {
        if (await db.Businesses.AnyAsync(ct))
        {
            return;
        }

        var owner = await db.Accounts.FirstAsync(a => a.Role == AccountRole.Owner, ct);

        var business = new Business
        {
            OwnerId = owner.Id,
            TradeName = "Varma Estates & Home Care",
            Tagline = "Property, packing and deep cleaning across Hyderabad since 2011.",
            About =
                "We started as a two-man plot brokerage in Kompally and now run three teams — " +
                "property, shifting and cleaning. Everything is handled by our own staff, not " +
                "subcontracted, so the person who quotes you is the person who turns up.",
            TradingSince = 2011,
            Phone = owner.Phone,
            Email = owner.Email,
            Whatsapp = owner.Phone,
            Address = "Plot 14, Sai Nagar, Kompally, Hyderabad 500014",
            Colour = "#2c62b6",
            Initials = "VE",
            IsVerified = true,
            VerifiedAt = DateTimeOffset.UtcNow
        };
        db.Businesses.Add(business);

        business.Cities.Add(new BusinessCity { Business = business, CityId = "hyderabad" });

        foreach (var name in new[] { "Kompally", "Kukatpally", "Gachibowli", "Madhapur", "Miyapur" })
        {
            business.Localities.Add(new BusinessLocality
            {
                Business = business,
                CityId = "hyderabad",
                Name = name
            });
        }

        foreach (var day in Enum.GetValues<Weekday>())
        {
            business.Hours.Add(new BusinessHours
            {
                Business = business,
                Day = day,
                IsClosed = day == Weekday.Sun,
                Opens = day == Weekday.Sun ? null : new TimeOnly(9, 0),
                Closes = day == Weekday.Sun ? null : new TimeOnly(19, 0)
            });
        }

        // Categories the business works in, with the services it actually does.
        (string categoryId, decimal? priceFrom, string? unit, string[] services)[] offered =
        [
            ("buy-sell", null, null,
                ["Plots for sale", "Independent houses for sale", "Agricultural land"]),
            ("rent", null, null,
                ["Houses for rent", "Flats for rent", "Office space for rent"]),
            ("cleaning", 2400m, "per visit",
                ["Home deep cleaning", "Office cleaning", "Sofa and carpet cleaning", "Bathroom cleaning"]),
            ("packers-movers", 6500m, "per shift",
                ["House shifting service", "Local packers and movers", "Office relocation"])
        ];

        foreach (var (categoryId, priceFrom, unit, services) in offered)
        {
            var exists = await db.ServiceCategories.AnyAsync(c => c.Id == categoryId, ct);
            if (!exists)
            {
                continue;
            }

            var bc = new BusinessCategory
            {
                Business = business,
                CategoryId = categoryId,
                PriceFrom = priceFrom,
                PriceUnit = unit
            };
            db.BusinessCategories.Add(bc);

            var ids = await db.CatalogueServices
                .Where(s => s.CategoryId == categoryId && services.Contains(s.Name))
                .Select(s => s.Id)
                .ToListAsync(ct);

            foreach (var serviceId in ids)
            {
                bc.Services.Add(new BusinessCategoryService
                {
                    BusinessCategory = bc,
                    ServiceId = serviceId
                });
            }
        }

        db.BusinessDocuments.Add(new BusinessDocument
        {
            Business = business,
            Name = "GST certificate.pdf",
            Kind = "Registration",
            ByteSize = 655_360,
            Url = "seed://gst-certificate.pdf"
        });

        await db.SaveChangesAsync(ct);
    }
}
