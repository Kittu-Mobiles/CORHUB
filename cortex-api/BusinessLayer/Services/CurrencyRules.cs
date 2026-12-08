using System.Globalization;
using System.Text.Json;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Enums;
using Microsoft.Extensions.Logging;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Money in any currency: which ones Razorpay can charge, how each counts its
/// smallest unit, how a converted price is rounded, and how it is written.
///
/// Source for the list and the decimals: Razorpay's "Supported Currencies"
/// table (razorpay.com/docs/payments/international-payments, read 26 Nov 2026).
/// </summary>
public static class CurrencyRules
{
    public const string Base = "INR";

    /// <summary>What Razorpay can take an order in. Anything else is charged in US dollars.</summary>
    public static readonly HashSet<string> Razorpay = new(StringComparer.OrdinalIgnoreCase)
    {
        "AED","ALL","AMD","AUD","AWG","AZN","BAM","BBD","BDT","BGN","BHD","BIF","BMD","BND","BOB","BRL","BSD","BTN",
        "BWP","BZD","CAD","CHF","CLP","CNY","COP","CRC","CUP","CVE","CZK","DJF","DKK","DOP","DZD","EGP","ETB","EUR",
        "FJD","GBP","GHS","GIP","GMD","GNF","GTQ","GYD","HKD","HNL","HRK","HTG","HUF","IDR","ILS","INR","IQD","ISK",
        "JMD","JOD","JPY","KES","KGS","KHR","KMF","KRW","KWD","KYD","KZT","LAK","LKR","LRD","LSL","MAD","MDL","MGA",
        "MKD","MMK","MNT","MOP","MUR","MVR","MWK","MXN","MYR","MZN","NAD","NGN","NIO","NOK","NPR","NZD","OMR","PEN",
        "PGK","PHP","PKR","PLN","PYG","QAR","RON","RSD","RUB","RWF","SAR","SCR","SEK","SGD","SLL","SOS","SVC","SZL",
        "THB","TND","TRY","TTD","TWD","TZS","UAH","UGX","USD","UYU","UZS","VND","VUV","XAF","XCD","XOF","XPF","YER",
        "ZAR","ZMW",
    };

    /// <summary>Counted in whole units: 99 JPY is sent as 99.</summary>
    private static readonly HashSet<string> NoDecimals = new(StringComparer.OrdinalIgnoreCase)
    {
        "BIF","CLP","DJF","GNF","ISK","JPY","KMF","KRW","PYG","RWF","UGX","VND","VUV","XAF","XOF","XPF",
    };

    /// <summary>Counted in thousandths: 99.999 KWD is sent as 99999.</summary>
    private static readonly HashSet<string> ThreeDecimals = new(StringComparer.OrdinalIgnoreCase)
    {
        "BHD","IQD","JOD","KWD","OMR","TND",
    };

    private static readonly Dictionary<string, string> Symbols = new(StringComparer.OrdinalIgnoreCase)
    {
        ["INR"] = "₹", ["USD"] = "$", ["EUR"] = "€", ["GBP"] = "£", ["JPY"] = "¥",
        ["AUD"] = "A$", ["CAD"] = "C$", ["SGD"] = "S$", ["NZD"] = "NZ$", ["HKD"] = "HK$",
    };

    public static bool IsCode(string? code) =>
        code is { Length: 3 } && code.All(char.IsAsciiLetter);

    /// <summary>The currency a country is actually charged in.</summary>
    public static string ChargeCurrency(string? currency) =>
        currency is not null && Razorpay.Contains(currency) ? currency.ToUpperInvariant() : "USD";

    public static int Exponent(string currency) =>
        NoDecimals.Contains(currency) ? 0 : ThreeDecimals.Contains(currency) ? 3 : 2;

    /// <summary>The amount in the gateway's smallest unit (paise, cents, fils…).</summary>
    public static long MinorUnits(decimal amount, string currency)
    {
        var factor = (decimal)Math.Pow(10, Exponent(currency));
        return (long)decimal.Round(amount * factor, 0, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// A converted price, made to look like a price: $5.98 → $5.99, $16.77 →
    /// $16.99, AED 112.3 → AED 113, ¥879 → ¥880. Always rounds up, so a
    /// converted price is never below the rupee price it came from.
    /// </summary>
    public static decimal Nice(decimal value, string currency)
    {
        if (value <= 0)
        {
            return 0;
        }
        if (Exponent(currency) == 0)
        {
            return value < 100 ? Math.Ceiling(value) : Math.Ceiling(value / 10m) * 10m;
        }
        if (value < 100)
        {
            var whole = Math.Ceiling(value);
            return whole - 0.01m >= value ? whole - 0.01m : whole + 0.99m;
        }
        return Math.Ceiling(value);
    }

    /// <summary>"$5.99", "AED 21.99", "₹499".</summary>
    public static string Money(decimal amount, string currency)
    {
        var whole = amount == decimal.Truncate(amount) || Exponent(currency) == 0 || currency == Base;
        var number = amount.ToString(whole ? "N0" : "N2", CultureInfo.InvariantCulture);
        return Symbols.TryGetValue(currency, out var s) ? s + number : $"{currency.ToUpperInvariant()} {number}";
    }

    /// <summary>"$5.99 a month", "Free".</summary>
    public static string PriceLabel(decimal price, BillingPeriod period, string currency) => period switch
    {
        BillingPeriod.Free => "Free",
        BillingPeriod.Monthly => $"{Money(price, currency)} a month",
        BillingPeriod.Quarterly => $"{Money(price, currency)} a quarter",
        BillingPeriod.Yearly => $"{Money(price, currency)} a year",
        BillingPeriod.OneTime => $"{Money(price, currency)} once",
        _ => Money(price, currency)
    };
}

/// <summary>A plan's price in one country.</summary>
public sealed record LocalPrice(
    string CountryId,
    string CountryName,
    string Currency,
    decimal Price,
    decimal? WasPrice,
    bool Manual,
    /// <summary>How many rupees that price is worth, for the reports.</summary>
    decimal PriceInInr);

/// <summary>
/// A plan's price in another country: the Super Admin's own figure when one is
/// set, otherwise the rupee price at the country's exchange rate, rounded.
/// Null means the country pays in rupees, or has no rate yet.
/// </summary>
public static class PlanPricing
{
    public static LocalPrice? For(SubscriptionPlan plan, Country country, PlanCountryPrice? manual)
    {
        var currency = country.Currency?.ToUpperInvariant();
        if (currency is null || currency == CurrencyRules.Base)
        {
            return null;
        }

        var charge = CurrencyRules.ChargeCurrency(currency);
        var rate = country.RateFromInr is > 0 ? country.RateFromInr : null;

        if (manual is not null)
        {
            var inr = rate is { } r ? decimal.Round(manual.Price / r, 2) : plan.Price;
            return new LocalPrice(country.Id, country.Name, charge, manual.Price, manual.WasPrice, true, inr);
        }

        if (rate is null)
        {
            return null;
        }

        return new LocalPrice(
            country.Id,
            country.Name,
            charge,
            plan.Price <= 0 ? 0 : CurrencyRules.Nice(plan.Price * rate.Value, charge),
            plan.WasPrice is { } was ? CurrencyRules.Nice(was * rate.Value, charge) : null,
            false,
            plan.Price);
    }
}

/// <summary>
/// Today's exchange rates from rupees, from a free public service
/// (open.er-api.com, no key, nothing about the user is sent). Kept for six
/// hours. Asked only when a country is added, its currency changes, or the
/// Super Admin asks for today's rate — prices do not move on their own.
/// </summary>
public sealed class ExchangeRateService(ILogger<ExchangeRateService> log)
{
    private const string Url = "https://open.er-api.com/v6/latest/INR";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private Dictionary<string, decimal>? rates;
    private DateTimeOffset fetchedAt;
    private readonly SemaphoreSlim gate = new(1, 1);

    /// <summary>How many units of <paramref name="currency"/> one rupee buys, or null if unknown.</summary>
    public async Task<decimal?> RateAsync(string currency, bool fresh, CancellationToken ct)
    {
        if (string.Equals(currency, CurrencyRules.Base, StringComparison.OrdinalIgnoreCase))
        {
            return 1m;
        }

        await gate.WaitAsync(ct);
        try
        {
            if (fresh || rates is null || DateTimeOffset.UtcNow - fetchedAt > TimeSpan.FromHours(6))
            {
                await FetchAsync(ct);
            }
        }
        finally
        {
            gate.Release();
        }

        return rates is not null && rates.TryGetValue(currency.ToUpperInvariant(), out var r) && r > 0 ? r : null;
    }

    private async Task FetchAsync(CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(Url, ct));
            var root = doc.RootElement;
            if (root.TryGetProperty("result", out var result) && result.GetString() != "success")
            {
                log.LogWarning("Exchange rates not available: {Result}", result.GetString());
                return;
            }

            var next = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in root.GetProperty("rates").EnumerateObject())
            {
                if (p.Value.TryGetDecimal(out var v))
                {
                    next[p.Name] = v;
                }
            }
            rates = next;
            fetchedAt = DateTimeOffset.UtcNow;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            // The Super Admin can still type a rate by hand.
            log.LogWarning(ex, "Could not fetch exchange rates.");
        }
    }
}
