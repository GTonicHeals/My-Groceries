using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>Stores and Sightings: <c>/api/stores</c>, <c>/api/sightings</c>, <c>/api/products/{id}/sightings</c>.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class SightingApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    public static async Task<JsonElement> AddStoreAsync(HttpClient client, string name = "Maxi Laurier")
    {
        var res = await client.PostAsJsonAsync("/api/stores", new { name });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    public static object Body(int itemId, int storeId, decimal price = 4.99m, string date = "2026-12-05", bool isSpecial = false, Guid? id = null) =>
        new { id = id ?? Guid.NewGuid(), itemId, storeId, date, price, isSpecial };

    public static async Task<JsonElement> RecordAsync(HttpClient client, object body)
    {
        var res = await client.PostAsJsonAsync("/api/sightings", body);
        res.IsSuccessStatusCode.Should().BeTrue(await res.Content.ReadAsStringAsync());
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>A Product with one Item of the given size and a Store, for the account behind <paramref name="client"/>.</summary>
    public static async Task<(int ProductId, int ItemId, int StoreId)> SetUpAsync(
        HttpClient client, string measure = "Volume", double packageSize = 2)
    {
        var product = await CatalogApiTests.CreateProductAsync(client, "2% milk", measure);
        var productId = product.GetProperty("id").GetInt32();
        var item = await CatalogApiTests.CreateItemAsync(client, productId, packageSize: packageSize);
        var store = await AddStoreAsync(client);
        return (productId, item.GetProperty("id").GetInt32(), store.GetProperty("id").GetInt32());
    }

    private static Task<JsonElement> HistoryAsync(HttpClient client, int productId) =>
        client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/sightings");

    [Fact]
    public async Task Stores_are_added_by_name_and_listed_by_name()
    {
        var client = await Host.SignedInClientAsync();

        var added = await AddStoreAsync(client, "  maxi laurier ");
        await AddStoreAsync(client, "IGA");
        await AddStoreAsync(client, "Adonis");

        added.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(["id", "name", "latitude", "longitude", "chainId"]);
        added.GetProperty("name").GetString().Should().Be("maxi laurier");
        added.GetProperty("latitude").ValueKind.Should().Be(JsonValueKind.Null);
        added.GetProperty("longitude").ValueKind.Should().Be(JsonValueKind.Null);
        var list = await client.GetFromJsonAsync<JsonElement>("/api/stores");
        list.EnumerateArray().Select(s => s.GetProperty("name").GetString()).Should().Equal("Adonis", "IGA", "maxi laurier");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_store_needs_a_name(string name)
    {
        var client = await Host.SignedInClientAsync();

        var res = await client.PostAsJsonAsync("/api/stores", new { name });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString().Should().Be("Name is required.");
    }

    [Fact]
    public async Task A_store_name_is_limited_to_100_characters()
    {
        var client = await Host.SignedInClientAsync();

        (await client.PostAsJsonAsync("/api/stores", new { name = new string('a', 101) })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync("/api/stores", new { name = new string('a', 100) })).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Recording_a_sighting_returns_it_with_the_unit_price_of_a_package()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SetUpAsync(client, "Volume", packageSize: 2);
        var id = Guid.NewGuid();

        var res = await client.PostAsJsonAsync("/api/sightings", Body(itemId, storeId, price: 5.00m, isSpecial: true, id: id));

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        res.Headers.Location!.ToString().Should().Be($"/api/sightings/{id}");
        var s = await res.Content.ReadFromJsonAsync<JsonElement>();
        s.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(
            ["id", "itemId", "itemName", "storeId", "storeName", "date", "price", "basis", "isSpecial", "condition", "claimedRegularPrice", "source", "unitPrice"]);
        s.GetProperty("id").GetGuid().Should().Be(id);
        s.GetProperty("itemName").GetString().Should().Be("Natrel 2% milk 2 L");
        s.GetProperty("storeName").GetString().Should().Be("Maxi Laurier");
        s.GetProperty("date").GetString().Should().Be("2026-12-05");
        s.GetProperty("price").GetDecimal().Should().Be(5.00m);
        s.GetProperty("isSpecial").GetBoolean().Should().BeTrue();
        s.GetProperty("source").GetString().Should().Be("Shelf");
        s.GetProperty("unitPrice").GetDecimal().Should().Be(2.5m);
        (await HistoryAsync(client, productId)).GetArrayLength().Should().Be(1);
    }

    [Theory]
    [InlineData("Weight", 0.5, 4.50, 9.0)]   // per kg
    [InlineData("Volume", 2, 4.99, 2.495)]   // per L
    [InlineData("Count", 12, 6.00, 0.5)]     // per each
    [InlineData("Weight", 0.3, 1.00, 3.3333)] // rounded to 4 decimals
    public async Task The_unit_price_is_the_package_price_over_the_items_size_in_base_units(
        string measure, double size, decimal price, decimal expected)
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SetUpAsync(client, measure, size);

        await RecordAsync(client, Body(itemId, storeId, price));

        (await HistoryAsync(client, productId))[0].GetProperty("unitPrice").GetDecimal().Should().Be(expected);
    }

    [Fact]
    public async Task The_unit_price_follows_an_edit_to_the_sighting()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SetUpAsync(client, "Volume", packageSize: 2);
        var id = Guid.NewGuid();
        await RecordAsync(client, Body(itemId, storeId, 5.00m, id: id));
        var otherStore = (await AddStoreAsync(client, "IGA")).GetProperty("id").GetInt32();

        var res = await client.PutAsJsonAsync($"/api/sightings/{id}",
            new { itemId, storeId = otherStore, date = "2026-12-06", price = 3.00m, isSpecial = true });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var edited = (await HistoryAsync(client, productId))[0];
        edited.GetProperty("unitPrice").GetDecimal().Should().Be(1.5m);
        edited.GetProperty("price").GetDecimal().Should().Be(3.00m);
        edited.GetProperty("storeName").GetString().Should().Be("IGA");
        edited.GetProperty("date").GetString().Should().Be("2026-12-06");
        edited.GetProperty("isSpecial").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task The_unit_price_follows_an_edit_to_the_items_size()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SetUpAsync(client, "Volume", packageSize: 2);
        await RecordAsync(client, Body(itemId, storeId, 5.00m));

        var res = await client.PutAsJsonAsync($"/api/items/{itemId}", new { name = "Natrel 2% milk 4 L", brand = "Natrel", packageSize = 4 });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        (await HistoryAsync(client, productId))[0].GetProperty("unitPrice").GetDecimal().Should().Be(1.25m);
    }

    [Fact]
    public async Task An_edit_can_move_a_sighting_to_another_item_of_the_same_account()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SetUpAsync(client, "Volume", packageSize: 2);
        var big = (await CatalogApiTests.CreateItemAsync(client, productId, "Natrel 2% milk 4 L", packageSize: 4)).GetProperty("id").GetInt32();
        var id = Guid.NewGuid();
        await RecordAsync(client, Body(itemId, storeId, 8.00m, id: id));

        await client.PutAsJsonAsync($"/api/sightings/{id}", new { itemId = big, storeId, date = "2026-12-05", price = 8.00m, isSpecial = false });

        var s = (await HistoryAsync(client, productId))[0];
        s.GetProperty("itemName").GetString().Should().Be("Natrel 2% milk 4 L");
        s.GetProperty("unitPrice").GetDecimal().Should().Be(2m);
    }

    [Fact]
    public async Task A_deleted_sighting_leaves_the_history()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SetUpAsync(client);
        var keep = Guid.NewGuid();
        var drop = Guid.NewGuid();
        await RecordAsync(client, Body(itemId, storeId, id: keep));
        await RecordAsync(client, Body(itemId, storeId, id: drop));

        (await client.DeleteAsync($"/api/sightings/{drop}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await HistoryAsync(client, productId)).EnumerateArray().Select(s => s.GetProperty("id").GetGuid()).Should().Equal(keep);
        (await client.DeleteAsync($"/api/sightings/{drop}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_history_is_newest_first_with_its_item_store_date_and_special_flag()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SetUpAsync(client);
        await RecordAsync(client, Body(itemId, storeId, 5m, "2026-11-01"));
        await RecordAsync(client, Body(itemId, storeId, 4m, "2026-12-03", isSpecial: true));
        await RecordAsync(client, Body(itemId, storeId, 6m, "2026-10-15"));

        var history = await HistoryAsync(client, productId);

        history.EnumerateArray().Select(s => s.GetProperty("date").GetString())
            .Should().Equal("2026-12-03", "2026-11-01", "2026-10-15");
        history[0].GetProperty("isSpecial").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task The_history_only_has_that_products_sightings()
    {
        var client = await Host.SignedInClientAsync();
        var (milk, milkItem, store) = await SetUpAsync(client);
        var bread = (await CatalogApiTests.CreateProductAsync(client, "Bread", "Weight")).GetProperty("id").GetInt32();
        var loaf = (await CatalogApiTests.CreateItemAsync(client, bread, "Loaf", packageSize: 0.675)).GetProperty("id").GetInt32();
        await RecordAsync(client, Body(milkItem, store));
        await RecordAsync(client, Body(loaf, store, 3m));

        (await HistoryAsync(client, milk)).GetArrayLength().Should().Be(1);
        (await HistoryAsync(client, bread)).GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task The_history_of_an_unknown_product_is_404()
    {
        var client = await Host.SignedInClientAsync();

        (await client.GetAsync("/api/products/99999/sightings")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sending_the_same_id_again_returns_the_existing_sighting_without_a_duplicate()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SetUpAsync(client);
        var id = Guid.NewGuid();
        var first = await client.PostAsJsonAsync("/api/sightings", Body(itemId, storeId, 5m, id: id));

        // The retry arrives with different values (as if the form were edited meanwhile): nothing changes.
        var retry = await client.PostAsJsonAsync("/api/sightings", Body(itemId, storeId, 9m, "2026-12-07", true, id));

        first.StatusCode.Should().Be(HttpStatusCode.Created);
        retry.StatusCode.Should().Be(HttpStatusCode.OK);
        var again = await retry.Content.ReadFromJsonAsync<JsonElement>();
        again.GetProperty("id").GetGuid().Should().Be(id);
        again.GetProperty("price").GetDecimal().Should().Be(5m);
        var history = await HistoryAsync(client, productId);
        history.GetArrayLength().Should().Be(1);
        history[0].GetProperty("price").GetDecimal().Should().Be(5m);
    }

    [Theory]
    [InlineData("price", 0)]
    [InlineData("price", -1)]
    [InlineData("price", 100001)]
    public async Task A_price_must_be_above_zero_and_reasonable(string field, decimal value)
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SetUpAsync(client);

        var res = await client.PostAsJsonAsync("/api/sightings", Body(itemId, storeId, value));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest, field);
        (await HistoryAsync(client, productId)).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task A_date_is_required()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SetUpAsync(client);

        var res = await client.PostAsJsonAsync("/api/sightings", new { id = Guid.NewGuid(), itemId, storeId, price = 4m, isSpecial = false });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString().Should().Be("Date is required.");
    }

    [Fact]
    public async Task A_sighting_needs_an_existing_item_and_store()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SetUpAsync(client);

        (await client.PostAsJsonAsync("/api/sightings", Body(99999, storeId))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync("/api/sightings", Body(itemId, 99999))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Deleting_an_item_with_sightings_is_refused_with_409_and_keeps_everything()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SetUpAsync(client);
        await RecordAsync(client, Body(itemId, storeId));

        var res = await client.DeleteAsync($"/api/items/{itemId}");

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()
            .Should().Be("This Item has Sightings, so it cannot be deleted. Delete its Sightings first.");
        (await client.GetAsync($"/api/items/{itemId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await HistoryAsync(client, productId)).GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Deleting_a_product_whose_item_has_sightings_is_refused_with_409()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SetUpAsync(client);
        await CatalogApiTests.CreateItemAsync(client, productId, "Other size", packageSize: 1);
        await RecordAsync(client, Body(itemId, storeId));

        var res = await client.DeleteAsync($"/api/products/{productId}");

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()
            .Should().Be("This Product has Sightings, so it cannot be deleted. Delete its Sightings first.");
        (await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}")).GetProperty("items").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task Once_its_sightings_are_deleted_the_item_and_product_can_be_deleted()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SetUpAsync(client);
        var id = Guid.NewGuid();
        await RecordAsync(client, Body(itemId, storeId, id: id));
        await client.DeleteAsync($"/api/sightings/{id}");

        (await client.DeleteAsync($"/api/items/{itemId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.DeleteAsync($"/api/products/{productId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task An_item_without_sightings_is_still_deletable_next_to_one_that_has_them()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SetUpAsync(client);
        var spare = (await CatalogApiTests.CreateItemAsync(client, productId, "Spare", packageSize: 1)).GetProperty("id").GetInt32();
        await RecordAsync(client, Body(itemId, storeId));

        (await client.DeleteAsync($"/api/items/{spare}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}
