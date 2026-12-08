using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="IPropertyService"/>
public class PropertyService(EstateHubContext db, PushQueue? push = null) : IPropertyService
{
    /// <summary>Everything a property needs to render, in one query.</summary>
    private IQueryable<Property> Full => db.Properties
        .Include(p => p.Business)
        .Include(p => p.City)
        .Include(p => p.Amenities)
        .Include(p => p.Images)
        .Include(p => p.Documents)
        .AsSplitQuery();

    /* -------------------------------- reading ------------------------------ */

    public async Task<IReadOnlyList<PropertyDto>> BrowseAsync(
        string? category,
        string? listing,
        string? cityId,
        string? term,
        CancellationToken ct)
    {
        // Approved by an administrator AND still on the market. Something sold
        // or withdrawn stays in the owner's book but leaves the listings.
        // ...and only while the owner's trial or paid plan is running.
        var liveOwners = OwnerVisibility.LiveBusinessIds(db);
        var query = Full.AsNoTracking()
            .Where(p => p.Status == ModerationStatus.Approved && p.State == ListingState.Live)
            .Where(p => liveOwners.Contains(p.BusinessId));

        // Kinds of property the Super Admin has stopped on Service control.
        query = WithoutStopped(query, await GroupSwitch.StoppedPropertyKindsAsync(db, ct));

        if (Enum.TryParse<PropertyCategory>(category, ignoreCase: true, out var cat))
        {
            query = query.Where(p => p.Category == cat);
        }
        if (Enum.TryParse<ListingType>(listing, ignoreCase: true, out var type))
        {
            query = query.Where(p => p.Listing == type);
        }
        if (!string.IsNullOrWhiteSpace(cityId))
        {
            query = query.Where(p => p.CityId == cityId);
        }
        if (!string.IsNullOrWhiteSpace(term))
        {
            var q = term.Trim();
            query = query.Where(p =>
                EF.Functions.Like(p.Title, $"%{q}%") ||
                (p.Locality != null && EF.Functions.Like(p.Locality, $"%{q}%")));
        }

        var rows = await query.OrderByDescending(p => p.CreatedAt).ToListAsync(ct);
        return rows.Select(p => p.ToDto()).ToList();
    }

    public async Task<PropertyDto?> GetAsync(
        Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var row = await Full.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        var open = row.Status == ModerationStatus.Approved
                   && row.State == ListingState.Live
                   && !(await GroupSwitch.StoppedPropertyKindsAsync(db, ct)).Contains((row.Category, row.Listing))
                   && await OwnerVisibility.IsLiveAsync(db, row.BusinessId, ct);
        return !open && !isSuperAdmin && row.BusinessId != businessId ? null : row.ToDto();
    }

    /// <summary>Leaves out every kind of property in the stopped set.</summary>
    private static IQueryable<Property> WithoutStopped(
        IQueryable<Property> query, HashSet<(PropertyCategory Kind, ListingType Listing)> stopped)
    {
        foreach (var (kind, listing) in stopped)
        {
            query = query.Where(p => !(p.Category == kind && p.Listing == listing));
        }
        return query;
    }

    public async Task<IReadOnlyList<PropertyDto>> MineAsync(
        Guid businessId, ListingState? state, CancellationToken ct)
    {
        var query = Full.AsNoTracking().Where(p => p.BusinessId == businessId);

        if (state is not null)
        {
            query = query.Where(p => p.State == state);
        }

        var rows = await query.OrderByDescending(p => p.CreatedAt).ToListAsync(ct);
        return rows.Select(p => p.ToDto()).ToList();
    }

    public async Task<StateCountsDto> CountsAsync(Guid businessId, CancellationToken ct)
    {
        var byState = await db.Properties
            .Where(p => p.BusinessId == businessId)
            .GroupBy(p => p.State)
            .Select(g => new { State = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        int n(ListingState s) => byState.FirstOrDefault(x => x.State == s)?.Count ?? 0;

        return new StateCountsDto(
            n(ListingState.Live),
            n(ListingState.Sold),
            n(ListingState.Rented),
            n(ListingState.Removed),
            byState.Sum(x => x.Count));
    }

    public async Task<IReadOnlyList<CategoryCountDto>> PublicCountsAsync(
        string? cityId, CancellationToken ct)
    {
        var liveOwners = OwnerVisibility.LiveBusinessIds(db);
        var live = db.Properties
            .Where(p => p.Status == ModerationStatus.Approved && p.State == ListingState.Live)
            .Where(p => liveOwners.Contains(p.BusinessId));

        live = WithoutStopped(live, await GroupSwitch.StoppedPropertyKindsAsync(db, ct));

        if (!string.IsNullOrWhiteSpace(cityId))
        {
            live = live.Where(p => p.CityId == cityId);
        }

        var tallies = await live
            .GroupBy(p => p.Category)
            .Select(g => new
            {
                Category = g.Key,
                Count = g.Count(),
                Businesses = g.Select(p => p.BusinessId).Distinct().Count()
            })
            .ToListAsync(ct);

        // Every category is returned, including the empty ones — a browse
        // screen has to show a category before anyone has listed in it.
        return Enum.GetValues<PropertyCategory>()
            .Select(c =>
            {
                var t = tallies.FirstOrDefault(x => x.Category == c);
                var id = c.ToString().ToLowerInvariant();
                return new CategoryCountDto(id, Label(c), Icon(c), t?.Count ?? 0, t?.Businesses ?? 0);
            })
            .ToList();
    }

    /* -------------------------------- writing ------------------------------ */

    public async Task<Result<PropertyDto>> CreateAsync(
        CreatePropertyRequest req, Guid businessId, CancellationToken ct)
    {
        var parsed = await ParseAsync(
            req.Category, req.Listing, req.Title, req.Price, req.CityId, req.Images, ct);

        if (parsed.Error is not null)
        {
            return Result<PropertyDto>.Invalid(parsed.Error);
        }
        if ((await GroupSwitch.StoppedPropertyKindsAsync(db, ct)).Contains((parsed.Category, parsed.Listing)))
        {
            return Result<PropertyDto>.Invalid(
                "CorHub has paused this kind of property for now, so nothing new can be listed under it.");
        }

        var row = new Property
        {
            BusinessId = businessId,
            Title = req.Title.Trim(),
            Category = parsed.Category,
            Listing = parsed.Listing,
            Price = req.Price,
            Locality = Blank(req.Locality),
            CityId = req.CityId,
            Lat = req.Lat,
            Lng = req.Lng,
            Area = req.Area,
            AreaUnit = ParseUnit(req.AreaUnit),
            Beds = req.Beds,
            Baths = req.Baths,
            Furnishing = Blank(req.Furnishing),
            Facing = Blank(req.Facing),
            Approval = Blank(req.Approval),
            Seats = req.Seats,
            Description = Blank(req.Description),
            // No approval step: what an owner uploads is live straight away.
            Status = ModerationStatus.Approved,
            ReviewedAt = DateTimeOffset.UtcNow,
            State = ListingState.Live
        };

        Fill(row, req.Amenities, req.Images);
        FillDocuments(row, req.Documents);

        db.Properties.Add(row);
        await db.SaveChangesAsync(ct);

        // Live straight away, so the people browsing that city hear about it.
        await NewListing.AnnounceAsync(
            db, push, businessId, row.CityId, "property", row.Title, $"/property/{row.Id}", ct);

        var saved = await Full.AsNoTracking().FirstAsync(p => p.Id == row.Id, ct);
        return Result<PropertyDto>.Success(saved.ToDto());
    }

    public async Task<Result<PropertyDto>> UpdateAsync(
        UpdatePropertyRequest req, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var row = await Full.FirstOrDefaultAsync(p => p.Id == req.PropertyId, ct);
        if (row is null)
        {
            return Result<PropertyDto>.NotFound("That property no longer exists.");
        }
        if (!isSuperAdmin && row.BusinessId != businessId)
        {
            return Result<PropertyDto>.Forbidden("That property belongs to another business.");
        }

        var parsed = await ParseAsync(
            req.Category, req.Listing, req.Title, req.Price, req.CityId, req.Images, ct);

        if (parsed.Error is not null)
        {
            return Result<PropertyDto>.Invalid(parsed.Error);
        }

        // Changing what it is listed as would strand a closed deal: a sale
        // marked sold cannot quietly become a rental.
        if (row.State is ListingState.Sold or ListingState.Rented && parsed.Listing != row.Listing)
        {
            return Result<PropertyDto>.Invalid(
                "This is already closed, so it cannot be switched between sale and rent. " +
                "Put it back on the market first.");
        }

        row.Title = req.Title.Trim();
        row.Category = parsed.Category;
        row.Listing = parsed.Listing;
        row.Price = req.Price;
        row.Locality = Blank(req.Locality);
        row.CityId = req.CityId;
        row.Lat = req.Lat;
        row.Lng = req.Lng;
        row.Area = req.Area;
        row.AreaUnit = ParseUnit(req.AreaUnit);
        row.Beds = req.Beds;
        row.Baths = req.Baths;
        row.Furnishing = Blank(req.Furnishing);
        row.Facing = Blank(req.Facing);
        row.Approval = Blank(req.Approval);
        row.Seats = req.Seats;
        row.Description = Blank(req.Description);
        row.UpdatedAt = DateTimeOffset.UtcNow;

        // No approval step: an owner's edit is live straight away. Anything
        // left over from the old review queue is published with it.
        row.Status = ModerationStatus.Approved;
        row.RejectionReason = null;

        db.PropertyAmenities.RemoveRange(row.Amenities);
        db.PropertyImages.RemoveRange(row.Images);
        row.Amenities.Clear();
        row.Images.Clear();

        // Null means the edit was not about the paperwork, so it stays as it
        // is. A list — even an empty one — is an instruction to replace it.
        if (req.Documents is not null)
        {
            db.PropertyDocuments.RemoveRange(row.Documents);
            row.Documents.Clear();
            FillDocuments(row, req.Documents);
        }

        Fill(row, req.Amenities, req.Images);
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(p => p.Id == row.Id, ct);
        return Result<PropertyDto>.Success(saved.ToDto());
    }

    public async Task<Result<PropertyDto>> SetStateAsync(
        Guid id,
        ListingState state,
        decimal? closedAmount,
        Guid? businessId,
        bool isSuperAdmin,
        CancellationToken ct)
    {
        var row = await Full.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (row is null)
        {
            return Result<PropertyDto>.NotFound("That property no longer exists.");
        }
        if (!isSuperAdmin && row.BusinessId != businessId)
        {
            return Result<PropertyDto>.Forbidden("That property belongs to another business.");
        }

        // Only a rental can be rented out, and only a sale can be sold.
        if (state == ListingState.Rented && row.Listing != ListingType.Rent)
        {
            return Result<PropertyDto>.Invalid("This is listed for sale, so it cannot be marked rented.");
        }
        if (state == ListingState.Sold && row.Listing != ListingType.Sale)
        {
            return Result<PropertyDto>.Invalid("This is listed for rent, so it cannot be marked sold.");
        }
        if (closedAmount is <= 0)
        {
            return Result<PropertyDto>.Invalid("Enter what it actually went for.");
        }

        row.State = state;
        row.StateChangedAt = state == ListingState.Live ? null : DateTimeOffset.UtcNow;
        row.ClosedAmount = state is ListingState.Sold or ListingState.Rented
            ? closedAmount ?? row.Price
            : null;
        row.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(p => p.Id == id, ct);
        return Result<PropertyDto>.Success(saved.ToDto());
    }

    public async Task<Result<bool>> DeleteAsync(
        Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var row = await db.Properties.FindAsync([id], ct);
        if (row is null)
        {
            return Result<bool>.NotFound("That property no longer exists.");
        }
        if (!isSuperAdmin && row.BusinessId != businessId)
        {
            return Result<bool>.Forbidden("That property belongs to another business.");
        }

        // Conversations about it are kept and detached, not deleted: a customer
        // wrote those, and the owner may still need to answer.
        await db.MessageThreads
            .Where(t => t.PropertyId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.PropertyId, (Guid?)null), ct);

        db.Properties.Remove(row);
        await db.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }

    /* ------------------------------ moderation ----------------------------- */

    public async Task<IReadOnlyList<PropertyDto>> ForReviewAsync(
        string? status, string? category, string? term, CancellationToken ct)
    {
        var query = Full.AsNoTracking();

        if (Enum.TryParse<ModerationStatus>(status, ignoreCase: true, out var wanted))
        {
            query = query.Where(p => p.Status == wanted);
        }
        if (Enum.TryParse<PropertyCategory>(category, ignoreCase: true, out var cat))
        {
            query = query.Where(p => p.Category == cat);
        }
        if (!string.IsNullOrWhiteSpace(term))
        {
            var q = term.Trim();
            query = query.Where(p =>
                EF.Functions.Like(p.Title, $"%{q}%") ||
                EF.Functions.Like(p.Locality ?? "", $"%{q}%") ||
                EF.Functions.Like(p.Business!.TradeName, $"%{q}%"));
        }

        // Pending first: the queue exists to be cleared.
        var rows = await query
            .OrderBy(p => p.Status == ModerationStatus.Pending ? 0 : 1)
            .ThenByDescending(p => p.CreatedAt)
            .ToListAsync(ct);

        return rows.Select(r => r.ToDto()).ToList();
    }

    public async Task<Result<PropertyDto>> ModerateAsync(
        Guid id, ModerationStatus status, string? reason, Guid actorId, CancellationToken ct)
    {
        var problem = Moderation.Problem(status, reason);
        if (problem is not null)
        {
            return Result<PropertyDto>.Invalid(problem);
        }

        var row = await db.Properties.FindAsync([id], ct);
        if (row is null)
        {
            return Result<PropertyDto>.NotFound("That property no longer exists.");
        }

        Moderation.Apply(db, row, ModeratedEntity.Property, id, status, reason, actorId);
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(p => p.Id == id, ct);
        return Result<PropertyDto>.Success(saved.ToDto());
    }

    public Task<ModerationCountsDto> ModerationCountsAsync(Guid businessId, CancellationToken ct) =>
        Moderation.CountAsync(db.Properties.Where(p => p.BusinessId == businessId), ct);

    /* -------------------------------- helpers ------------------------------ */

    private readonly record struct Parsed(
        PropertyCategory Category, ListingType Listing, string? Error);

    /// <summary>Validates the parts every write shares, and parses the enums.</summary>
    private async Task<Parsed> ParseAsync(
        string category,
        string listing,
        string title,
        decimal price,
        string cityId,
        List<string>? images,
        CancellationToken ct)
    {
        if (!Enum.TryParse<PropertyCategory>(category, ignoreCase: true, out var cat))
        {
            return new Parsed(default, default, "Unknown property category.");
        }
        if (!Enum.TryParse<ListingType>(listing, ignoreCase: true, out var type))
        {
            return new Parsed(cat, default, "Listing must be rent or sale.");
        }
        // Co-working is let, never sold.
        if (cat == PropertyCategory.Coworking && type != ListingType.Rent)
        {
            return new Parsed(cat, type, "Co-working space is listed for rent, not for sale.");
        }
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length < 6)
        {
            return new Parsed(cat, type, "Give it a title of at least six characters.");
        }
        if (price <= 0)
        {
            return new Parsed(cat, type, "Enter a price greater than zero.");
        }
        if (!await db.Cities.AnyAsync(c => c.Id == cityId, ct))
        {
            return new Parsed(cat, type, "No such city.");
        }
        if (images is { Count: > 12 })
        {
            return new Parsed(cat, type, "Twelve photographs is the most a listing can carry.");
        }

        return new Parsed(cat, type, null);
    }

    /// <summary>
    /// Attaches the owner's paperwork — title deed, tax receipt, approval
    /// letter. Kept apart from <see cref="Fill"/> because an edit that says
    /// nothing about documents has to leave them alone, while one that sends a
    /// list replaces it.
    /// </summary>
    private static void FillDocuments(Property row, List<SaveDocumentInput>? documents)
    {
        foreach (var d in (documents ?? [])
                     .Where(d => !string.IsNullOrWhiteSpace(d.Name)
                                 && !string.IsNullOrWhiteSpace(d.Url)))
        {
            row.Documents.Add(new PropertyDocument
            {
                Name = d.Name.Trim(),
                Kind = Blank(d.Kind),
                ByteSize = d.ByteSize,
                Url = d.Url.Trim()
            });
        }
    }

    /// <summary>Attaches amenities and photographs.</summary>
    private static void Fill(Property row, List<string>? amenities, List<string>? images)
    {
        foreach (var a in (amenities ?? [])
                     .Where(a => !string.IsNullOrWhiteSpace(a))
                     .Select(a => a.Trim())
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            row.Amenities.Add(new PropertyAmenity { Amenity = a });
        }

        var order = 0;
        foreach (var url in (images ?? []).Where(u => !string.IsNullOrWhiteSpace(u)))
        {
            row.Images.Add(new PropertyImage
            {
                Url = url.Trim(),
                // An upload from this API is /uploads/...; anything else is an
                // outside URL and simply stored as given.
                MediaId = MediaIdFrom(url),
                SortOrder = order++
            });
        }
    }

    private static Guid? MediaIdFrom(string url)
    {
        if (!url.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(url);
        return Guid.TryParseExact(name, "N", out var id) ? id : null;
    }

    /// <summary>The UI sends "sq.ft"; the enum member is SqFt.</summary>
    private static AreaUnit? ParseUnit(string? raw) =>
        Enum.TryParse<AreaUnit>(raw?.Replace(".", ""), ignoreCase: true, out var unit) ? unit : null;

    private static string Label(PropertyCategory c) => c switch
    {
        PropertyCategory.Site => "Sites (Lands)",
        PropertyCategory.House => "Houses",
        PropertyCategory.Coworking => "Co-working Spaces",
        _ => c.ToString()
    };

    private static string Icon(PropertyCategory c) => c switch
    {
        PropertyCategory.Site => "land",
        PropertyCategory.House => "home",
        PropertyCategory.Coworking => "desk",
        _ => "home"
    };

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
