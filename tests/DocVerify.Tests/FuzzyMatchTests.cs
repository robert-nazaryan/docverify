using DocVerify.Api.Ai;

namespace DocVerify.Tests;

public class FuzzyMatchTests
{
    private const string Page = """
        Greenleaf Office Co
        Invoice No: INV-2026-6724
        Date: 02.08.2026
        Total: 7,899.46 USD
        """;

    [Fact]
    public void ExactSubstring_IsOne()
    {
        Assert.Equal(1, FuzzyMatch.Similarity("Invoice No: INV-2026-6724", Page));
    }

    [Fact]
    public void IgnoresCaseAndWhitespace()
    {
        Assert.Equal(1, FuzzyMatch.Similarity("total:   7,899.46\nusd", Page));
    }

    [Fact]
    public void OcrTypo_IsStillHigh()
    {
        // llm "fixed" an OCR error in the quote: l -> I
        var similarity = FuzzyMatch.Similarity("GreenIeaf Office Co", Page);

        Assert.InRange(similarity, 0.9, 0.99);
    }

    [Fact]
    public void MadeUpQuote_IsLow()
    {
        Assert.True(FuzzyMatch.Similarity("Total: 9,120.00 EUR", Page) < 0.85);
    }
}
