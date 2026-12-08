using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="IBusinessService"/>
public class BusinessProfileService(
    EstateHubContext db,
    ISubscriptionService? subscriptions = null,
    PushQueue? push = null) : IBusinessService
{
    /// <summary>Everything a profile needs to render, in one query.</summary>
    private IQueryable<Business> Full => db.Businesses
        .Include(b => b.Cities)
        .Include(b => b.Localities)
        .Include(b => b.Hours)
        .Include(b => b.Categories).ThenInclude(c => c.Category)
        .Include(b => b.Categories).ThenInclude(c => c.Services).ThenInclude(s => s.Service)
        .Include(b => b.Photos)
        .Include(b => b.Documents)
        .AsSplitQuery();

    /* -------------------------------- reading ------------------------------ */

    public async Task<BusinessDto?> GetAsync(Guid businessId, CancellationToken ct)
    {
        var row = await Full.AsNoTracking().FirstOrDefaultAsync(b => b.Id == businessId, ct);
        return row?.ToDto();
    }

    public async Task<BusinessDto?> ForOwnerAsync(Guid ownerId, CancellationToken ct)
    {
        var row = await Full.AsNoTracking().FirstOrDefaultAsync(b => b.OwnerId == ownerId, ct);
        return row?.ToDto();
    }

    /* -------------------------------- writing ------------------------------ */

    public async Task<Result<BusinessDto>> SaveAsync(
        SaveBusinessRequest req, Guid ownerId, Guid? businessId, CancellationToken ct)
    {
        var name = (req.TradeName ?? "").Trim();
        if (name.Length < 2)
        {
            return Result<BusinessDto>.Invalid("Give the business a name customers will recognise.");
        }
        if (!string.IsNullOrWhiteSpace(req.Email) && !req.Email.Contains('@'))
        {
            return Result<BusinessDto>.Invalid("That does not look like an email address.");
        }
        if (req.Since is < 1900 or > 2100)
        {
            return Result<BusinessDto>.Invalid("Check the year you started trading.");
        }

        // Only cities that exist, so a business cannot list itself somewhere
        // the platform does not operate.
        var cities = await ValidCitiesAsync(req.Cities, ct);
        if (cities.Error is not null)
        {
            return Result<BusinessDto>.Invalid(cities.Error);
        }

        // The profile is created on first save and updated after that: an
        // owner filling in the form should not have to know which it is.
        var business = businessId is null
            ? await Full.FirstOrDefaultAsync(b => b.OwnerId == ownerId, ct)
            : await Full.FirstOrDefaultAsync(b => b.Id == businessId, ct);

        var isNew = business is null;
        // The first time the address is filled in, the profile is complete enough to check.
        var wasBlank = business is null || string.IsNullOrWhiteSpace(business.Address);
        if (business is null)
        {
            business = new Business { OwnerId = ownerId };
            db.Businesses.Add(business);
        }
        else if (business.OwnerId != ownerId)
        {
            return Result<BusinessDto>.Forbidden("That profile belongs to another account.");
        }

        business.TradeName = name;
        business.Tagline = Blank(req.Tagline);
        business.About = Blank(req.About);
        business.TradingSince = req.Since;
        business.Phone = Blank(req.Phone);
        business.Email = Blank(req.Email);
        business.Whatsapp = Blank(req.Whatsapp);
        business.Address = Blank(req.Address);
        business.Colour = Blank(req.Colour);
        business.Initials = InitialsOf(name);
        business.UpdatedAt = DateTimeOffset.UtcNow;

        ReplaceCities(business, cities.Ids);
        ReplaceLocalities(business, req.Areas, req.Localities, cities.Ids);
        ReplaceHours(business, req.Hours);

        await db.SaveChangesAsync(ct);

        if ((isNew || wasBlank) && !string.IsNullOrWhiteSpace(business.Address))
        {
            await AdminNotify.SendAsync(db, push, "Business profile ready to check",
                PushQueue.Preview($"{business.TradeName} has completed its profile. Open Owners to verify it."),
                "/admin/owners", $"admin-profile-{business.Id}", ct);
        }

        var saved = await Full.AsNoTracking().FirstAsync(b => b.Id == business.Id, ct);
        return Result<BusinessDto>.Success(saved.ToDto());
    }

    public async Task<Result<BusinessDto>> SaveCategoriesAsync(
        SaveCategoriesRequest req, Guid businessId, CancellationToken ct)
    {
        var business = await Full.FirstOrDefaultAsync(b => b.Id == businessId, ct);
        if (business is null)
        {
            return Result<BusinessDto>.NotFound("Fill in your business profile first.");
        }

        var wanted = (req.Categories ?? []).Where(c => !string.IsNullOrWhiteSpace(c.CategoryId)).ToList();

        var known = await db.ServiceCategories
            .Where(c => wanted.Select(w => w.CategoryId).Contains(c.Id))
            .Select(c => c.Id)
            .ToListAsync(ct);

        var unknown = wanted.Select(w => w.CategoryId).Except(known).ToList();
        if (unknown.Count > 0)
        {
            return Result<BusinessDto>.Invalid($"No such category: {string.Join(", ", unknown)}.");
        }

        if (await OfferProblemAsync(business, wanted.Select(w => w.CategoryId).Distinct().ToList(), ct)
            is { } notAllowed)
        {
            return Result<BusinessDto>.Invalid(notAllowed);
        }

        // Services are sent by name, which is what the screens work in; they
        // are stored by id, so a renamed service does not orphan the tick.
        var names = wanted.SelectMany(w => w.Services).Distinct().ToList();
        var catalogue = await db.CatalogueServices
            .Where(s => known.Contains(s.CategoryId) && names.Contains(s.Name))
            .Select(s => new { s.Id, s.CategoryId, s.Name })
            .ToListAsync(ct);

        // A business with no type yet takes the type of what it has just chosen.
        if (OfferRules.Known(business.GroupId) is null && wanted.Count > 0)
        {
            var first = wanted[0].CategoryId;
            business.GroupId = OfferRules.Known(await db.ServiceCategories.AsNoTracking()
                .Where(c => c.Id == first)
                .Select(c => c.GroupId)
                .FirstOrDefaultAsync(ct));
        }

        db.BusinessCategories.RemoveRange(business.Categories);
        business.Categories.Clear();

        foreach (var input in wanted)
        {
            var row = new BusinessCategory
            {
                BusinessId = business.Id,
                CategoryId = input.CategoryId,
                PriceFrom = input.PriceFrom is > 0 ? input.PriceFrom : null,
                PriceUnit = Blank(input.PriceUnit)
            };

            foreach (var service in input.Services.Distinct())
            {
                var match = catalogue.FirstOrDefault(
                    s => s.CategoryId == input.CategoryId &&
                         string.Equals(s.Name, service, StringComparison.OrdinalIgnoreCase));

                if (match is not null)
                {
                    row.Services.Add(new BusinessCategoryService { ServiceId = match.Id });
                }
            }

            business.Categories.Add(row);
        }

        business.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(b => b.Id == business.Id, ct);
        return Result<BusinessDto>.Success(saved.ToDto());
    }

    /// <summary>
    /// Why this set of services cannot be saved, or null when it can: one
    /// type per business, no more than the plan allows, and nothing taken off
    /// while it still has listings on the site.
    /// </summary>
    private async Task<string?> OfferProblemAsync(
        Business business, List<string> wanted, CancellationToken ct)
    {
        var chosen = await db.ServiceCategories.AsNoTracking()
            .Where(c => wanted.Contains(c.Id))
            .Select(c => new { c.Id, c.GroupId, c.Name })
            .ToListAsync(ct);

        var before = business.Categories
            .Select(c => new { Id = c.CategoryId, GroupId = c.Category?.GroupId ?? "", Name = c.Category?.Name ?? c.CategoryId })
            .ToList();

        var added = chosen.Where(c => before.All(b => b.Id != c.Id)).ToList();
        var kept = chosen.Where(c => before.Any(b => b.Id == c.Id)).ToList();
        var removed = before.Where(b => !wanted.Contains(b.Id)).ToList();

        // One type: the one chosen when the account was made. A business from
        // before that was stored goes by what it is keeping; with nothing kept,
        // by the first thing chosen.
        var type = OfferRules.Known(business.GroupId) ?? kept
            .GroupBy(c => c.GroupId)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .FirstOrDefault() ?? chosen.FirstOrDefault()?.GroupId;

        var stray = added.FirstOrDefault(c => c.GroupId != type);
        if (stray is not null)
        {
            return $"Your account is for {OfferRules.TypeName(type)}. "
                   + $"{stray.Name} is under {OfferRules.TypeName(stray.GroupId)}, so it cannot be chosen here.";
        }

        // Inside Education, only services from the business's own category.
        if (await EducationTracks.StrayAsync(db, business.EduTrack, added.Select(a => a.Id), ct) is { } outside)
        {
            return outside;
        }

        // No more than the plan allows — asked only when something is being
        // added, so a business from before the rule can still save what it has.
        if (added.Count > 0 && subscriptions is not null)
        {
            var e = await subscriptions.ForAccountAsync(business.OwnerId, ct);
            if (e.MaxServiceListings is { } cap && chosen.Count > cap)
            {
                var allows = e.Status == "trialing" ? "The free trial allows" : "Your plan allows";
                return $"{allows} {cap} services, and you have chosen {chosen.Count}. "
                       + (cap < ServiceAllowance.Pro
                           ? $"Choose {cap} for now — a paid plan allows {ServiceAllowance.Pro}."
                           : "Choose fewer, or move to the yearly Unlimited plan for no limit.");
            }
        }

        // Nothing taken off while customers can still see listings under it.
        foreach (var gone in removed)
        {
            var inUse = await db.ServiceListings.AnyAsync(
                l => l.BusinessId == business.Id && l.CategoryId == gone.Id
                     && l.State != ListingState.Removed, ct);

            if (!inUse && gone.Id is OfferRules.SaleCategory or OfferRules.RentCategory)
            {
                var kind = gone.Id == OfferRules.SaleCategory ? ListingType.Sale : ListingType.Rent;
                inUse = await db.Properties.AnyAsync(
                    p => p.BusinessId == business.Id && p.Listing == kind
                         && p.State != ListingState.Removed, ct);
            }
            if (!inUse && gone.Id == OfferRules.RoomsCategory)
            {
                inUse = await db.RoomListings.AnyAsync(
                    r => r.BusinessId == business.Id && r.State != ListingState.Removed, ct);
            }

            if (inUse)
            {
                return $"You still have listings under {gone.Name}. Remove those first, "
                       + "then take it off your services.";
            }
        }

        return null;
    }

    /* ------------------------------ photographs ---------------------------- */

    public async Task<Result<BusinessDto>> AddPhotosAsync(
        List<string> urls, Guid businessId, CancellationToken ct)
    {
        var business = await Full.FirstOrDefaultAsync(b => b.Id == businessId, ct);
        if (business is null)
        {
            return Result<BusinessDto>.NotFound("Fill in your business profile first.");
        }

        var clean = (urls ?? []).Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).ToList();
        if (clean.Count == 0)
        {
            return Result<BusinessDto>.Invalid("Pick at least one photograph.");
        }
        if (business.Photos.Count + clean.Count > 12)
        {
            return Result<BusinessDto>.Invalid("Twelve work photos is the most a profile can carry.");
        }

        var order = business.Photos.Count == 0 ? 0 : business.Photos.Max(p => p.SortOrder) + 1;
        foreach (var url in clean)
        {
            db.BusinessPhotos.Add(new BusinessPhoto
            {
                BusinessId = business.Id,
                Url = url,
                SortOrder = order++
            });
        }

        business.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(b => b.Id == business.Id, ct);
        return Result<BusinessDto>.Success(saved.ToDto());
    }

    public async Task<Result<BusinessDto>> RemovePhotoAsync(
        long photoId, Guid businessId, CancellationToken ct)
    {
        var photo = await db.BusinessPhotos.FirstOrDefaultAsync(p => p.Id == photoId, ct);
        if (photo is null)
        {
            return Result<BusinessDto>.NotFound("That photo no longer exists.");
        }
        if (photo.BusinessId != businessId)
        {
            return Result<BusinessDto>.Forbidden("That photo belongs to another business.");
        }

        db.BusinessPhotos.Remove(photo);
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(b => b.Id == businessId, ct);
        return Result<BusinessDto>.Success(saved.ToDto());
    }

    /* ------------------------------- documents ----------------------------- */

    public async Task<Result<BusinessDto>> AddDocumentsAsync(
        List<SaveDocumentInput> documents, Guid businessId, CancellationToken ct)
    {
        var business = await Full.FirstOrDefaultAsync(b => b.Id == businessId, ct);
        if (business is null)
        {
            return Result<BusinessDto>.NotFound("Fill in your business profile first.");
        }

        var clean = (documents ?? [])
            .Where(d => !string.IsNullOrWhiteSpace(d.Name) && !string.IsNullOrWhiteSpace(d.Url))
            .ToList();

        if (clean.Count == 0)
        {
            return Result<BusinessDto>.Invalid("Pick at least one document.");
        }

        foreach (var d in clean)
        {
            db.BusinessDocuments.Add(new BusinessDocument
            {
                BusinessId = business.Id,
                Name = d.Name.Trim(),
                Kind = Blank(d.Kind),
                ByteSize = d.ByteSize,
                Url = d.Url.Trim()
            });
        }

        business.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(b => b.Id == business.Id, ct);
        return Result<BusinessDto>.Success(saved.ToDto());
    }

    public async Task<Result<BusinessDto>> RemoveDocumentAsync(
        long documentId, Guid businessId, CancellationToken ct)
    {
        var doc = await db.BusinessDocuments.FirstOrDefaultAsync(d => d.Id == documentId, ct);
        if (doc is null)
        {
            return Result<BusinessDto>.NotFound("That document no longer exists.");
        }
        if (doc.BusinessId != businessId)
        {
            return Result<BusinessDto>.Forbidden("That document belongs to another business.");
        }

        db.BusinessDocuments.Remove(doc);
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(b => b.Id == businessId, ct);
        return Result<BusinessDto>.Success(saved.ToDto());
    }

    /* -------------------------------- helpers ------------------------------ */

    private async Task<(List<string> Ids, string? Error)> ValidCitiesAsync(
        List<string>? wanted, CancellationToken ct)
    {
        var ids = (wanted ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (ids.Count == 0)
        {
            return (ids, null);
        }

        var known = await db.Cities.Where(c => ids.Contains(c.Id)).Select(c => c.Id).ToListAsync(ct);
        var unknown = ids.Except(known).ToList();

        return unknown.Count > 0
            ? (ids, $"No such city: {string.Join(", ", unknown)}.")
            : (known, null);
    }

    private void ReplaceCities(Business business, List<string> cityIds)
    {
        db.BusinessCities.RemoveRange(business.Cities);
        business.Cities.Clear();

        foreach (var id in cityIds)
        {
            business.Cities.Add(new BusinessCity { BusinessId = business.Id, CityId = id });
        }
    }

    /// <summary>
    /// Areas are kept under the city they are in — "Gandhi Nagar" in one city
    /// is not "Gandhi Nagar" in another. An area under a city the business no
    /// longer works in goes with that city. A plain list of names, from a
    /// caller that does not send cities, is still taken as before.
    /// </summary>
    private void ReplaceLocalities(
        Business business, List<AreaDto>? areas, List<string>? names, List<string> cityIds)
    {
        db.BusinessLocalities.RemoveRange(business.Localities);
        business.Localities.Clear();

        var wanted = areas ?? (names ?? []).Select(n => new AreaDto(null, n)).ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var area in wanted)
        {
            var name = (area.Name ?? "").Trim();
            if (name.Length == 0)
            {
                continue;
            }
            if (name.Length > 120)
            {
                name = name[..120];
            }

            var cityId = string.IsNullOrWhiteSpace(area.CityId) ? null : area.CityId.Trim();
            if (cityId is not null && !cityIds.Contains(cityId))
            {
                continue;
            }

            if (seen.Add($"{cityId}|{name}"))
            {
                business.Localities.Add(new BusinessLocality
                {
                    BusinessId = business.Id,
                    CityId = cityId,
                    Name = name
                });
            }
        }
    }

    /// <summary>
    /// One row per weekday, always. A day that is not sent counts as closed,
    /// so a half-filled form cannot leave a business looking open all week.
    /// </summary>
    private void ReplaceHours(Business business, List<HoursDto>? hours)
    {
        db.BusinessHours.RemoveRange(business.Hours);
        business.Hours.Clear();

        foreach (var day in Enum.GetValues<Weekday>())
        {
            var sent = (hours ?? []).FirstOrDefault(
                h => string.Equals(h.Day, day.ToString(), StringComparison.OrdinalIgnoreCase));

            var closed = sent is null || sent.Closed;

            business.Hours.Add(new BusinessHours
            {
                BusinessId = business.Id,
                Day = day,
                IsClosed = closed,
                Opens = closed ? null : ParseTime(sent!.Opens),
                Closes = closed ? null : ParseTime(sent!.Closes)
            });
        }
    }

    private static TimeOnly? ParseTime(string? raw) =>
        TimeOnly.TryParse(raw, out var t) ? t : null;

    private static string InitialsOf(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0
            ? "B"
            : string.Concat(words.Take(2).Select(w => char.ToUpperInvariant(w[0])));
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
