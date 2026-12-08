using System.Globalization;
using EstateHub.DataAccess.Context;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Education in numbers: a provider's own — who looked, who asked, who
/// visited, who applied, who was admitted — and, for the Super Admin, the same
/// across the platform by type of provider and by city.
///
/// Everything is counted from the rows the other screens already write;
/// nothing is stored for the reports themselves.
/// </summary>
public class EducationReportService(EstateHubContext db)
{
    private const int MonthsShown = 6;
    private static readonly TimeSpan Ist = TimeSpan.FromHours(5.5);

    /* ------------------------------- the provider ---------------------------- */

    public async Task<EducationOwnerReportDto> ForBusinessAsync(Guid businessId, CancellationToken ct)
    {
        var profile = await db.EducationProfiles.AsNoTracking()
            .Where(p => p.BusinessId == businessId)
            .Select(p => new { p.ViewCount })
            .FirstOrDefaultAsync(ct);
        var business = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => new { b.RatingAvg, b.RatingCount })
            .FirstOrDefaultAsync(ct);
        var saved = await db.SavedProviders.CountAsync(s => s.BusinessId == businessId, ct);

        var enquiries = await db.LeadRecipients.AsNoTracking()
            .Where(r => r.BusinessId == businessId)
            .Select(r => new { r.Status, r.CreatedAt })
            .ToListAsync(ct);
        var bookings = await db.ServiceBookings.AsNoTracking()
            .Where(b => b.BusinessId == businessId)
            .Select(b => new { b.Purpose, b.Status, b.CourseName, b.CreatedAt })
            .ToListAsync(ct);
        var applications = await db.EducationApplications.AsNoTracking()
            .Where(a => a.BusinessId == businessId && a.Status != "draft")
            .Select(a => new { a.Status, a.CourseName, a.SubmittedAt, a.PaymentConfirmedAt, a.RegistrationFee, a.UpdatedAt })
            .ToListAsync(ct);

        var months = Months(
            enquiries.Select(e => e.CreatedAt),
            bookings.Select(b => b.CreatedAt),
            applications.Where(a => a.SubmittedAt != null).Select(a => a.SubmittedAt!.Value),
            applications.Where(a => a.Status == "admitted").Select(a => a.PaymentConfirmedAt ?? a.UpdatedAt));

        // What each course drew, the busiest first.
        var names = bookings.Where(b => b.CourseName != null).Select(b => b.CourseName!)
            .Concat(applications.Select(a => a.CourseName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var courses = names
            .Select(n => new ReportCourseDto(
                n,
                bookings.Count(b => string.Equals(b.CourseName, n, StringComparison.OrdinalIgnoreCase)),
                applications.Count(a => string.Equals(a.CourseName, n, StringComparison.OrdinalIgnoreCase)),
                applications.Count(a => a.Status == "admitted" && string.Equals(a.CourseName, n, StringComparison.OrdinalIgnoreCase))))
            .OrderByDescending(c => c.Applications + c.Bookings)
            .ThenBy(c => c.Name)
            .Take(12)
            .ToList();

        return new EducationOwnerReportDto(
            profile?.ViewCount ?? 0,
            saved,
            business?.RatingAvg is null ? null : Math.Round(business.RatingAvg.Value, 1),
            business?.RatingCount ?? 0,
            enquiries.Count,
            enquiries.Count(e => e.Status != LeadStatus.New),
            bookings.Count,
            bookings.Count(b => b.Status == ServiceBookingStatus.Completed),
            applications.Count,
            applications.Count(a => a.Status == "admitted"),
            applications.Where(a => a.PaymentConfirmedAt != null).Sum(a => a.RegistrationFee ?? 0),
            Slices(EnquiryLabels, enquiries.Select(e => e.Status.ToString().ToLowerInvariant())),
            Slices(PurposeLabels, bookings.Select(b => b.Purpose ?? "service")),
            Slices(BookingLabels, bookings.Select(b => b.Status.ToString().ToLowerInvariant())),
            Slices(ApplicationLabels, applications.Select(a => a.Status)),
            months,
            courses);
    }

    /* ------------------------------ the Super Admin -------------------------- */

    public async Task<EducationAdminReportDto> ForPlatformAsync(CancellationToken ct)
    {
        var providers = await (
                from p in db.EducationProfiles.AsNoTracking()
                join b in db.Businesses.AsNoTracking() on p.BusinessId equals b.Id
                select new
                {
                    p.BusinessId, p.ProviderType, p.Kind, p.CityId, p.IsPublished, p.ViewCount,
                    b.TradeName, b.IsVerified, b.RatingAvg, b.RatingCount
                })
            .ToListAsync(ct);

        var ids = providers.Select(p => p.BusinessId).ToHashSet();

        var cityIds = providers.Select(p => p.CityId).Distinct().ToList();
        var cities = await db.Cities.AsNoTracking()
            .Where(c => cityIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        // Only what belongs to Education: an enquiry filed under it, a visit, demo or counselling session.
        var enquiries = (await db.LeadRecipients.AsNoTracking()
                .Where(r => r.Lead!.GroupId == "education")
                .Select(r => new { r.BusinessId, r.CreatedAt })
                .ToListAsync(ct))
            .Where(e => ids.Contains(e.BusinessId))
            .ToList();
        var bookings = (await db.ServiceBookings.AsNoTracking()
                .Where(b => b.Purpose != null)
                .Select(b => new { b.BusinessId, b.CreatedAt })
                .ToListAsync(ct))
            .Where(b => ids.Contains(b.BusinessId))
            .ToList();
        var applications = await db.EducationApplications.AsNoTracking()
            .Where(a => a.Status != "draft")
            .Select(a => new { a.BusinessId, a.Status, a.SubmittedAt, a.PaymentConfirmedAt, a.RegistrationFee, a.UpdatedAt })
            .ToListAsync(ct);

        var enquiryBy = enquiries.GroupBy(e => e.BusinessId).ToDictionary(g => g.Key, g => g.Count());
        var bookingBy = bookings.GroupBy(b => b.BusinessId).ToDictionary(g => g.Key, g => g.Count());
        var applicationBy = applications.GroupBy(a => a.BusinessId).ToDictionary(g => g.Key, g => g.Count());
        var admittedBy = applications.Where(a => a.Status == "admitted")
            .GroupBy(a => a.BusinessId).ToDictionary(g => g.Key, g => g.Count());

        int Sum(IEnumerable<Guid> of, Dictionary<Guid, int> counts) => of.Sum(id => counts.GetValueOrDefault(id));

        var byType = new[] { EducationKinds.Institute, EducationKinds.Tutor, EducationKinds.Consultant }
            .Select(type =>
            {
                var rows = providers.Where(p => p.ProviderType == type).ToList();
                var mine = rows.Select(r => r.BusinessId).ToList();
                return new ReportTypeDto(
                    type,
                    type == EducationKinds.Tutor ? "Tutors" : type == EducationKinds.Consultant ? "Consultants" : "Institutes",
                    rows.Count,
                    rows.Count(r => r.IsPublished),
                    rows.Count(r => r.IsVerified),
                    Sum(mine, enquiryBy),
                    Sum(mine, bookingBy),
                    Sum(mine, applicationBy),
                    Sum(mine, admittedBy));
            })
            .ToList();

        var byCity = providers
            .GroupBy(p => p.CityId)
            .Select(g =>
            {
                var mine = g.Select(r => r.BusinessId).ToList();
                return new ReportCityDto(
                    cities.GetValueOrDefault(g.Key) ?? g.Key,
                    g.Count(),
                    g.Count(r => r.IsPublished),
                    Sum(mine, enquiryBy),
                    Sum(mine, bookingBy),
                    Sum(mine, applicationBy),
                    Sum(mine, admittedBy));
            })
            .OrderByDescending(c => c.Providers)
            .ThenBy(c => c.City)
            .ToList();

        var top = providers
            .Select(p => new ReportProviderDto(
                p.BusinessId,
                p.TradeName,
                EducationKinds.NameOf(p.Kind),
                cities.GetValueOrDefault(p.CityId),
                p.ViewCount,
                enquiryBy.GetValueOrDefault(p.BusinessId),
                bookingBy.GetValueOrDefault(p.BusinessId),
                applicationBy.GetValueOrDefault(p.BusinessId),
                admittedBy.GetValueOrDefault(p.BusinessId),
                p.RatingAvg is null ? null : Math.Round(p.RatingAvg.Value, 1),
                p.RatingCount))
            // The ones users actually did something with, then the ones they looked at.
            .OrderByDescending(p => p.Enquiries + p.Bookings + p.Applications)
            .ThenByDescending(p => p.Views)
            .ThenBy(p => p.Name)
            .Take(15)
            .ToList();

        var months = Months(
            enquiries.Select(e => e.CreatedAt),
            bookings.Select(b => b.CreatedAt),
            applications.Where(a => a.SubmittedAt != null).Select(a => a.SubmittedAt!.Value),
            applications.Where(a => a.Status == "admitted").Select(a => a.PaymentConfirmedAt ?? a.UpdatedAt));

        return new EducationAdminReportDto(
            providers.Count,
            providers.Count(p => p.IsPublished),
            providers.Count(p => p.IsVerified),
            enquiries.Count,
            bookings.Count,
            applications.Count,
            applications.Count(a => a.Status == "admitted"),
            applications.Where(a => a.PaymentConfirmedAt != null).Sum(a => a.RegistrationFee ?? 0),
            providers.Sum(p => p.RatingCount),
            byType,
            byCity,
            months,
            top);
    }

    /* --------------------------------- helpers ----------------------------- */

    private static readonly (string Id, string Label)[] EnquiryLabels =
    [
        ("new", "New"), ("contacted", "Contacted"), ("quoted", "Quoted"), ("won", "Won"), ("lost", "Lost")
    ];

    private static readonly (string Id, string Label)[] PurposeLabels =
    [
        ("visit", "Campus visits"), ("demo", "Demo classes"), ("counselling", "Counselling"), ("service", "Other bookings")
    ];

    private static readonly (string Id, string Label)[] BookingLabels =
    [
        ("requested", "To answer"), ("confirmed", "Confirmed"), ("ontheway", "On the way"),
        ("completed", "Completed"), ("rejected", "Declined"), ("cancelled", "Cancelled")
    ];

    private static readonly (string Id, string Label)[] ApplicationLabels =
    [
        ("submitted", "New"), ("review", "Under review"), ("shortlisted", "Shortlisted"), ("interview", "Interview"),
        ("selected", "Selected"), ("paid", "Fee to check"), ("admitted", "Admitted"),
        ("rejected", "Declined"), ("withdrawn", "Withdrawn")
    ];

    /// <summary>A count for every label, in the order given; the ones with nothing are left out.</summary>
    private static List<ReportSliceDto> Slices((string Id, string Label)[] labels, IEnumerable<string> values)
    {
        var counts = values.GroupBy(v => v).ToDictionary(g => g.Key, g => g.Count());
        return labels
            .Select(l => new ReportSliceDto(l.Id, l.Label, counts.GetValueOrDefault(l.Id)))
            .Where(s => s.Count > 0)
            .ToList();
    }

    /// <summary>The last six months, oldest first, counted in Indian time.</summary>
    private static List<ReportMonthDto> Months(
        IEnumerable<DateTimeOffset> enquiries,
        IEnumerable<DateTimeOffset> bookings,
        IEnumerable<DateTimeOffset> applications,
        IEnumerable<DateTimeOffset> admitted)
    {
        static string Key(DateTimeOffset at) => at.ToOffset(Ist).ToString("yyyy-MM", CultureInfo.InvariantCulture);
        static Dictionary<string, int> Count(IEnumerable<DateTimeOffset> dates) =>
            dates.GroupBy(Key).ToDictionary(g => g.Key, g => g.Count());

        var e = Count(enquiries);
        var b = Count(bookings);
        var a = Count(applications);
        var d = Count(admitted);

        var now = DateTimeOffset.UtcNow.ToOffset(Ist);
        var first = new DateTime(now.Year, now.Month, 1).AddMonths(-(MonthsShown - 1));

        return Enumerable.Range(0, MonthsShown)
            .Select(i => first.AddMonths(i))
            .Select(m =>
            {
                var key = m.ToString("yyyy-MM", CultureInfo.InvariantCulture);
                return new ReportMonthDto(
                    key,
                    m.ToString("MMM", CultureInfo.InvariantCulture),
                    e.GetValueOrDefault(key),
                    b.GetValueOrDefault(key),
                    a.GetValueOrDefault(key),
                    d.GetValueOrDefault(key));
            })
            .ToList();
    }
}
