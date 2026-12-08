namespace EstateHub.Utility.Dtos;

/* ====================== My Training & Career DTOs ====================== */

public record TrainingCareerSummaryDto(
    int TotalCourses,
    int ActiveCourses,
    int TotalBatches,
    int ActiveBatches,
    int TotalJobs,
    int ActiveJobs,
    int ClosedJobs,
    int TotalJobApplications,
    int NewJobApplications,
    int ShortlistedApplications,
    int InterviewApplications,
    int SelectedApplications,
    int TotalCareerRequests,
    int PendingCareerRequests,
    int ConfirmedCareerRequests,
    int CompletedCareerRequests);

public record JobVacancyDto(
    Guid Id,
    Guid BusinessId,
    string? ConsultancyName,
    string JobTitle,
    string? CategoryId,
    string? Subcategory,
    string? CompanyName,
    string? CompanyDescription,
    string? JobDescription,
    string? RequiredQualification,
    string? RequiredSkills,
    string? ExperienceRange,
    string? SalaryRange,
    string? Country,
    string? State,
    string? City,
    string JobType,
    string WorkMode,
    int? Vacancies,
    string? ApplicationDeadline,
    string? ContactDetails,
    string Status,
    int ApplicationCount,
    DateTimeOffset CreatedAt);

public record SaveJobVacancyRequest
{
    public Guid? Id { get; init; }
    public string JobTitle { get; init; } = "";
    public string? CategoryId { get; init; }
    public string? Subcategory { get; init; }
    public string? CompanyName { get; init; }
    public string? CompanyDescription { get; init; }
    public string? JobDescription { get; init; }
    public string? RequiredQualification { get; init; }
    public string? RequiredSkills { get; init; }
    public string? ExperienceRange { get; init; }
    public string? SalaryRange { get; init; }
    public string? Country { get; init; }
    public string? State { get; init; }
    public string? City { get; init; }
    public string? JobType { get; init; }
    public string? WorkMode { get; init; }
    public int? Vacancies { get; init; }
    public string? ApplicationDeadline { get; init; }
    public string? ContactDetails { get; init; }
    public string? Status { get; init; }
}

public record SetJobStatusRequest(Guid Id, string Status);
public record RemoveJobRequest(Guid Id);

public record JobApplicationDto(
    Guid Id,
    Guid JobVacancyId,
    string JobTitle,
    string? CompanyName,
    int? Number,
    string CandidateName,
    string? Email,
    string? Mobile,
    string? Qualification,
    string? Experience,
    string? Skills,
    string? CurrentLocation,
    string? ExpectedSalary,
    string? ResumeUrl,
    string? CoverLetter,
    string Status,
    string? OwnerNote,
    DateTimeOffset? InterviewAt,
    DateTimeOffset AppliedAt);

public record SubmitJobApplicationRequest
{
    public Guid JobVacancyId { get; init; }
    public string CandidateName { get; init; } = "";
    public string? Email { get; init; }
    public string? Mobile { get; init; }
    public string? Qualification { get; init; }
    public string? Experience { get; init; }
    public string? Skills { get; init; }
    public string? CurrentLocation { get; init; }
    public string? ExpectedSalary { get; init; }
    public string? ResumeUrl { get; init; }
    public string? CoverLetter { get; init; }
}

public record UpdateJobApplicationStatusRequest(
    Guid Id,
    string Status,
    string? OwnerNote,
    DateTimeOffset? InterviewAt);

public record CareerServiceRequestDto(
    Guid Id,
    Guid BusinessId,
    string? ProviderName,
    Guid? CourseId,
    string ServiceKind,
    string ServiceName,
    string CustomerName,
    string? CustomerPhone,
    string? CustomerEmail,
    string? DeliveryMode,
    string? PreferredDate,
    string? PreferredTiming,
    string? ResumeUrl,
    string? Notes,
    string? OwnerNote,
    string Status,
    DateTimeOffset CreatedAt);

public record SubmitCareerServiceRequest
{
    public Guid BusinessId { get; init; }
    public Guid? CourseId { get; init; }
    public string ServiceKind { get; init; } = "counselling";
    public string ServiceName { get; init; } = "";
    public string CustomerName { get; init; } = "";
    public string? CustomerPhone { get; init; }
    public string? CustomerEmail { get; init; }
    public string? DeliveryMode { get; init; }
    public string? PreferredDate { get; init; }
    public string? PreferredTiming { get; init; }
    public string? ResumeUrl { get; init; }
    public string? Notes { get; init; }
}

public record UpdateCareerRequestStatusRequest(
    Guid Id,
    string Status,
    string? OwnerNote);
