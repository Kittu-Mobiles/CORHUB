namespace EstateHub.Utility.Dtos;

/* ============================== education: reports ============================= */

/// <summary>One bar of a breakdown: how many are "new", "confirmed", "admitted".</summary>
public record ReportSliceDto(string Id, string Label, int Count);

/// <summary>One month of activity.</summary>
public record ReportMonthDto(
    /// <summary>yyyy-MM</summary>
    string Month,
    /// <summary>"Oct"</summary>
    string Label,
    int Enquiries,
    int Bookings,
    int Applications,
    int Admitted);

/// <summary>What one course drew: visits and demos booked for it, applications, admissions.</summary>
public record ReportCourseDto(string Name, int Bookings, int Applications, int Admitted);

/// <summary>An education provider's own numbers.</summary>
public record EducationOwnerReportDto(
    int Views,
    int Saved,
    decimal? Rating,
    int Reviews,
    int Enquiries,
    /// <summary>Enquiries that got past "new" — somebody from the provider picked them up.</summary>
    int EnquiriesAnswered,
    int Bookings,
    int BookingsCompleted,
    int Applications,
    int Admitted,
    /// <summary>Registration fees the provider has confirmed receiving.</summary>
    decimal FeesReceived,
    IReadOnlyList<ReportSliceDto> EnquiryStatus,
    IReadOnlyList<ReportSliceDto> BookingPurpose,
    IReadOnlyList<ReportSliceDto> BookingStatus,
    IReadOnlyList<ReportSliceDto> ApplicationStatus,
    IReadOnlyList<ReportMonthDto> Months,
    IReadOnlyList<ReportCourseDto> Courses);

/// <summary>Education across one type of provider: institutes, tutors or consultants.</summary>
public record ReportTypeDto(
    string Type,
    string Label,
    int Providers,
    int Published,
    int Verified,
    int Enquiries,
    int Bookings,
    int Applications,
    int Admitted);

/// <summary>Education in one city.</summary>
public record ReportCityDto(
    string City,
    int Providers,
    int Published,
    int Enquiries,
    int Bookings,
    int Applications,
    int Admitted);

/// <summary>One provider in the "most active" list.</summary>
public record ReportProviderDto(
    Guid BusinessId,
    string Name,
    string KindName,
    string? City,
    int Views,
    int Enquiries,
    int Bookings,
    int Applications,
    int Admitted,
    decimal? Rating,
    int Reviews);

/// <summary>Education on the whole platform, for the Super Admin.</summary>
public record EducationAdminReportDto(
    int Providers,
    int Published,
    int Verified,
    int Enquiries,
    int Bookings,
    int Applications,
    int Admitted,
    decimal FeesReceived,
    int Reviews,
    IReadOnlyList<ReportTypeDto> ByType,
    IReadOnlyList<ReportCityDto> ByCity,
    IReadOnlyList<ReportMonthDto> Months,
    IReadOnlyList<ReportProviderDto> TopProviders);
