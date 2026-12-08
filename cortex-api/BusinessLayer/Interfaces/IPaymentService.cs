using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// Taking money for a plan through Razorpay.
///
/// The rule this interface exists to enforce: a subscription is granted on
/// evidence the server produced, never on the browser reporting success. The
/// checkout runs in the customer's browser and its result reaches us through
/// the customer's own machine, so everything it hands back is a claim until a
/// signature computed from the shared secret agrees with it.
///
/// Two paths lead to the same place. <see cref="ConfirmAsync"/> is the fast
/// one: the checkout closes, the browser posts what it was given, the
/// signature is recomputed and the plan goes live while the person is still
/// looking at the screen. <see cref="HandleWebhookAsync"/> is the reliable one:
/// Razorpay tells the server directly, so a closed tab, a dropped connection
/// or a reload between paying and returning cannot lose a payment. Both are
/// idempotent, because in the ordinary case both will run.
/// </summary>
public interface IPaymentService
{
    /// <summary>
    /// Whether the gateway has been configured at all. False means the keys are
    /// missing, and the screens should say so rather than offering a checkout
    /// that cannot open.
    /// </summary>
    bool Configured { get; }

    /// <summary>
    /// Opens an order at the gateway and writes down that it was opened.
    ///
    /// The amount comes from the plan as it is stored, never from the caller:
    /// a price posted by a browser is a price somebody can edit.
    /// </summary>
    Task<Result<PaymentOrderDto>> CreateOrderAsync(
        Guid accountId, Guid planId, CancellationToken ct);

    /// <summary>
    /// The same, priced for one country's buyers and charged in its currency.
    /// The price is still worked out here, never taken from the browser — the
    /// browser only says which country's prices it is showing.
    /// </summary>
    Task<Result<PaymentOrderDto>> CreateOrderAsync(
        Guid accountId, Guid planId, string? countryId, CancellationToken ct);

    /// <summary>
    /// Checks what the checkout handed back and, if it holds up, puts the
    /// account on the plan. Safe to call twice with the same payment.
    /// </summary>
    Task<Result<EntitlementDto>> ConfirmAsync(
        Guid accountId, VerifyPaymentRequest req, CancellationToken ct);

    /// <summary>
    /// The same outcome reached from Razorpay's own callback, verified against
    /// the webhook secret over the exact bytes that were sent.
    /// </summary>
    /// <returns>A short line for the log, or the reason it was rejected.</returns>
    Task<Result<string>> HandleWebhookAsync(
        string rawBody, string? signature, CancellationToken ct);
}
