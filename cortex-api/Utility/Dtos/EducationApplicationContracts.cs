namespace EstateHub.Utility.Dtos;

/* ====================== education: admission applications ===================== */

public record ApplicationDocumentDto(Guid Id, string Kind, string Name, string Url, DateTimeOffset CreatedAt);

/// <summary>One step in an application's history.</summary>
public record ApplicationEventDto(string Status, string? Note, string By, DateTimeOffset CreatedAt);

/// <summary>An application, as its applicant and the institute both see it.</summary>
public record EducationApplicationDto
{
    public Guid Id { get; init; }
    public Guid BusinessId { get; init; }
    public string ProviderName { get; init; } = "";
    public Guid? CourseId { get; init; }
    public string CourseName { get; init; } = "";
    /// <summary>
    /// "draft", "submitted", "review", "shortlisted", "interview", "selected",
    /// "paid", "admitted", "rejected" or "withdrawn".
    /// </summary>
    public string Status { get; init; } = "";
    public int? Number { get; init; }

    public string? StudentName { get; init; }
    /// <summary>yyyy-MM-dd</summary>
    public string? DateOfBirth { get; init; }
    public string? Gender { get; init; }
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? Address { get; init; }
    public string? PhotoUrl { get; init; }

    public string? ParentName { get; init; }
    public string? ParentRelation { get; init; }
    public string? ParentPhone { get; init; }
    public string? ParentOccupation { get; init; }

    public string? Qualification { get; init; }
    public string? PreviousInstitution { get; init; }
    public string? Board { get; init; }
    public string? Marks { get; init; }
    public int? YearOfPassing { get; init; }
    public string? Statement { get; init; }

    public decimal? RegistrationFee { get; init; }
    public string? PayMethod { get; init; }
    public string? PayRef { get; init; }
    public string? ReceiptUrl { get; init; }
    public DateTimeOffset? PaidAt { get; init; }
    public DateTimeOffset? PaymentConfirmedAt { get; init; }
    /// <summary>The bill raised when the fee was confirmed. The institute's side only.</summary>
    public Guid? InvoiceId { get; init; }

    public DateTimeOffset? InterviewAt { get; init; }
    public string? InterviewNote { get; init; }
    public string? OwnerNote { get; init; }

    public DateTimeOffset? SubmittedAt { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }

    public IReadOnlyList<ApplicationDocumentDto> Documents { get; init; } = [];
    public IReadOnlyList<ApplicationEventDto> Events { get; init; } = [];

    /* The Super Admin's list only. */
    public string? ApplicantEmail { get; init; }
}

/// <summary>What the step form saves. Everything is optional until the application is submitted.</summary>
public record SaveApplicationRequest
{
    public Guid? Id { get; init; }
    public Guid BusinessId { get; init; }
    public Guid? CourseId { get; init; }

    public string? StudentName { get; init; }
    public string? DateOfBirth { get; init; }
    public string? Gender { get; init; }
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? Address { get; init; }

    public string? ParentName { get; init; }
    public string? ParentRelation { get; init; }
    public string? ParentPhone { get; init; }
    public string? ParentOccupation { get; init; }

    public string? Qualification { get; init; }
    public string? PreviousInstitution { get; init; }
    public string? Board { get; init; }
    public string? Marks { get; init; }
    public int? YearOfPassing { get; init; }
    public string? Statement { get; init; }
}

public record ApplicationIdRequest(Guid Id);

public record ApplicationDocumentRemoveRequest(Guid Id, Guid DocumentId);

/// <summary>The institute moves an application along: "review", "shortlisted", "interview", "selected", "admitted" or "rejected".</summary>
public record ApplicationStatusRequest(Guid Id, string? Status, string? Note, DateTimeOffset? InterviewAt);

/// <summary>The institute says whether the registration fee has arrived.</summary>
public record ApplicationPaymentRequest(Guid Id, bool Received, string? Note);

/// <summary>What the "pay the registration fee" dialog needs: how much, and where to send it.</summary>
public record ApplicationFeeInfoDto(
    Guid ApplicationId,
    string CourseName,
    string ProviderName,
    decimal Amount,
    PayoutDto Payee,
    bool CanPay,
    string? Reason);
