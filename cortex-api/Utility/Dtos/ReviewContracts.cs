namespace EstateHub.Utility.Dtos;

/* ============================ ratings and reviews =========================== */

/// <summary>One of the smaller ratings a review can carry — "teaching", "value".</summary>
public record ReviewAspectDto(string Id, string Label);

/// <summary>A smaller rating averaged over every visible review.</summary>
public record ReviewAspectScoreDto(string Id, string Label, decimal Average, int Count);

/// <summary>The score of a business: the average, and how the stars are spread.</summary>
public record ReviewSummaryDto(
    decimal? Average,
    int Count,
    /// <summary>How many reviews gave 5, 4, 3, 2 and 1 stars, in that order.</summary>
    IReadOnlyList<int> Stars,
    IReadOnlyList<ReviewAspectScoreDto> Aspects);

public record ReviewDto(
    Guid Id,
    Guid BusinessId,
    string BusinessName,
    /// <summary>First name and the initial of the surname. The Super Admin sees the whole name.</summary>
    string AuthorName,
    int Stars,
    IReadOnlyDictionary<string, int> Aspects,
    string? Text,
    /// <summary>"visit", "demo", "counselling", "booking" or "enquiry".</summary>
    string Basis,
    /// <summary>"Campus visit", "Demo class" — what makes this a verified interaction.</summary>
    string BasisLabel,
    DateTimeOffset? BasisAt,
    string? Reply,
    DateTimeOffset? RepliedAt,
    bool Hidden,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt)
{
    /// <summary>True on the reader's own review.</summary>
    public bool Mine { get; init; }

    /* The owner and the Super Admin only. */
    public string? ReportReason { get; init; }
    public DateTimeOffset? ReportedAt { get; init; }
    public DateTimeOffset? ReportResolvedAt { get; init; }

    /* The author, the owner and the Super Admin. */
    public string? HiddenReason { get; init; }

    /* The Super Admin only. */
    public string? AuthorEmail { get; init; }
}

/// <summary>A business's reviews, one page at a time, with the score above them.</summary>
public record ReviewPageDto(
    ReviewSummaryDto Summary,
    int Total,
    int Page,
    int PageSize,
    IReadOnlyList<ReviewDto> Items)
{
    /// <summary>The reader's own review, wherever it falls in the list — even when hidden.</summary>
    public ReviewDto? Mine { get; init; }
}

/// <summary>Whether this person may review this business, and why not when they may not.</summary>
public record CanReviewDto(
    bool Allowed,
    string? Reason,
    string? Basis,
    string? BasisLabel,
    DateTimeOffset? BasisAt,
    IReadOnlyList<ReviewAspectDto> Aspects,
    ReviewDto? Mine);

public record SaveReviewRequest
{
    public Guid BusinessId { get; init; }
    public int Stars { get; init; }
    public Dictionary<string, int>? Aspects { get; init; }
    public string? Text { get; init; }
}

public record ReviewReplyRequest(Guid ReviewId, string? Reply);

public record ReviewReportRequest(Guid ReviewId, string? Reason);

public record ReviewStatusRequest(Guid ReviewId, bool Hidden, string? Reason);
