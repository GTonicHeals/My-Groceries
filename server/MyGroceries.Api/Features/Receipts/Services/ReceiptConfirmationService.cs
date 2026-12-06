using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MyGroceries.Data;
using MyGroceries.Features.Receipts.Domain;
using MyGroceries.Features.Sightings.Domain;
using MyGroceries.Features.Sightings.Services;
using MyGroceries.Features.Stores.Domain;
using MyGroceries.Features.Trips.Domain;

namespace MyGroceries.Features.Receipts.Services;

/// <summary>
/// What the app suggests for confirming a read receipt: the Store (<see cref="ReceiptConfirmationService.ProposeStore"/>),
/// the receipt's date, printed subtotal and total, whether it adds up (<see cref="AddUpCheck"/>), and each line with the price paid per unit. Nothing is saved until confirmed.
/// </summary>
public sealed record ReceiptProposal(
    int? StoreId, DateOnly? Date, decimal? Subtotal, decimal? Total, AddUpCheck AddUp, IReadOnlyList<ProposedLine> Lines);

/// <summary>
/// One receipt line as printed, with <c>Price</c>: what was paid for one, the line's price (after its discount or
/// member-price adjustment, unless the receipt prints it already in the price) divided by the quantity, to the cent. Null when the line's price was not read.
/// <c>ItemId</c> is the Item its Receipt name was remembered for at the proposed Store's Chain (or at the Store when
/// it has no Chain): auto-matched, and the user can still change or skip it. Null when nothing is remembered.
/// <c>Basis</c> is what the price was per when that Receipt name was last confirmed (per kg for a weighed line);
/// null with <c>ItemId</c>.
/// </summary>
public sealed record ProposedLine(string Text, decimal? Quantity, decimal? Price, int? ItemId = null, PriceBasis? Basis = null);

/// <summary>
/// A line the user matched to an Item: <c>Line</c> is its position on the receipt, <c>Price</c> what was paid,
/// per <c>Basis</c> (a package, or a weight or volume unit for a weighed line).
/// </summary>
public sealed record MatchedLine(int Line, int ItemId, decimal Price, PriceBasis Basis);

/// <summary>What the user confirms: the Store, the date, the total with taxes, and the lines matched (the rest are skipped).</summary>
public sealed record ReceiptConfirmation(int StoreId, DateOnly? Date, decimal? Total, IReadOnlyList<MatchedLine> Lines);

/// <summary>
/// Whether a receipt's line prices already include its discount and member-price adjustments (the adjustment lines
/// only show the saving) or are the regular prices that the adjustments are subtracted from.
/// </summary>
public enum AdjustmentStyle
{
    InPrices,
    Subtracted,
}

/// <summary>
/// Turns one account's read receipt into a Trip. Proposing saves nothing; confirming is one write: the Trip, a
/// <c>Receipt</c> Sighting per matched line, the removal of the account's <c>Shelf</c> Sightings of those Items at
/// that Store that day (bought, so not counted twice), and the receipt marked <c>Confirmed</c>. The photo is
/// deleted afterwards.
/// </summary>
public sealed class ReceiptConfirmationService(
    IDbContextFactory<AppDbContext> dbFactory,
    ReceiptPhotoStore photos,
    TimeProvider clock)
{
    private const string AlreadyConfirmed = "This receipt is already confirmed.";

    /// <summary>
    /// The proposal for a read receipt; null when it is not the account's. Refuses (409) any other receipt. Lines are
    /// auto-matched by the Receipt names of <paramref name="chosenStoreId"/> when given (the user changed the Store
    /// on the confirm screen; one that is not the account's matches nothing), else of the proposed Store.
    /// </summary>
    public async Task<ReceiptProposal?> ProposeAsync(string accountId, int id, int? chosenStoreId = null, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var receipt = await db.Receipts.AsNoTracking().OwnedBy(accountId).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (receipt is null) return null;
        var parsed = Confirmable(receipt);
        var stores = await db.Stores.AsNoTracking().OwnedBy(accountId).ToListAsync(ct);
        var chains = await db.Chains.AsNoTracking().OwnedBy(accountId).ToListAsync(ct);
        var proposed = ProposeStore(parsed.Store.Name, stores, chains, receipt.ProposedStoreId);
        var scope = stores.FirstOrDefault(s => s.Id == (chosenStoreId ?? proposed));
        var remembered = scope is null ? [] : await RememberedAsync(db, accountId, scope, ct);
        var style = AdjustmentStyleOf(parsed);
        return new ReceiptProposal(
            proposed,
            parsed.Date,
            parsed.Subtotal,
            parsed.Total,
            ReceiptAddUp.Of(parsed, style),
            parsed.Lines.Select(l => remembered.TryGetValue(ReceiptName.Normalize(l.Text), out var name)
                ? new ProposedLine(l.Text, l.Quantity, PaidPerUnit(l, style), name.ItemId, name.Basis)
                : new ProposedLine(l.Text, l.Quantity, PaidPerUnit(l, style))).ToList());
    }

    /// <summary>
    /// The Store a receipt's header names. A Store whose name the header holds (as whole words, ignoring case) comes
    /// first; then the Stores of a Chain the header names. One candidate is proposed; among several, the Store
    /// picked from GPS at upload when it is one of them; otherwise the user picks (null). A header naming no
    /// Store or Chain falls back to the Store picked from GPS.
    /// </summary>
    private static int? ProposeStore(string? header, List<Store> stores, List<Chain> chains, int? fromGps)
    {
        if (string.IsNullOrWhiteSpace(header)) return fromGps;

        var byName = stores.Where(s => Names(header, s.Name)).ToList();
        if (Pick(byName, fromGps) is { } named) return named;

        var chainIds = chains.Where(c => Names(header, c.Name)).Select(c => c.Id).ToHashSet();
        var byChain = stores.Where(s => s.ChainId is { } chainId && chainIds.Contains(chainId)).ToList();
        if (Pick(byChain, fromGps) is { } chained) return chained;

        return byName.Count == 0 && byChain.Count == 0 ? fromGps : null;
    }

    private static int? Pick(List<Store> candidates, int? fromGps) =>
        candidates.Count == 1 ? candidates[0].Id
        : candidates.Any(s => s.Id == fromGps) ? fromGps
        : null;

    /// <summary>Whether the header holds <paramref name="name"/> as whole words, ignoring case ("MAXI #8712" names "Maxi").</summary>
    private static bool Names(string header, string name) =>
        name.Trim().Length > 0 &&
        Regex.IsMatch(header, $@"(?<!\w){Regex.Escape(name.Trim())}(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The Receipt names by normalized line text for a Store: its Chain's, or its own without a Chain.</summary>
    private static async Task<Dictionary<string, ReceiptName>> RememberedAsync(AppDbContext db, string accountId, Store store, CancellationToken ct) =>
        await InScope(db.ReceiptNames.AsNoTracking().OwnedBy(accountId), store).ToDictionaryAsync(n => n.Text, ct);

    private static IQueryable<ReceiptName> InScope(IQueryable<ReceiptName> names, Store store) =>
        store.ChainId is { } chainId ? names.Where(n => n.ChainId == chainId) : names.Where(n => n.StoreId == store.Id);

    /// <summary>A discount or member-price adjustment is money off, whatever sign the reader gave it.</summary>
    private static decimal MoneyOff(ReceiptAdjustment? adjustment) => adjustment is null ? 0m : -Math.Abs(adjustment.Amount);

    /// <summary>
    /// How a receipt prints its discount and member-price adjustments, worked out from its own numbers. When the line
    /// prices alone add up to the subtotal (within a cent per line) the adjustments are <see cref="AdjustmentStyle.InPrices"/>,
    /// as IGA prints them (checked first, so it wins when both readings match); when the prices less the adjustments
    /// match, they are <see cref="AdjustmentStyle.Subtracted"/>. When neither matches (a dropped line), the style is
    /// <see cref="AdjustmentStyle.InPrices"/> if the prices alone are strictly nearer the subtotal; a tie keeps
    /// <see cref="AdjustmentStyle.Subtracted"/>. With no subtotal
    /// read, <see cref="AdjustmentStyle.Subtracted"/>. Pricing and the lines add-up check both use this one decision.
    /// </summary>
    public static AdjustmentStyle AdjustmentStyleOf(ParsedReceipt receipt)
    {
        if (receipt.Subtotal is not { } subtotal) return AdjustmentStyle.Subtracted;
        var tolerance = ReceiptAddUp.LinesTolerance(receipt);
        var inPrices = Math.Abs(ReceiptAddUp.PricesTotal(receipt) - subtotal);
        var subtracted = Math.Abs(ReceiptAddUp.SubtractedTotal(receipt) - subtotal);
        if (inPrices <= tolerance) return AdjustmentStyle.InPrices;
        if (subtracted <= tolerance) return AdjustmentStyle.Subtracted;
        return inPrices < subtracted ? AdjustmentStyle.InPrices : AdjustmentStyle.Subtracted;
    }

    private static decimal? PaidPerUnit(ReceiptLine line, AdjustmentStyle style)
    {
        if (line.Price is not { } price) return null;
        var quantity = line.Quantity is { } q && q > 0 ? q : 1m;
        var charged = style == AdjustmentStyle.Subtracted ? price + MoneyOff(line.Adjustment) : price;
        var paid = Math.Round(charged / quantity, 2, MidpointRounding.AwayFromZero);
        return paid > 0 ? paid : null;
    }

    /// <summary>
    /// Confirms a read receipt into a Trip, in one transaction. Null when the receipt is not the account's.
    /// Refuses (400, nothing saved) a missing date or total, a line not on the receipt or matched twice, and an
    /// Item, Store, price or basis a Sighting would refuse; refuses (409) a receipt that is not <c>Read</c>,
    /// including one already confirmed.
    /// </summary>
    public async Task<Trip?> ConfirmAsync(string accountId, int id, ReceiptConfirmation confirmation, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var receipt = await db.Receipts.AsNoTracking().OwnedBy(accountId).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (receipt is null) return null;
        var parsed = Confirmable(receipt);

        if (confirmation.Date is not { } date) throw new ReceiptException("Date is required.");
        if (confirmation.Total is not { } total) throw new ReceiptException("Total is required.");
        if (total < 0) throw new ReceiptException("Total can't be less than zero.");
        if (total > Trip.MaxTotal) throw new ReceiptException($"Total is at most {Trip.MaxTotal:0}.");
        var lines = confirmation.Lines ?? [];
        if (lines.Any(l => l.Line < 0 || l.Line >= parsed.Lines.Count)) throw new ReceiptException("A matched line is not on this receipt.");
        if (lines.Select(l => l.Line).Distinct().Count() != lines.Count) throw new ReceiptException("A line can be matched to one Item only.");
        var store = await db.Stores.OwnedBy(accountId).FirstOrDefaultAsync(s => s.Id == confirmation.StoreId, ct)
                    ?? throw new ReceiptException("Store not found.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Claims the receipt: of two confirmations at once, only one finds it still Read.
        var claimed = await db.Receipts.OwnedBy(accountId)
            .Where(r => r.Id == id && r.Status == ReceiptStatus.Read)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReceiptStatus.Confirmed), ct);
        if (claimed == 0) throw new ReceiptConflictException(AlreadyConfirmed);

        var trip = new Trip { AccountId = accountId, Store = store, StoreId = store.Id, Date = date, Total = total, ReceiptId = id };
        db.Trips.Add(trip);
        await db.SaveChangesAsync(ct);

        var now = clock.GetUtcNow();
        foreach (var line in lines)
        {
            var sighting = new Sighting
            {
                Id = Guid.NewGuid(),
                AccountId = accountId,
                Source = SightingSource.Receipt,
                CreatedAt = now,
                TripId = trip.Id,
            };
            // A line with a discount or member-price line under it was bought on special, at the price paid.
            var adjustment = parsed.Lines[line.Line].Adjustment;
            var condition = adjustment?.Kind == ReceiptAdjustmentKind.MemberPrice ? new ConditionInput(ConditionKind.Member, null, "Member price") : null;
            await SightingService.Apply(
                db, accountId, sighting, new SightingInput(line.ItemId, store.Id, date, line.Price, adjustment is not null, line.Basis, condition), ct);
            db.Sightings.Add(sighting);
        }

        await RememberAsync(db, accountId, store, lines.Select(l => (parsed.Lines[l.Line].Text, l.ItemId, l.Basis)).ToList(), ct);

        var bought = lines.Select(l => l.ItemId).Distinct().ToList();
        var replaced = await db.Sightings.OwnedBy(accountId)
            .Where(s => s.Source == SightingSource.Shelf && s.StoreId == store.Id && s.Date == date && bought.Contains(s.ItemId))
            .ToListAsync(ct);
        db.Sightings.RemoveRange(replaced);

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        photos.Delete(receipt);
        return trip;
    }

    /// <summary>
    /// Remembers each matched line's text as the Item's Receipt name for the Store's Chain (or the Store), with the
    /// basis it was priced per: new, or changed to the new Item and basis.
    /// </summary>
    private static async Task RememberAsync(
        AppDbContext db, string accountId, Store store, List<(string Text, int ItemId, PriceBasis Basis)> matched, CancellationToken ct)
    {
        var existing = await InScope(db.ReceiptNames.OwnedBy(accountId), store).ToDictionaryAsync(n => n.Text, ct);
        foreach (var (text, itemId, basis) in matched)
        {
            var key = ReceiptName.Normalize(text);
            if (key.Length == 0) continue;
            if (existing.TryGetValue(key, out var name)) (name.ItemId, name.Basis) = (itemId, basis);
            else
            {
                name = new ReceiptName
                {
                    AccountId = accountId, ChainId = store.ChainId, StoreId = store.ChainId is null ? store.Id : null, Text = key, ItemId = itemId, Basis = basis,
                };
                db.ReceiptNames.Add(name);
                existing[key] = name;
            }
        }
    }

    /// <summary>What was read off the receipt, when it can be confirmed; otherwise refuses (409).</summary>
    private static ParsedReceipt Confirmable(Receipt receipt) => receipt.Status switch
    {
        ReceiptStatus.Read => ReceiptService.Parsed(receipt) ?? throw new InvalidOperationException($"Read receipt {receipt.Id} has nothing read."),
        ReceiptStatus.Confirmed => throw new ReceiptConflictException(AlreadyConfirmed),
        _ => throw new ReceiptConflictException("Only a receipt that has been read can be confirmed."),
    };
}
