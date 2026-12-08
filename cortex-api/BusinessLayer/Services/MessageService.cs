using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="IMessageService"/>
public class MessageService(EstateHubContext db, PushQueue push) : IMessageService
{
    private IQueryable<MessageThread> Full => db.MessageThreads
        .Include(t => t.Business)
        .Include(t => t.Property)
        .Include(t => t.Listing)
        .Include(t => t.Room)
        .Include(t => t.Messages);

    /* -------------------------------- sending ------------------------------ */

    public async Task<Result<MessageThreadDto>> SendAsync(
        SendMessageRequest req, Guid? senderId, CancellationToken ct)
    {
        var body = (req.Body ?? "").Trim();
        if (body.Length < 2)
        {
            return Result<MessageThreadDto>.Invalid("Write your message first.");
        }
        if (body.Length > 2000)
        {
            return Result<MessageThreadDto>.Invalid("That message is too long. Keep it under 2000 characters.");
        }
        if (string.IsNullOrWhiteSpace(req.CustomerName))
        {
            return Result<MessageThreadDto>.Invalid("Enter your name, so the owner knows who is writing.");
        }

        var phone = NormalisePhone(req.CustomerPhone);
        if (phone is null)
        {
            return Result<MessageThreadDto>.Invalid(
                "Enter a mobile number the owner can call you back on.");
        }

        // Work out who this is going to, and what it is about.
        var (businessId, subjectError) = await ResolveBusinessAsync(req, ct);
        if (subjectError is not null)
        {
            return Result<MessageThreadDto>.Invalid(subjectError);
        }

        if (senderId is null)
        {
            return Result<MessageThreadDto>.Invalid("Sign in to send a message.");
        }

        // The same person writing again about the same listing continues the
        // conversation rather than opening a second one. Only the signed-in
        // sender's own conversation is ever continued (27 Nov 2026): matching on a
        // phone number alone let anyone who knew it read someone else's thread.
        var key = PhoneKey(phone);
        var thread = await Full.FirstOrDefaultAsync(
            t => t.BusinessId == businessId
                 && t.CustomerId == senderId
                 && t.PropertyId == req.PropertyId
                 && t.ListingId == req.ListingId
                 && t.RoomId == req.RoomId,
            ct);

        if (thread is null)
        {
            thread = new MessageThread
            {
                BusinessId = businessId!.Value,
                PropertyId = req.PropertyId,
                ListingId = req.ListingId,
                RoomId = req.RoomId,
                CustomerId = senderId,
                CustomerName = req.CustomerName.Trim(),
                CustomerPhone = phone,
                CustomerPhoneKey = key,
                CustomerEmail = Blank(req.CustomerEmail)
            };
            db.MessageThreads.Add(thread);
        }
        else
        {
            // Keep the latest details — people change phones and spellings.
            thread.CustomerName = req.CustomerName.Trim();
            thread.CustomerPhone = phone;
            thread.CustomerEmail = Blank(req.CustomerEmail) ?? thread.CustomerEmail;
        }

        var message = new Message
        {
            ThreadId = thread.Id,
            FromOwner = false,
            Body = body
        };

        db.Messages.Add(message);
        if (thread.Messages.All(m => m.Id != message.Id))
        {
            thread.Messages.Add(message);
        }
        thread.LastMessageAt = message.CreatedAt;

        await db.SaveChangesAsync(ct);
        await NotifyOwnerAsync(thread, body, senderId, ct);

        // The sender gets their own conversation back, but never the owner's phone:
        // that is only shared through an approved contact request.
        var saved = await Full.AsNoTracking().FirstAsync(t => t.Id == thread.Id, ct);
        return Result<MessageThreadDto>.Success(ToDto(saved) with { BusinessPhone = null });
    }

    /* -------------------------------- reading ------------------------------ */

    public async Task<IReadOnlyList<MessageThreadDto>> InboxAsync(
        Guid businessId, bool unreadOnly, CancellationToken ct)
    {
        var query = Full.AsNoTracking().Where(t => t.BusinessId == businessId);

        if (unreadOnly)
        {
            query = query.Where(t => t.Messages.Any(m => !m.FromOwner && m.ReadAt == null));
        }

        var rows = await query.OrderByDescending(t => t.LastMessageAt).ToListAsync(ct);
        return rows.Select(ToDto).ToList();
    }

    public async Task<MessageThreadDto?> ThreadAsync(
        Guid threadId, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var row = await Full.AsNoTracking().FirstOrDefaultAsync(t => t.Id == threadId, ct);

        if (row is null || (!isSuperAdmin && row.BusinessId != businessId))
        {
            return null;
        }
        return ToDto(row);
    }

    public async Task<UnreadCountDto> UnreadAsync(Guid businessId, CancellationToken ct)
    {
        var unread = await db.Messages
            .Where(m => !m.FromOwner
                        && m.ReadAt == null
                        && m.Thread!.BusinessId == businessId)
            .Select(m => m.ThreadId)
            .ToListAsync(ct);

        return new UnreadCountDto(unread.Distinct().Count(), unread.Count);
    }

    /* -------------------------------- replying ----------------------------- */

    public async Task<Result<MessageThreadDto>> ReplyAsync(
        Guid threadId, string body, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var clean = (body ?? "").Trim();
        if (clean.Length < 2)
        {
            return Result<MessageThreadDto>.Invalid("Write your reply first.");
        }
        if (clean.Length > 2000)
        {
            return Result<MessageThreadDto>.Invalid("That reply is too long. Keep it under 2000 characters.");
        }

        var thread = await Full.FirstOrDefaultAsync(t => t.Id == threadId, ct);
        if (thread is null)
        {
            return Result<MessageThreadDto>.NotFound("That conversation no longer exists.");
        }
        if (!isSuperAdmin && thread.BusinessId != businessId)
        {
            return Result<MessageThreadDto>.Forbidden("That conversation belongs to another business.");
        }

        var reply = new Message { ThreadId = thread.Id, FromOwner = true, Body = clean };
        db.Messages.Add(reply);
        if (thread.Messages.All(m => m.Id != reply.Id))
        {
            thread.Messages.Add(reply);
        }
        thread.LastMessageAt = reply.CreatedAt;

        // Answering it is reading it.
        MarkCustomerMessagesRead(thread);

        await db.SaveChangesAsync(ct);

        // Only a customer who was signed in has an account to notify.
        if (thread.CustomerId is { } customerId)
        {
            push.Enqueue(new PushNote(
                customerId,
                $"{thread.Business?.TradeName ?? "The owner"} replied",
                PushQueue.Preview(clean),
                "/messages",
                $"thread-{thread.Id}"));
        }

        var saved = await Full.AsNoTracking().FirstAsync(t => t.Id == thread.Id, ct);
        return Result<MessageThreadDto>.Success(ToDto(saved));
    }

    public async Task<Result<bool>> MarkReadAsync(
        Guid threadId, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var thread = await Full.FirstOrDefaultAsync(t => t.Id == threadId, ct);
        if (thread is null)
        {
            return Result<bool>.NotFound("That conversation no longer exists.");
        }
        if (!isSuperAdmin && thread.BusinessId != businessId)
        {
            return Result<bool>.Forbidden("That conversation belongs to another business.");
        }

        MarkCustomerMessagesRead(thread);
        await db.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }

    /* ------------------------------ the customer --------------------------- */

    public async Task<IReadOnlyList<MessageThreadDto>> CustomerThreadsAsync(
        Guid customerId, bool unreadOnly, CancellationToken ct)
    {
        var query = Full.AsNoTracking().Where(t => t.CustomerId == customerId);

        if (unreadOnly)
        {
            query = query.Where(t => t.Messages.Any(m => m.FromOwner && m.ReadAt == null));
        }

        var rows = await query.OrderByDescending(t => t.LastMessageAt).ToListAsync(ct);
        return rows.Select(ToDto).ToList();
    }

    public async Task<UnreadCountDto> CustomerUnreadAsync(Guid customerId, CancellationToken ct)
    {
        var unread = await db.Messages
            .Where(m => m.FromOwner && m.ReadAt == null && m.Thread!.CustomerId == customerId)
            .Select(m => m.ThreadId)
            .ToListAsync(ct);

        return new UnreadCountDto(unread.Distinct().Count(), unread.Count);
    }

    public async Task<MessageThreadDto?> CustomerThreadAsync(
        Guid threadId, Guid customerId, CancellationToken ct)
    {
        var row = await Full.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == threadId && t.CustomerId == customerId, ct);

        return row is null ? null : ToDto(row);
    }

    public async Task<Result<MessageThreadDto>> CustomerReplyAsync(
        Guid threadId, string body, Guid customerId, CancellationToken ct)
    {
        var clean = (body ?? "").Trim();
        if (clean.Length < 2)
        {
            return Result<MessageThreadDto>.Invalid("Write your message first.");
        }
        if (clean.Length > 2000)
        {
            return Result<MessageThreadDto>.Invalid("That message is too long. Keep it under 2000 characters.");
        }

        var thread = await Full.FirstOrDefaultAsync(t => t.Id == threadId, ct);
        if (thread is null)
        {
            return Result<MessageThreadDto>.NotFound("That conversation no longer exists.");
        }
        if (thread.CustomerId != customerId)
        {
            return Result<MessageThreadDto>.Forbidden("That conversation is not yours.");
        }

        var message = new Message { ThreadId = thread.Id, FromOwner = false, Body = clean };
        db.Messages.Add(message);
        if (thread.Messages.All(m => m.Id != message.Id))
        {
            thread.Messages.Add(message);
        }
        thread.LastMessageAt = message.CreatedAt;

        // Writing back means they have read what was sent to them.
        MarkOwnerMessagesRead(thread);

        await db.SaveChangesAsync(ct);
        await NotifyOwnerAsync(thread, clean, customerId, ct);

        var saved = await Full.AsNoTracking().FirstAsync(t => t.Id == thread.Id, ct);
        return Result<MessageThreadDto>.Success(ToDto(saved));
    }

    public async Task<Result<bool>> CustomerMarkReadAsync(
        Guid threadId, Guid customerId, CancellationToken ct)
    {
        var thread = await Full.FirstOrDefaultAsync(t => t.Id == threadId, ct);
        if (thread is null)
        {
            return Result<bool>.NotFound("That conversation no longer exists.");
        }
        if (thread.CustomerId != customerId)
        {
            return Result<bool>.Forbidden("That conversation is not yours.");
        }

        MarkOwnerMessagesRead(thread);
        await db.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }

    /* -------------------------------- helpers ------------------------------ */

    /// <summary>
    /// Who the message is for. Naming a property or a listing is the normal
    /// case — the business is taken from whatever is being written about, so a
    /// sender cannot address someone else's listing to the wrong owner.
    /// </summary>
    private async Task<(Guid? BusinessId, string? Error)> ResolveBusinessAsync(
        SendMessageRequest req, CancellationToken ct)
    {
        var named = new[] { req.PropertyId, req.ListingId, req.RoomId }.Count(x => x is not null);
        if (named > 1)
        {
            return (null, "A message is about one listing, not several.");
        }

        if (req.RoomId is not null)
        {
            var owner = await db.RoomListings
                .Where(r => r.Id == req.RoomId)
                .Select(r => (Guid?)r.BusinessId)
                .FirstOrDefaultAsync(ct);

            return owner is null ? (null, "That room is no longer listed.") : (owner, null);
        }

        if (req.PropertyId is not null)
        {
            var owner = await db.Properties
                .Where(p => p.Id == req.PropertyId)
                .Select(p => (Guid?)p.BusinessId)
                .FirstOrDefaultAsync(ct);

            return owner is null ? (null, "That property no longer exists.") : (owner, null);
        }

        if (req.ListingId is not null)
        {
            var owner = await db.ServiceListings
                .Where(l => l.Id == req.ListingId)
                .Select(l => (Guid?)l.BusinessId)
                .FirstOrDefaultAsync(ct);

            return owner is null ? (null, "That service no longer exists.") : (owner, null);
        }

        if (req.BusinessId is not null)
        {
            var exists = await db.Businesses.AnyAsync(x => x.Id == req.BusinessId, ct);
            return exists ? (req.BusinessId, null) : (null, "That business no longer exists.");
        }

        return (null, "Say what the message is about.");
    }

    /// <summary>Pops a notification up on every browser the business owner has allowed.</summary>
    private async Task NotifyOwnerAsync(
        MessageThread thread, string body, Guid? senderId, CancellationToken ct)
    {
        var ownerId = await db.Businesses
            .Where(b => b.Id == thread.BusinessId)
            .Select(b => (Guid?)b.OwnerId)
            .FirstOrDefaultAsync(ct);

        // An owner trying out their own listing does not need telling.
        if (ownerId is null || ownerId == senderId)
        {
            return;
        }

        push.Enqueue(new PushNote(
            ownerId.Value,
            $"New message from {thread.CustomerName}",
            PushQueue.Preview(body),
            "/owner/messages",
            $"thread-{thread.Id}"));
    }

    private static void MarkCustomerMessagesRead(MessageThread thread)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var m in thread.Messages.Where(m => !m.FromOwner && m.ReadAt is null))
        {
            m.ReadAt = now;
        }
    }

    /// <summary>The mirror: the customer reading what the owner sent back.</summary>
    private static void MarkOwnerMessagesRead(MessageThread thread)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var m in thread.Messages.Where(m => m.FromOwner && m.ReadAt is null))
        {
            m.ReadAt = now;
        }
    }

    private static MessageThreadDto ToDto(MessageThread t)
    {
        var ordered = t.Messages.OrderBy(m => m.CreatedAt).ToList();
        var last = ordered.LastOrDefault();

        return new MessageThreadDto(
            t.Id,
            t.BusinessId,
            t.Business?.TradeName ?? "",
            t.PropertyId is not null ? "property"
                : t.ListingId is not null ? "service"
                : t.RoomId is not null ? "room"
                : "general",
            t.PropertyId,
            t.ListingId,
            t.RoomId,
            t.Property?.Title ?? t.Listing?.Title ?? t.Room?.Title,
            t.CustomerName,
            t.CustomerPhone,
            t.CustomerEmail,
            ordered.Count(m => !m.FromOwner && m.ReadAt is null),
            ordered.Count(m => m.FromOwner && m.ReadAt is null),
            t.Business?.Phone,
            last?.Body,
            last?.FromOwner ?? false,
            t.LastMessageAt,
            t.CreatedAt,
            ordered
                .Select(m => new MessageDto(m.Id, m.FromOwner, m.Body, m.ReadAt is not null, m.CreatedAt))
                .ToList());
    }

    /// <summary>Keeps the number as typed, digits and a leading + only.</summary>
    private static string? NormalisePhone(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var plus = raw.Trim().StartsWith('+');
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        return digits.Length < 10 ? null : (plus ? "+" : "") + digits;
    }

    /// <summary>
    /// What two numbers are compared by: the last ten digits. Indian mobile
    /// numbers are ten digits, so this treats "+91 90000 77788", "091…" and
    /// "9000077788" as the one person they are.
    /// </summary>
    private static string PhoneKey(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        return digits.Length <= 10 ? digits : digits[^10..];
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
