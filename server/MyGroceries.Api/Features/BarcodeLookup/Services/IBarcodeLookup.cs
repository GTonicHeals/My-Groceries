namespace MyGroceries.Features.BarcodeLookup.Services;

/// <summary>What a barcode database knows about a product, as printed on the package. Any part may be missing.</summary>
public sealed record BarcodeProduct(string? Name, string? Brand, string? Quantity);

/// <summary>
/// Looks a barcode up in an outside database to suggest an Item's name, brand and size. Never throws: a product
/// that is not found, a failure and a timeout all answer <c>null</c>. The API tests replace it with a fake.
/// </summary>
public interface IBarcodeLookup
{
    Task<BarcodeProduct?> FindAsync(string barcode, CancellationToken ct);
}
