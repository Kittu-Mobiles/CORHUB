namespace EstateHub.DataAccess.Entities;

/* ====================== My Training & Career ====================== */

/// <summary>
/// A job vacancy published by a Placement or Recruitment Consultant under
/// My Training & Career. Kept separate from EducationCourse so job postings
/// never mix with training courses.
/// </summary>
public class JobVacancy
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }

    public string JobTitle { get; set; } = "";
    public string? CategoryId { get; set; }
    public string? Subcategory { get; set; }

    public string? CompanyName { get; set; }
    public string? CompanyDescription { get; set; }
    public string? JobDescription { get; set; }
    public string? RequiredQualification { get; set; }
    public string? RequiredSkills { get; set; }
    public string? ExperienceRange { get; set; }
    public string? SalaryRange { get; set; }

    public string? Country { get; set; }
    public string? State { get; set; }
    public string? City { get; set; }

    /// <summary>"Full Time", "Part Time", "Contract", or "Internship".</summary>
    public string JobType { get; set; } = "Full Time";
    /// <summary>"Onsite", "Remote", or "Hybrid".</summary>
    public string WorkMode { get; set; } = "Onsite";

    public int? Vacancies { get; set; }
    public DateOnly? ApplicationDeadline { get; set; }
    public string? ContactDetails { get; set; }

    /// <summary>"draft", "published", or "closed".</summary>
    public string Status { get; set; } = "published";

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// A candidate's job application against a JobVacancy, including their
/// resume URL, qualification, expected salary, and consultant review status.
/// </summary>
public class JobApplication
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid JobVacancyId { get; set; }
    public Guid BusinessId { get; set; }
    public Guid AccountId { get; set; }

    public int? Number { get; set; }
    public string CandidateName { get; set; } = "";
    public string? Email { get; set; }
    public string? Mobile { get; set; }
    public string? Qualification { get; set; }
    public string? Experience { get; set; }
    public string? Skills { get; set; }
    public string? CurrentLocation { get; set; }
    public string? ExpectedSalary { get; set; }
    public string? ResumeUrl { get; set; }
    public string? CoverLetter { get; set; }

    /// <summary>
    /// "submitted", "review", "shortlisted", "interview", "selected",
    /// "rejected", or "withdrawn".
    /// </summary>
    public string Status { get; set; } = "submitted";
    public string? OwnerNote { get; set; }
    public DateTimeOffset? InterviewAt { get; set; }

    public DateTimeOffset AppliedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// A user booking or service request for Career Counselling, Resume Writing,
/// LinkedIn Profiles, Interview Preparation, or Mock Interviews.
/// </summary>
public class CareerServiceRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }
    public Guid AccountId { get; set; }
    public Guid? CourseId { get; set; }

    /// <summary>"counselling", "resume", or "interview".</summary>
    public string ServiceKind { get; set; } = "counselling";
    public string ServiceName { get; set; } = "";

    public string CustomerName { get; set; } = "";
    public string? CustomerPhone { get; set; }
    public string? CustomerEmail { get; set; }

    public string? DeliveryMode { get; set; }
    public DateOnly? PreferredDate { get; set; }
    public string? PreferredTiming { get; set; }
    public string? ResumeUrl { get; set; }
    public string? Notes { get; set; }
    public string? OwnerNote { get; set; }

    /// <summary>"pending", "confirmed", "in-progress", "completed", or "cancelled".</summary>
    public string Status { get; set; } = "pending";

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
