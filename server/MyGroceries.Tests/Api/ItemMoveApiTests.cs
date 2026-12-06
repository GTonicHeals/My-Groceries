using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>Moving an Item to another Product (<c>POST /api/items/{id}/move</c>): its Sightings go with it.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class ItemMoveApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");

    private static Task<HttpResponseMessage> MoveAsync(HttpClient client, int itemId, int productId) =>
        client.PostAsJsonAsync($"/api/items/{itemId}/move", new { productId });

    private static async Task<JsonElement> CutOffsAsync(HttpClient client, int productId) =>
        await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/cut-offs");

    private static async Task<JsonElement> HistoryAsync(HttpClient client, int productId) =>
        await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/sightings");

    private static async Task<int> ProductAsync(HttpClient client, string name, string measure) =>
        (await CatalogApiTests.CreateProductAsync(client, name, measure)).GetProperty("id").GetInt32();

    private static async Task<int> ItemAsync(HttpClient client, int productId, string name, double size = 1) =>
        (await CatalogApiTests.CreateItemAsync(client, productId, name, null, size)).GetProperty("id").GetInt32();

    /// <summary>A bunch of 6 bananas, sold each, on a Product counted in kg, with a conversion of 0.12 kg each.</summary>
    private static async Task<int> BunchAsync(HttpClient client, int productId)
    {
        var res = await client.PostAsJsonAsync($"/api/products/{productId}/items",
            new { name = "Bunch of 6", packageSize = 6, soldAs = "Count", conversion = 0.12m });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task Moving_an_Item_takes_its_Sightings_and_cut_offs_to_the_new_Product()
    {
        var client = await Host.SignedInClientAsync();
        var storeId = (await SightingApiTests.AddStoreAsync(client)).GetProperty("id").GetInt32();
        var from = await ProductAsync(client, "Cheddar", "Weight");
        var to = await ProductAsync(client, "Old cheddar", "Weight");
        var moving = await ItemAsync(client, from, "Block A");
        var staying = await ItemAsync(client, from, "Block B");
        foreach (var price in new[] { 4m, 5m, 6m })
            await SightingApiTests.RecordAsync(client, SightingApiTests.Body(moving, storeId, price, Today));
        foreach (var price in new[] { 10m, 12m, 14m })
            await SightingApiTests.RecordAsync(client, SightingApiTests.Body(staying, storeId, price, Today));
        (await CutOffsAsync(client, from)).GetProperty("sightingCount").GetInt32().Should().Be(6);
        (await CutOffsAsync(client, to)).GetProperty("status").GetString().Should().Be("NotEnoughHistory");

        var res = await MoveAsync(client, moving, to);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var item = await res.Content.ReadFromJsonAsync<JsonElement>();
        item.GetProperty("id").GetInt32().Should().Be(moving);
        item.GetProperty("productId").GetInt32().Should().Be(to);
        var oldCutOffs = await CutOffsAsync(client, from);
        oldCutOffs.GetProperty("sightingCount").GetInt32().Should().Be(3);
        oldCutOffs.GetProperty("typicalPrice").GetDecimal().Should().Be(12m);
        var newCutOffs = await CutOffsAsync(client, to);
        newCutOffs.GetProperty("status").GetString().Should().Be("Ready");
        newCutOffs.GetProperty("sightingCount").GetInt32().Should().Be(3);
        newCutOffs.GetProperty("typicalPrice").GetDecimal().Should().Be(5m);
        newCutOffs.GetProperty("bestPriceAtOrBelow").GetDecimal().Should().Be(4m);
        (await HistoryAsync(client, to)).EnumerateArray().Select(s => s.GetProperty("price").GetDecimal())
            .Should().BeEquivalentTo([4m, 5m, 6m]);
        (await HistoryAsync(client, from)).EnumerateArray().Select(s => s.GetProperty("price").GetDecimal())
            .Should().BeEquivalentTo([10m, 12m, 14m]);
        var products = await client.GetFromJsonAsync<JsonElement>("/api/products");
        var oldItems = products.EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == from).GetProperty("items");
        oldItems.EnumerateArray().Select(i => i.GetProperty("id").GetInt32()).Should().Equal(staying);
    }

    [Fact]
    public async Task Moving_to_a_Product_of_another_Measure_clears_the_conversion_and_drops_the_Unit_price()
    {
        var client = await Host.SignedInClientAsync();
        var storeId = (await SightingApiTests.AddStoreAsync(client)).GetProperty("id").GetInt32();
        var bananas = await ProductAsync(client, "Bananas", "Weight");
        var bunch = await BunchAsync(client, bananas);
        foreach (var price in new[] { 3m, 3.6m, 4.2m })
            await SightingApiTests.RecordAsync(client, SightingApiTests.Body(bunch, storeId, price, Today));
        (await CutOffsAsync(client, bananas)).GetProperty("sightingCount").GetInt32().Should().Be(3);
        var juice = await ProductAsync(client, "Fruit juice", "Volume");

        var res = await MoveAsync(client, bunch, juice);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var item = await res.Content.ReadFromJsonAsync<JsonElement>();
        item.GetProperty("soldAs").GetString().Should().Be("Count");
        item.GetProperty("packageSize").GetDouble().Should().Be(6);
        item.GetProperty("conversion").ValueKind.Should().Be(JsonValueKind.Null);
        var history = await HistoryAsync(client, juice);
        history.GetArrayLength().Should().Be(3);
        history.EnumerateArray().Select(s => s.GetProperty("unitPrice").ValueKind).Should().AllBeEquivalentTo(JsonValueKind.Null);
        var cutOffs = await CutOffsAsync(client, juice);
        cutOffs.GetProperty("sightingCount").GetInt32().Should().Be(0);
        cutOffs.GetProperty("status").GetString().Should().Be("NotEnoughHistory");
        (await CutOffsAsync(client, bananas)).GetProperty("sightingCount").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task Moving_to_a_Product_of_the_same_Measure_keeps_the_conversion()
    {
        var client = await Host.SignedInClientAsync();
        var bunch = await BunchAsync(client, await ProductAsync(client, "Bananas", "Weight"));
        var plantains = await ProductAsync(client, "Plantains", "Weight");

        var item = await (await MoveAsync(client, bunch, plantains)).Content.ReadFromJsonAsync<JsonElement>();

        item.GetProperty("productId").GetInt32().Should().Be(plantains);
        item.GetProperty("conversion").GetDecimal().Should().Be(0.12m);
        item.GetProperty("soldAs").GetString().Should().Be("Count");
    }

    [Fact]
    public async Task Moving_an_Item_to_its_own_Product_changes_nothing()
    {
        var client = await Host.SignedInClientAsync();
        var bananas = await ProductAsync(client, "Bananas", "Weight");
        var bunch = await BunchAsync(client, bananas);

        var res = await MoveAsync(client, bunch, bananas);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("conversion").GetDecimal().Should().Be(0.12m);
    }

    [Fact]
    public async Task Moving_an_unknown_Item_or_to_an_unknown_Product_is_404()
    {
        var client = await Host.SignedInClientAsync();
        var product = await ProductAsync(client, "Cheddar", "Weight");
        var item = await ItemAsync(client, product, "Block");

        (await MoveAsync(client, item, 999_999)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await MoveAsync(client, 999_999, product)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Another_account_can_neither_move_my_Item_nor_move_one_into_my_Product()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var aliceProduct = await ProductAsync(alice, "Alice's cheese", "Weight");
        var aliceItem = await ItemAsync(alice, aliceProduct, "Alice's block");
        var bobProduct = await ProductAsync(bob, "Bob's cheese", "Weight");
        var bobItem = await ItemAsync(bob, bobProduct, "Bob's block");

        (await MoveAsync(bob, aliceItem, bobProduct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await MoveAsync(bob, bobItem, aliceProduct)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await alice.GetFromJsonAsync<JsonElement>($"/api/items/{aliceItem}")).GetProperty("productId").GetInt32().Should().Be(aliceProduct);
        (await bob.GetFromJsonAsync<JsonElement>($"/api/items/{bobItem}")).GetProperty("productId").GetInt32().Should().Be(bobProduct);
    }
}
