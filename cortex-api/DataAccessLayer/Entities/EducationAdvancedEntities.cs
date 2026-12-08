namespace EstateHub.DataAccess.Entities;

/// <summary>
/// One year of placements at a college, university, coaching or training
/// institute, as the institution states it. There is one row per provider per
/// year.
///
/// The numbers are the owner's own. Uploading proof asks the Super Admin to
/// check them; only then does the year carry "Verified by CorHub".
/// </summary>
public class EducationPlacement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }
    public int Year { get; set; }

    public int? TotalStudents { get; set; }
    public int? Placed { get; set; }

    /// <summary>Worked out from the two counts when both are there; otherwise as typed.</summary>
    public decimal? PlacedPercent { get; set; }

    /// <summary>Packages in lakhs of rupees a year — 6.5 means ₹6.5 LPA.</summary>
    public decimal? HighestPackage { get; set; }
    public decimal? AveragePackage { get; set; }
    public decimal? LowestPackage { get; set; }

    /// <summary>The companies that hired. One per line.</summary>
    public string? Recruiters { get; set; }

    /// <summary>The jobs students were hired for. One per line.</summary>
    public string? Roles { get; set; }

    public string? InternshipNote { get; set; }

    /// <summary>The placement report or offer letters the owner uploaded as proof.</summary>
    public string? ProofUrl { get; set; }

    /// <summary>
    /// "none" (no proof given), "pending" (proof given, waiting for the Super
    /// Admin), "verified", or "returned" (sent back with a note).
    /// </summary>
    public string Status { get; set; } = "none";

    /// <summary>What the Super Admin said when sending it back.</summary>
    public string? ReviewNote { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public Guid? VerifiedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// One person's outcome, told briefly: a student placed at a company, or a
/// consultant's client who got the admission, the visa or the job.
/// </summary>
public class EducationStory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }

    public string Name { get; set; } = "";

    /// <summary>What they studied or which service they took.</summary>
    public string? Course { get; set; }

    /// <summary>The company that hired them, or the university that admitted them.</summary>
    public string? Organisation { get; set; }

    /// <summary>The package, the country, the visa — "₹8 LPA", "MS in USA, Fall 2026".</summary>
    public string? Outcome { get; set; }

    public string? PhotoUrl { get; set; }
    public string? Text { get; set; }
    public int? Year { get; set; }

    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
