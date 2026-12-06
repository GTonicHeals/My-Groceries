using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MyGroceries.Features.Catalog.Domain;
using MyGroceries.Data;
using MyGroceries.Features.Sightings.Domain;

namespace MyGroceries.Features.Sightings.Services;

/// <summary>Domain rejection of a Sighting. The message is user-facing: the client shows it verbatim.</summary>
public sealed class SightingException(string message) : Exception(message);

/// <summary>A Special's Condition as entered. <c>Text</c> is the tag's wording; blank means "use the default".</summary>
public sealed record ConditionInput(ConditionKind? Kind, int? Quantity, string? Text);

/// <summary>
/// What a client sends to record or edit a Sighting: the price exactly as printed, what it is per (a package
/// when omitted), and for a Special an optional Condition and claimed regular price.
/// </summary>
public sealed record SightingInput(
    int ItemId,
    int StoreId,
    DateOnly? Date,
    decimal Price,
    bool IsSpecial,
    PriceBasis Basis = PriceBasis.Package,
    ConditionInput? Condition = null,
    decimal? ClaimedRegularPrice = null);

/// <summary>A Sighting (with its Item and Store loaded) and its derived Unit price.</summary>
public sealed record SightingView(Sighting Sighting, decimal? UnitPrice);

/// <summary>One account's Sightings. A record of another account is never found or referenced.</summary>
public sealed class SightingService(IDbContextFactory<AppDbContext> dbFactory, TimeProvider clock)
{
    /// <summary>A Product's Sightings, newest first; null when the Product is not found.</summary>
    public async Task<List<SightingView>?> ListForProductAsync(string accountId, int productId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (!await db.Products.OwnedBy(accountId).AnyAsync(p => p.Id == productId, ct)) return null;
        var found = await db.Sightings.AsNoTracking().OwnedBy(accountId)
            .Include(s => s.Item).ThenInclude(i => i.Product).Include(s => s.Store)
            .Where(s => s.Item.ProductId == productId)
            .ToListAsync(ct);
        return found.OrderByDescending(s => s.Date).ThenByDescending(s => s.CreatedAt).ThenBy(s => s.Id)
            .Select(View).ToList();
    }

    /// <summary>
    /// Records a Sighting from the Shelf. When this account already has a Sighting with
    /// <paramref name="id"/> it is returned unchanged and nothing is created, so a retry never duplicates.
    /// </summary>
    public async Task<(SightingView Sighting, bool Created)> RecordAsync(
        string accountId, Guid id, SightingInput input, CancellationToken ct = default)
    {
        if (id == Guid.Empty) throw new SightingException("A Sighting needs an id.");
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var existing = await Load(db, accountId, id, ct);
        if (existing is not null) return (View(existing), false);

        var sighting = new Sighting
        {
            Id = id,
            AccountId = accountId,
            Source = SightingSource.Shelf,
            CreatedAt = clock.GetUtcNow(),
        };
        await Apply(db, accountId, sighting, input, ct);
        db.Sightings.Add(sighting);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A concurrent retry with the same id got in first: answer with that one.
            db.ChangeTracker.Clear();
            var winner = await Load(db, accountId, id, ct) ?? throw new InvalidOperationException("Sighting could not be saved.");
            return (View(winner), false);
        }
        return (View((await Load(db, accountId, id, ct))!), true);
    }

    /// <summary>Edits a Sighting. Null when it is not found.</summary>
    public async Task<SightingView?> UpdateAsync(string accountId, Guid id, SightingInput input, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var sighting = await db.Sightings.OwnedBy(accountId).SingleOrDefaultAsync(s => s.Id == id, ct);
        if (sighting is null) return null;
        await Apply(db, accountId, sighting, input, ct);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return View((await Load(db, accountId, id, ct))!);
    }

    /// <summary>Deletes a Sighting. False when it is not found.</summary>
    public async Task<bool> DeleteAsync(string accountId, Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var sighting = await db.Sightings.OwnedBy(accountId).SingleOrDefaultAsync(s => s.Id == id, ct);
        if (sighting is null) return false;
        db.Sightings.Remove(sighting);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static Task<Sighting?> Load(AppDbContext db, string accountId, Guid id, CancellationToken ct) =>
        db.Sightings.AsNoTracking().OwnedBy(accountId).Include(s => s.Item).ThenInclude(i => i.Product).Include(s => s.Store)
            .SingleOrDefaultAsync(s => s.Id == id, ct);

    private static SightingView View(Sighting s) => new(s, UnitPriceCalculator.Derive(s));

    /// <summary>
    /// Validates <paramref name="input"/> and copies it onto the Sighting. The Item and Store must be the account's
    /// own. Every Sighting written, from the Shelf or from a receipt, goes through here.
    /// </summary>
    internal static async Task Apply(AppDbContext db, string accountId, Sighting sighting, SightingInput input, CancellationToken ct)
    {
        if (input.Date is not { } date) throw new SightingException("Date is required.");
        if (!(input.Price > 0)) throw new SightingException("Price must be more than zero.");
        if (input.Price > Sighting.MaxPrice) throw new SightingException($"Price is at most {Sighting.MaxPrice:0}.");
        var item = await db.Items.OwnedBy(accountId).Include(i => i.Product).SingleOrDefaultAsync(i => i.Id == input.ItemId, ct)
                   ?? throw new SightingException("Item not found.");
        if (!await db.Stores.OwnedBy(accountId).AnyAsync(s => s.Id == input.StoreId, ct))
            throw new SightingException("Store not found.");
        if (input.Basis.MeasureOf() is { } basisMeasure && basisMeasure != item.Product.Measure && basisMeasure != item.SoldAs)
            throw new SightingException($"A price per {input.Basis.Label()} does not fit {item.Name}, which is counted in {BaseUnit(item.Product.Measure)} (sold by {BaseUnit(item.SoldAs)}).");
        var condition = await ValidateConditionAsync(db, accountId, input, ct);
        if (input.ClaimedRegularPrice is { } claimed)
        {
            if (!input.IsSpecial) throw new SightingException("A regular price can only be claimed on a Special.");
            if (!(claimed > 0)) throw new SightingException("Regular price must be more than zero.");
            if (claimed > Sighting.MaxPrice) throw new SightingException($"Regular price is at most {Sighting.MaxPrice:0}.");
        }
        sighting.ItemId = input.ItemId;
        sighting.StoreId = input.StoreId;
        sighting.Date = date;
        sighting.Price = input.Price;
        sighting.IsSpecial = input.IsSpecial;
        sighting.Basis = input.Basis;
        sighting.ConditionKind = condition?.Kind;
        sighting.ConditionQuantity = condition?.Quantity;
        sighting.ConditionText = condition?.Text;
        sighting.ClaimedRegularPrice = input.ClaimedRegularPrice;
    }

    private static string BaseUnit(Measure measure) => measure switch { Measure.Weight => "kg", Measure.Volume => "L", _ => "each" };

    private sealed record ValidCondition(ConditionKind Kind, int? Quantity, string Text);

    /// <summary>A Condition is only for a Special. A MultiBuy is a whole number of packages (2 or more) at a total.</summary>
    private static async Task<ValidCondition?> ValidateConditionAsync(
        AppDbContext db, string accountId, SightingInput input, CancellationToken ct)
    {
        if (input.Condition is not { } condition) return null;
        if (!input.IsSpecial) throw new SightingException("A Condition can only be recorded on a Special.");
        var text = condition.Text?.Trim() ?? "";
        if (text.Length > Sighting.ConditionTextMaxLength)
            throw new SightingException($"Condition text is at most {Sighting.ConditionTextMaxLength} characters.");
        switch (condition.Kind)
        {
            case ConditionKind.MultiBuy:
                if (input.Basis != PriceBasis.Package) throw new SightingException("A MultiBuy is priced per package.");
                if (condition.Quantity is not { } quantity || quantity < 2 || quantity > Sighting.MaxMultiBuyQuantity)
                    throw new SightingException($"A MultiBuy quantity is a whole number from 2 to {Sighting.MaxMultiBuyQuantity}.");
                if (text.Length == 0)
                {
                    var symbol = (await db.AccountSettings.AsNoTracking().OwnedBy(accountId).SingleOrDefaultAsync(ct))?.CurrencySymbol ?? "$";
                    text = $"{quantity} for {symbol}{input.Price.ToString("0.##", CultureInfo.InvariantCulture)}";
                }
                return new ValidCondition(ConditionKind.MultiBuy, quantity, text);
            case ConditionKind.Member:
                if (condition.Quantity is not null) throw new SightingException("Only a MultiBuy has a quantity.");
                return new ValidCondition(ConditionKind.Member, null, text.Length == 0 ? "Member price" : text);
            default:
                throw new SightingException("A Condition is a MultiBuy or a Member price.");
        }
    }
}
