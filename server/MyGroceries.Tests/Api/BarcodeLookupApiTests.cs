using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>Suggestions for an unknown barcode, from a fake of Open Food Facts.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class BarcodeLookupApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    private static Task<HttpResponseMessage> SuggestAsync(HttpClient client, string barcode) =>
        client.GetAsync($"/api/barcode-lookup/{Uri.EscapeDataString(barcode)}");

    private async Task<JsonElement> SuggestionAsync(string barcode, string? quantity)
    {
        Host.Barcodes.Know(barcode, "Spaghetti", "Barilla", quantity);
        var res = await SuggestAsync(await Host.SignedInClientAsync(), barcode);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task A_known_barcode_suggests_its_name_brand_and_quantity()
    {
        var s = await SuggestionAsync("8076800195057", "500 g");

        s.GetProperty("name").GetString().Should().Be("Spaghetti");
        s.GetProperty("brand").GetString().Should().Be("Barilla");
        s.GetProperty("quantity").GetString().Should().Be("500 g");
    }

    [Theory]
    [InlineData("8000000000011", "500 g", 0.5, "Weight")]
    [InlineData("8000000000028", "1.5 L", 1.5, "Volume")]
    [InlineData("8000000000035", "1,5 l", 1.5, "Volume")]
    [InlineData("8000000000042", "12 oz", 0.340194, "Weight")]
    [InlineData("8000000000059", "2 lb", 0.907185, "Weight")]
    [InlineData("8000000000066", "12 fl oz", 0.354882, "Volume")]
    [InlineData("8000000000073", "75 cl", 0.75, "Volume")]
    [InlineData("8000000000080", "330 ml", 0.33, "Volume")]
    [InlineData("8000000000097", "250 mg", 0.00025, "Weight")]
    [InlineData("8000000000103", "1 kg", 1, "Weight")]
    public async Task A_quantity_of_one_number_and_one_known_unit_gives_a_size_in_base_units(string barcode, string quantity, double size, string measure)
    {
        var s = await SuggestionAsync(barcode, quantity);

        s.GetProperty("size").GetDouble().Should().BeApproximately(size, 1e-9);
        s.GetProperty("measure").GetString().Should().Be(measure);
    }

    [Theory]
    [InlineData("8000000000110", "2 x 100 g")]
    [InlineData("8000000000127", "6 pack")]
    [InlineData("8000000000134", "about 500 g")]
    [InlineData("8000000000141", "0 g")]
    [InlineData("8000000000158", "")]
    [InlineData("8000000000165", null)]
    [InlineData("8000000000172", "1,000 g")]   // a thousands separator or a decimal comma: ambiguous
    [InlineData("8000000000189", "2,500 ml")]
    public async Task A_quantity_that_is_not_one_number_and_unit_stays_text_with_no_size(string barcode, string? quantity)
    {
        var s = await SuggestionAsync(barcode, quantity);

        s.GetProperty("name").GetString().Should().Be("Spaghetti");
        s.GetProperty("size").ValueKind.Should().Be(JsonValueKind.Null);
        s.GetProperty("measure").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_barcode_the_lookup_does_not_know_is_204()
    {
        var res = await SuggestAsync(await Host.SignedInClientAsync(), "9999999999994");

        res.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_product_with_nothing_useful_is_204()
    {
        Host.Barcodes.Know("7000000000007", null, null, null);

        (await SuggestAsync(await Host.SignedInClientAsync(), "7000000000007")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData("not-a-barcode")]
    [InlineData("12 34")]
    [InlineData("123456789012345678901234567890123")]
    public async Task Something_that_cannot_be_a_barcode_is_204_and_is_never_looked_up(string barcode)
    {
        (await SuggestAsync(await Host.SignedInClientAsync(), barcode)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        Host.Barcodes.Asked.Should().NotContain(barcode);
    }

    [Fact]
    public async Task A_UPC_A_is_looked_up_as_its_EAN_13()
    {
        Host.Barcodes.Know("0059749893133", "Natrel 2%", "Natrel", "2 L");

        var res = await SuggestAsync(await Host.SignedInClientAsync(), " 059749893133 ");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Suggestions_are_not_saved()
    {
        var client = await Host.SignedInClientAsync();
        Host.Barcodes.Know("7000000000014", "Spaghetti", "Barilla", "500 g");

        await SuggestAsync(client, "7000000000014");

        (await client.GetFromJsonAsync<JsonElement>("/api/products")).GetArrayLength().Should().Be(0);
        (await client.GetAsync("/api/items/by-barcode/7000000000014")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
