using EstateHub.Utility.Enums;

namespace EstateHub.Utility.Dtos;

/* ================================== auth ================================= */

public record LoginRequest(string Email, string Password);

public record RegisterRequest(
    string Name,
    string Email,
    string? Phone,
    string Password,
    /// <summary>"user" or "owner". Super admin is seeded, never signed up for.</summary>
    string Role)
{
    /// <summary>
    /// For an owner: the one type their business works in — "home",
    /// "education" or "services".
    /// </summary>
    public string? GroupId { get; init; }

    /// <summary>
    /// For an Education owner: which of the three Education categories —
    /// "schools", "training" or "abroad". Required when GroupId is education.
    /// </summary>
    public string? EduTrack { get; init; }

    /// <summary>
    /// For Schools, Colleges & Tuitions owners: "school", "college",
    /// "tuition-centre" or "individual-tutor".
    /// </summary>
    public string? EduSubType { get; init; }

    /// <summary>For an owner: the services they offer, as catalogue category ids. Up to four.</summary>
    public List<string>? Categories { get; init; }
}

public record ForgotPasswordRequest(string Email);

/// <summary>
/// No mail server in the prototype, so the code comes back here and the UI
/// shows it. A real deployment emails it and returns only <c>Sent</c>.
/// </summary>
public record ForgotPasswordResponse(bool Sent, int ExpiresInMinutes, string? DevCode);

public record ResetPasswordRequest(string Email, string Code, string Password);

public record AuthResponse(
    string Token,
    DateTimeOffset ExpiresAt,
    AccountDto Account);

public record AccountDto(
    Guid Id,
    string Email,
    string Name,
    string Role,
    string? Phone,
    string? Initials,
    string? Colour,
    Guid? BusinessId,
    /// <summary>The profile photo, root-relative. Null shows initials.</summary>
    string? PhotoUrl = null);

/// <summary>What a person may change about themselves on the profile page.</summary>
public record UpdateProfileRequest(string Name, string? Phone);

/* ================================ catalogue ============================== */

public record CityDto(string Id, string Name, string State, string? Landmark);

public record GroupDto(
    string Id,
    string Name,
    string? Blurb,
    string? Icon,
    string? Accent,
    string? Tint,
    string? Line);

public record CategoryDto(
    string Id,
    string GroupId,
    string Section,
    string Name,
    string? Tagline,
    string? Icon,
    bool Featured,
    string? TileLabel,
    string? Route,
    IReadOnlyList<ServiceDto> Services);

public record ServiceDto(long Id, string Name);

/* ================================ business =============================== */

public record BusinessDto(
    Guid Id,
    Guid OwnerId,
    string TradeName,
    string? Tagline,
    string? About,
    short? Since,
    string? Phone,
    string? Email,
    string? Whatsapp,
    string? Address,
    string? Colour,
    string? Initials,
    bool Verified,
    IReadOnlyList<string> Cities,
    IReadOnlyList<string> Localities,
    IReadOnlyList<HoursDto> Hours,
    IReadOnlyList<OfferedCategoryDto> Categories,
    IReadOnlyList<BusinessPhotoDto> Photos,
    IReadOnlyList<DocumentDto> Documents,
    int Completeness)
{
    /// <summary>
    /// The same areas as <see cref="Localities"/>, each with the city it is
    /// in. <c>Localities</c> stays as the plain list of names for the screens
    /// that only print them.
    /// </summary>
    public IReadOnlyList<AreaDto> Areas { get; init; } = [];
}

/// <summary>
/// One area a business covers, and the city it is in. The city is null only
/// on areas saved before they were kept per city.
/// </summary>
public record AreaDto(string? CityId, string Name);

/// <summary>A work photo, with the id needed to remove it again.</summary>
public record BusinessPhotoDto(long Id, string Url);

public record HoursDto(string Day, string? Opens, string? Closes, bool Closed);

public record OfferedCategoryDto(
    string CategoryId,
    string CategoryName,
    decimal? PriceFrom,
    string? PriceUnit,
    IReadOnlyList<string> Services);

public record DocumentDto(long Id, string Name, string? Kind, long? ByteSize, string Url);

public record SaveBusinessRequest(
    string TradeName,
    string? Tagline,
    string? About,
    short? Since,
    string? Phone,
    string? Email,
    string? Whatsapp,
    string? Address,
    string? Colour,
    List<string> Cities,
    List<string> Localities,
    List<HoursDto> Hours)
{
    /// <summary>
    /// The areas, each under its city. When sent, this is what is saved and
    /// <see cref="Localities"/> is ignored.
    /// </summary>
    public List<AreaDto>? Areas { get; init; }
}

public record SaveCategoriesRequest(List<OfferedCategoryInput> Categories);

public record OfferedCategoryInput(
    string CategoryId,
    decimal? PriceFrom,
    string? PriceUnit,
    List<string> Services);

/* ============================= service listing =========================== */

public record ServiceListingDto(
    Guid Id,
    Guid BusinessId,
    string OwnerName,
    string OwnerPhone,
    string GroupId,
    string CategoryId,
    string CategoryName,
    string Service,
    string Title,
    string Description,
    decimal? Price,
    string? PriceUnit,
    string Pricing,
    string PriceLabel,
    string CityId,
    string City,
    IReadOnlyList<string> Localities,
    /// <summary>The pin the owner dropped on the map. Null on older listings.</summary>
    decimal? Lat,
    decimal? Lng,
    IReadOnlyList<string> Highlights,
    IReadOnlyList<string> Images,
    string Status,
    /// <summary>"live" or "removed".</summary>
    string State,
    /// <summary>When a Super Admin last decided on it. Null while pending.</summary>
    DateTimeOffset? ReviewedAt,
    /// <summary>Why it was turned down. Null unless the status is "rejected".</summary>
    string? RejectionReason,
    DateTimeOffset CreatedAt)
{
    /// <summary>What the owner asks for up front when this is booked. Null is no advance.</summary>
    public decimal? AdvanceAmount { get; init; }
}

public record CreateServiceListingRequest(
    string CategoryId,
    long ServiceId,
    string Title,
    string Description,
    decimal? Price,
    string? PriceUnit,
    string Pricing,
    string CityId,
    List<string> Localities,
    decimal? Lat,
    decimal? Lng,
    List<string> Highlights,
    List<string> Images)
{
    /// <summary>The advance to ask for when this is booked, in rupees. Null or zero is none.</summary>
    public decimal? AdvanceAmount { get; init; }
}

/* ================================ property =============================== */

public record PropertyDto(
    Guid Id,
    Guid BusinessId,
    string OwnerName,
    string OwnerPhone,
    string Title,
    string Category,
    string Listing,
    decimal Price,
    string PriceLabel,
    string? Locality,
    string City,
    /// <summary>The pin the owner dropped on the map. Null on older listings.</summary>
    decimal? Lat,
    decimal? Lng,
    decimal? Area,
    string? AreaUnit,
    short? Beds,
    short? Baths,
    string? Furnishing,
    string? Facing,
    string? Approval,
    short? Seats,
    string? Description,
    IReadOnlyList<string> Amenities,
    IReadOnlyList<string> Images,
    IReadOnlyList<DocumentDto> Documents,
    string Status,
    /// <summary>"live", "sold", "rented" or "removed".</summary>
    string State,
    decimal? ClosedAmount,
    DateTimeOffset? StateChangedAt,
    /// <summary>When a Super Admin last decided on it. Null while pending.</summary>
    DateTimeOffset? ReviewedAt,
    /// <summary>Why it was turned down. Null unless the status is "rejected".</summary>
    string? RejectionReason,
    DateTimeOffset CreatedAt,
    /// <summary>The city's id, so the edit screen can send it back unchanged.</summary>
    string? CityId = null);

public record CreatePropertyRequest(
    string Title,
    string Category,
    string Listing,
    decimal Price,
    string? Locality,
    string CityId,
    decimal? Lat,
    decimal? Lng,
    decimal? Area,
    string? AreaUnit,
    short? Beds,
    short? Baths,
    string? Furnishing,
    string? Facing,
    string? Approval,
    short? Seats,
    string? Description,
    List<string> Amenities,
    List<string> Images,
    /// <summary>
    /// The owner's paperwork — title deed, tax receipt, approval letter. Only
    /// the owner and an administrator ever see these, and the upload screen
    /// insists on at least one, so they have to travel with the property.
    /// </summary>
    List<SaveDocumentInput>? Documents);

/* ================================ enquiries ============================== */

public record PostLeadRequest(
    string CustomerName,
    string CustomerPhone,
    string? CustomerEmail,
    string CityId,
    string? Locality,
    string Origin,
    string? GroupId,
    string? CategoryId,
    long? ServiceId,
    Guid? ListingId,
    Guid? PropertyId,
    string Requirement,
    string? BudgetNote,
    string Urgency);

/// <summary>How many businesses the requirement actually reached.</summary>
public record PostLeadResponse(Guid LeadId, int SentTo);

/// <summary>
/// What the enquiries notification shows: how many the owner has not opened
/// yet, and how many there are altogether.
/// </summary>
public record LeadCountsDto(int Unseen, int Total);

public record LeadDto(
    Guid Id,
    Guid LeadId,
    string CustomerName,
    string CustomerPhone,
    string? CustomerEmail,
    string City,
    string? Locality,
    string Origin,
    string? CategoryId,
    string? CategoryName,
    string? Service,
    Guid? PropertyId,
    Guid? ListingId,
    string Requirement,
    string? BudgetNote,
    string Urgency,
    string Status,
    bool Seen,
    DateTimeOffset CreatedAt,
    IReadOnlyList<LeadNoteDto> Notes);

public record LeadNoteDto(long Id, string Body, DateTimeOffset CreatedAt);

public record SetLeadStatusRequest(string Status);

public record AddLeadNoteRequest(string Body);

/* =============================== moderation ============================== */

public record ModerationRequest(string Status, string? Reason);

/* ================================ analytics ============================== */

public record SliceDto(string Label, int Value, string? Colour);

public record PointDto(string Label, int Value);

/// <summary>One month of a group report: what was listed, asked for and booked.</summary>
public record GroupReportMonthDto(string Label, int Listings, int Enquiries, int Bookings);

/// <summary>One owner in a group report.</summary>
public record GroupReportOwnerDto(
    Guid BusinessId, string Name, bool Verified, int Listings, int Enquiries, int Won);

/// <summary>
/// The Super Admin's report for one type of business (Home or Services):
/// owners, listings, enquiries, bookings and this year's owner payments.
/// Properties, rooms and beds are counted for Home only.
/// </summary>
public record GroupReportDto(
    string Group,
    string Name,
    int Owners,
    int VerifiedOwners,
    int Listings,
    int LiveListings,
    int Properties,
    int LiveProperties,
    int Rooms,
    int LiveRooms,
    int Beds,
    int BedsFree,
    int Enquiries,
    int Won,
    int Bookings,
    int BookingsDone,
    int RoomBookings,
    decimal PaidThisYear,
    int PaymentsThisYear,
    IReadOnlyList<SliceDto> ByCategory,
    IReadOnlyList<SliceDto> EnquiriesByCategory,
    IReadOnlyList<SliceDto> TopCities,
    IReadOnlyList<GroupReportMonthDto> Months,
    IReadOnlyList<GroupReportOwnerDto> TopOwners);

public record DashboardDto(
    int PropertyCount,
    int LivePropertyCount,
    int ListingCount,
    int LiveListingCount,
    /// <summary>Rooms let by the bed, across the platform.</summary>
    int RoomCount,
    int LiveRoomCount,
    int BedCount,
    int BedsFree,
    int LeadCount,
    int WonCount,
    int BusinessCount,
    int PendingTotal,
    int ApprovalRate,
    int ResponseRate,
    IReadOnlyList<SliceDto> SubmissionStatus,
    IReadOnlyList<SliceDto> PropertyMix,
    /// <summary>Beds split free, held and taken.</summary>
    IReadOnlyList<SliceDto> BedMix,
    IReadOnlyList<SliceDto> ListingsByGroup,
    IReadOnlyList<SliceDto> LeadPipeline,
    IReadOnlyList<SliceDto> TopCategories,
    IReadOnlyList<SliceDto> TopCities,
    IReadOnlyList<PointDto> LeadsPerDay,
    IReadOnlyList<PointDto> SubmissionsPerDay,
    IReadOnlyList<CoverageDto> Coverage);

public record CoverageDto(string GroupId, string Name, int Covered, int Total, int Pct, string? Colour);

/// <summary>
/// One business and everything it has done, for the Super Admin's owner
/// directory: the profile, its whole book at any status, and its enquiries.
///
/// One call rather than five, because the screen shows all of it behind tabs
/// and switching tabs should not go back to the server.
/// </summary>
public record OwnerDetailDto(
    BusinessDto? Profile,
    IReadOnlyList<PropertyDto> Properties,
    IReadOnlyList<ServiceListingDto> Listings,
    IReadOnlyList<LeadDto> Leads,
    IReadOnlyList<RoomListingDto> Rooms);

public record BusinessSummaryDto(
    Guid Id,
    Guid OwnerId,
    string Name,
    string TradeName,
    string? Phone,
    bool Verified,
    int Properties,
    int Listings,
    /// <summary>Rooms let by the bed, at every status.</summary>
    int Rooms,
    int Leads,
    int Won,
    int Categories,
    int Completeness)
{
    /// <summary>"home", "education" or "services". Null until the owner has chosen.</summary>
    public string? Type { get; init; }

    /// <summary>For an Education business: "schools", "training" or "abroad"; null if not chosen.</summary>
    public string? EduTrack { get; init; }

    /// <summary>The services the owner chose, by name.</summary>
    public IReadOnlyList<string> Offers { get; init; } = [];
}

/* ========================= admin actions (POST only) ====================== */

/*
 * The deployment target rejects PUT, DELETE and PATCH, so every state change
 * is a POST and the target's id travels in the body rather than the verb.
 */

public record SetVerifiedRequest(Guid BusinessId, bool Verified);

public record ModerateRequest(Guid Id, string Status, string? Reason);

public record SetLeadStatusByIdRequest(Guid RecipientId, string Status);

public record RemoveServiceListingRequest(Guid ListingId);

/* ---------------------------- account removal ---------------------------- */

/// <summary>What deleting an account would take with it.</summary>
public record RemovalImpactDto(
    Guid AccountId,
    string Name,
    string Email,
    string Role,
    bool Business,
    int Properties,
    int Listings,
    int Leads,
    /// <summary>Null when the account can be removed.</summary>
    string? Blocker);

public record RemoveAccountRequest(Guid AccountId);

public record RemoveAccountResponse(bool Ok, RemovalImpactDto Removed);

/* --------------------------- one customer's file -------------------------- */

/// <summary>
/// What a customer account has actually done on the platform, for the Super
/// Admin's account screen. An owner's side of the same question is answered by
/// <see cref="OwnerDetailDto"/>, which is keyed by business rather than account.
/// </summary>
public record CustomerActivityDto(
    Guid AccountId,
    string Name,
    string Email,
    string? Phone,
    string Role,
    DateTimeOffset JoinedAt,
    IReadOnlyList<CustomerEnquiryDto> Enquiries,
    IReadOnlyList<CustomerConversationDto> Conversations);

/// <summary>
/// One requirement this customer posted. <c>Kind</c> is what they were after —
/// a service, or a property to buy or rent — worked out from the enquiry's
/// origin rather than stored, because a lead is the same row either way.
/// </summary>
public record CustomerEnquiryDto(
    Guid Id,
    string Kind,
    string Subject,
    string? CategoryName,
    string SentTo,
    int Businesses,
    string CityId,
    string? Locality,
    string Requirement,
    string? BudgetNote,
    string Urgency,
    string Status,
    DateTimeOffset CreatedAt);

/// <summary>One conversation this customer has open with a business.</summary>
public record CustomerConversationDto(
    Guid Id,
    string About,
    string BusinessName,
    int Messages,
    int UnreadForCustomer,
    DateTimeOffset LastMessageAt);

/* ---------------------------- platform control --------------------------- */

public record ServiceGroupStateDto(
    string GroupId,
    string Name,
    bool Enabled,
    int Categories,
    int Services,
    int LiveListings,
    int Businesses,
    int Enquiries);

public record SetGroupEnabledRequest(string GroupId, bool Enabled);

/// <summary>What the Super Admin has stopped inside running groups, one by one.</summary>
public record CatalogueSwitchesDto(
    IReadOnlyList<string> Categories,
    IReadOnlyList<StoppedServiceDto> Services)
{
    /// <summary>Education categories stopped as a whole: "schools", "training", "abroad". Their catalogue categories are in Categories too.</summary>
    public IReadOnlyList<string> EduTracks { get; init; } = [];
}

/// <summary>Stops or starts one of the three Education categories as a whole.</summary>
public record SetEduTrackEnabledRequest(string Track, bool Enabled);

public record StoppedServiceDto(string CategoryId, long ServiceId, string Name);

/// <summary>One category of a group on the Service control screen, with its services.</summary>
public record CategoryControlDto(
    string Id,
    string Name,
    string Section,
    string? Icon,
    bool Enabled,
    int LiveListings,
    int Businesses,
    int Enquiries,
    IReadOnlyList<ServiceControlDto> Services);

public record ServiceControlDto(long Id, string Name, bool Enabled, int LiveListings);

/// <summary>Stops or starts one category, or — with ServiceId — one service inside it.</summary>
public record SetCatalogueEnabledRequest(string? CategoryId, long? ServiceId, bool Enabled);

public record StartGroupItemsRequest(string GroupId);

/* ============================ listing lifecycle =========================== */

/*
 * A listing has two independent axes: moderation (pending/approved/rejected)
 * and state (live/sold/rented/removed). These carry the second one.
 */

public record SetListingStateRequest(
    Guid Id,
    /// <summary>"live", "sold", "rented" or "removed".</summary>
    string State,
    /// <summary>What it actually went for. Optional; sale and rental only.</summary>
    decimal? ClosedAmount);

/// <summary>Counts for the tabs on My properties / My services.</summary>
public record StateCountsDto(int Live, int Sold, int Rented, int Removed, int Total);

/* =============================== moderation ============================== */

/// <summary>
/// How one owner's submissions of a single kind are split across the three
/// moderation outcomes. Total is the sum, so a screen can show "3 of 7" with
/// nothing to add up client-side.
/// </summary>
public record ModerationCountsDto(int Pending, int Approved, int Rejected, int Total);

/// <summary>
/// Everything the owner's "where do I stand" strip needs, in one call: the
/// same three numbers for each kind of thing they can submit.
/// </summary>
public record OwnerModerationDto(
    ModerationCountsDto Properties,
    ModerationCountsDto Services,
    ModerationCountsDto Rooms);

/* ================================ expenses =============================== */

public record ExpenseDto(
    Guid Id,
    string Category,
    string? Note,
    decimal Amount,
    DateOnly SpentOn,
    DateTimeOffset CreatedAt);

public record CreateExpenseRequest(string Category, string? Note, decimal Amount, DateOnly SpentOn);

public record RemoveExpenseRequest(Guid ExpenseId);

/* ============================= owner dashboard ============================ */

/// <summary>One month on the money chart.</summary>
public record MoneyPointDto(
    string Label,
    decimal Sales,
    decimal Rental,
    /// <summary>Rent actually collected on bed bills that month.</summary>
    decimal RoomRent,
    decimal Expenditure);

public record OwnerDashboardDto(
    /// <summary>Total of everything sold.</summary>
    decimal SalesTotal,
    /// <summary>Monthly rent across everything currently rented out.</summary>
    decimal RentalMonthly,
    decimal ExpenditureTotal,
    /// <summary>Sales plus rent, less expenditure.</summary>
    decimal NetTotal,
    int PropertiesLive,
    int PropertiesSold,
    int PropertiesRented,
    int ListingsLive,
    /// <summary>Rooms this business is letting by the bed, still on the market.</summary>
    int RoomsLive,
    int BedsTotal,
    int BedsFree,
    /// <summary>What the beds currently taken bring in each month.</summary>
    decimal RoomRentMonthly,
    /// <summary>Rent actually received on bed bills, all time.</summary>
    decimal RoomRentCollected,
    /// <summary>Still owed on bed bills that are not settled.</summary>
    decimal RoomRentOutstanding,
    int LeadsTotal,
    int LeadsWon,
    int ResponseRate,
    IReadOnlyList<MoneyPointDto> Months,
    IReadOnlyList<SliceDto> ExpenseByCategory,
    IReadOnlyList<SliceDto> PropertyStateMix,
    /// <summary>Beds split free, held and taken.</summary>
    IReadOnlyList<SliceDto> BedMix,
    IReadOnlyList<SliceDto> LeadPipeline);

/* ================================= billing =============================== */

public record InvoiceLineDto(
    long Id,
    string Description,
    decimal Quantity,
    string? Unit,
    decimal Rate,
    /// <summary>Quantity × rate, so the client never has to multiply.</summary>
    decimal Amount);

public record PaymentDto(
    Guid Id,
    decimal Amount,
    /// <summary>"upi", "cash", "banktransfer", "card" or "cheque".</summary>
    string Method,
    string? Reference,
    DateOnly ReceivedOn,
    DateTimeOffset CreatedAt);

public record InvoiceDto(
    Guid Id,
    string Number,
    string CustomerName,
    string CustomerPhone,
    string? CustomerEmail,
    string? CustomerAddress,
    Guid? LeadRecipientId,
    Guid? PropertyId,
    Guid? RoomId,
    long? BedId,
    /// <summary>"Bed 2 · Three-bed room, first floor", for a bed's rent bill.</summary>
    string? RoomLabel,
    string? Note,
    DateOnly IssuedOn,
    DateOnly? DueOn,
    decimal TaxPercent,
    decimal Discount,
    /// <summary>"draft", "open", "partlypaid", "paid" or "cancelled".</summary>
    string Status,
    /// <summary>Sum of the lines, before discount and tax.</summary>
    decimal Subtotal,
    decimal TaxAmount,
    /// <summary>What the customer owes in all: subtotal − discount + tax.</summary>
    decimal Total,
    /// <summary>Sum of every payment received.</summary>
    decimal Paid,
    /// <summary>Total − paid. Never stored, always derived.</summary>
    decimal Balance,
    IReadOnlyList<InvoiceLineDto> Lines,
    IReadOnlyList<PaymentDto> Payments,
    /// <summary>The business's own details, for the printed invoice header.</summary>
    string BusinessName,
    string? BusinessPhone,
    DateTimeOffset CreatedAt);

public record CreateInvoiceLineRequest(string Description, decimal Quantity, string? Unit, decimal Rate);

public record CreateInvoiceRequest(
    string CustomerName,
    string CustomerPhone,
    string? CustomerEmail,
    string? CustomerAddress,
    Guid? LeadRecipientId,
    Guid? PropertyId,
    /// <summary>Set when the bill is a bed's rent.</summary>
    Guid? RoomId,
    long? BedId,
    string? Note,
    DateOnly? IssuedOn,
    DateOnly? DueOn,
    decimal TaxPercent,
    decimal Discount,
    /// <summary>True to keep it as a draft the customer has not seen yet.</summary>
    bool Draft,
    List<CreateInvoiceLineRequest> Lines);

/// <summary>Replaces a bill's details and lines wholesale — POST, never PUT.</summary>
public record UpdateInvoiceRequest(
    Guid InvoiceId,
    string CustomerName,
    string CustomerPhone,
    string? CustomerEmail,
    string? CustomerAddress,
    string? Note,
    DateOnly? DueOn,
    decimal TaxPercent,
    decimal Discount,
    List<CreateInvoiceLineRequest> Lines);

public record RecordPaymentRequest(
    Guid InvoiceId,
    decimal Amount,
    /// <summary>"upi", "cash", "banktransfer", "card" or "cheque".</summary>
    string Method,
    string? Reference,
    DateOnly? ReceivedOn);

public record RemovePaymentRequest(Guid PaymentId);

public record InvoiceIdRequest(Guid InvoiceId);

/// <summary>Headline numbers for the billing screen.</summary>
public record BillingSummaryDto(
    int Count,
    decimal Billed,
    decimal Collected,
    decimal Outstanding,
    int OpenCount,
    int PaidCount,
    int OverdueCount,
    IReadOnlyList<SliceDto> ByMethod);

/* =================================== media =============================== */

public record MediaDto(
    Guid Id,
    string Kind,
    string OriginalName,
    string ContentType,
    long ByteSize,
    /// <summary>What the browser asks for: /uploads/listing/2026/09/{id}.jpg</summary>
    string Url,
    DateTimeOffset CreatedAt);

public record RemoveMediaRequest(Guid MediaId);

/* ============================= service listings =========================== */

/// <summary>Replaces a listing's details and its photographs. POST, never PUT.</summary>
public record UpdateServiceListingRequest(
    Guid ListingId,
    string CategoryId,
    long ServiceId,
    string Title,
    string Description,
    decimal? Price,
    string? PriceUnit,
    string Pricing,
    string CityId,
    List<string> Localities,
    decimal? Lat,
    decimal? Lng,
    List<string> Highlights,
    List<string> Images)
{
    /// <summary>The advance to ask for when this is booked, in rupees. Null or zero is none.</summary>
    public decimal? AdvanceAmount { get; init; }
}

/// <summary>How many live listings a category has, for the browse screens.</summary>
public record CategoryCountDto(string CategoryId, string Name, string? Icon, int Listings, int Businesses);

/// <summary>Replaces a property's details and photographs. POST, never PUT.</summary>
public record UpdatePropertyRequest(
    Guid PropertyId,
    string Title,
    string Category,
    string Listing,
    decimal Price,
    string? Locality,
    string CityId,
    decimal? Lat,
    decimal? Lng,
    decimal? Area,
    string? AreaUnit,
    short? Beds,
    short? Baths,
    string? Furnishing,
    string? Facing,
    string? Approval,
    short? Seats,
    string? Description,
    List<string> Amenities,
    List<string> Images,
    /// <summary>
    /// Null leaves the paperwork alone; a list replaces it. An edit that does
    /// not mention documents should not silently drop the title deed.
    /// </summary>
    List<SaveDocumentInput>? Documents);

public record RemovePropertyRequest(Guid PropertyId);

/* ================================= messages ============================== */

public record MessageDto(
    long Id,
    /// <summary>True when the owner wrote it, false when the customer did.</summary>
    bool FromOwner,
    string Body,
    bool IsRead,
    DateTimeOffset CreatedAt);

/// <summary>One conversation about one listing.</summary>
public record MessageThreadDto(
    Guid Id,
    Guid BusinessId,
    string BusinessName,
    /// <summary>"property", "service", "room" or "general".</summary>
    string About,
    Guid? PropertyId,
    Guid? ListingId,
    Guid? RoomId,
    /// <summary>The listing's title, so the inbox reads without a second call.</summary>
    string? Subject,
    string CustomerName,
    string CustomerPhone,
    string? CustomerEmail,
    /// <summary>How many messages the owner has not read yet.</summary>
    int UnreadForOwner,
    /// <summary>How many replies the customer has not read yet.</summary>
    int UnreadForCustomer,
    /// <summary>The business's number, for the WhatsApp button on the card.</summary>
    string? BusinessPhone,
    /// <summary>The most recent message, for the inbox row.</summary>
    string? LastBody,
    bool LastFromOwner,
    DateTimeOffset LastAt,
    DateTimeOffset CreatedAt,
    IReadOnlyList<MessageDto> Messages);

/// <summary>
/// What a user sends from a listing. Anyone may send — the whole point is a
/// customer who could not get through on the phone.
/// </summary>
public record SendMessageRequest(
    Guid? PropertyId,
    Guid? ListingId,
    /// <summary>Set when the message is about a bed in a shared room.</summary>
    Guid? RoomId,
    /// <summary>Only needed when nothing else is named.</summary>
    Guid? BusinessId,
    string CustomerName,
    string CustomerPhone,
    string? CustomerEmail,
    string Body);

public record ReplyMessageRequest(Guid ThreadId, string Body);

public record ThreadIdRequest(Guid ThreadId);

/// <summary>The bell in the owner's header.</summary>
public record UnreadCountDto(int Threads, int Messages);

/* ============================ business profile =========================== */

public record SaveDocumentInput(string Name, string? Kind, long? ByteSize, string Url);

public record AddBusinessPhotosRequest(List<string> Urls);

public record RemoveBusinessPhotoRequest(long PhotoId);

public record AddBusinessDocumentsRequest(List<SaveDocumentInput> Documents);

public record RemoveBusinessDocumentRequest(long DocumentId);

/// <summary>What a signed-in customer replies with, from their own inbox.</summary>
public record CustomerReplyRequest(Guid ThreadId, string Body);

/* ================================ locations ============================== */

public record CountryDto(
    string Id,
    string Name,
    string? Code,
    string? Currency,
    bool Active,
    int SortOrder,
    /// <summary>How many states sit under it, and how many are running.</summary>
    int States,
    int ActiveStates,
    int Cities,
    int ActiveCities)
{
    /// <summary>How many units of <see cref="ChargeCurrency"/> one rupee buys. Null: no rate yet.</summary>
    public decimal? Rate { get; init; }
    public DateTimeOffset? RateUpdatedAt { get; init; }
    /// <summary>The currency buyers there are charged in: the country's own, or USD when Razorpay cannot take it.</summary>
    public string? ChargeCurrency { get; init; }
    public bool CurrencySupported { get; init; } = true;
}

public record StateDto(
    string Id,
    string CountryId,
    string CountryName,
    string Name,
    bool Active,
    int SortOrder,
    int Cities,
    int ActiveCities);

/// <summary>
/// A city as the Super Admin sees it: where it sits, whether it is switched
/// on, and how much is actually being offered there.
/// </summary>
public record CityRowDto(
    string Id,
    string Name,
    string? StateId,
    string StateName,
    string? CountryId,
    string? CountryName,
    string? Landmark,
    bool Active,
    int SortOrder,
    /// <summary>False when the country or state above it is switched off.</summary>
    bool Reachable,
    int Businesses,
    int ServiceListings,
    int Properties)
{
    /// <summary>The city's photo, root-relative, uploaded by the Super Admin. Null shows the drawn skyline.</summary>
    public string? PhotoUrl { get; init; }
}

public record SaveCountryRequest(string Id, string Name, string? Code, string? Currency, int SortOrder)
{
    /// <summary>A rate typed by the Super Admin. Left empty, today's rate is fetched.</summary>
    public decimal? Rate { get; init; }
}

/// <summary>Fetches today's exchange rate for one country.</summary>
public record CountryRateRequest(string Id);

public record SaveStateRequest(string Id, string CountryId, string Name, int SortOrder);

public record SaveCityRequest(string Id, string Name, string StateId, string? Landmark, int SortOrder);

/// <summary>Sets a city's photo (a /uploads/... address from /api/media/upload), or removes it when PhotoUrl is empty.</summary>
public record SetCityPhotoRequest(string CityId, string? PhotoUrl);

/// <summary>Deletes a city that nothing uses yet.</summary>
public record DeleteCityRequest(string CityId);

/// <summary>Switches one level on or off. `level` is country, state or city.</summary>
public record SetLocationActiveRequest(string Level, string Id, bool Active);

/* ============================== room sharing ============================= */

public record BedDto(
    long Id,
    string Label,
    /// <summary>"available", "reserved" or "occupied".</summary>
    string Status,
    string? OccupantName,
    string? OccupantPhone,
    DateOnly? AvailableFrom,
    /// <summary>What this particular bed costs, once the room's rate is applied.</summary>
    decimal Rent,
    int SortOrder);

public record RoomListingDto(
    Guid Id,
    Guid BusinessId,
    string OwnerName,
    string? OwnerPhone,
    string Title,
    string? PropertyName,
    /// <summary>"pg", "hostel", "sharedflat" or "privateroom".</summary>
    string RoomType,
    /// <summary>"anyone", "men" or "women".</summary>
    string Gender,
    string CityId,
    string City,
    string? Locality,
    string? Address,
    /// <summary>The pin the owner dropped on the map. Null on older rooms.</summary>
    decimal? Lat,
    decimal? Lng,
    decimal RentPerBed,
    string RentLabel,
    decimal? Deposit,
    short? NoticeDays,
    bool MealsIncluded,
    string? Description,
    string? Rules,
    string Status,
    string State,
    /// <summary>The headline: how many beds, and how many are going.</summary>
    int TotalBeds,
    int AvailableBeds,
    int ReservedBeds,
    int OccupiedBeds,
    IReadOnlyList<BedDto> Beds,
    IReadOnlyList<string> Amenities,
    IReadOnlyList<string> Images,
    /// <summary>When a Super Admin last decided on it. Null while pending.</summary>
    DateTimeOffset? ReviewedAt,
    /// <summary>Why it was turned down. Null unless the status is "rejected".</summary>
    string? RejectionReason,
    DateTimeOffset CreatedAt);

public record CreateRoomRequest(
    string Title,
    string? PropertyName,
    string RoomType,
    string Gender,
    string CityId,
    string? Locality,
    string? Address,
    decimal? Lat,
    decimal? Lng,
    decimal RentPerBed,
    decimal? Deposit,
    short? NoticeDays,
    bool MealsIncluded,
    string? Description,
    string? Rules,
    /// <summary>How many beds the room has. Each is created as available.</summary>
    int Beds,
    List<string> Amenities,
    List<string> Images);

public record UpdateRoomRequest(
    Guid RoomId,
    string Title,
    string? PropertyName,
    string RoomType,
    string Gender,
    string CityId,
    string? Locality,
    string? Address,
    decimal? Lat,
    decimal? Lng,
    decimal RentPerBed,
    decimal? Deposit,
    short? NoticeDays,
    bool MealsIncluded,
    string? Description,
    string? Rules,
    List<string> Amenities,
    List<string> Images);

/// <summary>Marks one bed free, held or taken.</summary>
public record SetBedStatusRequest(
    long BedId,
    string Status,
    string? OccupantName,
    /// <summary>Where the rent bill goes. Only meaningful on a taken bed.</summary>
    string? OccupantPhone,
    DateOnly? AvailableFrom,
    decimal? Rent);

public record AddBedsRequest(Guid RoomId, int Count);

public record RemoveBedRequest(long BedId);

public record RoomIdRequest(Guid RoomId);

/// <summary>What the browse screen counts.</summary>
public record RoomCountsDto(int Rooms, int Beds, int Available, int Buildings);

/* ============================ contact requests =========================== */

/// <summary>
/// One request as either side sees it. The owner reads it to decide; the user
/// reads it to find out what was decided.
/// </summary>
public record ContactRequestDto(
    Guid Id,
    Guid BusinessId,
    string BusinessName,
    Guid RequesterId,
    string RequesterName,
    /// <summary>Shown to the owner so they know who is asking. Never to the user.</summary>
    string? RequesterPhone,
    string? RequesterEmail,
    /// <summary>"phone" or "whatsapp".</summary>
    string Channel,
    /// <summary>"pending", "accepted" or "rejected".</summary>
    string Status,
    string? Message,
    string? Subject,
    string? RejectionReason,
    DateTimeOffset? DecidedAt,
    bool SeenByOwner,
    bool SeenByRequester,
    DateTimeOffset CreatedAt);

/// <summary>
/// What the user side needs to draw a listing's contact panel without asking
/// a second time: whether each channel is open, and if not, where the request
/// stands.
/// </summary>
public record ContactAccessDto(
    Guid BusinessId,
    /// <summary>The number, only when the phone channel has been accepted.</summary>
    string? Phone,
    /// <summary>The WhatsApp number, only when that channel has been accepted.</summary>
    string? Whatsapp,
    /// <summary>"none", "pending", "accepted" or "rejected".</summary>
    string PhoneStatus,
    string WhatsappStatus,
    string? PhoneRejectionReason,
    string? WhatsappRejectionReason);

public record RequestContactRequest(
    Guid BusinessId,
    /// <summary>"phone" or "whatsapp".</summary>
    string Channel,
    string? Message,
    /// <summary>What the user was looking at, so the owner knows what prompted it.</summary>
    string? Subject);

public record DecideContactRequest(
    Guid RequestId,
    bool Accept,
    /// <summary>Required on a refusal. The user is shown it.</summary>
    string? Reason);

public record ContactRequestIdRequest(Guid RequestId);

/// <summary>Badge figures. Owners count what is waiting, users count answers.</summary>
public record ContactRequestCountsDto(int Pending, int Unseen, int Total);

/* =========================== subscription plans ========================== */

/// <summary>One plan as the pricing table and the admin screen read it.</summary>
public record SubscriptionPlanDto(
    Guid Id,
    /// <summary>"owner" or "user".</summary>
    string Audience,
    string Name,
    string Code,
    string? Tagline,
    decimal Price,
    /// <summary>"free", "monthly", "quarterly", "yearly" or "onetime".</summary>
    string Period,
    /// <summary>"₹499 a month" — worked out once, here, rather than in three screens.</summary>
    string PriceLabel,
    decimal? WasPrice,
    bool Highlighted,
    bool Active,
    int SortOrder,
    /// <summary>How many of the four types an owner on this plan may hold.</summary>
    int MaxServiceTypes,
    /// <summary>Null is unlimited, on each of these.</summary>
    int? MaxServiceListings,
    int? MaxProperties,
    int? MaxRooms,
    IReadOnlyList<string> Features,
    DateTimeOffset CreatedAt)
{
    /// <summary>
    /// The type of business an owner plan is for: "home", "education" or
    /// "services". Null is every owner.
    /// </summary>
    public string? Type { get; init; }

    /// <summary>The currency Price, WasPrice and PriceLabel are in.</summary>
    public string Currency { get; init; } = "INR";

    /// <summary>The rupee price, when this copy is priced for another country.</summary>
    public decimal? PriceInInr { get; init; }

    /// <summary>For the Super Admin: the price in every other country.</summary>
    public IReadOnlyList<PlanCountryPriceDto>? CountryPrices { get; init; }
}

/// <summary>A plan's price in one country, and whether the Super Admin set it.</summary>
public record PlanCountryPriceDto(
    string CountryId,
    string CountryName,
    string Currency,
    decimal Price,
    decimal? WasPrice,
    string PriceLabel,
    /// <summary>False: worked out from the rupee price at the exchange rate.</summary>
    bool Manual,
    bool CountryActive);

/* ============================ payments to owners ============================ */

/// <summary>
/// Starts paying an owner through Razorpay. Kind is "room" (with Room filled),
/// "service-advance" or "education-fee" (with RefId: the booking or application).
/// </summary>
public record StartOwnerPaymentRequest(string Kind, Guid? RefId, CreateRoomBookingRequest? Room);

/// <summary>What a confirmed payment led to. Result is the booking or application, as its own screen shows it.</summary>
public record OwnerPaymentResultDto(Guid PaymentId, string Kind, Guid? RefId, string Message, object? Result);

/// <summary>One payment to an owner, as the Super Admin's Pay owners list shows it.</summary>
public record OwnerPayoutDto(
    Guid Id,
    string Kind,
    string Title,
    string PayerName,
    decimal Amount,
    DateTimeOffset? PaidAt,
    string? PaymentRef,
    /// <summary>"owed", "refund-due", "sent" or "refunded".</summary>
    string Payout,
    string? PayoutRef,
    DateTimeOffset? PayoutAt,
    string? Problem);

/// <summary>Everything paid to one owner through CorHub, and where to send it.</summary>
public record OwnerPayoutGroupDto(
    Guid BusinessId,
    string BusinessName,
    string? OwnerPhone,
    PayoutDto Payee,
    decimal Owed,
    decimal RefundDue,
    decimal Sent,
    IReadOnlyList<OwnerPayoutDto> Payments);

/// <summary>Marks payments as sent to the owner, with the UPI / bank reference of the transfer.</summary>
public record MarkPayoutSentRequest(List<Guid> PaymentIds, string Reference);

public record OwnerPaymentIdRequest(Guid PaymentId);

/// <summary>A price an owner is to be paid: what, how much, and for which business.</summary>
public record OwnerChargeQuote(Guid BusinessId, decimal Amount, string Title);

/// <summary>A country plans are sold in, and the currency its buyers pay.</summary>
public record SellingCountryDto(string Id, string Name, string? Code, string Currency);

/// <summary>The Super Admin's own price in one country. Price null goes back to automatic.</summary>
public record PlanCountryPriceInput(string CountryId, decimal? Price, decimal? WasPrice);

public record SavePlanRequest(
    /// <summary>Null creates a plan; a value updates that one.</summary>
    Guid? PlanId,
    string Audience,
    string Name,
    /// <summary>Left blank, it is worked out from the name.</summary>
    string? Code,
    string? Tagline,
    decimal Price,
    string Period,
    decimal? WasPrice,
    bool Highlighted,
    bool Active,
    int SortOrder,
    int MaxServiceTypes,
    int? MaxServiceListings,
    int? MaxProperties,
    int? MaxRooms,
    List<string> Features)
{
    /// <summary>"home", "education" or "services" for an owner plan. Empty is every owner.</summary>
    public string? Type { get; init; }

    /// <summary>Prices in other countries. Null leaves them as they are.</summary>
    public List<PlanCountryPriceInput>? CountryPrices { get; init; }
}

public record PlanIdRequest(Guid PlanId);

public record SetPlanActiveRequest(Guid PlanId, bool Active);

/// <summary>Moves one plan up or down its audience's pricing table.</summary>
public record ReorderPlanRequest(Guid PlanId, int SortOrder);

/* ============================== subscriptions ============================ */

/// <summary>
/// What one account may do today: where its subscription stands, what its plan
/// allows, and how much of that allowance is already used.
///
/// One call, because every screen that cares needs all of it — showing "3 of 5
/// listings" needs the cap and the count together, and fetching them apart is
/// how they drift.
/// </summary>
public record EntitlementDto(
    /// <summary>"trialing", "active", "expired" or "cancelled".</summary>
    string Status,

    /// <summary>True while the account may still create and edit.</summary>
    bool CanWrite,

    /// <summary>Days left on the trial or the paid period. Negative once it has run out.</summary>
    int DaysLeft,

    /// <summary>
    /// How long this side's free trial runs, in days. Carried so the screens can
    /// say "5 days free" or "15 days free" without each keeping its own copy of
    /// a number that differs by role.
    /// </summary>
    int TrialDays,

    DateTimeOffset? TrialEndsAt,
    DateTimeOffset? EndsAt,

    Guid? PlanId,
    string? PlanName,
    string? PlanPriceLabel,

    /// <summary>How many of the four types this plan allows. 0 for a user.</summary>
    int MaxServiceTypes,

    /// <summary>Which the owner has picked: "home", "education", "services", "rooms".</summary>
    IReadOnlyList<string> ServiceTypes,

    /// <summary>Null is unlimited, on each of these.</summary>
    int? MaxServiceListings,
    int? MaxProperties,
    int? MaxRooms,

    /// <summary>
    /// What they have already used, so a screen can say "3 of 5". For an owner
    /// the first is the number of services offered in total — each catalogue
    /// service, property for sale, property for rent and room sharing counting
    /// as one — which is what <see cref="MaxServiceListings"/> caps.
    /// </summary>
    int ServiceListingsUsed,
    int PropertiesUsed,
    int RoomsUsed)
{
    /// <summary>
    /// The one type an owner's business works in — "home", "education" or
    /// "services" — taken from the services it has chosen. Null until it has
    /// chosen any, and for a customer.
    /// </summary>
    public string? BusinessType { get; init; }

    /// <summary>
    /// For an Education owner: "schools", "training" or "abroad". Null for an
    /// older Education business that has not answered yet, and for the rest.
    /// </summary>
    public string? EduTrack { get; init; }

    /// <summary>
    /// For Schools, Colleges & Tuitions owners: "school", "college",
    /// "tuition-centre" or "individual-tutor". Null until chosen or for other tracks.
    /// </summary>
    public string? EduSubType { get; init; }

    /// <summary>
    /// For an Education owner with no category yet: the one that fits the
    /// services they already offer, to pre-select when they are asked.
    /// </summary>
    public string? EduTrackGuess { get; init; }
}

/* ====================== Education category (27 Nov 2026) ===================== */

/// <summary>An Education owner answering once which of the three categories they are.</summary>
public record SetEduTrackRequest(string Track);

/// <summary>A Schools, Colleges & Tuitions owner choosing School / College / Tuition Centre / Individual Tutor.</summary>
public record SetEduSubTypeRequest(string SubType);

/// <summary>The Super Admin moving an Education business to another category.</summary>
public record AdminSetEduTrackRequest(Guid BusinessId, string Track);

public record SubscribeRequest(Guid PlanId);

/// <summary>Which of the four trades an owner works in. Capped by their plan.</summary>
public record SetServiceTypesRequest(List<string> Types);

/* ---------------------------------------------------------------------------
   The Super Admin's view of who is subscribed to what.

   Deliberately separate from EntitlementDto: that answers "what may I do?" for
   one account and carries its usage counts, which are expensive and meaningless
   in a list. These answer "who is on what, and what is it earning?".
   --------------------------------------------------------------------------- */

/// <summary>
/// One side of the marketplace, tallied by where each account stands.
///
/// Counted rather than listed, because the first question anyone opens this
/// screen with is how many — the names come after.
/// </summary>
public record SideTallyDto(
    /// <summary>"owner" or "user".</summary>
    string Role,

    int Total,
    int Trialing,
    int Active,
    int Expired,
    int Cancelled,

    /// <summary>On a plan that costs something — the number that pays the bills.</summary>
    int Paying);

/// <summary>A plan, with how many accounts are actually on it.</summary>
public record PlanUptakeDto(
    Guid PlanId,
    /// <summary>"owner" or "user".</summary>
    string Audience,
    string Name,
    string PriceLabel,
    decimal Price,
    bool Active,
    int Subscribers);

/// <summary>The cards at the top of the Super Admin's subscriptions screen.</summary>
public record SubscriptionOverviewDto(
    SideTallyDto Owners,
    SideTallyDto Users,
    IReadOnlyList<PlanUptakeDto> Plans);

/// <summary>
/// One account in the subscriber list.
///
/// <paramref name="Status"/> is the effective status, worked out as the row is
/// read: a trial whose date has passed reports "expired" here even though the
/// stored row has not been rewritten yet. Rewriting several hundred rows to
/// render a list would be a write nobody asked for.
/// </summary>
public record SubscriberDto(
    Guid AccountId,
    string Name,
    string Email,
    /// <summary>"owner" or "user".</summary>
    string Role,
    string Status,
    Guid? PlanId,
    string? PlanName,
    string? PlanPriceLabel,
    DateTimeOffset? TrialEndsAt,
    DateTimeOffset? EndsAt,
    /// <summary>Negative once the date has passed.</summary>
    int DaysLeft,
    DateTimeOffset CreatedAt);

/// <summary>
/// Pushes a subscription's end date further out, by a number of days.
///
/// Only ever forwards. Taking time off somebody who has paid for it is not a
/// correction, and if a subscription was granted in error the plan is removed
/// rather than quietly shortened.
/// </summary>
public record ExtendSubscriptionRequest(Guid AccountId, int Days);

/// <summary>Ends one account's trial or plan right now.</summary>
public record StopSubscriptionRequest(Guid AccountId);

/* ---------------------------------------------------------------------------
   The free trial, as the Super Admin has it set.
   --------------------------------------------------------------------------- */

/// <summary>One side's free trial.</summary>
public record TrialSideDto(
    /// <summary>"owner" or "user".</summary>
    string Role,

    /// <summary>How many days it runs. Zero when it is stopped.</summary>
    int Days,

    /// <summary>
    /// False stops it: the next account to register on this side starts with no
    /// free period and has to choose a plan before it can list or enquire.
    /// </summary>
    bool Enabled);

public record TrialPolicyDto(TrialSideDto Owner, TrialSideDto User);

public record SetTrialRequest(
    /// <summary>"owner" or "user".</summary>
    string Role,
    int Days,
    bool Enabled);

/* ---------------------------------------------------------------------------
   Paying for a plan through the gateway.
   --------------------------------------------------------------------------- */

/// <summary>Start a checkout for one plan. The plan decides the amount.</summary>
public record CreateOrderRequest(Guid PlanId)
{
    /// <summary>Whose prices the buyer is paying: a country id. Empty is India, in rupees.</summary>
    public string? CountryId { get; init; }
}

/// <summary>
/// What the browser needs to open the Razorpay checkout.
///
/// <paramref name="KeyId"/> is the publishable key and is public by design — it
/// names the merchant on the payment sheet. The secret never leaves the server,
/// which is why the signature is checked here rather than there.
/// </summary>
public record PaymentOrderDto(
    Guid PaymentId,
    string OrderId,
    string KeyId,
    /// <summary>
    /// In the currency's smallest unit — paise, cents, fils. The name stays
    /// from when only rupees were taken.
    /// </summary>
    long AmountPaise,
    string Currency,
    string PlanName,
    string PriceLabel,
    string CustomerName,
    string CustomerEmail,
    string? CustomerPhone);

/// <summary>
/// What the checkout hands back when it succeeds. None of it is trusted until
/// the signature has been recomputed from the secret.
/// </summary>
public record VerifyPaymentRequest(
    string RazorpayOrderId,
    string RazorpayPaymentId,
    string RazorpaySignature);

/// <summary>
/// Puts an account on a plan by hand — the offline half of getting paid.
///
/// <paramref name="Months"/> overrides the plan's own billing period, for when
/// somebody has paid for a stretch that does not match it. Left null, the plan
/// decides.
/// </summary>
public record ApplyPlanRequest(Guid AccountId, Guid PlanId, int? Months);

/* ============================ direct payments ============================ */

/// <summary>Where customers send money directly. Any part may be empty when not offered.</summary>
public record PayeeDetailsDto(
    string? UpiId,
    string? UpiName,
    string? BankHolder,
    string? BankAccount,
    string? BankIfsc,
    string? BankName,
    /// <summary>The Super Admin's own UPI QR image, root-relative. Null shows one made from the UPI ID.</summary>
    string? QrUrl = null);

public record SavePayeeDetailsRequest(
    string? UpiId,
    string? UpiName,
    string? BankHolder,
    string? BankAccount,
    string? BankIfsc,
    string? BankName,
    string? QrUrl = null);

/// <summary>A customer's "I have paid", and what became of it.</summary>
public record DirectClaimDto(
    Guid Id,
    Guid AccountId,
    string AccountName,
    string AccountEmail,
    string Role,
    Guid PlanId,
    string PlanName,
    decimal Amount,
    /// <summary>"upi" or "bank".</summary>
    string Method,
    string Reference,
    /// <summary>"submitted", "paid" or "rejected".</summary>
    string Status,
    string? RejectionReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DecidedAt,
    /// <summary>
    /// True once the Super Admin has confirmed the money is in their account.
    /// A "paid" payment that is not checked was switched on automatically.
    /// </summary>
    bool Checked = false,
    /// <summary>The amount and date of the bank statement line this was matched to.</summary>
    decimal? BankAmount = null,
    DateOnly? BankDate = null,
    /// <summary>What the last statement check found, for a payment still waiting.</summary>
    string? BankNote = null,
    /// <summary>The payment receipt the payer uploaded, and the amount read from it.</summary>
    string? ReceiptUrl = null,
    decimal? ReceiptAmount = null);

/* ============================ bank statements ============================ */

/// <summary>What one statement upload did.</summary>
public record BankUploadResultDto(
    string FileName,
    /// <summary>Money-received lines found in the file.</summary>
    int CreditLines,
    /// <summary>Of those, not seen in an earlier upload.</summary>
    int NewLines,
    DateOnly? From,
    DateOnly? To,
    BankMatchResultDto Match);

/// <summary>What checking the waiting payments against the statement lines did.</summary>
public record BankMatchResultDto(
    /// <summary>Found with the full amount: confirmed.</summary>
    int Received,
    /// <summary>Found, but less money than the plan costs: plan switched off.</summary>
    int ShortPaid,
    /// <summary>Not in the statement, or an old transaction: plan switched off.</summary>
    int NotFound,
    /// <summary>Not in the statement yet, but too recent to decide.</summary>
    int StillWaiting,
    /// <summary>Money of a plan's price that nobody has claimed.</summary>
    int Unclaimed,
    /// <summary>One line per payment decided, for the Super Admin to read.</summary>
    IReadOnlyList<string> Notes);

/// <summary>A money-received line nobody has claimed.</summary>
public record BankLineDto(Guid Id, DateOnly Date, decimal Amount, string? Refs, string? Narration, bool Ignored);

/// <summary>Where the bank checking stands — for the dashboard and the payments page.</summary>
public record BankSummaryDto(
    DateTimeOffset? LastUploadAt,
    /// <summary>The latest date any uploaded statement reaches.</summary>
    DateOnly? CoveredTo,
    /// <summary>Switched on automatically, not yet found in the bank.</summary>
    int ToCheck,
    decimal ToCheckAmount,
    /// <summary>Waiting for the Super Admin by hand.</summary>
    int Waiting,
    int Unclaimed,
    decimal UnclaimedAmount);

public record IgnoreBankLineRequest(Guid LineId, bool Ignored = true);

/// <summary>What the plans page needs to offer direct payment.</summary>
public record DirectPayInfoDto(PayeeDetailsDto Payee, bool UpiOn, bool BankOn, DirectClaimDto? LatestClaim);

public record SubmitDirectClaimRequest(Guid PlanId, string Method, string Reference);

public record DecideDirectClaimRequest(Guid PaymentId, string? Reason);

/* ============================== notifications ============================ */

/// <summary>
/// What the browser hands over from <c>PushSubscription.toJSON()</c>, plus the
/// city it is browsing — which is where it hears about new listings.
/// </summary>
public record PushSubscribeRequest(string Endpoint, PushKeys Keys, string? CityId = null);

public record PushKeys(string P256dh, string Auth);

public record PushUnsubscribeRequest(string Endpoint);

public record PushKeyDto(string PublicKey);

/// <summary>The CorHub mobile app's Firebase token. platform: "android" or "ios".</summary>
public record FcmRegisterRequest(string Token, string? Platform);

public record FcmUnregisterRequest(string? Token);

/// <summary>What a test pop-up reached.</summary>
public record PushTestDto(int WebPushDevices, int FirebaseDevices, bool WebPushEnabled, bool FirebaseEnabled, string Message);

/// <summary>One entry in the bell list.</summary>
public record AppNotificationDto(long Id, string Title, string Body, string Url, DateTimeOffset CreatedAt, bool Read);

/// <summary>Marks one notification read, or all of them when Id is empty.</summary>
public record MarkNotificationReadRequest(long? Id);

/* ============================== room bookings ============================ */

/// <summary>
/// Where an owner takes payments: UPI ID, UPI QR image, bank account. The
/// two flags say which of the two ways is actually filled in.
/// </summary>
public record PayoutDto(
    string? UpiId,
    string? UpiName,
    string? QrUrl,
    string? BankHolder,
    string? BankAccount,
    string? BankIfsc,
    string? BankName,
    bool UpiOn,
    bool BankOn)
{
    /// <summary>
    /// What customers are sent in place of an owner's payment details (27 Nov 2026):
    /// every payment goes through CorHub's Razorpay, so nobody but the owner and the
    /// Super Admin needs the owner's UPI ID, QR code or bank account.
    /// </summary>
    public static readonly PayoutDto Hidden = new(null, null, null, null, null, null, null, false, false);
}

public record SavePayoutRequest(
    string? UpiId,
    string? UpiName,
    string? QrUrl,
    string? BankHolder,
    string? BankAccount,
    string? BankIfsc,
    string? BankName);

/// <summary>What the booking screen needs before the user pays.</summary>
public record BookingPayInfoDto(
    Guid RoomId,
    string RoomTitle,
    string OwnerName,
    /// <summary>The room's deposit. When set, that is the advance; otherwise one month's rent.</summary>
    decimal? Deposit,
    PayoutDto Payee,
    /// <summary>False when the owner has not added any way to be paid yet.</summary>
    bool CanBook,
    string? Reason);

public record CreateRoomBookingRequest(
    Guid RoomId,
    long BedId,
    string GuestName,
    string GuestPhone,
    DateOnly MoveInDate,
    /// <summary>"upi" or "bank".</summary>
    string Method,
    /// <summary>The UPI transaction id or bank UTR.</summary>
    string PaymentRef,
    string? Note);

public record RoomBookingDto(
    Guid Id,
    Guid RoomId,
    string RoomTitle,
    string? PropertyName,
    string? RoomImage,
    string City,
    string? Locality,
    long BedId,
    string BedLabel,
    Guid BusinessId,
    string OwnerName,
    /// <summary>Only once the owner has confirmed.</summary>
    string? OwnerPhone,
    Guid AccountId,
    string GuestName,
    string GuestPhone,
    DateOnly MoveInDate,
    decimal MonthlyRent,
    decimal AdvanceAmount,
    /// <summary>"paymentsubmitted", "confirmed", "rejected" or "cancelled".</summary>
    string Status,
    string PaymentMethod,
    string PaymentRef,
    string? Note,
    string? OwnerNote,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DecidedAt);

public record DecideBookingRequest(Guid BookingId, bool Accept, string? Note);

public record BookingIdRequest(Guid BookingId);

/* ============================ payments report ============================ */

/// <summary>One month's takings, for the yearly bar chart.</summary>
public record RevenueMonthDto(
    int Month,
    /// <summary>"Jan", "Feb" …</summary>
    string Label,
    decimal Amount,
    int Payments,
    decimal OwnerAmount,
    decimal UserAmount);

/// <summary>One plan's share of the period.</summary>
public record RevenuePlanDto(string PlanName, string Audience, string Period, int Payments, decimal Amount);

/// <summary>One confirmed payment, as a row in the report.</summary>
public record RevenuePaymentDto(
    Guid Id,
    DateTimeOffset PaidAt,
    Guid AccountId,
    string AccountName,
    string AccountEmail,
    /// <summary>"owner" or "user".</summary>
    string Role,
    string PlanName,
    /// <summary>"monthly", "quarterly", "yearly" …</summary>
    string Period,
    decimal Amount,
    /// <summary>"upi", "banktransfer", "manual" or "razorpay".</summary>
    string Method,
    string? Reference,
    /// <summary>False while a direct payment has not yet been found in the bank statement.</summary>
    bool InBank = true,
    /// <summary>For an owner: "home", "education" or "services". Null for a user.</summary>
    string? Type = null);

/// <summary>One part of the payments report: Home, Education or Services owners, or users.</summary>
public record RevenueTypeDto(string Type, string Label, int Payments, decimal Amount);

/// <summary>
/// Everything the Super Admin's payments report shows for one year, or one
/// month of it: totals, the month-by-month chart, the split by plan, and the
/// payments themselves.
/// </summary>
public record RevenueReportDto(
    int Year,
    /// <summary>1–12, or null for the whole year.</summary>
    int? Month,
    decimal Total,
    int Payments,
    decimal OwnerTotal,
    decimal UserTotal,
    /// <summary>Payments still waiting for the Super Admin to confirm, in the same period.</summary>
    int WaitingToCheck,
    decimal WaitingAmount,
    IReadOnlyList<RevenueMonthDto> ByMonth,
    IReadOnlyList<RevenuePlanDto> ByPlan,
    IReadOnlyList<RevenuePaymentDto> Rows,
    /// <summary>Of Total, the money confirmed in the bank.</summary>
    decimal ConfirmedTotal = 0,
    /// <summary>Plans switched on automatically whose money is not yet found in the bank.</summary>
    int NotInBank = 0,
    decimal NotInBankAmount = 0,
    /// <summary>The period split into Home, Education and Services owners, and users — before any type filter.</summary>
    IReadOnlyList<RevenueTypeDto>? ByType = null,
    /// <summary>The type the report was narrowed to, or null for all.</summary>
    string? Type = null);

/* ---------------------------------------------------------------------------
 * Service bookings: a service booked for a day and time, and the visit itself
 * ------------------------------------------------------------------------- */

public record CreateServiceBookingRequest(
    Guid ListingId,
    string CustomerName,
    string CustomerPhone,
    string Address,
    decimal? Lat,
    decimal? Lng,
    DateTimeOffset ScheduledAt,
    string? Note);

/// <summary>Where somebody last was, and when — so a screen can say "20 seconds ago".</summary>
public record LivePointDto(decimal Lat, decimal Lng, DateTimeOffset At);

public record ServiceBookingDto(
    Guid Id,
    Guid ListingId,
    string ListingTitle,
    Guid BusinessId,
    string OwnerName,
    /// <summary>For the user, only once the owner has confirmed.</summary>
    string? OwnerPhone,
    Guid AccountId,
    string CustomerName,
    string CustomerPhone,
    string Address,
    decimal? Lat,
    decimal? Lng,
    DateTimeOffset ScheduledAt,
    string Status,
    string? Note,
    string? OwnerNote,
    string? AgentName,
    string? AgentPhone,
    /// <summary>The appointed person's private link. Sent to the owner only.</summary>
    string? TrackToken,
    /// <summary>The person on the way. The user is shown it only once they have set out.</summary>
    LivePointDto? Agent,
    /// <summary>The user, when they have chosen to share where they are.</summary>
    LivePointDto? Customer,
    DateTimeOffset CreatedAt)
{
    /// <summary>The advance this booking carries. Null when the service asked for none.</summary>
    public decimal? AdvanceAmount { get; init; }
    public bool AdvancePaid { get; init; }
    /// <summary>"upi" or "bank".</summary>
    public string? AdvanceMethod { get; init; }
    public string? AdvanceRef { get; init; }
    public string? AdvanceReceiptUrl { get; init; }
    public DateTimeOffset? AdvancePaidAt { get; init; }
    /// <summary>The bill raised when the advance came in. Sent to the owner only.</summary>
    public Guid? AdvanceInvoiceId { get; init; }

    /// <summary>Everybody going on the visit, the lead first.</summary>
    public IReadOnlyList<VisitMemberDto> Team { get; init; } = [];

    /// <summary>When somebody on the visit reached the customer. Null until then.</summary>
    public DateTimeOffset? ReachedAt { get; init; }

    /* Education bookings. All absent on an ordinary service visit. */

    /// <summary>"visit", "demo" or "counselling".</summary>
    public string? Purpose { get; init; }

    /// <summary>"customer", "provider", "phone" or "online".</summary>
    public string? Place { get; init; }

    public string? CourseName { get; init; }
    public string? BatchName { get; init; }
    public string? StudentName { get; init; }
    public string? ParentName { get; init; }
    public int? Visitors { get; init; }
    public string? MeetingLink { get; init; }

    /// <summary>A different time the provider has offered, waiting on the customer.</summary>
    public DateTimeOffset? ProposedAt { get; init; }
    public string? ProposedNote { get; init; }
}

/// <summary>A campus visit, a demo class or a counselling session with an education provider.</summary>
public record CreateEducationBookingRequest
{
    public Guid BusinessId { get; init; }
    /// <summary>"visit", "demo" or "counselling".</summary>
    public string? Purpose { get; init; }
    /// <summary>"customer", "provider", "phone" or "online". Left out, it is the usual one for the provider.</summary>
    public string? Place { get; init; }
    public Guid? CourseId { get; init; }
    public Guid? BatchId { get; init; }
    public string? CustomerName { get; init; }
    public string? CustomerPhone { get; init; }
    public string? StudentName { get; init; }
    public string? ParentName { get; init; }
    public int? Visitors { get; init; }
    /// <summary>Needed only when the tutor comes to the student.</summary>
    public string? Address { get; init; }
    public decimal? Lat { get; init; }
    public decimal? Lng { get; init; }
    public DateTimeOffset ScheduledAt { get; init; }
    public string? Note { get; init; }
}

public record RescheduleBookingRequest(Guid BookingId, DateTimeOffset ProposedAt, string? Note);

public record AnswerRescheduleRequest(Guid BookingId, bool Accept);

public record MeetingLinkRequest(Guid BookingId, string? Link);

public record ServiceBookingIdRequest(Guid BookingId);

public record DecideServiceBookingRequest(Guid BookingId, bool Accept, string? Note);

/// <summary>
/// Who goes on a visit. Normally <see cref="MemberIds"/>: people from the
/// owner's saved team, in the order chosen, with one of them leading. A name
/// and phone typed by hand is still taken, for a business with no team saved.
/// </summary>
public record AssignVisitRequest(Guid BookingId, string? Name = null, string? Phone = null)
{
    public List<Guid>? MemberIds { get; init; }

    /// <summary>The one the customer is told about. Defaults to the first picked.</summary>
    public Guid? LeadId { get; init; }
}

/// <summary>One person going on a visit.</summary>
public record VisitMemberDto(
    long Id,
    /// <summary>The saved team member this is, when they came from the team list.</summary>
    Guid? MemberId,
    string Name,
    /// <summary>For the customer, only once the owner has confirmed.</summary>
    string? Phone,
    string? Role,
    bool Lead,
    /// <summary>This person's private link. Sent to the owner only.</summary>
    string? TrackToken,
    /// <summary>Where they last were. The customer is shown it only once the visit is on the way.</summary>
    LivePointDto? Point);

/* --------------------------- the owner's saved team -------------------------- */

public record TeamMemberDto(Guid Id, string Name, string? Phone, string? Role, bool Active);

/// <summary>No id adds somebody; an id changes them.</summary>
public record SaveTeamMemberRequest(Guid? Id, string Name, string? Phone, string? Role, bool Active = true);

public record TeamMemberIdRequest(Guid Id);

/// <summary>"ontheway", "reached" or "completed".</summary>
public record VisitProgressRequest(Guid BookingId, string Step);

/// <summary>Null coordinates stop sharing.</summary>
public record ShareVisitLocationRequest(Guid BookingId, decimal? Lat, decimal? Lng);

/// <summary>What the appointed person sees when they open their link.</summary>
public record VisitJobDto(
    string ListingTitle,
    string BusinessName,
    string AgentName,
    string CustomerName,
    string CustomerPhone,
    string Address,
    decimal? Lat,
    decimal? Lng,
    DateTimeOffset ScheduledAt,
    string Status,
    string? Note,
    LivePointDto? Customer,
    /// <summary>When this person's own position last reached the server.</summary>
    DateTimeOffset? SharedAt)
{
    /// <summary>Who else is going on the same visit.</summary>
    public IReadOnlyList<string> Teammates { get; init; } = [];

    /// <summary>When somebody on the visit reached the customer. Null until then.</summary>
    public DateTimeOffset? ReachedAt { get; init; }
}

public record VisitJobLocationRequest(string Token, decimal Lat, decimal Lng);

public record VisitJobProgressRequest(string Token, string Step);

/// <summary>What the "pay the advance" screen needs: how much, and where to send it.</summary>
public record ServiceAdvanceInfoDto(
    Guid BookingId,
    string ListingTitle,
    string OwnerName,
    decimal Amount,
    PayoutDto Payee,
    bool CanPay,
    /// <summary>Why it cannot be paid here, when it cannot.</summary>
    string? Reason);
