using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// The three things CorHub asks Razorpay to do for payments to owners: open an
/// order, check a checkout signature, and refund a payment. Uses the same keys
/// as plan payments (Super Admin → Integrations).
/// </summary>
public sealed class RazorpayGateway(HttpClient http, RazorpayOptions options, ILogger<RazorpayGateway> log)
{
    public bool Configured => options.Configured;
    public string KeyId => options.KeyId;

    /// <summary>Opens an order. Returns its id, or the reason it could not be opened.</summary>
    public async Task<(string? OrderId, string? Error)> CreateOrderAsync(
        long amountMinor, string currency, string receipt, Dictionary<string, string> notes, CancellationToken ct)
    {
        if (!options.Configured)
        {
            return (null, "Online payments are not switched on yet. Ask CorHub to set them up.");
        }

        try
        {
            var response = await http.PostAsJsonAsync("orders", new
            {
                amount = amountMinor,
                currency,
                receipt,
                notes
            }, ct);
            var body = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                log.LogError("Razorpay order failed {Status}: {Body}", response.StatusCode, body);
                return (null, "The payment provider would not start that payment. Try again shortly.");
            }

            var id = JsonDocument.Parse(body).RootElement.TryGetProperty("id", out var v) ? v.GetString() : null;
            return string.IsNullOrWhiteSpace(id)
                ? (null, "The payment provider did not start that payment. Try again shortly.")
                : (id, null);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            log.LogError(e, "Razorpay order could not be created");
            return (null, "We could not reach the payment provider. Try again shortly.");
        }
    }

    /// <summary>True when the checkout's signature was made with CorHub's secret over these two ids.</summary>
    public bool Verify(string orderId, string paymentId, string signature)
    {
        if (string.IsNullOrWhiteSpace(options.KeySecret))
        {
            return false;
        }
        var mac = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(options.KeySecret), Encoding.UTF8.GetBytes($"{orderId}|{paymentId}"));
        var expected = Convert.ToHexString(mac).ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(signature ?? ""));
    }

    /// <summary>Refunds a payment in full. Returns Razorpay's refund id, or why it failed.</summary>
    public async Task<(string? RefundId, string? Error)> RefundAsync(string paymentId, CancellationToken ct)
    {
        if (!options.Configured)
        {
            return (null, "Online payments are not switched on, so nothing can be refunded from here.");
        }

        try
        {
            var response = await http.PostAsJsonAsync($"payments/{Uri.EscapeDataString(paymentId)}/refund", new { }, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                log.LogError("Razorpay refund failed {Status}: {Body}", response.StatusCode, body);
                var reason = TryReason(body);
                return (null, "Razorpay did not refund it" + (reason is null ? "." : $": {reason}"));
            }
            var id = JsonDocument.Parse(body).RootElement.TryGetProperty("id", out var v) ? v.GetString() : null;
            return (id ?? "refund", null);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            log.LogError(e, "Razorpay refund could not be sent");
            return (null, "We could not reach Razorpay. Try again shortly.");
        }
    }

    private static string? TryReason(string body)
    {
        try
        {
            var root = JsonDocument.Parse(body).RootElement;
            return root.TryGetProperty("error", out var e) && e.TryGetProperty("description", out var d)
                ? d.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
