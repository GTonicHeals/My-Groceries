using MyGroceries.Features.BarcodeLookup.Services;
using MyGroceries.Features.Catalog.Domain;
using MyGroceries.Features.Catalog.Services;
namespace MyGroceries.Api;

public static partial class ApiEndpoints
{
    private static void MapBarcodeLookup(RouteGroupBuilder api)
    {
        // Suggestions for an unknown barcode. Nothing is stored; a barcode that cannot be one, one the database
        // does not know, and a failed lookup all answer 204.
        api.MapGet("/barcode-lookup/{barcode}", async (string barcode, IBarcodeLookup lookup, CancellationToken ct) =>
        {
            // Only digits ever reach the outside service (a barcode cannot be anything else).
            var trimmed = barcode.Trim();
            if (trimmed.Length is 0 or > Item.BarcodeMaxLength || !trimmed.All(char.IsAsciiDigit)) return Results.NoContent();
            var code = CatalogService.NormalizeBarcode(trimmed)!;
            if (await lookup.FindAsync(code, ct) is not { } found
                || (found.Name is null && found.Brand is null && found.Quantity is null))
                return Results.NoContent();
            return Results.Ok(BarcodeSuggestionResponse.From(found));
        });
    }
}

/// <summary>Suggestions for a new Item. <c>Size</c> (in the base unit of <c>Measure</c>) is present only when the quantity text was understood.</summary>
public sealed record BarcodeSuggestionResponse(string? Name, string? Brand, string? Quantity, double? Size, Measure? Measure)
{
    public static BarcodeSuggestionResponse From(BarcodeProduct p)
    {
        var parsed = QuantityParser.Parse(p.Quantity);
        return new(p.Name, p.Brand, p.Quantity, parsed?.Size, parsed?.Measure);
    }
}
