using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace EstateHub.BusinessLayer.Services;

/// <summary>One money-received line read from a bank statement.</summary>
public sealed record StatementCredit(
    DateOnly Date,
    decimal Amount,
    string Narration,
    string Reference,
    IReadOnlyList<string> Refs,
    string Key);

/// <summary>What came out of a statement file: its credit lines, or why it could not be read.</summary>
public sealed record StatementRead(IReadOnlyList<StatementCredit> Credits, string? Error);

/// <summary>
/// Reads the statement a bank lets you download from internet banking — any
/// Indian bank, without being told which.
///
/// Understands Excel (.xlsx), CSV / tab-separated text, and the HTML tables
/// some banks save with an .xls name. It looks for the header row by its
/// words ("Date", "Narration", "Deposit" / "Credit", "Withdrawal", "Amount",
/// "Dr/Cr", "Ref No.") rather than by position, so a bank moving a column
/// does not break it. Only money coming in is kept.
///
/// From each line it pulls every transaction id: the 12-digit UPI / IMPS
/// reference and NEFT / RTGS UTRs, wherever they sit in the narration.
/// </summary>
public static partial class BankStatementParser
{
    public static StatementRead Read(byte[] bytes, string fileName)
    {
        if (bytes.Length < 4)
        {
            return Fail("The file is empty.");
        }
        if (bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F')
        {
            return Fail("PDF statements cannot be read. In your internet banking, download the statement "
                        + "as Excel (.xlsx) or CSV instead, and upload that.");
        }
        if (bytes[0] == 0xD0 && bytes[1] == 0xCF && bytes[2] == 0x11 && bytes[3] == 0xE0)
        {
            return Fail("This is an old-style Excel (.xls) file. Open it in Excel, choose Save As → "
                        + "Excel Workbook (.xlsx) or CSV, and upload that.");
        }

        List<List<List<string>>> tables;
        try
        {
            if (bytes[0] == 'P' && bytes[1] == 'K')
            {
                tables = ReadXlsx(bytes);
            }
            else
            {
                var text = Decode(bytes);
                tables = new List<List<List<string>>>
                {
                    text.TrimStart().StartsWith('<') ? ReadHtml(text) : ReadDelimited(text)
                };
            }
        }
        catch (Exception)
        {
            return Fail("That file could not be read. Download the statement again from internet banking "
                        + "as Excel (.xlsx) or CSV.");
        }

        foreach (var rows in tables)
        {
            for (var h = 0; h < Math.Min(rows.Count, 80); h++)
            {
                if (Header(rows[h]) is { } map)
                {
                    return new StatementRead(Extract(rows, h, map), null);
                }
            }
        }

        return Fail("Could not find the Date and Credit / Deposit (or Amount + Dr/Cr) columns in this file. "
                    + "Upload the statement exactly as downloaded from internet banking, as Excel (.xlsx) or CSV.");
    }

    private static StatementRead Fail(string why) => new([], why);

    /* ------------------------------ file formats ----------------------------- */

    private static string Decode(byte[] bytes)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes).TrimStart('﻿');
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    /// <summary>Every worksheet of an .xlsx, as rows of cell text. No library needed: it is zipped XML.</summary>
    private static List<List<List<string>>> ReadXlsx(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);

        var shared = new List<string>();
        if (zip.Entries.FirstOrDefault(e => e.FullName.Equals("xl/sharedStrings.xml", StringComparison.OrdinalIgnoreCase)) is { } ss)
        {
            using var s = ss.Open();
            var doc = XDocument.Load(s);
            foreach (var si in doc.Root!.Elements().Where(e => e.Name.LocalName == "si"))
            {
                shared.Add(string.Concat(si.Descendants().Where(d => d.Name.LocalName == "t").Select(t => t.Value)));
            }
        }

        var sheets = zip.Entries
            .Where(e => SheetName().IsMatch(e.FullName))
            .OrderBy(e => int.Parse(SheetName().Match(e.FullName).Groups[1].Value))
            .ToList();

        var tables = new List<List<List<string>>>();
        foreach (var entry in sheets)
        {
            using var s = entry.Open();
            var doc = XDocument.Load(s);
            var rows = new List<List<string>>();
            foreach (var row in doc.Descendants().Where(e => e.Name.LocalName == "row"))
            {
                var cells = new List<string>();
                foreach (var c in row.Elements().Where(e => e.Name.LocalName == "c"))
                {
                    var r = (string?)c.Attribute("r");
                    var col = r is null ? cells.Count : ColumnIndex(r);
                    while (cells.Count < col)
                    {
                        cells.Add("");
                    }
                    var type = (string?)c.Attribute("t");
                    var v = c.Elements().FirstOrDefault(e => e.Name.LocalName == "v")?.Value ?? "";
                    var text = type switch
                    {
                        "s" => int.TryParse(v, out var i) && i >= 0 && i < shared.Count ? shared[i] : "",
                        "inlineStr" => string.Concat(c.Descendants().Where(d => d.Name.LocalName == "t").Select(t => t.Value)),
                        _ => v
                    };
                    if (cells.Count == col)
                    {
                        cells.Add(text);
                    }
                    else
                    {
                        cells[col] = text;
                    }
                }
                rows.Add(cells);
            }
            tables.Add(rows);
        }
        return tables;
    }

    /// <summary>"B12" → 1. Column letters only; the row number is ignored.</summary>
    private static int ColumnIndex(string cellRef)
    {
        var n = 0;
        foreach (var ch in cellRef)
        {
            if (ch is < 'A' or > 'Z')
            {
                break;
            }
            n = n * 26 + (ch - 'A' + 1);
        }
        return Math.Max(0, n - 1);
    }

    /// <summary>Some banks' ".xls" download is really an HTML page with a table in it.</summary>
    private static List<List<string>> ReadHtml(string html)
    {
        var rows = new List<List<string>>();
        foreach (Match tr in HtmlRow().Matches(html))
        {
            var cells = HtmlCell().Matches(tr.Groups[1].Value)
                .Select(m => Squash(WebUtility.HtmlDecode(Tags().Replace(m.Groups[1].Value, " "))))
                .ToList();
            rows.Add(cells);
        }
        return rows;
    }

    /// <summary>CSV, tab, semicolon or pipe separated — whichever the file uses most — with quotes.</summary>
    private static List<List<string>> ReadDelimited(string text)
    {
        var sample = string.Join('\n', text.Split('\n').Take(60));
        var delimiter = new[] { ',', '\t', ';', '|' }
            .OrderByDescending(d => sample.Count(ch => ch == d))
            .First();

        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else
                    {
                        quoted = false;
                    }
                }
                else
                {
                    cell.Append(ch);
                }
                continue;
            }

            if (ch == '"' && cell.Length == 0)
            {
                // Only a quote at the start of a cell opens a quoted value: 5" PIPE is just text.
                quoted = true;
            }
            else if (ch == delimiter)
            {
                row.Add(cell.ToString().Trim());
                cell.Clear();
            }
            else if (ch == '\n')
            {
                row.Add(cell.ToString().Trim());
                cell.Clear();
                rows.Add(row);
                row = [];
            }
            else if (ch != '\r')
            {
                cell.Append(ch);
            }
        }
        row.Add(cell.ToString().Trim());
        rows.Add(row);
        return rows;
    }

    /* ------------------------------ the header row ----------------------------- */

    private sealed record Columns(int Date, int Narration, int Reference, int Credit, int Debit, int Amount, int Type);

    /// <summary>Which column is which, if this row is the header; otherwise null.</summary>
    private static Columns? Header(List<string> row)
    {
        int date = -1, dateRank = 0, narration = -1, reference = -1, credit = -1, debit = -1, amount = -1, type = -1;

        for (var i = 0; i < row.Count; i++)
        {
            var text = Squash(NonWord().Replace(row[i].ToLowerInvariant(), " "));
            if (text.Length == 0 || text.Length > 40)
            {
                continue;
            }
            var words = text.Split(' ').ToHashSet();
            bool Has(params string[] w) => w.Any(words.Contains);

            if (words.Contains("date") || words.Contains("dt"))
            {
                // The transaction date beats the value date when both are there.
                var rank = Has("txn", "tran", "transaction", "posting", "post") ? 3 : Has("value") ? 1 : 2;
                if (rank > dateRank)
                {
                    date = i;
                    dateRank = rank;
                }
                continue;
            }

            var creditWord = Has("credit", "credits", "deposit", "deposits") || text is "cr" or "cr amount" or "cr amt";
            var debitWord = Has("debit", "debits", "withdrawal", "withdrawals") || text is "dr" or "dr amount" or "dr amt";

            if ((creditWord && debitWord) || (Has("cr") && Has("dr")) || text is "type" or "txn type" or "transaction type")
            {
                // The first Dr/Cr column is the transaction's; a later one belongs to the balance.
                type = type < 0 ? i : type;
            }
            else if (creditWord)
            {
                credit = credit < 0 ? i : credit;
            }
            else if (debitWord)
            {
                debit = debit < 0 ? i : debit;
            }
            else if (Has("narration", "description", "particulars", "remarks", "details"))
            {
                narration = narration < 0 ? i : narration;
            }
            else if (Has("ref", "reference", "utr", "chq", "cheque", "rrn", "id"))
            {
                reference = reference < 0 ? i : reference;
            }
            else if (Has("amount", "amt") && !Has("balance"))
            {
                amount = amount < 0 ? i : amount;
            }
        }

        return date >= 0 && (credit >= 0 || amount >= 0)
            ? new Columns(date, narration, reference, credit, debit, amount, type)
            : null;
    }

    /* ------------------------------- the lines -------------------------------- */

    private static List<StatementCredit> Extract(List<List<string>> rows, int header, Columns map)
    {
        var credits = new List<StatementCredit>();
        var keys = new HashSet<string>();

        for (var r = header + 1; r < rows.Count; r++)
        {
            var row = rows[r];
            if (!TryDate(Cell(row, map.Date), out var date))
            {
                continue;
            }

            decimal? amount;
            if (map.Credit >= 0)
            {
                amount = Money(Cell(row, map.Credit), out _);
            }
            else
            {
                var raw = Cell(row, map.Amount);
                amount = Money(raw, out var sign);
                var kind = map.Type >= 0 ? Squash(NonWord().Replace(Cell(row, map.Type).ToLowerInvariant(), " ")) : "";
                bool isCredit = map.Type >= 0
                    ? kind is "cr" or "c" or "credit" or "deposit" || kind.StartsWith("cr ") || kind.StartsWith("credit")
                    : sign >= 0;
                if (!isCredit)
                {
                    continue;
                }
            }

            if (amount is not > 0)
            {
                continue;
            }

            var narration = Squash(Cell(row, map.Narration));
            var reference = Squash(Cell(row, map.Reference));
            var refs = Refs($"{narration} {reference}");

            // Two identical lines in one file (two equal cash deposits on the
            // same day) are both kept: the second gets its own key. The same
            // file uploaded again produces the same keys, so adds nothing.
            var key = Key(date, amount.Value, narration, reference, 1);
            for (var n = 2; !keys.Add(key); n++)
            {
                key = Key(date, amount.Value, narration, reference, n);
            }

            credits.Add(new StatementCredit(
                date,
                amount.Value,
                narration.Length > 500 ? narration[..500] : narration,
                reference,
                refs,
                key));
        }
        return credits;
    }

    private static string Cell(List<string> row, int i) => i >= 0 && i < row.Count ? row[i] ?? "" : "";

    private static readonly string[] DateFormats =
    [
        "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy", "d/M/yy",
        "dd-MM-yyyy", "d-M-yyyy", "dd-MM-yy", "d-M-yy",
        "dd.MM.yyyy", "dd.MM.yy",
        "dd-MMM-yyyy", "d-MMM-yyyy", "dd-MMM-yy", "d-MMM-yy",
        "dd MMM yyyy", "d MMM yyyy", "dd MMM yy", "d MMM yy",
        "dd/MMM/yyyy", "dd/MMM/yy", "dd-MMMM-yyyy", "dd MMMM yyyy",
        "MMM dd, yyyy", "MMM d, yyyy",
        "yyyy-MM-dd", "yyyy/MM/dd"
    ];

    private static bool TryDate(string raw, out DateOnly date)
    {
        date = default;
        var s = Squash(raw);
        if (s.Length is < 6 or > 40)
        {
            return false;
        }

        // An Excel date saved as a number of days since 1900.
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial))
        {
            if (serial is > 20000 and < 80000)
            {
                date = DateOnly.FromDateTime(DateTime.FromOADate(serial));
                return true;
            }
            return false;
        }

        var tries = new List<string> { s };
        var t = s.IndexOf('T');
        if (t > 7 && char.IsDigit(s[0]))
        {
            tries.Add(s[..t]);
        }
        var colon = s.IndexOf(':');
        var space = colon > 0 ? s.LastIndexOf(' ', colon) : -1;
        if (space > 0)
        {
            // "29/09/2026 10:15:32" or "29 Sep 2026 10:15" — drop the time.
            tries.Add(s[..space].Trim());
        }

        foreach (var candidate in tries)
        {
            if (DateTime.TryParseExact(candidate, DateFormats, CultureInfo.InvariantCulture,
                    DateTimeStyles.AllowWhiteSpaces, out var d))
            {
                date = DateOnly.FromDateTime(d);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// "1,999.00", "₹ 199", "199.00 Cr", "(50.00)" → the number. The sign is
    /// -1 for a debit ("Dr", minus, brackets), +1 otherwise.
    /// </summary>
    private static decimal? Money(string raw, out int sign)
    {
        sign = 1;
        var s = raw.Trim().ToUpperInvariant();
        if (s.Length == 0)
        {
            return null;
        }
        // "100.00 Dr", "100.00 (Dr)", "-100.00", "(100.00)", "100.00-".
        if (s.Contains("DR") || s.StartsWith('-') || s.StartsWith('(') || s.EndsWith('-'))
        {
            sign = -1;
        }
        var digits = new string(s.Where(c => char.IsDigit(c) || c == '.').ToArray());
        return decimal.TryParse(digits, NumberStyles.Number, CultureInfo.InvariantCulture, out var v)
            ? Math.Round(v, 2)
            : null;
    }

    /// <summary>
    /// Every transaction id in a narration: each run of exactly 12 digits (UPI
    /// and IMPS), and each 12–22 character code with letters and at least six
    /// digits (NEFT / RTGS UTRs such as SBIN424123456789).
    /// </summary>
    public static IReadOnlyList<string> Refs(string text)
    {
        var found = new List<string>();
        var upper = text.ToUpperInvariant();

        foreach (Match m in TwelveDigits().Matches(upper))
        {
            found.Add(m.Value);
        }
        foreach (var token in NonAlnum().Split(upper))
        {
            if (token.Length is < 12 or > 22)
            {
                continue;
            }
            if (token.All(char.IsDigit))
            {
                // A longer all-digit UTR, or a reference padded with zeros
                // ("0000629012345678") — keep it, and without the zeros.
                found.Add(token);
                var trimmed = token.TrimStart('0');
                if (trimmed.Length is >= 12 and < 22 && trimmed != token)
                {
                    found.Add(trimmed);
                }
            }
            else if (token.Count(char.IsDigit) >= 6)
            {
                found.Add(token);
            }
        }

        var result = new List<string>();
        var length = 0;
        foreach (var r in found.Distinct())
        {
            if (length + r.Length + 1 > 300)
            {
                break;
            }
            result.Add(r);
            length += r.Length + 1;
        }
        return result;
    }

    private static string Key(DateOnly date, decimal amount, string narration, string reference, int copy)
    {
        var text = $"{date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}|"
                   + $"{amount.ToString("0.00", CultureInfo.InvariantCulture)}|"
                   + $"{narration.ToUpperInvariant()}|{reference.ToUpperInvariant()}"
                   + (copy > 1 ? $"#{copy}" : "");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private static string Squash(string s) => Spaces().Replace(s ?? "", " ").Trim();

    [GeneratedRegex(@"^xl/worksheets/sheet(\d+)\.xml$", RegexOptions.IgnoreCase)]
    private static partial Regex SheetName();

    [GeneratedRegex(@"<tr[^>]*>(.*?)</tr>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HtmlRow();

    [GeneratedRegex(@"<t[dh][^>]*>(.*?)</t[dh]>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HtmlCell();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonWord();

    [GeneratedRegex(@"[^A-Z0-9]+")]
    private static partial Regex NonAlnum();

    [GeneratedRegex(@"(?<!\d)\d{12}(?!\d)")]
    private static partial Regex TwelveDigits();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
