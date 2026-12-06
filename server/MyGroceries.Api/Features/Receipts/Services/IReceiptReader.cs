using MyGroceries.Features.Receipts.Domain;

namespace MyGroceries.Features.Receipts.Services;

/// <summary>
/// The Receipt reader (ADR 0001): a photo goes in, a parsed receipt or a failure comes out. The v1 reader is a local
/// Ollama vision model (<see cref="OllamaReceiptReader"/>); the API tests replace it with a fake. Cancelling the
/// token (the read timeout, or shutdown) abandons the read.
/// </summary>
public interface IReceiptReader
{
    Task<ReceiptReading> ReadAsync(ReceiptPhoto photo, CancellationToken ct);
}

/// <summary>The photo's bytes and format.</summary>
public sealed record ReceiptPhoto(byte[] Bytes, ReceiptPhotoType Type);

/// <summary>Why a photo was not read.</summary>
public enum ReceiptReadFailure
{
    /// <summary>The reader answered, but nothing usable came out of the photo (blurry, cut off, not a receipt).</summary>
    Unreadable,

    /// <summary>The reader could not be reached or gave an error.</summary>
    ReaderUnavailable,
}

/// <summary>
/// The outcome of one read: <see cref="Receipt"/> when it was read, otherwise <see cref="Failure"/> with a
/// <see cref="Reason"/> for the server log. The reason never quotes the receipt's contents.
/// </summary>
public sealed record ReceiptReading(ParsedReceipt? Receipt, ReceiptReadFailure? Failure, string? Reason)
{
    public static ReceiptReading Read(ParsedReceipt receipt) => new(receipt, null, null);

    public static ReceiptReading Failed(ReceiptReadFailure failure, string reason) => new(null, failure, reason);
}
