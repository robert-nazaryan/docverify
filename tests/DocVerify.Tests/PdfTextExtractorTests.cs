using DocVerify.Api.Processing;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace DocVerify.Tests;

public class PdfTextExtractorTests
{
    [Fact]
    public void ExtractPages_ReturnsTextPerPage()
    {
        var path = WritePdf(["Invoice INV-001", "Total 120.50 EUR"], emptyPage: true);
        try
        {
            var pages = new PdfTextExtractor().ExtractPages(path);

            Assert.Equal(3, pages.Count);
            Assert.Contains("INV-001", pages[0]);
            Assert.Contains("120.50", pages[1]);
            Assert.Equal("", pages[2]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ExtractPages_KeepsLinesSeparate()
    {
        var path = WritePdf(["Vendor: ACME", "Date: 2026-01-15"], emptyPage: false, samePage: true);
        try
        {
            var page = new PdfTextExtractor().ExtractPages(path).Single();

            var lines = page.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            Assert.Contains("Vendor: ACME", lines);
            Assert.Contains("Date: 2026-01-15", lines);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // builds a small pdf with PdfPig itself so the tests don't need sample files
    private static string WritePdf(string[] lines, bool emptyPage, bool samePage = false)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);

        if (samePage)
        {
            var page = builder.AddPage(PageSize.A4);
            for (var i = 0; i < lines.Length; i++)
                page.AddText(lines[i], 12, new UglyToad.PdfPig.Core.PdfPoint(50, 750 - i * 20), font);
        }
        else
        {
            foreach (var line in lines)
                builder.AddPage(PageSize.A4).AddText(line, 12, new UglyToad.PdfPig.Core.PdfPoint(50, 750), font);
        }

        if (emptyPage)
            builder.AddPage(PageSize.A4);

        var path = Path.Combine(Path.GetTempPath(), $"docverify-test-{Guid.NewGuid()}.pdf");
        File.WriteAllBytes(path, builder.Build());
        return path;
    }
}
