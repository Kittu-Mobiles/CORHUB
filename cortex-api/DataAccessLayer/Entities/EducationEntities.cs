namespace EstateHub.DataAccess.Entities;

/* =============================== education ============================== */

/*
 * An education provider is a Business like any other — one owner, one name,
 * one set of photos and documents — with the rows below hanging off it. There
 * is no second "provider" table: the profile is the education half of a
 * business, the courses are what it teaches, and the batches are when.
 */

/// <summary>
/// The education half of a business: what kind of provider it is and the
/// facts a parent or student reads before getting in touch.
///
/// <see cref="ProviderType"/> decides how the screens behave — a student
/// travels to an institute, a tutor travels to the student, a consultant is
/// met at an office or on a call — and <see cref="Kind"/> says which of those
/// it is in words people use: school, college, home tutor, visa consultant.
/// </summary>
public class EducationProfile
{
    /// <summary>One per business, so the business id is the key.</summary>
    public Guid BusinessId { get; set; }

    /// <summary>"institute", "tutor" or "consultant".</summary>
    public string ProviderType { get; set; } = "institute";

    /// <summary>"school", "college", "home-tutor", "study-abroad" … see EducationKinds.</summary>
    public string Kind { get; set; } = "";

    public string? LogoUrl { get; set; }

    /// <summary>The city the campus, office or tutor is in. Search starts here.</summary>
    public string CityId { get; set; } = "";
    public string? Area { get; set; }

    /// <summary>The pin the owner dropped on the map.</summary>
    public decimal? Lat { get; set; }
    public decimal? Lng { get; set; }

    public string? OwnershipType { get; set; }
    public string? Affiliation { get; set; }
    public string? Recognition { get; set; }
    public string? Accreditation { get; set; }
    public string? Website { get; set; }

    /// <summary>One link per line.</summary>
    public string? SocialLinks { get; set; }

    public string? TeachingApproach { get; set; }

    /// <summary>One highlight per line.</summary>
    public string? Highlights { get; set; }

    /// <summary>Schools: the first and last class taught, as the owner writes them.</summary>
    public string? ClassesFrom { get; set; }
    public string? ClassesTo { get; set; }

    /* Tutors and consultants: the person rather than the campus. */
    public string? Qualification { get; set; }
    public int? ExperienceYears { get; set; }
    public string? Languages { get; set; }
    public string? Availability { get; set; }

    /// <summary>How teaching or counselling happens: "campus,home,online,hybrid,office,phone".</summary>
    public string? Modes { get; set; }

    /// <summary>The states a consultant or tutor takes students from. One per line.</summary>
    public string? StatesServed { get; set; }

    /// <summary>Study-abroad and visa consultants: the countries they handle. One per line.</summary>
    public string? CountriesServed { get; set; }

    /// <summary>How big the place is, as the owner states it.</summary>
    public int? StudentCount { get; set; }
    public int? StaffCount { get; set; }

    public bool AdmissionOpen { get; set; }
    public string? AdmissionNote { get; set; }

    /// <summary>
    /// Shown to users only while this is on. The owner switches it on once the
    /// page says enough to be worth reading; nothing waits for approval.
    /// </summary>
    public bool IsPublished { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }

    /// <summary>
    /// The lowest fee among the courses on offer, kept here so a results page
    /// can sort and filter by it without reading every course.
    /// </summary>
    public decimal? MinFee { get; set; }
    public string? MinFeeFrequency { get; set; }

    public int ViewCount { get; set; }

    /// <summary>
    /// The newest placement year and its percentage, kept here so a results
    /// page can show it and filter by "has placements" without reading years.
    /// </summary>
    public decimal? PlacementPercent { get; set; }
    public int? PlacementYear { get; set; }

    /// <summary>
    /// My Training & Career multi-role flags, comma-separated:
    /// "institute,trainer,placement,counsellor,resume-interview".
    /// </summary>
    public string? TrainingRolesCsv { get; set; }
    public string? RegistrationNumber { get; set; }
    public string? Country { get; set; }
    public string? State { get; set; }
    public string? District { get; set; }
    public string? PinCode { get; set; }
    public string? ServiceLocations { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Business? Business { get; set; }
}

/// <summary>
/// One thing a provider teaches or offers, with what it costs. A college has
/// many; that is the point — nobody makes a listing per course.
///
/// For a tutor a course is a subject ("Class X Maths"); for a consultant it
/// is a service ("Student visa guidance").
/// </summary>
public class EducationCourse
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }

    /// <summary>The catalogue category it is found under. One the business has chosen.</summary>
    public string? CategoryId { get; set; }

    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string? Duration { get; set; }
    public string? Eligibility { get; set; }

    public decimal? Fee { get; set; }

    /// <summary>"month", "term", "year", "course", "hour" or "session".</summary>
    public string? FeeFrequency { get; set; }

    public decimal? RegistrationFee { get; set; }
    public decimal? AdmissionFee { get; set; }
    public int? Seats { get; set; }

    /// <summary>How many of those seats are still free, as the owner last said.</summary>
    public int? SeatsAvailable { get; set; }

    /// <summary>What is taught: technologies for a training course, subjects for a class. Comma-separated.</summary>
    public string? Topics { get; set; }

    /// <summary>"campus", "home", "online", "hybrid", "office" or "phone".</summary>
    public string? Mode { get; set; }

    public string? Intake { get; set; }
    public DateOnly? ApplicationDeadline { get; set; }
    public string? DocumentsRequired { get; set; }

    /// <summary>Schools and tutors: the board and the class it is for.</summary>
    public string? Board { get; set; }
    public string? ClassLevel { get; set; }

    /// <summary>The service in the catalogue this was added under, from the + on My services.</summary>
    public int? CatalogueServiceId { get; set; }
    /// <summary>How many people teach it.</summary>
    public int? Trainers { get; set; }
    /// <summary>An institute's own claim: students work on live projects. Null when not said.</summary>
    public bool? LiveProjects { get; set; }
    public string? LiveProjectsNote { get; set; }
    /// <summary>An institute's own claim: it helps with placement after the course. Null when not said.</summary>
    public bool? PlacementSupport { get; set; }
    /// <summary>
    /// The fee options, one per line as "label<tab>amount": "3 months", "6 months
    /// with placement". <see cref="Fee"/> stays the figure search sorts by.
    /// </summary>
    public string? FeePlans { get; set; }
    /// <summary>Pictures of this course or its classroom, one upload address per line.</summary>
    public string? Photos { get; set; }

    /* Training & Career course extensions. */
    public string? CourseLevel { get; set; }
    public string? Syllabus { get; set; }
    public string? LearningOutcomes { get; set; }
    public decimal? DiscountFee { get; set; }
    public bool? CertificateAvailable { get; set; }
    public string? BrochureUrl { get; set; }
    public string? VideoUrl { get; set; }
    public string? TrainerName { get; set; }

    /*
     * A consultant's service only. Which kind of help it is — "study-abroad",
     * "visa", "job" or "career" — the visa it is about, the countries it
     * covers (one per line), the steps the client goes through, and how long
     * it usually takes. Eligibility, documents and the fee are the columns
     * every course already has.
     */
    public string? ServiceKind { get; set; }
    public string? VisaType { get; set; }
    public string? Countries { get; set; }
    public string? Process { get; set; }
    public string? Timeline { get; set; }

    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    /// <summary>
    /// The service listing this course was made from, for a business that was
    /// advertising before courses existed. Its booking page still works.
    /// </summary>
    public Guid? SourceListingId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<EducationBatch> Batches { get; set; } = [];
}

/// <summary>A running or coming group for a course: the days, the hours, the seats left.</summary>
public class EducationBatch
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CourseId { get; set; }
    public Guid BusinessId { get; set; }

    public string Name { get; set; } = "";
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }

    /// <summary>As written: "Monday – Saturday".</summary>
    public string? Days { get; set; }

    /// <summary>As written: "6:00 AM – 10:00 AM".</summary>
    public string? Timing { get; set; }

    public int? Capacity { get; set; }
    public int? AvailableSeats { get; set; }
    public string? Mode { get; set; }
    public string? Instructor { get; set; }
    public string? Location { get; set; }
    public decimal? BatchFee { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public EducationCourse? Course { get; set; }
}

/// <summary>
/// One entry in a list the Super Admin keeps — a board, an entrance exam, a
/// facility. All such lists share this table; <see cref="Kind"/> says which
/// list a row belongs to.
/// </summary>
public class EducationOption
{
    public long Id { get; set; }

    /// <summary>"board", "exam" or "facility" today. More lists come with later phases.</summary>
    public string Kind { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>For a list inside a list — a university inside a country.</summary>
    public long? ParentId { get; set; }

    public string? Icon { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>An entry a provider has ticked: this school has a library, teaches CBSE.</summary>
public class EducationProviderOption
{
    public Guid BusinessId { get; set; }
    public long OptionId { get; set; }

    public EducationOption? Option { get; set; }
}

/// <summary>
/// Somebody who teaches or works at a provider — a teacher, a trainer, a
/// counsellor. Parents ask who will be teaching before they ask anything else.
/// </summary>
public class EducationStaff
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }

    public string Name { get; set; } = "";

    /// <summary>"Principal", "Senior faculty", "Counsellor".</summary>
    public string? Designation { get; set; }

    /// <summary>What they teach or handle: "Physics", "USA admissions".</summary>
    public string? Subject { get; set; }

    public string? Qualification { get; set; }
    public int? ExperienceYears { get; set; }
    public string? PhotoUrl { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// How a provider's students did in one exam in one year: how many sat it,
/// how many passed, the pass percentage and the best score. For a consultant
/// the same row records students placed or visas obtained.
/// </summary>
public class EducationResult
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }

    public int Year { get; set; }

    /// <summary>"Class X (CBSE)", "NEET", "Campus placements".</summary>
    public string Exam { get; set; } = "";

    public int? Appeared { get; set; }
    public int? Passed { get; set; }

    /// <summary>0 to 100. Worked out from the two counts when both are given.</summary>
    public decimal? PassPercent { get; set; }

    /// <summary>As the owner writes it: "98.6%", "AIR 124", "₹28 LPA".</summary>
    public string? TopScore { get; set; }

    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>A provider a user has saved to come back to. One row per user per provider.</summary>
public class SavedProvider
{
    public Guid AccountId { get; set; }
    public Guid BusinessId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
