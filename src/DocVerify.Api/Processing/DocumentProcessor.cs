using System.Text.Json;
using DocVerify.Api.Ai;
using DocVerify.Api.Data;
using DocVerify.Api.Documents;
using DocVerify.Api.Ocr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DocVerify.Api.Processing;

// does the actual work for one document. scoped, a new instance per document.
public class DocumentProcessor(
    AppDbContext db,
    UploadStorage storage,
    PdfTextExtractor pdfExtractor,
    PdfPageRenderer pageRenderer,
    TesseractOcr ocr,
    InvoiceExtractor extractor,
    InvoiceValidator validator,
    IOptions<OcrOptions> ocrOptions,
    ILogger<DocumentProcessor> logger)
{
    private readonly OcrOptions _ocrOptions = ocrOptions.Value;

    public async Task ProcessAsync(Guid documentId, CancellationToken ct)
    {
        var document = await db.Documents.Include(d => d.Pages).FirstAsync(d => d.Id == documentId, ct);
        var path = storage.GetFullPath(document.StoragePath);

        var pages = document.ContentType == "application/pdf"
            ? await ReadPdfAsync(path, ct)
            : [OcrPage(1, await File.ReadAllBytesAsync(path, ct))];

        // errors from the llm call itself (network, api key, rate limit) throw and the worker retries.
        // a bad answer does not throw, it ends up as review reasons.
        var invoice = await extractor.ExtractAsync(pages, ct);
        var reasons = invoice is null
            ? ["llm: response was not valid JSON, also after one retry"]
            : validator.Validate(invoice, pages);

        // pages from a previous failed attempt
        document.Pages.Clear();
        document.Pages.AddRange(pages);

        document.ExtractionJson = invoice is null ? null : JsonSerializer.Serialize(invoice, InvoiceExtractor.JsonOptions);
        document.ReviewReasons = reasons;
        document.Status = reasons.Count == 0 ? DocumentStatus.Done : DocumentStatus.NeedsReview;
        document.Error = null;
        document.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Document {DocumentId} processed: {PageCount} pages, {OcrCount} with OCR, {ReasonCount} review reasons",
            document.Id, pages.Count, pages.Count(p => p.Source == PageSource.Ocr), reasons.Count);
    }

    private async Task<List<DocumentPage>> ReadPdfAsync(string path, CancellationToken ct)
    {
        var texts = pdfExtractor.ExtractPages(path);
        byte[]? pdfBytes = null;

        var pages = new List<DocumentPage>();
        for (var i = 0; i < texts.Count; i++)
        {
            ct.ThrowIfCancellationRequested();

            if (!NeedsOcr(texts[i], _ocrOptions.MinTextLayerChars))
            {
                pages.Add(new DocumentPage { PageNumber = i + 1, Text = texts[i], Source = PageSource.TextLayer });
                continue;
            }

            pdfBytes ??= await File.ReadAllBytesAsync(path, ct);
            var image = pageRenderer.RenderPage(pdfBytes, i, _ocrOptions.RenderDpi);
            pages.Add(OcrPage(i + 1, image, _ocrOptions.RenderDpi));
        }
        return pages;
    }

    private DocumentPage OcrPage(int pageNumber, byte[] image, int? dpi = null)
    {
        var result = ocr.Recognize(image, dpi);
        logger.LogDebug("OCR page {PageNumber}: confidence {Confidence:F2}", pageNumber, result.MeanConfidence);

        return new DocumentPage
        {
            PageNumber = pageNumber,
            Text = result.Text,
            Source = PageSource.Ocr,
            OcrConfidence = result.MeanConfidence,
        };
    }

    // a scanned page often still has a few characters in the text layer (page numbers, a stamp),
    // so count letters and digits instead of checking for empty
    public static bool NeedsOcr(string textLayer, int minChars) =>
        textLayer.Count(char.IsLetterOrDigit) < minChars;
}
