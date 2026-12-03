using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace DocVerify.Api.Processing;

public class PdfTextExtractor
{
    // returns the text layer of every page, in page order. scanned pages come back empty or nearly empty.
    public List<string> ExtractPages(string path)
    {
        using var pdf = PdfDocument.Open(path);

        var pages = new List<string>();
        foreach (var page in pdf.GetPages())
        {
            // page.Text just glues letters together without spaces/newlines,
            // ContentOrderTextExtractor keeps lines which matters for invoices
            pages.Add(ContentOrderTextExtractor.GetText(page).Trim());
        }
        return pages;
    }
}
