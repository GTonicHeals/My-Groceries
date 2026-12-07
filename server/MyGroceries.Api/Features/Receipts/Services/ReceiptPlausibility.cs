using System.Text.RegularExpressions;
using MyGroceries.Features.Receipts.Domain;

namespace MyGroceries.Features.Receipts.Services;

/// <summary>
/// Drops what the vision model misreads as money or text (loyalty points, tax lines, totals, the word "null") when it maps its
/// answer to a <see cref="ParsedReceipt"/>. A rule only ever drops a value; it never invents a replacement.
/// </summary>
internal static partial class ReceiptPlausibility
{
    private const decimal MaxQuantity = 100m;

    [GeneratedRegex(@"\b(?:TPS|T\.P\.S|TVQ|T\.V\.Q|GST|QST|HST|TVH|TAXES|TAXE|TAX)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TaxName();

    [GeneratedRegex(@"\b(?:PTS|POINTS|OPTIMUM)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PointsName();

    /// <summary>Trimmed text, or null when it is blank or the model wrote the word "null" for a missing value.</summary>
    public static string? Text(string? text) =>
        string.IsNullOrWhiteSpace(text) || string.Equals(text.Trim(), "null", StringComparison.OrdinalIgnoreCase) ? null : text.Trim();

    /// <summary>The quantity, or null when it is not above 0 and at most 100.</summary>
    public static decimal? Quantity(decimal? quantity) =>
        quantity is > 0 and <= MaxQuantity ? quantity : null;

    /// <summary>The adjustment, or null when it is as large as its line's price (when read) or its text names a tax or loyalty points.</summary>
    public static ReceiptAdjustment? Adjustment(ReceiptAdjustment? adjustment, decimal? linePrice)
    {
        if (adjustment is null) return null;
        if (linePrice is { } price && Math.Abs(adjustment.Amount) >= price) return null;
        if (adjustment.Text is { } text && (TaxName().IsMatch(text) || PointsName().IsMatch(text))) return null;
        return adjustment;
    }

    /// <summary>
    /// The lines, minus (when more than one has a non-zero price and a total or subtotal was read) any priced like the subtotal or the total,
    /// or above the total (the subtotal when there is no total): those are the receipt's own totals, or points, read as items.
    /// </summary>
    public static List<ReceiptLine> Lines(List<ReceiptLine> lines, decimal? subtotal, decimal? total)
    {
        var ceiling = total ?? subtotal;
        if (lines.Count(l => l.Price is { } p && p != 0m) < 2 || ceiling is null) return lines;
        return lines.Where(l => l.Price is not { } p || (p != subtotal && p != total && p <= ceiling)).ToList();
    }

    /// <summary>The taxes, minus any that is negative or larger than the total (the subtotal when there is no total).</summary>
    public static List<ReceiptTax> Taxes(List<ReceiptTax> taxes, decimal? subtotal, decimal? total)
    {
        var ceiling = total ?? subtotal;
        return taxes.Where(t => t.Amount >= 0 && (ceiling is not { } c || t.Amount <= c)).ToList();
    }
}
