using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="IContactRequestService"/>
public class ContactRequestService(EstateHubContext db, PushQueue? push = null) : IContactRequestService
{
    private IQueryable<ContactRequest> Full => db.ContactRequests
        .Include(r => r.Business)
        .Include(r => r.Requester);

    /* ------------------------------- asking -------------------------------- */

    public async Task<Result<ContactRequestDto>> RequestAsync(
        RequestContactRequest req, Guid requesterId, CancellationToken ct)
    {
        if (!Enum.TryParse<ContactChannel>(req.Channel, ignoreCase: true, out var channel))
        {
            return Result<ContactRequestDto>.Invalid("Ask for a phone number or for WhatsApp.");
        }

        var business = await db.Businesses
            .FirstOrDefaultAsync(b => b.Id == req.BusinessId, ct);

        if (business is null)
        {
            return Result<ContactRequestDto>.NotFound("That business no longer exists.");
        }

        // An owner asking to be let through to themselves is not a request.
        if (business.OwnerId == requesterId)
        {
            return Result<ContactRequestDto>.Invalid("This is your own business.");
        }

        var row = await Full.FirstOrDefaultAsync(
            r => r.BusinessId == req.BusinessId
                 && r.RequesterId == requesterId
                 && r.Channel == channel,
            ct);

        var message = Blank(req.Message);
        var subject = Blank(req.Subject);

        if (row is null)
        {
            row = new ContactRequest
            {
                BusinessId = req.BusinessId,
                RequesterId = requesterId,
                Channel = channel,
                Status = ContactRequestStatus.Pending,
                Message = message,
                Subject = subject,
                SeenByOwner = false,
                SeenByRequester = true
            };
            db.ContactRequests.Add(row);
        }
        else if (row.Status == ContactRequestStatus.Rejected)
        {
            // Refused before. Asking again reopens the same row rather than
            // starting a second one, so the queue counts people, not clicks.
            row.Status = ContactRequestStatus.Pending;
            row.Message = message ?? row.Message;
            row.Subject = subject ?? row.Subject;
            row.RejectionReason = null;
            row.DecidedAt = null;
            row.SeenByOwner = false;
            row.SeenByRequester = true;
        }
        else
        {
            // Already pending or already granted — nothing to do, and telling
            // them so is better than silently creating noise for the owner.
            return Result<ContactRequestDto>.Success(ToDto(row, forOwner: false));
        }

        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(r => r.Id == row.Id, ct);

        // Somebody is waiting on the owner's number: tell the owner now.
        if (saved.Business is { } asked && asked.OwnerId != requesterId)
        {
            var what = saved.Channel == ContactChannel.Whatsapp ? "WhatsApp number" : "phone number";
            push?.Enqueue(new PushNote(
                asked.OwnerId,
                $"{saved.Requester?.FullName ?? "A customer"} is asking for your {what}",
                PushQueue.Preview(saved.Message ?? saved.Subject ?? "Allow or refuse the request."),
                "/owner/contact-requests",
                $"contact-{saved.Id}"));
        }

        return Result<ContactRequestDto>.Success(ToDto(saved, forOwner: false));
    }

    /* ------------------------------- reading ------------------------------- */

    public async Task<IReadOnlyList<ContactRequestDto>> InboxAsync(
        Guid businessId, CancellationToken ct)
    {
        var rows = await Full.AsNoTracking()
            .Where(r => r.BusinessId == businessId)
            // Waiting first — the queue exists to be cleared.
            .OrderBy(r => r.Status == ContactRequestStatus.Pending ? 0 : 1)
            .ThenByDescending(r => r.CreatedAt)
            .ToListAsync(ct);

        return rows.Select(r => ToDto(r, forOwner: true)).ToList();
    }

    public async Task<IReadOnlyList<ContactRequestDto>> MineAsync(
        Guid requesterId, CancellationToken ct)
    {
        var rows = await Full.AsNoTracking()
            .Where(r => r.RequesterId == requesterId)
            .OrderByDescending(r => r.UpdatedAt)
            .ToListAsync(ct);

        return rows.Select(r => ToDto(r, forOwner: false)).ToList();
    }

    /* ------------------------------- deciding ------------------------------ */

    public async Task<Result<ContactRequestDto>> DecideAsync(
        DecideContactRequest req, Guid businessId, CancellationToken ct)
    {
        var row = await Full.FirstOrDefaultAsync(r => r.Id == req.RequestId, ct);

        if (row is null)
        {
            return Result<ContactRequestDto>.NotFound("That request no longer exists.");
        }
        if (row.BusinessId != businessId)
        {
            return Result<ContactRequestDto>.Forbidden("That request was sent to another business.");
        }

        var reason = Blank(req.Reason);
        if (!req.Accept && reason is null)
        {
            return Result<ContactRequestDto>.Invalid(
                "Say why you are refusing. The person who asked is shown this.");
        }

        row.Status = req.Accept ? ContactRequestStatus.Accepted : ContactRequestStatus.Rejected;
        row.RejectionReason = req.Accept ? null : reason;
        row.DecidedAt = DateTimeOffset.UtcNow;
        row.SeenByOwner = true;
        // The decision is news for the user until they read it.
        row.SeenByRequester = false;

        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(r => r.Id == row.Id, ct);

        // The answer is what the person who asked has been waiting for.
        var who = saved.Business?.TradeName ?? "The owner";
        var number = saved.Channel == ContactChannel.Whatsapp ? "WhatsApp number" : "phone number";
        push?.Enqueue(new PushNote(
            saved.RequesterId,
            req.Accept ? $"{who} shared their {number}" : $"{who} did not share their {number}",
            PushQueue.Preview(req.Accept ? "Open it to see the number." : reason ?? ""),
            "/contact-requests",
            $"contact-{saved.Id}"));

        return Result<ContactRequestDto>.Success(ToDto(saved, forOwner: true));
    }

    /* -------------------------------- badges ------------------------------- */

    public async Task MarkSeenByOwnerAsync(Guid businessId, CancellationToken ct)
    {
        var rows = await db.ContactRequests
            .Where(r => r.BusinessId == businessId && !r.SeenByOwner)
            .ToListAsync(ct);

        if (rows.Count == 0)
        {
            return;
        }

        rows.ForEach(r => r.SeenByOwner = true);
        await db.SaveChangesAsync(ct);
    }

    public async Task MarkSeenByRequesterAsync(Guid requesterId, CancellationToken ct)
    {
        var rows = await db.ContactRequests
            .Where(r => r.RequesterId == requesterId && !r.SeenByRequester)
            .ToListAsync(ct);

        if (rows.Count == 0)
        {
            return;
        }

        rows.ForEach(r => r.SeenByRequester = true);
        await db.SaveChangesAsync(ct);
    }

    public async Task<ContactRequestCountsDto> OwnerCountsAsync(
        Guid businessId, CancellationToken ct)
    {
        var rows = db.ContactRequests.Where(r => r.BusinessId == businessId);

        return new ContactRequestCountsDto(
            await rows.CountAsync(r => r.Status == ContactRequestStatus.Pending, ct),
            await rows.CountAsync(r => !r.SeenByOwner, ct),
            await rows.CountAsync(ct));
    }

    public async Task<ContactRequestCountsDto> RequesterCountsAsync(
        Guid requesterId, CancellationToken ct)
    {
        var rows = db.ContactRequests.Where(r => r.RequesterId == requesterId);

        return new ContactRequestCountsDto(
            await rows.CountAsync(r => r.Status == ContactRequestStatus.Pending, ct),
            await rows.CountAsync(r => !r.SeenByRequester, ct),
            await rows.CountAsync(ct));
    }

    /* ------------------------------- access -------------------------------- */

    public async Task<ContactAccessDto> AccessAsync(
        Guid businessId, Guid? accountId, bool privileged, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == businessId, ct);

        if (business is null)
        {
            return new ContactAccessDto(businessId, null, null, "none", "none", null, null);
        }

        // The owner of the business and an administrator always see it. Nobody
        // should have to ask themselves for their own number.
        var mine = accountId is not null && business.OwnerId == accountId;
        if (privileged || mine)
        {
            return new ContactAccessDto(
                businessId, business.Phone, business.Whatsapp,
                "accepted", "accepted", null, null);
        }

        if (accountId is null)
        {
            // Signed out: nothing is revealed, and nothing can be asked for.
            return new ContactAccessDto(businessId, null, null, "none", "none", null, null);
        }

        var rows = await db.ContactRequests.AsNoTracking()
            .Where(r => r.BusinessId == businessId && r.RequesterId == accountId)
            .ToListAsync(ct);

        var phone = rows.FirstOrDefault(r => r.Channel == ContactChannel.Phone);
        var whatsapp = rows.FirstOrDefault(r => r.Channel == ContactChannel.Whatsapp);

        return new ContactAccessDto(
            businessId,
            Granted(phone) ? business.Phone : null,
            Granted(whatsapp) ? business.Whatsapp : null,
            StatusOf(phone),
            StatusOf(whatsapp),
            phone?.RejectionReason,
            whatsapp?.RejectionReason);
    }

    public async Task<IReadOnlySet<Guid>> GrantedBusinessesAsync(
        Guid? accountId, ContactChannel channel, CancellationToken ct)
    {
        if (accountId is null)
        {
            return new HashSet<Guid>();
        }

        var granted = await db.ContactRequests.AsNoTracking()
            .Where(r => r.RequesterId == accountId
                        && r.Channel == channel
                        && r.Status == ContactRequestStatus.Accepted)
            .Select(r => r.BusinessId)
            .ToListAsync(ct);

        // A business the caller owns is theirs to see without asking.
        var own = await db.Businesses.AsNoTracking()
            .Where(b => b.OwnerId == accountId)
            .Select(b => b.Id)
            .ToListAsync(ct);

        return granted.Concat(own).ToHashSet();
    }

    /* ------------------------------- plumbing ------------------------------ */

    private static bool Granted(ContactRequest? r) =>
        r?.Status == ContactRequestStatus.Accepted;

    private static string StatusOf(ContactRequest? r) =>
        r is null ? "none" : r.Status.ToString().ToLowerInvariant();

    private static string? Blank(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>
    /// The owner is shown who is asking, so they can judge before handing over
    /// their number. The user is not shown anything about themselves they did
    /// not already know, and never anything about the owner.
    /// </summary>
    private static ContactRequestDto ToDto(ContactRequest r, bool forOwner) => new(
        r.Id,
        r.BusinessId,
        r.Business?.TradeName ?? "",
        r.RequesterId,
        r.Requester?.FullName ?? "",
        forOwner ? r.Requester?.Phone : null,
        forOwner ? r.Requester?.Email : null,
        r.Channel.ToString().ToLowerInvariant(),
        r.Status.ToString().ToLowerInvariant(),
        r.Message,
        r.Subject,
        r.RejectionReason,
        r.DecidedAt,
        r.SeenByOwner,
        r.SeenByRequester,
        r.CreatedAt);
}
