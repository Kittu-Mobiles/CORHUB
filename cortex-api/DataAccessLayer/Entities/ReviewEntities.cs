namespace EstateHub.DataAccess.Entities;

/// <summary>
/// What one customer says about one business, after really dealing with it.
///
/// One row per customer per business: writing again changes the same review.
/// It is not tied to Education — any business can be reviewed — though the
/// Education screens are the first to show it.
/// </summary>
public class Review
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }
    public Guid AccountId { get; set; }

    /// <summary>The name shown beside the review, as it was when it was written.</summary>
    public string AuthorName { get; set; } = "";

    /// <summary>1 to 5.</summary>
    public int Stars { get; set; }

    /// <summary>
    /// The smaller ratings — teaching, facilities, value for money — as
    /// "teaching=4;value=5". Which ones are asked depends on the kind of business.
    /// </summary>
    public string? Aspects { get; set; }

    public string? Text { get; set; }

    /// <summary>
    /// What the customer did with the business that lets them review it:
    /// "visit", "demo", "counselling", "booking" or "enquiry".
    /// </summary>
    public string Basis { get; set; } = "";
    public DateTimeOffset? BasisAt { get; set; }

    /// <summary>The owner's one reply, which they can edit.</summary>
    public string? Reply { get; set; }
    public DateTimeOffset? RepliedAt { get; set; }

    /// <summary>
    /// Why the owner asked the Super Admin to look at it. An owner can report a
    /// review; only the Super Admin can hide one.
    /// </summary>
    public string? ReportReason { get; set; }
    public DateTimeOffset? ReportedAt { get; set; }
    /// <summary>When the Super Admin decided on the report, either way.</summary>
    public DateTimeOffset? ReportResolvedAt { get; set; }

    /// <summary>Hidden by the Super Admin. A hidden review leaves the score.</summary>
    public bool Hidden { get; set; }
    public string? HiddenReason { get; set; }
    public DateTimeOffset? HiddenAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EditedAt { get; set; }
}
