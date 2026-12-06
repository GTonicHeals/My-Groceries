using MyGroceries.Features.Catalog.Domain;

namespace MyGroceries.Api;

// Request/response records for the catalog endpoints. Property names are the wire contract
// (camelCase JSON, enums as strings) and must match src/api/types.ts.

public sealed record ItemResponse(
    int Id, int ProductId, string Name, string? Brand, Measure SoldAs, double PackageSize, decimal? Conversion, string? Barcode)
{
    public static ItemResponse From(Item i) => new(i.Id, i.ProductId, i.Name, i.Brand, i.SoldAs, i.PackageSize, i.Conversion, i.Barcode);
}

public sealed record ProductResponse(int Id, string Name, Measure Measure, IReadOnlyList<ItemResponse> Items)
{
    public static ProductResponse From(Product p) => new(p.Id, p.Name, p.Measure, p.Items.Select(ItemResponse.From).ToList());
}

/// <summary>An Item found by its barcode, with the Product it belongs to.</summary>
public sealed record ItemLookupResponse(ItemResponse Item, ProductSummary Product)
{
    public static ItemLookupResponse From(Item i) => new(ItemResponse.From(i), new ProductSummary(i.Product.Id, i.Product.Name, i.Product.Measure));
}

public sealed record ProductSummary(int Id, string Name, Measure Measure);

public sealed record CreateProductRequest(string? Name, Measure? Measure);

/// <summary>The Product (of the same account) to move an Item to.</summary>
public sealed record MoveItemRequest(int ProductId);

/// <summary>Renames a Product. <c>Measure</c> may be omitted; naming a different one is refused.</summary>
public sealed record RenameProductRequest(string? Name, Measure? Measure);

/// <summary>
/// Package size is in the base unit of <c>SoldAs</c> (kg, L or each); <c>SoldAs</c> defaults to the Product's Measure.
/// <c>Barcode</c> is optional and unique per account (trimmed; a 12-digit UPC-A is stored as EAN-13).
/// <c>Conversion</c> is how many of the Product's base units one sold-as base unit is, for an Item sold differently.
/// </summary>
public sealed record SaveItemRequest(string? Name, string? Brand, double PackageSize, Measure? SoldAs = null, decimal? Conversion = null, string? Barcode = null);
