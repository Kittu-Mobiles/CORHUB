namespace EstateHub.DataAccess.Entities;

/// <summary>
/// One student's application for admission to one course at one institute.
///
/// It starts as a draft the applicant fills in over several steps, is
/// submitted, and is then moved along by the institute: under review,
/// shortlisted, interview, selected. A selected student pays the registration
/// fee straight to the institute and uploads the receipt; the student is
/// admitted only when the institute says the money has arrived.
/// </summary>
public class EducationApplication
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }
    /// <summary>The account that applied — a parent, for a child.</summary>
    public Guid AccountId { get; set; }

    public Guid? CourseId { get; set; }
    /// <summary>The course's name as it was, kept so the application still reads right if it is renamed.</summary>
    public string CourseName { get; set; } = "";

    /// <summary>
    /// "draft", "submitted", "review", "shortlisted", "interview", "selected",
    /// "paid" (fee reported, waiting for the institute to confirm), "admitted",
    /// "rejected" or "withdrawn".
    /// </summary>
    public string Status { get; set; } = "draft";

    /// <summary>The institute's own running number, given when the application is submitted.</summary>
    public int? Number { get; set; }

    /* ------------------------------ the student ----------------------------- */
    public string? StudentName { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public string? Gender { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? PhotoUrl { get; set; }

    /* ------------------------- the parent or guardian ----------------------- */
    public string? ParentName { get; set; }
    public string? ParentRelation { get; set; }
    public string? ParentPhone { get; set; }
    public string? ParentOccupation { get; set; }

    /* --------------------------- education so far --------------------------- */
    /// <summary>The last class or qualification completed.</summary>
    public string? Qualification { get; set; }
    public string? PreviousInstitution { get; set; }
    public string? Board { get; set; }
    /// <summary>As the applicant states it: "86%", "8.4 CGPA".</summary>
    public string? Marks { get; set; }
    public int? YearOfPassing { get; set; }

    /// <summary>Anything the applicant wants the institute to know.</summary>
    public string? Statement { get; set; }

    /* ---------------------------- registration fee -------------------------- */
    /// <summary>The course's registration fee as it stood when the application was submitted.</summary>
    public decimal? RegistrationFee { get; set; }
    /// <summary>"upi", "bank" or — taken at the counter — "cash".</summary>
    public string? PayMethod { get; set; }
    public string? PayRef { get; set; }
    public string? ReceiptUrl { get; set; }
    public string? ReceiptHash { get; set; }
    /// <summary>When the applicant reported the payment.</summary>
    public DateTimeOffset? PaidAt { get; set; }
    /// <summary>When the institute said the money had arrived. Only then is the student admitted.</summary>
    public DateTimeOffset? PaymentConfirmedAt { get; set; }
    public Guid? InvoiceId { get; set; }

    /* -------------------------------- interview ----------------------------- */
    public DateTimeOffset? InterviewAt { get; set; }
    public string? InterviewNote { get; set; }
    public DateTimeOffset? InterviewReminderSentAt { get; set; }

    /// <summary>The institute's latest word to the applicant: what is needed, or why not.</summary>
    public string? OwnerNote { get; set; }

    public DateTimeOffset? SubmittedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>A file attached to an application: the photo, a marks memo, an identity proof.</summary>
public class EducationApplicationDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ApplicationId { get; set; }
    /// <summary>"photo", "marks", "id", "transfer" or "other".</summary>
    public string Kind { get; set; } = "other";
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>One step in an application's history: what it became, who made it so, and when.</summary>
public class EducationApplicationEvent
{
    public long Id { get; set; }
    public Guid ApplicationId { get; set; }
    public string Status { get; set; } = "";
    public string? Note { get; set; }
    /// <summary>"applicant" or "institute".</summary>
    public string By { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
