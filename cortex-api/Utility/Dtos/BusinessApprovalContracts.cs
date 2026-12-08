namespace EstateHub.Utility.Dtos;

/* ============================ business approval ============================ */

/// <summary>Where a business stands with CorHub's one-time approval, as its owner sees it.</summary>
public record BusinessApprovalStateDto(
    /// <summary>False for a kind of business that publishes without approval.</summary>
    bool Required,
    /// <summary>"none" (not submitted), "pending", "approved", "rejected" or "suspended".</summary>
    string Status,
    /// <summary>What the Super Admin said when rejecting or suspending.</summary>
    string? Note,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? DecidedAt,
    /// <summary>What still has to be filled in before it can be submitted.</summary>
    IReadOnlyList<string> Needs,
    int Documents);

public record BusinessApprovalDocumentDto(long Id, string Name, string? Kind, string Url, DateTimeOffset UploadedAt);

/// <summary>One line of the approval log.</summary>
public record BusinessApprovalEventDto(string Status, string? Note, string ActorName, string ActorRole, DateTimeOffset CreatedAt);

/// <summary>A business in the Super Admin's approval list, with what is needed to decide.</summary>
public record BusinessApprovalDto(
    Guid BusinessId,
    string Name,
    string KindName,
    string? CityName,
    string? Area,
    string? Address,
    string? About,
    string? Phone,
    string? Email,
    string OwnerName,
    string OwnerEmail,
    string? OwnerPhone,
    string Status,
    string? Note,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? DecidedAt,
    /// <summary>True while the provider's page is shown to users.</summary>
    bool Published,
    int Courses,
    DateTimeOffset CreatedAt,
    IReadOnlyList<BusinessApprovalDocumentDto> Documents,
    IReadOnlyList<BusinessApprovalEventDto> History);

/// <summary>The Super Admin's decision: "approve", "reject", "suspend" or "reactivate".</summary>
public record BusinessApprovalDecisionRequest(Guid BusinessId, string? Action, string? Note);
