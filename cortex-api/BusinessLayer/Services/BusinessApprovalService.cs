using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// The one rule behind the approval, kept in one place: which kinds of
/// provider need it, and what an owner is told while they do not have it.
/// </summary>
public static class EducationApproval
{
    /// <summary>
    /// Coaching and training institutes are approved by the Super Admin once,
    /// before their page can be published. Every other kind publishes as before.
    /// </summary>
    public static bool Required(string? kind) => kind is "coaching" or "training";

    /// <summary>Why this business cannot publish yet, or null when it can.</summary>
    public static string? Blocks(string? kind, Business business) =>
        !Required(kind) || business.ApprovalStatus == "approved"
            ? null
            : business.ApprovalStatus switch
            {
                "pending" => "CorHub is checking your business. You can publish as soon as it is approved.",
                "rejected" => "Your business was not approved"
                              + (business.ApprovalNote is null ? "." : $": {business.ApprovalNote}")
                              + " Correct it under Business profile and submit it again.",
                "suspended" => "Your business has been suspended by CorHub"
                               + (business.ApprovalNote is null ? "." : $": {business.ApprovalNote}"),
                _ => "CorHub approves a business once before its page can be published. "
                     + "Open Business profile, add your documents and submit it for approval."
            };

    /// <summary>What has to be in the business profile before it is worth anybody's time to check.</summary>
    public static async Task<List<string>> NeedsAsync(EstateHubContext db, Business business, CancellationToken ct)
    {
        var needs = new List<string>();
        if ((business.TradeName ?? "").Trim().Length < 2)
        {
            needs.Add("Enter the name of your business");
        }
        if ((business.Phone ?? "").Count(char.IsDigit) < 6)
        {
            needs.Add("Enter a phone number");
        }
        if ((business.Address ?? "").Trim().Length < 8)
        {
            needs.Add("Enter the full address");
        }
        if (!await db.BusinessDocuments.AnyAsync(d => d.BusinessId == business.Id, ct))
        {
            needs.Add("Attach at least one verification document — a registration certificate, licence or GST certificate");
        }
        return needs;
    }

    public static async Task<BusinessApprovalStateDto> StateAsync(
        EstateHubContext db, Business business, string? kind, CancellationToken ct) =>
        new(
            Required(kind),
            business.ApprovalStatus,
            business.ApprovalNote,
            business.ApprovalSubmittedAt,
            business.ApprovalDecidedAt,
            await NeedsAsync(db, business, ct),
            await db.BusinessDocuments.CountAsync(d => d.BusinessId == business.Id, ct));
}

/// <summary>
/// CorHub's one-time approval of a business.
///
/// The owner fills in the business profile, attaches documents and submits
/// it. The Super Admin approves it — after which the owner publishes and
/// changes everything directly, with no further approvals — or rejects it
/// with a reason, and the owner corrects it and submits again. An approved
/// business can later be suspended, which takes its page down, and
/// reactivated. Every step is written to a log.
/// </summary>
public class BusinessApprovalService(EstateHubContext db, PushQueue push, EducationService education)
{
    /* -------------------------------- the owner ---------------------------- */

    public async Task<BusinessApprovalStateDto?> StateAsync(Guid businessId, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking().FirstOrDefaultAsync(b => b.Id == businessId, ct);
        if (business is null)
        {
            return null;
        }
        return await EducationApproval.StateAsync(db, business, await KindAsync(businessId, ct), ct);
    }

    /// <summary>Sends the business to the Super Admin. Allowed the first time, and again after a rejection.</summary>
    public async Task<Result<BusinessApprovalStateDto>> SubmitAsync(Guid businessId, Guid actorId, CancellationToken ct)
    {
        var business = await db.Businesses.FirstOrDefaultAsync(b => b.Id == businessId, ct);
        if (business is null)
        {
            return Result<BusinessApprovalStateDto>.NotFound("Fill in your business profile first.");
        }

        var kind = await KindAsync(businessId, ct);
        if (kind is null)
        {
            return Result<BusinessApprovalStateDto>.Invalid(
                "Say what kind of education provider you are first, under My institution.");
        }
        if (!EducationApproval.Required(kind))
        {
            return Result<BusinessApprovalStateDto>.Invalid("Your kind of business does not need approval. You can publish directly.");
        }

        switch (business.ApprovalStatus)
        {
            case "pending":
                return Result<BusinessApprovalStateDto>.Invalid("This is already with CorHub. You will be told as soon as it is decided.");
            case "approved":
                return Result<BusinessApprovalStateDto>.Invalid("Your business is already approved. You can publish directly.");
            case "suspended":
                return Result<BusinessApprovalStateDto>.Invalid("Your business is suspended. Contact CorHub to have it looked at again.");
        }

        var needs = await EducationApproval.NeedsAsync(db, business, ct);
        if (needs.Count > 0)
        {
            return Result<BusinessApprovalStateDto>.Invalid("Not ready to submit yet. Still needed: " + string.Join("; ", needs) + ".");
        }

        var now = DateTimeOffset.UtcNow;
        var again = business.ApprovalStatus == "rejected";
        business.ApprovalStatus = "pending";
        business.ApprovalNote = null;
        business.ApprovalSubmittedAt = now;
        business.ApprovalDecidedAt = null;
        business.ApprovalDecidedBy = null;
        business.UpdatedAt = now;
        await RecordAsync(business.Id, "pending", again ? "Submitted again after corrections." : null, actorId, "owner", ct);
        await db.SaveChangesAsync(ct);

        // Every Super Admin is told there is something to look at.
        var admins = await db.Accounts.AsNoTracking()
            .Where(a => a.Role == AccountRole.SuperAdmin && a.IsActive)
            .Select(a => a.Id)
            .ToListAsync(ct);
        foreach (var admin in admins)
        {
            push.Enqueue(new PushNote(
                admin,
                again ? "Business submitted again" : "Business waiting for approval",
                PushQueue.Preview($"{business.TradeName} ({EducationKinds.NameOf(kind)}) has asked to be approved."),
                "/admin/education-approvals",
                $"approval-{business.Id}"));
        }

        return Result<BusinessApprovalStateDto>.Success(await EducationApproval.StateAsync(db, business, kind, ct));
    }

    /* ------------------------------ the Super Admin ------------------------ */

    /// <param name="filter">"pending", "approved", "rejected", "suspended"; anything else for every business that needs approval.</param>
    public async Task<List<BusinessApprovalDto>> ListAsync(string? filter, CancellationToken ct)
    {
        var rows =
            from p in db.EducationProfiles.AsNoTracking()
            join b in db.Businesses.AsNoTracking() on p.BusinessId equals b.Id
            join a in db.Accounts.AsNoTracking() on b.OwnerId equals a.Id
            where p.Kind == "coaching" || p.Kind == "training"
            select new { p, b, OwnerName = a.FullName, OwnerEmail = a.Email, OwnerPhone = a.Phone };

        var wanted = (filter ?? "").Trim().ToLowerInvariant();
        if (wanted is "pending" or "approved" or "rejected" or "suspended")
        {
            rows = rows.Where(x => x.b.ApprovalStatus == wanted);
        }

        var list = await rows
            // What is waiting first, the longest wait at the top; then the newest.
            .OrderBy(x => x.b.ApprovalStatus == "pending" ? 0 : 1)
            .ThenBy(x => x.b.ApprovalStatus == "pending" ? x.b.ApprovalSubmittedAt : null)
            .ThenByDescending(x => x.b.CreatedAt)
            .Take(500)
            .ToListAsync(ct);
        if (list.Count == 0)
        {
            return [];
        }

        var ids = list.Select(x => x.b.Id).ToList();
        var cityIds = list.Select(x => x.p.CityId).Distinct().ToList();

        var cities = await db.Cities.AsNoTracking()
            .Where(c => cityIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var documents = await db.BusinessDocuments.AsNoTracking()
            .Where(d => ids.Contains(d.BusinessId))
            .OrderBy(d => d.UploadedAt)
            .ToListAsync(ct);
        var events = await db.BusinessApprovalEvents.AsNoTracking()
            .Where(e => ids.Contains(e.BusinessId))
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.Id)
            .ToListAsync(ct);
        var courses = await db.EducationCourses.AsNoTracking()
            .Where(c => ids.Contains(c.BusinessId))
            .GroupBy(c => c.BusinessId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        return list.Select(x => new BusinessApprovalDto(
            x.b.Id,
            x.b.TradeName,
            EducationKinds.NameOf(x.p.Kind),
            cities.GetValueOrDefault(x.p.CityId),
            x.p.Area,
            x.b.Address,
            x.b.About,
            x.b.Phone,
            x.b.Email,
            x.OwnerName,
            x.OwnerEmail,
            x.OwnerPhone,
            x.b.ApprovalStatus,
            x.b.ApprovalNote,
            x.b.ApprovalSubmittedAt,
            x.b.ApprovalDecidedAt,
            x.p.IsPublished,
            courses.GetValueOrDefault(x.b.Id),
            x.b.CreatedAt,
            documents.Where(d => d.BusinessId == x.b.Id)
                .Select(d => new BusinessApprovalDocumentDto(d.Id, d.Name, d.Kind, d.Url, d.UploadedAt)).ToList(),
            events.Where(e => e.BusinessId == x.b.Id)
                .Select(e => new BusinessApprovalEventDto(e.Status, e.Note, e.ActorName, e.ActorRole, e.CreatedAt)).ToList()))
            .ToList();
    }

    /// <summary>Approves, rejects, suspends or reactivates a business. The owner is told each time.</summary>
    public async Task<string?> DecideAsync(BusinessApprovalDecisionRequest req, Guid actorId, CancellationToken ct)
    {
        var business = await db.Businesses.FirstOrDefaultAsync(b => b.Id == req.BusinessId, ct);
        if (business is null)
        {
            return "That business no longer exists.";
        }

        var action = (req.Action ?? "").Trim().ToLowerInvariant();
        var typed = (req.Note ?? "").Trim();
        string? note = typed.Length == 0 ? null : typed.Length <= 400 ? typed : typed[..400];
        var from = business.ApprovalStatus;
        var now = DateTimeOffset.UtcNow;

        string to, title, body;
        switch (action)
        {
            case "approve":
                if (from is "approved")
                {
                    return "This business is already approved.";
                }
                if (from is "suspended")
                {
                    return "This business is suspended. Reactivate it instead.";
                }
                to = "approved";
                title = "Your business is approved";
                body = $"{business.TradeName} is approved on CorHub. You can now publish your page, and change it whenever you like — no more approvals are needed.";
                break;

            case "reject":
                if (from is not "pending")
                {
                    return "Only a business that is waiting can be rejected.";
                }
                if (note is null || note.Length < 5)
                {
                    return "Say what is missing or wrong, so the owner can correct it.";
                }
                to = "rejected";
                title = "Your business was not approved";
                body = $"CorHub could not approve {business.TradeName}: {note} Correct it under Business profile and submit it again.";
                break;

            case "suspend":
                if (from is not "approved")
                {
                    return "Only an approved business can be suspended.";
                }
                if (note is null || note.Length < 5)
                {
                    return "Say why it is being suspended. The owner is told.";
                }
                to = "suspended";
                title = "Your business is suspended";
                body = $"CorHub has suspended {business.TradeName}: {note} Your page is not shown to users until this is settled.";
                break;

            case "reactivate":
                if (from is not "suspended")
                {
                    return "Only a suspended business can be reactivated.";
                }
                to = "approved";
                title = "Your business is active again";
                body = $"CorHub has reactivated {business.TradeName}. Your page is shown to users again.";
                break;

            default:
                return "Choose approve, reject, suspend or reactivate.";
        }

        business.ApprovalStatus = to;
        business.ApprovalNote = to == "approved" ? null : note;
        business.ApprovalDecidedAt = now;
        business.ApprovalDecidedBy = actorId;
        // An approved business has had its documents checked: that is what the badge means.
        business.IsVerified = to == "approved";
        business.VerifiedAt = to == "approved" ? now : null;
        business.VerifiedBy = to == "approved" ? actorId : null;
        business.UpdatedAt = now;

        await RecordAsync(business.Id, to, action == "reactivate" ? (note ?? "Reactivated.") : note, actorId, "superadmin", ct);
        await db.SaveChangesAsync(ct);

        // A suspended business's page comes down; reactivating puts back a page that is fit to show.
        if (action == "suspend")
        {
            await education.PublishAsync(business.Id, publish: false, ct);
        }
        else if (action == "reactivate")
        {
            await education.PublishAsync(business.Id, publish: true, ct);
        }

        push.Enqueue(new PushNote(
            business.OwnerId,
            title,
            PushQueue.Preview(body),
            to == "approved" ? "/owner/education/profile" : "/owner/profile",
            $"approval-{business.Id}"));

        return null;
    }

    /* --------------------------------- helpers ----------------------------- */

    private Task<string?> KindAsync(Guid businessId, CancellationToken ct) =>
        db.EducationProfiles.AsNoTracking()
            .Where(p => p.BusinessId == businessId)
            .Select(p => p.Kind)
            .FirstOrDefaultAsync(ct);

    private async Task RecordAsync(
        Guid businessId, string status, string? note, Guid actorId, string role, CancellationToken ct)
    {
        var name = await db.Accounts.AsNoTracking()
            .Where(a => a.Id == actorId)
            .Select(a => a.FullName)
            .FirstOrDefaultAsync(ct);

        db.BusinessApprovalEvents.Add(new BusinessApprovalEvent
        {
            BusinessId = businessId,
            Status = status,
            Note = note,
            ActorId = actorId,
            ActorName = string.IsNullOrWhiteSpace(name) ? role : name.Length <= 120 ? name : name[..120],
            ActorRole = role
        });
    }
}
