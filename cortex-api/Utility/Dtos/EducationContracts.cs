namespace EstateHub.Utility.Dtos;

/* ================================ education ============================== */

/// <summary>One kind of provider: "school", "home-tutor", "visa" — and the type it belongs to.</summary>
public record EducationKindDto(string Id, string Name, string Type);

/// <summary>An entry of a list the Super Admin keeps: a board, an exam, a facility.</summary>
public record EducationOptionDto(long Id, string Kind, string Name, string? Icon)
{
    /// <summary>The entry this one belongs to: the country of a university.</summary>
    public long? ParentId { get; init; }
    /// <summary>That entry's name — "USA".</summary>
    public string? Group { get; init; }
}

/// <summary>What the forms and the filters are built from.</summary>
public record EducationMetaDto(
    IReadOnlyList<EducationKindDto> Kinds,
    IReadOnlyList<EducationOptionDto> Options);

public record EducationBatchDto(
    Guid Id,
    Guid CourseId,
    string Name,
    /// <summary>yyyy-MM-dd</summary>
    string? StartDate,
    string? EndDate,
    string? Days,
    string? Timing,
    int? Capacity,
    int? AvailableSeats,
    string? Mode,
    string? Instructor,
    string? Location,
    bool Active);

public record EducationCourseDto(
    Guid Id,
    string? CategoryId,
    string? CategoryName,
    string Name,
    string? Description,
    string? Duration,
    string? Eligibility,
    decimal? Fee,
    string? FeeFrequency,
    decimal? RegistrationFee,
    decimal? AdmissionFee,
    int? Seats,
    string? Mode,
    string? Intake,
    /// <summary>yyyy-MM-dd</summary>
    string? ApplicationDeadline,
    string? DocumentsRequired,
    string? Board,
    string? ClassLevel,
    bool Active,
    /// <summary>The old service listing this came from, whose booking page still works.</summary>
    Guid? ListingId,
    IReadOnlyList<EducationBatchDto> Batches)
{
    /// <summary>How many seats are still free, as the owner last said.</summary>
    public int? SeatsAvailable { get; init; }

    /// <summary>What is taught: technologies for a training course, subjects for a class.</summary>
    public IReadOnlyList<string> Topics { get; init; } = [];

    /* A consultant's service only. */
    /// <summary>"study-abroad", "visa", "job" or "career".</summary>
    public string? ServiceKind { get; init; }
    public string? VisaType { get; init; }
    public IReadOnlyList<string> Countries { get; init; } = [];
    public string? Process { get; init; }
    public string? Timeline { get; init; }

    /* What the upload page adds. */
    /// <summary>The catalogue service this was added under, when it came from the + on My services.</summary>
    public int? CatalogueServiceId { get; init; }
    public int? Trainers { get; init; }
    /// <summary>The provider's own statement. Null when it has not said either way.</summary>
    public bool? LiveProjects { get; init; }
    public string? LiveProjectsNote { get; init; }
    public bool? PlacementSupport { get; init; }
    /// <summary>The fee options: "3 months", "6 months with placement".</summary>
    public IReadOnlyList<EducationFeePlanDto> FeePlans { get; init; } = [];
    public IReadOnlyList<string> Photos { get; init; } = [];
}

/// <summary>One fee option of a course.</summary>
public record EducationFeePlanDto(string? Label, decimal Amount);

/// <summary>Somebody who teaches or works at a provider.</summary>
public record EducationStaffDto(
    Guid Id,
    string Name,
    string? Designation,
    string? Subject,
    string? Qualification,
    int? ExperienceYears,
    string? PhotoUrl);

/// <summary>How the students did in one exam in one year.</summary>
public record EducationResultDto(
    Guid Id,
    int Year,
    string Exam,
    int? Appeared,
    int? Passed,
    decimal? PassPercent,
    string? TopScore,
    string? Note);

public record EducationCategoryDto(string Id, string Name);

/// <summary>
/// A provider's whole page: the business facts, the education facts, what it
/// teaches and when. The same shape is what the owner edits.
/// </summary>
public record EducationProfileDto(
    Guid BusinessId,
    string Name,
    string? About,
    short? Since,
    bool Verified,
    string? Colour,
    string? Initials,
    string ProviderType,
    string Kind,
    string KindName,
    string? LogoUrl,
    string CityId,
    string? CityName,
    string? Area,
    string? Address,
    decimal? Lat,
    decimal? Lng,
    string? OwnershipType,
    string? Affiliation,
    string? Recognition,
    string? Accreditation,
    string? Website,
    IReadOnlyList<string> SocialLinks,
    string? TeachingApproach,
    IReadOnlyList<string> Highlights,
    string? ClassesFrom,
    string? ClassesTo,
    string? Qualification,
    int? ExperienceYears,
    string? Languages,
    string? Availability,
    IReadOnlyList<string> Modes,
    bool AdmissionOpen,
    string? AdmissionNote,
    bool Published,
    decimal? MinFee,
    string? MinFeeFrequency,
    int Views,
    IReadOnlyList<EducationOptionDto> Options,
    IReadOnlyList<string> Photos,
    IReadOnlyList<EducationCategoryDto> Categories,
    IReadOnlyList<EducationCourseDto> Courses)
{
    /// <summary>The states a consultant or tutor takes students from.</summary>
    public IReadOnlyList<string> StatesServed { get; init; } = [];

    /// <summary>The countries a study-abroad or visa consultant handles.</summary>
    public IReadOnlyList<string> CountriesServed { get; init; } = [];

    public int? StudentCount { get; init; }
    public int? StaffCount { get; init; }

    public IReadOnlyList<EducationStaffDto> Staff { get; init; } = [];

    /// <summary>True when the signed-in reader has saved this provider.</summary>
    public bool Saved { get; init; }

    /// <summary>The average of the visible reviews, to one decimal; absent until there is one.</summary>
    public decimal? Rating { get; init; }
    public int ReviewCount { get; init; }
    public IReadOnlyList<EducationResultDto> Results { get; init; } = [];

    /// <summary>Placements by year, newest first. Institutes that place students only.</summary>
    public IReadOnlyList<EducationPlacementDto> Placements { get; init; } = [];
    public IReadOnlyList<EducationStoryDto> Stories { get; init; } = [];

    /// <summary>
    /// For My Training & Career owners: multi-select provider roles
    /// ("institute", "trainer", "placement", "counsellor", "resume-interview").
    /// </summary>
    public IReadOnlyList<string> TrainingRoles { get; init; } = [];
    public string? RegistrationNumber { get; init; }
    public string? Country { get; init; }
    public string? State { get; init; }
    public string? District { get; init; }
    public string? PinCode { get; init; }
    public string? ServiceLocations { get; init; }
}

/// <summary>What an owner's Education screens open with.</summary>
public record EducationMineDto(
    /// <summary>False for a Home or Services business: these screens are not for it.</summary>
    bool IsEducation,
    /// <summary>Null until the owner has chosen what kind of provider they are.</summary>
    EducationProfileDto? Profile,
    /// <summary>The education categories this business has chosen, for the course form.</summary>
    IReadOnlyList<EducationCategoryDto> Categories,
    /// <summary>What still has to be filled in before the page can be published.</summary>
    IReadOnlyList<string> Missing,
    string BusinessName,
    string? About,
    short? Since,
    string? Address,
    IReadOnlyList<string> Photos)
{
    /// <summary>Where the business stands with CorHub's one-time approval, and whether it needs one.</summary>
    public BusinessApprovalStateDto? Approval { get; init; }
}

public record SaveEducationProfileRequest
{
    public string? Kind { get; init; }
    public string? Name { get; init; }
    public string? About { get; init; }
    public short? Since { get; init; }
    public string? LogoUrl { get; init; }
    public string? CityId { get; init; }
    public string? Area { get; init; }
    public string? Address { get; init; }
    public decimal? Lat { get; init; }
    public decimal? Lng { get; init; }
    public string? OwnershipType { get; init; }
    public string? Affiliation { get; init; }
    public string? Recognition { get; init; }
    public string? Accreditation { get; init; }
    public string? Website { get; init; }
    public List<string>? SocialLinks { get; init; }
    public string? TeachingApproach { get; init; }
    public List<string>? Highlights { get; init; }
    public string? ClassesFrom { get; init; }
    public string? ClassesTo { get; init; }
    public string? Qualification { get; init; }
    public int? ExperienceYears { get; init; }
    public string? Languages { get; init; }
    public string? Availability { get; init; }
    public List<string>? Modes { get; init; }
    public bool AdmissionOpen { get; init; }
    public string? AdmissionNote { get; init; }
    public List<long>? OptionIds { get; init; }
    public List<string>? StatesServed { get; init; }
    public List<string>? CountriesServed { get; init; }
    public int? StudentCount { get; init; }
    public int? StaffCount { get; init; }
    public List<string>? TrainingRoles { get; init; }
    public string? RegistrationNumber { get; init; }
    public string? Country { get; init; }
    public string? State { get; init; }
    public string? District { get; init; }
    public string? PinCode { get; init; }
    public string? ServiceLocations { get; init; }
}

public record PublishEducationRequest(bool Publish);

public record SaveEducationCourseRequest
{
    public Guid? Id { get; init; }
    public string? CategoryId { get; init; }
    public string? Name { get; init; }
    public string? Description { get; init; }
    public string? Duration { get; init; }
    public string? Eligibility { get; init; }
    public decimal? Fee { get; init; }
    public string? FeeFrequency { get; init; }
    public decimal? RegistrationFee { get; init; }
    public decimal? AdmissionFee { get; init; }
    public int? Seats { get; init; }
    public string? Mode { get; init; }
    public string? Intake { get; init; }
    public string? ApplicationDeadline { get; init; }
    public string? DocumentsRequired { get; init; }
    public string? Board { get; init; }
    public string? ClassLevel { get; init; }
    public int? SeatsAvailable { get; init; }
    public List<string>? Topics { get; init; }
    public string? ServiceKind { get; init; }
    public string? VisaType { get; init; }
    public List<string>? Countries { get; init; }
    public string? Process { get; init; }
    public string? Timeline { get; init; }
    public int? CatalogueServiceId { get; init; }
    public int? Trainers { get; init; }
    public bool? LiveProjects { get; init; }
    public string? LiveProjectsNote { get; init; }
    public bool? PlacementSupport { get; init; }
    public List<EducationFeePlanDto>? FeePlans { get; init; }
    public List<string>? Photos { get; init; }
    public bool Active { get; init; } = true;
}

public record SaveEducationStaffRequest
{
    public Guid? Id { get; init; }
    public string? Name { get; init; }
    public string? Designation { get; init; }
    public string? Subject { get; init; }
    public string? Qualification { get; init; }
    public int? ExperienceYears { get; init; }
    public string? PhotoUrl { get; init; }
}

public record SaveEducationResultRequest
{
    public Guid? Id { get; init; }
    public int Year { get; init; }
    public string? Exam { get; init; }
    public int? Appeared { get; init; }
    public int? Passed { get; init; }
    public decimal? PassPercent { get; init; }
    public string? TopScore { get; init; }
    public string? Note { get; init; }
}

public record SaveEducationBatchRequest
{
    public Guid? Id { get; init; }
    public Guid CourseId { get; init; }
    public string? Name { get; init; }
    public string? StartDate { get; init; }
    public string? EndDate { get; init; }
    public string? Days { get; init; }
    public string? Timing { get; init; }
    public int? Capacity { get; init; }
    public int? AvailableSeats { get; init; }
    public string? Mode { get; init; }
    public string? Instructor { get; init; }
    public string? Location { get; init; }
    public bool Active { get; init; } = true;
}

public record EducationIdRequest(Guid Id);

/// <summary>One provider on a results page.</summary>
public record EducationCardDto(
    Guid BusinessId,
    string Name,
    string? LogoUrl,
    string? Colour,
    string? Initials,
    bool Verified,
    string ProviderType,
    string Kind,
    string KindName,
    string? CityName,
    string? Area,
    /// <summary>Straight-line, and only when the reader's position was sent.</summary>
    double? DistanceKm,
    decimal? MinFee,
    string? MinFeeFrequency,
    int CourseCount,
    IReadOnlyList<string> TopCourses,
    IReadOnlyList<string> Modes,
    IReadOnlyList<string> Facilities,
    string? About,
    bool AdmissionOpen)
{
    /// <summary>The average of the visible reviews, to one decimal; absent until there is one.</summary>
    public decimal? Rating { get; init; }
    public int ReviewCount { get; init; }

    /// <summary>The newest placement year and its percentage, when the provider has stated one.</summary>
    public decimal? PlacementPercent { get; init; }
    public int? PlacementYear { get; init; }
}

public record EducationSearchDto(
    int Total,
    int Page,
    int PageSize,
    IReadOnlyList<EducationCardDto> Items);

/// <summary>Everything a results page can be narrowed by. All optional.</summary>
public record EducationSearchQuery
{
    public string? City { get; init; }
    public string? Q { get; init; }
    public string? Type { get; init; }
    public string? Kind { get; init; }
    public string? Category { get; init; }
    public string? Mode { get; init; }
    public decimal? FeeMin { get; init; }
    public decimal? FeeMax { get; init; }
    /// <summary>Comma-separated ids of boards, exams and facilities; every one must be ticked.</summary>
    public string? Options { get; init; }
    public bool Verified { get; init; }
    public bool AdmissionOpen { get; init; }
    public double? Lat { get; init; }
    public double? Lng { get; init; }
    /// <summary>Only providers rated at least this, from 1 to 5.</summary>
    public decimal? MinRating { get; init; }
    /// <summary>Only providers that have stated their placements.</summary>
    public bool Placement { get; init; }
    /// <summary>"relevance" (default), "fee", "distance", "rating" or "newest".</summary>
    public string? Sort { get; init; }
    public int Page { get; init; } = 1;
}

/* ============================ education: super admin ========================== */

/// <summary>One education provider, as the Super Admin's list shows it.</summary>
public record AdminEducationProviderDto(
    Guid BusinessId,
    string Name,
    string? OwnerName,
    string? OwnerEmail,
    string? Phone,
    string ProviderType,
    string Kind,
    string KindName,
    string? CityName,
    string? Area,
    bool Published,
    bool Verified,
    /// <summary>False when the owner's trial or plan has run out, so users cannot see the page.</summary>
    bool PlanLive,
    int Courses,
    int Staff,
    int Results,
    int Documents,
    int Views,
    decimal? MinFee,
    string? MinFeeFrequency,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt)
{
    public decimal? Rating { get; init; }
    public int ReviewCount { get; init; }
}

public record AdminPublishEducationRequest(Guid BusinessId, bool Publish);

/// <summary>An entry of one of the lists, with how many providers have ticked it.</summary>
public record AdminEducationOptionDto(
    long Id,
    string Kind,
    string Name,
    string? Icon,
    int SortOrder,
    bool Active,
    int UsedBy)
{
    public long? ParentId { get; init; }
    public string? Group { get; init; }
}

public record SaveEducationOptionRequest(long? Id, string? Kind, string? Name)
{
    /// <summary>For a university: the country it is in, from the Countries list.</summary>
    public long? ParentId { get; init; }
}

public record EducationOptionActiveRequest(long Id, bool Active);

public record MoveEducationOptionRequest(long Id, bool Up);

public record EducationOptionIdRequest(long Id);

/* ====================== education: enquiries and saved ====================== */

/// <summary>An admission enquiry sent to one provider.</summary>
public record EducationEnquiryRequest
{
    public Guid BusinessId { get; init; }
    public Guid? CourseId { get; init; }
    public string? StudentName { get; init; }
    public string? ParentName { get; init; }
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? Qualification { get; init; }
    public string? Board { get; init; }
    public string? Message { get; init; }
}

/// <summary>One of a user's own enquiries, with where it stands with the provider.</summary>
public record EducationEnquiryDto(
    Guid Id,
    Guid BusinessId,
    string ProviderName,
    string? CategoryName,
    string Message,
    /// <summary>"new", "contacted", "quoted", "won" or "lost".</summary>
    string Status,
    DateTimeOffset CreatedAt);

public record EducationSaveRequest(Guid BusinessId);

public record EducationSavedDto(bool Saved);
