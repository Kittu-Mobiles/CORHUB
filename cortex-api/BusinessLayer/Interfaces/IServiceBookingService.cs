using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// Booking a service for a day and a time — a plumber on Tuesday at ten, the
/// packers on the first of the month — and following the visit as it happens.
///
/// A user books from a service's page; the owner confirms, and may appoint the
/// person who will go. That person opens a private link on their own phone,
/// which shares where they are while the page is open, and the user watches
/// them arrive. The user can share their own position back, so whoever is on
/// the way can find the door. Only the latest position of each is kept, and
/// both are wiped the moment the visit is over or called off.
/// </summary>
public interface IServiceBookingService
{
    /* --------------------------------- user -------------------------------- */

    Task<Result<ServiceBookingDto>> CreateAsync(
        Guid accountId, CreateServiceBookingRequest req, CancellationToken ct);

    /// <summary>A campus visit, a demo class or a counselling session with an education provider.</summary>
    Task<Result<ServiceBookingDto>> CreateEducationAsync(
        Guid accountId, CreateEducationBookingRequest req, CancellationToken ct);

    /// <summary>The customer's answer to a new time the provider offered.</summary>
    Task<Result<ServiceBookingDto>> AnswerRescheduleAsync(
        Guid accountId, Guid bookingId, bool accept, CancellationToken ct);

    Task<IReadOnlyList<ServiceBookingDto>> MineAsync(Guid accountId, CancellationToken ct);

    /// <summary>One of the user's own bookings, for the tracking screen.</summary>
    Task<Result<ServiceBookingDto>> GetAsync(Guid accountId, Guid bookingId, CancellationToken ct);

    /// <summary>Calls off a booking that has not started.</summary>
    Task<Result<ServiceBookingDto>> CancelAsync(Guid accountId, Guid bookingId, CancellationToken ct);

    /// <summary>
    /// The user's own position, shared by choice so the owner and whoever is
    /// coming can find them. Null coordinates stop sharing and forget it.
    /// </summary>
    Task<Result<ServiceBookingDto>> ShareLocationAsync(
        Guid accountId, Guid bookingId, decimal? lat, decimal? lng, CancellationToken ct);

    /* ------------------------------ the advance ---------------------------- */

    /// <summary>How much the advance is, and the owner's UPI / QR / bank details to pay it to.</summary>
    Task<Result<ServiceAdvanceInfoDto>> AdvanceInfoAsync(
        Guid accountId, Guid bookingId, CancellationToken ct);

    /// <summary>
    /// The customer has paid the owner directly and reports it: the
    /// transaction id and a screenshot of the receipt. The advance is marked
    /// paid and a bill for it is raised in the owner's books, already settled.
    /// </summary>
    /// <summary>What the advance is, if it can be paid now.</summary>
    Task<Result<OwnerChargeQuote>> AdvanceQuoteAsync(Guid accountId, Guid bookingId, CancellationToken ct);

    /// <summary>Marks the advance paid once Razorpay has confirmed it, and raises the owner's bill.</summary>
    Task<Result<ServiceBookingDto>> MarkAdvancePaidOnlineAsync(
        Guid accountId, Guid bookingId, string razorpayRef, CancellationToken ct);

    Task<Result<ServiceBookingDto>> PayAdvanceAsync(
        Guid accountId, Guid bookingId, string method, string reference,
        byte[] receipt, string fileName, string contentType, CancellationToken ct);

    /* --------------------------------- owner ------------------------------- */

    Task<IReadOnlyList<ServiceBookingDto>> ForBusinessAsync(Guid businessId, CancellationToken ct);

    Task<Result<ServiceBookingDto>> DecideAsync(
        Guid businessId, DecideServiceBookingRequest req, CancellationToken ct);

    /// <summary>Names the person who will go, and makes the private link they share their position from.</summary>
    Task<Result<ServiceBookingDto>> AssignAsync(
        Guid businessId, AssignVisitRequest req, CancellationToken ct);

    /// <summary>"ontheway", "reached" or "completed".</summary>
    Task<Result<ServiceBookingDto>> ProgressAsync(
        Guid businessId, Guid bookingId, string step, CancellationToken ct);

    /// <summary>Offers the customer a different day or time.</summary>
    Task<Result<ServiceBookingDto>> RescheduleAsync(
        Guid businessId, RescheduleBookingRequest req, CancellationToken ct);

    /// <summary>Adds, changes or clears the link for a session held online or by phone.</summary>
    Task<Result<ServiceBookingDto>> SetMeetingLinkAsync(
        Guid businessId, Guid bookingId, string? link, CancellationToken ct);

    /* ------------------------- the person on the way ----------------------- */

    /*
     * No account: the appointed person may be a hired hand with no reason to
     * sign up. The link's token is the whole of their access, it reaches this
     * one job only, and it stops working once the job is done.
     */

    Task<Result<VisitJobDto>> JobAsync(string token, CancellationToken ct);

    Task<Result<VisitJobDto>> JobLocationAsync(
        string token, decimal lat, decimal lng, CancellationToken ct);

    Task<Result<VisitJobDto>> JobProgressAsync(string token, string step, CancellationToken ct);
}
