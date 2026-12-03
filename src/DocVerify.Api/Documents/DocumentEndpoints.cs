using DocVerify.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace DocVerify.Api.Documents;

public static class DocumentEndpoints
{
    public static void MapDocumentEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/documents");

        // plain json api without cookies, so antiforgery is not needed for the form upload
        group.MapPost("/", Upload).DisableAntiforgery();
        group.MapGet("/{id:guid}", GetById);
        group.MapGet("/", List);
    }

    private static async Task<IResult> Upload(IFormFile? file, AppDbContext db, UploadStorage storage,
        ILogger<Document> logger, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return Results.BadRequest(new { error = "file is required" });

        var contentType = UploadStorage.GetContentType(file.FileName);
        if (contentType is null)
            return Results.BadRequest(new { error = "only pdf, png and jpg files are supported" });

        var now = DateTime.UtcNow;
        var document = new Document
        {
            Id = Guid.NewGuid(),
            FileName = Path.GetFileName(file.FileName),
            ContentType = contentType,
            Status = DocumentStatus.Uploaded,
            CreatedAt = now,
            UpdatedAt = now,
        };

        await using (var stream = file.OpenReadStream())
        {
            document.StoragePath = await storage.SaveAsync(document.Id, file.FileName, stream, ct);
        }

        db.Documents.Add(document);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Uploaded document {DocumentId} ({ContentType}, {Size} bytes)",
            document.Id, contentType, file.Length);

        return Results.Created($"/documents/{document.Id}", new { id = document.Id });
    }

    private static async Task<IResult> GetById(Guid id, AppDbContext db, CancellationToken ct)
    {
        var document = await db.Documents
            .AsNoTracking()
            .Include(d => d.Pages.OrderBy(p => p.PageNumber))
            .FirstOrDefaultAsync(d => d.Id == id, ct);

        if (document is null)
            return Results.NotFound();

        var pages = document.Pages
            .Select(p => new PageResponse(p.PageNumber, p.Source, p.OcrConfidence, p.Text))
            .ToList();

        return Results.Ok(new DocumentResponse(document.Id, document.FileName, document.Status,
            document.Error, document.Attempts, document.CreatedAt, document.UpdatedAt, pages));
    }

    private static async Task<IResult> List(string? status, AppDbContext db, CancellationToken ct)
    {
        var query = db.Documents.AsNoTracking();

        if (status is not null)
        {
            if (!Enum.TryParse<DocumentStatus>(status, ignoreCase: true, out var parsed))
                return Results.BadRequest(new { error = $"unknown status '{status}'" });
            query = query.Where(d => d.Status == parsed);
        }

        var items = await query
            .OrderByDescending(d => d.CreatedAt)
            .Take(100)
            .Select(d => new DocumentListItem(d.Id, d.FileName, d.Status, d.Error, d.CreatedAt))
            .ToListAsync(ct);

        return Results.Ok(items);
    }
}

public record DocumentResponse(
    Guid Id,
    string FileName,
    DocumentStatus Status,
    string? Error,
    int Attempts,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<PageResponse> Pages);

public record PageResponse(int PageNumber, PageSource Source, float? OcrConfidence, string Text);

public record DocumentListItem(Guid Id, string FileName, DocumentStatus Status, string? Error, DateTime CreatedAt);
