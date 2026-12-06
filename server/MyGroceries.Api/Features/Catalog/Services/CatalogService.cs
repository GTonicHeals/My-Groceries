using Microsoft.EntityFrameworkCore;
using MyGroceries.Data;
using MyGroceries.Features.Catalog.Domain;

namespace MyGroceries.Features.Catalog.Services;

/// <summary>Domain rejection of a catalog change. The message is user-facing: the client shows it verbatim.</summary>
public sealed class CatalogException(string message) : Exception(message);

/// <summary>A delete the catalog refuses because other records depend on it (answered as 409).</summary>
public sealed class CatalogConflictException(string message) : Exception(message);

/// <summary>One account's Products and Items. A record of another account is never found.</summary>
public sealed class CatalogService(IDbContextFactory<AppDbContext> dbFactory)
{
    /// <summary>
    /// The account's Products by name, each with its Items. With <paramref name="search"/>, only Products whose
    /// name, or one of whose Items' name or brand, contains the text (ignoring case); they come back whole.
    /// </summary>
    public async Task<List<Product>> ListProductsAsync(string accountId, string? search, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var products = db.Products.AsNoTracking().OwnedBy(accountId);
        var text = search?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            var pattern = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            products = products.Where(p =>
                EF.Functions.Like(p.Name, pattern, "\\")
                || p.Items.Any(i => EF.Functions.Like(i.Name, pattern, "\\") || (i.Brand != null && EF.Functions.Like(i.Brand, pattern, "\\"))));
        }
        // Sorted here, not in SQL: SQLite's default collation is case-sensitive ("butter" would follow "Zucchini").
        var found = (await products.Include(p => p.Items).ToListAsync(ct))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id).ToList();
        foreach (var p in found) SortItems(p);
        return found;
    }

    public async Task<Product?> GetProductAsync(string accountId, int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var product = await db.Products.AsNoTracking().OwnedBy(accountId).Include(p => p.Items)
            .SingleOrDefaultAsync(p => p.Id == id, ct);
        if (product is not null) SortItems(product);
        return product;
    }

    public async Task<Product> CreateProductAsync(string accountId, string? name, Measure? measure, CancellationToken ct = default)
    {
        var product = new Product
        {
            AccountId = accountId,
            Name = ValidName(name, Product.NameMaxLength),
            Measure = measure ?? throw new CatalogException("Measure is required."),
        };
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.Products.Add(product);
        await db.SaveChangesAsync(ct);
        return product;
    }

    /// <summary>Renames a Product. Naming a different Measure is refused: it is fixed at creation.</summary>
    public async Task<Product?> RenameProductAsync(string accountId, int id, string? name, Measure? measure, CancellationToken ct = default)
    {
        var newName = ValidName(name, Product.NameMaxLength);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var product = await db.Products.OwnedBy(accountId).Include(p => p.Items).SingleOrDefaultAsync(p => p.Id == id, ct);
        if (product is null) return null;
        if (measure is not null && measure != product.Measure)
            throw new CatalogException("A Product's Measure cannot be changed after it is created.");
        product.Name = newName;
        await db.SaveChangesAsync(ct);
        SortItems(product);
        return product;
    }

    /// <summary>Deletes a Product and its Items. False when it is not found.</summary>
    public async Task<bool> DeleteProductAsync(string accountId, int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var product = await db.Products.OwnedBy(accountId).Include(p => p.Items).SingleOrDefaultAsync(p => p.Id == id, ct);
        if (product is null) return false;
        await RefuseIfSightingsAsync(db, accountId, product.Items.Select(i => i.Id).ToList(), "Product", ct);
        db.Products.Remove(product);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<Item?> GetItemAsync(string accountId, int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Items.AsNoTracking().OwnedBy(accountId).SingleOrDefaultAsync(i => i.Id == id, ct);
    }

    /// <summary>Adds an Item to a Product. Null when the Product is not found.</summary>
    public async Task<Item?> AddItemAsync(
        string accountId, int productId, string? name, string? brand, double packageSize,
        Measure? soldAs, decimal? conversion, string? barcode, CancellationToken ct = default)
    {
        var item = new Item { AccountId = accountId, ProductId = productId };
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var product = await db.Products.AsNoTracking().OwnedBy(accountId).SingleOrDefaultAsync(p => p.Id == productId, ct);
        if (product is null) return null;
        Apply(item, product.Measure, name, brand, packageSize, soldAs, conversion, barcode);
        db.Items.Add(item);
        await SaveWithBarcodeAsync(db, accountId, item, ct);
        return item;
    }

    public async Task<Item?> UpdateItemAsync(
        string accountId, int id, string? name, string? brand, double packageSize,
        Measure? soldAs, decimal? conversion, string? barcode, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var item = await db.Items.OwnedBy(accountId).Include(i => i.Product).SingleOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return null;
        Apply(item, item.Product.Measure, name, brand, packageSize, soldAs, conversion, barcode);
        await SaveWithBarcodeAsync(db, accountId, item, ct);
        return item;
    }

    /// <summary>
    /// Moves an Item to another of the account's Products; its Sightings follow because they reference the Item.
    /// The Item keeps its sold-as and size, but its conversion (expressed in the old Product's base unit) is kept
    /// only when the new Product has the same Measure. Null when the Item or the Product is not found.
    /// </summary>
    public async Task<Item?> MoveItemAsync(string accountId, int id, int productId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var item = await db.Items.OwnedBy(accountId).Include(i => i.Product).SingleOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return null;
        var target = await db.Products.AsNoTracking().OwnedBy(accountId).SingleOrDefaultAsync(p => p.Id == productId, ct);
        if (target is null) return null;
        if (target.Id == item.ProductId) return item;
        if (target.Measure != item.Product.Measure) item.Conversion = null;
        item.ProductId = target.Id;
        await db.SaveChangesAsync(ct);
        return item;
    }

    /// <summary>Deletes an Item. False when it is not found.</summary>
    public async Task<bool> DeleteItemAsync(string accountId, int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var item = await db.Items.OwnedBy(accountId).SingleOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return false;
        await RefuseIfSightingsAsync(db, accountId, [item.Id], "Item", ct);
        db.Items.Remove(item);
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// The one place that decides whether Items can be deleted (directly or with their Product): a delete is
    /// refused while any of them has Sightings. The API answers 409 and the client shows the message.
    /// </summary>
    private static async Task RefuseIfSightingsAsync(
        AppDbContext db, string accountId, IReadOnlyCollection<int> itemIds, string what, CancellationToken ct)
    {
        if (await db.Sightings.OwnedBy(accountId).AnyAsync(s => itemIds.Contains(s.ItemId), ct))
            throw new CatalogConflictException(
                $"This {what} has Sightings, so it cannot be deleted. Delete its Sightings first.");
    }

    private static void Apply(
        Item item, Measure productMeasure, string? name, string? brand, double packageSize, Measure? soldAs, decimal? conversion, string? barcode)
    {
        item.Name = ValidName(name, Item.NameMaxLength);
        var trimmedBrand = brand?.Trim();
        if (trimmedBrand is { Length: > Item.BrandMaxLength })
            throw new CatalogException($"Brand is at most {Item.BrandMaxLength} characters.");
        item.Brand = string.IsNullOrEmpty(trimmedBrand) ? null : trimmedBrand;
        if (!(packageSize > 0))
            throw new CatalogException("Package size must be more than zero.");
        if (packageSize > Item.MaxPackageSize)
            throw new CatalogException($"Package size is at most {Item.MaxPackageSize:0}.");
        item.PackageSize = packageSize;
        item.SoldAs = soldAs ?? productMeasure;
        if (conversion is not null && item.SoldAs == productMeasure)
            throw new CatalogException("A conversion is only for an Item sold differently from its Product's Measure.");
        if (conversion is { } c && !(c > 0))
            throw new CatalogException("A conversion must be more than zero.");
        if (conversion > Item.MaxConversion)
            throw new CatalogException($"A conversion is at most {Item.MaxConversion:0}.");
        item.Conversion = conversion;
        item.Barcode = NormalizeBarcode(barcode);
    }

    /// <summary>The account's Item with this barcode (normalized first), with its Product; null when none.</summary>
    public async Task<Item?> FindItemByBarcodeAsync(string accountId, string? barcode, CancellationToken ct = default)
    {
        // Nothing is stored longer than the limit, so a longer code is simply not found.
        if (barcode?.Trim().Length > Item.BarcodeMaxLength) return null;
        var normalized = NormalizeBarcode(barcode);
        if (normalized is null) return null;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Items.AsNoTracking().OwnedBy(accountId).Include(i => i.Product)
            .SingleOrDefaultAsync(i => i.Barcode == normalized, ct);
    }

    /// <summary>Trimmed; blank is none; a 12-digit UPC-A becomes the same product's EAN-13 (a leading 0).</summary>
    public static string? NormalizeBarcode(string? barcode)
    {
        var text = barcode?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Length > Item.BarcodeMaxLength) throw new CatalogException($"Barcode is at most {Item.BarcodeMaxLength} characters.");
        return text.Length == 12 && text.All(char.IsAsciiDigit) ? "0" + text : text;
    }

    /// <summary>Saves an Item, refusing (409) a barcode another of the account's Items already has.</summary>
    private static async Task SaveWithBarcodeAsync(AppDbContext db, string accountId, Item item, CancellationToken ct)
    {
        if (item.Barcode is null)
        {
            await db.SaveChangesAsync(ct);
            return;
        }
        await RefuseDuplicateBarcodeAsync(db, accountId, item, ct);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A concurrent save took the barcode between the check and the write: answer the same way.
            db.ChangeTracker.Clear();
            await RefuseDuplicateBarcodeAsync(db, accountId, item, ct);
            throw;
        }
    }

    private static async Task RefuseDuplicateBarcodeAsync(AppDbContext db, string accountId, Item item, CancellationToken ct)
    {
        var owner = await db.Items.AsNoTracking().OwnedBy(accountId)
            .Where(i => i.Barcode == item.Barcode && i.Id != item.Id).Select(i => i.Name).FirstOrDefaultAsync(ct);
        if (owner is not null)
            throw new CatalogConflictException($"Barcode {item.Barcode} already belongs to {owner}.");
    }

    private static string ValidName(string? name, int maxLength)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0) throw new CatalogException("Name is required.");
        if (trimmed.Length > maxLength) throw new CatalogException($"Name is at most {maxLength} characters.");
        return trimmed;
    }

    private static void SortItems(Product product) =>
        product.Items = product.Items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Id).ToList();
}
