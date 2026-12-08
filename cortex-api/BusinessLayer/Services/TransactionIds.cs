using System.Text.RegularExpressions;

using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// The checks every UPI or bank transaction id goes through before it is
/// accepted as payment — for plans (paid to the Super Admin) and for room
/// advances (paid to an owner).
///
/// What these can prove: the id is shaped like a real one, it is not an
/// obvious made-up pattern, and it has never been used on CorHub before —
/// every payment gets a new id from the bank, so a repeat is always a copy.
///
/// What they cannot prove: that money actually moved. Only the bank knows
/// that, so the Super Admin still ticks each payment off against their bank
/// statement, and "Not received" undoes it.
/// </summary>
public static partial class TransactionIds
{
    /// <summary>
    /// Upper-case, with the spaces and dashes people copy out of a banking
    /// app removed. Null when nothing is left.
    /// </summary>
    public static string? Normalise(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }
        var s = new string(raw.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray()).ToUpperInvariant();
        return s.Length == 0 ? null : s;
    }

    /// <summary>
    /// Null when the id is shaped right for how it was paid, otherwise what to
    /// tell the payer. A UPI transaction id (UTR / RRN) is exactly 12 digits;
    /// a bank transfer's UTR is 12 to 22 letters and digits (IMPS 12, NEFT 16,
    /// RTGS 22).
    /// </summary>
    public static string? FormatProblem(string id, bool upi)
    {
        if (upi)
        {
            return UpiPattern().IsMatch(id)
                ? null
                : "A UPI transaction ID is exactly 12 digits. Open the payment in your UPI app "
                  + "(PhonePe, Google Pay, Paytm…) and copy the \"UPI transaction ID\" or \"UTR\".";
        }
        return BankPattern().IsMatch(id)
            ? null
            : "A bank transfer UTR is 12 to 22 letters and numbers. You will find it on the "
              + "NEFT / IMPS / RTGS receipt from your bank.";
    }

    /// <summary>
    /// True for ids nobody's bank would issue: one digit repeated
    /// ("111111111111") or a straight run ("123456789012", "987654321098").
    /// </summary>
    public static bool LooksMadeUp(string id)
    {
        if (id.Distinct().Count() <= 2)
        {
            return true;
        }
        if (!id.All(char.IsDigit))
        {
            return false;
        }
        bool Run(int step)
        {
            for (var i = 1; i < id.Length; i++)
            {
                if ((id[i - 1] - '0' + step + 10) % 10 != id[i] - '0')
                {
                    return false;
                }
            }
            return true;
        }
        return Run(1) || Run(-1);
    }

    /// <summary>
    /// True when this id is already on any payment in the database: a plan
    /// payment of any status (including ones marked not received) or a room
    /// booking advance. Compared case-insensitively, as SQL Server does.
    /// </summary>
    public static async Task<bool> AlreadyUsedAsync(EstateHubContext db, string id, CancellationToken ct) =>
        await db.SubscriptionPayments.AnyAsync(p => p.PaymentRef == id, ct)
        || await db.RoomBookings.AnyAsync(b => b.PaymentRef == id, ct)
        || await db.ServiceBookings.AnyAsync(b => b.AdvanceRef == id, ct)
        || await db.EducationApplications.AnyAsync(a => a.PayRef == id, ct);

    public const string UsedMessage =
        "This transaction ID has already been used for another payment, so it cannot be accepted. "
        + "Every payment gets its own new transaction ID — enter the one from this payment.";

    public const string MadeUpMessage =
        "That does not look like a real transaction ID. Copy it exactly from your payment app or bank receipt.";

    [GeneratedRegex(@"^\d{12}$")]
    private static partial Regex UpiPattern();

    [GeneratedRegex(@"^[A-Z0-9]{12,22}$")]
    private static partial Regex BankPattern();
}
