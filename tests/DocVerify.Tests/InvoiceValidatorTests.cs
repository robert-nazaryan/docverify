using DocVerify.Api.Ai;
using DocVerify.Api.Documents;
using Microsoft.Extensions.Options;

namespace DocVerify.Tests;

public class InvoiceValidatorTests
{
    private const string PageText = """
        Greenleaf Office Co
        Invoice No: INV-2026-6724
        Date: 02.08.2026
        Description Qty Unit price Amount
        Toner cartridge black 8 62.90 503.20
        Consulting hours 9 95.00 855.00
        Subtotal: 1,358.20 USD
        Tax (19%): 258.06 USD
        Total: 1,616.26 USD
        """;

    private readonly InvoiceValidator _validator = new(Options.Create(new ValidationOptions()));

    [Fact]
    public void CorrectInvoice_HasNoReasons()
    {
        var reasons = _validator.Validate(ValidInvoice(), [Page()]);

        Assert.Empty(reasons);
    }

    [Fact]
    public void ValueDifferentFromQuote_IsFlagged()
    {
        var invoice = ValidInvoice();
        invoice.Total!.Value = "1661.26"; // digits swapped, quote is right

        var reasons = _validator.Validate(invoice, [Page()]);

        Assert.Contains(reasons, r => r.StartsWith("total: 1661.26 does not match the quote"));
        Assert.Contains(reasons, r => r.StartsWith("totals:"));
    }

    [Fact]
    public void QuoteNotInText_IsFlagged()
    {
        var invoice = ValidInvoice();
        invoice.Tax = new ExtractedField { Value = "300.00", Page = 1, Quote = "VAT 20%: 300.00 USD" };

        var reasons = _validator.Validate(invoice, [Page()]);

        Assert.Contains(reasons, r => r.StartsWith("tax: quote not found on page 1"));
    }

    [Fact]
    public void WrongPage_IsFlagged()
    {
        var invoice = ValidInvoice();
        invoice.Vendor!.Page = 2;

        var reasons = _validator.Validate(invoice, [Page()]);

        Assert.Contains("vendor: page 2 does not exist", reasons);
    }

    [Fact]
    public void BadDateFormat_IsFlagged()
    {
        var invoice = ValidInvoice();
        invoice.Date!.Value = "02.08.2026";

        var reasons = _validator.Validate(invoice, [Page()]);

        Assert.Contains(reasons, r => r.StartsWith("date: '02.08.2026' is not a valid date"));
    }

    [Fact]
    public void MissingField_IsFlagged()
    {
        var invoice = ValidInvoice();
        invoice.InvoiceNumber = null;

        var reasons = _validator.Validate(invoice, [Page()]);

        Assert.Contains("invoiceNumber: missing", reasons);
    }

    [Fact]
    public void LineItemsNotAddingUp_IsFlagged()
    {
        var invoice = ValidInvoice();
        invoice.LineItems.RemoveAt(1);

        var reasons = _validator.Validate(invoice, [Page()]);

        Assert.Contains(reasons, r => r.StartsWith("totals: line items 503.20 + tax 258.06"));
    }

    [Fact]
    public void LowOcrConfidence_IsFlagged()
    {
        var page = Page();
        page.Source = PageSource.Ocr;
        page.OcrConfidence = 0.61f;

        var reasons = _validator.Validate(ValidInvoice(), [page]);

        Assert.Equal(["page 1: low OCR confidence (0.61)"], reasons);
    }

    [Fact]
    public void SmallOcrErrorInQuote_IsAccepted()
    {
        // ocr read "Greenleaf" as "Greenieaf", the llm copied the vendor name without the error
        var page = Page();
        page.Text = page.Text.Replace("Greenleaf", "Greenieaf");

        var reasons = _validator.Validate(ValidInvoice(), [page]);

        Assert.Empty(reasons);
    }

    [Fact]
    public void LineItemAmountInSeparateOcrColumn_IsAccepted()
    {
        // tesseract read the amount column below the table, so the row has no amount
        var page = Page();
        page.Text = page.Text
            .Replace("Toner cartridge black 8 62.90 503.20", "Toner cartridge black 8 62.90")
            .Replace("Consulting hours 9 95.00 855.00", "Consulting hours 9 95.00")
            + "\nAmount\n503.20\n855.00";
        var invoice = ValidInvoice();
        invoice.LineItems[0].Quote = "Toner cartridge black 8 62.90";
        invoice.LineItems[1].Quote = "Consulting hours 9 95.00";

        var reasons = _validator.Validate(invoice, [page]);

        Assert.Empty(reasons);
    }

    [Fact]
    public void LineItemAmountNotOnPage_IsFlagged()
    {
        var invoice = ValidInvoice();
        invoice.LineItems[0].Amount = "530.20";

        var reasons = _validator.Validate(invoice, [Page()]);

        Assert.Contains("lineItems[1]: 530.20 does not match the quote", reasons);
    }

    private static DocumentPage Page() =>
        new() { PageNumber = 1, Text = PageText, Source = PageSource.TextLayer };

    private static ExtractedInvoice ValidInvoice() => new()
    {
        InvoiceNumber = Field("INV-2026-6724", "Invoice No: INV-2026-6724"),
        Date = Field("2026-08-02", "Date: 02.08.2026"),
        Vendor = Field("Greenleaf Office Co", "Greenleaf Office Co"),
        Currency = Field("USD", "Total: 1,616.26 USD"),
        Total = Field("1616.26", "Total: 1,616.26 USD"),
        Tax = Field("258.06", "Tax (19%): 258.06 USD"),
        LineItems =
        [
            new() { Description = "Toner cartridge black", Quantity = "8", UnitPrice = "62.90", Amount = "503.20",
                Page = 1, Quote = "Toner cartridge black 8 62.90 503.20" },
            new() { Description = "Consulting hours", Quantity = "9", UnitPrice = "95.00", Amount = "855.00",
                Page = 1, Quote = "Consulting hours 9 95.00 855.00" },
        ],
        Summary = "Office supplies and consulting from Greenleaf Office Co.",
    };

    private static ExtractedField Field(string value, string quote) => new() { Value = value, Page = 1, Quote = quote };
}
