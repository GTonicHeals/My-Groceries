namespace MyGroceries.Features.Receipts.Domain;

/// <summary>The photo formats accepted, recognised by their first bytes (never by a file name or a claimed type).</summary>
public enum ReceiptPhotoType
{
    Jpeg,
    Png,
    WebP,
}

public static class ReceiptPhotoTypes
{
    /// <summary>The longest prefix <see cref="Detect"/> looks at.</summary>
    public const int HeadLength = 12;

    /// <summary>The format the bytes start with, or null for anything else.</summary>
    public static ReceiptPhotoType? Detect(ReadOnlySpan<byte> head)
    {
        if (head is [0xFF, 0xD8, 0xFF, ..]) return ReceiptPhotoType.Jpeg;
        if (head is [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, ..]) return ReceiptPhotoType.Png;
        if (head is [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..])
            return ReceiptPhotoType.WebP;
        return null;
    }

    public static string ContentType(this ReceiptPhotoType type) => type switch
    {
        ReceiptPhotoType.Jpeg => "image/jpeg",
        ReceiptPhotoType.Png => "image/png",
        ReceiptPhotoType.WebP => "image/webp",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    public static string Extension(this ReceiptPhotoType type) => type switch
    {
        ReceiptPhotoType.Jpeg => ".jpg",
        ReceiptPhotoType.Png => ".png",
        ReceiptPhotoType.WebP => ".webp",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };
}
