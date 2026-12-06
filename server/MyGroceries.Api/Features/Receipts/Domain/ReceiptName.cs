using MyGroceries.Data;
using MyGroceries.Features.Catalog.Domain;
using MyGroceries.Features.Sightings.Domain;

namespace MyGroceries.Features.Receipts.Domain;

/// <summary>
/// What a Chain prints on its receipts for an Item ("NATRL 2% 2L"), remembered once the user matched the line.
/// It belongs to a Chain, or to a single Store that has no Chain (exactly one of <see cref="ChainId"/> and
/// <see cref="StoreId"/> is set). <see cref="Text"/> is the line text normalized by <see cref="Normalize"/>.
/// <see cref="Basis"/> is what the line's price was per when last confirmed (a package, or per kg for a weighed
/// line), proposed again with the Item.
/// Removing the Chain, the Store or the Item removes it.
/// </summary>
public class ReceiptName : IAccountOwned
{
    public const int TextMaxLength = 200;

    public int Id { get; set; }
    public string AccountId { get; set; } = "";
    public int? ChainId { get; set; }
    public int? StoreId { get; set; }
    public string Text { get; set; } = "";
    public int ItemId { get; set; }
    public Item Item { get; set; } = null!;
    public PriceBasis Basis { get; set; } = PriceBasis.Package;

    /// <summary>Trimmed, inner whitespace collapsed to one space, lower case: two prints of one line compare equal.</summary>
    public static string Normalize(string? text)
    {
        var collapsed = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var normalized = collapsed.ToLowerInvariant();
        return normalized.Length > TextMaxLength ? normalized[..TextMaxLength] : normalized;
    }
}
