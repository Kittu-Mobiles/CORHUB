using System.Globalization;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Enums;
using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Entity to DTO, plus the display strings the Angular app currently computes
/// for itself. Formatting money in one place stops the web and any future
/// mobile client from disagreeing about what "₹2.4 Cr" means.
/// </summary>
public static class Mapping
{
    private static readonly CultureInfo India = new("en-IN");

    /* ------------------------------- money -------------------------------- */

    /// <summary>"₹28,000/mo", "₹2.40 Cr", "₹96.0 L".</summary>
    public static string PropertyPrice(decimal price, ListingType listing)
    {
        if (listing == ListingType.Rent)
        {
            return "₹" + price.ToString("N0", India) + "/mo";
        }
        if (price >= 10_000_000m)
        {
            return "₹" + (price / 10_000_000m).ToString("0.00") + " Cr";
        }
        return "₹" + (price / 100_000m).ToString("0.0") + " L";
    }

    /// <summary>"From ₹2,400 per visit", "₹1,600 per visit", "Price on request".</summary>
    public static string ListingPrice(decimal? price, string? unit, PriceType pricing)
    {
        if (pricing == PriceType.Quote || price is null)
        {
            return "Price on request";
        }
        var amount = "₹" + price.Value.ToString("N0", India);
        var suffix = string.IsNullOrWhiteSpace(unit) ? "" : " " + unit;
        return (pricing == PriceType.From ? "From " : "") + amount + suffix;
    }

    /* ----------------------------- catalogue ------------------------------ */

    public static CityDto ToDto(this City c) => new(c.Id, c.Name, c.State, c.Landmark);

    public static GroupDto ToDto(this ServiceGroup g) =>
        new(g.Id, g.Name, g.Blurb, g.Icon, g.Accent, g.Tint, g.LineColour);

    public static CategoryDto ToDto(this ServiceCategory c) => new(
        c.Id,
        c.GroupId,
        c.Section?.Name ?? "",
        c.Name,
        c.Tagline,
        c.Icon,
        c.IsFeatured,
        c.TileLabel,
        c.Route,
        c.Services.OrderBy(s => s.SortOrder).Select(s => new ServiceDto(s.Id, s.Name)).ToList());

    /* ------------------------------ business ------------------------------ */

    public static AccountDto ToDto(this Account a, Guid? businessId) => new(
        a.Id,
        a.Email,
        a.FullName,
        a.Role.ToString().ToLowerInvariant(),
        a.Phone,
        a.Initials,
        a.Colour,
        businessId,
        a.PhotoUrl);

    public static BusinessDto ToDto(this Business b) => new(
        b.Id,
        b.OwnerId,
        b.TradeName,
        b.Tagline,
        b.About,
        b.TradingSince,
        b.Phone,
        b.Email,
        b.Whatsapp,
        b.Address,
        b.Colour,
        b.Initials,
        b.IsVerified,
        b.Cities.Select(c => c.CityId).ToList(),
        b.Localities.Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
        b.Hours
            .OrderBy(h => h.Day)
            .Select(h => new HoursDto(
                h.Day.ToString().ToLowerInvariant(),
                h.Opens?.ToString("HH:mm"),
                h.Closes?.ToString("HH:mm"),
                h.IsClosed))
            .ToList(),
        b.Categories
            .Select(c => new OfferedCategoryDto(
                c.CategoryId,
                c.Category?.Name ?? c.CategoryId,
                c.PriceFrom,
                c.PriceUnit,
                c.Services.Select(s => s.Service?.Name ?? "").Where(n => n.Length > 0).ToList()))
            .ToList(),
        b.Photos.OrderBy(p => p.SortOrder).Select(p => new BusinessPhotoDto(p.Id, p.Url)).ToList(),
        b.Documents
            .Select(d => new DocumentDto(d.Id, d.Name, d.Kind, d.ByteSize, d.Url))
            .ToList(),
        Completeness(b))
    {
        Areas = b.Localities
            .OrderBy(l => l.Id)
            .Select(l => new AreaDto(l.CityId, l.Name))
            .ToList()
    };

    /// <summary>
    /// The eight checks the owner sees on the profile screen. Kept server-side
    /// so ranking and the meter can never drift apart.
    /// </summary>
    public static int Completeness(Business? b)
    {
        if (b is null)
        {
            return 0;
        }
        var checks = new[]
        {
            !string.IsNullOrWhiteSpace(b.TradeName),
            (b.About ?? "").Trim().Length >= 60,
            !string.IsNullOrWhiteSpace(b.Phone),
            b.Cities.Count > 0,
            b.Hours.Any(h => !h.IsClosed),
            b.Categories.Count > 0,
            b.Photos.Count > 0,
            b.Documents.Count > 0
        };
        return (int)Math.Round(checks.Count(x => x) / (double)checks.Length * 100);
    }

    /* --------------------------- service listing -------------------------- */

    public static ServiceListingDto ToDto(this ServiceListing l) => new(
        l.Id,
        l.BusinessId,
        l.Business?.TradeName ?? "",
        l.Business?.Phone ?? "",
        l.GroupId,
        l.CategoryId,
        l.Category?.Name ?? l.CategoryId,
        l.Service?.Name ?? "",
        l.Title,
        l.Description,
        l.Price,
        l.PriceUnit,
        l.Pricing.ToString().ToLowerInvariant(),
        ListingPrice(l.Price, l.PriceUnit, l.Pricing),
        l.CityId,
        l.City?.Name ?? l.CityId,
        l.Localities.Select(x => x.Name).ToList(),
        l.Lat,
        l.Lng,
        l.Highlights.OrderBy(h => h.SortOrder).Select(h => h.Text).ToList(),
        l.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).ToList(),
        l.Status.ToString().ToLowerInvariant(),
        l.State.ToString().ToLowerInvariant(),
        l.ReviewedAt,
        l.RejectionReason,
        l.CreatedAt)
    {
        AdvanceAmount = l.AdvanceAmount
    };

    /* ------------------------------ property ------------------------------ */

    public static PropertyDto ToDto(this Property p) => new(
        p.Id,
        p.BusinessId,
        p.Business?.TradeName ?? "",
        p.Business?.Phone ?? "",
        p.Title,
        p.Category.ToString().ToLowerInvariant(),
        p.Listing.ToString().ToLowerInvariant(),
        p.Price,
        PropertyPrice(p.Price, p.Listing),
        p.Locality,
        p.City?.Name ?? p.CityId,
        p.Lat,
        p.Lng,
        p.Area,
        p.AreaUnit?.ToString(),
        p.Beds,
        p.Baths,
        p.Furnishing,
        p.Facing,
        p.Approval,
        p.Seats,
        p.Description,
        p.Amenities.Select(a => a.Amenity).ToList(),
        p.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).ToList(),
        p.Documents.Select(d => new DocumentDto(d.Id, d.Name, d.Kind, d.ByteSize, d.Url)).ToList(),
        p.Status.ToString().ToLowerInvariant(),
        p.State.ToString().ToLowerInvariant(),
        p.ClosedAmount,
        p.StateChangedAt,
        p.ReviewedAt,
        p.RejectionReason,
        p.CreatedAt,
        p.CityId);

    /* ------------------------------ enquiries ----------------------------- */

    public static LeadDto ToDto(this LeadRecipient r)
    {
        var l = r.Lead!;
        return new LeadDto(
            r.Id,
            l.Id,
            l.CustomerName,
            l.CustomerPhone,
            l.CustomerEmail,
            l.CityId,
            l.Locality,
            l.Origin.ToString().ToLowerInvariant(),
            l.CategoryId,
            l.Category?.Name,
            l.Service?.Name,
            l.PropertyId,
            l.ListingId,
            l.Requirement,
            l.BudgetNote,
            l.Urgency.ToString().ToLowerInvariant(),
            r.Status.ToString().ToLowerInvariant(),
            r.IsSeen,
            l.CreatedAt,
            r.Notes
                .OrderBy(n => n.CreatedAt)
                .Select(n => new LeadNoteDto(n.Id, n.Body, n.CreatedAt))
                .ToList());
    }
}
