using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Where the Razorpay keys come from.
///
/// <see cref="KeySecret"/> and <see cref="WebhookSecret"/> are secrets in the
/// real sense: anyone holding them can forge a payment that this server would
/// accept. They belong in user-secrets locally and in the environment on a
/// deployed host — never in appsettings.json, and never sent to the browser.
/// </summary>
public class RazorpayOptions
{
    /// <summary>The publishable key. Public by design; it names the merchant.</summary>
    public string KeyId { get; set; } = "";

    /// <summary>Signs orders and verifies checkout signatures. Secret.</summary>
    public string KeySecret { get; set; } = "";

    /// <summary>Signs webhook bodies. A different secret, set in the dashboard.</summary>
    public string WebhookSecret { get; set; } = "";

    public string BaseUrl { get; set; } = "https://api.razorpay.com/v1/";

    /// <summary>False when the keys are missing, so the screens can say so.</summary>
    public bool Configured =>
        !string.IsNullOrWhiteSpace(KeyId) && !string.IsNullOrWhiteSpace(KeySecret);
}

/// <inheritdoc cref="IPaymentService"/>
public class RazorpayPaymentService(
    HttpClient http,
    EstateHubContext db,
    ISubscriptionService subscriptions,
    RazorpayOptions options,
    OwnerPaymentService ownerPayments,
    ILogger<RazorpayPaymentService> log) : IPaymentService
{
    public bool Configured => options.Configured;

    /* -------------------------------- opening ------------------------------ */

    public Task<Result<PaymentOrderDto>> CreateOrderAsync(
        Guid accountId, Guid planId, CancellationToken ct) =>
        CreateOrderAsync(accountId, planId, null, ct);

    public async Task<Result<PaymentOrderDto>> CreateOrderAsync(
        Guid accountId, Guid planId, string? countryId, CancellationToken ct)
    {
        if (!options.Configured)
        {
            return Result<PaymentOrderDto>.Invalid(
                "Card payments are not switched on yet. Ask the platform to set them up.");
        }

        var account = await db.Accounts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == accountId, ct);

        if (account is null)
        {
            return Result<PaymentOrderDto>.NotFound("That account no longer exists.");
        }

        var plan = await db.SubscriptionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == planId, ct);

        if (plan is null)
        {
            return Result<PaymentOrderDto>.NotFound("That plan no longer exists.");
        }
        if (!plan.Active)
        {
            return Result<PaymentOrderDto>.Invalid("That plan is not on sale.");
        }

        // A free plan has nothing to charge for, and sending a zero-rupee order
        // to a gateway is a way of failing rather than a way of subscribing.
        if (plan.Price <= 0)
        {
            return Result<PaymentOrderDto>.Invalid(
                "That plan is free — choose it directly rather than paying for it.");
        }

        // The audience still has to match, exactly as it does on the free path.
        var wanted = account.Role == AccountRole.Owner ? PlanAudience.Owner : PlanAudience.User;
        if (account.Role != AccountRole.SuperAdmin && plan.Audience != wanted)
        {
            return Result<PaymentOrderDto>.Invalid(
                $"That plan is for {plan.Audience.ToString().ToLowerInvariant()}s.");
        }
        // Nobody should pay for a plan priced for another type of business.
        if (account.Role == AccountRole.Owner
            && OfferRules.PlanProblem(plan, await OfferRules.TypeOfAccountAsync(db, account.Id, ct)) is { } wrongType)
        {
            return Result<PaymentOrderDto>.Invalid(wrongType);
        }

        // The buyer's country decides the currency and the price. The price is
        // worked out here from the plan and the country, never sent by the browser.
        var country = string.IsNullOrWhiteSpace(countryId)
            ? null
            : await db.Countries.AsNoTracking().FirstOrDefaultAsync(c => c.Id == countryId && c.IsActive, ct);
        var manual = country is null
            ? null
            : await db.PlanCountryPrices.AsNoTracking()
                .FirstOrDefaultAsync(m => m.PlanId == plan.Id && m.CountryId == country.Id, ct);
        var local = country is null ? null : PlanPricing.For(plan, country, manual);

        var currency = local?.Currency ?? CurrencyRules.Base;
        var charge = local?.Price ?? plan.Price;
        if (charge <= 0)
        {
            return Result<PaymentOrderDto>.Invalid("That plan has no price in your country yet.");
        }

        // Written before the gateway is asked, so the row exists no matter how
        // the next few seconds go. Its id is the receipt, which is what ties a
        // gateway order back to this platform. Amount is always the rupee
        // value, so the reports keep adding up in rupees.
        var payment = new SubscriptionPayment
        {
            AccountId = accountId,
            PlanId = plan.Id,
            Channel = SubscriptionPaymentChannel.Razorpay,
            Status = SubscriptionPaymentStatus.Created,
            Amount = local?.PriceInInr ?? plan.Price,
            Currency = currency,
            ChargedAmount = local is null ? null : charge,
            CountryId = country?.Id
        };

        db.SubscriptionPayments.Add(payment);
        await db.SaveChangesAsync(ct);

        // Paise. Razorpay counts in the smallest unit, and rounding here rather
        // than trusting a float keeps ₹219.00 from ever becoming 21899.
        // In the currency's smallest unit: paise, cents, fils — or whole yen.
        var paise = CurrencyRules.MinorUnits(charge, currency);

        try
        {
            var response = await http.PostAsJsonAsync("orders", new
            {
                amount = paise,
                currency,
                receipt = payment.Id.ToString(),
                notes = new
                {
                    accountId = accountId.ToString(),
                    planId = plan.Id.ToString(),
                    planName = plan.Name
                }
            }, ct);

            var body = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                payment.Status = SubscriptionPaymentStatus.Failed;
                payment.FailureReason = Trim($"Gateway refused the order: {(int)response.StatusCode}");
                payment.UpdatedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);

                // The body can carry the merchant's own configuration errors, so
                // it is logged but not shown — it is not the customer's problem.
                log.LogError("Razorpay order failed {Status}: {Body}", response.StatusCode, body);
                return Result<PaymentOrderDto>.Invalid(
                    "The payment provider would not start that payment. Try again shortly.");
            }

            var orderId = JsonDocument.Parse(body).RootElement.TryGetProperty("id", out var id)
                ? id.GetString()
                : null;

            if (string.IsNullOrWhiteSpace(orderId))
            {
                payment.Status = SubscriptionPaymentStatus.Failed;
                payment.FailureReason = "Gateway returned no order id.";
                payment.UpdatedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);
                return Result<PaymentOrderDto>.Invalid(
                    "The payment provider did not start that payment. Try again shortly.");
            }

            payment.OrderId = orderId;
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            return Result<PaymentOrderDto>.Success(new PaymentOrderDto(
                payment.Id,
                orderId,
                options.KeyId,
                paise,
                currency,
                plan.Name,
                CurrencyRules.PriceLabel(charge, plan.Period, currency),
                account.FullName,
                account.Email,
                account.Phone));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            payment.Status = SubscriptionPaymentStatus.Failed;
            payment.FailureReason = Trim("Could not reach the payment provider.");
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            log.LogError(e, "Razorpay order could not be created for {Account}", accountId);
            return Result<PaymentOrderDto>.Invalid(
                "We could not reach the payment provider. Try again shortly.");
        }
    }

    /* ------------------------------- confirming ---------------------------- */

    public async Task<Result<EntitlementDto>> ConfirmAsync(
        Guid accountId, VerifyPaymentRequest req, CancellationToken ct)
    {
        if (!options.Configured)
        {
            return Result<EntitlementDto>.Invalid("Card payments are not switched on.");
        }
        if (string.IsNullOrWhiteSpace(req.RazorpayOrderId)
            || string.IsNullOrWhiteSpace(req.RazorpayPaymentId)
            || string.IsNullOrWhiteSpace(req.RazorpaySignature))
        {
            return Result<EntitlementDto>.Invalid("That payment was not complete.");
        }

        var payment = await db.SubscriptionPayments
            .FirstOrDefaultAsync(p => p.OrderId == req.RazorpayOrderId, ct);

        if (payment is null)
        {
            return Result<EntitlementDto>.NotFound("We have no record of that payment.");
        }

        // Somebody else's order id is not a way into somebody else's plan.
        if (payment.AccountId != accountId)
        {
            log.LogWarning(
                "Account {Caller} tried to confirm order {Order}, which belongs to {Owner}",
                accountId, req.RazorpayOrderId, payment.AccountId);
            return Result<EntitlementDto>.Forbidden("That payment is not yours.");
        }

        // Already done. The webhook usually gets here first, and the browser
        // arriving second must not buy a second month.
        if (payment.Status == SubscriptionPaymentStatus.Paid)
        {
            return Result<EntitlementDto>.Success(
                await subscriptions.ForAccountAsync(accountId, ct));
        }

        // The whole point of the exercise: the signature is recomputed here,
        // from the secret, over the two ids the gateway itself issued.
        var expected = Sign($"{req.RazorpayOrderId}|{req.RazorpayPaymentId}", options.KeySecret);

        if (!FixedTimeEquals(expected, req.RazorpaySignature))
        {
            payment.Status = SubscriptionPaymentStatus.Failed;
            payment.FailureReason = "Signature did not match.";
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            log.LogWarning("Bad payment signature for order {Order}", req.RazorpayOrderId);
            return Result<EntitlementDto>.Invalid(
                "That payment could not be verified, so nothing has been changed. "
                + "If money has left your account, contact us and we will sort it out.");
        }

        return await GrantAsync(payment, req.RazorpayPaymentId, req.RazorpaySignature, ct);
    }

    /* -------------------------------- webhook ------------------------------ */

    public async Task<Result<string>> HandleWebhookAsync(
        string rawBody, string? signature, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.WebhookSecret))
        {
            // Refused rather than trusted. An unverifiable webhook is an open
            // door to anyone who can guess the URL.
            log.LogError("A Razorpay webhook arrived but no webhook secret is configured.");
            return Result<string>.Invalid("Webhooks are not configured.");
        }
        if (string.IsNullOrWhiteSpace(signature))
        {
            return Result<string>.Invalid("Unsigned.");
        }

        // Over the exact bytes that were sent. Re-serialising a parsed object
        // would change the whitespace and the signature would never match.
        var expected = Sign(rawBody, options.WebhookSecret);
        if (!FixedTimeEquals(expected, signature))
        {
            log.LogWarning("A Razorpay webhook arrived with a signature that did not match.");
            return Result<string>.Invalid("Signature did not match.");
        }

        string? orderId;
        string? paymentRef;
        string eventName;

        try
        {
            var root = JsonDocument.Parse(rawBody).RootElement;
            eventName = root.TryGetProperty("event", out var ev) ? ev.GetString() ?? "" : "";

            var entity = root
                .GetProperty("payload")
                .GetProperty("payment")
                .GetProperty("entity");

            orderId = entity.TryGetProperty("order_id", out var o) ? o.GetString() : null;
            paymentRef = entity.TryGetProperty("id", out var i) ? i.GetString() : null;
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or JsonException)
        {
            // Razorpay sends events we have not asked about. A shape we do not
            // recognise is not an error worth alarming anyone over.
            return Result<string>.Success("Ignored: not a payment event.");
        }

        if (eventName is not ("payment.captured" or "order.paid"))
        {
            return Result<string>.Success($"Ignored: {eventName}.");
        }
        if (string.IsNullOrWhiteSpace(orderId))
        {
            return Result<string>.Success("Ignored: no order id.");
        }

        var payment = await db.SubscriptionPayments.FirstOrDefaultAsync(p => p.OrderId == orderId, ct);
        if (payment is null)
        {
            // Not a plan: perhaps an advance or fee paid to an owner through CorHub.
            if (await ownerPayments.ApplyFromWebhookAsync(orderId, paymentRef, ct) is { } applied)
            {
                return Result<string>.Success(applied);
            }
            log.LogWarning("Webhook for order {Order}, which this platform did not open", orderId);
            return Result<string>.Success("Ignored: unknown order.");
        }
        if (payment.Status == SubscriptionPaymentStatus.Paid)
        {
            return Result<string>.Success("Already applied.");
        }

        var granted = await GrantAsync(payment, paymentRef, null, ct);

        return granted.Ok
            ? Result<string>.Success($"Applied {eventName} for {orderId}.")
            : Result<string>.Invalid(granted.Error ?? "Could not apply.");
    }

    /* -------------------------------- granting ----------------------------- */

    /// <summary>
    /// Marks a verified payment paid and puts the account on the plan.
    ///
    /// The subscription is written by <see cref="ISubscriptionService"/> rather
    /// than here, so a plan bought with a card and a plan chosen on a trial end
    /// up with exactly the same dates and the same rules about audience.
    /// </summary>
    private async Task<Result<EntitlementDto>> GrantAsync(
        SubscriptionPayment payment, string? paymentRef, string? signature, CancellationToken ct)
    {
        payment.Status = SubscriptionPaymentStatus.Paid;
        payment.PaymentRef = paymentRef;
        payment.Signature = signature;
        payment.FailureReason = null;
        payment.PaidAt = DateTimeOffset.UtcNow;
        payment.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        var result = await subscriptions.SubscribeAsync(payment.AccountId, payment.PlanId, ct);

        if (!result.Ok)
        {
            // The money is real even when the plan could not be applied — a plan
            // taken off sale between opening the checkout and paying, say. The
            // payment stays marked paid so it is not lost, and this is loud
            // enough to be picked up and put right by hand.
            log.LogError(
                "Payment {Payment} was verified but the plan could not be applied: {Error}",
                payment.Id, result.Error);

            return Result<EntitlementDto>.Invalid(
                "Your payment went through, but the plan could not be applied automatically. "
                + "We have a record of it — contact us and we will put it on straight away.");
        }

        return result;
    }

    /* -------------------------------- plumbing ----------------------------- */

    /// <summary>Lower-case hex HMAC-SHA256, which is the form Razorpay sends.</summary>
    private static string Sign(string payload, string secret)
    {
        var mac = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(mac).ToLowerInvariant();
    }

    /// <summary>
    /// Compared in constant time. An ordinary string comparison returns sooner
    /// for a signature that goes wrong early, and that difference is enough to
    /// guess a signature one character at a time.
    /// </summary>
    private static bool FixedTimeEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    private static string Trim(string s) => s.Length <= 300 ? s : s[..300];

    /// <summary>
    /// The same wording the rest of the platform uses, so a receipt and a
    /// pricing table cannot describe the same plan two different ways.
    /// </summary>
    private static string PriceLabel(SubscriptionPlan p) => p.Period switch
    {
        BillingPeriod.Free => "Free",
        BillingPeriod.Monthly => $"₹{p.Price:N0} a month",
        BillingPeriod.Quarterly => $"₹{p.Price:N0} a quarter",
        BillingPeriod.Yearly => $"₹{p.Price:N0} a year",
        BillingPeriod.OneTime => $"₹{p.Price:N0} once",
        _ => $"₹{p.Price:N0}"
    };

    /// <summary>
    /// Basic auth against the Razorpay API: the key id is the username and the
    /// secret is the password. Set once, where the client is registered.
    /// </summary>
    public static void Configure(HttpClient client, RazorpayOptions options)
    {
        client.BaseAddress = new Uri(options.BaseUrl);
        client.Timeout = TimeSpan.FromSeconds(20);

        if (!options.Configured)
        {
            return;
        }

        var basic = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{options.KeyId}:{options.KeySecret}"));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", basic);
    }
}
