using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// What an account is entitled to: the trial, the plan it is on, and the
/// limits that follow from it.
///
/// Separate from <see cref="ISubscriptionPlanService"/>, which is the price
/// list. That one says what is for sale; this one says what a given account
/// may do today.
/// </summary>
public interface ISubscriptionService
{
    /*
     * The free period a new account gets, in days, when the Super Admin has not
     * said otherwise.
     *
     * The two sides differ on purpose. An owner is being asked to move their
     * whole book across — photographs, prices, the lot — and needs long enough
     * to do it before judging the result. A customer can tell within a few days
     * whether there is anything here worth paying for.
     *
     * These are only the fallbacks. What actually happens is read from platform
     * settings, which the Super Admin controls — see
     * <see cref="TrialPolicyAsync"/>. A constant would mean a code change and a
     * deployment every time a promotion ran for a fortnight.
     */

    /// <summary>What an owner gets, unless the Super Admin has changed it.</summary>
    const int OwnerTrialDays = 3;

    /// <summary>What a customer gets, unless the Super Admin has changed it.</summary>
    const int UserTrialDays = 3;

    /// <summary>The longest trial the Super Admin may set. A year is generous.</summary>
    const int MaxTrialDays = 365;

    /// <summary>The default trial length for one role, before settings are read.</summary>
    static int TrialDaysFor(AccountRole role) =>
        role == AccountRole.User ? UserTrialDays : OwnerTrialDays;

    /// <summary>
    /// Gives a new account its trial. Called once, at registration. Safe to
    /// call again — an account that already has a subscription keeps it.
    /// </summary>
    Task StartTrialAsync(Guid accountId, CancellationToken ct);

    /// <summary>
    /// What this account may do today, with its usage counted so a screen can
    /// say "3 of 5". Also the one place a lapsed trial is noticed and written
    /// down, so nothing depends on a sweep having run.
    /// </summary>
    Task<EntitlementDto> ForAccountAsync(Guid accountId, CancellationToken ct);

    /// <summary>
    /// Puts an account on a plan. The plan has to suit its role. No payment is
    /// checked here: call it only once the money has been confirmed (Razorpay),
    /// or through <see cref="ChooseFreePlanAsync"/>.
    /// </summary>
    Task<Result<EntitlementDto>> SubscribeAsync(
        Guid accountId, Guid planId, CancellationToken ct);

    /// <summary>
    /// What the account holder may do for themselves: start a plan that costs
    /// nothing. A paid plan is refused — it goes on only through a payment.
    /// </summary>
    Task<Result<EntitlementDto>> ChooseFreePlanAsync(
        Guid accountId, Guid planId, CancellationToken ct);

    /// <summary>
    /// Stops the plan at the end of the period rather than immediately —
    /// somebody who has paid for the month keeps the month.
    /// </summary>
    Task<Result<EntitlementDto>> CancelAsync(Guid accountId, CancellationToken ct);

    /// <summary>
    /// Records which of the four trades an owner works in. Refused when it
    /// exceeds what their plan allows.
    /// </summary>
    Task<Result<EntitlementDto>> SetServiceTypesAsync(
        Guid accountId, List<string> types, CancellationToken ct);

    /// <summary>
    /// Whether this account may create or edit at all. False once the trial or
    /// the paid period has run out — the account goes read-only rather than
    /// losing anything.
    /// </summary>
    Task<bool> CanWriteAsync(Guid accountId, CancellationToken ct);

    /// <summary>
    /// Why a customer may not do something beyond browsing — message an owner,
    /// ask for their number, send an enquiry, book a room — or null when they
    /// may. A customer's free trial is for looking only; everything else needs
    /// a plan, bought or applied by the Super Admin. Owners and admins are
    /// never stopped here.
    /// </summary>
    Task<string?> UserBlockedFromActingAsync(Guid? accountId, CancellationToken ct);

    /*
     * An owner's business works in one type — Home, Education or Services —
     * and offers a handful of that type's services: 4 on the free trial, 6 on
     * a paid plan, no limit on Unlimited. A service is a catalogue category;
     * property for sale, property for rent and rooms each have one that stands
     * for them. Each check below answers with the reason, or null when it is
     * fine — and listing under a service not chosen yet chooses it, when it
     * is the right type and there is a place left. See OfferRules.
     */

    /// <summary>
    /// Adding a room. Covers the plan's own room quota as well as whether
    /// there is a place left for room sharing as a service.
    /// </summary>
    Task<string?> BlockedFromAddingAsync(
        Guid accountId, OwnerServiceType type, CancellationToken ct);

    /// <summary>
    /// Adding a service listing. A second listing for a service the owner
    /// already offers uses nothing new.
    /// </summary>
    Task<string?> BlockedFromAddingListingAsync(
        Guid accountId, long serviceId, CancellationToken ct);

    /// <summary>
    /// Adding a property, listed for "sale" or "rent". Selling and letting are
    /// one service each; the plan's own property quota is checked as well.
    /// </summary>
    Task<string?> BlockedFromAddingPropertyAsync(
        Guid accountId, string listing, CancellationToken ct);

    /// <summary>Editing a service listing so that it advertises a different service.</summary>
    Task<string?> BlockedFromSwitchingListingAsync(
        Guid accountId, Guid listingId, long serviceId, CancellationToken ct);

    /// <summary>Editing a property so that it moves between sale and rent.</summary>
    Task<string?> BlockedFromSwitchingPropertyAsync(
        Guid accountId, Guid propertyId, string listing, CancellationToken ct);

    /// <summary>
    /// Putting back a property, service listing or room that was taken down,
    /// which is offering it again. Anything not currently taken down passes.
    /// </summary>
    Task<string?> BlockedFromRelistingAsync(
        Guid accountId, ModeratedEntity kind, Guid id, CancellationToken ct);

    /* -------------------------------- trials ------------------------------- */

    /// <summary>
    /// What each side currently gets for free: how many days, and whether the
    /// free trial is running at all.
    /// </summary>
    Task<TrialPolicyDto> TrialPolicyAsync(CancellationToken ct);

    /// <summary>
    /// Changes one side's trial. Stopping it does not touch anybody already on
    /// one — a trial that has been given has been given — it only decides what
    /// the next person to register gets.
    /// </summary>
    Task<Result<TrialPolicyDto>> SetTrialAsync(
        string role, int days, bool enabled, CancellationToken ct);

    /* ------------------------------ Super Admin ---------------------------- */

    /// <summary>
    /// Both sides tallied by where they stand, and every plan with the number
    /// of accounts on it. The Super Admin's cards.
    /// </summary>
    Task<SubscriptionOverviewDto> OverviewAsync(CancellationToken ct);

    /// <summary>
    /// Who is subscribed to what. Optionally narrowed to one role, one status,
    /// or a name or email fragment.
    /// </summary>
    Task<IReadOnlyList<SubscriberDto>> SubscribersAsync(
        string? role, string? status, string? search, CancellationToken ct);

    /// <summary>
    /// Pushes one account's end date further out, by a number of days. Revives
    /// an account that had already lapsed.
    /// </summary>
    Task<Result<SubscriberDto>> ExtendAsync(Guid accountId, int days, CancellationToken ct);

    /// <summary>
    /// Puts an account on a plan by hand, for a payment taken outside the
    /// platform. Unlike <see cref="SubscribeAsync"/> this will use a plan that
    /// is no longer on sale, because honouring what somebody actually paid for
    /// matters more than whether it is still advertised.
    /// </summary>
    Task<Result<SubscriberDto>> ApplyPlanAsync(
        Guid accountId, Guid planId, int? months, CancellationToken ct);

    /// <summary>
    /// Ends an account's trial or plan now. The account drops to read-only until
    /// it is put on a plan again or given more days.
    /// </summary>
    Task<Result<SubscriberDto>> StopAsync(Guid accountId, CancellationToken ct);
}
