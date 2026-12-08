using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// The smaller ratings a review carries, which depend on what is being
/// reviewed: a school is rated on teaching and facilities, a tutor on
/// punctuality, a consultant on how open they were about fees and chances.
/// </summary>
public static class ReviewAspects
{
    private static readonly ReviewAspectDto Teaching = new("teaching", "Teaching");
    private static readonly ReviewAspectDto Facilities = new("facilities", "Facilities");
    private static readonly ReviewAspectDto Infrastructure = new("infrastructure", "Infrastructure");
    private static readonly ReviewAspectDto Faculty = new("faculty", "Faculty");
    private static readonly ReviewAspectDto Placements = new("placements", "Placements");
    private static readonly ReviewAspectDto Value = new("value", "Value for money");
    private static readonly ReviewAspectDto Punctuality = new("punctuality", "Punctuality");
    private static readonly ReviewAspectDto Communication = new("communication", "Communication");
    private static readonly ReviewAspectDto Guidance = new("guidance", "Guidance");
    private static readonly ReviewAspectDto Transparency = new("transparency", "Transparency");
    private static readonly ReviewAspectDto Quality = new("quality", "Quality of work");

    /// <summary>Every aspect there is, for reading a stored review whatever it was written about.</summary>
    public static readonly IReadOnlyList<ReviewAspectDto> All =
    [
        Teaching, Facilities, Infrastructure, Faculty, Placements, Guidance, Quality,
        Punctuality, Communication, Transparency, Value
    ];

    /// <param name="providerType">"institute", "tutor", "consultant", or null for a business outside Education.</param>
    /// <param name="kind">"school", "college", "training" — a school has no placements to rate.</param>
    public static IReadOnlyList<ReviewAspectDto> For(string? providerType, string? kind) => providerType switch
    {
        EducationKinds.Institute when kind is "playschool" or "school" =>
            [Teaching, Facilities, Infrastructure, Faculty, Value],
        EducationKinds.Institute => [Teaching, Facilities, Infrastructure, Faculty, Placements, Value],
        EducationKinds.Tutor => [Teaching, Punctuality, Communication, Value],
        EducationKinds.Consultant => [Guidance, Communication, Transparency, Value],
        _ => [Quality, Punctuality, Communication, Value]
    };

    public static string LabelOf(string id) => All.FirstOrDefault(a => a.Id == id)?.Label ?? id;

    /// <summary>"teaching=4;value=5" back into its parts. Anything unreadable is left out.</summary>
    public static Dictionary<string, int> Parse(string? stored)
    {
        var result = new Dictionary<string, int>();
        if (string.IsNullOrWhiteSpace(stored))
        {
            return result;
        }

        foreach (var part in stored.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var bits = part.Split('=');
            if (bits.Length == 2 && int.TryParse(bits[1], out var n) && n is >= 1 and <= 5)
            {
                result[bits[0]] = n;
            }
        }
        return result;
    }

    public static string? Store(IEnumerable<KeyValuePair<string, int>> aspects)
    {
        var text = string.Join(';', aspects.Select(a => $"{a.Key}={a.Value}"));
        return text.Length == 0 ? null : text;
    }
}

/// <summary>
/// Ratings and reviews.
///
/// A review can be written only by somebody who really dealt with the
/// business — a completed visit, demo class, counselling session or service,
/// or an enquiry the owner answered. There is one per customer per business,
/// and the customer can change it. The owner can reply and can report a
/// review, but only the Super Admin can hide one; a hidden review leaves the
/// score.
/// </summary>
public class ReviewService(EstateHubContext db, PushQueue push)
{
    private const int PageSize = 20;
    private const int MaxText = 2000;

    /* --------------------------------- reading ----------------------------- */

    /// <summary>The visible reviews of a business, newest first, with its score.</summary>
    public async Task<ReviewPageDto?> ForBusinessAsync(Guid businessId, Guid? viewer, int page, CancellationToken ct)
    {
        var name = await NameOfAsync(businessId, ct);
        if (name is null)
        {
            return null;
        }

        var visible = db.Reviews.AsNoTracking().Where(r => r.BusinessId == businessId && !r.Hidden);
        var total = await visible.CountAsync(ct);

        page = Math.Max(1, page);
        var rows = await visible
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(ct);

        Review? own = null;
        if (viewer is not null)
        {
            own = await db.Reviews.AsNoTracking()
                .FirstOrDefaultAsync(r => r.BusinessId == businessId && r.AccountId == viewer, ct);
        }

        return new ReviewPageDto(
            await SummaryAsync(businessId, ct),
            total,
            page,
            PageSize,
            rows.Select(r => ToDto(r, name, Audience.Public, viewer)).ToList())
        {
            Mine = own is null ? null : ToDto(own, name, Audience.Author, viewer)
        };
    }

    /// <summary>The score: the average, the spread of stars, and each smaller rating.</summary>
    public async Task<ReviewSummaryDto> SummaryAsync(Guid businessId, CancellationToken ct)
    {
        var rows = await db.Reviews.AsNoTracking()
            .Where(r => r.BusinessId == businessId && !r.Hidden)
            .Select(r => new { r.Stars, r.Aspects })
            .ToListAsync(ct);

        if (rows.Count == 0)
        {
            return new ReviewSummaryDto(null, 0, [0, 0, 0, 0, 0], []);
        }

        var spread = new[] { 5, 4, 3, 2, 1 }.Select(s => rows.Count(r => r.Stars == s)).ToList();

        var totals = new Dictionary<string, (int Sum, int Count)>();
        foreach (var row in rows)
        {
            foreach (var (id, value) in ReviewAspects.Parse(row.Aspects))
            {
                var now = totals.GetValueOrDefault(id);
                totals[id] = (now.Sum + value, now.Count + 1);
            }
        }

        // In the order the aspects are asked, not the order they happened to be stored.
        var aspects = ReviewAspects.All
            .Where(a => totals.ContainsKey(a.Id))
            .Select(a => new ReviewAspectScoreDto(
                a.Id, a.Label, Math.Round((decimal)totals[a.Id].Sum / totals[a.Id].Count, 1), totals[a.Id].Count))
            .ToList();

        return new ReviewSummaryDto(
            Math.Round((decimal)rows.Average(r => r.Stars), 1), rows.Count, spread, aspects);
    }

    /// <summary>Whether this person may review this business, and what lets them.</summary>
    public async Task<CanReviewDto?> CanReviewAsync(Guid accountId, Guid businessId, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => new { b.TradeName, b.OwnerId })
            .FirstOrDefaultAsync(ct);
        if (business is null)
        {
            return null;
        }

        var aspects = await AspectsForAsync(businessId, ct);
        var own = await db.Reviews.AsNoTracking()
            .FirstOrDefaultAsync(r => r.BusinessId == businessId && r.AccountId == accountId, ct);
        var mine = own is null ? null : ToDto(own, business.TradeName, Audience.Author, accountId);

        if (business.OwnerId == accountId)
        {
            return new CanReviewDto(false, "This is your own page.", null, null, null, aspects, mine);
        }

        var basis = await BasisAsync(accountId, businessId, ct);
        if (basis is null && own is null)
        {
            return new CanReviewDto(
                false,
                $"You can review {business.TradeName} after a visit, demo class, counselling session or service with them is completed, or after they answer your enquiry.",
                null, null, null, aspects, null);
        }

        // Somebody who has already reviewed can always change what they wrote.
        var kind = basis?.Kind ?? own!.Basis;
        return new CanReviewDto(true, null, kind, BasisLabel(kind), basis?.At ?? own?.BasisAt, aspects, mine);
    }

    /// <summary>Every review this person has written, newest first.</summary>
    public async Task<List<ReviewDto>> MineAsync(Guid accountId, CancellationToken ct)
    {
        var rows = await (
                from r in db.Reviews.AsNoTracking()
                join b in db.Businesses.AsNoTracking() on r.BusinessId equals b.Id
                where r.AccountId == accountId
                orderby r.CreatedAt descending
                select new { r, b.TradeName })
            .Take(200)
            .ToListAsync(ct);

        return rows.Select(x => ToDto(x.r, x.TradeName, Audience.Author, accountId)).ToList();
    }

    /* --------------------------------- writing ----------------------------- */

    /// <summary>Writes this person's review of a business, or changes the one they wrote.</summary>
    public async Task<Result<ReviewDto>> SaveAsync(Guid accountId, SaveReviewRequest req, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == req.BusinessId)
            .Select(b => new { b.TradeName, b.OwnerId })
            .FirstOrDefaultAsync(ct);
        if (business is null)
        {
            return Result<ReviewDto>.NotFound("That business is no longer on CorHub.");
        }
        if (business.OwnerId == accountId)
        {
            return Result<ReviewDto>.Invalid("You cannot review your own business.");
        }
        if (req.Stars is < 1 or > 5)
        {
            return Result<ReviewDto>.Invalid("Choose from 1 to 5 stars.");
        }

        var text = Clean(req.Text);
        if (text is not null && text.Length > MaxText)
        {
            return Result<ReviewDto>.Invalid($"Keep the review under {MaxText} characters.");
        }
        // A low score with no reason helps nobody decide and gives the owner nothing to answer.
        if (req.Stars <= 2 && (text is null || text.Length < 20))
        {
            return Result<ReviewDto>.Invalid("For 1 or 2 stars, say in a sentence or two what went wrong.");
        }

        // Only the aspects asked for this kind of business, each from 1 to 5.
        var asked = await AspectsForAsync(req.BusinessId, ct);
        var aspects = new List<KeyValuePair<string, int>>();
        foreach (var aspect in asked)
        {
            if (req.Aspects is not null && req.Aspects.TryGetValue(aspect.Id, out var value) && value != 0)
            {
                if (value is < 1 or > 5)
                {
                    return Result<ReviewDto>.Invalid($"Rate {aspect.Label.ToLowerInvariant()} from 1 to 5.");
                }
                aspects.Add(new(aspect.Id, value));
            }
        }

        var row = await db.Reviews.FirstOrDefaultAsync(
            r => r.BusinessId == req.BusinessId && r.AccountId == accountId, ct);
        var basis = await BasisAsync(accountId, req.BusinessId, ct);
        var isNew = row is null;

        if (row is null)
        {
            if (basis is null)
            {
                return Result<ReviewDto>.Invalid(
                    $"You can review {business.TradeName} after a visit, demo class, counselling session or service with them is completed, or after they answer your enquiry.");
            }

            var author = await db.Accounts.AsNoTracking()
                .Where(a => a.Id == accountId)
                .Select(a => a.FullName)
                .FirstOrDefaultAsync(ct);

            row = new Review
            {
                BusinessId = req.BusinessId,
                AccountId = accountId,
                AuthorName = Cap(Clean(author) ?? "A CorHub user", 120),
                Basis = basis.Kind,
                BasisAt = basis.At
            };
            db.Reviews.Add(row);
        }
        else
        {
            row.EditedAt = DateTimeOffset.UtcNow;
            if (basis is not null)
            {
                (row.Basis, row.BasisAt) = (basis.Kind, basis.At);
            }
        }

        row.Stars = req.Stars;
        row.Aspects = ReviewAspects.Store(aspects);
        row.Text = text;

        await db.SaveChangesAsync(ct);
        await RescoreAsync(req.BusinessId, ct);

        if (isNew)
        {
            push.Enqueue(new PushNote(
                business.OwnerId,
                $"New review: {row.Stars} of 5 stars",
                PushQueue.Preview($"{ShortName(row.AuthorName)} reviewed {business.TradeName}"
                    + (text is null ? "." : $": {text}")),
                await OwnerLinkAsync(req.BusinessId, ct),
                $"review-{row.Id}"));
        }

        return Result<ReviewDto>.Success(ToDto(row, business.TradeName, Audience.Author, accountId));
    }

    /* -------------------------------- the owner ---------------------------- */

    /// <summary>Every review of the owner's business, with the score. Hidden ones are marked.</summary>
    public async Task<ReviewPageDto> ForOwnerAsync(Guid businessId, CancellationToken ct)
    {
        var name = await NameOfAsync(businessId, ct) ?? "";
        var rows = await db.Reviews.AsNoTracking()
            .Where(r => r.BusinessId == businessId)
            .OrderByDescending(r => r.CreatedAt)
            .Take(500)
            .ToListAsync(ct);

        return new ReviewPageDto(
            await SummaryAsync(businessId, ct),
            rows.Count,
            1,
            500,
            rows.Select(r => ToDto(r, name, Audience.Owner, null)).ToList());
    }

    /// <summary>The owner's reply. Sending nothing takes the reply away.</summary>
    public async Task<Result<ReviewDto>> ReplyAsync(
        Guid businessId, ReviewReplyRequest req, CancellationToken ct)
    {
        var row = await db.Reviews.FirstOrDefaultAsync(r => r.Id == req.ReviewId && r.BusinessId == businessId, ct);
        if (row is null)
        {
            return Result<ReviewDto>.NotFound("That review no longer exists.");
        }

        var reply = Clean(req.Reply);
        if (reply is not null && reply.Length > 1000)
        {
            return Result<ReviewDto>.Invalid("Keep the reply under 1000 characters.");
        }

        var first = row.Reply is null && reply is not null;
        row.Reply = reply;
        row.RepliedAt = reply is null ? null : DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        var name = await NameOfAsync(businessId, ct) ?? "The provider";
        if (first && !row.Hidden)
        {
            push.Enqueue(new PushNote(
                row.AccountId,
                $"{name} replied to your review",
                PushQueue.Preview(reply!),
                await CustomerLinkAsync(businessId, ct),
                $"review-{row.Id}"));
        }

        return Result<ReviewDto>.Success(ToDto(row, name, Audience.Owner, null));
    }

    /// <summary>Asks the Super Admin to look at a review. Nothing is hidden by this.</summary>
    public async Task<Result<ReviewDto>> ReportAsync(
        Guid businessId, ReviewReportRequest req, CancellationToken ct)
    {
        var row = await db.Reviews.FirstOrDefaultAsync(r => r.Id == req.ReviewId && r.BusinessId == businessId, ct);
        if (row is null)
        {
            return Result<ReviewDto>.NotFound("That review no longer exists.");
        }
        if (row.Hidden)
        {
            return Result<ReviewDto>.Invalid("This review is already hidden.");
        }
        if (row.ReportedAt is not null && row.ReportResolvedAt is null)
        {
            return Result<ReviewDto>.Invalid("You have already reported this review. CorHub is looking at it.");
        }

        var reason = Clean(req.Reason);
        if (reason is null || reason.Length < 10)
        {
            return Result<ReviewDto>.Invalid("Say what is wrong with the review — false, abusive, or about somebody else.");
        }
        if (reason.Length > 500)
        {
            return Result<ReviewDto>.Invalid("Keep the reason under 500 characters.");
        }

        row.ReportReason = reason;
        row.ReportedAt = DateTimeOffset.UtcNow;
        row.ReportResolvedAt = null;
        await db.SaveChangesAsync(ct);

        var name = await NameOfAsync(businessId, ct) ?? "";
        return Result<ReviewDto>.Success(ToDto(row, name, Audience.Owner, null));
    }

    /* ------------------------------ the Super Admin ------------------------ */

    /// <param name="filter">"reported" (waiting for a decision), "hidden", or anything else for all.</param>
    public async Task<List<ReviewDto>> AdminListAsync(string? filter, string? search, CancellationToken ct)
    {
        var rows =
            from r in db.Reviews.AsNoTracking()
            join b in db.Businesses.AsNoTracking() on r.BusinessId equals b.Id
            join a in db.Accounts.AsNoTracking() on r.AccountId equals a.Id into authors
            from a in authors.DefaultIfEmpty()
            select new { r, b.TradeName, Email = a != null ? a.Email : null };

        rows = (filter ?? "").Trim().ToLowerInvariant() switch
        {
            "reported" => rows.Where(x => x.r.ReportedAt != null && x.r.ReportResolvedAt == null),
            "hidden" => rows.Where(x => x.r.Hidden),
            _ => rows
        };

        var word = Clean(search);
        if (word is not null)
        {
            rows = rows.Where(x =>
                x.TradeName.Contains(word)
                || x.r.AuthorName.Contains(word)
                || (x.r.Text != null && x.r.Text.Contains(word)));
        }

        var list = await rows.OrderByDescending(x => x.r.CreatedAt).Take(500).ToListAsync(ct);
        return list
            .Select(x => ToDto(x.r, x.TradeName, Audience.Admin, null) with { AuthorEmail = x.Email })
            .ToList();
    }

    /// <summary>
    /// Hides a review, or puts it back. Either way this is the Super Admin's
    /// decision on any report the owner made, so the report is closed.
    /// </summary>
    public async Task<Result<ReviewDto>> AdminSetStatusAsync(ReviewStatusRequest req, CancellationToken ct)
    {
        var row = await db.Reviews.FirstOrDefaultAsync(r => r.Id == req.ReviewId, ct);
        if (row is null)
        {
            return Result<ReviewDto>.NotFound("That review no longer exists.");
        }

        var reason = Clean(req.Reason);
        if (req.Hidden && (reason is null || reason.Length < 5))
        {
            return Result<ReviewDto>.Invalid("Say why it is being hidden. The author is told.");
        }
        if (reason is not null && reason.Length > 300)
        {
            return Result<ReviewDto>.Invalid("Keep the reason under 300 characters.");
        }

        var now = DateTimeOffset.UtcNow;
        var changed = row.Hidden != req.Hidden;
        row.Hidden = req.Hidden;
        row.HiddenReason = req.Hidden ? reason : null;
        row.HiddenAt = req.Hidden ? now : null;
        if (row.ReportedAt is not null && row.ReportResolvedAt is null)
        {
            row.ReportResolvedAt = now;
        }
        await db.SaveChangesAsync(ct);

        var name = await NameOfAsync(row.BusinessId, ct) ?? "";
        if (changed)
        {
            await RescoreAsync(row.BusinessId, ct);

            push.Enqueue(new PushNote(
                row.AccountId,
                req.Hidden ? "Your review was hidden" : "Your review is visible again",
                PushQueue.Preview(req.Hidden
                    ? $"Your review of {name} was hidden by CorHub: {reason}"
                    : $"Your review of {name} is shown on their page again."),
                await CustomerLinkAsync(row.BusinessId, ct),
                $"review-{row.Id}"));
        }

        var email = await db.Accounts.AsNoTracking()
            .Where(a => a.Id == row.AccountId)
            .Select(a => a.Email)
            .FirstOrDefaultAsync(ct);
        return Result<ReviewDto>.Success(ToDto(row, name, Audience.Admin, null) with { AuthorEmail = email });
    }

    /* --------------------------------- helpers ----------------------------- */

    private sealed record Interaction(string Kind, DateTimeOffset At);

    /// <summary>
    /// The latest real dealing this person had with the business: something
    /// booked and completed counts first, an answered enquiry otherwise.
    /// </summary>
    private async Task<Interaction?> BasisAsync(Guid accountId, Guid businessId, CancellationToken ct)
    {
        var booking = await db.ServiceBookings.AsNoTracking()
            .Where(b => b.AccountId == accountId
                        && b.BusinessId == businessId
                        && b.Status == ServiceBookingStatus.Completed)
            .OrderByDescending(b => b.ScheduledAt)
            .Select(b => new { b.Purpose, b.ScheduledAt })
            .FirstOrDefaultAsync(ct);
        if (booking is not null)
        {
            return new Interaction(booking.Purpose ?? "booking", booking.ScheduledAt);
        }

        // Somebody the institute selected or admitted has dealt with it for real.
        var admission = await db.EducationApplications.AsNoTracking()
            .Where(a => a.AccountId == accountId
                        && a.BusinessId == businessId
                        && (a.Status == "selected" || a.Status == "paid" || a.Status == "admitted"))
            .OrderByDescending(a => a.UpdatedAt)
            .Select(a => (DateTimeOffset?)a.UpdatedAt)
            .FirstOrDefaultAsync(ct);
        if (admission is not null)
        {
            return new Interaction("admission", admission.Value);
        }

        var enquiry = await db.LeadRecipients.AsNoTracking()
            .Where(r => r.BusinessId == businessId
                        && r.Status != LeadStatus.New
                        && r.Lead!.CustomerId == accountId)
            .OrderByDescending(r => r.Lead!.CreatedAt)
            .Select(r => (DateTimeOffset?)r.Lead!.CreatedAt)
            .FirstOrDefaultAsync(ct);

        return enquiry is null ? null : new Interaction("enquiry", enquiry.Value);
    }

    public static string BasisLabel(string? basis) => basis switch
    {
        "visit" => "Campus visit",
        "demo" => "Demo class",
        "counselling" => "Counselling session",
        "booking" => "Service booked",
        "admission" => "Admission",
        "enquiry" => "Enquiry answered",
        _ => "Verified interaction"
    };

    private async Task<IReadOnlyList<ReviewAspectDto>> AspectsForAsync(Guid businessId, CancellationToken ct)
    {
        var profile = await db.EducationProfiles.AsNoTracking()
            .Where(p => p.BusinessId == businessId)
            .Select(p => new { p.ProviderType, p.Kind })
            .FirstOrDefaultAsync(ct);
        return ReviewAspects.For(profile?.ProviderType, profile?.Kind);
    }

    /// <summary>Works the score out again from the visible reviews and keeps it on the business.</summary>
    private async Task RescoreAsync(Guid businessId, CancellationToken ct)
    {
        var stars = await db.Reviews.AsNoTracking()
            .Where(r => r.BusinessId == businessId && !r.Hidden)
            .Select(r => r.Stars)
            .ToListAsync(ct);

        decimal? average = stars.Count == 0 ? null : Math.Round((decimal)stars.Average(), 2);
        var count = stars.Count;

        await db.Businesses
            .Where(b => b.Id == businessId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(b => b.RatingAvg, average)
                .SetProperty(b => b.RatingCount, count), ct);
    }

    private Task<string?> NameOfAsync(Guid businessId, CancellationToken ct) =>
        db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => b.TradeName)
            .FirstOrDefaultAsync(ct);

    /// <summary>Where a notification takes the owner: the reviews screen they have.</summary>
    private async Task<string> OwnerLinkAsync(Guid businessId, CancellationToken ct) =>
        await db.EducationProfiles.AnyAsync(p => p.BusinessId == businessId, ct)
            ? "/owner/education/reviews"
            : "/owner/dashboard";

    /// <summary>Where a notification takes the customer: the page the review is on.</summary>
    private async Task<string> CustomerLinkAsync(Guid businessId, CancellationToken ct) =>
        await db.EducationProfiles.AnyAsync(p => p.BusinessId == businessId, ct)
            ? $"/education/provider/{businessId}?tab=reviews"
            : "/services";

    private enum Audience
    {
        Public,
        Author,
        Owner,
        Admin
    }

    private static ReviewDto ToDto(Review r, string businessName, Audience audience, Guid? viewer)
    {
        var dto = new ReviewDto(
            r.Id,
            r.BusinessId,
            businessName,
            audience == Audience.Admin ? r.AuthorName : ShortName(r.AuthorName),
            r.Stars,
            ReviewAspects.Parse(r.Aspects),
            r.Text,
            r.Basis,
            BasisLabel(r.Basis),
            r.BasisAt,
            r.Reply,
            r.RepliedAt,
            r.Hidden,
            r.CreatedAt,
            r.EditedAt)
        {
            Mine = viewer is not null && r.AccountId == viewer
        };

        return audience switch
        {
            Audience.Public => dto,
            Audience.Author => dto with { HiddenReason = r.HiddenReason },
            _ => dto with
            {
                HiddenReason = r.HiddenReason,
                ReportReason = r.ReportReason,
                ReportedAt = r.ReportedAt,
                ReportResolvedAt = r.ReportResolvedAt
            }
        };
    }

    /// <summary>"Sneha Iyer" becomes "Sneha I." — enough to be a person, not enough to be found.</summary>
    private static string ShortName(string full)
    {
        var words = full.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length switch
        {
            0 => "A CorHub user",
            1 => words[0],
            _ => $"{words[0]} {char.ToUpperInvariant(words[^1][0])}."
        };
    }

    private static string? Clean(string? value)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static string Cap(string value, int max) => value.Length <= max ? value : value[..max];
}
