using Microsoft.EntityFrameworkCore;
using MyGroceries.Data;
using MyGroceries.Features.Sightings.Domain;
using MyGroceries.Features.Sightings.Services;
using MyGroceries.Features.Settings.Services;

namespace MyGroceries.Features.Verdict.Services;

public enum CutOffStatus
{
    Ready,

    /// <summary>Fewer than <see cref="VerdictService.MinimumSightings"/> Sightings with a Unit price in the window.</summary>
    NotEnoughHistory,
}

/// <summary>Where and when a Unit price was seen.</summary>
public sealed record SeenAt(string StoreName, DateOnly Date);

public sealed record PlausibleRange(decimal Low, decimal High);

/// <summary>
/// What the phone needs to give a Verdict on a Product: it compares a Unit price against these and does no
/// statistics. Everything is per base unit of the Product's Measure, before tax. Values are null while nothing
/// is known (no Sightings in the window).
/// </summary>
public sealed record CutOffs(
    int ProductId,
    CutOffStatus Status,
    int SightingCount,
    decimal? BestPriceAtOrBelow,
    SeenAt? BestPriceSeenAt,
    decimal? TypicalPrice,
    decimal? DealBelow,
    PlausibleRange? PlausibleRange);

/// <summary>
/// The Verdict rule, in one place: from a Product's Sightings with a Unit price inside the account's lookback
/// window (counted back from the server's UTC date, the edge day included) it works out the Best price, the
/// Typical price (median), the Deal threshold and the plausible range.
/// </summary>
public sealed class VerdictService(IDbContextFactory<AppDbContext> dbFactory, AccountSettingsService settingsService, TimeProvider clock)
{
    public const int MinimumSightings = 3;
    private const int Places = 4;

    /// <summary>The Product's cut-offs; null when the Product is not found.</summary>
    public async Task<CutOffs?> ForProductAsync(string accountId, int productId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (!await db.Products.OwnedBy(accountId).AnyAsync(p => p.Id == productId, ct)) return null;
        var settings = await settingsService.GetAsync(accountId, ct);
        var inWindow = await WindowSightingsAsync(db, accountId, settings.LookbackDays, productId, ct);
        return Compute(productId, inWindow, settings.DealMarginPercent);
    }

    /// <summary>The cut-offs of every Product of the account, by Product id.</summary>
    public async Task<List<CutOffs>> ForAllProductsAsync(string accountId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var settings = await settingsService.GetAsync(accountId, ct);
        var productIds = await db.Products.AsNoTracking().OwnedBy(accountId).Select(p => p.Id).OrderBy(id => id).ToListAsync(ct);
        var byProduct = (await WindowSightingsAsync(db, accountId, settings.LookbackDays, null, ct))
            .ToLookup(s => s.Item.ProductId);
        return productIds.Select(id => Compute(id, byProduct[id].ToList(), settings.DealMarginPercent)).ToList();
    }

    /// <summary>Sightings inside the lookback window that have a Unit price, with their Item and Store loaded.</summary>
    private async Task<List<Sighting>> WindowSightingsAsync(
        AppDbContext db, string accountId, int lookbackDays, int? productId, CancellationToken ct)
    {
        var earliest = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-lookbackDays);
        var query = db.Sightings.AsNoTracking().OwnedBy(accountId)
            .Include(s => s.Item).ThenInclude(i => i.Product).Include(s => s.Store)
            .Where(s => s.Date >= earliest);
        if (productId is { } id) query = query.Where(s => s.Item.ProductId == id);
        return (await query.ToListAsync(ct)).Where(s => UnitPriceCalculator.Derive(s) is not null).ToList();
    }

    private static CutOffs Compute(int productId, List<Sighting> sightings, int dealMarginPercent)
    {
        if (sightings.Count == 0)
            return new CutOffs(productId, CutOffStatus.NotEnoughHistory, 0, null, null, null, null, null);

        var priced = sightings.Select(s => (Sighting: s, Unit: UnitPriceCalculator.Derive(s)!.Value)).ToList();
        // Lowest Unit price; on a tie the most recent Sighting says where and when.
        var best = priced.OrderBy(p => p.Unit).ThenByDescending(p => p.Sighting.Date).ThenByDescending(p => p.Sighting.CreatedAt).First();
        var typical = Round(Median(priced.Select(p => p.Unit).Order().ToList()));
        return new CutOffs(
            productId,
            priced.Count < MinimumSightings ? CutOffStatus.NotEnoughHistory : CutOffStatus.Ready,
            priced.Count,
            best.Unit,
            new SeenAt(best.Sighting.Store.Name, best.Sighting.Date),
            typical,
            Round(typical * (100 - dealMarginPercent) / 100m),
            new PlausibleRange(Round(typical / 3m), Round(typical * 3m)));
    }

    private static decimal Median(List<decimal> sorted) =>
        sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2m;

    private static decimal Round(decimal value) => Math.Round(value, Places, MidpointRounding.AwayFromZero);
}
