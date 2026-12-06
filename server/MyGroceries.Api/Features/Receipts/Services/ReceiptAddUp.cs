using MyGroceries.Features.Receipts.Domain;

namespace MyGroceries.Features.Receipts.Services;

/// <summary>
/// One add-up check that could be made: what the reading comes to (<c>Counted</c>), what the receipt prints
/// (<c>Printed</c>), the difference (<c>Counted</c> less <c>Printed</c>) and whether it is within the check's tolerance.
/// </summary>
public sealed record AddUpResult(decimal Counted, decimal Printed, decimal Difference, bool Matches);

/// <summary>
/// Whether a reading adds up to the receipt's own totals. Each check is null when it could not be made (an input
/// was not read). <c>AddsUp</c> is true when every check that could be made matches, false when one does not, and
/// null (nothing to say) when none could be made.
/// </summary>
public sealed record AddUpCheck(AddUpResult? Lines, AddUpResult? Total, AddUpResult? Count)
{
    private IEnumerable<AddUpResult> Made => new[] { Lines, Total, Count }.OfType<AddUpResult>();

    public bool? AddsUp => Made.Any() ? Made.All(r => r.Matches) : null;
}

/// <summary>The add-up checks, worked out from what was read.</summary>
public static class ReceiptAddUp
{
    private const decimal Cent = 0.01m;

    /// <summary>The line prices as printed, added up (a line whose price was not read counts nothing).</summary>
    public static decimal PricesTotal(ParsedReceipt receipt) => receipt.Lines.Sum(l => l.Price ?? 0m);

    /// <summary>The line prices less their adjustments, added up.</summary>
    public static decimal SubtractedTotal(ParsedReceipt receipt) =>
        PricesTotal(receipt) - receipt.Lines.Sum(l => l.Adjustment is { } a ? Math.Abs(a.Amount) : 0m);

    /// <summary>
    /// What the lines come to in the given style: the prices when the receipt prints its adjustments in them, otherwise
    /// the prices less the adjustments. The style is the one <c>ReceiptConfirmationService.AdjustmentStyleOf</c> chose,
    /// the reading nearest the subtotal when neither matches (a dropped line), so the difference is the dropped amount.
    /// </summary>
    private static decimal LinesCome(ParsedReceipt receipt, AdjustmentStyle style) =>
        style == AdjustmentStyle.InPrices ? PricesTotal(receipt) : SubtractedTotal(receipt);

    /// <summary>One cent per line: what the lines may be off the subtotal by.</summary>
    public static decimal LinesTolerance(ParsedReceipt receipt) => Cent * receipt.Lines.Count;

    /// <summary>
    /// Lines vs. subtotal: what the lines come to in the given adjustment style (see <c>LinesCome</c>) against the printed subtotal, within a cent
    /// per line.
    /// Subtotal plus taxes vs. total, within a cent.
    /// Articles read vs. the printed item count, exactly.
    /// </summary>
    public static AddUpCheck Of(ParsedReceipt receipt, AdjustmentStyle style)
    {
        AddUpResult? lines = null;
        if (receipt.Subtotal is { } subtotal)
        {
            lines = Result(LinesCome(receipt, style), subtotal, LinesTolerance(receipt));
        }

        AddUpResult? total = null;
        if (receipt.Subtotal is { } sub && receipt.Total is { } printedTotal)
            total = Result(sub + (receipt.Taxes ?? []).Sum(t => t.Amount), printedTotal, Cent);

        AddUpResult? count = receipt.ItemCount is { } printedCount
            ? Result(ArticlesRead(receipt), printedCount, 0m)
            : null;

        return new AddUpCheck(lines, total, count);
    }

    /// <summary>
    /// The articles the lines come to. A line carries no weighed flag or unit, so a non-whole quantity (such as
    /// 1.234 kg) is taken as weighed and counts 1. A whole-number quantity counts as that many articles, so a weight
    /// that prints whole (2.000 kg) counts as 2: the count check can then be wrong for such a line. A missing quantity,
    /// or one below 1, counts 1.
    /// </summary>
    public static int ArticlesRead(ParsedReceipt receipt) =>
        receipt.Lines.Sum(l => l.Quantity is { } q && q >= 1 && q == decimal.Truncate(q) ? (int)Math.Min(q, 10_000m) : 1);

    private static AddUpResult Result(decimal counted, decimal printed, decimal tolerance) =>
        new(counted, printed, counted - printed, Math.Abs(counted - printed) <= tolerance);
}
