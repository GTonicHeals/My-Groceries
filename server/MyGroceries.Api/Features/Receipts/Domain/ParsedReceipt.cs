namespace MyGroceries.Features.Receipts.Domain;

/// <summary>
/// What the Receipt reader read off a receipt photo, as printed: the store header, the date, the lines, and the
/// totals, and the number of articles the receipt prints ("Nombre d'articles 10"), null when it prints none (as on
/// every receipt read before that was asked for). Money is decimal, in the receipt's currency. Anything the reader could not make out is null.
/// </summary>
public sealed record ParsedReceipt(
    ReceiptStoreHeader Store,
    DateOnly? Date,
    IReadOnlyList<ReceiptLine> Lines,
    decimal? Subtotal,
    IReadOnlyList<ReceiptTax> Taxes,
    decimal? Total,
    int? ItemCount = null);

/// <summary>The store's name and address as printed at the top of the receipt.</summary>
public sealed record ReceiptStoreHeader(string? Name, string? Address);

/// <summary>
/// One bought line: its printed text (a Receipt name, such as "NATRL 2% 2L"), the quantity bought, the price
/// charged for the line, and the discount or member-price line printed under it, if any.
/// </summary>
public sealed record ReceiptLine(string Text, decimal? Quantity, decimal? Price, ReceiptAdjustment? Adjustment);

/// <summary>
/// A discount or member-price line attached to the line above it. <c>Amount</c> is what it changes the line's price
/// by, as printed: negative for money off.
/// </summary>
public sealed record ReceiptAdjustment(ReceiptAdjustmentKind Kind, string? Text, decimal Amount);

public enum ReceiptAdjustmentKind
{
    Discount,
    MemberPrice,
}

/// <summary>One tax line (such as GST or QST) and its amount.</summary>
public sealed record ReceiptTax(string Name, decimal Amount);
