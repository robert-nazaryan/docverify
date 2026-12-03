using DocVerify.Api.Data;
using DocVerify.Api.Documents;
using Microsoft.EntityFrameworkCore;

namespace DocVerify.Api.Processing;

// does the actual work for one document. scoped, a new instance per document.
public class DocumentProcessor(
    AppDbContext db,
    UploadStorage storage,
    PdfTextExtractor pdfExtractor,
    ILogger<DocumentProcessor> logger)
{
    public async Task ProcessAsync(Guid documentId, CancellationToken ct)
    {
        var document = await db.Documents.Include(d => d.Pages).FirstAsync(d => d.Id == documentId, ct);
        var path = storage.GetFullPath(document.StoragePath);

        if (document.ContentType != "application/pdf")
            throw new NotSupportedException("image files need OCR, not implemented yet");

        var texts = pdfExtractor.ExtractPages(path);

        // pages from a previous failed attempt
        document.Pages.Clear();
        for (var i = 0; i < texts.Count; i++)
        {
            document.Pages.Add(new DocumentPage
            {
                PageNumber = i + 1,
                Text = texts[i],
                Source = PageSource.TextLayer,
            });
        }

        document.Status = DocumentStatus.Done;
        document.Error = null;
        document.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Document {DocumentId} processed, {PageCount} pages", document.Id, texts.Count);
    }
}
