using System.Globalization;
using DocVerify.Api.Documents;
using Microsoft.Extensions.Options;

namespace DocVerify.Api.Ai;

public class ValidationOptions
{
    // quote vs page text, 1 = exact. below 1 allows a few OCR differences.
    public double MinQuoteSimilarity { get; set; } = 0.85;
    public float MinOcrConfidence { get; set; } = 0.75f;
}

// checks the llm answer against the document text. every problem becomes a review reason.
public class InvoiceValidator(IOptions<ValidationOptions> options)
{
    private readonly ValidationOptions _options = options.Value;

    private static readonly Dictionary<string, string> CurrencySymbols = new()
    {
        ["€"] = "EUR", ["$"] = "USD", ["£"] = "GBP", ["¥"] = "JPY",
    };

    public List<string> Validate(ExtractedInvoice invoice, IReadOnlyList<DocumentPage> pages)
    {
        var reasons = new List<string>();
        var usedPages = new HashSet<int>();

        foreach (var name in ExtractedInvoice.FieldNames)
        {
            var field = invoice.GetField(name);
            if (string.IsNullOrWhiteSpace(field?.Value))
            {
                reasons.Add($"{name}: missing");
                continue;
            }

            var page = CheckQuote(name, field.Page, field.Quote, pages, reasons);
            if (page is null)
                continue;
            usedPages.Add(page.PageNumber);

            var valueError = name switch
            {
                "total" or "tax" => CheckAmount(field.Value, field.Quote!),
                "date" => CheckDate(field.Value, field.Quote!),
                "currency" => CheckCurrency(field.Value, field.Quote!),
                _ => CheckText(field.Value, field.Quote!),
            };
            if (valueError is not null)
                reasons.Add($"{name}: {valueError}");
        }

        if (invoice.LineItems.Count == 0)
            reasons.Add("lineItems: none found");

        for (var i = 0; i < invoice.LineItems.Count; i++)
        {
            var item = invoice.LineItems[i];
            var name = $"lineItems[{i + 1}]";

            var page = CheckQuote(name, item.Page, item.Quote, pages, reasons);
            if (page is null)
                continue;
            usedPages.Add(page.PageNumber);

            // ocr often reads a table column by column, so the amount can sit apart from its row.
            // then it must at least be on the same page; the sum check below still catches wrong numbers.
            var valueError = CheckAmount(item.Amount, item.Quote!);
            if (valueError is not null && CheckAmount(item.Amount, page.Text) is null)
                valueError = null;
            if (valueError is not null)
                reasons.Add($"{name}: {valueError}");
        }

        CheckSum(invoice, reasons);

        foreach (var page in pages.Where(p => usedPages.Contains(p.PageNumber)))
        {
            if (page.OcrConfidence < _options.MinOcrConfidence)
                reasons.Add($"page {page.PageNumber}: low OCR confidence ({page.OcrConfidence:F2})");
        }

        return reasons;
    }

    // returns the page if the quote was found on it
    private DocumentPage? CheckQuote(string name, int pageNumber, string? quote, IReadOnlyList<DocumentPage> pages,
        List<string> reasons)
    {
        if (string.IsNullOrWhiteSpace(quote))
        {
            reasons.Add($"{name}: no quote");
            return null;
        }

        var page = pages.FirstOrDefault(p => p.PageNumber == pageNumber);
        if (page is null)
        {
            reasons.Add($"{name}: page {pageNumber} does not exist");
            return null;
        }

        var similarity = FuzzyMatch.Similarity(quote, page.Text);
        if (similarity < _options.MinQuoteSimilarity)
        {
            reasons.Add($"{name}: quote not found on page {pageNumber} (similarity {similarity:F2})");
            return null;
        }
        return page;
    }

    private static string? CheckAmount(string? value, string quote)
    {
        if (!ValueParser.TryParseAmount(value, out var amount))
            return $"'{value}' is not a valid amount";
        return ValueParser.FindAmounts(quote).Contains(amount) ? null : $"{value} does not match the quote";
    }

    private static string? CheckDate(string value, string quote)
    {
        if (!ValueParser.TryParseIsoDate(value, out var date))
            return $"'{value}' is not a valid date (expected YYYY-MM-DD)";
        return ValueParser.FindDates(quote).Contains(date) ? null : $"{value} does not match the quote";
    }

    private static string? CheckCurrency(string value, string quote)
    {
        if (value.Length != 3 || !value.All(char.IsAsciiLetterUpper))
            return $"'{value}' is not a currency code";

        var inQuote = quote.Contains(value, StringComparison.OrdinalIgnoreCase)
            || CurrencySymbols.Any(s => s.Value == value && quote.Contains(s.Key));
        return inQuote ? null : $"{value} does not match the quote";
    }

    private string? CheckText(string value, string quote) =>
        FuzzyMatch.Similarity(value, quote) >= _options.MinQuoteSimilarity ? null : "value does not match the quote";

    private static void CheckSum(ExtractedInvoice invoice, List<string> reasons)
    {
        if (invoice.LineItems.Count == 0
            || !ValueParser.TryParseAmount(invoice.Total?.Value, out var total)
            || !ValueParser.TryParseAmount(invoice.Tax?.Value, out var tax))
            return;

        decimal sum = 0;
        foreach (var item in invoice.LineItems)
        {
            if (!ValueParser.TryParseAmount(item.Amount, out var amount))
                return; // already reported
            sum += amount;
        }

        // one cent tolerance for rounding on the invoice itself
        if (Math.Abs(sum + tax - total) > 0.01m)
        {
            reasons.Add(string.Create(CultureInfo.InvariantCulture,
                $"totals: line items {sum} + tax {tax} = {sum + tax}, but total is {total}"));
        }
    }
}
