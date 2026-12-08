using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="IServiceListingService"/>
public class ServiceListingService(
    EstateHubContext db,
    MediaStorageOptions? media = null,
    PushQueue? push = null) : IServiceListingService
{
    /// <summary>Everything a listing needs to render, in one query.</summary>
    private IQueryable<ServiceListing> Full => db.ServiceListings
        .Include(l => l.Business)
        .Include(l => l.Category)
        .Include(l => l.Service)
        .Include(l => l.City)
        .Include(l => l.Images)
        .Include(l => l.Highlights)
        .Include(l => l.Localities)
        .AsSplitQuery();

    /* -------------------------------- reading ------------------------------ */

    public async Task<IReadOnlyList<ServiceListingDto>> BrowseAsync(
        string? groupId,
        string? categoryId,
        string? cityId,
        long? serviceId,
        CancellationToken ct,
        string? q = null)
    {
        // Approved by an administrator AND still offered by the owner. A
        // pending or withdrawn listing must never reach a user.
        // ...and the owner's trial or paid plan is still running.
        var liveOwners = OwnerVisibility.LiveBusinessIds(db);
        var query = Full.AsNoTracking()
            .Where(l => l.Status == ModerationStatus.Approved && l.State == ListingState.Live)
            .Where(l => liveOwners.Contains(l.BusinessId));

        // A group the administrator has stopped is off the site for users. The
        // owners' own listings stay untouched and come back when it restarts.
        var stopped = (await GroupSwitch.StoppedAsync(db, ct)).ToList();
        if (stopped.Count > 0)
        {
            query = query.Where(l => !stopped.Contains(l.GroupId));
        }

        // ...and so is a single category or service stopped inside a running group.
        var stops = await GroupSwitch.StoppedCatalogueAsync(db, ct);
        if (stops.Categories.Count > 0)
        {
            var cats = stops.Categories.ToList();
            query = query.Where(l => !cats.Contains(l.CategoryId));
        }
        if (stops.Services.Count > 0)
        {
            var svcs = stops.Services.ToList();
            query = query.Where(l => !svcs.Contains(l.ServiceId));
        }

        if (!string.IsNullOrWhiteSpace(groupId))
        {
            query = query.Where(l => l.GroupId == groupId);
        }
        if (!string.IsNullOrWhiteSpace(categoryId))
        {
            query = query.Where(l => l.CategoryId == categoryId);
        }
        if (!string.IsNullOrWhiteSpace(cityId))
        {
            query = query.Where(l => l.CityId == cityId);
        }
        if (serviceId is not null)
        {
            query = query.Where(l => l.ServiceId == serviceId);
        }

        // The search box: every word must appear somewhere — the title, the
        // description, the service, its category or the business name — so
        // "ac repair kondapur" narrows rather than widens.
        foreach (var word in (q ?? "")
                     .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                     .Take(6))
        {
            var w = word;
            query = query.Where(l =>
                l.Title.Contains(w) ||
                l.Description.Contains(w) ||
                (l.Service != null && l.Service.Name.Contains(w)) ||
                (l.Category != null && l.Category.Name.Contains(w)) ||
                (l.Business != null && l.Business.TradeName.Contains(w)) ||
                l.Localities.Any(x => x.Name.Contains(w)));
        }

        var rows = await query.OrderByDescending(l => l.CreatedAt).ToListAsync(ct);
        return rows.Select(l => l.ToDto()).ToList();
    }

    public async Task<ServiceListingDto?> GetAsync(
        Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var row = await Full.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        var public_ = row.Status == ModerationStatus.Approved
                      && row.State == ListingState.Live
                      && !await GroupSwitch.IsStoppedAsync(db, row.GroupId, ct)
                      && !(await GroupSwitch.StoppedCatalogueAsync(db, ct)).Covers(row.CategoryId, row.ServiceId)
                      && await OwnerVisibility.IsLiveAsync(db, row.BusinessId, ct);
        if (!public_ && !isSuperAdmin && row.BusinessId != businessId)
        {
            return null;
        }

        return row.ToDto();
    }

    public async Task<IReadOnlyList<ServiceListingDto>> MineAsync(Guid businessId, CancellationToken ct)
    {
        var rows = await Full.AsNoTracking()
            .Where(l => l.BusinessId == businessId)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync(ct);

        return rows.Select(l => l.ToDto()).ToList();
    }

    public async Task<IReadOnlyList<CategoryCountDto>> CountsByCategoryAsync(
        string groupId, string? cityId, CancellationToken ct)
    {
        var liveOwners = OwnerVisibility.LiveBusinessIds(db);
        var live = db.ServiceListings
            .Where(l => l.GroupId == groupId
                        && l.Status == ModerationStatus.Approved
                        && l.State == ListingState.Live
                        && liveOwners.Contains(l.BusinessId));

        // A stopped group shows nothing to users, so it counts nothing either.
        if (await GroupSwitch.IsStoppedAsync(db, groupId, ct))
        {
            live = live.Where(l => false);
        }

        // Nor does a category or service stopped on its own.
        var stops = await GroupSwitch.StoppedCatalogueAsync(db, ct);
        if (stops.Categories.Count > 0)
        {
            var cats = stops.Categories.ToList();
            live = live.Where(l => !cats.Contains(l.CategoryId));
        }
        if (stops.Services.Count > 0)
        {
            var svcs = stops.Services.ToList();
            live = live.Where(l => !svcs.Contains(l.ServiceId));
        }

        if (!string.IsNullOrWhiteSpace(cityId))
        {
            live = live.Where(l => l.CityId == cityId);
        }

        var tallies = await live
            .GroupBy(l => l.CategoryId)
            .Select(g => new
            {
                CategoryId = g.Key,
                Listings = g.Count(),
                Businesses = g.Select(l => l.BusinessId).Distinct().Count()
            })
            .ToListAsync(ct);

        // Every category of the group is returned, including the empty ones —
        // a browse screen has to show a category before anyone has listed in it.
        var categories = await db.ServiceCategories
            .Where(c => c.GroupId == groupId)
            .OrderBy(c => c.SortOrder)
            .Select(c => new { c.Id, c.Name, c.Icon })
            .AsNoTracking()
            .ToListAsync(ct);

        return categories
            .Select(c =>
            {
                var t = tallies.FirstOrDefault(x => x.CategoryId == c.Id);
                return new CategoryCountDto(c.Id, c.Name, c.Icon, t?.Listings ?? 0, t?.Businesses ?? 0);
            })
            .ToList();
    }

    /* -------------------------------- writing ------------------------------ */

    public async Task<Result<ServiceListingDto>> CreateAsync(
        CreateServiceListingRequest req, Guid businessId, CancellationToken ct)
    {
        var check = await ValidateAsync(
            req.CategoryId, req.ServiceId, req.Title, req.Description,
            req.CityId, req.Pricing, req.Price, req.Images, ct);

        if (check is not null)
        {
            return Result<ServiceListingDto>.Invalid(check);
        }

        var category = await db.ServiceCategories.AsNoTracking()
            .FirstAsync(c => c.Id == req.CategoryId, ct);

        // Nothing new goes under a group, category or service CorHub has stopped.
        if (await GroupSwitch.IsStoppedAsync(db, category.GroupId, ct)
            || (await GroupSwitch.StoppedCatalogueAsync(db, ct)).Covers(category.Id, req.ServiceId))
        {
            return Result<ServiceListingDto>.Invalid(
                "CorHub has paused this service for now, so nothing new can be listed under it.");
        }

        var listing = new ServiceListing
        {
            BusinessId = businessId,
            GroupId = category.GroupId,
            CategoryId = category.Id,
            ServiceId = req.ServiceId,
            Title = req.Title.Trim(),
            Description = req.Description.Trim(),
            Pricing = Enum.Parse<PriceType>(req.Pricing, ignoreCase: true),
            PriceUnit = Blank(req.PriceUnit),
            CityId = req.CityId,
            Lat = req.Lat,
            Lng = req.Lng,
            // No approval step: what an owner lists is live straight away.
            Status = ModerationStatus.Approved,
            ReviewedAt = DateTimeOffset.UtcNow,
            State = ListingState.Live
        };
        listing.Price = listing.Pricing == PriceType.Quote ? null : req.Price;

        if (AdvanceProblem(req.AdvanceAmount) is { } badAdvance)
        {
            return Result<ServiceListingDto>.Invalid(badAdvance);
        }
        listing.AdvanceAmount = Advance(req.AdvanceAmount);

        Fill(listing, req.Images, req.Highlights, req.Localities);

        db.ServiceListings.Add(listing);
        await db.SaveChangesAsync(ct);

        // Live straight away, so the people browsing that city hear about it.
        await NewListing.AnnounceAsync(
            db, push, businessId, listing.CityId, "service", listing.Title, $"/service/{listing.Id}", ct);

        var saved = await Full.AsNoTracking().FirstAsync(l => l.Id == listing.Id, ct);
        return Result<ServiceListingDto>.Success(saved.ToDto());
    }

    public async Task<Result<ServiceListingDto>> UpdateAsync(
        UpdateServiceListingRequest req, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var listing = await Full.FirstOrDefaultAsync(l => l.Id == req.ListingId, ct);
        if (listing is null)
        {
            return Result<ServiceListingDto>.NotFound("That listing no longer exists.");
        }
        if (!isSuperAdmin && listing.BusinessId != businessId)
        {
            return Result<ServiceListingDto>.Forbidden("That listing belongs to another business.");
        }

        var check = await ValidateAsync(
            req.CategoryId, req.ServiceId, req.Title, req.Description,
            req.CityId, req.Pricing, req.Price, req.Images, ct);

        if (check is not null)
        {
            return Result<ServiceListingDto>.Invalid(check);
        }

        var category = await db.ServiceCategories.AsNoTracking()
            .FirstAsync(c => c.Id == req.CategoryId, ct);

        listing.GroupId = category.GroupId;
        listing.CategoryId = category.Id;
        listing.ServiceId = req.ServiceId;
        listing.Title = req.Title.Trim();
        listing.Description = req.Description.Trim();
        listing.Pricing = Enum.Parse<PriceType>(req.Pricing, ignoreCase: true);
        listing.Price = listing.Pricing == PriceType.Quote ? null : req.Price;
        listing.PriceUnit = Blank(req.PriceUnit);
        listing.CityId = req.CityId;
        listing.Lat = req.Lat;
        listing.Lng = req.Lng;
        listing.UpdatedAt = DateTimeOffset.UtcNow;

        if (AdvanceProblem(req.AdvanceAmount) is { } badAdvance)
        {
            return Result<ServiceListingDto>.Invalid(badAdvance);
        }
        // Bookings already made keep the advance they were made with.
        listing.AdvanceAmount = Advance(req.AdvanceAmount);

        // No approval step: an owner's edit is live straight away.
        listing.Status = ModerationStatus.Approved;
        listing.RejectionReason = null;

        var oldMedia = listing.Images.Select(i => i.MediaId).ToList();

        db.ServiceListingImages.RemoveRange(listing.Images);
        db.ServiceListingHighlights.RemoveRange(listing.Highlights);
        db.ServiceListingLocalities.RemoveRange(listing.Localities);
        listing.Images.Clear();
        listing.Highlights.Clear();
        listing.Localities.Clear();

        Fill(listing, req.Images, req.Highlights, req.Localities);

        await db.SaveChangesAsync(ct);

        // Photos the owner took off are no longer needed on disk.
        await MediaCleanup.PurgeUnusedAsync(db, media, oldMedia, listing.BusinessId, ct);

        var saved = await Full.AsNoTracking().FirstAsync(l => l.Id == listing.Id, ct);
        return Result<ServiceListingDto>.Success(saved.ToDto());
    }

    public async Task<Result<ServiceListingDto>> SetStateAsync(
        Guid id, ListingState state, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var listing = await Full.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (listing is null)
        {
            return Result<ServiceListingDto>.NotFound("That listing no longer exists.");
        }
        if (!isSuperAdmin && listing.BusinessId != businessId)
        {
            return Result<ServiceListingDto>.Forbidden("That listing belongs to another business.");
        }

        // A service is offered or it is not. Sold and Rented belong to property.
        if (state is not (ListingState.Live or ListingState.Removed))
        {
            return Result<ServiceListingDto>.Invalid(
                "A service can only be offered or removed — it is not sold or rented.");
        }

        listing.State = state;
        listing.StateChangedAt = DateTimeOffset.UtcNow;
        listing.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(l => l.Id == id, ct);
        return Result<ServiceListingDto>.Success(saved.ToDto());
    }

    public async Task<Result<bool>> DeleteAsync(
        Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var listing = await db.ServiceListings.FindAsync([id], ct);
        if (listing is null)
        {
            return Result<bool>.NotFound("That listing no longer exists.");
        }
        if (!isSuperAdmin && listing.BusinessId != businessId)
        {
            return Result<bool>.Forbidden("That listing belongs to another business.");
        }

        // Conversations about it are kept and detached, not deleted: a customer
        // wrote those, and the owner may still need to answer.
        await db.MessageThreads
            .Where(t => t.ListingId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ListingId, (Guid?)null), ct);

        var photos = await db.ServiceListingImages
            .Where(i => i.ListingId == id)
            .Select(i => i.MediaId)
            .ToListAsync(ct);

        db.ServiceListings.Remove(listing);
        await db.SaveChangesAsync(ct);

        // The listing's photographs go with it, unless something else uses them.
        await MediaCleanup.PurgeUnusedAsync(db, media, photos, listing.BusinessId, ct);
        return Result<bool>.Success(true);
    }

    /* ------------------------------ moderation ----------------------------- */

    public async Task<IReadOnlyList<ServiceListingDto>> ForReviewAsync(
        string? status, string? groupId, string? term, CancellationToken ct)
    {
        var query = Full.AsNoTracking();

        if (Enum.TryParse<ModerationStatus>(status, ignoreCase: true, out var wanted))
        {
            query = query.Where(l => l.Status == wanted);
        }
        if (!string.IsNullOrWhiteSpace(groupId))
        {
            query = query.Where(l => l.GroupId == groupId);
        }
        if (!string.IsNullOrWhiteSpace(term))
        {
            var q = term.Trim();
            query = query.Where(l =>
                EF.Functions.Like(l.Title, $"%{q}%") ||
                EF.Functions.Like(l.Business!.TradeName, $"%{q}%") ||
                EF.Functions.Like(l.Category!.Name, $"%{q}%"));
        }

        // Pending first: the queue exists to be cleared.
        var rows = await query
            .OrderBy(l => l.Status == ModerationStatus.Pending ? 0 : 1)
            .ThenByDescending(l => l.CreatedAt)
            .ToListAsync(ct);

        return rows.Select(r => r.ToDto()).ToList();
    }

    public async Task<Result<ServiceListingDto>> ModerateAsync(
        Guid id, ModerationStatus status, string? reason, Guid actorId, CancellationToken ct)
    {
        var problem = Moderation.Problem(status, reason);
        if (problem is not null)
        {
            return Result<ServiceListingDto>.Invalid(problem);
        }

        var row = await db.ServiceListings.FindAsync([id], ct);
        if (row is null)
        {
            return Result<ServiceListingDto>.NotFound("That listing no longer exists.");
        }

        Moderation.Apply(db, row, ModeratedEntity.ServiceListing, id, status, reason, actorId);
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(l => l.Id == id, ct);
        return Result<ServiceListingDto>.Success(saved.ToDto());
    }

    public Task<ModerationCountsDto> ModerationCountsAsync(Guid businessId, CancellationToken ct) =>
        Moderation.CountAsync(db.ServiceListings.Where(l => l.BusinessId == businessId), ct);

    /* -------------------------------- helpers ------------------------------ */

    /// <summary>Returns the reason a listing is unusable, or null when it is fine.</summary>
    private async Task<string?> ValidateAsync(
        string categoryId,
        long serviceId,
        string title,
        string description,
        string cityId,
        string pricing,
        decimal? price,
        List<string>? images,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length < 6)
        {
            return "Give the listing a title of at least six characters.";
        }
        if (string.IsNullOrWhiteSpace(description) || description.Trim().Length < 20)
        {
            return "Describe what you actually do — at least a couple of sentences.";
        }
        if (!await db.ServiceCategories.AnyAsync(c => c.Id == categoryId, ct))
        {
            return "No such category.";
        }
        if (!await db.CatalogueServices.AnyAsync(s => s.Id == serviceId && s.CategoryId == categoryId, ct))
        {
            return "That service does not belong to that category.";
        }
        if (!await db.Cities.AnyAsync(c => c.Id == cityId, ct))
        {
            return "No such city.";
        }
        if (!Enum.TryParse<PriceType>(pricing, ignoreCase: true, out var type))
        {
            return "Pricing must be 'fixed', 'from' or 'quote'.";
        }
        if (type != PriceType.Quote && (price is null || price <= 0))
        {
            return "Enter a price, or set pricing to 'quote'.";
        }
        if (images is null || images.Count == 0)
        {
            return "Add at least one photograph — listings without photos are skipped.";
        }
        if (images.Count > 8)
        {
            return "Eight photographs is the most a listing can carry.";
        }
        return null;
    }

    /// <summary>Attaches photographs, selling points and areas covered.</summary>
    private static void Fill(
        ServiceListing listing,
        List<string> images,
        List<string>? highlights,
        List<string>? localities)
    {
        var order = 0;
        foreach (var url in images.Where(u => !string.IsNullOrWhiteSpace(u)))
        {
            // An upload from this API is kept as /uploads/... with its media
            // id, even when the screen sent it back with the API's address in
            // front; anything else is an outside URL and stored as given.
            var (stored, mediaId) = MediaCleanup.Normalise(url);
            listing.Images.Add(new ServiceListingImage
            {
                Url = stored,
                MediaId = mediaId,
                SortOrder = order++
            });
        }

        order = 0;
        foreach (var text in (highlights ?? []).Where(h => !string.IsNullOrWhiteSpace(h)).Take(6))
        {
            listing.Highlights.Add(new ServiceListingHighlight { Text = text.Trim(), SortOrder = order++ });
        }

        foreach (var name in (localities ?? [])
                     .Where(l => !string.IsNullOrWhiteSpace(l))
                     .Select(l => l.Trim())
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            listing.Localities.Add(new ServiceListingLocality { Name = name });
        }
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    /// <summary>The most an advance can be. A UPI payment tops out around here anyway.</summary>
    private const decimal MaxAdvance = 100000m;

    private static string? AdvanceProblem(decimal? amount) =>
        amount is < 0
            ? "The advance cannot be less than zero."
            : amount > MaxAdvance
                ? $"The advance cannot be more than ₹{MaxAdvance:N0}."
                : null;

    /// <summary>Whole paise, and nothing at all rather than a zero.</summary>
    private static decimal? Advance(decimal? amount) =>
        amount is > 0 ? Math.Round(amount.Value, 2) : null;
}

/// <summary>
/// Which service groups the administrator has stopped. The switch lives in
/// platform_setting as "group.{id}.enabled"; absent or anything but "false"
/// means running — the same reading the platform screen uses.
/// </summary>
public static class GroupSwitch
{
    /// <summary>Rooms by the bed sit in the home-services group.</summary>
    public const string RoomsGroup = "home";

    public static async Task<IReadOnlyList<string>> StoppedAsync(EstateHubContext db, CancellationToken ct)
    {
        var keys = await db.PlatformSettings.AsNoTracking()
            .Where(s => s.Key.StartsWith("group.") && s.Key.EndsWith(".enabled") && s.Value == "false")
            .Select(s => s.Key)
            .ToListAsync(ct);

        return keys
            .Select(k => k.Substring("group.".Length, k.Length - "group.".Length - ".enabled".Length))
            .Where(id => id.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static async Task<bool> IsStoppedAsync(EstateHubContext db, string? groupId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(groupId))
        {
            return false;
        }

        var key = $"group.{groupId.ToLowerInvariant()}.enabled";
        return await db.PlatformSettings.AsNoTracking()
            .AnyAsync(s => s.Key == key && s.Value == "false", ct);
    }

    /* ------------- one category or one service at a time (16 Nov 2026) ------------- */

    /// <summary>The Room Sharing & PG category: rooms let by the bed.</summary>
    public const string RoomsCategory = "room-sharing";

    public static string CategoryKey(string categoryId) => $"category.{categoryId.ToLowerInvariant()}.enabled";

    public static string ServiceKey(long serviceId) => $"service.{serviceId}.enabled";

    /// <summary>One of the three Education categories, stopped as a whole.</summary>
    public static string EduTrackKey(string track) => $"edutrack.{track.ToLowerInvariant()}.enabled";

    /// <summary>
    /// What the Super Admin has stopped inside a group: whole categories, and
    /// single services. Kept in platform_setting the same way as the groups —
    /// "category.{id}.enabled" and "service.{id}.enabled" — absent means running.
    /// </summary>
    public sealed record CatalogueStops(HashSet<string> Categories, HashSet<long> Services)
    {
        /// <summary>Education categories stopped as a whole (schools / training / abroad). Their categories are in <see cref="Categories"/> too.</summary>
        public HashSet<string> EduTracks { get; init; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Categories the Super Admin stopped one by one, without the ones a stopped Education category adds.</summary>
        public HashSet<string> OwnCategories { get; init; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>True when the category, or the one service, is stopped.</summary>
        public bool Covers(string? categoryId, long? serviceId) =>
            (categoryId is not null && Categories.Contains(categoryId))
            || (serviceId is not null && Services.Contains(serviceId.Value));
    }

    public static async Task<CatalogueStops> StoppedCatalogueAsync(EstateHubContext db, CancellationToken ct)
    {
        var keys = await db.PlatformSettings.AsNoTracking()
            .Where(s => (s.Key.StartsWith("category.") || s.Key.StartsWith("service.") || s.Key.StartsWith("edutrack."))
                        && s.Key.EndsWith(".enabled") && s.Value == "false")
            .Select(s => s.Key)
            .ToListAsync(ct);

        var categories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var services = new HashSet<long>();
        var tracks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var k in keys)
        {
            var middle = k[(k.IndexOf('.') + 1)..^".enabled".Length];
            if (k.StartsWith("category."))
            {
                categories.Add(middle);
            }
            else if (k.StartsWith("edutrack."))
            {
                if (EducationTracks.Known(middle) is { } t)
                {
                    tracks.Add(t);
                }
            }
            else if (long.TryParse(middle, out var id))
            {
                services.Add(id);
            }
        }
        var own = new HashSet<string>(categories, StringComparer.OrdinalIgnoreCase);

        // A stopped Education category (27 Nov 2026) stops every catalogue
        // category in its sections. Kept as its own switch, so starting it again
        // brings back exactly what was running before.
        if (tracks.Count > 0)
        {
            var sections = EducationTracks.All.Where(t => tracks.Contains(t.Id)).SelectMany(t => t.Sections).ToList();
            var inTracks = await db.ServiceCategories.AsNoTracking()
                .Where(c => c.GroupId == FiveGroups.Education && sections.Contains(c.Section!.Name))
                .Select(c => c.Id)
                .ToListAsync(ct);
            categories.UnionWith(inTracks);
        }

        return new CatalogueStops(categories, services) { EduTracks = tracks, OwnCategories = own };
    }

    /* ------------------- properties for sale and for rent ------------------- */

    /// <summary>Catalogue categories whose services are listed as properties, and the side of the market each is.</summary>
    private static readonly (string CategoryId, ListingType Listing)[] PropertyCategories =
    [
        ("buy-sell", ListingType.Sale),
        ("rent", ListingType.Rent),
    ];

    /// <summary>
    /// Which kind of property a catalogue service is listed as — the same
    /// reading the owner's "Add a listing" popup uses: offices and co-working
    /// are co-working spaces, plots, land and commercial property are sites,
    /// everything else is a house or flat.
    /// </summary>
    public static PropertyCategory PropertyKindOf(string serviceName)
    {
        var s = serviceName.ToLowerInvariant();
        if (s.Contains("co-working") || s.Contains("office"))
        {
            return PropertyCategory.Coworking;
        }
        return s.Contains("plot") || s.Contains("land") || s.Contains("commercial")
            ? PropertyCategory.Site
            : PropertyCategory.House;
    }

    /// <summary>
    /// The kinds of property users must not see and owners cannot add: every
    /// kind while Property & Construction is stopped; a whole side of the
    /// market while Property for Sale or Property Rentals is stopped; and one
    /// kind once every service that lists it is stopped (all of "Plots and
    /// land for sale", "Agricultural land" and "Commercial property for sale"
    /// stops sites for sale).
    /// </summary>
    public static async Task<HashSet<(PropertyCategory Kind, ListingType Listing)>> StoppedPropertyKindsAsync(
        EstateHubContext db, CancellationToken ct)
    {
        var all = Enum.GetValues<PropertyCategory>()
            .SelectMany(k => Enum.GetValues<ListingType>().Select(l => (k, l)))
            .ToList();

        if (await IsStoppedAsync(db, RoomsGroup, ct))
        {
            return all.ToHashSet();
        }

        var stops = await StoppedCatalogueAsync(db, ct);
        if (stops.Categories.Count == 0 && stops.Services.Count == 0)
        {
            return [];
        }

        var catIds = PropertyCategories.Select(p => p.CategoryId).ToList();
        var services = await db.CatalogueServices.AsNoTracking()
            .Where(s => catIds.Contains(s.CategoryId))
            .Select(s => new { s.Id, s.CategoryId, s.Name })
            .ToListAsync(ct);

        var stopped = new HashSet<(PropertyCategory, ListingType)>();
        foreach (var (categoryId, listing) in PropertyCategories)
        {
            var mine = services.Where(s => s.CategoryId == categoryId).ToList();
            foreach (var kind in Enum.GetValues<PropertyCategory>())
            {
                var mapped = mine.Where(s => PropertyKindOf(s.Name) == kind).ToList();
                var off = stops.Categories.Contains(categoryId)
                          || (mapped.Count > 0 && mapped.All(s => stops.Services.Contains(s.Id)));
                if (off)
                {
                    stopped.Add((kind, listing));
                }
            }
        }
        return stopped;
    }

    /// <summary>Rooms are off the site while Property is stopped, or Room Sharing & PG on its own.</summary>
    public static async Task<bool> RoomsStoppedAsync(EstateHubContext db, CancellationToken ct) =>
        await IsStoppedAsync(db, RoomsGroup, ct)
        || (await StoppedCatalogueAsync(db, ct)).Categories.Contains(RoomsCategory);

}
