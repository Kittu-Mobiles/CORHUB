using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace EstateHub.BusinessLayer.Services;

/// <summary>What could be read off a payment receipt.</summary>
public sealed record ReceiptFacts(
    /// <summary>A best guess at the amount paid, or null when none could be read.</summary>
    decimal? Amount,
    /// <summary>Every amount-like number read, each also without its first character.</summary>
    IReadOnlyList<AmountReading> Readings,
    /// <summary>Every transaction id on it: 12-digit UPI UTRs and bank UTRs.</summary>
    IReadOnlyList<string> Ids,
    /// <summary>The payment date, when one could be read.</summary>
    DateOnly? Date,
    /// <summary>Words like "failed", "pending" or "declined" appear on it.</summary>
    bool LooksFailed,
    /// <summary>The text in lower case with all spaces removed, for looking for a UPI ID or name.</summary>
    string Squashed,
    /// <summary>The text in lower case, single-spaced.</summary>
    string Flat);

/// <summary>An amount as read, and the same with its first character dropped (a misread "₹").</summary>
public sealed record AmountReading(decimal AsRead, decimal? WithoutFirst);

/// <summary>
/// Reads the text of a payment receipt — a PhonePe, Google Pay, Paytm, BHIM
/// or bank app screenshot, turned into text by OCR on the payer's device.
///
/// OCR is not exact: it does not know the "₹" sign at all (it drops it or
/// reads it as "2", "z", "%" and so on), and a 0 can come out as an O. The
/// amount is therefore checked against the plan's exact price, allowing for
/// a misread sign in front of it — see <see cref="Shows"/>.
/// </summary>
public static partial class ReceiptReader
{
    /// <summary>
    /// Where the second, numbers-only reading starts in the text the payer's
    /// device sends (see receipt-reader.ts). That pass reads a copy of the
    /// image scaled so a big amount is normal-sized, with only digits allowed.
    /// </summary>
    public const string DigitsMark = "[digits]";

    public static ReceiptFacts Read(string? text)
    {
        var all = (text ?? "").Replace('\r', '\n');
        var at = all.IndexOf(DigitsMark, StringComparison.Ordinal);
        var raw = at < 0 ? all : all[..at];
        var numbers = at < 0 ? "" : all[(at + DigitsMark.Length)..];

        var flat = Spaces().Replace(raw.ToLowerInvariant(), " ").Trim();
        var squashed = Whitespace().Replace(flat, "");

        var readings = Readings(raw);
        readings.AddRange(NumberReadings(numbers));
        return new ReceiptFacts(
            Guess(readings),
            readings,
            Ids(all),
            Date(flat),
            FailedWords().IsMatch(flat),
            squashed,
            flat);
    }

    /* -------------------------------- amount -------------------------------- */

    /// <summary>
    /// True when the receipt shows exactly this amount (₹199 for a ₹199 plan).
    ///
    /// OCR does not know the "₹" sign: it drops it, or reads it as a digit or
    /// a letter stuck to the front of the amount ("₹199" → "199", "2199",
    /// "z199"). So each amount is also tried with its first character taken
    /// off. That can never make a smaller payment pass: taking a digit off
    /// the front only matches the price if the number was bigger to begin with.
    /// </summary>
    public static bool Shows(ReceiptFacts facts, decimal price) =>
        facts.Readings.Any(r => r.AsRead == price || r.WithoutFirst == price);

    private static List<AmountReading> Readings(string raw)
    {
        var found = new List<AmountReading>();

        // "₹399", "Rs. 399", "INR 399" — when the rupee sign survived.
        foreach (Match m in CurrencyAmount().Matches(raw))
        {
            if (Money(m.Groups[1].Value) is { } v)
            {
                found.Add(new AmountReading(v, null));
            }
        }

        // The amount sits at the end of its line in every UPI app ("Sai
        // Krishna ₹199", "XXXX4674 ₹199", or on a line of its own).
        foreach (var line in raw.Split('\n'))
        {
            var text = line.Trim();
            if (text.Length == 0 || DayMonthYear().IsMatch(text.ToLowerInvariant()) || NumericDate().IsMatch(text))
            {
                continue;
            }
            // Drop stray marks after the amount ("6001 v", "199 ~") and trailing punctuation.
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
            while (words.Count > 1 && !words[^1].Any(char.IsDigit) && words[^1].Length <= 2)
            {
                words.RemoveAt(words.Count - 1);
            }
            var last = TrailingJunk().Replace(words[^1], "");
            var m = LineEndAmount().Match(last);
            if (m.Success && Reading(m.Groups[1].Value) is { } r)
            {
                found.Add(r);
            }
        }

        // "Amount 399" / "Amount paid: 399.00".
        foreach (Match m in LabelledAmount().Matches(raw))
        {
            if (Money(m.Groups[1].Value) is { } v)
            {
                found.Add(new AmountReading(v, null));
            }
        }

        return found;
    }

    /// <summary>
    /// One amount-like word as a reading. A leading 2, 3, 4 or 7 may be the ₹
    /// sign misread as a digit ("₹199" → "2199"), so the reading also keeps
    /// the number without it — which only ever makes it smaller.
    /// </summary>
    private static AmountReading? Reading(string word)
    {
        var number = word.Replace(",", "");
        if (number.Split('.')[0].Length > 7 || Money(number) is not { } asRead)
        {
            return null;
        }
        var withoutFirst = number.Length >= 2 && "2347".Contains(number[0]) && char.IsDigit(number[1])
            ? Money(number[1..])
            : null;
        return new AmountReading(asRead, withoutFirst);
    }

    /// <summary>The numbers-only reading: each word that is a plain amount.</summary>
    private static IEnumerable<AmountReading> NumberReadings(string text) =>
        Whitespace().Split(text)
            .Select(w => w.Trim('.', ','))
            .Where(w => PlainAmount().IsMatch(w))
            .Select(Reading)
            .OfType<AmountReading>();

    /// <summary>
    /// A best guess at what was paid, for showing and for the record: the
    /// reading printed most often (PhonePe prints it twice); on a tie the
    /// smaller, so a misread never flatters a small payment.
    /// </summary>
    private static decimal? Guess(IReadOnlyList<AmountReading> readings) =>
        readings.Count == 0
            ? null
            : readings
                .Select(r => r.WithoutFirst is { } w && readings.Any(o => o.AsRead == w) ? w : r.AsRead)
                .GroupBy(v => v)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key)
                .First()
                .Key;

    private static decimal? Money(string s)
    {
        var clean = s.Replace(",", "").Trim();
        return decimal.TryParse(clean, NumberStyles.Number, CultureInfo.InvariantCulture, out var v)
               && v is > 0 and < 10_000_000
            ? Math.Round(v, 2)
            : null;
    }

    /* ------------------------------ transaction ids ------------------------------ */

    /// <summary>
    /// Ids with the usual OCR slips undone inside number-like words (O → 0,
    /// I / l / | → 1, S → 5, B → 8), then read the same way as a bank statement.
    /// </summary>
    private static IReadOnlyList<string> Ids(string raw)
    {
        var fixedText = NumberishWord().Replace(raw, m =>
        {
            var word = m.Value;
            var digits = word.Count(char.IsDigit);
            if (digits < 6)
            {
                return word;
            }
            var sb = new StringBuilder(word.Length);
            foreach (var ch in word)
            {
                sb.Append(ch switch
                {
                    'O' or 'o' or 'D' or 'Q' => '0',
                    'I' or 'l' or '|' or 'i' => '1',
                    'S' or 's' => '5',
                    'B' => '8',
                    'Z' or 'z' => '2',
                    _ => ch
                });
            }
            var mapped = sb.ToString();
            // Keep the original too: a bank UTR legitimately has letters in it.
            return mapped == word ? word : $"{word} {mapped}";
        });

        return BankStatementParser.Refs(fixedText);
    }

    /* --------------------------------- date --------------------------------- */

    private static readonly string[] Months =
        ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

    private static DateOnly? Date(string flat)
    {
        var m = DayMonthYear().Match(flat);
        if (m.Success && Build(m.Groups[3].Value, Month(m.Groups[2].Value), m.Groups[1].Value) is { } a)
        {
            return a;
        }

        m = MonthDayYear().Match(flat);
        if (m.Success && Build(m.Groups[3].Value, Month(m.Groups[1].Value), m.Groups[2].Value) is { } b)
        {
            return b;
        }

        m = NumericDate().Match(flat);
        if (m.Success && int.TryParse(m.Groups[2].Value, out var month)
            && Build(m.Groups[3].Value, month, m.Groups[1].Value) is { } c)
        {
            return c;
        }

        return null;
    }

    private static int Month(string name) =>
        Array.IndexOf(Months, name[..3].ToLowerInvariant()) + 1;

    private static DateOnly? Build(string year, int month, string day)
    {
        if (!int.TryParse(year, out var y) || !int.TryParse(day, out var d) || month is < 1 or > 12)
        {
            return null;
        }
        if (y < 100)
        {
            y += 2000;
        }
        if (y is < 2000 or > 2100 || d < 1 || d > DateTime.DaysInMonth(y, month))
        {
            return null;
        }
        return new DateOnly(y, month, d);
    }

    /* -------------------------------- patterns -------------------------------- */

    /// <summary>"₹399", "₹ 1,399.00", "Rs. 199", "INR 299" — and the rupee sign as OCR often misreads it.</summary>
    [GeneratedRegex(@"(?:₹|\brs\.?|\binr|%|€|¥|=)\s*([0-9][0-9,]*(?:\.[0-9]{1,2})?)(?![0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex CurrencyAmount();

    /// <summary>The last word of a line as an amount: digits, maybe one stray character (a misread ₹) in front.</summary>
    [GeneratedRegex(@"^[^\d\s]{0,2}(\d[\d,]*(?:\.\d{1,2})?)$")]
    private static partial Regex LineEndAmount();

    [GeneratedRegex(@"[.,:;'""’‘`)\]}|!]+$")]
    private static partial Regex TrailingJunk();

    [GeneratedRegex(@"^\d[\d,]*(?:\.\d{1,2})?$")]
    private static partial Regex PlainAmount();

    [GeneratedRegex(@"amount(?:\s*paid)?\s*[:\-]?\s*([0-9][0-9,]*(?:\.[0-9]{1,2})?)(?![0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex LabelledAmount();

    [GeneratedRegex(@"\b(failed|failure|declined|pending|processing|reversed|refunded|unsuccessful|cancelled)\b")]
    private static partial Regex FailedWords();

    [GeneratedRegex(@"[A-Za-z0-9|]{6,}")]
    private static partial Regex NumberishWord();

    /// <summary>"29 Sept 2026", "29 Sep, 2026", "29-Sep-26".</summary>
    [GeneratedRegex(@"\b(\d{1,2})[\s\-/]*(jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?[\s,\-/]*(\d{4}|\d{2})\b")]
    private static partial Regex DayMonthYear();

    /// <summary>"Sep 29, 2026".</summary>
    [GeneratedRegex(@"\b(jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?\s+(\d{1,2}),?\s+(\d{4})\b")]
    private static partial Regex MonthDayYear();

    /// <summary>"29/09/2026", "29-09-26" — day first, as in India.</summary>
    [GeneratedRegex(@"\b(\d{1,2})[/\-.](\d{1,2})[/\-.](\d{4}|\d{2})\b")]
    private static partial Regex NumericDate();

    [GeneratedRegex(@"[ \t\n]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
