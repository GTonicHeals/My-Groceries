using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MyGroceries.Data;
using MyGroceries.Features.Receipts.Domain;

namespace MyGroceries.Features.Receipts.Services;

/// <summary>A refused upload (400). The message is user-facing: the client shows it verbatim.</summary>
public sealed class ReceiptException(string message) : Exception(message);

/// <summary>A refused receipt action (409), such as reading being turned off. The client shows the message verbatim.</summary>
public sealed class ReceiptConflictException(string message) : Exception(message);

/// <summary>The account has used up today's receipts (429). The client shows the message verbatim.</summary>
public sealed class ReceiptLimitException(string message) : Exception(message);

/// <summary>
/// One account's receipts: upload (stores the photo and queues it), list, Try again, delete. A receipt of another
/// account is never found. Reading happens in <see cref="ReceiptReadingWorker"/>.
/// </summary>
public sealed class ReceiptService(
    IDbContextFactory<AppDbContext> dbFactory,
    ReceiptPhotoStore photos,
    ReceiptQueue queue,
    IOptions<ReceiptOptions> receiptOptions,
    IOptions<OllamaOptions> ollamaOptions,
    TimeProvider clock)
{
    /// <summary>The largest photo accepted (the client sends a downsized JPEG, far smaller).</summary>
    public const long MaxPhotoBytes = 15 * 1024 * 1024;

    private const string TurnedOff = "Receipt reading is turned off on this server.";

    /// <summary>How a <see cref="ParsedReceipt"/> is stored on its receipt.</summary>
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Whether receipts can be read on this server (an Ollama URL is set).</summary>
    public bool IsAvailable => ollamaOptions.Value.IsConfigured;

    /// <summary>Refuses (409) when receipts cannot be read on this server.</summary>
    public void EnsureAvailable()
    {
        if (!IsAvailable) throw new ReceiptConflictException(TurnedOff);
    }

    /// <summary>
    /// Stores the photo and queues it to be read. Refuses (in this order) when reading is off, the photo is missing,
    /// too large or not a JPEG, PNG or WebP, the proposed Store is not the account's, or today's limit is used up.
    /// Only an accepted upload counts against the limit.
    /// </summary>
    public async Task<Receipt> UploadAsync(string accountId, Stream? photo, long length, int? proposedStoreId, CancellationToken ct = default)
    {
        EnsureAvailable();
        if (photo is null || length == 0) throw new ReceiptException("Choose a photo of the receipt.");
        if (length > MaxPhotoBytes) throw new ReceiptException("The photo is larger than 15 MB. Take it again, or choose a smaller one.");

        if (!photo.CanSeek)
        {
            var buffered = new MemoryStream();
            await photo.CopyToAsync(buffered, ct);
            photo = buffered;
        }
        photo.Position = 0;
        var head = new byte[ReceiptPhotoTypes.HeadLength];
        var headLength = await photo.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct);
        photo.Position = 0;
        var type = ReceiptPhotoTypes.Detect(head.AsSpan(0, headLength))
            ?? throw new ReceiptException("The photo must be a JPEG, PNG or WebP image.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (proposedStoreId is { } storeId && !await db.Stores.OwnedBy(accountId).AnyAsync(s => s.Id == storeId, ct))
            throw new ReceiptException("The proposed Store is not one of your Stores.");

        var now = clock.GetUtcNow();
        await CountUploadAsync(db, accountId, DateOnly.FromDateTime(now.UtcDateTime), ct);

        var receipt = new Receipt
        {
            AccountId = accountId,
            Status = ReceiptStatus.Queued,
            UploadedAt = now,
            PhotoType = type,
            ProposedStoreId = proposedStoreId,
        };
        db.Receipts.Add(receipt);
        await db.SaveChangesAsync(ct);
        try
        {
            await photos.SaveAsync(receipt, photo, ct);
        }
        catch
        {
            db.Receipts.Remove(receipt);
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }

        queue.Enqueue(accountId, receipt.Id);
        return receipt;
    }

    /// <summary>
    /// Takes one of today's uploads, or refuses when none are left. Atomic: two uploads at once cannot both take
    /// the last one.
    /// </summary>
    private async Task CountUploadAsync(AppDbContext db, string accountId, DateOnly day, CancellationToken ct)
    {
        var limit = receiptOptions.Value.DailyLimit;
        if (!await db.ReceiptDailyCounts.OwnedBy(accountId).AnyAsync(c => c.Day == day, ct))
        {
            var count = new ReceiptDailyCount { AccountId = accountId, Day = day };
            db.ReceiptDailyCounts.Add(count);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Another upload made today's row first.
            }
            db.Entry(count).State = EntityState.Detached;
        }

        var taken = await db.ReceiptDailyCounts.OwnedBy(accountId)
            .Where(c => c.Day == day && c.Count < limit)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Count, c => c.Count + 1), ct);
        if (taken == 0)
            throw new ReceiptLimitException(
                $"You've uploaded {limit} receipt{(limit == 1 ? "" : "s")} today, the most this server allows. Try again tomorrow.");
    }

    /// <summary>The account's receipts, newest first.</summary>
    public async Task<List<Receipt>> ListAsync(string accountId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Receipts.AsNoTracking().OwnedBy(accountId).OrderByDescending(r => r.Id).ToListAsync(ct);
    }

    public async Task<Receipt?> GetAsync(string accountId, int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Receipts.AsNoTracking().OwnedBy(accountId).FirstOrDefaultAsync(r => r.Id == id, ct);
    }

    /// <summary>The receipt's photo and its format, or null when the receipt (or its photo) is not the account's.</summary>
    public async Task<(Stream Photo, ReceiptPhotoType Type)?> OpenPhotoAsync(string accountId, int id, CancellationToken ct = default)
    {
        var receipt = await GetAsync(accountId, id, ct);
        return receipt is not null && photos.Open(receipt) is { } stream ? (stream, receipt.PhotoType) : null;
    }

    /// <summary>
    /// Queues a receipt that could not be read to be read again. Does not count against the daily limit. Null when
    /// it is not the account's.
    /// </summary>
    public async Task<Receipt?> TryAgainAsync(string accountId, int id, CancellationToken ct = default)
    {
        EnsureAvailable();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var receipt = await db.Receipts.OwnedBy(accountId).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (receipt is null) return null;
        if (receipt.Status != ReceiptStatus.Failed)
            throw new ReceiptConflictException("Only a receipt that couldn't be read can be tried again.");
        receipt.Status = ReceiptStatus.Queued;
        receipt.Problem = null;
        await db.SaveChangesAsync(ct);
        queue.Enqueue(accountId, receipt.Id);
        return receipt;
    }

    /// <summary>
    /// Deletes a receipt and its photo. False when it is not the account's. Refuses (409) a confirmed receipt: its
    /// Trip stands on it.
    /// </summary>
    public async Task<bool> DeleteAsync(string accountId, int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var receipt = await db.Receipts.OwnedBy(accountId).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (receipt is null) return false;
        if (receipt.Status == ReceiptStatus.Confirmed)
            throw new ReceiptConflictException("A confirmed receipt can't be deleted: it is a Trip now.");
        db.Receipts.Remove(receipt);
        await db.SaveChangesAsync(ct);
        photos.Delete(receipt);
        return true;
    }

    /// <summary>What was read off a <see cref="ReceiptStatus.Read"/> receipt; null otherwise.</summary>
    public static ParsedReceipt? Parsed(Receipt receipt) =>
        receipt.ParsedJson is { } json ? JsonSerializer.Deserialize<ParsedReceipt>(json, Json) : null;
}
