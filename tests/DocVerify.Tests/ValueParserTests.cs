using DocVerify.Api.Ai;

namespace DocVerify.Tests;

public class ValueParserTests
{
    [Theory]
    [InlineData("Total: 7,899.46 USD", "7899.46")]
    [InlineData("Summe: 7.899,46 EUR", "7899.46")]
    [InlineData("Tax (19%): 1,261.26 USD", "1261.26")]
    [InlineData("855.00", "855")]
    [InlineData("1'250.00 CHF", "1250")]
    public void FindAmounts_ReadsPrintedNumbers(string text, string expected)
    {
        Assert.Contains(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            ValueParser.FindAmounts(text));
    }

    [Fact]
    public void FindAmounts_DoesNotJoinColumns()
    {
        // qty and unit price are separate columns, must not become 862.90
        var amounts = ValueParser.FindAmounts("Toner cartridge black 8 62.90 503.20");

        Assert.Equal([8m, 62.90m, 503.20m], amounts);
    }

    [Theory]
    [InlineData("Date: 2026-03-14")]
    [InlineData("Date: 14.03.2026")]
    [InlineData("Date: March 14, 2026")]
    [InlineData("Date: 14 Mar 2026")]
    [InlineData("Date: 03/14/2026")]
    public void FindDates_ReadsCommonFormats(string text)
    {
        Assert.Contains(new DateOnly(2026, 3, 14), ValueParser.FindDates(text));
    }

    [Fact]
    public void FindDates_SlashIsAmbiguous()
    {
        var dates = ValueParser.FindDates("04/03/2026");

        Assert.Contains(new DateOnly(2026, 3, 4), dates);
        Assert.Contains(new DateOnly(2026, 4, 3), dates);
    }

    [Theory]
    [InlineData("1234.50", true)]
    [InlineData("1,234.50", false)]
    [InlineData("abc", false)]
    [InlineData(null, false)]
    public void TryParseAmount_ExpectsPlainDecimal(string? value, bool ok)
    {
        Assert.Equal(ok, ValueParser.TryParseAmount(value, out _));
    }
}
