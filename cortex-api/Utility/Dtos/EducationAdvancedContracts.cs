namespace EstateHub.Utility.Dtos;

/* ================== education: placements and success stories ================= */

/// <summary>One year of placements, as the institution states it.</summary>
public record EducationPlacementDto(
    Guid Id,
    int Year,
    int? TotalStudents,
    int? Placed,
    decimal? PlacedPercent,
    /// <summary>Lakhs of rupees a year — 6.5 means ₹6.5 LPA.</summary>
    decimal? HighestPackage,
    decimal? AveragePackage,
    decimal? LowestPackage,
    IReadOnlyList<string> Recruiters,
    IReadOnlyList<string> Roles,
    string? InternshipNote,
    /// <summary>True once the Super Admin has checked the proof for this year.</summary>
    bool Verified)
{
    /* The owner and the Super Admin only. */
    public string? ProofUrl { get; init; }
    /// <summary>"none", "pending", "verified" or "returned".</summary>
    public string? Status { get; init; }
    public string? ReviewNote { get; init; }
}

/// <summary>One person's outcome: placed at a company, admitted abroad, visa granted.</summary>
public record EducationStoryDto(
    Guid Id,
    string Name,
    string? Course,
    string? Organisation,
    string? Outcome,
    string? PhotoUrl,
    string? Text,
    int? Year);

public record SaveEducationPlacementRequest
{
    public Guid? Id { get; init; }
    public int Year { get; init; }
    public int? TotalStudents { get; init; }
    public int? Placed { get; init; }
    public decimal? PlacedPercent { get; init; }
    public decimal? HighestPackage { get; init; }
    public decimal? AveragePackage { get; init; }
    public decimal? LowestPackage { get; init; }
    public List<string>? Recruiters { get; init; }
    public List<string>? Roles { get; init; }
    public string? InternshipNote { get; init; }
    public string? ProofUrl { get; init; }
}

public record SaveEducationStoryRequest
{
    public Guid? Id { get; init; }
    public string? Name { get; init; }
    public string? Course { get; init; }
    public string? Organisation { get; init; }
    public string? Outcome { get; init; }
    public string? PhotoUrl { get; init; }
    public string? Text { get; init; }
    public int? Year { get; init; }
}

/// <summary>A placement year in the Super Admin's verification list.</summary>
public record AdminPlacementDto(
    Guid Id,
    Guid BusinessId,
    string BusinessName,
    string KindName,
    string? CityName,
    int Year,
    int? TotalStudents,
    int? Placed,
    decimal? PlacedPercent,
    decimal? HighestPackage,
    decimal? AveragePackage,
    decimal? LowestPackage,
    IReadOnlyList<string> Recruiters,
    string? ProofUrl,
    string Status,
    string? ReviewNote,
    DateTimeOffset UpdatedAt);

/// <summary>Marks a year verified, or sends it back with a note saying what is missing.</summary>
public record PlacementVerifyRequest(Guid Id, bool Verified, string? Note);
