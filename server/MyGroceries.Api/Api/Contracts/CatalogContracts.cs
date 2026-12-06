using MyGroceries.Features.Catalog.Domain;

namespace MyGroceries.Api;

// Request/response records for the catalog endpoints. Property names are the wire contract
// (camelCase JSON, enums as strings) and must match src/api/types.ts.

public sealed record ItemResponse(int Id, int ProductId, string Name, string? Brand, double PackageSize)
{
    public static ItemResponse From(Item i) => new(i.Id, i.ProductId, i.Name, i.Brand, i.PackageSize);
}

public sealed record ProductResponse(int Id, string Name, Measure Measure, IReadOnlyList<ItemResponse> Items)
{
    public static ProductResponse From(Product p) => new(p.Id, p.Name, p.Measure, p.Items.Select(ItemResponse.From).ToList());
}

public sealed record CreateProductRequest(string? Name, Measure? Measure);

/// <summary>Renames a Product. <c>Measure</c> may be omitted; naming a different one is refused.</summary>
public sealed record RenameProductRequest(string? Name, Measure? Measure);

/// <summary>Package size is in the Product's base unit (kg, L or each).</summary>
public sealed record SaveItemRequest(string? Name, string? Brand, double PackageSize);
