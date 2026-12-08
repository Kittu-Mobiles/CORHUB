using EstateHub.DataAccess.Context;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using EstateHub.BusinessLayer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Account administration. Super Admin only, including the read — the list
/// carries every account on the platform.
/// </summary>
[Authorize(Roles = "superadmin")]
public class AccountsController(EstateHubContext db) : ApiControllerBase
{
    [HttpGet("")]
    public async Task<ActionResult<IEnumerable<AccountDto>>> All(CancellationToken ct)
    {
        var accounts = await db.Accounts
            .AsNoTracking()
            .OrderBy(a => a.CreatedAt)
            .ToListAsync(ct);

        var businesses = await db.Businesses
            .AsNoTracking()
            .Select(b => new { b.Id, b.OwnerId })
            .ToDictionaryAsync(b => b.OwnerId, b => (Guid?)b.Id, ct);

        return Ok(accounts.Select(a =>
            a.ToDto(businesses.TryGetValue(a.Id, out var bid) ? bid : null)));
    }

    /// <summary>
    /// One customer's file: every requirement they posted and every
    /// conversation they hold, for the Super Admin's account screen.
    ///
    /// This answers the customer side only. An owner's listings and properties
    /// hang off their business rather than their account, so those come from
    /// <c>/admin/businesses/{id}/detail</c> instead.
    /// </summary>
    [HttpGet("{id:guid}/activity")]
    public async Task<ActionResult<CustomerActivityDto>> Activity(Guid id, CancellationToken ct)
    {
        var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        if (account is null)
        {
            return NotFound(new { error = "That account no longer exists." });
        }

        var leads = await db.Leads
            .Where(l => l.CustomerId == id)
            .Include(l => l.Category)
            .Include(l => l.Service)
            .Include(l => l.Recipients)
            .OrderByDescending(l => l.CreatedAt)
            .AsNoTracking()
            .ToListAsync(ct);

        // Whatever each enquiry was actually about, named once here so the
        // table can show a subject rather than a row of bare ids.
        var listingIds = leads.Where(l => l.ListingId is not null).Select(l => l.ListingId!.Value).ToList();
        var propertyIds = leads.Where(l => l.PropertyId is not null).Select(l => l.PropertyId!.Value).ToList();

        var listings_ = await db.ServiceListings
            .Where(l => listingIds.Contains(l.Id))
            .Select(l => new { l.Id, l.Title, Business = l.Business!.TradeName })
            .AsNoTracking()
            .ToDictionaryAsync(x => x.Id, ct);

        var properties_ = await db.Properties
            .Where(p => propertyIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Title, p.Listing, Business = p.Business!.TradeName })
            .AsNoTracking()
            .ToDictionaryAsync(x => x.Id, ct);

        var enquiries = leads.Select(l =>
        {
            listings_.TryGetValue(l.ListingId ?? Guid.Empty, out var listing);
            properties_.TryGetValue(l.PropertyId ?? Guid.Empty, out var property);

            // A property enquiry is a purchase or a tenancy depending on how the
            // property was listed; anything else is somebody wanting a job done.
            var kind = property is null
                ? "Service"
                : property.Listing == ListingType.Sale ? "Buy" : "Rental";

            var subject = listing?.Title
                          ?? property?.Title
                          ?? l.Service?.Name
                          ?? l.Category?.Name
                          ?? "General enquiry";

            var sentTo = listing?.Business
                         ?? property?.Business
                         ?? (l.Recipients.Count == 1 ? "1 business" : $"{l.Recipients.Count} businesses");

            // The furthest any recipient took it. A job somebody won is the
            // honest answer for the customer, even if three others ignored it.
            var status = l.Recipients.Count == 0
                ? "Reached nobody"
                : l.Recipients.Max(r => r.Status).ToString();

            return new CustomerEnquiryDto(
                l.Id, kind, subject, l.Category?.Name, sentTo, l.Recipients.Count,
                l.CityId, l.Locality, l.Requirement, l.BudgetNote,
                l.Urgency.ToString(), status, l.CreatedAt);
        }).ToList();

        var threads = await db.MessageThreads
            .Where(t => t.CustomerId == id)
            .OrderByDescending(t => t.LastMessageAt)
            .Select(t => new CustomerConversationDto(
                t.Id,
                t.Listing != null ? t.Listing.Title
                    : t.Property != null ? t.Property.Title
                    : t.Room != null ? t.Room.Title
                    : "General enquiry",
                t.Business!.TradeName,
                t.Messages.Count,
                t.Messages.Count(m => m.FromOwner && m.ReadAt == null),
                t.LastMessageAt))
            .AsNoTracking()
            .ToListAsync(ct);

        return Ok(new CustomerActivityDto(
            account.Id, account.FullName, account.Email, account.Phone,
            account.Role.ToString().ToLowerInvariant(), account.CreatedAt,
            enquiries, threads));
    }

    /// <summary>What removing this account would take with it, deleting nothing.</summary>
    [HttpGet("{id:guid}/removal-preview")]
    public async Task<ActionResult<RemovalImpactDto>> Preview(Guid id, CancellationToken ct)
    {
        var impact = await Impact(id, ct);
        return impact is null ? NotFound() : Ok(impact);
    }

    /// <summary>
    /// Removes the account and everything it owned.
    ///
    /// POST rather than DELETE: the deployment target rejects DELETE, so the
    /// id travels in the body.
    /// </summary>
    [HttpPost("remove")]
    public async Task<ActionResult<RemoveAccountResponse>> Remove(
        RemoveAccountRequest req, CancellationToken ct)
    {
        var impact = await Impact(req.AccountId, ct);
        if (impact is null)
        {
            return NotFound(new { error = "That account no longer exists." });
        }
        if (impact.Blocker is not null)
        {
            return BadRequest(new { error = impact.Blocker });
        }

        // The context retries on transient SQL failures, and that execution
        // strategy refuses a hand-rolled transaction — the whole unit has to be
        // retriable together. So the transaction runs inside the strategy.
        var strategy = db.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            // lead_recipient → business is NoAction (SQL Server refuses multiple
            // cascade paths), so those rows go by hand. Business → property and
            // business → service_listing do cascade.
            var businessId = await db.Businesses
                .Where(b => b.OwnerId == req.AccountId)
                .Select(b => (Guid?)b.Id)
                .FirstOrDefaultAsync(ct);

            if (businessId is not null)
            {
                var recipients = await db.LeadRecipients
                    .Where(r => r.BusinessId == businessId)
                    .ToListAsync(ct);
                db.LeadRecipients.RemoveRange(recipients);
                await db.SaveChangesAsync(ct);

                // Message threads cascade from the business, but they also
                // point at the properties and listings cascading away at the
                // same moment, and those references are NoAction. Detaching
                // them first means the order the server picks cannot matter.
                await db.MessageThreads
                    .Where(t => t.BusinessId == businessId)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(t => t.PropertyId, (Guid?)null)
                              .SetProperty(t => t.ListingId, (Guid?)null)
                              .SetProperty(t => t.RoomId, (Guid?)null),
                        ct);
            }

            var account = await db.Accounts.FindAsync([req.AccountId], ct);
            if (account is not null)
            {
                db.Accounts.Remove(account);
                await db.SaveChangesAsync(ct);
            }

            await tx.CommitAsync(ct);
        });

        return Ok(new RemoveAccountResponse(true, impact));
    }

    /* -------------------------------- rules -------------------------------- */

    private async Task<RemovalImpactDto?> Impact(Guid id, CancellationToken ct)
    {
        var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        if (account is null)
        {
            return null;
        }

        var businessId = await db.Businesses
            .Where(b => b.OwnerId == id)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);

        return new RemovalImpactDto(
            account.Id,
            account.FullName,
            account.Email,
            account.Role.ToString().ToLowerInvariant(),
            businessId is not null,
            businessId is null ? 0 : await db.Properties.CountAsync(p => p.BusinessId == businessId, ct),
            businessId is null ? 0 : await db.ServiceListings.CountAsync(l => l.BusinessId == businessId, ct),
            businessId is null ? 0 : await db.LeadRecipients.CountAsync(r => r.BusinessId == businessId, ct),
            await Blocker(account.Id, account.Role, ct));
    }

    /// <summary>Why this account cannot be removed, or null when it can.</summary>
    private async Task<string?> Blocker(Guid id, AccountRole role, CancellationToken ct)
    {
        if (AccountId == id)
        {
            return "You cannot remove the account you are signed in with.";
        }
        if (role == AccountRole.SuperAdmin &&
            await db.Accounts.CountAsync(a => a.Role == AccountRole.SuperAdmin, ct) <= 1)
        {
            return "This is the only super admin. Promote another one first.";
        }
        return null;
    }
}
