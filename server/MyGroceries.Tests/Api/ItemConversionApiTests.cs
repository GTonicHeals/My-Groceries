using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>
/// Items sold differently from their Product's Measure (bananas each, on a Product counted in kg) and their
/// conversion, through <c>/api/items</c>, <c>/api/sightings</c> and the cut-offs.
/// </summary>
[Collection(ApiHostCollection.Name)]
public sealed class ItemConversionApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    private static async Task<JsonElement> SaveItemAsync(HttpClient client, int productId, object body)
    {
        var res = await client.PostAsJsonAsync($"/api/products/{productId}/items", body);
        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string> RejectedAsync(HttpResponseMessage res)
    {
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()!;
    }

    /// <summary>A Product counted in kg, a bunch of 6 bananas sold each, and a Store.</summary>
    private static async Task<(int ProductId, int ItemId, int StoreId)> BananasAsync(HttpClient client, decimal? conversion = null)
    {
        var product = await CatalogApiTests.CreateProductAsync(client, "Bananas", "Weight");
        var productId = product.GetProperty("id").GetInt32();
        var item = await SaveItemAsync(client, productId, new { name = "Bunch of 6", packageSize = 6, soldAs = "Count", conversion });
        var store = await SightingApiTests.AddStoreAsync(client);
        return (productId, item.GetProperty("id").GetInt32(), store.GetProperty("id").GetInt32());
    }

    private static Task<JsonElement> HistoryAsync(HttpClient client, int productId) =>
        client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/sightings");

    private static Task<JsonElement> CutOffsAsync(HttpClient client, int productId) =>
        client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/cut-offs");

    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");

    [Fact]
    public async Task An_Item_is_sold_as_its_Products_Measure_unless_told_otherwise()
    {
        var client = await Host.SignedInClientAsync();
        var productId = (await CatalogApiTests.CreateProductAsync(client, "Milk", "Volume")).GetProperty("id").GetInt32();

        var item = await SaveItemAsync(client, productId, new { name = "Natrel 2 L", packageSize = 2 });

        item.GetProperty("soldAs").GetString().Should().Be("Volume");
        item.GetProperty("conversion").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task An_Item_keeps_its_sold_as_Measure_and_conversion_and_returns_them_with_the_Product()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, _) = await BananasAsync(client, 0.12m);

        var got = await client.GetFromJsonAsync<JsonElement>($"/api/items/{itemId}");
        var inProduct = (await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}")).GetProperty("items")[0];

        foreach (var item in new[] { got, inProduct })
        {
            item.GetProperty("soldAs").GetString().Should().Be("Count");
            item.GetProperty("packageSize").GetDouble().Should().Be(6);
            item.GetProperty("conversion").GetDecimal().Should().Be(0.12m);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task A_conversion_must_be_more_than_zero(double conversion)
    {
        var client = await Host.SignedInClientAsync();
        var productId = (await CatalogApiTests.CreateProductAsync(client, "Bananas", "Weight")).GetProperty("id").GetInt32();

        var res = await client.PostAsJsonAsync($"/api/products/{productId}/items",
            new { name = "Bunch", packageSize = 6, soldAs = "Count", conversion });

        (await RejectedAsync(res)).Should().Contain("more than zero");
    }

    [Fact]
    public async Task A_conversion_is_refused_on_an_Item_sold_as_its_Products_Measure()
    {
        var client = await Host.SignedInClientAsync();
        var productId = (await CatalogApiTests.CreateProductAsync(client, "Milk", "Volume")).GetProperty("id").GetInt32();

        var res = await client.PostAsJsonAsync($"/api/products/{productId}/items", new { name = "Natrel", packageSize = 2, conversion = 1.5 });

        (await RejectedAsync(res)).Should().Contain("sold differently");
    }

    [Fact]
    public async Task A_Package_Sighting_of_a_converted_Item_gets_the_Unit_price_through_the_conversion()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await BananasAsync(client, 0.12m);

        var sighting = await SightingApiTests.RecordAsync(client, SightingApiTests.Body(itemId, storeId, 3.00m));

        sighting.GetProperty("unitPrice").GetDecimal().Should().Be(4.1667m); // 3.00 / (6 each x 0.12 kg)
        (await HistoryAsync(client, productId))[0].GetProperty("unitPrice").GetDecimal().Should().Be(4.1667m);
    }

    [Fact]
    public async Task A_per_kg_tag_on_an_Item_sold_each_needs_no_conversion()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await BananasAsync(client);

        var res = await client.PostAsJsonAsync("/api/sightings",
            new { id = Guid.NewGuid(), itemId, storeId, date = Today, price = 2.49m, isSpecial = false, basis = "Kg" });

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("unitPrice").GetDecimal().Should().Be(2.49m);
    }

    [Fact]
    public async Task A_per_weight_tag_matching_neither_the_Product_nor_the_Item_is_refused()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await BananasAsync(client, 0.12m);

        var res = await client.PostAsJsonAsync("/api/sightings",
            new { id = Guid.NewGuid(), itemId, storeId, date = Today, price = 2m, isSpecial = false, basis = "L" });

        (await RejectedAsync(res)).Should().Contain("does not fit");
    }

    [Fact]
    public async Task A_per_weight_tag_in_the_sold_as_Measure_is_converted_to_the_Products_Measure()
    {
        var client = await Host.SignedInClientAsync();
        var productId = (await CatalogApiTests.CreateProductAsync(client, "Olive oil", "Volume")).GetProperty("id").GetInt32();
        var itemId = (await SaveItemAsync(client, productId, new { name = "Bulk oil", packageSize = 0.5, soldAs = "Weight", conversion = 0.9m }))
            .GetProperty("id").GetInt32();
        var storeId = (await SightingApiTests.AddStoreAsync(client)).GetProperty("id").GetInt32();

        var res = await client.PostAsJsonAsync("/api/sightings",
            new { id = Guid.NewGuid(), itemId, storeId, date = Today, price = 0.004m, isSpecial = false, basis = "G" });

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("unitPrice").GetDecimal().Should().Be(4.4444m); // per L: 1 kg is 0.9 L
    }

    [Fact]
    public async Task Converted_Sightings_count_in_the_cut_offs_with_Sightings_of_the_Products_other_Items()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, bananasId, storeId) = await BananasAsync(client, 0.12m);
        var perKgId = (await SaveItemAsync(client, productId, new { name = "Loose", packageSize = 1 })).GetProperty("id").GetInt32();
        foreach (var price in new[] { 3.00m, 3.60m }) // 4.1667 and 5.00 per kg
            await SightingApiTests.RecordAsync(client, SightingApiTests.Body(bananasId, storeId, price, Today));
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(perKgId, storeId, 6.00m, Today));

        var cutOffs = await CutOffsAsync(client, productId);

        cutOffs.GetProperty("status").GetString().Should().Be("Ready");
        cutOffs.GetProperty("sightingCount").GetInt32().Should().Be(3);
        cutOffs.GetProperty("bestPriceAtOrBelow").GetDecimal().Should().Be(4.1667m);
        cutOffs.GetProperty("typicalPrice").GetDecimal().Should().Be(5.00m);
    }

    [Fact]
    public async Task A_Sighting_of_an_Item_missing_its_conversion_has_no_Unit_price_and_is_left_out_of_the_cut_offs()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await BananasAsync(client);
        var perKgId = (await SaveItemAsync(client, productId, new { name = "Loose", packageSize = 1 })).GetProperty("id").GetInt32();
        foreach (var price in new[] { 4m, 5m, 6m })
            await SightingApiTests.RecordAsync(client, SightingApiTests.Body(perKgId, storeId, price, Today));

        var sighting = await SightingApiTests.RecordAsync(client, SightingApiTests.Body(itemId, storeId, 0.50m, Today));

        sighting.GetProperty("unitPrice").ValueKind.Should().Be(JsonValueKind.Null);
        var cutOffs = await CutOffsAsync(client, productId);
        cutOffs.GetProperty("sightingCount").GetInt32().Should().Be(3);
        cutOffs.GetProperty("bestPriceAtOrBelow").GetDecimal().Should().Be(4m);
        var all = await client.GetFromJsonAsync<JsonElement>("/api/cut-offs");
        all[0].GetProperty("sightingCount").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task Adding_a_conversion_later_gives_the_existing_Sightings_a_Unit_price()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await BananasAsync(client);
        foreach (var price in new[] { 3.00m, 3.60m, 4.20m })
            await SightingApiTests.RecordAsync(client, SightingApiTests.Body(itemId, storeId, price, Today));
        (await CutOffsAsync(client, productId)).GetProperty("sightingCount").GetInt32().Should().Be(0);

        var res = await client.PutAsJsonAsync($"/api/items/{itemId}",
            new { name = "Bunch of 6", packageSize = 6, soldAs = "Count", conversion = 0.12m });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var history = await HistoryAsync(client, productId);
        history.EnumerateArray().Select(s => s.GetProperty("unitPrice").GetDecimal()).Should().BeEquivalentTo([4.1667m, 5m, 5.8333m]);
        var cutOffs = await CutOffsAsync(client, productId);
        cutOffs.GetProperty("status").GetString().Should().Be("Ready");
        cutOffs.GetProperty("sightingCount").GetInt32().Should().Be(3);
        cutOffs.GetProperty("typicalPrice").GetDecimal().Should().Be(5m);
    }

    [Fact]
    public async Task Another_accounts_conversion_is_never_used()
    {
        var mine = await Host.SignedInClientAsync();
        var theirs = await Host.SignedInClientAsync();
        var (_, itemId, _) = await BananasAsync(mine, 0.12m);

        var res = await theirs.PutAsJsonAsync($"/api/items/{itemId}",
            new { name = "Hijack", packageSize = 6, soldAs = "Count", conversion = 9 });

        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await mine.GetFromJsonAsync<JsonElement>($"/api/items/{itemId}")).GetProperty("conversion").GetDecimal().Should().Be(0.12m);
    }
}
