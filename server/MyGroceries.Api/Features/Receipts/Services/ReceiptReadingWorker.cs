using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MyGroceries.Data;
using MyGroceries.Features.Receipts.Domain;

namespace MyGroceries.Features.Receipts.Services;

/// <summary>
/// Reads the queued receipts in the background, one at a time, through the <see cref="IReceiptReader"/>. At startup
/// it first re-queues every receipt still <c>Queued</c> in the database (the queue itself does not survive a restart).
/// A read is abandoned after <see cref="ReceiptOptions.ReadTimeout"/>. Every failure leaves the receipt
/// <c>Failed</c> with a message for the user; the log gets the receipt id and the reason, never what was read.
/// A receipt deleted while it is being read stays deleted. Shutting down mid-read leaves it <c>Queued</c>.
/// </summary>
internal sealed class ReceiptReadingWorker(
    ReceiptQueue queue,
    ReceiptPhotoStore photos,
    IDbContextFactory<AppDbContext> dbFactory,
    IServiceScopeFactory scopes,
    IOptions<ReceiptOptions> receiptOptions,
    IOptions<OllamaOptions> ollamaOptions,
    ILogger<ReceiptReadingWorker> logger) : BackgroundService
{
    internal const string UnreadableMessage =
        "We couldn't read this receipt. Retake the photo flat, whole and in good light, or try again.";

    internal const string TooLongMessage =
        "Reading this receipt took too long. Try again, or retake the photo.";

    internal const string UnavailableMessage =
        "The receipt reader isn't answering right now. Please try again later.";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Nothing can read them: queued receipts wait for a server with an Ollama URL.
        if (!ollamaOptions.Value.IsConfigured) return;

        await RequeueWaitingAsync(stoppingToken);
        await foreach (var job in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await ReadAsync(job, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError("Reading receipt {ReceiptId} failed unexpectedly ({Error}).", job.ReceiptId, ex.GetType().Name);
            }
        }
    }

    private async Task RequeueWaitingAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var waiting = await db.Receipts.AsNoTracking()
            .Where(r => r.Status == ReceiptStatus.Queued)
            .OrderBy(r => r.Id)
            .Select(r => new ReceiptJob(r.AccountId, r.Id))
            .ToListAsync(ct);
        foreach (var job in waiting)
            queue.Enqueue(job.AccountId, job.ReceiptId);
    }

    private async Task ReadAsync(ReceiptJob job, CancellationToken stoppingToken)
    {
        Receipt? receipt;
        await using (var db = await dbFactory.CreateDbContextAsync(stoppingToken))
            receipt = await db.Receipts.AsNoTracking().OwnedBy(job.AccountId).FirstOrDefaultAsync(r => r.Id == job.ReceiptId, stoppingToken);
        // Deleted, or already read (a receipt can be queued twice, e.g. at startup).
        if (receipt is not { Status: ReceiptStatus.Queued }) return;

        var outcome = await ReadPhotoAsync(receipt, stoppingToken);

        await using (var db = await dbFactory.CreateDbContextAsync(stoppingToken))
        {
            var current = await db.Receipts.OwnedBy(job.AccountId).FirstOrDefaultAsync(r => r.Id == job.ReceiptId, stoppingToken);
            if (current is not { Status: ReceiptStatus.Queued }) return;
            if (outcome.Receipt is { } parsed)
            {
                current.Status = ReceiptStatus.Read;
                current.ParsedJson = JsonSerializer.Serialize(parsed, ReceiptService.Json);
                current.Problem = null;
            }
            else
            {
                current.Status = ReceiptStatus.Failed;
                current.Problem = outcome.Problem;
            }
            await db.SaveChangesAsync(stoppingToken);
        }
    }

    private async Task<(ParsedReceipt? Receipt, string? Problem)> ReadPhotoAsync(Receipt receipt, CancellationToken stoppingToken)
    {
        var bytes = await photos.ReadAsync(receipt, stoppingToken);
        if (bytes is null)
        {
            logger.LogWarning("Receipt {ReceiptId} has no photo to read.", receipt.Id);
            return (null, UnreadableMessage);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(receiptOptions.Value.ReadTimeout);
        try
        {
            using var scope = scopes.CreateScope();
            var reader = scope.ServiceProvider.GetRequiredService<IReceiptReader>();
            var reading = await reader.ReadAsync(new ReceiptPhoto(bytes, receipt.PhotoType), timeout.Token);
            if (reading.Receipt is { } parsed) return (parsed, null);
            logger.LogWarning("Receipt {ReceiptId} could not be read: {Reason}", receipt.Id, reading.Reason);
            return (null, reading.Failure == ReceiptReadFailure.ReaderUnavailable ? UnavailableMessage : UnreadableMessage);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogWarning("Reading receipt {ReceiptId} took longer than {Timeout}; abandoned.", receipt.Id, receiptOptions.Value.ReadTimeout);
            return (null, TooLongMessage);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("The receipt reader failed on receipt {ReceiptId} ({Error}).", receipt.Id, ex.GetType().Name);
            return (null, UnavailableMessage);
        }
    }
}
