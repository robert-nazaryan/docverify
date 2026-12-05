using System.Globalization;
using System.Text.RegularExpressions;

namespace DocVerify.Api.Ai;

// parsing of values from the llm (normalized) and from quotes (as printed on the invoice)
public static partial class ValueParser
{
    private static readonly string[] Months =
        ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

    // the llm is asked for "1234.50"
    public static bool TryParseAmount(string? value, out decimal amount) =>
        decimal.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out amount);

    public static bool TryParseIsoDate(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    // all numbers in a printed text. handles both 1,234.50 and 1.234,50:
    // the last separator followed by 1-2 digits is the decimal point, all others are thousands separators.
    public static List<decimal> FindAmounts(string text)
    {
        var result = new List<decimal>();
        foreach (Match m in NumberRegex().Matches(text))
        {
            var token = m.Value.Replace("'", "");
            var lastSep = token.LastIndexOfAny(['.', ',']);
            var digitsAfter = lastSep >= 0 ? token.Length - lastSep - 1 : 0;

            string normalized;
            if (lastSep >= 0 && digitsAfter is 1 or 2)
                normalized = RemoveSeparators(token[..lastSep]) + "." + token[(lastSep + 1)..];
            else
                normalized = RemoveSeparators(token);

            if (decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d))
                result.Add(d);
        }
        return result;
    }

    // all dates in a printed text, in the formats invoices commonly use.
    // 03/04/2026 is ambiguous (US vs EU), both readings are returned.
    public static List<DateOnly> FindDates(string text)
    {
        var result = new List<DateOnly>();

        foreach (Match m in IsoDateRegex().Matches(text))
            Add(result, m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value);

        foreach (Match m in NumericDateRegex().Matches(text))
        {
            // day first (14.03.2026, 14/03/2026)
            Add(result, m.Groups[4].Value, m.Groups[3].Value, m.Groups[1].Value);
            // month first, only with a slash (03/14/2026)
            if (m.Groups[2].Value == "/")
                Add(result, m.Groups[4].Value, m.Groups[1].Value, m.Groups[3].Value);
        }

        foreach (Match m in MonthFirstRegex().Matches(text))
            Add(result, m.Groups[3].Value, MonthNumber(m.Groups[1].Value), m.Groups[2].Value);

        foreach (Match m in DayFirstRegex().Matches(text))
            Add(result, m.Groups[3].Value, MonthNumber(m.Groups[2].Value), m.Groups[1].Value);

        return result;
    }

    private static void Add(List<DateOnly> list, string year, string month, string day)
    {
        if (int.TryParse(year, out var y) && int.TryParse(month, out var mo) && int.TryParse(day, out var d)
            && mo is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(y, mo))
        {
            list.Add(new DateOnly(y, mo, d));
        }
    }

    private static string MonthNumber(string name) =>
        (Array.IndexOf(Months, name[..3].ToLowerInvariant()) + 1).ToString();

    private static string RemoveSeparators(string s) => s.Replace(".", "").Replace(",", "");

    [GeneratedRegex(@"\d[\d.,']*\d|\d")]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"\b(\d{4})-(\d{1,2})-(\d{1,2})\b")]
    private static partial Regex IsoDateRegex();

    // groups: 1 = first number, 2 = separator (same on both sides), 3 = second number, 4 = year
    [GeneratedRegex(@"\b(\d{1,2})([./])(\d{1,2})\2(\d{4})\b")]
    private static partial Regex NumericDateRegex();

    [GeneratedRegex(@"\b(jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?\s+(\d{1,2}),?\s+(\d{4})\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex MonthFirstRegex();

    [GeneratedRegex(@"\b(\d{1,2})\.?\s+(jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?,?\s+(\d{4})\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex DayFirstRegex();
}
