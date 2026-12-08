using EstateHub.Utility.Enums;

namespace EstateHub.DataAccess.Entities;

/* =============================== moderation ============================== */

/// <summary>
/// Anything a Super Admin approves before the public can see it. Properties,
/// service listings and rooms all answer the same four questions, so the
/// decision is applied by one piece of code rather than three copies of it.
/// </summary>
public interface IModerated
{
    ModerationStatus Status { get; set; }
    DateTimeOffset? ReviewedAt { get; set; }
    Guid? ReviewedBy { get; set; }
    string? RejectionReason { get; set; }
    DateTimeOffset UpdatedAt { get; set; }
}

/* ============================ accounts and geography ====================== */

public class Account
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";
    /// <summary>BCrypt hash. The plaintext never reaches this class.</summary>
    public string PasswordHash { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Phone { get; set; }
    public AccountRole Role { get; set; } = AccountRole.User;
    public string? Initials { get; set; }
    public string? Colour { get; set; }
    /// <summary>
    /// The profile photo the person uploaded, as a root-relative URL under
    /// /uploads/avatar. Null shows their initials instead.
    /// </summary>
    public string? PhotoUrl { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? LastLoginAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Business? Business { get; set; }
}

/// <summary>
/// Where the platform operates, as three levels: country, state, city.
///
/// A level is switched off rather than deleted. Switching off a country or a
/// state hides every city under it, which is how a whole region is taken out
/// of service without touching the listings that already exist there.
/// </summary>
public class Country
{
    /// <summary>Lower-case slug: "india".</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>ISO two-letter code, for flags and phone formats.</summary>
    public string? Code { get; set; }
    /// <summary>The currency prices are shown in — "INR".</summary>
    public string? Currency { get; set; }

    /// <summary>
    /// How many units of the currency it is charged in one rupee buys (0.012
    /// for USD). Filled from today's rate when the country is added, or typed
    /// by the Super Admin. Plan prices there are worked out from it.
    /// </summary>
    public decimal? RateFromInr { get; set; }
    public DateTimeOffset? RateUpdatedAt { get; set; }

    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public List<State> States { get; set; } = [];
}

public class State
{
    /// <summary>Lower-case slug: "telangana".</summary>
    public string Id { get; set; } = "";
    public string CountryId { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public Country? Country { get; set; }
    public List<City> Cities { get; set; } = [];
}

public class City
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>
    /// The state's name, kept alongside the id. Every listing ever written
    /// carries a city id, and screens print the state next to the city name —
    /// keeping the text means none of that breaks if a state is renamed.
    /// </summary>
    public string State { get; set; } = "";
    public string? StateId { get; set; }

    public string? Landmark { get; set; }

    /// <summary>A real photo of the city, uploaded by the Super Admin. Null shows the drawn skyline.</summary>
    public string? PhotoUrl { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public State? StateRef { get; set; }
}

/* ================================ catalogue =============================== */

public class ServiceGroup
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Blurb { get; set; }
    public string? Icon { get; set; }
    public string? Accent { get; set; }
    public string? Tint { get; set; }
    public string? LineColour { get; set; }
    public int SortOrder { get; set; }

    public List<ServiceSection> Sections { get; set; } = [];
    public List<ServiceCategory> Categories { get; set; } = [];
}

public class ServiceSection
{
    public long Id { get; set; }
    public string GroupId { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Tagline { get; set; }
    public string? BandStyle { get; set; }
    public int SortOrder { get; set; }

    public ServiceGroup? Group { get; set; }
    public List<ServiceCategory> Categories { get; set; } = [];
}

public class ServiceCategory
{
    public string Id { get; set; } = "";
    public string GroupId { get; set; } = "";
    public long SectionId { get; set; }
    public string Name { get; set; } = "";
    public string? Tagline { get; set; }
    public string? Icon { get; set; }
    public bool IsFeatured { get; set; }
    public string? TileLabel { get; set; }
    /// <summary>Set on property categories, which jump to the listings screens.</summary>
    public string? Route { get; set; }
    public int SortOrder { get; set; }

    public ServiceGroup? Group { get; set; }
    public ServiceSection? Section { get; set; }
    public List<CatalogueService> Services { get; set; } = [];
}

/// <summary>One individually nameable service, e.g. "Sofa and carpet cleaning".</summary>
public class CatalogueService
{
    public long Id { get; set; }
    public string CategoryId { get; set; } = "";
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }

    public ServiceCategory? Category { get; set; }
}

/* ================================ business =============================== */

public class Business
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public string TradeName { get; set; } = "";
    public string? Tagline { get; set; }
    public string? About { get; set; }
    public short? TradingSince { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Whatsapp { get; set; }
    public string? Address { get; set; }
    public string? Colour { get; set; }
    public string? Initials { get; set; }

    /// <summary>
    /// The one type of business this is — "home", "education" or "services" —
    /// chosen when the account was made. Everything the owner sees and may
    /// offer is kept to this type. Null on a business from before the choice
    /// was stored; it is then worked out from the services it offers.
    /// </summary>
    public string? GroupId { get; set; }

    /// <summary>
    /// For an Education business: which of the three it is — "schools",
    /// "training" or "abroad" (see EducationTracks). Chosen at sign-up; null
    /// on an older business until its owner answers once on the dashboard.
    /// </summary>
    public string? EduTrack { get; set; }
    /// <summary>For Schools, Colleges & Tuitions: "school", "college", "tuition-centre", or "individual-tutor".</summary>
    public string? EduSubType { get; set; }

    public bool IsVerified { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public Guid? VerifiedBy { get; set; }

    /// <summary>
    /// The average of the visible reviews and how many there are, kept here so
    /// a list can show, sort and filter by the score without reading reviews.
    /// </summary>
    public decimal? RatingAvg { get; set; }
    public int RatingCount { get; set; }

    /// <summary>
    /// CorHub's one-time approval: "none" (never submitted), "pending",
    /// "approved", "rejected" or "suspended". Only the kinds of business that
    /// need approval are held back by it; see EducationApproval.
    /// </summary>
    public string ApprovalStatus { get; set; } = "none";
    /// <summary>What the Super Admin said when rejecting or suspending.</summary>
    public string? ApprovalNote { get; set; }
    public DateTimeOffset? ApprovalSubmittedAt { get; set; }
    public DateTimeOffset? ApprovalDecidedAt { get; set; }
    public Guid? ApprovalDecidedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Account? Owner { get; set; }
    public List<BusinessCity> Cities { get; set; } = [];
    public List<BusinessLocality> Localities { get; set; } = [];
    public List<BusinessHours> Hours { get; set; } = [];
    public List<BusinessCategory> Categories { get; set; } = [];
    public List<BusinessPhoto> Photos { get; set; } = [];
    public List<BusinessDocument> Documents { get; set; } = [];
    public List<Property> Properties { get; set; } = [];
    public List<ServiceListing> Listings { get; set; } = [];

    /// <summary>
    /// Which of the four trades this business works in. Chosen by the owner,
    /// capped by their plan.
    /// </summary>
    public List<BusinessServiceType> ServiceTypes { get; set; } = [];
}

public class BusinessCity
{
    public Guid BusinessId { get; set; }
    public string CityId { get; set; } = "";

    public Business? Business { get; set; }
    public City? City { get; set; }
}

public class BusinessLocality
{
    public long Id { get; set; }
    public Guid BusinessId { get; set; }
    public string? CityId { get; set; }
    public string Name { get; set; } = "";

    public Business? Business { get; set; }
}

public class BusinessHours
{
    public Guid BusinessId { get; set; }
    public Weekday Day { get; set; }
    public TimeOnly? Opens { get; set; }
    public TimeOnly? Closes { get; set; }
    public bool IsClosed { get; set; }

    public Business? Business { get; set; }
}

/// <summary>
/// A category the business says it works in — distinct from an advertised
/// listing. This is what puts them in the directory and in the lead fan-out.
/// </summary>
public class BusinessCategory
{
    public long Id { get; set; }
    public Guid BusinessId { get; set; }
    public string CategoryId { get; set; } = "";
    public decimal? PriceFrom { get; set; }
    public string? PriceUnit { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Business? Business { get; set; }
    public ServiceCategory? Category { get; set; }
    public List<BusinessCategoryService> Services { get; set; } = [];
}

public class BusinessCategoryService
{
    public long BusinessCategoryId { get; set; }
    public long ServiceId { get; set; }

    public BusinessCategory? BusinessCategory { get; set; }
    public CatalogueService? Service { get; set; }
}

public class BusinessPhoto
{
    public long Id { get; set; }
    public Guid BusinessId { get; set; }
    public string Url { get; set; } = "";
    public string? AltText { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Business? Business { get; set; }
}

public class BusinessDocument
{
    public long Id { get; set; }
    public Guid BusinessId { get; set; }
    public string Name { get; set; } = "";
    public string? Kind { get; set; }
    public long? ByteSize { get; set; }
    public string Url { get; set; } = "";
    public DateTimeOffset UploadedAt { get; set; } = DateTimeOffset.UtcNow;

    public Business? Business { get; set; }
}

/* ================================ property =============================== */

public class Property : IModerated
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }
    public string Title { get; set; } = "";
    public PropertyCategory Category { get; set; }
    public ListingType Listing { get; set; }
    /// <summary>Monthly for rent, total for sale.</summary>
    public decimal Price { get; set; }
    public string? Locality { get; set; }
    public string CityId { get; set; } = "";
    /// <summary>The pin the owner dropped on the map. Absent on older listings.</summary>
    public decimal? Lat { get; set; }
    public decimal? Lng { get; set; }
    public decimal? Area { get; set; }
    public AreaUnit? AreaUnit { get; set; }

    public short? Beds { get; set; }
    public short? Baths { get; set; }
    public string? Furnishing { get; set; }
    public string? Facing { get; set; }
    public string? Approval { get; set; }
    public short? Seats { get; set; }

    public string? Description { get; set; }
    public ModerationStatus Status { get; set; } = ModerationStatus.Pending;

    /// <summary>
    /// The moderation decision, denormalised onto the row. The full history is
    /// in <see cref="ModerationEvent"/>; these three answer "where does this
    /// property stand and why" without a correlated lookup on every list read.
    /// </summary>
    public DateTimeOffset? ReviewedAt { get; set; }
    public Guid? ReviewedBy { get; set; }
    /// <summary>Set only on Rejected. The owner is shown this verbatim.</summary>
    public string? RejectionReason { get; set; }

    /// <summary>Live, Sold, Rented or Removed — separate from moderation.</summary>
    public ListingState State { get; set; } = ListingState.Live;
    /// <summary>When it was sold, rented or taken down.</summary>
    public DateTimeOffset? StateChangedAt { get; set; }
    /// <summary>What it actually went for, when that differs from the asking price.</summary>
    public decimal? ClosedAmount { get; set; }
    public string? CoverFrom { get; set; }
    public string? CoverTo { get; set; }
    public int ViewCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Business? Business { get; set; }
    public City? City { get; set; }
    public List<PropertyAmenity> Amenities { get; set; } = [];
    public List<PropertyImage> Images { get; set; } = [];
    public List<PropertyDocument> Documents { get; set; } = [];
}

public class PropertyAmenity
{
    public Guid PropertyId { get; set; }
    public string Amenity { get; set; } = "";

    public Property? Property { get; set; }
}

public class PropertyImage
{
    public long Id { get; set; }
    public Guid PropertyId { get; set; }
    /// <summary>The uploaded file this points at, when it was uploaded here.</summary>
    public Guid? MediaId { get; set; }
    public string Url { get; set; } = "";
    public string? AltText { get; set; }
    /// <summary>Zero is the cover.</summary>
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Property? Property { get; set; }
}

public class PropertyDocument
{
    public long Id { get; set; }
    public Guid PropertyId { get; set; }
    public string Name { get; set; } = "";
    public string? Kind { get; set; }
    public long? ByteSize { get; set; }
    public string Url { get; set; } = "";
    public DateTimeOffset UploadedAt { get; set; } = DateTimeOffset.UtcNow;

    public Property? Property { get; set; }
}

/* ============================= service listing =========================== */

public class ServiceListing : IModerated
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }
    public string GroupId { get; set; } = "";
    public string CategoryId { get; set; } = "";
    public long ServiceId { get; set; }

    public string Title { get; set; } = "";
    public string Description { get; set; } = "";

    public decimal? Price { get; set; }
    public string? PriceUnit { get; set; }
    public PriceType Pricing { get; set; } = PriceType.From;

    /// <summary>
    /// What the owner asks for up front when this service is booked, in
    /// rupees. Paid straight to the owner's UPI or bank. Null is no advance.
    /// </summary>
    public decimal? AdvanceAmount { get; set; }

    public string CityId { get; set; } = "";

    /// <summary>The pin the owner dropped on the map. Absent on older listings.</summary>
    public decimal? Lat { get; set; }
    public decimal? Lng { get; set; }

    public ModerationStatus Status { get; set; } = ModerationStatus.Pending;

    /// <summary>
    /// The moderation decision, denormalised onto the row. The full history is
    /// in <see cref="ModerationEvent"/>; these three answer "where does this
    /// listing stand and why" without a correlated lookup on every list read.
    /// </summary>
    public DateTimeOffset? ReviewedAt { get; set; }
    public Guid? ReviewedBy { get; set; }
    /// <summary>Set only on Rejected. The owner is shown this verbatim.</summary>
    public string? RejectionReason { get; set; }

    /// <summary>Live or Removed. Services are not sold or rented.</summary>
    public ListingState State { get; set; } = ListingState.Live;
    public DateTimeOffset? StateChangedAt { get; set; }
    public int ViewCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Business? Business { get; set; }
    public ServiceCategory? Category { get; set; }
    public CatalogueService? Service { get; set; }
    public City? City { get; set; }
    public List<ServiceListingImage> Images { get; set; } = [];
    public List<ServiceListingHighlight> Highlights { get; set; } = [];
    public List<ServiceListingLocality> Localities { get; set; } = [];
}

public class ServiceListingImage
{
    public long Id { get; set; }
    public Guid ListingId { get; set; }
    /// <summary>The uploaded file this points at, when it was uploaded here.</summary>
    public Guid? MediaId { get; set; }
    public string Url { get; set; } = "";
    public string? AltText { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ServiceListing? Listing { get; set; }
}

public class ServiceListingHighlight
{
    public long Id { get; set; }
    public Guid ListingId { get; set; }
    public string Text { get; set; } = "";
    public int SortOrder { get; set; }

    public ServiceListing? Listing { get; set; }
}

public class ServiceListingLocality
{
    public Guid ListingId { get; set; }
    public string Name { get; set; } = "";

    public ServiceListing? Listing { get; set; }
}

/* ================================ enquiries ============================== */

/// <summary>
/// What the customer wrote. Written once and never duplicated — the fan-out
/// lives in <see cref="LeadRecipient"/>.
/// </summary>
public class Lead
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? CustomerId { get; set; }
    public string CustomerName { get; set; } = "";
    public string CustomerPhone { get; set; } = "";
    public string? CustomerEmail { get; set; }

    public string CityId { get; set; } = "";
    public string? Locality { get; set; }

    public LeadOrigin Origin { get; set; } = LeadOrigin.Category;
    public string? GroupId { get; set; }
    public string? CategoryId { get; set; }
    public long? ServiceId { get; set; }
    public Guid? ListingId { get; set; }
    public Guid? PropertyId { get; set; }

    public string Requirement { get; set; } = "";
    public string? BudgetNote { get; set; }
    public LeadUrgency Urgency { get; set; } = LeadUrgency.ThisWeek;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Account? Customer { get; set; }
    public ServiceCategory? Category { get; set; }
    public CatalogueService? Service { get; set; }
    public List<LeadRecipient> Recipients { get; set; } = [];
}

/// <summary>
/// One row per business the requirement reached, carrying that business's own
/// pipeline state. Whoever responds first usually wins the job.
/// </summary>
public class LeadRecipient
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LeadId { get; set; }
    public Guid BusinessId { get; set; }
    public LeadStatus Status { get; set; } = LeadStatus.New;
    public bool IsSeen { get; set; }
    public DateTimeOffset? SeenAt { get; set; }
    /// <summary>Set once, the first time the status leaves New.</summary>
    public DateTimeOffset? RespondedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Lead? Lead { get; set; }
    public Business? Business { get; set; }
    public List<LeadNote> Notes { get; set; } = [];
}

/// <summary>
/// Private working notes. They hang off the recipient, not the lead, so one
/// business can never read another's notes on the same enquiry.
/// </summary>
public class LeadNote
{
    public long Id { get; set; }
    public Guid LeadRecipientId { get; set; }
    public Guid? AuthorId { get; set; }
    public string Body { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public LeadRecipient? Recipient { get; set; }
}

/* =============================== moderation ============================== */

/// <summary>Who approved what, and when.</summary>
public class ModerationEvent
{
    public long Id { get; set; }
    public ModeratedEntity Entity { get; set; }
    public Guid EntityId { get; set; }
    public ModerationStatus? FromStatus { get; set; }
    public ModerationStatus ToStatus { get; set; }
    public Guid? ActorId { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/* ============================== notifications ============================== */

/// <summary>
/// One notification, kept for the bell list in the website and the mobile app.
/// Saved first, pushed second (to browsers by Web Push, to phones by
/// Firebase), so the list is complete even when a pop-up does not arrive.
/// </summary>
public class AppNotification
{
    public long Id { get; set; }
    public Guid AccountId { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    /// <summary>The screen to open on tap: "/owner/bookings", "/messages"…</summary>
    public string Url { get; set; } = "";
    public string? Tag { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// One CorHub mobile app install on one phone: the Firebase (FCM) token the
/// app sends after sign-in. Pop-ups for the account go to every one of these.
/// </summary>
public class FcmToken
{
    public long Id { get; set; }
    public Guid AccountId { get; set; }
    public string Token { get; set; } = "";
    /// <summary>"android" or "ios".</summary>
    public string Platform { get; set; } = "android";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
}

/* ============================ payments to owners ============================ */

/// <summary>
/// Money a user paid through CorHub's Razorpay for something an owner sells —
/// a room booking advance, a service booking advance or an education
/// registration fee. CorHub holds it and pays the owner (Super Admin →
/// Payments → Pay owners), or refunds the user when the booking falls through.
/// </summary>
public class OwnerPayment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>"room", "service-advance" or "education-fee".</summary>
    public string Kind { get; set; } = "";
    /// <summary>The room booking, service booking or application it paid for. Null until a room booking is made.</summary>
    public Guid? RefId { get; set; }
    /// <summary>For a room: the booking request, kept until the payment is confirmed.</summary>
    public string? Payload { get; set; }
    public Guid BusinessId { get; set; }
    /// <summary>Who paid.</summary>
    public Guid AccountId { get; set; }
    /// <summary>"Advance — Bed 2, Sunrise PG". What the line says everywhere.</summary>
    public string Title { get; set; } = "";
    /// <summary>In rupees.</summary>
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "INR";
    public string? OrderId { get; set; }
    public string? PaymentRef { get; set; }
    public string? Signature { get; set; }
    public EstateHub.Utility.Enums.SubscriptionPaymentStatus Status { get; set; } =
        EstateHub.Utility.Enums.SubscriptionPaymentStatus.Created;
    public string? FailureReason { get; set; }
    public DateTimeOffset? PaidAt { get; set; }

    /// <summary>"owed" (CorHub still holds it), "sent" (paid to the owner), "refunded".</summary>
    public string Payout { get; set; } = "owed";
    /// <summary>The UPI / bank reference of the payout, or Razorpay's refund id.</summary>
    public string? PayoutRef { get; set; }
    public DateTimeOffset? PayoutAt { get; set; }
    public Guid? PayoutBy { get; set; }
    /// <summary>Why it is held: the booking could not be made after paying, and so on.</summary>
    public string? Problem { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/* ======================== plan prices in other countries ====================== */

/// <summary>
/// The Super Admin's own price for a plan in one country. Without a row the
/// price there is the rupee price at the country's exchange rate.
/// </summary>
public class PlanCountryPrice
{
    public Guid PlanId { get; set; }
    public string CountryId { get; set; } = "";
    /// <summary>In the currency the country is charged in.</summary>
    public decimal Price { get; set; }
    public decimal? WasPrice { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/* ============================ platform settings =========================== */

/// <summary>
/// A single platform-wide switch, keyed by name. Used for the Super Admin's
/// service-group controls; a key/value row keeps new switches from needing a
/// migration each time.
/// </summary>
public class PlatformSetting
{
    /// <summary>e.g. "group.education.enabled".</summary>
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? UpdatedBy { get; set; }
}

/* ================================ expenses =============================== */

/// <summary>
/// Money a business spent, recorded by the owner. Needed for the expenditure
/// side of the owner dashboard — nothing else in the model knows about costs.
/// </summary>
public class Expense
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }
    /// <summary>Free text: "Advertising", "Staff", "Fuel", "Materials".</summary>
    public string Category { get; set; } = "";
    public string? Note { get; set; }
    public decimal Amount { get; set; }
    public DateOnly SpentOn { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Business? Business { get; set; }
}

/* ================================= billing =============================== */

/// <summary>
/// A bill the owner raises against a customer. The total is the sum of its
/// lines; what has actually been paid is the sum of its payments. The balance
/// is never stored — it is always total minus payments, so a bill and its
/// receipts can never drift apart.
/// </summary>
public class Invoice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }

    /// <summary>Sequential per business: EH-0001, EH-0002. Shown to customers.</summary>
    public string Number { get; set; } = "";

    public string CustomerName { get; set; } = "";
    /// <summary>Where the invoice is sent on WhatsApp. Digits and +, no spaces.</summary>
    public string CustomerPhone { get; set; } = "";
    public string? CustomerEmail { get; set; }
    public string? CustomerAddress { get; set; }

    /// <summary>Set when the bill was raised off an enquiry.</summary>
    public Guid? LeadRecipientId { get; set; }
    /// <summary>Set when the bill was raised against a property.</summary>
    public Guid? PropertyId { get; set; }
    /// <summary>Set when the bill is a bed's rent — a PG or hostel month.</summary>
    public Guid? RoomId { get; set; }
    public long? BedId { get; set; }

    public string? Note { get; set; }
    public DateOnly IssuedOn { get; set; }
    public DateOnly? DueOn { get; set; }

    /// <summary>Percentage, 0 when the business is not registered for GST.</summary>
    public decimal TaxPercent { get; set; }
    /// <summary>A flat discount off the line total, in rupees.</summary>
    public decimal Discount { get; set; }

    public InvoiceStatus Status { get; set; } = InvoiceStatus.Open;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Business? Business { get; set; }
    public List<InvoiceLine> Lines { get; set; } = [];
    public List<Payment> Payments { get; set; } = [];
}

/// <summary>One thing being charged for.</summary>
public class InvoiceLine
{
    public long Id { get; set; }
    public Guid InvoiceId { get; set; }

    public string Description { get; set; } = "";
    public decimal Quantity { get; set; } = 1;
    /// <summary>"visit", "hour", "sq.ft", "month" — free text, shown as-is.</summary>
    public string? Unit { get; set; }
    public decimal Rate { get; set; }
    public int SortOrder { get; set; }

    public Invoice? Invoice { get; set; }
}

/// <summary>
/// Money actually received against a bill. Part payments are the normal case,
/// so there is a row per receipt rather than a single "paid" flag.
/// </summary>
public class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InvoiceId { get; set; }

    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    /// <summary>UPI transaction reference, or whatever the owner wants to note.</summary>
    public string? Reference { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Invoice? Invoice { get; set; }
}

/* ================================== media ================================ */

/// <summary>
/// A file somebody uploaded — a listing photograph, a work photo, a document.
///
/// The bytes live on disk under wwwroot/uploads and only the path is stored,
/// so the database stays small and the browser can fetch an image straight
/// from a URL instead of pulling a base64 blob through an API call.
/// </summary>
public class MediaFile
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>"listing", "property", "business" or "document".</summary>
    public string Kind { get; set; } = "";

    /// <summary>The business the file belongs to, when it belongs to one.</summary>
    public Guid? BusinessId { get; set; }
    public Guid? UploadedBy { get; set; }

    /// <summary>What the file was called when it was picked.</summary>
    public string OriginalName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long ByteSize { get; set; }

    /// <summary>Path on disk, relative to the web root.</summary>
    public string StoragePath { get; set; } = "";

    /// <summary>What the browser asks for: /uploads/listing/2026/09/{id}.jpg</summary>
    public string Url { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Business? Business { get; set; }
}

/// <summary>
/// The bytes of an uploaded file, kept in the database as well as on disk.
///
/// The folder under wwwroot/uploads belongs to one machine: it is not there
/// on a second copy of the API pointed at the same database, and a fresh
/// deployment can replace it. A photograph that exists only there disappears
/// from every listing the day that happens. With the bytes here as well, a
/// file the disk has lost is served from the database and written back.
///
/// Its own table rather than a column on <see cref="MediaFile"/>, so that
/// listing a business's uploads never drags megabytes of pictures with it.
/// </summary>
public class MediaBlob
{
    /// <summary>The <see cref="MediaFile"/> this is the content of.</summary>
    public Guid MediaId { get; set; }
    public byte[] Content { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/* ================================= messages ============================== */

/// <summary>
/// A conversation between a customer and a business about one listing.
///
/// This is not an enquiry. A lead is a requirement broadcast to every matching
/// business; this is one person writing to one business about one thing they
/// are already looking at — usually because the phone number did not answer.
///
/// One thread per customer phone number per listing, so a second message lands
/// under the first instead of starting a new notification.
/// </summary>
public class MessageThread
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }

    /// <summary>Set when the conversation is about a property.</summary>
    public Guid? PropertyId { get; set; }
    /// <summary>Set when it is about a service listing.</summary>
    public Guid? ListingId { get; set; }
    /// <summary>Set when it is about a bed in a shared room.</summary>
    public Guid? RoomId { get; set; }

    /// <summary>Null when the sender was not signed in.</summary>
    public Guid? CustomerId { get; set; }
    public string CustomerName { get; set; } = "";

    /// <summary>As they typed it, so the owner can call it back.</summary>
    public string CustomerPhone { get; set; } = "";

    /// <summary>
    /// The last ten digits of that number. Someone who writes once as
    /// "+91 90000 77788" and again as "9000077788" is the same person, and
    /// splitting them into two conversations would double the notifications
    /// and hide half of what they said.
    /// </summary>
    public string CustomerPhoneKey { get; set; } = "";

    public string? CustomerEmail { get; set; }

    /// <summary>The last message's time, so the inbox sorts without a join.</summary>
    public DateTimeOffset LastMessageAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Business? Business { get; set; }
    public Property? Property { get; set; }
    public ServiceListing? Listing { get; set; }
    public RoomListing? Room { get; set; }
    public List<Message> Messages { get; set; } = [];
}

public class Message
{
    public long Id { get; set; }
    public Guid ThreadId { get; set; }

    /// <summary>True when the owner wrote it, false when the customer did.</summary>
    public bool FromOwner { get; set; }
    public string Body { get; set; } = "";

    /// <summary>
    /// When the other side read it. Null means unread — that is what the
    /// notification badge counts.
    /// </summary>
    public DateTimeOffset? ReadAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public MessageThread? Thread { get; set; }
}

/* ============================== room sharing ============================= */

/// <summary>
/// A room let by the bed — a PG, a hostel room, a bed in a shared flat.
///
/// This is neither a property nor a service. A property is let whole; a
/// service is work done. Here the thing being let is one bed out of several,
/// so availability is counted per bed and the listing stays up while some are
/// still free. That is the whole point: "three beds, two taken, one going".
/// </summary>
public class RoomListing : IModerated
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }

    public string Title { get; set; } = "";

    /// <summary>
    /// The building this room is in — "Sai Boys Hostel". Several rooms in one
    /// hostel share it, which is what groups them on screen.
    /// </summary>
    public string? PropertyName { get; set; }

    public RoomType RoomType { get; set; } = RoomType.Pg;
    public GenderPolicy Gender { get; set; } = GenderPolicy.Anyone;

    public string CityId { get; set; } = "";
    public string? Locality { get; set; }
    public string? Address { get; set; }

    /// <summary>The pin the owner dropped on the map. Absent on older rooms.</summary>
    public decimal? Lat { get; set; }
    public decimal? Lng { get; set; }

    /// <summary>Rupees per bed per month. Beds may override it.</summary>
    public decimal RentPerBed { get; set; }
    public decimal? Deposit { get; set; }
    /// <summary>How much notice a tenant has to give, in days.</summary>
    public short? NoticeDays { get; set; }

    public bool MealsIncluded { get; set; }
    public string? Description { get; set; }
    /// <summary>House rules — curfew, guests, smoking.</summary>
    public string? Rules { get; set; }

    public ModerationStatus Status { get; set; } = ModerationStatus.Pending;

    /// <summary>
    /// The moderation decision, denormalised onto the row. The full history is
    /// in <see cref="ModerationEvent"/>; these three answer "where does this
    /// room stand and why" without a correlated lookup on every list read.
    /// </summary>
    public DateTimeOffset? ReviewedAt { get; set; }
    public Guid? ReviewedBy { get; set; }
    /// <summary>Set only on Rejected. The owner is shown this verbatim.</summary>
    public string? RejectionReason { get; set; }

    /// <summary>Live or Removed. A room is not sold or rented as a whole.</summary>
    public ListingState State { get; set; } = ListingState.Live;
    public DateTimeOffset? StateChangedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Business? Business { get; set; }
    public City? City { get; set; }
    public List<RoomBed> Beds { get; set; } = [];
    public List<RoomAmenity> Amenities { get; set; } = [];
    public List<RoomImage> Images { get; set; } = [];
}

/// <summary>
/// One bed. Named rather than merely counted, so an owner can say which one
/// is free and a tenant knows what they are asking about.
/// </summary>
public class RoomBed
{
    public long Id { get; set; }
    public Guid RoomListingId { get; set; }

    /// <summary>"Bed 1", "Upper bunk, window side".</summary>
    public string Label { get; set; } = "";
    public BedStatus Status { get; set; } = BedStatus.Available;

    /// <summary>Set when the bed is taken. First name only is plenty.</summary>
    public string? OccupantName { get; set; }
    /// <summary>
    /// Where the rent bill is sent. Kept against the bed rather than a tenant
    /// record because a bed is what the owner actually thinks in.
    /// </summary>
    public string? OccupantPhone { get; set; }
    public DateOnly? OccupiedFrom { get; set; }
    /// <summary>When a taken bed is expected back. Null means no date given.</summary>
    public DateOnly? AvailableFrom { get; set; }

    /// <summary>Overrides the room's rent — an upper bunk often costs less.</summary>
    public decimal? Rent { get; set; }

    public int SortOrder { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public RoomListing? Room { get; set; }
}

public class RoomAmenity
{
    public long Id { get; set; }
    public Guid RoomListingId { get; set; }
    public string Amenity { get; set; } = "";

    public RoomListing? Room { get; set; }
}

public class RoomImage
{
    public long Id { get; set; }
    public Guid RoomListingId { get; set; }
    public Guid? MediaId { get; set; }
    public string Url { get; set; } = "";
    /// <summary>Zero is the cover.</summary>
    public int SortOrder { get; set; }

    public RoomListing? Room { get; set; }
}

/* ============================== room bookings ============================ */

/// <summary>
/// Where an owner takes money from their tenants: their own UPI ID, a UPI QR
/// code image, and bank account details. One row per business. Shown to a
/// user only while they are paying the advance for a booking.
/// </summary>
public class BusinessPayout
{
    public Guid BusinessId { get; set; }

    public string? UpiId { get; set; }
    /// <summary>The name the UPI app should show — usually the account holder.</summary>
    public string? UpiName { get; set; }
    /// <summary>The owner's own UPI QR image, root-relative under /uploads.</summary>
    public string? QrUrl { get; set; }

    public string? BankHolder { get; set; }
    public string? BankAccount { get; set; }
    public string? BankIfsc { get; set; }
    public string? BankName { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// One bed booked by one user, with the advance they paid straight to the
/// owner. The bed is held from the moment the payment is reported, so two
/// people cannot book it at once; the owner then confirms or rejects.
/// </summary>
public class RoomBooking
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RoomListingId { get; set; }
    public long BedId { get; set; }
    /// <summary>Copied so the booking still reads right if the bed is renamed or removed.</summary>
    public string BedLabel { get; set; } = "";
    public Guid BusinessId { get; set; }
    /// <summary>The user who booked.</summary>
    public Guid AccountId { get; set; }

    public string GuestName { get; set; } = "";
    public string GuestPhone { get; set; } = "";
    public DateOnly MoveInDate { get; set; }

    public decimal MonthlyRent { get; set; }
    public decimal AdvanceAmount { get; set; }

    public RoomBookingStatus Status { get; set; } = RoomBookingStatus.PaymentSubmitted;

    /// <summary>"upi" or "bank".</summary>
    public string PaymentMethod { get; set; } = "upi";
    /// <summary>The UPI transaction id or bank UTR the user reported.</summary>
    public string PaymentRef { get; set; } = "";

    /// <summary>Anything the user wanted to tell the owner.</summary>
    public string? Note { get; set; }
    /// <summary>The owner's reply — why it was rejected, or a welcome note.</summary>
    public string? OwnerNote { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DecidedAt { get; set; }

    public RoomListing? Room { get; set; }
}

/* ============================ contact requests =========================== */

/// <summary>
/// One user asking one business to let them through to a way of contacting it.
///
/// The owner's number is not published. A signed-in user asks for it, the owner
/// accepts or refuses, and both sides are told what happened. A grant covers
/// the whole business rather than the one listing that prompted it, so a user
/// who has been let through once does not have to ask again for the next room.
///
/// There is one row per business, requester and channel — a refused request is
/// reopened rather than piling up duplicates, which keeps the owner's queue
/// honest about how many people are actually waiting.
/// </summary>
public class ContactRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The business being asked.</summary>
    public Guid BusinessId { get; set; }

    /// <summary>The signed-in user asking. Requests are not open to visitors.</summary>
    public Guid RequesterId { get; set; }

    public ContactChannel Channel { get; set; }
    public ContactRequestStatus Status { get; set; } = ContactRequestStatus.Pending;

    /// <summary>What the user said when asking, if anything.</summary>
    public string? Message { get; set; }

    /// <summary>
    /// What the listing was called when they asked. Kept as text rather than a
    /// foreign key: the grant outlives the listing, and an owner reading the
    /// queue wants to know what prompted it even after that room is let.
    /// </summary>
    public string? Subject { get; set; }

    /// <summary>Why it was refused. The user is shown this.</summary>
    public string? RejectionReason { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>False until the owner has opened their queue — drives the badge.</summary>
    public bool SeenByOwner { get; set; }

    /// <summary>
    /// False from the moment a decision is made until the user has read it.
    /// This is the other half of "both sides get told".
    /// </summary>
    public bool SeenByRequester { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Business? Business { get; set; }
    public Account? Requester { get; set; }
}

/* =========================== subscription plans ========================== */

/// <summary>
/// One plan the Super Admin offers, to owners or to users.
///
/// This is the price list, not a subscription: nothing here records who is on
/// which plan. Defining what is for sale and recording who bought it are
/// separate jobs, and the first is useless if the second forces every price
/// change to reckon with live billing.
///
/// Plans are deactivated rather than deleted once anyone could have seen them,
/// so a price that was advertised stays readable afterwards.
/// </summary>
public class SubscriptionPlan
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public PlanAudience Audience { get; set; }

    /// <summary>"Starter", "Growth". What the buyer sees.</summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// A stable handle — "owner-growth" — for anything that has to name a plan
    /// without depending on wording that marketing will change.
    /// </summary>
    public string Code { get; set; } = "";

    /// <summary>One line under the name.</summary>
    public string? Tagline { get; set; }

    public decimal Price { get; set; }
    public BillingPeriod Period { get; set; }

    /// <summary>
    /// What it was before the discount, so a screen can strike it through.
    /// Null when there is nothing to compare against.
    /// </summary>
    public decimal? WasPrice { get; set; }

    /* ---------------------------- what it allows --------------------------- */

    /*
     * An owner plan sells two things: how many of the four trades the owner may
     * work in, and how much they may list in each. A user plan sells neither —
     * users reach everything — so these stay at their defaults there.
     *
     * Null means no limit. Zero means none allowed, which is a real answer: a
     * Home-only plan sets rooms to 0 rather than leaving it open.
     */

    /// <summary>
    /// How many of the four service types an owner on this plan may hold. The
    /// owner picks which ones, up to this many.
    /// </summary>
    public int MaxServiceTypes { get; set; }

    /// <summary>Advertised service listings. Null is unlimited.</summary>
    public int? MaxServiceListings { get; set; }

    /// <summary>Property listings — sites, houses, co-working. Null is unlimited.</summary>
    public int? MaxProperties { get; set; }

    /// <summary>Rooms let by the bed. Null is unlimited.</summary>
    public int? MaxRooms { get; set; }

    /// <summary>
    /// Which type of business an owner plan is sold to: "home", "education" or
    /// "services". Null is every owner. The Super Admin prices the three
    /// separately; an owner is shown the plans for their own type.
    /// </summary>
    public string? GroupId { get; set; }

    /// <summary>The one drawn larger on a pricing table. At most one per audience.</summary>
    public bool Highlighted { get; set; }

    /// <summary>Off keeps the row and its history but takes it off sale.</summary>
    public bool Active { get; set; } = true;

    /// <summary>Left to right on the pricing table, cheapest first by convention.</summary>
    public int SortOrder { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<SubscriptionPlanFeature> Features { get; set; } = [];
}

/// <summary>One bullet on a plan. Ordered, because a feature list is an argument.</summary>
public class SubscriptionPlanFeature
{
    public long Id { get; set; }
    public Guid PlanId { get; set; }
    public string Text { get; set; } = "";
    public int SortOrder { get; set; }

    public SubscriptionPlan? Plan { get; set; }
}

/* ========================= subscription payments ========================= */

/// <summary>
/// One attempt to pay for a plan.
///
/// Written before the person is sent to the gateway and updated when the
/// gateway answers, so an abandoned checkout leaves a row saying so rather than
/// leaving no trace at all. The row is also the only thing that connects a
/// gateway reference back to an account, which is what a webhook arriving
/// minutes later has to work from.
///
/// It records the attempt, never the entitlement: what an account may do is
/// <see cref="Subscription"/>, and keeping the two apart means a refund or a
/// duplicate charge is a payments problem rather than a subscriptions one.
///
/// Not to be confused with <see cref="Payment"/>, which is the owner's own
/// invoicing — money an owner receives from their customers.
/// </summary>
public class SubscriptionPayment
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid AccountId { get; set; }
    public Guid PlanId { get; set; }

    public SubscriptionPaymentChannel Channel { get; set; } =
        SubscriptionPaymentChannel.Razorpay;

    public SubscriptionPaymentStatus Status { get; set; } =
        SubscriptionPaymentStatus.Created;

    /// <summary>
    /// What it is worth in rupees. For a payment in another currency this is
    /// the rupee value at the time, so every report keeps adding up in rupees.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>The currency the buyer was charged in.</summary>
    public string Currency { get; set; } = "INR";

    /// <summary>What the buyer was charged, in <see cref="Currency"/>. Null for rupees.</summary>
    public decimal? ChargedAmount { get; set; }

    /// <summary>The country whose prices the buyer paid.</summary>
    public string? CountryId { get; set; }

    /// <summary>The gateway's order id — "order_xxx". How a webhook finds this row.</summary>
    public string? OrderId { get; set; }

    /// <summary>The gateway's payment id — "pay_xxx". Only once it has been paid.</summary>
    public string? PaymentRef { get; set; }

    /// <summary>
    /// The signature the browser handed back, kept as evidence of what was
    /// checked. It is verified before it is stored, never after.
    /// </summary>
    public string? Signature { get; set; }

    /// <summary>Why it failed, when it did.</summary>
    public string? FailureReason { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PaidAt { get; set; }

    /// <summary>
    /// When the Super Admin confirmed the money really is in their account.
    /// A direct payment that passed the automatic checks is Paid and its plan
    /// is on straight away, but stays unchecked (null) until then — so the
    /// ones still to tick off against the bank statement can be listed.
    /// </summary>
    public DateTimeOffset? CheckedAt { get; set; }

    /*
     * What the account's subscription looked like just before this payment
     * switched a plan on. Kept so "Not received" can put it back exactly —
     * a fake payment must not cost somebody the time they had already paid for.
     */
    public Guid? PrevPlanId { get; set; }
    public SubscriptionStatus? PrevStatus { get; set; }
    public DateTimeOffset? PrevStartedAt { get; set; }
    public DateTimeOffset? PrevEndsAt { get; set; }

    /*
     * The payment receipt (screenshot) the payer uploaded: where it is stored,
     * a fingerprint so the same image cannot be used twice, the amount read
     * from it, and the text read from it — kept so the Super Admin can see
     * exactly what the check was based on.
     */
    public string? ReceiptUrl { get; set; }
    public string? ReceiptHash { get; set; }
    public decimal? ReceiptAmount { get; set; }
    public string? ReceiptText { get; set; }

    public Account? Account { get; set; }
    public SubscriptionPlan? Plan { get; set; }
}

/// <summary>
/// One money-received line from the Super Admin's own bank statement,
/// uploaded so plan payments can be checked against what really arrived.
///
/// Only credits are kept. <see cref="Refs"/> holds every transaction id found
/// in the line (the 12-digit UPI id, or a NEFT / IMPS / RTGS UTR), space
/// separated. A line pays for at most one plan payment: once
/// <see cref="MatchedPaymentId"/> is set it can never be matched again.
/// </summary>
public class BankStatementLine
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// A fingerprint of the line (date, amount, narration, reference), so the
    /// same statement uploaded twice adds nothing the second time.
    /// </summary>
    public string LineKey { get; set; } = "";

    public DateOnly TxnDate { get; set; }
    public decimal Amount { get; set; }
    public string? Refs { get; set; }
    public string? Narration { get; set; }
    public string? FileName { get; set; }

    /// <summary>The plan payment this money was matched to. Null while unclaimed.</summary>
    public Guid? MatchedPaymentId { get; set; }

    /// <summary>Hidden by the Super Admin — money that is not for a plan (a personal transfer, say).</summary>
    public bool Ignored { get; set; }

    public DateTimeOffset UploadedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? UploadedBy { get; set; }
}

/* ============================== subscriptions ============================ */

/// <summary>
/// What one account is entitled to right now.
///
/// Every account gets one of these the moment it is created, trialing for
/// fifteen days with no plan attached. Choosing a plan moves it to Active;
/// running out moves it to Expired, which makes the account read-only rather
/// than deleting anything — somebody who lapses for a week and comes back
/// should find their listings where they left them.
///
/// One row per account. The history of what they paid belongs in billing, not
/// here; this answers only "what may this account do today".
/// </summary>
public class Subscription
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid AccountId { get; set; }

    /// <summary>Null while trialing — a trial is not a plan.</summary>
    public Guid? PlanId { get; set; }

    public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Trialing;

    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>When the free fifteen days run out. Kept after they do, as a record.</summary>
    public DateTimeOffset TrialEndsAt { get; set; }

    /// <summary>
    /// When the paid period runs out. Null on a free plan, which does not end.
    /// </summary>
    public DateTimeOffset? EndsAt { get; set; }

    /// <summary>
    /// The end date the "expires tomorrow" email was sent for, and the end date the
    /// "has expired" email was sent for. Each goes once per trial or plan; a renewal
    /// moves the end date, so the next period is warned again (27 Nov 2026).
    /// </summary>
    public DateTimeOffset? ExpiryWarnedFor { get; set; }
    public DateTimeOffset? ExpiredMailedFor { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Account? Account { get; set; }
    public SubscriptionPlan? Plan { get; set; }
}

/// <summary>
/// One of the four kinds of thing a business has chosen to trade in.
///
/// The plan says how many it may hold; this records which. Kept as rows rather
/// than flags on the business so the set can be read, counted and joined
/// without four columns that all mean the same kind of thing.
/// </summary>
public class BusinessServiceType
{
    public long Id { get; set; }
    public Guid BusinessId { get; set; }
    public OwnerServiceType Type { get; set; }

    public Business? Business { get; set; }
}

/* ============================== notifications ============================ */

/// <summary>
/// One browser that agreed to show this account's notifications — a laptop's
/// Chrome, a phone's home-screen app. The endpoint is the browser's own push
/// address; it belongs to whoever last signed in there, so a shared computer
/// follows the person using it rather than the first one who clicked Allow.
/// </summary>
public class PushSubscription
{
    public long Id { get; set; }
    public Guid AccountId { get; set; }
    public string Endpoint { get; set; } = "";
    public string P256dh { get; set; } = "";
    public string Auth { get; set; } = "";
    /// <summary>
    /// The city this browser is set to. A new listing is announced to the
    /// browsers looking at its city, so this belongs to the device rather than
    /// the account: the same person can browse Hyderabad on a laptop and
    /// Chennai on a phone. Null until a city has been chosen there.
    /// </summary>
    public string? CityId { get; set; }
    /// <summary>
    /// The website this browser subscribed on, e.g. https://corhub.cortracker360.com.
    /// The browser shows a notification under that site and opens that site on
    /// a click, so each copy of the API sends only to its own site's browsers.
    /// Null for a row written before this was kept, until that browser signs in again.
    /// </summary>
    public string? Origin { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Account? Account { get; set; }
}

/* ============================ service bookings =========================== */

/// <summary>
/// One service booked by one user for a day and a time — and, while the visit
/// is under way, where the person coming and the person waiting each are.
///
/// Only the latest position of each is held, never a trail, and both are
/// wiped when the booking is completed, rejected or cancelled. Where somebody
/// was is nobody's business once the job is done.
/// </summary>
public class ServiceBooking
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ListingId { get; set; }
    /// <summary>Copied, so the booking still reads right if the listing is renamed or deleted.</summary>
    public string ListingTitle { get; set; } = "";
    public Guid BusinessId { get; set; }
    /// <summary>The user who booked.</summary>
    public Guid AccountId { get; set; }

    public string CustomerName { get; set; } = "";
    public string CustomerPhone { get; set; } = "";

    /// <summary>Where the service is needed.</summary>
    public string Address { get; set; } = "";
    /// <summary>The pin for that address, when the user dropped one.</summary>
    public decimal? Lat { get; set; }
    public decimal? Lng { get; set; }

    public DateTimeOffset ScheduledAt { get; set; }

    public ServiceBookingStatus Status { get; set; } = ServiceBookingStatus.Requested;

    /// <summary>Anything the user wanted to tell the owner.</summary>
    public string? Note { get; set; }
    /// <summary>The owner's reply — why it was declined, or what to have ready.</summary>
    public string? OwnerNote { get; set; }

    /* ----------------------------- who is going ---------------------------- */

    public string? AgentName { get; set; }
    public string? AgentPhone { get; set; }

    /// <summary>
    /// The secret in the link the appointed person opens on their own phone.
    /// It is their whole access: this one job, until it ends or somebody else
    /// is appointed. Null when nobody is.
    /// </summary>
    public string? TrackToken { get; set; }

    /* ---------------------------- live positions --------------------------- */

    /// <summary>Where the person on the way last was.</summary>
    public decimal? AgentLat { get; set; }
    public decimal? AgentLng { get; set; }
    public DateTimeOffset? AgentAt { get; set; }

    /// <summary>Where the user last was — only if they chose to share it.</summary>
    public decimal? CustomerLat { get; set; }
    public decimal? CustomerLng { get; set; }
    public DateTimeOffset? CustomerAt { get; set; }

    /// <summary>When the day-before reminder went out, so it goes out once.</summary>
    public DateTimeOffset? ReminderSentAt { get; set; }

    /// <summary>When the customer was told "almost there", so they are told once.</summary>
    public DateTimeOffset? ArrivingNotifiedAt { get; set; }

    /// <summary>
    /// When somebody on the visit reached the customer — set by itself when
    /// their position comes within a hundred metres, or by a tap on "I have
    /// reached". Kept after the visit as a record.
    /// </summary>
    public DateTimeOffset? ReachedAt { get; set; }

    /* ------------------------------ education ----------------------------- */

    /*
     * A booking made with an education provider is the same thing as any
     * other — asked for, confirmed, reminded, completed — but it is not
     * always somebody travelling to the customer. These say what it is for
     * and where it happens. All are null on an ordinary service visit.
     */

    /// <summary>"visit" (campus visit), "demo" (demo class) or "counselling". Null is a service visit.</summary>
    public string? Purpose { get; set; }

    /// <summary>
    /// "customer" (somebody comes to the customer), "provider" (the customer
    /// goes to them), "phone" or "online". Null is "customer". Live tracking
    /// only makes sense for "customer".
    /// </summary>
    public string? Place { get; set; }

    public Guid? CourseId { get; set; }
    public string? CourseName { get; set; }
    public string? BatchName { get; set; }

    public string? StudentName { get; set; }
    public string? ParentName { get; set; }
    public int? Visitors { get; set; }

    /// <summary>For a session by phone or online: the link the provider added.</summary>
    public string? MeetingLink { get; set; }

    /// <summary>A different time the provider has offered, waiting on the customer's answer.</summary>
    public DateTimeOffset? ProposedAt { get; set; }
    public string? ProposedNote { get; set; }

    /* ------------------------------ the advance ---------------------------- */

    /// <summary>
    /// The advance the listing asked for when this was booked — copied, so a
    /// later change to the listing does not change what this customer owes.
    /// Null when the service had none.
    /// </summary>
    public decimal? AdvanceAmount { get; set; }
    /// <summary>"upi" or "bank". Set once the customer has paid.</summary>
    public string? AdvanceMethod { get; set; }
    /// <summary>The UPI transaction id or bank UTR the customer reported.</summary>
    public string? AdvanceRef { get; set; }
    /// <summary>The receipt screenshot they uploaded.</summary>
    public string? AdvanceReceiptUrl { get; set; }
    /// <summary>Its fingerprint, so one receipt cannot pay for two bookings.</summary>
    public string? AdvanceReceiptHash { get; set; }
    public DateTimeOffset? AdvancePaidAt { get; set; }
    /// <summary>The bill raised for the owner when the advance came in.</summary>
    public Guid? AdvanceInvoiceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/* ================================ the team =============================== */

/// <summary>
/// Somebody who goes out on a business's jobs — a technician, a packer, a
/// cook. Saved once by the owner, then picked for a visit instead of typed.
///
/// Not an account: these people have no reason to sign up. They are sent a
/// link for each visit they are put on, and that link is all they need.
/// </summary>
public class TeamMember
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Where their link is sent, and what the customer rings.</summary>
    public string? Phone { get; set; }
    /// <summary>What they do — "AC technician", "Driver". Shown to the customer.</summary>
    public string? Role { get; set; }
    /// <summary>Off keeps them on the list but out of the choices for new visits.</summary>
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// One person going on one booked visit, with the link they share their
/// position from and where they last were.
///
/// The name, phone and role are copied from the team list, so the record of
/// who went still reads right if that person is later renamed or removed.
/// </summary>
public class ServiceBookingMember
{
    public long Id { get; set; }
    public Guid BookingId { get; set; }
    /// <summary>The saved team member this is. Null for a name typed in by hand.</summary>
    public Guid? TeamMemberId { get; set; }

    public string Name { get; set; } = "";
    public string? Phone { get; set; }
    public string? Role { get; set; }

    /// <summary>The one the customer is told about, and shown first on the map.</summary>
    public bool IsLead { get; set; }

    /// <summary>
    /// The secret in this person's link: this one visit, until it ends or
    /// they are taken off it. Null once it has.
    /// </summary>
    public string? TrackToken { get; set; }

    /// <summary>Where they last were. Wiped when the visit ends.</summary>
    public decimal? Lat { get; set; }
    public decimal? Lng { get; set; }
    public DateTimeOffset? At { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
