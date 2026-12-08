namespace EstateHub.Utility.Enums;

/// <summary>
/// These mirror the string unions in the Angular app one for one. They are
/// persisted as strings rather than ints so the database stays readable and a
/// new member can never silently reinterpret existing rows.
/// </summary>
public enum AccountRole
{
    SuperAdmin,
    Owner,
    User
}

public enum ModerationStatus
{
    Pending,
    Approved,
    Rejected
}

public enum PropertyCategory
{
    Site,
    House,
    Coworking
}

public enum ListingType
{
    Rent,
    Sale
}

public enum AreaUnit
{
    SqFt,
    SqYd,
    Acres
}

public enum PriceType
{
    Fixed,
    From,
    Quote
}

public enum LeadStatus
{
    New,
    Contacted,
    Quoted,
    Won,
    Lost
}

public enum LeadUrgency
{
    Immediately,
    ThisWeek,
    ThisMonth,
    Planning
}

/// <summary>Where an enquiry was raised from.</summary>
public enum LeadOrigin
{
    Category,
    ServiceListing,
    Property
}

public enum Weekday
{
    Mon,
    Tue,
    Wed,
    Thu,
    Fri,
    Sat,
    Sun
}

public enum ModeratedEntity
{
    Property,
    ServiceListing,
    Business,
    Room
}

/// <summary>
/// Where a listing is in its life, independent of moderation. A property can
/// be Approved (moderation) and Sold (state) at the same time — the two answer
/// different questions, so they are separate columns.
/// </summary>
public enum ListingState
{
    /// <summary>On the market and visible to users.</summary>
    Live,
    Sold,
    Rented,
    /// <summary>Taken down by the owner. Kept, not deleted.</summary>
    Removed
}

/// <summary>
/// Where a bill stands. Draft is the owner's own working copy; everything else
/// follows from what has been paid, so it is recomputed on every write rather
/// than set by hand.
/// </summary>
public enum InvoiceStatus
{
    /// <summary>Being put together. Not yet given to the customer.</summary>
    Draft,
    /// <summary>Issued, nothing paid yet.</summary>
    Open,
    /// <summary>Some money in, a balance still due.</summary>
    PartlyPaid,
    Paid,
    /// <summary>Written off by the owner.</summary>
    Cancelled
}

/// <summary>How the customer actually handed the money over.</summary>
public enum PaymentMethod
{
    Upi,
    Cash,
    BankTransfer,
    Card,
    Cheque
}

/* ============================== room sharing ============================= */

/// <summary>What kind of shared accommodation a listing is.</summary>
public enum RoomType
{
    /// <summary>Paying guest — a room in a run house, usually with meals.</summary>
    Pg,
    Hostel,
    /// <summary>A room in a flat shared with other tenants.</summary>
    SharedFlat,
    /// <summary>A whole room to one person, in a shared property.</summary>
    PrivateRoom
}

/// <summary>Who the beds are for. Most Indian PGs are one or the other.</summary>
public enum GenderPolicy
{
    Anyone,
    Men,
    Women
}

/// <summary>
/// Where one bed stands. Reserved is the middle state that matters — a bed
/// somebody has committed to but not moved into is neither free to book nor
/// honestly occupied.
/// </summary>
public enum BedStatus
{
    Available,
    Reserved,
    Occupied
}

/// <summary>
/// Where a room booking stands. The user pays the owner directly (UPI or bank)
/// and reports the transaction id; the owner checks their account and confirms.
/// </summary>
public enum RoomBookingStatus
{
    /// <summary>Advance paid, as the user says. The bed is held while the owner checks.</summary>
    PaymentSubmitted,

    /// <summary>The owner found the money. The bed is the user's.</summary>
    Confirmed,

    /// <summary>The owner could not find the money, or cannot take the booking. Bed freed.</summary>
    Rejected,

    /// <summary>The user called it off before the owner confirmed. Bed freed.</summary>
    Cancelled
}

/* ============================ contact requests =========================== */

/// <summary>
/// Which way of reaching an owner a user is asking to be let through to.
///
/// These are tracked separately because that is how the owner was asked to
/// see them. Be aware they are not independent secrets: a wa.me link contains
/// the number in the URL, so granting <see cref="Whatsapp"/> discloses the
/// same digits that <see cref="Phone"/> protects. Approving one and refusing
/// the other limits what the screen offers, not what the user can learn.
/// </summary>
public enum ContactChannel
{
    /// <summary>The owner's number, shown as text and as a tel: link.</summary>
    Phone,

    /// <summary>A wa.me deep link that opens WhatsApp with the owner.</summary>
    Whatsapp
}

/// <summary>Where one contact request stands.</summary>
public enum ContactRequestStatus
{
    Pending,
    Accepted,
    Rejected
}

/* =========================== subscription plans ========================== */

/// <summary>
/// Which side of the marketplace a plan is sold to. The two are priced and
/// worded differently — an owner is buying reach, a user is buying access —
/// so they are kept apart rather than filtered out of one list.
/// </summary>
public enum PlanAudience
{
    Owner,
    User
}

/// <summary>
/// What the price is charged for. <see cref="Free"/> is its own period rather
/// than a price of zero, because "free forever" and "₹0 this month" are
/// different promises and the screen has to be able to say which it means.
/// </summary>
public enum BillingPeriod
{
    Free,
    Monthly,
    Quarterly,
    Yearly,
    OneTime
}

/* ============================ owner service types ======================== */

/// <summary>
/// The four kinds of thing an owner can trade in. The first three are the
/// service catalogue's groups; rooms are their own feature, let by the bed,
/// which is why they are a type here rather than a category inside Home.
///
/// A plan says how many of these an owner may hold; the owner picks which.
/// </summary>
public enum OwnerServiceType
{
    Home,
    Education,
    Services,
    Rooms
}

/// <summary>Where one account's subscription stands.</summary>
public enum SubscriptionStatus
{
    /// <summary>The free days every new account gets. No plan chosen yet.</summary>
    Trialing,

    /// <summary>On a plan and paid up.</summary>
    Active,

    /// <summary>The trial or the paid period ran out. The account goes read-only.</summary>
    Expired,

    /// <summary>Stopped deliberately. Runs to the end of the period, then expires.</summary>
    Cancelled
}

/*
 * Subscription payments — money the platform takes for a plan.
 *
 * Deliberately named apart from PaymentMethod and the Payment entity, which are
 * the owner's own invoicing: money an owner receives from their customers. The
 * two have nothing to do with each other and must not be mistaken for one
 * another in a stack trace.
 */

/// <summary>Where the money came from.</summary>
public enum SubscriptionPaymentChannel
{
    /// <summary>Taken through the checkout and verified against the gateway.</summary>
    Razorpay,

    /// <summary>Taken outside the platform and recorded by the Super Admin.</summary>
    Manual,

    /// <summary>
    /// Sent straight to the Super Admin's UPI ID. The customer reports the
    /// transaction id; nothing is granted until the Super Admin has seen the
    /// money arrive.
    /// </summary>
    Upi,

    /// <summary>A NEFT/IMPS transfer to the Super Admin's bank, reported the same way.</summary>
    BankTransfer
}

/// <summary>How far a subscription payment got.</summary>
public enum SubscriptionPaymentStatus
{
    /// <summary>An order exists at the gateway. Nothing has been paid yet.</summary>
    Created,

    /// <summary>
    /// Paid, and the signature checked here. The only status that grants
    /// anything — a browser saying it went well is not one of these.
    /// </summary>
    Paid,

    /// <summary>The gateway reported a failure, or a signature did not match.</summary>
    Failed,

    /// <summary>
    /// A direct UPI or bank payment the customer says they made, waiting for
    /// the Super Admin to find it in their account. Grants nothing yet.
    /// </summary>
    Submitted,

    /// <summary>The Super Admin could not find that money. The reason is shown to the customer.</summary>
    Rejected
}

/* ============================ service bookings =========================== */

/// <summary>
/// Where a booked service visit stands. The user asks for a day and time; the
/// owner says yes or no; then somebody sets out, and the job gets done.
/// </summary>
public enum ServiceBookingStatus
{
    /// <summary>Asked for. Waiting on the owner.</summary>
    Requested,

    /// <summary>The owner said yes. Both sides are reminded the day before.</summary>
    Confirmed,

    /// <summary>Somebody has set out. The user can follow them on the map.</summary>
    OnTheWay,

    /// <summary>Done. Location sharing has stopped on both sides.</summary>
    Completed,

    /// <summary>The owner could not take it.</summary>
    Rejected,

    /// <summary>The user called it off.</summary>
    Cancelled
}
