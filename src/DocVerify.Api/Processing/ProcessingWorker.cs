using DocVerify.Api.Data;
using DocVerify.Api.Documents;
using Microsoft.EntityFrameworkCore;

namespace DocVerify.Api.Processing;

// polls the documents table and processes uploaded documents one by one
public class ProcessingWorker(IServiceScopeFactory scopeFactory, IConfiguration config, ILogger<ProcessingWorker> logger)
    : BackgroundService
{
    private readonly TimeSpan _pollInterval = TimeSpan.FromSeconds(config.GetValue("Processing:PollIntervalSeconds", 2));
    private readonly int _maxAttempts = config.GetValue("Processing:MaxAttempts", 3);
    private readonly TimeSpan _retryDelay = TimeSpan.FromSeconds(config.GetValue("Processing:RetryDelaySeconds", 20));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            Guid? documentId = null;
            try
            {
                documentId = await ClaimNextAsync(stoppingToken);
                if (documentId is null)
                {
                    await Task.Delay(_pollInterval, stoppingToken);
                    continue;
                }

                using var scope = scopeFactory.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<DocumentProcessor>();
                await processor.ProcessAsync(documentId.Value, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // app is shutting down, put the document back so it is picked up after restart
                if (documentId is not null)
                    await ReleaseAsync(documentId.Value);
                break;
            }
            catch (Exception ex)
            {
                if (documentId is null)
                {
                    // most likely the db is down, wait and try again
                    logger.LogError(ex, "Failed to poll for documents");
                    await DelayIgnoringCancel(_pollInterval, stoppingToken);
                    continue;
                }

                logger.LogWarning(ex, "Processing of document {DocumentId} failed", documentId);
                var attempts = await RegisterFailureAsync(documentId.Value, ex.Message);

                // wait before the retry, longer each time. errors are often rate limits (429) from the llm,
                // an immediate retry would just burn the remaining attempts. one worker, so this pauses the queue.
                if (attempts is not null)
                    await DelayIgnoringCancel(_retryDelay * attempts.Value, stoppingToken);
            }
        }
    }

    // takes one Uploaded document and moves it to Processing in a single statement.
    // SKIP LOCKED makes this safe if several instances of the app run against the same db.
    private async Task<Guid?> ClaimNextAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var ids = await db.Database.SqlQuery<Guid>($"""
            UPDATE documents
            SET "Status" = 'Processing', "Attempts" = "Attempts" + 1, "UpdatedAt" = now()
            WHERE "Id" = (
                SELECT "Id" FROM documents
                WHERE "Status" = 'Uploaded'
                ORDER BY "CreatedAt"
                LIMIT 1
                FOR UPDATE SKIP LOCKED)
            RETURNING "Id" AS "Value"
            """).ToListAsync(ct);

        return ids.Count > 0 ? ids[0] : null;
    }

    // uses a fresh DbContext: the one from the failed attempt may have half-applied changes tracked.
    // returns the attempt count if the document goes back to the queue, null if it failed for good.
    private async Task<int?> RegisterFailureAsync(Guid documentId, string error)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var document = await db.Documents.FirstAsync(d => d.Id == documentId);

            document.RegisterFailure(error, _maxAttempts, DateTime.UtcNow);
            await db.SaveChangesAsync();

            if (document.Status == DocumentStatus.Failed)
            {
                logger.LogWarning("Document {DocumentId} failed after {Attempts} attempts", documentId, document.Attempts);
                return null;
            }
            return document.Attempts;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not save failure for document {DocumentId}", documentId);
            return null;
        }
    }

    private async Task ReleaseAsync(Guid documentId)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // the interrupted attempt should not count
            await db.Documents
                .Where(d => d.Id == documentId && d.Status == DocumentStatus.Processing)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(d => d.Status, DocumentStatus.Uploaded)
                    .SetProperty(d => d.Attempts, d => d.Attempts - 1));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not release document {DocumentId} on shutdown", documentId);
        }
    }

    private static async Task DelayIgnoringCancel(TimeSpan delay, CancellationToken ct)
    {
        try { await Task.Delay(delay, ct); }
        catch (OperationCanceledException) { }
    }
}
