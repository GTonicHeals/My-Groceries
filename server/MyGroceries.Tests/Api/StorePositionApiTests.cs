using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>A Store's position: given when GPS detection creates it, or set later on a Store added by name.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class StorePositionApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    private static int Id(JsonElement e) => e.GetProperty("id").GetInt32();

    private static Task<HttpResponseMessage> SetAsync(HttpClient client, int id, object body) =>
        client.PutAsJsonAsync($"/api/stores/{id}/position", body);

    [Fact]
    public async Task A_Store_is_created_with_a_position()
    {
        var client = await Host.SignedInClientAsync();

        var res = await client.PostAsJsonAsync("/api/stores", new { name = "Maxi Laurier", latitude = 45.5017, longitude = -73.5673 });

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var store = await res.Content.ReadFromJsonAsync<JsonElement>();
        store.GetProperty("latitude").GetDouble().Should().Be(45.5017);
        store.GetProperty("longitude").GetDouble().Should().Be(-73.5673);
        var listed = (await client.GetFromJsonAsync<JsonElement>("/api/stores"))[0];
        listed.GetProperty("latitude").GetDouble().Should().Be(45.5017);
    }

    [Fact]
    public async Task A_Store_is_created_without_a_position_by_default()
    {
        var client = await Host.SignedInClientAsync();

        var store = await SightingApiTests.AddStoreAsync(client);

        store.GetProperty("latitude").ValueKind.Should().Be(JsonValueKind.Null);
        store.GetProperty("longitude").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_new_Stores_position_needs_both_coordinates_in_range()
    {
        var client = await Host.SignedInClientAsync();

        foreach (var body in new object[]
                 {
                     new { name = "A", latitude = 45.5 },
                     new { name = "B", longitude = -73.5 },
                     new { name = "C", latitude = 90.1, longitude = 0 },
                     new { name = "D", latitude = -90.1, longitude = 0 },
                     new { name = "E", latitude = 0, longitude = 180.1 },
                     new { name = "F", latitude = 0, longitude = -180.1 },
                 })
            (await client.PostAsJsonAsync("/api/stores", body)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await client.GetFromJsonAsync<JsonElement>("/api/stores")).GetArrayLength().Should().Be(0);
        (await client.PostAsJsonAsync("/api/stores", new { name = "Edge", latitude = 90, longitude = -180 })).StatusCode
            .Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_Stores_position_is_set_and_replaced_without_touching_its_name_or_Chain()
    {
        var client = await Host.SignedInClientAsync();
        var chain = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        var store = Id(await SightingApiTests.AddStoreAsync(client, "Maxi Laurier"));
        await client.PutAsJsonAsync($"/api/stores/{store}", new { name = "Maxi Laurier", chainId = chain });

        var res = await SetAsync(client, store, new { latitude = 45.5, longitude = -73.6 });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var saved = await res.Content.ReadFromJsonAsync<JsonElement>();
        saved.GetProperty("latitude").GetDouble().Should().Be(45.5);
        saved.GetProperty("longitude").GetDouble().Should().Be(-73.6);
        saved.GetProperty("name").GetString().Should().Be("Maxi Laurier");
        saved.GetProperty("chainId").GetInt32().Should().Be(chain);
        (await SetAsync(client, store, new { latitude = 46.0, longitude = -74.0 })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetFromJsonAsync<JsonElement>("/api/stores"))[0].GetProperty("latitude").GetDouble().Should().Be(46.0);
    }

    [Fact]
    public async Task Renaming_a_Store_keeps_its_position()
    {
        var client = await Host.SignedInClientAsync();
        var store = Id(await SightingApiTests.AddStoreAsync(client));
        await SetAsync(client, store, new { latitude = 45.5, longitude = -73.6 });

        await client.PutAsJsonAsync($"/api/stores/{store}", new { name = "Renamed", chainId = (int?)null });

        (await client.GetFromJsonAsync<JsonElement>("/api/stores"))[0].GetProperty("longitude").GetDouble().Should().Be(-73.6);
    }

    [Fact]
    public async Task Setting_a_position_needs_both_coordinates_in_range_and_a_known_Store()
    {
        var client = await Host.SignedInClientAsync();
        var store = Id(await SightingApiTests.AddStoreAsync(client));

        foreach (var body in new object[]
                 {
                     new { },
                     new { latitude = 45.5 },
                     new { longitude = -73.5 },
                     new { latitude = 91, longitude = 0 },
                     new { latitude = 0, longitude = -181 },
                 })
            (await SetAsync(client, store, body)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await client.GetFromJsonAsync<JsonElement>("/api/stores"))[0].GetProperty("latitude").ValueKind.Should().Be(JsonValueKind.Null);
        (await SetAsync(client, 99999, new { latitude = 0, longitude = 0 })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Another_account_cannot_set_my_Stores_position()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var store = Id(await SightingApiTests.AddStoreAsync(alice, "Alice's corner shop"));

        (await SetAsync(bob, store, new { latitude = 1, longitude = 1 })).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await alice.GetFromJsonAsync<JsonElement>("/api/stores"))[0].GetProperty("latitude").ValueKind.Should().Be(JsonValueKind.Null);
    }
}
