using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace MyGroceries.Features.BarcodeLookup.Services;

/// <summary>
/// The Open Food Facts adapter: a thin typed HttpClient (3-second timeout, generic User-Agent, set where it is
/// registered). Only the barcode leaves the server. No automated test: it is checked by hand against real barcodes.
/// </summary>
public sealed class OpenFoodFactsBarcodeLookup(HttpClient http, ILogger<OpenFoodFactsBarcodeLookup> logger) : IBarcodeLookup
{
    public async Task<BarcodeProduct?> FindAsync(string barcode, CancellationToken ct)
    {
        try
        {
            var url = $"api/v2/product/{Uri.EscapeDataString(barcode)}.json?fields=product_name,brands,quantity";
            using var response = await http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                // A barcode the database does not know is a plain 404; anything else is worth a log line.
                if (response.StatusCode != System.Net.HttpStatusCode.NotFound)
                    logger.LogWarning("Open Food Facts answered {Status} for a barcode lookup.", (int)response.StatusCode);
                return null;
            }

            var body = await response.Content.ReadFromJsonAsync<Response>(ct);
            if (body?.Status != 1 || body.Product is not { } p) return null;
            // "brands" lists several, comma-separated, the brand on the package first.
            var brand = p.Brands?.Split(',')[0].Trim();
            return new BarcodeProduct(Clean(p.Name), Clean(brand), Clean(p.Quantity));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Open Food Facts barcode lookup failed.");
            return null;
        }
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private sealed record Response(int Status, ProductData? Product);

    private sealed record ProductData(
        [property: JsonPropertyName("product_name")] string? Name, string? Brands, string? Quantity);
}
