using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// The kinds of education provider, and the type each belongs to.
///
/// The type is what the screens branch on: a student travels to an institute,
/// a tutor travels to the student, a consultant is met at an office or on a
/// call. The kind is the word a parent would use.
/// </summary>
public static class EducationKinds
{
    public const string Institute = "institute";
    public const string Tutor = "tutor";
    public const string Consultant = "consultant";

    public sealed record Kind(string Id, string Name, string Type);

    public static readonly Kind[] All =
    [
        new("playschool", "Playschool", Institute),
        new("school", "School", Institute),
        new("college", "College", Institute),
        new("university", "University", Institute),
        new("coaching", "Coaching institute", Institute),
        new("training", "Training institute", Institute),
        new("home-tutor", "Home tutor", Tutor),
        new("online-tutor", "Online tutor", Tutor),
        new("study-abroad", "Study-abroad consultant", Consultant),
        new("visa", "Visa consultant", Consultant),
        new("placement", "Placement consultant", Consultant),
        new("career", "Career counsellor", Consultant)
    ];

    public static readonly string[] Modes = ["campus", "home", "online", "hybrid", "office", "phone"];
    public static readonly string[] Frequencies = ["month", "term", "year", "course", "hour", "session"];

    public static Kind? Find(string? id) =>
        All.FirstOrDefault(k => string.Equals(k.Id, (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    public static string NameOf(string? id) => Find(id)?.Name ?? "Education provider";

    /// <summary>A tutor goes to the student, so there is no campus to find on a map.</summary>
    public static bool NeedsAddress(string? type) => type != Tutor;

    /// <summary>
    /// The kind a business most likely is, from the catalogue section it was
    /// advertising under before kinds existed. The owner can change it.
    /// </summary>
    public static string ForSection(string? section) => (section ?? "") switch
    {
        "Playschools" => "playschool",
        "Schools" => "school",
        "Tuitions" => "home-tutor",
        "Entrance Exams" => "coaching",
        "Colleges" => "college",
        "Study Abroad" => "study-abroad",
        "Visa & Immigration" => "visa",
        "Job Training" => "training",
        "Placement Consultants" => "placement",
        _ => "training"
    };
}

/// <summary>
/// What the Education module needs in the database before anybody opens it:
/// the starting lists, and a profile for every business that was already
/// advertising under Education. Run on start-up; adds only what is missing.
/// </summary>
public static class EducationDefaults
{
    private static readonly (string Kind, string? Icon, string[] Names)[] Lists =
    [
        ("board", null, ["CBSE", "ICSE", "State Board", "IB", "IGCSE", "Other"]),
        ("exam", null,
        [
            "NEET", "JEE", "UPSC", "SSC", "Banking", "CAT", "GRE", "GMAT", "IELTS", "TOEFL", "CLAT", "GATE"
        ]),
        ("facility", null,
        [
            "Library", "Laboratory", "Computer Lab", "Hostel", "Transport", "Cafeteria", "Sports",
            "Auditorium", "Wi-Fi", "Smart Classrooms", "Medical Facility", "Parking", "Security",
            "Playground", "Study Rooms"
        ]),
        ("country", null,
        [
            "USA", "UK", "Canada", "Australia", "Germany", "Ireland", "New Zealand", "France", "Singapore", "UAE"
        ]),
        ("visatype", null,
        [
            "Student visa – USA (F1)", "Student visa – UK", "Study permit – Canada", "Student visa – Australia",
            "Student visa – Germany", "Post-study work visa", "Work-related visa consultation",
            "Visitor / tourist visa", "Dependent visa"
        ]),
        ("jobcategory", null,
        [
            "IT & Software", "Banking & Finance", "Sales & Marketing", "BPO & Customer Support", "Healthcare",
            "Engineering & Manufacturing", "Teaching", "Government Jobs", "Freshers", "Overseas Jobs"
        ]),
        ("industry", null,
        [
            "Information Technology", "Banking & Insurance", "Healthcare", "Manufacturing", "Retail",
            "Education", "Hospitality", "Logistics", "Construction", "Telecom"
        ])
    ];

    /// <summary>A starting list of universities, by country. The Super Admin keeps it from there.</summary>
    private static readonly (string Country, string[] Names)[] Universities =
    [
        ("USA", ["Arizona State University", "University of Texas at Dallas", "Northeastern University", "University of South Florida"]),
        ("UK", ["University of Leeds", "Coventry University", "University of Hertfordshire"]),
        ("Canada", ["University of Toronto", "University of Windsor", "Conestoga College"]),
        ("Australia", ["Monash University", "Deakin University", "RMIT University"]),
        ("Germany", ["Technical University of Munich", "RWTH Aachen University"]),
        ("Ireland", ["University College Dublin", "Dublin City University"])
    ];

    public static async Task ApplyAsync(EstateHubContext db, CancellationToken ct = default)
    {
        await SeedListsAsync(db, ct);
        await CarryOverAsync(db, ct);
    }

    /// <summary>
    /// A list is filled only while it is empty, so anything the Super Admin
    /// later renames or switches off stays the way they left it.
    /// </summary>
    private static async Task SeedListsAsync(EstateHubContext db, CancellationToken ct)
    {
        var filled = (await db.EducationOptions.AsNoTracking()
                .Select(o => o.Kind).Distinct().ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var added = false;
        foreach (var (kind, icon, names) in Lists)
        {
            if (filled.Contains(kind))
            {
                continue;
            }

            var order = 0;
            foreach (var name in names)
            {
                db.EducationOptions.Add(new EducationOption
                {
                    Kind = kind,
                    Name = name,
                    Icon = icon,
                    SortOrder = order++
                });
            }
            added = true;
        }

        if (added)
        {
            await db.SaveChangesAsync(ct);
        }

        // Universities hang under a country, so they go in once the countries are there.
        if (!filled.Contains("university"))
        {
            var countries = await db.EducationOptions.AsNoTracking()
                .Where(o => o.Kind == "country")
                .ToDictionaryAsync(o => o.Name, o => o.Id, StringComparer.OrdinalIgnoreCase, ct);

            var order = 0;
            foreach (var (country, names) in Universities)
            {
                if (!countries.TryGetValue(country, out var parentId))
                {
                    continue;
                }
                foreach (var name in names)
                {
                    db.EducationOptions.Add(new EducationOption
                    {
                        Kind = "university",
                        Name = name,
                        ParentId = parentId,
                        SortOrder = order++
                    });
                }
            }

            if (order > 0)
            {
                await db.SaveChangesAsync(ct);
            }
        }
    }

    /// <summary>
    /// A business that was advertising under Education before courses existed
    /// gets a profile, and each of its listings becomes a course — so it is on
    /// the new results pages without its owner typing anything again. Only
    /// businesses with no profile yet are touched, so this happens once each.
    /// </summary>
    private static async Task CarryOverAsync(EstateHubContext db, CancellationToken ct)
    {
        var listings = await db.ServiceListings.AsNoTracking()
            .Where(l => l.GroupId == "education" && l.State != ListingState.Removed)
            .OrderBy(l => l.CreatedAt)
            .Select(l => new
            {
                l.Id,
                l.BusinessId,
                l.CategoryId,
                l.Title,
                l.Description,
                l.Price,
                l.PriceUnit,
                l.CityId,
                l.Lat,
                l.Lng,
                l.Status,
                l.State,
                Section = l.Category!.Section!.Name
            })
            .ToListAsync(ct);

        if (listings.Count == 0)
        {
            return;
        }

        var have = (await db.EducationProfiles.AsNoTracking().Select(p => p.BusinessId).ToListAsync(ct))
            .ToHashSet();

        var changed = false;
        foreach (var group in listings.GroupBy(l => l.BusinessId).Where(g => !have.Contains(g.Key)))
        {
            var first = group.First();
            var kind = EducationKinds.Find(EducationKinds.ForSection(first.Section))!;
            var pinned = group.FirstOrDefault(l => l.Lat is not null && l.Lng is not null);
            var live = group.Any(l => l.Status == ModerationStatus.Approved && l.State == ListingState.Live);

            var profile = new EducationProfile
            {
                BusinessId = group.Key,
                ProviderType = kind.Type,
                Kind = kind.Id,
                CityId = first.CityId,
                Lat = pinned?.Lat,
                Lng = pinned?.Lng,
                Modes = kind.Type == EducationKinds.Tutor ? "home" : kind.Type == EducationKinds.Consultant ? "office" : "campus",
                IsPublished = live,
                PublishedAt = live ? DateTimeOffset.UtcNow : null
            };
            db.EducationProfiles.Add(profile);

            var order = 0;
            foreach (var l in group)
            {
                var name = (l.Title ?? "").Trim();
                db.EducationCourses.Add(new EducationCourse
                {
                    BusinessId = group.Key,
                    CategoryId = l.CategoryId,
                    Name = name.Length <= 160 ? name : name[..160],
                    Description = l.Description is { Length: > 2000 } d ? d[..2000] : l.Description,
                    Fee = l.Price,
                    FeeFrequency = FrequencyOf(l.PriceUnit),
                    Mode = kind.Type == EducationKinds.Tutor ? "home" : kind.Type == EducationKinds.Consultant ? "office" : "campus",
                    IsActive = l.State == ListingState.Live,
                    SortOrder = order++,
                    SourceListingId = l.Id
                });
            }

            var fees = group.Where(l => l.State == ListingState.Live && l.Price is > 0).ToList();
            if (fees.Count > 0)
            {
                var lowest = fees.MinBy(l => l.Price)!;
                profile.MinFee = lowest.Price;
                profile.MinFeeFrequency = FrequencyOf(lowest.PriceUnit);
            }

            changed = true;
        }

        if (changed)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    private static string FrequencyOf(string? unit)
    {
        var u = (unit ?? "").ToLowerInvariant();
        return u.Contains("month") ? "month"
            : u.Contains("year") ? "year"
            : u.Contains("term") ? "term"
            : u.Contains("hour") ? "hour"
            : u.Contains("visit") || u.Contains("session") || u.Contains("class") ? "session"
            : "course";
    }
}

/// <summary>
/// The Education module: finding providers, reading one provider's page, and
/// an owner keeping their own profile, courses and batches.
/// </summary>
public class EducationService(EstateHubContext db, PushQueue push)
{
    private const int PageSize = 20;
    private const int MaxCourses = 200;
    private const int MaxBatchesPerCourse = 40;

    /// <summary>What a failed save says, or the thing that was saved.</summary>
    public sealed record Outcome<T>(T? Value, string? Error)
    {
        public static Outcome<T> Ok(T value) => new(value, null);
        public static Outcome<T> Fail(string error) => new(default, error);
    }

    /* --------------------------------- meta -------------------------------- */

    public async Task<EducationMetaDto> MetaAsync(CancellationToken ct)
    {
        var options = await db.EducationOptions.AsNoTracking()
            .Where(o => o.IsActive)
            .OrderBy(o => o.Kind).ThenBy(o => o.SortOrder).ThenBy(o => o.Name)
            .Select(o => new EducationOptionDto(o.Id, o.Kind, o.Name, o.Icon) { ParentId = o.ParentId })
            .ToListAsync(ct);

        return new EducationMetaDto(
            EducationKinds.All.Select(k => new EducationKindDto(k.Id, k.Name, k.Type)).ToList(),
            await WithGroupsAsync(options, ct));
    }

    /// <summary>Adds the name of the entry each one belongs to — the country of a university.</summary>
    private async Task<List<EducationOptionDto>> WithGroupsAsync(
        List<EducationOptionDto> options, CancellationToken ct)
    {
        var parentIds = options.Where(o => o.ParentId is not null).Select(o => o.ParentId!.Value).Distinct().ToList();
        if (parentIds.Count == 0)
        {
            return options;
        }

        var names = await db.EducationOptions.AsNoTracking()
            .Where(o => parentIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, o => o.Name, ct);

        return options
            .Select(o => o.ParentId is null ? o : o with { Group = names.GetValueOrDefault(o.ParentId.Value) })
            .ToList();
    }

    /// <summary>The kinds of help a consultant's service can be.</summary>
    private static readonly string[] ServiceKinds = ["study-abroad", "visa", "job", "career"];

    /* -------------------------------- search ------------------------------- */

    private sealed record Hit(
        Guid BusinessId, bool Verified, DateTimeOffset? PublishedAt, decimal? MinFee, decimal? Lat, decimal? Lng,
        decimal? Rating, int Reviews);

    /// <summary>A percentage without needless decimals: 91.46 stays, 92.00 is 92.</summary>
    private static decimal? Tidy(decimal? percent) =>
        percent is null ? null : decimal.Parse(percent.Value.ToString("0.##"));

    /// <summary>The stored average to one decimal, which is how it is shown.</summary>
    private static decimal? Shown(decimal? average) => average is null ? null : Math.Round(average.Value, 1);

    public async Task<EducationSearchDto> SearchAsync(EducationSearchQuery q, CancellationToken ct)
    {
        // Only providers whose owner is on a trial or a plan, as everywhere else.
        var live = OwnerVisibility.LiveBusinessIds(db);

        var rows =
            from p in db.EducationProfiles.AsNoTracking()
            join b in db.Businesses.AsNoTracking() on p.BusinessId equals b.Id
            where p.IsPublished && live.Contains(p.BusinessId)
            select new { p, b };

        // What the Super Admin has stopped (27 Nov 2026): all of Education, one of
        // its three categories, or single catalogue categories. A provider stays
        // while it still offers something that is running.
        var stops = await GroupSwitch.StoppedCatalogueAsync(db, ct);
        if (await GroupSwitch.IsStoppedAsync(db, FiveGroups.Education, ct))
        {
            rows = rows.Where(x => false);
        }
        else if (stops.Categories.Count > 0)
        {
            var stopped = stops.Categories.ToList();
            var stoppedKinds = EducationTracks.All.Where(t => stops.EduTracks.Contains(t.Id)).SelectMany(t => t.Kinds).ToList();
            rows = rows.Where(x =>
                !stoppedKinds.Contains(x.p.Kind)
                && (!db.BusinessCategories.Any(c => c.BusinessId == x.p.BusinessId && c.Category!.GroupId == FiveGroups.Education)
                    || db.BusinessCategories.Any(c =>
                        c.BusinessId == x.p.BusinessId && c.Category!.GroupId == FiveGroups.Education && !stopped.Contains(c.CategoryId))));
        }

        var city = Clean(q.City, 48);
        if (city is not null)
        {
            rows = rows.Where(x =>
                x.p.CityId == city
                || db.BusinessCities.Any(c => c.BusinessId == x.p.BusinessId && c.CityId == city));
        }

        var type = Clean(q.Type, 16)?.ToLowerInvariant();
        if (type is not null)
        {
            rows = rows.Where(x => x.p.ProviderType == type);
        }

        var kind = Clean(q.Kind, 32)?.ToLowerInvariant();
        if (kind is not null)
        {
            rows = rows.Where(x => x.p.Kind == kind);
        }

        var category = Clean(q.Category, 64);
        if (category is not null)
        {
            if (stops.Categories.Contains(category))
            {
                rows = rows.Where(x => false);
            }
            rows = rows.Where(x =>
                db.BusinessCategories.Any(c => c.BusinessId == x.p.BusinessId && c.CategoryId == category)
                || db.EducationCourses.Any(c =>
                    c.BusinessId == x.p.BusinessId && c.IsActive && c.CategoryId == category));
        }

        var mode = Clean(q.Mode, 16)?.ToLowerInvariant();
        if (mode is not null)
        {
            rows = rows.Where(x =>
                (x.p.Modes != null && x.p.Modes.Contains(mode))
                || db.EducationCourses.Any(c => c.BusinessId == x.p.BusinessId && c.IsActive && c.Mode == mode));
        }

        if (q.FeeMin is not null || q.FeeMax is not null)
        {
            var min = q.FeeMin ?? 0;
            var max = Math.Min(q.FeeMax ?? 999_999_999m, 999_999_999m);
            rows = rows.Where(x => db.EducationCourses.Any(c =>
                c.BusinessId == x.p.BusinessId && c.IsActive && c.Fee != null && c.Fee >= min && c.Fee <= max));
        }

        foreach (var optionId in Ids(q.Options))
        {
            rows = rows.Where(x => db.EducationProviderOptions.Any(o =>
                o.BusinessId == x.p.BusinessId && o.OptionId == optionId));
        }

        if (q.Verified)
        {
            rows = rows.Where(x => x.b.IsVerified);
        }

        if (q.AdmissionOpen)
        {
            rows = rows.Where(x => x.p.AdmissionOpen);
        }

        if (q.Placement)
        {
            rows = rows.Where(x => x.p.PlacementYear != null);
        }

        if (q.MinRating is > 0)
        {
            var least = Math.Min(q.MinRating.Value, 5m);
            rows = rows.Where(x => x.b.RatingAvg != null && x.b.RatingAvg >= least);
        }

        // Every word typed has to be found somewhere: in the name, the area, a
        // course, the kind of provider or a category it is listed under.
        foreach (var word in Words(q.Q))
        {
            var kinds = EducationKinds.All
                .Where(k => k.Name.Contains(word, StringComparison.OrdinalIgnoreCase))
                .Select(k => k.Id)
                .ToList();

            rows = rows.Where(x =>
                x.b.TradeName.Contains(word)
                || (x.p.Area != null && x.p.Area.Contains(word))
                || kinds.Contains(x.p.Kind)
                || db.EducationCourses.Any(c =>
                    c.BusinessId == x.p.BusinessId && c.IsActive
                    && (c.Name.Contains(word) || (c.Topics != null && c.Topics.Contains(word))))
                || db.BusinessCategories.Any(c =>
                    c.BusinessId == x.p.BusinessId && c.Category!.Name.Contains(word)));
        }

        var hits = await rows
            .Select(x => new Hit(
                x.p.BusinessId, x.b.IsVerified, x.p.PublishedAt, x.p.MinFee, x.p.Lat, x.p.Lng,
                x.b.RatingAvg, x.b.RatingCount))
            .Take(2000)
            .ToListAsync(ct);

        var here = q.Lat is not null && q.Lng is not null ? (q.Lat.Value, q.Lng.Value) : ((double, double)?)null;
        double? Distance(Hit h) =>
            here is null || h.Lat is null || h.Lng is null
                ? null
                : Km(here.Value.Item1, here.Value.Item2, (double)h.Lat.Value, (double)h.Lng.Value);

        var sorted = (Clean(q.Sort, 16)?.ToLowerInvariant()) switch
        {
            "fee" => hits.OrderBy(h => h.MinFee is null).ThenBy(h => h.MinFee).ThenByDescending(h => h.PublishedAt),
            "distance" when here is not null =>
                hits.OrderBy(h => Distance(h) is null).ThenBy(h => Distance(h)).ThenByDescending(h => h.Verified),
            "newest" => hits.OrderByDescending(h => h.PublishedAt),
            // The best score first; between equals, the one more people have rated.
            "rating" => hits.OrderBy(h => h.Rating is null)
                .ThenByDescending(h => h.Rating)
                .ThenByDescending(h => h.Reviews)
                .ThenByDescending(h => h.Verified),
            _ => hits.OrderByDescending(h => h.Verified).ThenByDescending(h => h.PublishedAt)
        };

        var page = Math.Max(1, q.Page);
        var pageHits = sorted.Skip((page - 1) * PageSize).Take(PageSize).ToList();
        var ids = pageHits.Select(h => h.BusinessId).ToList();

        if (ids.Count == 0)
        {
            return new EducationSearchDto(hits.Count, page, PageSize, []);
        }

        var byId = pageHits.ToDictionary(h => h.BusinessId);
        var items = await CardsAsync(ids, id => Distance(byId[id]), ct);

        return new EducationSearchDto(hits.Count, page, PageSize, items);
    }

    /// <summary>The cards for these providers, in the order given.</summary>
    private async Task<List<EducationCardDto>> CardsAsync(
        List<Guid> ids, Func<Guid, double?>? distanceOf, CancellationToken ct)
    {
        var details = await (
                from p in db.EducationProfiles.AsNoTracking()
                join b in db.Businesses.AsNoTracking() on p.BusinessId equals b.Id
                where ids.Contains(p.BusinessId)
                select new { p, b.TradeName, b.About, b.Colour, b.Initials, b.IsVerified, b.RatingAvg, b.RatingCount })
            .ToListAsync(ct);

        var courses = await db.EducationCourses.AsNoTracking()
            .Where(c => ids.Contains(c.BusinessId) && c.IsActive)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.CreatedAt)
            .Select(c => new { c.BusinessId, c.Name })
            .ToListAsync(ct);

        var facilities = await (
                from po in db.EducationProviderOptions.AsNoTracking()
                join o in db.EducationOptions.AsNoTracking() on po.OptionId equals o.Id
                where ids.Contains(po.BusinessId) && o.Kind == "facility" && o.IsActive
                orderby o.SortOrder
                select new { po.BusinessId, o.Name })
            .ToListAsync(ct);

        var cityIds = details.Select(d => d.p.CityId).Distinct().ToList();
        var cityNames = await db.Cities.AsNoTracking()
            .Where(c => cityIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var items = new List<EducationCardDto>();
        foreach (var id in ids)
        {
            var d = details.FirstOrDefault(x => x.p.BusinessId == id);
            if (d is null)
            {
                continue;
            }

            var mine = courses.Where(c => c.BusinessId == id).Select(c => c.Name).ToList();
            var distance = distanceOf?.Invoke(id);

            items.Add(new EducationCardDto(
                d.p.BusinessId,
                d.TradeName,
                d.p.LogoUrl,
                d.Colour,
                d.Initials,
                d.IsVerified,
                d.p.ProviderType,
                d.p.Kind,
                EducationKinds.NameOf(d.p.Kind),
                cityNames.GetValueOrDefault(d.p.CityId),
                d.p.Area,
                distance is null ? null : Math.Round(distance.Value, 1),
                d.p.MinFee,
                d.p.MinFeeFrequency,
                mine.Count,
                mine.Take(3).ToList(),
                Split(d.p.Modes, ','),
                facilities.Where(f => f.BusinessId == id).Select(f => f.Name).Take(4).ToList(),
                Snippet(d.About, 170),
                d.p.AdmissionOpen)
            {
                Rating = Shown(d.RatingAvg),
                ReviewCount = d.RatingCount,
                PlacementPercent = Tidy(d.p.PlacementPercent),
                PlacementYear = d.p.PlacementYear
            });
        }

        return items;
    }

    /* ---------------------------- one provider ---------------------------- */

    /// <summary>
    /// A provider's page. One that is not published — or whose owner's plan
    /// has run out — is there only for its owner and the Super Admin, as a preview.
    /// </summary>
    /// <summary>
    /// True when the Super Admin has stopped what this provider offers: all of
    /// Education, its Education category, or every Education category it is in.
    /// </summary>
    private async Task<bool> HiddenByStopsAsync(Guid businessId, string kind, CancellationToken ct)
    {
        if (await GroupSwitch.IsStoppedAsync(db, FiveGroups.Education, ct))
        {
            return true;
        }
        var stops = await GroupSwitch.StoppedCatalogueAsync(db, ct);
        if (stops.Categories.Count == 0)
        {
            return false;
        }
        if (EducationTracks.All.Any(t => stops.EduTracks.Contains(t.Id) && t.Kinds.Contains(kind)))
        {
            return true;
        }
        var mine = await db.BusinessCategories.AsNoTracking()
            .Where(c => c.BusinessId == businessId && c.Category!.GroupId == FiveGroups.Education)
            .Select(c => c.CategoryId)
            .ToListAsync(ct);
        return mine.Count > 0 && mine.All(stops.Categories.Contains);
    }

    public async Task<EducationProfileDto?> ProviderAsync(
        Guid businessId, Guid? viewer, bool isSuperAdmin, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking().FirstOrDefaultAsync(b => b.Id == businessId, ct);
        var profile = await db.EducationProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.BusinessId == businessId, ct);
        if (business is null || profile is null)
        {
            return null;
        }

        var own = isSuperAdmin || (viewer is not null && business.OwnerId == viewer);
        var open = profile.IsPublished && await OwnerVisibility.IsLiveAsync(db, businessId, ct);
        if (open && await HiddenByStopsAsync(businessId, profile.Kind, ct))
        {
            open = false;
        }
        if (!open && !own)
        {
            return null;
        }

        if (!own)
        {
            await db.EducationProfiles
                .Where(p => p.BusinessId == businessId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ViewCount, p => p.ViewCount + 1), ct);
        }

        var page = await BuildAsync(business, profile, everything: false, ct);
        return viewer is null
            ? page
            : page with { Saved = await db.SavedProviders.AnyAsync(s => s.AccountId == viewer && s.BusinessId == businessId, ct) };
    }

    private async Task<EducationProfileDto> BuildAsync(
        Business business, EducationProfile profile, bool everything, CancellationToken ct)
    {
        var id = business.Id;

        var courses = await db.EducationCourses.AsNoTracking()
            .Where(c => c.BusinessId == id && (everything || c.IsActive))
            .OrderBy(c => c.SortOrder).ThenBy(c => c.CreatedAt)
            .ToListAsync(ct);

        var batches = await db.EducationBatches.AsNoTracking()
            .Where(b => b.BusinessId == id && (everything || b.IsActive))
            .OrderBy(b => b.StartDate).ThenBy(b => b.CreatedAt)
            .ToListAsync(ct);

        var categories = await CategoriesAsync(id, ct);
        var names = categories.ToDictionary(c => c.Id, c => c.Name, StringComparer.OrdinalIgnoreCase);

        // A course may sit under a category the business no longer offers.
        var loose = courses
            .Select(c => c.CategoryId)
            .Where(c => c is not null && !names.ContainsKey(c))
            .Distinct()
            .ToList();
        if (loose.Count > 0)
        {
            foreach (var c in await db.ServiceCategories.AsNoTracking()
                         .Where(c => loose.Contains(c.Id))
                         .Select(c => new { c.Id, c.Name })
                         .ToListAsync(ct))
            {
                names[c.Id] = c.Name;
            }
        }

        var options = await (
                from po in db.EducationProviderOptions.AsNoTracking()
                join o in db.EducationOptions.AsNoTracking() on po.OptionId equals o.Id
                where po.BusinessId == id && (everything || o.IsActive)
                orderby o.Kind, o.SortOrder, o.Name
                select new EducationOptionDto(o.Id, o.Kind, o.Name, o.Icon) { ParentId = o.ParentId })
            .ToListAsync(ct);
        options = await WithGroupsAsync(options, ct);

        var placements = await db.EducationPlacements.AsNoTracking()
            .Where(p => p.BusinessId == id)
            .OrderByDescending(p => p.Year)
            .ToListAsync(ct);

        var stories = await db.EducationStories.AsNoTracking()
            .Where(s => s.BusinessId == id)
            .OrderByDescending(s => s.Year).ThenBy(s => s.SortOrder).ThenByDescending(s => s.CreatedAt)
            .ToListAsync(ct);

        var photos = await db.BusinessPhotos.AsNoTracking()
            .Where(p => p.BusinessId == id)
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Id)
            .Select(p => p.Url)
            .ToListAsync(ct);

        var cityName = await db.Cities.AsNoTracking()
            .Where(c => c.Id == profile.CityId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync(ct);

        var staff = await db.EducationStaff.AsNoTracking()
            .Where(s => s.BusinessId == id)
            .OrderBy(s => s.SortOrder).ThenBy(s => s.CreatedAt)
            .ToListAsync(ct);

        var results = await db.EducationResults.AsNoTracking()
            .Where(r => r.BusinessId == id)
            .OrderByDescending(r => r.Year).ThenBy(r => r.Exam)
            .ToListAsync(ct);

        return new EducationProfileDto(
            id,
            business.TradeName,
            business.About,
            business.TradingSince,
            business.IsVerified,
            business.Colour,
            business.Initials,
            profile.ProviderType,
            profile.Kind,
            EducationKinds.NameOf(profile.Kind),
            profile.LogoUrl,
            profile.CityId,
            cityName,
            profile.Area,
            business.Address,
            profile.Lat,
            profile.Lng,
            profile.OwnershipType,
            profile.Affiliation,
            profile.Recognition,
            profile.Accreditation,
            profile.Website,
            Split(profile.SocialLinks, '\n'),
            profile.TeachingApproach,
            Split(profile.Highlights, '\n'),
            profile.ClassesFrom,
            profile.ClassesTo,
            profile.Qualification,
            profile.ExperienceYears,
            profile.Languages,
            profile.Availability,
            Split(profile.Modes, ','),
            profile.AdmissionOpen,
            profile.AdmissionNote,
            profile.IsPublished,
            profile.MinFee,
            profile.MinFeeFrequency,
            profile.ViewCount,
            options,
            photos,
            categories,
            courses.Select(c => ToDto(
                c,
                c.CategoryId is not null ? names.GetValueOrDefault(c.CategoryId) : null,
                batches.Where(b => b.CourseId == c.Id))).ToList())
        {
            Rating = Shown(business.RatingAvg),
            ReviewCount = business.RatingCount,
            StatesServed = Split(profile.StatesServed, '\n'),
            CountriesServed = Split(profile.CountriesServed, '\n'),
            StudentCount = profile.StudentCount,
            StaffCount = profile.StaffCount,
            Staff = staff.Select(ToDto).ToList(),
            TrainingRoles = Split(profile.TrainingRolesCsv, ','),
            RegistrationNumber = profile.RegistrationNumber,
            Country = profile.Country,
            State = profile.State,
            District = profile.District,
            PinCode = profile.PinCode,
            ServiceLocations = profile.ServiceLocations,
            Results = results.Select(ToDto).ToList(),
            // The owner's own view carries the proof and where its checking stands.
            Placements = placements.Select(p => EducationAdvancedService.ToDto(p, forOwner: everything)).ToList(),
            Stories = stories.Select(EducationAdvancedService.ToDto).ToList()
        };
    }

    private static EducationCourseDto ToDto(
        EducationCourse c, string? categoryName, IEnumerable<EducationBatch> batches) =>
        new(c.Id, c.CategoryId, categoryName, c.Name, c.Description, c.Duration, c.Eligibility,
            c.Fee, c.FeeFrequency, c.RegistrationFee, c.AdmissionFee, c.Seats, c.Mode, c.Intake,
            c.ApplicationDeadline?.ToString("yyyy-MM-dd"), c.DocumentsRequired, c.Board, c.ClassLevel,
            c.IsActive, c.SourceListingId, batches.Select(ToDto).ToList())
        {
            SeatsAvailable = c.SeatsAvailable,
            Topics = Split(c.Topics, ','),
            ServiceKind = c.ServiceKind,
            VisaType = c.VisaType,
            Countries = Split(c.Countries, '\n'),
            Process = c.Process,
            Timeline = c.Timeline,
            CatalogueServiceId = c.CatalogueServiceId,
            Trainers = c.Trainers,
            LiveProjects = c.LiveProjects,
            LiveProjectsNote = c.LiveProjectsNote,
            PlacementSupport = c.PlacementSupport,
            FeePlans = ReadFeePlans(c.FeePlans),
            Photos = Split(c.Photos, '\n')
        };

    /// <summary>At most this many fee options, and pictures, on one course.</summary>
    private const int MaxFeePlans = 8;
    private const int MaxCoursePhotos = 8;

    /// <summary>The stored lines of "label, tab, amount" back as fee options.</summary>
    private static List<EducationFeePlanDto> ReadFeePlans(string? stored)
    {
        var plans = new List<EducationFeePlanDto>();
        foreach (var line in (stored ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t');
            if (parts.Length == 2
                && decimal.TryParse(parts[1], System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var amount))
            {
                plans.Add(new EducationFeePlanDto(parts[0], amount));
            }
        }
        return plans;
    }

    private static EducationStaffDto ToDto(EducationStaff s) =>
        new(s.Id, s.Name, s.Designation, s.Subject, s.Qualification, s.ExperienceYears, s.PhotoUrl);

    private static EducationResultDto ToDto(EducationResult r) =>
        new(r.Id, r.Year, r.Exam, r.Appeared, r.Passed, r.PassPercent, r.TopScore, r.Note);

    private static EducationBatchDto ToDto(EducationBatch b) =>
        new(b.Id, b.CourseId, b.Name, b.StartDate?.ToString("yyyy-MM-dd"), b.EndDate?.ToString("yyyy-MM-dd"),
            b.Days, b.Timing, b.Capacity, b.AvailableSeats, b.Mode, b.Instructor, b.Location, b.IsActive);

    /// <summary>The Education categories a business has said it offers.</summary>
    private async Task<List<EducationCategoryDto>> CategoriesAsync(Guid businessId, CancellationToken ct) =>
        await db.BusinessCategories.AsNoTracking()
            .Where(c => c.BusinessId == businessId && c.Category!.GroupId == "education")
            .OrderBy(c => c.Category!.SortOrder)
            .Select(c => new EducationCategoryDto(c.CategoryId, c.Category!.Name))
            .ToListAsync(ct);

    /* ------------------------------ the owner ------------------------------ */

    /// <summary>True for a business whose type is Education, or that already has a profile.</summary>
    public async Task<bool> IsEducationAsync(Guid businessId, CancellationToken ct) =>
        await db.EducationProfiles.AnyAsync(p => p.BusinessId == businessId, ct)
        || await OfferRules.StoredTypeAsync(db, businessId, ct) == "education"
        || (await OfferRules.DeclaredAsync(db, businessId, ct)).Any(d => d.GroupId == "education");

    public async Task<EducationMineDto?> MineAsync(Guid businessId, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking().FirstOrDefaultAsync(b => b.Id == businessId, ct);
        if (business is null)
        {
            return null;
        }

        var offersEducation = OfferRules.Known(business.GroupId) == "education"
            || (await OfferRules.DeclaredAsync(db, businessId, ct)).Any(d => d.GroupId == "education");
        var profile = await db.EducationProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.BusinessId == businessId, ct);
        var categories = await CategoriesAsync(businessId, ct);

        var photos = await db.BusinessPhotos.AsNoTracking()
            .Where(p => p.BusinessId == businessId)
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Id)
            .Select(p => p.Url)
            .ToListAsync(ct);

        return new EducationMineDto(
            // Anything offered under Education makes it one; so does a profile.
            offersEducation || profile is not null,
            profile is null ? null : await BuildAsync(business, profile, everything: true, ct),
            categories,
            profile is null ? [] : await MissingAsync(business, profile, photos.Count, ct),
            business.TradeName,
            business.About,
            business.TradingSince,
            business.Address,
            photos)
        {
            Approval = await EducationApproval.StateAsync(db, business, profile?.Kind, ct)
        };
    }

    /// <summary>What still has to be there before the page is worth showing to anybody.</summary>
    private async Task<List<string>> MissingAsync(
        Business business, EducationProfile profile, int photos, CancellationToken ct)
    {
        var missing = new List<string>();
        var noun = profile.ProviderType switch
        {
            EducationKinds.Tutor => "subject",
            EducationKinds.Consultant => "service",
            _ => "course"
        };

        if ((business.TradeName ?? "").Trim().Length < 2)
        {
            missing.Add("Enter the name");
        }
        if ((business.About ?? "").Trim().Length < 30)
        {
            missing.Add("Write a description of at least 30 characters");
        }
        if (string.IsNullOrWhiteSpace(profile.CityId))
        {
            missing.Add("Choose your city");
        }
        if (EducationKinds.NeedsAddress(profile.ProviderType))
        {
            if ((business.Address ?? "").Trim().Length < 8)
            {
                missing.Add("Enter the full address");
            }
            if (profile.Lat is null || profile.Lng is null)
            {
                missing.Add("Mark the location on the map");
            }
        }
        if (string.IsNullOrWhiteSpace(profile.LogoUrl) && photos == 0)
        {
            missing.Add("Add a logo or at least one photo");
        }
        if (!await db.EducationCourses.AnyAsync(c => c.BusinessId == business.Id && c.IsActive, ct))
        {
            missing.Add($"Add at least one {noun}");
        }

        return missing;
    }

    /// <summary>
    /// Sets which of the three Education categories a business is. The owner
    /// may do it once, when none is stored; the Super Admin at any time.
    /// Returns why not, or null when it was saved.
    /// </summary>
    public async Task<string?> SetTrackAsync(Guid businessId, string? track, bool bySuperAdmin, CancellationToken ct)
    {
        var chosen = EducationTracks.Known(track);
        if (chosen is null)
        {
            return "Choose one of: " + string.Join(", ", EducationTracks.All.Select(t => t.Name)) + ".";
        }

        var business = await db.Businesses.FirstOrDefaultAsync(b => b.Id == businessId, ct);
        if (business is null)
        {
            return "That business is not on CorHub.";
        }

        if (!await IsEducationAsync(businessId, ct))
        {
            return "Only an Education business has an Education category.";
        }

        if (!bySuperAdmin && EducationTracks.Known(business.EduTrack) is { } already && already != chosen)
        {
            return $"Your account is already set as {EducationTracks.NameOf(already)}. "
                   + "Ask the CorHub team if it needs to change.";
        }

        business.EduTrack = chosen;
        // An older business with no stored type is Education from here on.
        business.GroupId ??= FiveGroups.Education;
        business.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return null;
    }

    public async Task<string?> SetSubTypeAsync(
        Guid businessId, string? subType, bool bySuperAdmin, CancellationToken ct)
    {
        var chosen = EducationTracks.KnownSubType(subType);
        if (chosen is null)
        {
            return "Choose one of: " + string.Join(", ", EducationTracks.SubTypes.Select(s => s.Name)) + ".";
        }

        var business = await db.Businesses.FirstOrDefaultAsync(b => b.Id == businessId, ct);
        if (business is null)
        {
            return "That business is not on CorHub.";
        }

        if (!await IsEducationAsync(businessId, ct) || EducationTracks.Known(business.EduTrack) != EducationTracks.Schools)
        {
            return "Only a Schools, Colleges & Tuitions business has an education business type.";
        }

        if (!bySuperAdmin && EducationTracks.KnownSubType(business.EduSubType) is { } already && already != chosen)
        {
            return $"Your account is already set as {EducationTracks.SubTypeNameOf(already)}. "
                   + "Ask the CorHub team if it needs to change.";
        }

        business.EduSubType = chosen;
        business.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return null;
    }

    public async Task<Outcome<EducationMineDto>> SaveProfileAsync(
        Guid businessId, SaveEducationProfileRequest req, CancellationToken ct)
    {
        var business = await db.Businesses.FirstOrDefaultAsync(b => b.Id == businessId, ct);
        if (business is null)
        {
            return Outcome<EducationMineDto>.Fail("Fill in your business profile first.");
        }

        var kind = EducationKinds.Find(req.Kind);
        if (kind is null)
        {
            return Outcome<EducationMineDto>.Fail("Choose what kind of education provider you are.");
        }

        // A business in one Education category can only be the kinds that fit it.
        if (!EducationTracks.AllowsKind(business.EduTrack, kind.Id))
        {
            var track = EducationTracks.Find(business.EduTrack)!;
            return Outcome<EducationMineDto>.Fail(
                $"Your account is for {track.Name}. Choose one of: "
                + string.Join(", ", track.Kinds.Select(EducationKinds.NameOf)) + ".");
        }

        var cityId = Clean(req.CityId, 48);
        if (cityId is null || !await db.Cities.AnyAsync(c => c.Id == cityId, ct))
        {
            return Outcome<EducationMineDto>.Fail("Choose your city.");
        }

        if ((req.Lat is null) != (req.Lng is null)
            || req.Lat is < -90 or > 90
            || req.Lng is < -180 or > 180)
        {
            return Outcome<EducationMineDto>.Fail("The place on the map is not valid. Mark it again.");
        }

        if (req.StudentCount is < 0 or > 1_000_000 || req.StaffCount is < 0 or > 100_000)
        {
            return Outcome<EducationMineDto>.Fail("Enter the number of students and teachers as numbers.");
        }

        if (req.ExperienceYears is < 0 or > 80)
        {
            return Outcome<EducationMineDto>.Fail("Enter the years of experience as a number from 0 to 80.");
        }

        var name = Clean(req.Name, 160);
        if (name is not null)
        {
            if (name.Length < 2)
            {
                return Outcome<EducationMineDto>.Fail("Enter the name.");
            }
            business.TradeName = name;
        }
        if (req.About is not null)
        {
            business.About = Clean(req.About, 4000);
        }
        if (req.Since is not null)
        {
            var thisYear = (short)DateTime.UtcNow.Year;
            if (req.Since < 1800 || req.Since > thisYear)
            {
                return Outcome<EducationMineDto>.Fail($"Enter the year it was established, from 1800 to {thisYear}.");
            }
            business.TradingSince = req.Since;
        }
        if (req.Address is not null)
        {
            business.Address = Clean(req.Address, 400);
        }
        business.UpdatedAt = DateTimeOffset.UtcNow;

        var profile = await db.EducationProfiles.FirstOrDefaultAsync(p => p.BusinessId == businessId, ct);
        if (profile is null)
        {
            profile = new EducationProfile { BusinessId = businessId };
            db.EducationProfiles.Add(profile);
        }

        profile.ProviderType = kind.Type;
        profile.Kind = kind.Id;
        // Changing into a kind that needs approval does not carry a published page along.
        if (profile.IsPublished && EducationApproval.Blocks(kind.Id, business) is not null)
        {
            profile.IsPublished = false;
        }
        profile.LogoUrl = Clean(req.LogoUrl, 1024);
        profile.CityId = cityId;
        profile.Area = Clean(req.Area, 120);
        profile.Lat = req.Lat is null ? null : Math.Round(req.Lat.Value, 6);
        profile.Lng = req.Lng is null ? null : Math.Round(req.Lng.Value, 6);
        profile.OwnershipType = Clean(req.OwnershipType, 80);
        profile.Affiliation = Clean(req.Affiliation, 200);
        profile.Recognition = Clean(req.Recognition, 200);
        profile.Accreditation = Clean(req.Accreditation, 200);
        profile.Website = Site(req.Website);
        profile.SocialLinks = Join(req.SocialLinks?.Select(Site), '\n', 6, 800);
        profile.TeachingApproach = Clean(req.TeachingApproach, 1500);
        profile.Highlights = Join(req.Highlights, '\n', 10, 1500);
        profile.ClassesFrom = Clean(req.ClassesFrom, 40);
        profile.ClassesTo = Clean(req.ClassesTo, 40);
        profile.Qualification = Clean(req.Qualification, 200);
        profile.ExperienceYears = req.ExperienceYears;
        profile.Languages = Clean(req.Languages, 200);
        profile.Availability = Clean(req.Availability, 300);
        profile.Modes = Join(
            req.Modes?.Select(m => (m ?? "").Trim().ToLowerInvariant()).Where(EducationKinds.Modes.Contains),
            ',', 6, 80);
        profile.AdmissionOpen = req.AdmissionOpen;
        profile.AdmissionNote = Clean(req.AdmissionNote, 500);
        profile.StatesServed = Join(req.StatesServed, '\n', 40, 800);
        profile.CountriesServed = Join(req.CountriesServed, '\n', 40, 800);
        profile.StudentCount = req.StudentCount;
        profile.StaffCount = req.StaffCount;
        profile.TrainingRolesCsv = Join(
            req.TrainingRoles?.Select(r => (r ?? "").Trim().ToLowerInvariant()).Where(r => r.Length > 0),
            ',', 8, 200);
        profile.RegistrationNumber = Clean(req.RegistrationNumber, 80);
        profile.Country = Clean(req.Country, 80);
        profile.State = Clean(req.State, 80);
        profile.District = Clean(req.District, 80);
        profile.PinCode = Clean(req.PinCode, 16);
        profile.ServiceLocations = Clean(req.ServiceLocations, 400);
        profile.UpdatedAt = DateTimeOffset.UtcNow;

        // What is ticked is replaced as a whole: boards, exams and facilities.
        if (req.OptionIds is not null)
        {
            var wanted = req.OptionIds.Distinct().Take(80).ToList();
            var valid = await db.EducationOptions.AsNoTracking()
                .Where(o => wanted.Contains(o.Id) && o.IsActive)
                .Select(o => o.Id)
                .ToListAsync(ct);

            var existing = await db.EducationProviderOptions
                .Where(o => o.BusinessId == businessId)
                .ToListAsync(ct);

            db.EducationProviderOptions.RemoveRange(existing.Where(e => !valid.Contains(e.OptionId)));
            foreach (var id in valid.Where(v => existing.All(e => e.OptionId != v)))
            {
                db.EducationProviderOptions.Add(new EducationProviderOption { BusinessId = businessId, OptionId = id });
            }
        }

        await db.SaveChangesAsync(ct);
        return Outcome<EducationMineDto>.Ok((await MineAsync(businessId, ct))!);
    }

    public async Task<Outcome<EducationMineDto>> PublishAsync(
        Guid businessId, bool publish, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking().FirstOrDefaultAsync(b => b.Id == businessId, ct);
        var profile = await db.EducationProfiles.FirstOrDefaultAsync(p => p.BusinessId == businessId, ct);
        if (business is null || profile is null)
        {
            return Outcome<EducationMineDto>.Fail("Fill in your profile first.");
        }

        if (publish)
        {
            // Coaching and training institutes are approved by CorHub once, before they can publish.
            if (EducationApproval.Blocks(profile.Kind, business) is { } blocked)
            {
                return Outcome<EducationMineDto>.Fail(blocked);
            }

            var photos = await db.BusinessPhotos.CountAsync(p => p.BusinessId == businessId, ct);
            var missing = await MissingAsync(business, profile, photos, ct);
            if (missing.Count > 0)
            {
                return Outcome<EducationMineDto>.Fail(
                    "Not ready to publish yet. Still needed: " + string.Join("; ", missing) + ".");
            }
        }

        var first = publish && profile.PublishedAt is null;
        profile.IsPublished = publish;
        if (first)
        {
            profile.PublishedAt = DateTimeOffset.UtcNow;
        }
        profile.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        // The first time it goes up, the people looking in that city are told —
        // the same as for a new property, room or service.
        if (first && await OwnerVisibility.IsLiveAsync(db, businessId, ct))
        {
            var city = await db.Cities.AsNoTracking()
                .Where(c => c.Id == profile.CityId)
                .Select(c => c.Name)
                .FirstOrDefaultAsync(ct);
            if (city is not null)
            {
                var url = $"/education/provider/{businessId}";
                push.Enqueue(PushNote.ToCity(
                    profile.CityId,
                    business.OwnerId,
                    $"New {EducationKinds.NameOf(profile.Kind).ToLowerInvariant()} in {city}",
                    PushQueue.Preview(business.TradeName.Trim()),
                    url,
                    $"new-{url}"));
            }
        }

        return Outcome<EducationMineDto>.Ok((await MineAsync(businessId, ct))!);
    }

    /* -------------------------------- courses ------------------------------ */

    public async Task<Outcome<EducationCourseDto>> SaveCourseAsync(
        Guid businessId, SaveEducationCourseRequest req, CancellationToken ct)
    {
        var profile = await db.EducationProfiles.FirstOrDefaultAsync(p => p.BusinessId == businessId, ct);
        if (profile is null)
        {
            return Outcome<EducationCourseDto>.Fail("Choose what kind of provider you are first, under My institution.");
        }

        var name = Clean(req.Name, 160);
        if (name is null || name.Length < 2)
        {
            return Outcome<EducationCourseDto>.Fail("Enter the name.");
        }

        var categories = await CategoriesAsync(businessId, ct);
        var categoryId = Clean(req.CategoryId, 64);
        if (categoryId is null && categories.Count == 1)
        {
            categoryId = categories[0].Id;
        }
        var category = categories.FirstOrDefault(c => string.Equals(c.Id, categoryId, StringComparison.OrdinalIgnoreCase));
        if (category is null)
        {
            return Outcome<EducationCourseDto>.Fail(
                categories.Count == 0
                    ? "Choose the Education services you offer first, under My services."
                    : "Choose the category this is listed under.");
        }

        foreach (var (amount, label) in new[]
                 {
                     (req.Fee, "fee"), (req.RegistrationFee, "registration fee"), (req.AdmissionFee, "admission fee")
                 })
        {
            if (amount is < 0 or > 100_000_000)
            {
                return Outcome<EducationCourseDto>.Fail($"Enter the {label} as an amount in rupees.");
            }
        }

        if (req.Seats is < 0 or > 100_000 || req.SeatsAvailable is < 0 or > 100_000)
        {
            return Outcome<EducationCourseDto>.Fail("Enter the number of seats.");
        }
        if (req.Seats is not null && req.SeatsAvailable is not null && req.SeatsAvailable > req.Seats)
        {
            return Outcome<EducationCourseDto>.Fail("The seats available cannot be more than the total seats.");
        }
        if (req.Trainers is < 0 or > 10_000)
        {
            return Outcome<EducationCourseDto>.Fail("Enter the number of trainers.");
        }

        // The fee options: a line with no name is dropped, a line with a name needs a real amount.
        var plans = (req.FeePlans ?? [])
            .Select(p => new EducationFeePlanDto(Clean(p.Label, 60)?.Replace('\t', ' '), p.Amount))
            .Where(p => p.Label is not null)
            .Take(MaxFeePlans)
            .ToList();
        if (plans.Any(p => p.Amount is <= 0 or > 100_000_000))
        {
            return Outcome<EducationCourseDto>.Fail("Enter each fee as an amount in rupees.");
        }

        DateOnly? deadline = null;
        if (!string.IsNullOrWhiteSpace(req.ApplicationDeadline))
        {
            if (!DateOnly.TryParse(req.ApplicationDeadline, out var parsed))
            {
                return Outcome<EducationCourseDto>.Fail("The application deadline is not a date.");
            }
            deadline = parsed;
        }

        EducationCourse? row;
        if (req.Id is null)
        {
            var count = await db.EducationCourses.CountAsync(c => c.BusinessId == businessId, ct);
            if (count >= MaxCourses)
            {
                return Outcome<EducationCourseDto>.Fail($"Up to {MaxCourses} can be listed. Remove one first.");
            }

            row = new EducationCourse { BusinessId = businessId, SortOrder = count };
            db.EducationCourses.Add(row);
        }
        else
        {
            row = await db.EducationCourses.FirstOrDefaultAsync(c => c.Id == req.Id && c.BusinessId == businessId, ct);
            if (row is null)
            {
                return Outcome<EducationCourseDto>.Fail("That is no longer in your list.");
            }
        }

        var frequency = (req.FeeFrequency ?? "").Trim().ToLowerInvariant();
        var mode = (req.Mode ?? "").Trim().ToLowerInvariant();

        row.CategoryId = category.Id;
        row.Name = name;
        row.Description = Clean(req.Description, 2000);
        row.Duration = Clean(req.Duration, 80);
        row.Eligibility = Clean(req.Eligibility, 300);
        row.Fee = req.Fee;
        row.FeeFrequency = EducationKinds.Frequencies.Contains(frequency) ? frequency : "course";
        row.RegistrationFee = req.RegistrationFee;
        row.AdmissionFee = req.AdmissionFee;
        row.Seats = req.Seats;
        row.SeatsAvailable = req.SeatsAvailable;
        row.Topics = Join(req.Topics?.Select(t => (t ?? "").Replace(',', ' ')), ',', 30, 600);
        row.Mode = EducationKinds.Modes.Contains(mode) ? mode : null;
        row.Intake = Clean(req.Intake, 80);
        row.ApplicationDeadline = deadline;
        row.DocumentsRequired = Clean(req.DocumentsRequired, 600);
        row.Board = Clean(req.Board, 60);
        row.ClassLevel = Clean(req.ClassLevel, 80);

        // Only a service that really is under this category is kept as where it was added from.
        row.CatalogueServiceId = req.CatalogueServiceId is { } serviceId
            && await db.CatalogueServices.AnyAsync(s => s.Id == serviceId && s.CategoryId == category.Id, ct)
            ? serviceId
            : null;
        row.Trainers = req.Trainers;
        row.LiveProjects = req.LiveProjects;
        row.LiveProjectsNote = req.LiveProjects == true ? Clean(req.LiveProjectsNote, 400) : null;
        row.PlacementSupport = req.PlacementSupport;
        row.FeePlans = plans.Count == 0
            ? null
            : string.Join('\n', plans.Select(p =>
                $"{p.Label}\t{p.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
        // With fee options and no single fee typed, the lowest option is the "fees from" figure.
        if (row.Fee is null && plans.Count > 0)
        {
            row.Fee = plans.Min(p => p.Amount);
        }
        // Only this site's own uploads: never an address somewhere else.
        row.Photos = Join(req.Photos?.Where(u => (u ?? "").StartsWith("/uploads/", StringComparison.Ordinal)),
            '\n', MaxCoursePhotos, 1600);

        // What only a consultant's service has: the kind of help, the visa, the countries, the steps.
        var consultant = profile.ProviderType == EducationKinds.Consultant;
        var serviceKind = Clean(req.ServiceKind, 16)?.ToLowerInvariant();
        row.ServiceKind = consultant && serviceKind is not null && ServiceKinds.Contains(serviceKind) ? serviceKind : null;
        row.VisaType = consultant ? Clean(req.VisaType, 80) : null;
        row.Countries = consultant ? Join(req.Countries, '\n', 30, 600) : null;
        row.Process = consultant ? Clean(req.Process, 2000) : null;
        row.Timeline = consultant ? Clean(req.Timeline, 120) : null;

        row.IsActive = req.Active;
        row.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        await RefreshLowestFeeAsync(profile, ct);

        var batches = await db.EducationBatches.AsNoTracking()
            .Where(b => b.CourseId == row.Id)
            .OrderBy(b => b.StartDate).ThenBy(b => b.CreatedAt)
            .ToListAsync(ct);
        return Outcome<EducationCourseDto>.Ok(ToDto(row, category.Name, batches));
    }

    public async Task<string?> RemoveCourseAsync(Guid businessId, Guid courseId, CancellationToken ct)
    {
        var row = await db.EducationCourses.FirstOrDefaultAsync(c => c.Id == courseId && c.BusinessId == businessId, ct);
        if (row is null)
        {
            return "That is no longer in your list.";
        }

        db.EducationCourses.Remove(row);
        await db.SaveChangesAsync(ct);

        var profile = await db.EducationProfiles.FirstOrDefaultAsync(p => p.BusinessId == businessId, ct);
        if (profile is not null)
        {
            await RefreshLowestFeeAsync(profile, ct);
        }
        return null;
    }

    /// <summary>Keeps the "fees from" figure on the profile in step with the courses.</summary>
    private async Task RefreshLowestFeeAsync(EducationProfile profile, CancellationToken ct)
    {
        var lowest = await db.EducationCourses.AsNoTracking()
            .Where(c => c.BusinessId == profile.BusinessId && c.IsActive && c.Fee != null && c.Fee > 0)
            .OrderBy(c => c.Fee)
            .Select(c => new { c.Fee, c.FeeFrequency })
            .FirstOrDefaultAsync(ct);

        profile.MinFee = lowest?.Fee;
        profile.MinFeeFrequency = lowest?.FeeFrequency;
        await db.SaveChangesAsync(ct);
    }

    /* -------------------------------- batches ------------------------------ */

    public async Task<Outcome<EducationBatchDto>> SaveBatchAsync(
        Guid businessId, SaveEducationBatchRequest req, CancellationToken ct)
    {
        var course = await db.EducationCourses.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == req.CourseId && c.BusinessId == businessId, ct);
        if (course is null)
        {
            return Outcome<EducationBatchDto>.Fail("Choose the course this batch is for.");
        }

        var name = Clean(req.Name, 120);
        if (name is null || name.Length < 2)
        {
            return Outcome<EducationBatchDto>.Fail("Enter a name for the batch.");
        }

        DateOnly? start = null, end = null;
        if (!string.IsNullOrWhiteSpace(req.StartDate) && !Date(req.StartDate, out start))
        {
            return Outcome<EducationBatchDto>.Fail("The start date is not a date.");
        }
        if (!string.IsNullOrWhiteSpace(req.EndDate) && !Date(req.EndDate, out end))
        {
            return Outcome<EducationBatchDto>.Fail("The end date is not a date.");
        }
        if (start is not null && end is not null && end < start)
        {
            return Outcome<EducationBatchDto>.Fail("The batch cannot end before it starts.");
        }
        if (req.Capacity is < 0 or > 100_000 || req.AvailableSeats is < 0 or > 100_000)
        {
            return Outcome<EducationBatchDto>.Fail("Enter the seats as a number.");
        }
        if (req.Capacity is not null && req.AvailableSeats is not null && req.AvailableSeats > req.Capacity)
        {
            return Outcome<EducationBatchDto>.Fail("The seats left cannot be more than the seats in the batch.");
        }

        EducationBatch? row;
        if (req.Id is null)
        {
            if (await db.EducationBatches.CountAsync(b => b.CourseId == course.Id, ct) >= MaxBatchesPerCourse)
            {
                return Outcome<EducationBatchDto>.Fail($"A course can have up to {MaxBatchesPerCourse} batches.");
            }
            row = new EducationBatch { BusinessId = businessId };
            db.EducationBatches.Add(row);
        }
        else
        {
            row = await db.EducationBatches.FirstOrDefaultAsync(b => b.Id == req.Id && b.BusinessId == businessId, ct);
            if (row is null)
            {
                return Outcome<EducationBatchDto>.Fail("That batch is no longer in your list.");
            }
        }

        var mode = (req.Mode ?? "").Trim().ToLowerInvariant();

        row.CourseId = course.Id;
        row.Name = name;
        row.StartDate = start;
        row.EndDate = end;
        row.Days = Clean(req.Days, 80);
        row.Timing = Clean(req.Timing, 80);
        row.Capacity = req.Capacity;
        row.AvailableSeats = req.AvailableSeats;
        row.Mode = EducationKinds.Modes.Contains(mode) ? mode : null;
        row.Instructor = Clean(req.Instructor, 120);
        row.Location = Clean(req.Location, 160);
        row.IsActive = req.Active;

        await db.SaveChangesAsync(ct);
        return Outcome<EducationBatchDto>.Ok(ToDto(row));
    }

    public async Task<string?> RemoveBatchAsync(Guid businessId, Guid batchId, CancellationToken ct)
    {
        var row = await db.EducationBatches.FirstOrDefaultAsync(b => b.Id == batchId && b.BusinessId == businessId, ct);
        if (row is null)
        {
            return "That batch is no longer in your list.";
        }

        db.EducationBatches.Remove(row);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /* --------------------------------- staff ------------------------------- */

    private const int MaxStaff = 80;
    private const int MaxResults = 80;

    public async Task<Outcome<EducationStaffDto>> SaveStaffAsync(
        Guid businessId, SaveEducationStaffRequest req, CancellationToken ct)
    {
        var name = Clean(req.Name, 120);
        if (name is null || name.Length < 2)
        {
            return Outcome<EducationStaffDto>.Fail("Enter the person's name.");
        }
        if (req.ExperienceYears is < 0 or > 80)
        {
            return Outcome<EducationStaffDto>.Fail("Enter the years of experience as a number from 0 to 80.");
        }

        EducationStaff? row;
        if (req.Id is null)
        {
            var count = await db.EducationStaff.CountAsync(s => s.BusinessId == businessId, ct);
            if (count >= MaxStaff)
            {
                return Outcome<EducationStaffDto>.Fail($"Up to {MaxStaff} people can be listed. Remove somebody first.");
            }
            row = new EducationStaff { BusinessId = businessId, SortOrder = count };
            db.EducationStaff.Add(row);
        }
        else
        {
            row = await db.EducationStaff.FirstOrDefaultAsync(s => s.Id == req.Id && s.BusinessId == businessId, ct);
            if (row is null)
            {
                return Outcome<EducationStaffDto>.Fail("That person is no longer in your list.");
            }
        }

        row.Name = name;
        row.Designation = Clean(req.Designation, 120);
        row.Subject = Clean(req.Subject, 160);
        row.Qualification = Clean(req.Qualification, 200);
        row.ExperienceYears = req.ExperienceYears;
        row.PhotoUrl = Clean(req.PhotoUrl, 1024);

        await db.SaveChangesAsync(ct);
        return Outcome<EducationStaffDto>.Ok(ToDto(row));
    }

    public async Task<string?> RemoveStaffAsync(Guid businessId, Guid id, CancellationToken ct)
    {
        var row = await db.EducationStaff.FirstOrDefaultAsync(s => s.Id == id && s.BusinessId == businessId, ct);
        if (row is null)
        {
            return "That person is no longer in your list.";
        }

        db.EducationStaff.Remove(row);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /* -------------------------------- results ------------------------------ */

    public async Task<Outcome<EducationResultDto>> SaveResultAsync(
        Guid businessId, SaveEducationResultRequest req, CancellationToken ct)
    {
        var nextYear = DateTime.UtcNow.Year + 1;
        if (req.Year < 1990 || req.Year > nextYear)
        {
            return Outcome<EducationResultDto>.Fail($"Enter the year, from 1990 to {nextYear}.");
        }

        var exam = Clean(req.Exam, 160);
        if (exam is null || exam.Length < 2)
        {
            return Outcome<EducationResultDto>.Fail("Enter which exam or result this is, for example \"Class X (CBSE)\".");
        }
        if (req.Appeared is < 0 or > 1_000_000 || req.Passed is < 0 or > 1_000_000)
        {
            return Outcome<EducationResultDto>.Fail("Enter the number of students as numbers.");
        }
        if (req.Appeared is not null && req.Passed is not null && req.Passed > req.Appeared)
        {
            return Outcome<EducationResultDto>.Fail("The number who passed cannot be more than the number who appeared.");
        }
        if (req.PassPercent is < 0 or > 100)
        {
            return Outcome<EducationResultDto>.Fail("Enter the percentage as a number from 0 to 100.");
        }

        EducationResult? row;
        if (req.Id is null)
        {
            if (await db.EducationResults.CountAsync(r => r.BusinessId == businessId, ct) >= MaxResults)
            {
                return Outcome<EducationResultDto>.Fail($"Up to {MaxResults} results can be listed. Remove an old one first.");
            }
            row = new EducationResult { BusinessId = businessId };
            db.EducationResults.Add(row);
        }
        else
        {
            row = await db.EducationResults.FirstOrDefaultAsync(r => r.Id == req.Id && r.BusinessId == businessId, ct);
            if (row is null)
            {
                return Outcome<EducationResultDto>.Fail("That result is no longer in your list.");
            }
        }

        row.Year = req.Year;
        row.Exam = exam;
        row.Appeared = req.Appeared;
        row.Passed = req.Passed;
        // The two counts give the percentage; a typed one is kept only without them.
        row.PassPercent = req.Appeared is > 0 && req.Passed is not null
            ? Math.Round(req.Passed.Value * 100m / req.Appeared.Value, 2)
            : req.PassPercent is null ? null : Math.Round(req.PassPercent.Value, 2);
        row.TopScore = Clean(req.TopScore, 120);
        row.Note = Clean(req.Note, 400);

        await db.SaveChangesAsync(ct);
        return Outcome<EducationResultDto>.Ok(ToDto(row));
    }

    public async Task<string?> RemoveResultAsync(Guid businessId, Guid id, CancellationToken ct)
    {
        var row = await db.EducationResults.FirstOrDefaultAsync(r => r.Id == id && r.BusinessId == businessId, ct);
        if (row is null)
        {
            return "That result is no longer in your list.";
        }

        db.EducationResults.Remove(row);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /* ------------------------------- enquiries ------------------------------ */

    /// <summary>
    /// An admission enquiry to one provider. It is an ordinary enquiry — it
    /// lands in the owner's Leads with everything else — written so the owner
    /// can read at a glance who the student is and what they want.
    /// </summary>
    public async Task<Outcome<EducationEnquiryDto>> EnquireAsync(
        Guid accountId, EducationEnquiryRequest req, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking().FirstOrDefaultAsync(b => b.Id == req.BusinessId, ct);
        var profile = await db.EducationProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.BusinessId == req.BusinessId, ct);

        if (business is null || profile is null || !profile.IsPublished
            || !await OwnerVisibility.IsLiveAsync(db, req.BusinessId, ct))
        {
            return Outcome<EducationEnquiryDto>.Fail("That provider is not taking enquiries right now.");
        }
        if (business.OwnerId == accountId)
        {
            return Outcome<EducationEnquiryDto>.Fail("This is your own page.");
        }

        var student = Clean(req.StudentName, 120);
        var parent = Clean(req.ParentName, 120);
        var phone = Clean(req.Phone, 32);
        if (student is null || student.Length < 2)
        {
            return Outcome<EducationEnquiryDto>.Fail("Enter the student's name.");
        }
        if (phone is null || phone.Count(char.IsDigit) < 6)
        {
            return Outcome<EducationEnquiryDto>.Fail("Enter a phone number the provider can reach you on.");
        }

        // One unanswered enquiry per provider is enough: a second in the same
        // day tells the owner nothing new and only buries the first.
        var since = DateTimeOffset.UtcNow.AddHours(-12);
        var waiting = await db.LeadRecipients.AnyAsync(r =>
            r.BusinessId == req.BusinessId
            && r.Status == LeadStatus.New
            && r.Lead!.CustomerId == accountId
            && r.Lead.CreatedAt > since, ct);
        if (waiting)
        {
            return Outcome<EducationEnquiryDto>.Fail(
                $"You have already sent {business.TradeName} an enquiry today. They will get back to you — it is under My Education.");
        }

        EducationCourse? course = null;
        if (req.CourseId is not null)
        {
            course = await db.EducationCourses.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == req.CourseId && c.BusinessId == req.BusinessId, ct);
        }

        var qualification = Clean(req.Qualification, 160);
        var board = Clean(req.Board, 60);
        var message = Clean(req.Message, 1000);

        // "Admission" is a school's word; a tutor or a consultant is simply asked.
        var opening = profile.ProviderType == EducationKinds.Institute ? "Admission enquiry" : "Enquiry";
        var text = opening + (course is null ? "" : $" for {course.Name}") + $". Student: {student}"
                   + (parent is null ? "" : $"; parent or guardian: {parent}")
                   + (qualification is null ? "" : $"; previous qualification: {qualification}")
                   + (board is null ? "" : $"; board: {board}")
                   + ". "
                   + (message ?? "Please share the admission details, fees and timings.");

        // A lead is filed under a category. With no course chosen ("not sure
        // yet"), it goes under the first thing this provider offers.
        var categoryId = course?.CategoryId
            ?? await db.BusinessCategories.AsNoTracking()
                .Where(c => c.BusinessId == req.BusinessId)
                .OrderBy(c => c.Id)
                .Select(c => c.CategoryId)
                .FirstOrDefaultAsync(ct)
            ?? await db.EducationCourses.AsNoTracking()
                .Where(c => c.BusinessId == req.BusinessId && c.CategoryId != null)
                .OrderBy(c => c.SortOrder)
                .Select(c => c.CategoryId)
                .FirstOrDefaultAsync(ct);
        if (categoryId is null)
        {
            return Outcome<EducationEnquiryDto>.Fail(
                $"{business.TradeName} has not listed what it offers yet, so an enquiry cannot be filed. Use Contact to reach them.");
        }

        var lead = new Lead
        {
            CustomerId = accountId,
            CustomerName = parent ?? student,
            CustomerPhone = phone,
            CustomerEmail = Clean(req.Email, 256),
            CityId = profile.CityId,
            Locality = profile.Area,
            Origin = LeadOrigin.Category,
            GroupId = "education",
            CategoryId = categoryId,
            Requirement = text,
            Urgency = LeadUrgency.ThisWeek
        };
        db.Leads.Add(lead);
        db.LeadRecipients.Add(new LeadRecipient { Lead = lead, BusinessId = business.Id });
        await db.SaveChangesAsync(ct);

        push.Enqueue(new PushNote(
            business.OwnerId,
            $"New admission enquiry from {lead.CustomerName}",
            PushQueue.Preview(text),
            "/owner/leads",
            $"lead-{lead.Id}"));

        return Outcome<EducationEnquiryDto>.Ok(new EducationEnquiryDto(
            lead.Id, business.Id, business.TradeName, null, text, "new", lead.CreatedAt));
    }

    /// <summary>The signed-in user's own education enquiries, newest first, with where each stands.</summary>
    public async Task<List<EducationEnquiryDto>> MyEnquiriesAsync(Guid accountId, CancellationToken ct)
    {
        var rows = await (
                from r in db.LeadRecipients.AsNoTracking()
                join l in db.Leads.AsNoTracking() on r.LeadId equals l.Id
                join b in db.Businesses.AsNoTracking() on r.BusinessId equals b.Id
                where l.CustomerId == accountId && l.GroupId == "education"
                orderby l.CreatedAt descending
                select new
                {
                    l.Id,
                    BusinessId = b.Id,
                    b.TradeName,
                    Category = l.Category != null ? l.Category.Name : null,
                    l.Requirement,
                    r.Status,
                    l.CreatedAt
                })
            .Take(100)
            .ToListAsync(ct);

        return rows
            .Select(x => new EducationEnquiryDto(
                x.Id, x.BusinessId, x.TradeName, x.Category, x.Requirement,
                x.Status.ToString().ToLowerInvariant(), x.CreatedAt))
            .ToList();
    }

    /* --------------------------------- saved -------------------------------- */

    /// <summary>Saves a provider for the user, or takes it off their list if it was there.</summary>
    public async Task<Outcome<EducationSavedDto>> ToggleSavedAsync(
        Guid accountId, Guid businessId, CancellationToken ct)
    {
        var row = await db.SavedProviders
            .FirstOrDefaultAsync(s => s.AccountId == accountId && s.BusinessId == businessId, ct);

        if (row is not null)
        {
            db.SavedProviders.Remove(row);
            await db.SaveChangesAsync(ct);
            return Outcome<EducationSavedDto>.Ok(new EducationSavedDto(false));
        }

        if (!await db.EducationProfiles.AnyAsync(p => p.BusinessId == businessId, ct))
        {
            return Outcome<EducationSavedDto>.Fail("That provider is no longer on CorHub.");
        }
        if (await db.SavedProviders.CountAsync(s => s.AccountId == accountId, ct) >= 200)
        {
            return Outcome<EducationSavedDto>.Fail("You have saved 200 providers. Take one off your list first.");
        }

        db.SavedProviders.Add(new SavedProvider { AccountId = accountId, BusinessId = businessId });
        await db.SaveChangesAsync(ct);
        return Outcome<EducationSavedDto>.Ok(new EducationSavedDto(true));
    }

    /// <summary>The providers a user has saved that are still open to the public, most recently saved first.</summary>
    public async Task<List<EducationCardDto>> SavedAsync(Guid accountId, CancellationToken ct)
    {
        var live = OwnerVisibility.LiveBusinessIds(db);
        var ids = await (
                from s in db.SavedProviders.AsNoTracking()
                join p in db.EducationProfiles.AsNoTracking() on s.BusinessId equals p.BusinessId
                where s.AccountId == accountId && p.IsPublished && live.Contains(p.BusinessId)
                orderby s.CreatedAt descending
                select s.BusinessId)
            .ToListAsync(ct);

        return ids.Count == 0 ? [] : await CardsAsync(ids, null, ct);
    }

    /* ----------------------------- the Super Admin ---------------------------- */

    /// <summary>The lists the Super Admin keeps, by the word each is stored under.</summary>
    public static readonly string[] ListKinds =
        ["board", "exam", "facility", "country", "university", "visatype", "jobcategory", "industry"];

    /// <summary>
    /// Every education provider, published or not — the Super Admin's view,
    /// newest first. Filtering is left to the screen: there are few enough.
    /// </summary>
    public async Task<List<AdminEducationProviderDto>> AdminProvidersAsync(CancellationToken ct)
    {
        var rows = await (
                from p in db.EducationProfiles.AsNoTracking()
                join b in db.Businesses.AsNoTracking() on p.BusinessId equals b.Id
                join a in db.Accounts.AsNoTracking() on b.OwnerId equals a.Id
                orderby p.CreatedAt descending
                select new
                {
                    p,
                    b.TradeName,
                    b.Phone,
                    b.IsVerified,
                    b.RatingAvg,
                    b.RatingCount,
                    OwnerName = a.FullName,
                    OwnerEmail = a.Email
                })
            .ToListAsync(ct);

        if (rows.Count == 0)
        {
            return [];
        }

        var live = (await OwnerVisibility.LiveBusinessIds(db).ToListAsync(ct)).ToHashSet();

        var courses = await db.EducationCourses.AsNoTracking()
            .GroupBy(c => c.BusinessId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var staff = await db.EducationStaff.AsNoTracking()
            .GroupBy(s => s.BusinessId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var results = await db.EducationResults.AsNoTracking()
            .GroupBy(r => r.BusinessId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var documents = await db.BusinessDocuments.AsNoTracking()
            .GroupBy(d => d.BusinessId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var cityIds = rows.Select(r => r.p.CityId).Distinct().ToList();
        var cities = await db.Cities.AsNoTracking()
            .Where(c => cityIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        return rows.Select(r => new AdminEducationProviderDto(
            r.p.BusinessId,
            r.TradeName,
            r.OwnerName,
            r.OwnerEmail,
            r.Phone,
            r.p.ProviderType,
            r.p.Kind,
            EducationKinds.NameOf(r.p.Kind),
            cities.GetValueOrDefault(r.p.CityId),
            r.p.Area,
            r.p.IsPublished,
            r.IsVerified,
            live.Contains(r.p.BusinessId),
            courses.GetValueOrDefault(r.p.BusinessId),
            staff.GetValueOrDefault(r.p.BusinessId),
            results.GetValueOrDefault(r.p.BusinessId),
            documents.GetValueOrDefault(r.p.BusinessId),
            r.p.ViewCount,
            r.p.MinFee,
            r.p.MinFeeFrequency,
            r.p.CreatedAt,
            r.p.PublishedAt)
        {
            Rating = Shown(r.RatingAvg),
            ReviewCount = r.RatingCount
        }).ToList();
    }

    /// <summary>
    /// Takes a provider's page down, or puts it back. Putting it back asks for
    /// the same things as when the owner publishes: a page with nothing on it
    /// is not shown to anybody, whoever presses the button.
    /// </summary>
    public async Task<string?> AdminSetPublishedAsync(Guid businessId, bool publish, CancellationToken ct)
    {
        if (!await db.EducationProfiles.AnyAsync(p => p.BusinessId == businessId, ct))
        {
            return "That provider no longer has an education profile.";
        }

        return (await PublishAsync(businessId, publish, ct)).Error;
    }

    /// <summary>Every entry of every list, switched on or off, with how many providers use it.</summary>
    public async Task<List<AdminEducationOptionDto>> AdminOptionsAsync(CancellationToken ct)
    {
        var used = await db.EducationProviderOptions.AsNoTracking()
            .GroupBy(o => o.OptionId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var options = await db.EducationOptions.AsNoTracking()
            .OrderBy(o => o.Kind).ThenBy(o => o.SortOrder).ThenBy(o => o.Name)
            .ToListAsync(ct);

        var names = options.ToDictionary(o => o.Id, o => o.Name);
        return options
            .Select(o => new AdminEducationOptionDto(
                o.Id, o.Kind, o.Name, o.Icon, o.SortOrder, o.IsActive, used.GetValueOrDefault(o.Id))
            {
                ParentId = o.ParentId,
                Group = o.ParentId is null ? null : names.GetValueOrDefault(o.ParentId.Value)
            })
            .ToList();
    }

    /// <summary>Adds an entry to a list, or renames one.</summary>
    public async Task<Outcome<AdminEducationOptionDto>> SaveOptionAsync(
        SaveEducationOptionRequest req, CancellationToken ct)
    {
        var name = Clean(req.Name, 120);
        if (name is null || name.Length < 2)
        {
            return Outcome<AdminEducationOptionDto>.Fail("Enter a name of at least two letters.");
        }

        EducationOption? row;
        if (req.Id is null)
        {
            var kind = (req.Kind ?? "").Trim().ToLowerInvariant();
            if (!ListKinds.Contains(kind))
            {
                return Outcome<AdminEducationOptionDto>.Fail("Choose which list this goes in.");
            }

            var last = await db.EducationOptions
                .Where(o => o.Kind == kind)
                .Select(o => (int?)o.SortOrder)
                .MaxAsync(ct);
            row = new EducationOption { Kind = kind, SortOrder = (last ?? -1) + 1 };
            db.EducationOptions.Add(row);
        }
        else
        {
            row = await db.EducationOptions.FirstOrDefaultAsync(o => o.Id == req.Id, ct);
            if (row is null)
            {
                return Outcome<AdminEducationOptionDto>.Fail("That entry is no longer in the list.");
            }
        }

        // The same name twice in one list would be two ticks for one thing.
        var listKind = row.Kind;
        var rowId = row.Id;
        if (await db.EducationOptions.AnyAsync(o => o.Kind == listKind && o.Id != rowId && o.Name == name, ct))
        {
            return Outcome<AdminEducationOptionDto>.Fail($"\"{name}\" is already in this list.");
        }

        // A university sits under a country from the Countries list.
        string? group = null;
        if (row.Kind == "university")
        {
            if (req.ParentId is null)
            {
                // A rename that says nothing about the country leaves it where it is.
                if (row.ParentId is not null)
                {
                    var parentId = row.ParentId;
                    group = await db.EducationOptions.AsNoTracking()
                        .Where(o => o.Id == parentId)
                        .Select(o => o.Name)
                        .FirstOrDefaultAsync(ct);
                }
            }
            else
            {
                group = await db.EducationOptions.AsNoTracking()
                    .Where(o => o.Id == req.ParentId && o.Kind == "country")
                    .Select(o => o.Name)
                    .FirstOrDefaultAsync(ct);
                if (group is null)
                {
                    return Outcome<AdminEducationOptionDto>.Fail("Choose the country from the Countries list.");
                }
                row.ParentId = req.ParentId;
            }
        }

        row.Name = name;
        await db.SaveChangesAsync(ct);

        var usedBy = await db.EducationProviderOptions.CountAsync(o => o.OptionId == row.Id, ct);
        return Outcome<AdminEducationOptionDto>.Ok(
            new AdminEducationOptionDto(row.Id, row.Kind, row.Name, row.Icon, row.SortOrder, row.IsActive, usedBy)
            {
                ParentId = row.ParentId,
                Group = group
            });
    }

    /// <summary>
    /// Off takes an entry out of the forms, the filters and the public pages.
    /// Providers that ticked it keep the tick, and it shows again when it is
    /// switched back on.
    /// </summary>
    public async Task<string?> SetOptionActiveAsync(long id, bool active, CancellationToken ct)
    {
        var row = await db.EducationOptions.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (row is null)
        {
            return "That entry is no longer in the list.";
        }

        row.IsActive = active;
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Moves an entry one place up or down its list.</summary>
    public async Task<string?> MoveOptionAsync(long id, bool up, CancellationToken ct)
    {
        var row = await db.EducationOptions.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (row is null)
        {
            return "That entry is no longer in the list.";
        }

        var list = await db.EducationOptions
            .Where(o => o.Kind == row.Kind)
            .OrderBy(o => o.SortOrder).ThenBy(o => o.Name)
            .ToListAsync(ct);

        var at = list.FindIndex(o => o.Id == id);
        var to = up ? at - 1 : at + 1;
        if (to >= 0 && to < list.Count)
        {
            (list[at], list[to]) = (list[to], list[at]);
        }

        // Renumbered as a whole, so two entries can never share a place.
        for (var i = 0; i < list.Count; i++)
        {
            list[i].SortOrder = i;
        }

        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>
    /// Removes an entry nobody has ticked. One that is in use is switched off
    /// instead, so no provider silently loses something from their page.
    /// </summary>
    public async Task<string?> RemoveOptionAsync(long id, CancellationToken ct)
    {
        var row = await db.EducationOptions.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (row is null)
        {
            return "That entry is no longer in the list.";
        }

        var usedBy = await db.EducationProviderOptions.CountAsync(o => o.OptionId == id, ct);
        if (usedBy > 0)
        {
            return $"{usedBy} {(usedBy == 1 ? "provider has" : "providers have")} ticked \"{row.Name}\". "
                   + "Switch it off instead — that hides it, and the ticks come back if it is switched on again.";
        }

        var under = await db.EducationOptions.CountAsync(o => o.ParentId == id, ct);
        if (under > 0)
        {
            return $"{under} {(under == 1 ? "university is" : "universities are")} listed under \"{row.Name}\". "
                   + "Move or remove them first, or switch this off instead.";
        }

        db.EducationOptions.Remove(row);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /* -------------------------------- helpers ------------------------------ */

    private static bool Date(string text, out DateOnly? value)
    {
        var ok = DateOnly.TryParse(text, out var parsed);
        value = ok ? parsed : null;
        return ok;
    }

    /// <summary>Trimmed and cut to length; null when there is nothing left.</summary>
    private static string? Clean(string? text, int max)
    {
        var t = (text ?? "").Trim();
        return t.Length == 0 ? null : t.Length <= max ? t : t[..max];
    }

    /// <summary>A web address as somebody would type it, made into a link that opens.</summary>
    private static string? Site(string? text)
    {
        var t = Clean(text, 200);
        if (t is null)
        {
            return null;
        }
        return t.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
               || t.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? t
            : "https://" + t;
    }

    private static string? Join(IEnumerable<string?>? items, char by, int most, int max)
    {
        if (items is null)
        {
            return null;
        }

        var kept = items
            .Select(i => (i ?? "").Replace('\n', ' ').Replace('\r', ' ').Trim())
            .Where(i => i.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(most)
            .ToList();
        if (kept.Count == 0)
        {
            return null;
        }

        var joined = string.Join(by, kept);
        return joined.Length <= max ? joined : joined[..max];
    }

    private static List<string> Split(string? text, char by) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : text.Split(by, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static string? Snippet(string? text, int max)
    {
        var t = (text ?? "").Trim();
        if (t.Length == 0)
        {
            return null;
        }
        return t.Length <= max ? t : t[..max].TrimEnd() + "…";
    }

    private static IEnumerable<long> Ids(string? csv) =>
        (csv ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => long.TryParse(s, out var id) ? id : 0)
            .Where(id => id > 0)
            .Distinct()
            .Take(12);

    private static IEnumerable<string> Words(string? text) =>
        (text ?? "")
            .Split([' ', ',', '/', '-'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(w => w.Length >= 2)
            .Select(w => w.Length <= 40 ? w : w[..40])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(4);

    /// <summary>Straight-line distance between two places on the map, in kilometres.</summary>
    private static double Km(double lat1, double lng1, double lat2, double lng2)
    {
        const double EarthRadiusKm = 6371;
        static double Rad(double deg) => deg * Math.PI / 180;

        var dLat = Rad(lat2 - lat1);
        var dLng = Rad(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return EarthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }
}
