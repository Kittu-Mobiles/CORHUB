using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Enums;
using EstateHub.Utility.Dtos;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

public class LeadService(EstateHubContext db, PushQueue? push = null)
{
    /// <summary>
    /// Posts a requirement and fans it out to every business that lists the
    /// category in that city. One lead row, one recipient row per business —
    /// whoever responds first usually wins the job.
    /// </summary>
    public async Task<PostLeadResponse> PostAsync(PostLeadRequest req, Guid? customerId, CancellationToken ct)
    {
        var origin = Enum.Parse<LeadOrigin>(req.Origin, ignoreCase: true);
        var urgency = Enum.Parse<LeadUrgency>(req.Urgency.Replace(" ", ""), ignoreCase: true);

        var lead = new Lead
        {
            CustomerId = customerId,
            CustomerName = req.CustomerName.Trim(),
            CustomerPhone = req.CustomerPhone.Trim(),
            CustomerEmail = string.IsNullOrWhiteSpace(req.CustomerEmail) ? null : req.CustomerEmail.Trim(),
            CityId = req.CityId,
            Locality = req.Locality,
            Origin = origin,
            GroupId = req.GroupId,
            CategoryId = req.CategoryId,
            ServiceId = req.ServiceId,
            ListingId = req.ListingId,
            PropertyId = req.PropertyId,
            Requirement = req.Requirement.Trim(),
            BudgetNote = req.BudgetNote,
            Urgency = urgency
        };

        db.Leads.Add(lead);

        foreach (var businessId in await RecipientsFor(req, ct))
        {
            db.LeadRecipients.Add(new LeadRecipient { Lead = lead, BusinessId = businessId });
        }

        await db.SaveChangesAsync(ct);

        await NotifyOwnersAsync(lead, ct);
        return new PostLeadResponse(lead.Id, lead.Recipients.Count);
    }

    /// <summary>
    /// A quote request is the thing an owner most wants to hear about at once
    /// — whoever answers first usually gets the job.
    /// </summary>
    private async Task NotifyOwnersAsync(Lead lead, CancellationToken ct)
    {
        if (push is null || lead.Recipients.Count == 0)
        {
            return;
        }

        var businessIds = lead.Recipients.Select(r => r.BusinessId).ToList();
        var owners = await db.Businesses.AsNoTracking()
            .Where(b => businessIds.Contains(b.Id))
            .Select(b => b.OwnerId)
            .Distinct()
            .ToListAsync(ct);

        foreach (var ownerId in owners)
        {
            // Not the person who sent it, should an owner enquire of themselves.
            if (ownerId == lead.CustomerId)
            {
                continue;
            }

            push.Enqueue(new PushNote(
                ownerId,
                $"New enquiry from {lead.CustomerName}",
                PushQueue.Preview(lead.Requirement),
                "/owner/leads",
                $"lead-{lead.Id}"));
        }
    }

    /// <summary>
    /// Who should hear about this. An enquiry raised against a specific listing
    /// or property goes to that business alone; a category enquiry fans out.
    /// </summary>
    private async Task<List<Guid>> RecipientsFor(PostLeadRequest req, CancellationToken ct)
    {
        if (req.ListingId is not null)
        {
            var owner = await db.ServiceListings
                .Where(l => l.Id == req.ListingId)
                .Select(l => l.BusinessId)
                .FirstOrDefaultAsync(ct);
            return owner == Guid.Empty ? [] : [owner];
        }

        if (req.PropertyId is not null)
        {
            var owner = await db.Properties
                .Where(p => p.Id == req.PropertyId)
                .Select(p => p.BusinessId)
                .FirstOrDefaultAsync(ct);
            return owner == Guid.Empty ? [] : [owner];
        }

        if (req.CategoryId is null)
        {
            return [];
        }

        return await db.BusinessCategories
            .Where(bc => bc.CategoryId == req.CategoryId)
            .Where(bc => db.BusinessCities
                .Any(c => c.BusinessId == bc.BusinessId && c.CityId == req.CityId))
            .Select(bc => bc.BusinessId)
            .Distinct()
            .ToListAsync(ct);
    }

    /* --------------------------- the owner inbox --------------------------- */

    public IQueryable<LeadRecipient> InboxFor(Guid businessId) =>
        db.LeadRecipients
            .Where(r => r.BusinessId == businessId)
            .Include(r => r.Lead)!.ThenInclude(l => l!.Category)
            .Include(r => r.Lead)!.ThenInclude(l => l!.Service)
            .Include(r => r.Notes)
            .OrderByDescending(r => r.CreatedAt);

    public async Task<bool> MarkSeenAsync(Guid recipientId, Guid businessId, CancellationToken ct)
    {
        var r = await Owned(recipientId, businessId, ct);
        if (r is null)
        {
            return false;
        }
        if (!r.IsSeen)
        {
            r.IsSeen = true;
            r.SeenAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        return true;
    }

    public async Task<bool> SetStatusAsync(
        Guid recipientId, Guid businessId, LeadStatus status, CancellationToken ct)
    {
        var r = await Owned(recipientId, businessId, ct);
        if (r is null)
        {
            return false;
        }

        r.Status = status;
        r.IsSeen = true;
        r.SeenAt ??= DateTimeOffset.UtcNow;

        // Stamped once, the first time it leaves New. Overwriting it later
        // would make the average response time meaningless.
        if (status != LeadStatus.New)
        {
            r.RespondedAt ??= DateTimeOffset.UtcNow;
        }
        r.ClosedAt = status is LeadStatus.Won or LeadStatus.Lost
            ? DateTimeOffset.UtcNow
            : null;

        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<LeadNoteDto?> AddNoteAsync(
        Guid recipientId, Guid businessId, Guid authorId, string body, CancellationToken ct)
    {
        var r = await Owned(recipientId, businessId, ct);
        if (r is null || string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        var note = new LeadNote
        {
            LeadRecipientId = r.Id,
            AuthorId = authorId,
            Body = body.Trim()
        };
        db.LeadNotes.Add(note);
        await db.SaveChangesAsync(ct);
        return new LeadNoteDto(note.Id, note.Body, note.CreatedAt);
    }

    /// <summary>
    /// Loads a recipient row only if it belongs to the calling business. Every
    /// mutation goes through here, so one business can never touch another's
    /// copy of a shared enquiry.
    /// </summary>
    private Task<LeadRecipient?> Owned(Guid recipientId, Guid businessId, CancellationToken ct) =>
        db.LeadRecipients
            .FirstOrDefaultAsync(r => r.Id == recipientId && r.BusinessId == businessId, ct);
}
