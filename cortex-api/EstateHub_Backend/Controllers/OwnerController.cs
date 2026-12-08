using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using EstateHub.BusinessLayer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Everything an owner does with their own listings and money. Scoped to the
/// caller's business throughout — an owner can never read or change another's.
///
/// State changes are POST with the id in the body: the deployment target
/// rejects PUT, DELETE and PATCH.
/// </summary>
[Authorize(Roles = "owner,superadmin")]
[Route("api/owner")]
public class OwnerController(EstateHubContext db, ISubscriptionService subscriptions) : ApiControllerBase
{
    /// <summary>
    /// The caller's business. A super admin looking in works on the seeded
    /// demo business, which is what the Angular app does too.
    /// </summary>
    private async Task<Guid?> MyBusiness(CancellationToken ct)
    {
        if (BusinessId is not null)
        {
            return BusinessId;
        }
        if (!IsSuperAdmin)
        {
            return null;
        }
        return await db.Businesses.OrderBy(b => b.CreatedAt).Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct);
    }

    /* ------------------------------ moderation ----------------------------- */

    /// <summary>
    /// Where the owner's submissions stand with the Super Admin: the same
    /// pending / approved / rejected split for properties, services and rooms.
    ///
    /// One call rather than three, because it is drawn as one strip and three
    /// round trips to fill one row of numbers is three too many.
    /// </summary>
    [HttpGet("moderation")]
    public async Task<ActionResult<OwnerModerationDto>> ModerationSummary(CancellationToken ct)
    {
        var businessId = await MyBusiness(ct);
        if (businessId is null)
        {
            var none = new ModerationCountsDto(0, 0, 0, 0);
            return Ok(new OwnerModerationDto(none, none, none));
        }

        return Ok(new OwnerModerationDto(
            await Moderation.CountAsync(db.Properties.Where(p => p.BusinessId == businessId), ct),
            await Moderation.CountAsync(db.ServiceListings.Where(l => l.BusinessId == businessId), ct),
            await Moderation.CountAsync(db.RoomListings.Where(r => r.BusinessId == businessId), ct)));
    }

    /* ------------------------------ properties ----------------------------- */

    /// <summary>
    /// The owner's properties, optionally one state at a time. That is what
    /// drives the Live / Sold / Rented / Removed tabs.
    /// </summary>
    [HttpGet("properties")]
    public async Task<ActionResult<IEnumerable<PropertyDto>>> Properties(
        [FromQuery] string? state, CancellationToken ct = default)
    {
        var businessId = await MyBusiness(ct);
        if (businessId is null)
        {
            return Ok(Array.Empty<PropertyDto>());
        }

        var q = db.Properties
            .Include(p => p.Business)
            .Include(p => p.City)
            .Include(p => p.Amenities)
            .Include(p => p.Images)
            .Include(p => p.Documents)
            .Where(p => p.BusinessId == businessId);

        if (!string.IsNullOrWhiteSpace(state) &&
            Enum.TryParse<ListingState>(state, ignoreCase: true, out var wanted))
        {
            q = q.Where(p => p.State == wanted);
        }

        var rows = await q.OrderByDescending(p => p.CreatedAt).AsNoTracking().ToListAsync(ct);
        return Ok(rows.Select(r => r.ToDto()));
    }

    [HttpGet("properties/counts")]
    public async Task<ActionResult<StateCountsDto>> PropertyCounts(CancellationToken ct)
    {
        var businessId = await MyBusiness(ct);
        if (businessId is null)
        {
            return Ok(new StateCountsDto(0, 0, 0, 0, 0));
        }

        var byState = await db.Properties
            .Where(p => p.BusinessId == businessId)
            .GroupBy(p => p.State)
            .Select(g => new { State = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        int n(ListingState s) => byState.FirstOrDefault(x => x.State == s)?.Count ?? 0;
        return Ok(new StateCountsDto(
            n(ListingState.Live), n(ListingState.Sold), n(ListingState.Rented),
            n(ListingState.Removed), byState.Sum(x => x.Count)));
    }

    /// <summary>Marks a property sold, rented, removed, or back on the market.</summary>
    [HttpPost("properties/set-state")]
    public async Task<IActionResult> SetPropertyState(SetListingStateRequest req, CancellationToken ct)
    {
        var businessId = await MyBusiness(ct);
        var row = await db.Properties.FindAsync([req.Id], ct);

        if (row is null)
        {
            return NotFound();
        }
        if (!IsSuperAdmin && row.BusinessId != businessId)
        {
            return Forbid();
        }
        if (!Enum.TryParse<ListingState>(req.State, ignoreCase: true, out var state))
        {
            return BadRequest(new { error = "Unknown state." });
        }

        // Only a rental can be marked rented, and only a sale can be sold.
        if (state == ListingState.Rented && row.Listing != ListingType.Rent)
        {
            return BadRequest(new { error = "This is listed for sale, so it cannot be marked rented." });
        }
        if (state == ListingState.Sold && row.Listing != ListingType.Sale)
        {
            return BadRequest(new { error = "This is listed for rent, so it cannot be marked sold." });
        }

        // Putting a withdrawn property back is offering it again, so it needs
        // a place in the owner's allowance the same way adding one does.
        if (state == ListingState.Live && !IsSuperAdmin && AccountId is not null)
        {
            var blocked = await subscriptions.BlockedFromRelistingAsync(
                AccountId.Value, ModeratedEntity.Property, row.Id, ct);
            if (blocked is not null)
            {
                return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked });
            }
        }

        row.State = state;
        row.StateChangedAt = state == ListingState.Live ? null : DateTimeOffset.UtcNow;
        row.ClosedAmount = state is ListingState.Sold or ListingState.Rented
            ? req.ClosedAmount ?? row.Price
            : null;

        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Creates a property for the caller's business.</summary>
    [HttpPost("properties")]
    public async Task<ActionResult<PropertyDto>> CreateProperty(
        CreatePropertyRequest req, CancellationToken ct)
    {
        var businessId = await MyBusiness(ct);
        if (businessId is null)
        {
            return BadRequest(new { error = "Fill in your business profile first." });
        }
        if (!Enum.TryParse<PropertyCategory>(req.Category, ignoreCase: true, out var category))
        {
            return BadRequest(new { error = "Unknown property category." });
        }
        if (!Enum.TryParse<ListingType>(req.Listing, ignoreCase: true, out var listing))
        {
            return BadRequest(new { error = "Listing must be rent or sale." });
        }
        if (string.IsNullOrWhiteSpace(req.Title) || req.Price <= 0)
        {
            return BadRequest(new { error = "Give it a title and a price." });
        }

        // The same plan rule as POST /api/properties (27 Nov 2026): this door must not skip it.
        if (!IsSuperAdmin && AccountId is not null)
        {
            var blocked = await subscriptions.BlockedFromAddingPropertyAsync(AccountId.Value, req.Listing, ct);
            if (blocked is not null)
            {
                return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked });
            }
        }

        var row = new Property
        {
            BusinessId = businessId.Value,
            Title = req.Title.Trim(),
            Category = category,
            Listing = listing,
            Price = req.Price,
            Locality = req.Locality,
            CityId = req.CityId,
            Area = req.Area,
            // The UI sends "sq.ft"; the enum member is SqFt.
            AreaUnit = Enum.TryParse<AreaUnit>(req.AreaUnit?.Replace(".", ""), true, out var unit)
                ? unit
                : null,
            Beds = req.Beds,
            Baths = req.Baths,
            Furnishing = req.Furnishing,
            Facing = req.Facing,
            Approval = req.Approval,
            Seats = req.Seats,
            Description = req.Description
        };

        db.Properties.Add(row);
        await db.SaveChangesAsync(ct);

        foreach (var a in req.Amenities ?? [])
        {
            db.PropertyAmenities.Add(new PropertyAmenity { PropertyId = row.Id, Amenity = a });
        }
        for (var i = 0; i < (req.Images?.Count ?? 0); i++)
        {
            db.PropertyImages.Add(
                new PropertyImage { PropertyId = row.Id, Url = req.Images![i], SortOrder = i });
        }
        await db.SaveChangesAsync(ct);

        var saved = await db.Properties
            .Include(p => p.Business).Include(p => p.City)
            .Include(p => p.Amenities).Include(p => p.Images).Include(p => p.Documents)
            .AsNoTracking()
            .FirstAsync(p => p.Id == row.Id, ct);

        return Ok(saved.ToDto());
    }

    /* --------------------------- service listings -------------------------- */

    [HttpPost("service-listings/set-state")]
    public async Task<IActionResult> SetListingState(SetListingStateRequest req, CancellationToken ct)
    {
        var businessId = await MyBusiness(ct);
        var row = await db.ServiceListings.FindAsync([req.Id], ct);

        if (row is null)
        {
            return NotFound();
        }
        if (!IsSuperAdmin && row.BusinessId != businessId)
        {
            return Forbid();
        }
        if (!Enum.TryParse<ListingState>(req.State, ignoreCase: true, out var state))
        {
            return BadRequest(new { error = "Unknown state." });
        }
        // A service is offered or withdrawn; it is never sold or rented.
        if (state is ListingState.Sold or ListingState.Rented)
        {
            return BadRequest(new { error = "A service can only be live or removed." });
        }

        // Putting a removed service back uses one of the owner's places
        // (4, or 6 on a paid plan), so it is checked the same way as adding one.
        if (state == ListingState.Live && !IsSuperAdmin && AccountId is not null)
        {
            var blocked = await subscriptions.BlockedFromRelistingAsync(
                AccountId.Value, ModeratedEntity.ServiceListing, row.Id, ct);
            if (blocked is not null)
            {
                return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked });
            }
        }

        row.State = state;
        row.StateChangedAt = state == ListingState.Live ? null : DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /* -------------------------------- expenses ----------------------------- */

    [HttpGet("expenses")]
    public async Task<ActionResult<IEnumerable<ExpenseDto>>> Expenses(CancellationToken ct)
    {
        var businessId = await MyBusiness(ct);
        if (businessId is null)
        {
            return Ok(Array.Empty<ExpenseDto>());
        }

        var rows = await db.Expenses
            .Where(e => e.BusinessId == businessId)
            .OrderByDescending(e => e.SpentOn)
            .AsNoTracking()
            .ToListAsync(ct);

        return Ok(rows.Select(e =>
            new ExpenseDto(e.Id, e.Category, e.Note, e.Amount, e.SpentOn, e.CreatedAt)));
    }

    [HttpPost("expenses")]
    public async Task<ActionResult<ExpenseDto>> AddExpense(CreateExpenseRequest req, CancellationToken ct)
    {
        var businessId = await MyBusiness(ct);
        if (businessId is null)
        {
            return BadRequest(new { error = "Fill in your business profile first." });
        }
        if (req.Amount <= 0)
        {
            return BadRequest(new { error = "Enter an amount greater than zero." });
        }
        if (string.IsNullOrWhiteSpace(req.Category))
        {
            return BadRequest(new { error = "Give the spend a category." });
        }

        var row = new Expense
        {
            BusinessId = businessId.Value,
            Category = req.Category.Trim(),
            Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim(),
            Amount = req.Amount,
            SpentOn = req.SpentOn
        };

        db.Expenses.Add(row);
        await db.SaveChangesAsync(ct);
        return Ok(new ExpenseDto(row.Id, row.Category, row.Note, row.Amount, row.SpentOn, row.CreatedAt));
    }

    [HttpPost("expenses/remove")]
    public async Task<IActionResult> RemoveExpense(RemoveExpenseRequest req, CancellationToken ct)
    {
        var businessId = await MyBusiness(ct);
        var row = await db.Expenses.FindAsync([req.ExpenseId], ct);

        if (row is null)
        {
            return NotFound();
        }
        if (!IsSuperAdmin && row.BusinessId != businessId)
        {
            return Forbid();
        }

        db.Expenses.Remove(row);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /* ------------------------------- dashboard ----------------------------- */

    [HttpGet("dashboard")]
    public async Task<ActionResult<OwnerDashboardDto>> Dashboard(
        [FromQuery] int months = 6, CancellationToken ct = default)
    {
        var businessId = await MyBusiness(ct);
        if (businessId is null)
        {
            return Ok(EmptyDashboard());
        }

        var properties = await db.Properties
            .Where(p => p.BusinessId == businessId)
            .Select(p => new { p.State, p.Listing, p.Price, p.ClosedAmount, p.StateChangedAt })
            .ToListAsync(ct);

        var expenses = await db.Expenses
            .Where(e => e.BusinessId == businessId)
            .Select(e => new { e.Amount, e.Category, e.SpentOn })
            .ToListAsync(ct);

        var recipients = await db.LeadRecipients
            .Where(r => r.BusinessId == businessId)
            .Select(r => r.Status)
            .ToListAsync(ct);

        // Rooms are let by the bed, so the count that matters is the beds.
        // A bed can carry its own rate; otherwise the room's rate applies.
        var beds = await db.RoomBeds
            .Where(b => b.Room!.BusinessId == businessId && b.Room.State == ListingState.Live)
            .Select(b => new { b.Status, Rent = b.Rent ?? b.Room!.RentPerBed })
            .ToListAsync(ct);

        var roomsLive = await db.RoomListings.CountAsync(
            r => r.BusinessId == businessId && r.State == ListingState.Live, ct);

        var bedsFree = beds.Count(b => b.Status == BedStatus.Available);
        var bedsHeld = beds.Count(b => b.Status == BedStatus.Reserved);
        var bedsTaken = beds.Count(b => b.Status == BedStatus.Occupied);

        // Only the beds somebody is actually in bring money in.
        var roomRent = beds.Where(b => b.Status == BedStatus.Occupied).Sum(b => b.Rent);

        // What the beds have actually brought in: money received against bills
        // raised for a bed. Dated by the receipt, so it lands in the right
        // month on the chart — rent expected and rent collected are not the
        // same thing, and both are worth seeing.
        var bedPayments = await db.Payments
            .Where(p => p.Invoice!.BusinessId == businessId
                     && p.Invoice.BedId != null
                     && p.Invoice.Status != InvoiceStatus.Cancelled)
            .Select(p => new { p.Amount, p.ReceivedOn })
            .ToListAsync(ct);

        var bedBills = await db.Invoices
            .Where(i => i.BusinessId == businessId
                     && i.BedId != null
                     && i.Status != InvoiceStatus.Cancelled
                     && i.Status != InvoiceStatus.Draft)
            .Select(i => new
            {
                Total = i.Lines.Sum(l => l.Quantity * l.Rate) - i.Discount,
                Tax = i.TaxPercent,
                Paid = i.Payments.Sum(p => p.Amount)
            })
            .ToListAsync(ct);

        var roomCollected = bedPayments.Sum(p => p.Amount);
        var roomOwed = bedBills.Sum(b =>
            Math.Max(0, b.Total + Math.Round(b.Total * b.Tax / 100m, 2) - b.Paid));

        var sold = properties.Where(p => p.State == ListingState.Sold).ToList();
        var rented = properties.Where(p => p.State == ListingState.Rented).ToList();

        var salesTotal = sold.Sum(p => p.ClosedAmount ?? p.Price);
        var rentalMonthly = rented.Sum(p => p.ClosedAmount ?? p.Price);
        var spend = expenses.Sum(e => e.Amount);

        // The last `months` months, oldest first.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var series = new List<MoneyPointDto>();
        for (var i = months - 1; i >= 0; i--)
        {
            var month = new DateOnly(today.Year, today.Month, 1).AddMonths(-i);
            var next = month.AddMonths(1);
            bool inMonth(DateTimeOffset? at) =>
                at is not null && DateOnly.FromDateTime(at.Value.UtcDateTime) >= month
                              && DateOnly.FromDateTime(at.Value.UtcDateTime) < next;

            series.Add(new MoneyPointDto(
                month.ToString("MMM"),
                sold.Where(p => inMonth(p.StateChangedAt)).Sum(p => p.ClosedAmount ?? p.Price),
                rented.Where(p => inMonth(p.StateChangedAt)).Sum(p => p.ClosedAmount ?? p.Price),
                bedPayments.Where(p => p.ReceivedOn >= month && p.ReceivedOn < next).Sum(p => p.Amount),
                expenses.Where(e => e.SpentOn >= month && e.SpentOn < next).Sum(e => e.Amount)));
        }

        var palette = new[] { "var(--rust)", "var(--blue)", "var(--green)", "var(--amber)", "var(--red)" };
        var byCategory = expenses
            .GroupBy(e => e.Category)
            .Select(g => new { g.Key, Total = g.Sum(x => x.Amount) })
            .OrderByDescending(x => x.Total)
            .Take(5)
            .Select((x, i) => new SliceDto(x.Key, (int)x.Total, palette[i % palette.Length]))
            .ToList();

        var answered = recipients.Count(s => s != LeadStatus.New);

        return Ok(new OwnerDashboardDto(
            salesTotal,
            rentalMonthly,
            spend,
            // Bed rent is rent: a PG owner's month is mostly this.
            salesTotal + rentalMonthly + roomRent - spend,
            properties.Count(p => p.State == ListingState.Live),
            sold.Count,
            rented.Count,
            await db.ServiceListings.CountAsync(
                l => l.BusinessId == businessId && l.State == ListingState.Live, ct),
            roomsLive,
            beds.Count,
            bedsFree,
            roomRent,
            roomCollected,
            roomOwed,
            recipients.Count,
            recipients.Count(s => s == LeadStatus.Won),
            recipients.Count == 0 ? 0 : (int)Math.Round(100.0 * answered / recipients.Count),
            series,
            byCategory,
            new List<SliceDto>
            {
                new("Live", properties.Count(p => p.State == ListingState.Live), "var(--green)"),
                new("Sold", sold.Count, "var(--blue)"),
                new("Rented", rented.Count, "var(--rust)"),
                new("Removed", properties.Count(p => p.State == ListingState.Removed), "var(--ink-4)")
            },
            new List<SliceDto>
            {
                new("Free", bedsFree, "var(--green)"),
                new("Held", bedsHeld, "var(--amber)"),
                new("Taken", bedsTaken, "var(--blue)")
            },
            new List<SliceDto>
            {
                new("New", recipients.Count(s => s == LeadStatus.New), "var(--blue)"),
                new("Contacted", recipients.Count(s => s == LeadStatus.Contacted), "var(--amber)"),
                new("Quoted", recipients.Count(s => s == LeadStatus.Quoted), "var(--amber)"),
                new("Won", recipients.Count(s => s == LeadStatus.Won), "var(--green)"),
                new("Lost", recipients.Count(s => s == LeadStatus.Lost), "var(--red)")
            }));
    }

    private static OwnerDashboardDto EmptyDashboard() => new(
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        new List<MoneyPointDto>(), new List<SliceDto>(),
        new List<SliceDto>(), new List<SliceDto>(), new List<SliceDto>());
}
