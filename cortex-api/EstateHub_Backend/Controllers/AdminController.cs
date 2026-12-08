using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Enums;
using EstateHub.Utility.Dtos;
using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// The Super Admin's view of the whole platform, plus moderation. Everything
/// here is behind the superadmin role.
/// </summary>
[Authorize(Roles = "superadmin")]
public class AdminController(
    EstateHubContext db,
    IPropertyService properties,
    IServiceListingService listings,
    IBusinessService profiles,
    IRoomService rooms,
    LeadService leads) : ApiControllerBase
{
    /* ------------------------------ dashboard ------------------------------ */

    [HttpGet("dashboard")]
    public async Task<ActionResult<DashboardDto>> Dashboard(
        [FromQuery] int days = 14, CancellationToken ct = default)
    {
        var properties = await db.Properties
            .Select(p => new { p.Status, p.Category, p.CityId, p.CreatedAt })
            .ToListAsync(ct);

        var listings = await db.ServiceListings
            .Select(l => new { l.Status, l.GroupId, l.CategoryId, l.CityId, l.CreatedAt })
            .ToListAsync(ct);

        var recipients = await db.LeadRecipients
            .Select(r => new { r.Status, r.Lead!.CategoryId, r.Lead.CreatedAt })
            .ToListAsync(ct);

        // Rooms are a third kind of submission, moderated like the other two.
        var rooms = await db.RoomListings
            .Select(r => new { r.Status, r.State, r.CityId, r.CreatedAt })
            .ToListAsync(ct);

        var beds = await db.RoomBeds
            .Where(b => b.Room!.State == ListingState.Live)
            .Select(b => b.Status)
            .ToListAsync(ct);

        var leadDates = await db.Leads.Select(l => l.CreatedAt).ToListAsync(ct);
        var groups = await db.ServiceGroups.OrderBy(g => g.SortOrder).ToListAsync(ct);
        var cityNames = await db.Cities.ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var categoryNames = await db.ServiceCategories
            .ToDictionaryAsync(c => c.Id, c => new { c.Name, c.GroupId }, ct);

        var submissionTotal = properties.Count + listings.Count + rooms.Count;
        var approved = properties.Count(p => p.Status == ModerationStatus.Approved) +
                       listings.Count(l => l.Status == ModerationStatus.Approved) +
                       rooms.Count(r => r.Status == ModerationStatus.Approved);
        var pending = properties.Count(p => p.Status == ModerationStatus.Pending) +
                      listings.Count(l => l.Status == ModerationStatus.Pending) +
                      rooms.Count(r => r.Status == ModerationStatus.Pending);

        SliceDto[] StatusSlices(IEnumerable<ModerationStatus> all)
        {
            var list = all.ToList();
            return
            [
                new("Approved", list.Count(s => s == ModerationStatus.Approved), "var(--green)"),
                new("Pending",  list.Count(s => s == ModerationStatus.Pending),  "var(--amber)"),
                new("Rejected", list.Count(s => s == ModerationStatus.Rejected), "var(--red)")
            ];
        }

        var coverage = groups.Select(g =>
        {
            var total = categoryNames.Count(c => c.Value.GroupId == g.Id);
            var covered = listings
                .Where(l => l.GroupId == g.Id && l.Status == ModerationStatus.Approved)
                .Select(l => l.CategoryId)
                .Distinct()
                .Count();
            return new CoverageDto(
                g.Id, g.Name, covered, total,
                total == 0 ? 0 : (int)Math.Round(covered / (double)total * 100),
                g.Accent);
        }).ToList();

        var dto = new DashboardDto(
            PropertyCount: properties.Count,
            LivePropertyCount: properties.Count(p => p.Status == ModerationStatus.Approved),
            ListingCount: listings.Count,
            LiveListingCount: listings.Count(l => l.Status == ModerationStatus.Approved),
            RoomCount: rooms.Count,
            LiveRoomCount: rooms.Count(r =>
                r.Status == ModerationStatus.Approved && r.State == ListingState.Live),
            BedCount: beds.Count,
            BedsFree: beds.Count(b => b == BedStatus.Available),
            LeadCount: leadDates.Count,
            WonCount: recipients.Count(r => r.Status == LeadStatus.Won),
            BusinessCount: await db.Businesses.CountAsync(b => b.Categories.Any(), ct),
            PendingTotal: pending,
            ApprovalRate: submissionTotal == 0
                ? 0
                : (int)Math.Round(approved / (double)submissionTotal * 100),
            ResponseRate: recipients.Count == 0
                ? 0
                : (int)Math.Round(
                    recipients.Count(r => r.Status != LeadStatus.New) / (double)recipients.Count * 100),

            SubmissionStatus: StatusSlices(
                properties.Select(p => p.Status)
                    .Concat(listings.Select(l => l.Status))
                    .Concat(rooms.Select(r => r.Status))),

            PropertyMix:
            [
                new("Sites (Lands)", properties.Count(p => p.Category == PropertyCategory.Site), "var(--green)"),
                new("Houses", properties.Count(p => p.Category == PropertyCategory.House), "var(--blue)"),
                new("Co-working Spaces", properties.Count(p => p.Category == PropertyCategory.Coworking), "var(--rust)")
            ],

            BedMix:
            [
                new("Free", beds.Count(b => b == BedStatus.Available), "var(--green)"),
                new("Held", beds.Count(b => b == BedStatus.Reserved), "var(--amber)"),
                new("Taken", beds.Count(b => b == BedStatus.Occupied), "var(--blue)")
            ],

            ListingsByGroup: groups
                .Select(g => new SliceDto(g.Name, listings.Count(l => l.GroupId == g.Id), g.Accent))
                .ToList(),

            LeadPipeline:
            [
                new("New",       recipients.Count(r => r.Status == LeadStatus.New),       "var(--blue)"),
                new("Contacted", recipients.Count(r => r.Status == LeadStatus.Contacted), "var(--amber)"),
                new("Quoted",    recipients.Count(r => r.Status == LeadStatus.Quoted),    "var(--amber)"),
                new("Won",       recipients.Count(r => r.Status == LeadStatus.Won),       "var(--green)"),
                new("Lost",      recipients.Count(r => r.Status == LeadStatus.Lost),      "var(--red)")
            ],

            TopCategories: recipients
                .Where(r => r.CategoryId is not null)
                .GroupBy(r => r.CategoryId!)
                .Select(g => new SliceDto(
                    categoryNames.TryGetValue(g.Key, out var c) ? c.Name : g.Key,
                    g.Count(),
                    groups.FirstOrDefault(x =>
                        categoryNames.TryGetValue(g.Key, out var cc) && cc.GroupId == x.Id)?.Accent))
                .OrderByDescending(s => s.Value)
                .Take(6)
                .ToList(),

            TopCities: properties.Select(p => p.CityId)
                .Concat(listings.Select(l => l.CityId))
                .Concat(rooms.Select(r => r.CityId))
                .GroupBy(c => c)
                .Select(g => new SliceDto(
                    cityNames.TryGetValue(g.Key, out var n) ? n : g.Key,
                    g.Count(),
                    "var(--blue)"))
                .OrderByDescending(s => s.Value)
                .Take(5)
                .ToList(),

            LeadsPerDay: PerDay(leadDates, days),
            SubmissionsPerDay: PerDay(
                properties.Select(p => p.CreatedAt)
                    .Concat(listings.Select(l => l.CreatedAt))
                    .Concat(rooms.Select(r => r.CreatedAt)), days),
            Coverage: coverage);

        return Ok(dto);
    }

    /// <summary>
    /// Counts per day for the trend charts. Only the ends and the middle carry
    /// a label — a fourteen-point axis is unreadable otherwise.
    /// </summary>
    private static List<PointDto> PerDay(IEnumerable<DateTimeOffset> stamps, int days)
    {
        var byDay = stamps
            .GroupBy(s => s.UtcDateTime.Date)
            .ToDictionary(g => g.Key, g => g.Count());

        var today = DateTime.UtcNow.Date;
        var points = new List<PointDto>(days);

        for (var i = days - 1; i >= 0; i--)
        {
            var day = today.AddDays(-i);
            var show = i == days - 1 || i == 0 || i == days / 2;
            points.Add(new PointDto(
                show ? day.ToString("d MMM") : "",
                byDay.TryGetValue(day, out var n) ? n : 0));
        }
        return points;
    }

    /* ------------------------------ businesses ----------------------------- */

    [HttpGet("businesses")]
    public async Task<ActionResult<IEnumerable<BusinessSummaryDto>>> Businesses(CancellationToken ct)
    {
        var rows = await db.Businesses
            .Include(b => b.Owner)
            .Include(b => b.Cities)
            .Include(b => b.Hours)
            .Include(b => b.Categories).ThenInclude(c => c.Category)
            .Include(b => b.Photos)
            .Include(b => b.Documents)
            .AsNoTracking()
            .ToListAsync(ct);

        var propertyCounts = await db.Properties
            .GroupBy(p => p.BusinessId)
            .Select(g => new { g.Key, N = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.N, ct);

        var listingCounts = await db.ServiceListings
            .GroupBy(l => l.BusinessId)
            .Select(g => new { g.Key, N = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.N, ct);

        var roomCounts = await db.RoomListings
            .GroupBy(r => r.BusinessId)
            .Select(g => new { g.Key, N = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.N, ct);

        var leadCounts = await db.LeadRecipients
            .GroupBy(r => r.BusinessId)
            .Select(g => new
            {
                g.Key,
                N = g.Count(),
                Won = g.Count(r => r.Status == LeadStatus.Won)
            })
            .ToDictionaryAsync(x => x.Key, x => x, ct);

        return Ok(rows.Select(b => new BusinessSummaryDto(
            b.Id,
            b.OwnerId,
            b.Owner?.FullName ?? "",
            b.TradeName,
            b.Phone,
            b.IsVerified,
            propertyCounts.GetValueOrDefault(b.Id),
            listingCounts.GetValueOrDefault(b.Id),
            roomCounts.GetValueOrDefault(b.Id),
            leadCounts.TryGetValue(b.Id, out var l) ? l.N : 0,
            leadCounts.TryGetValue(b.Id, out var w) ? w.Won : 0,
            b.Categories.Count,
            Mapping.Completeness(b))
        {
            // What the owner said the business offers, and the type that makes it.
            // The type chosen at sign-up comes first, as on the owner's own side.
            Type = OfferRules.TypeOf(
                b.GroupId,
                b.Categories.Where(c => c.Category is not null).Select(c => c.Category!.GroupId)),
            EduTrack = EducationTracks.Known(b.EduTrack),
            Offers = b.Categories
                .Select(c => c.Category?.Name ?? c.CategoryId)
                .OrderBy(n => n)
                .ToList()
        }));
    }

    /* ----------------------------- group report ---------------------------- */

    private static readonly TimeSpan Ist = TimeSpan.FromHours(5.5);

    /// <summary>
    /// One type of business — Home or Services — across CorHub: its owners,
    /// what they list, the enquiries and bookings it brings, and what its
    /// owners have paid this year. Education has its own, fuller report.
    /// </summary>
    [HttpGet("group-report")]
    public async Task<ActionResult<GroupReportDto>> GroupReport(
        [FromQuery] string group, CancellationToken ct)
    {
        var g = OfferRules.Known(group?.Trim().ToLowerInvariant());
        if (g is null)
        {
            return BadRequest(new { error = "Choose home, education or services." });
        }

        var groupRow = await db.ServiceGroups.AsNoTracking().FirstOrDefaultAsync(x => x.Id == g, ct);
        var cityNames = await db.Cities.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var categoryNames = await db.ServiceCategories.AsNoTracking()
            .ToDictionaryAsync(c => c.Id, c => new { c.Name, c.GroupId }, ct);

        // The owners of this type, by the same rule as the Businesses page.
        var businesses = (await db.Businesses.AsNoTracking()
                .Select(b => new
                {
                    b.Id,
                    b.OwnerId,
                    b.TradeName,
                    OwnerName = b.Owner!.FullName,
                    b.GroupId,
                    b.IsVerified,
                    Groups = b.Categories.Select(c => c.Category!.GroupId).ToList()
                })
                .ToListAsync(ct))
            .Where(b => OfferRules.TypeOf(b.GroupId, b.Groups) == g)
            .ToList();
        var ownerIds = businesses.Select(b => b.OwnerId).ToHashSet();

        var listings = await db.ServiceListings.AsNoTracking()
            .Where(l => l.GroupId == g)
            .Select(l => new { l.Id, l.BusinessId, l.Status, l.CategoryId, l.CityId, l.CreatedAt })
            .ToListAsync(ct);
        var listingIds = listings.Select(l => l.Id).ToHashSet();

        // Properties and rooms are Home's own kinds of listing.
        var home = g == "home";
        var properties = home
            ? await db.Properties.AsNoTracking()
                .Select(p => new { p.Status, p.CityId, p.CreatedAt })
                .ToListAsync(ct)
            : [];
        var rooms = home
            ? await db.RoomListings.AsNoTracking()
                .Select(r => new { r.Status, r.State, r.CityId, r.CreatedAt })
                .ToListAsync(ct)
            : [];
        var beds = home
            ? await db.RoomBeds.AsNoTracking()
                .Where(b => b.Room!.State == ListingState.Live)
                .Select(b => b.Status)
                .ToListAsync(ct)
            : [];
        var roomBookings = home ? await db.RoomBookings.CountAsync(ct) : 0;

        // Enquiries filed under this group, and what became of them.
        var leads = (await db.Leads.AsNoTracking()
                .Select(l => new { l.Id, l.GroupId, l.CategoryId, l.CreatedAt })
                .ToListAsync(ct))
            .Where(l => (l.GroupId ?? (l.CategoryId is not null && categoryNames.TryGetValue(l.CategoryId, out var c)
                ? c.GroupId
                : null)) == g)
            .ToList();
        var leadIds = leads.Select(l => l.Id).ToHashSet();
        var recipients = (await db.LeadRecipients.AsNoTracking()
                .Select(r => new { r.LeadId, r.BusinessId, r.Status })
                .ToListAsync(ct))
            .Where(r => leadIds.Contains(r.LeadId))
            .ToList();

        var bookings = (await db.ServiceBookings.AsNoTracking()
                .Select(b => new { b.ListingId, b.Status, b.CreatedAt })
                .ToListAsync(ct))
            .Where(b => listingIds.Contains(b.ListingId))
            .ToList();

        // This year's plan payments from owners of this type.
        var now = DateTimeOffset.UtcNow.ToOffset(Ist);
        var yearStart = new DateTimeOffset(now.Year, 1, 1, 0, 0, 0, Ist);
        var paid = (await db.SubscriptionPayments.AsNoTracking()
                .Where(p => p.Status == SubscriptionPaymentStatus.Paid && (p.PaidAt ?? p.UpdatedAt) >= yearStart)
                .Select(p => new { p.AccountId, p.Amount })
                .ToListAsync(ct))
            .Where(p => ownerIds.Contains(p.AccountId))
            .ToList();

        var accent = groupRow?.Accent ?? "var(--blue)";
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, Ist);
        var months = Enumerable.Range(0, 6)
            .Select(i => monthStart.AddMonths(i - 5))
            .Select(m =>
            {
                bool In(DateTimeOffset at)
                {
                    var t = at.ToOffset(Ist);
                    return t.Year == m.Year && t.Month == m.Month;
                }
                return new GroupReportMonthDto(
                    m.ToString("MMM yy"),
                    listings.Count(l => In(l.CreatedAt)) +
                        properties.Count(p => In(p.CreatedAt)) +
                        rooms.Count(r => In(r.CreatedAt)),
                    leads.Count(l => In(l.CreatedAt)),
                    bookings.Count(b => In(b.CreatedAt)));
            })
            .ToList();

        var listingCounts = listings.GroupBy(l => l.BusinessId).ToDictionary(x => x.Key, x => x.Count());
        var leadCounts = recipients.GroupBy(r => r.BusinessId)
            .ToDictionary(x => x.Key, x => new { N = x.Count(), Won = x.Count(r => r.Status == LeadStatus.Won) });

        return Ok(new GroupReportDto(
            g,
            groupRow?.Name ?? OfferRules.TypeName(g),
            Owners: businesses.Count,
            VerifiedOwners: businesses.Count(b => b.IsVerified),
            Listings: listings.Count,
            LiveListings: listings.Count(l => l.Status == ModerationStatus.Approved),
            Properties: properties.Count,
            LiveProperties: properties.Count(p => p.Status == ModerationStatus.Approved),
            Rooms: rooms.Count,
            LiveRooms: rooms.Count(r => r.Status == ModerationStatus.Approved && r.State == ListingState.Live),
            Beds: beds.Count,
            BedsFree: beds.Count(b => b == BedStatus.Available),
            Enquiries: leads.Count,
            Won: recipients.Count(r => r.Status == LeadStatus.Won),
            Bookings: bookings.Count,
            BookingsDone: bookings.Count(b => b.Status == ServiceBookingStatus.Completed),
            RoomBookings: roomBookings,
            PaidThisYear: paid.Sum(p => p.Amount),
            PaymentsThisYear: paid.Count,
            ByCategory: listings
                .GroupBy(l => l.CategoryId)
                .Select(x => new SliceDto(
                    categoryNames.TryGetValue(x.Key, out var c) ? c.Name : x.Key, x.Count(), accent))
                .OrderByDescending(s => s.Value)
                .Take(8)
                .ToList(),
            EnquiriesByCategory: leads
                .Where(l => l.CategoryId is not null)
                .GroupBy(l => l.CategoryId!)
                .Select(x => new SliceDto(
                    categoryNames.TryGetValue(x.Key, out var c) ? c.Name : x.Key, x.Count(), "var(--blue)"))
                .OrderByDescending(s => s.Value)
                .Take(8)
                .ToList(),
            TopCities: listings.Select(l => l.CityId)
                .Concat(properties.Select(p => p.CityId))
                .Concat(rooms.Select(r => r.CityId))
                .GroupBy(c => c)
                .Select(x => new SliceDto(cityNames.TryGetValue(x.Key, out var n) ? n : x.Key, x.Count(), "var(--blue)"))
                .OrderByDescending(s => s.Value)
                .Take(6)
                .ToList(),
            Months: months,
            TopOwners: businesses
                .Select(b => new GroupReportOwnerDto(
                    b.Id,
                    string.IsNullOrWhiteSpace(b.TradeName) ? b.OwnerName ?? "" : b.TradeName,
                    b.IsVerified,
                    listingCounts.GetValueOrDefault(b.Id),
                    leadCounts.TryGetValue(b.Id, out var lc) ? lc.N : 0,
                    leadCounts.TryGetValue(b.Id, out var wc) ? wc.Won : 0))
                .OrderByDescending(o => o.Enquiries)
                .ThenByDescending(o => o.Listings)
                .Take(8)
                .ToList()));
    }

    [HttpPost("businesses/set-verified")]
    public async Task<IActionResult> SetVerified(SetVerifiedRequest req, CancellationToken ct)
    {
        var (id, value) = (req.BusinessId, req.Verified);
        var business = await db.Businesses.FindAsync([id], ct);
        if (business is null)
        {
            return NotFound();
        }

        business.IsVerified = value;
        business.VerifiedAt = value ? DateTimeOffset.UtcNow : null;
        business.VerifiedBy = value ? AccountId : null;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Everything one business has done. Properties, listings and rooms come
    /// back at every status, because this screen is an administrator's view of
    /// the owner's own book — not the public directory.
    /// </summary>
    [HttpGet("businesses/{id:guid}/detail")]
    public async Task<ActionResult<OwnerDetailDto>> BusinessDetail(Guid id, CancellationToken ct)
    {
        if (!await db.Businesses.AnyAsync(b => b.Id == id, ct))
        {
            return NotFound(new { error = "That business no longer exists." });
        }

        var rows = await leads.InboxFor(id).AsNoTracking().ToListAsync(ct);

        return Ok(new OwnerDetailDto(
            await profiles.GetAsync(id, ct),
            await properties.MineAsync(id, null, ct),
            await listings.MineAsync(id, ct),
            rows.Select(r => r.ToDto()).ToList(),
            await rooms.MineAsync(id, ct)));
    }

    /* ------------------------------ moderation ----------------------------- */

    /*
     * The approval queue. These read every row whatever its status, which is
     * what separates them from the public browse endpoints — an owner's
     * submission is invisible everywhere else until it has been approved here.
     */

    /// <summary>
    /// Every property submitted to the platform. `?status=pending` is the
    /// queue; category and q narrow it further. Pending sorts first.
    /// </summary>
    [HttpGet("properties")]
    public async Task<ActionResult<IEnumerable<PropertyDto>>> Properties(
        [FromQuery] string? status,
        [FromQuery] string? category,
        [FromQuery] string? q,
        CancellationToken ct = default) =>
        Ok(await properties.ForReviewAsync(status, category, q, ct));

    /// <summary>Every service listing submitted to the platform.</summary>
    [HttpGet("service-listings")]
    public async Task<ActionResult<IEnumerable<ServiceListingDto>>> ServiceListings(
        [FromQuery] string? status,
        [FromQuery] string? group,
        [FromQuery] string? q,
        CancellationToken ct = default) =>
        Ok(await listings.ForReviewAsync(status, group, q, ct));

    /// <summary>
    /// How much is waiting, by kind. Drives the queue badges without pulling
    /// down the rows themselves.
    /// </summary>
    [HttpGet("moderation/counts")]
    public async Task<ActionResult<OwnerModerationDto>> ModerationCounts(CancellationToken ct) =>
        Ok(new OwnerModerationDto(
            await Moderation.CountAsync(db.Properties, ct),
            await Moderation.CountAsync(db.ServiceListings, ct),
            await Moderation.CountAsync(db.RoomListings, ct)));

    /// <summary>
    /// Approves or rejects a service listing. Returns the updated row so the
    /// screen can redraw it without re-reading the whole queue.
    /// </summary>
    [HttpPost("service-listings/set-status")]
    public async Task<ActionResult<ServiceListingDto>> ModerateListing(
        ModerateRequest req, CancellationToken ct)
    {
        if (!Moderation.TryParse(req.Status, out var status))
        {
            return BadRequest(new { error = "Unknown status." });
        }

        return Render(await listings.ModerateAsync(req.Id, status, req.Reason, AccountId!.Value, ct));
    }

    /// <summary>Approves or rejects a property.</summary>
    [HttpPost("properties/set-status")]
    public async Task<ActionResult<PropertyDto>> ModerateProperty(
        ModerateRequest req, CancellationToken ct)
    {
        if (!Moderation.TryParse(req.Status, out var status))
        {
            return BadRequest(new { error = "Unknown status." });
        }

        return Render(await properties.ModerateAsync(req.Id, status, req.Reason, AccountId!.Value, ct));
    }

    /* ------------------------------- plumbing ------------------------------ */

    private ActionResult<T> Render<T>(Result<T> result) => result.Ok
        ? Ok(result.Value)
        : result.Code switch
        {
            ResultCode.NotFound => NotFound(new { error = result.Error }),
            ResultCode.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.Error }),
            _ => BadRequest(new { error = result.Error })
        };
}
