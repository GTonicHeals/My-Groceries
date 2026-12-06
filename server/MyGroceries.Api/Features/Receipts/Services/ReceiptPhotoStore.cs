using MyGroceries.Features.Receipts.Domain;

namespace MyGroceries.Features.Receipts.Services;

/// <summary>
/// Receipt photos on the app data volume: <c>App_Data/receipts/&lt;account id&gt;/&lt;receipt id&gt;.&lt;ext&gt;</c>.
/// The file is named by the receipt's server id, never by the name it was uploaded with.
/// </summary>
public sealed class ReceiptPhotoStore(IHostEnvironment environment, ILogger<ReceiptPhotoStore> logger)
{
    private string Root => Path.Combine(environment.ContentRootPath, "App_Data", "receipts");

    // Account ids are Identity's GUID strings: safe as a folder name.
    private string PathOf(Receipt receipt) =>
        Path.Combine(Root, receipt.AccountId, receipt.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) + receipt.PhotoType.Extension());

    public async Task SaveAsync(Receipt receipt, Stream photo, CancellationToken ct)
    {
        var path = PathOf(receipt);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        await photo.CopyToAsync(file, ct);
    }

    /// <summary>The photo's bytes, or null when the file is gone.</summary>
    public async Task<byte[]?> ReadAsync(Receipt receipt, CancellationToken ct)
    {
        var path = PathOf(receipt);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, ct) : null;
    }

    /// <summary>The photo to send back, or null when the file is gone.</summary>
    public Stream? Open(Receipt receipt)
    {
        var path = PathOf(receipt);
        return File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
    }

    /// <summary>
    /// Deletes the photo, once the receipt no longer needs it (deleted or confirmed). A failure is logged, never
    /// thrown: what the user did is already saved, and a leftover file is only a host's housekeeping.
    /// </summary>
    public void Delete(Receipt receipt)
    {
        try
        {
            File.Delete(PathOf(receipt));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not delete the photo of receipt {ReceiptId}.", receipt.Id);
        }
    }
}
