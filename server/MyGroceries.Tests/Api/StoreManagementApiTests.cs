using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>Renaming, removing and grouping Stores into Chains (<c>/api/stores</c>, <c>/api/chains</c>).</summary>
[Collection(ApiHostCollection.Name)]
public sealed class StoreManagementApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    public static async Task<JsonElement> AddChainAsync(HttpClient client, string name)
    {
        var res = await client.PostAsJsonAsync("/api/chains", new { name });
        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Task<HttpResponseMessage> EditStoreAsync(HttpClient client, int id, string name, int? chainId = null) =>
        client.PutAsJsonAsync($"/api/stores/{id}", new { name, chainId });

    private static async Task<JsonElement> StoreAsync(HttpClient client, int id) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/stores")).EnumerateArray().Single(s => s.GetProperty("id").GetInt32() == id);

    private static int Id(JsonElement e) => e.GetProperty("id").GetInt32();

    private static async Task<JsonElement> BodyAsync(Task<HttpResponseMessage> call) =>
        await (await call).Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task A_Store_is_renamed_and_keeps_its_Sightings()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SightingApiTests.SetUpAsync(client);
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(itemId, storeId, 5m));

        var res = await EditStoreAsync(client, storeId, "  Maxi Laurier-Est ");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var store = await res.Content.ReadFromJsonAsync<JsonElement>();
        store.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(["id", "name", "latitude", "longitude", "chainId"]);
        store.GetProperty("name").GetString().Should().Be("Maxi Laurier-Est");
        store.GetProperty("chainId").ValueKind.Should().Be(JsonValueKind.Null);
        var history = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/sightings");
        history[0].GetProperty("storeName").GetString().Should().Be("Maxi Laurier-Est");
    }

    [Fact]
    public async Task A_Store_rename_needs_a_name_of_at_most_100_characters()
    {
        var client = await Host.SignedInClientAsync();
        var id = Id(await SightingApiTests.AddStoreAsync(client));

        (await EditStoreAsync(client, id, "  ")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await EditStoreAsync(client, id, new string('a', 101))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await EditStoreAsync(client, id, new string('a', 100))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await EditStoreAsync(client, 99999, "Nowhere")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Branches_of_one_Chain_stay_separate_Stores_with_separate_Sightings()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, laurier) = await SightingApiTests.SetUpAsync(client);
        var other = Id(await SightingApiTests.AddStoreAsync(client, "Maxi Laurier"));
        var maxi = Id(await AddChainAsync(client, "Maxi"));
        (await EditStoreAsync(client, laurier, "Maxi", maxi)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await EditStoreAsync(client, other, "Maxi", maxi)).StatusCode.Should().Be(HttpStatusCode.OK);
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(itemId, laurier, 5m));
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(itemId, other, 3m));

        var stores = (await client.GetFromJsonAsync<JsonElement>("/api/stores")).EnumerateArray().ToList();
        var history = (await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/sightings")).EnumerateArray().ToList();

        stores.Should().HaveCount(2);
        stores.Select(s => s.GetProperty("chainId").GetInt32()).Should().Equal(maxi, maxi);
        history.Select(h => (h.GetProperty("storeId").GetInt32(), h.GetProperty("price").GetDecimal()))
            .Should().BeEquivalentTo([(laurier, 5m), (other, 3m)]);
    }

    [Fact]
    public async Task A_Store_is_put_in_a_Chain_and_taken_out_again()
    {
        var client = await Host.SignedInClientAsync();
        var id = Id(await SightingApiTests.AddStoreAsync(client));
        var maxi = Id(await AddChainAsync(client, "Maxi"));
        var iga = Id(await AddChainAsync(client, "IGA"));

        (await BodyAsync(EditStoreAsync(client, id, "Maxi Laurier", maxi))).GetProperty("chainId").GetInt32().Should().Be(maxi);
        (await BodyAsync(EditStoreAsync(client, id, "Maxi Laurier", iga))).GetProperty("chainId").GetInt32().Should().Be(iga);
        (await BodyAsync(EditStoreAsync(client, id, "Maxi Laurier"))).GetProperty("chainId").ValueKind.Should().Be(JsonValueKind.Null);
        (await StoreAsync(client, id)).GetProperty("chainId").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_Store_cannot_be_put_in_a_Chain_that_does_not_exist()
    {
        var client = await Host.SignedInClientAsync();
        var id = Id(await SightingApiTests.AddStoreAsync(client));

        (await EditStoreAsync(client, id, "Renamed", 99999)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await StoreAsync(client, id)).GetProperty("name").GetString().Should().Be("Maxi Laurier");
    }

    [Fact]
    public async Task A_Store_without_Sightings_is_removed()
    {
        var client = await Host.SignedInClientAsync();
        var id = Id(await SightingApiTests.AddStoreAsync(client, "Closed down"));

        (await client.DeleteAsync($"/api/stores/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await client.GetFromJsonAsync<JsonElement>("/api/stores")).EnumerateArray().Should().BeEmpty();
        (await client.DeleteAsync($"/api/stores/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_Store_with_Sightings_is_not_removed_and_the_Verdict_still_names_it()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SightingApiTests.SetUpAsync(client);
        var iga = Id(await SightingApiTests.AddStoreAsync(client, "IGA"));
        var cheap = Guid.NewGuid();
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(itemId, storeId, 2m, id: cheap));
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(itemId, iga, 6m));
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(itemId, iga, 7m));

        var res = await client.DeleteAsync($"/api/stores/{storeId}");

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()
            .Should().Contain("1 Sighting").And.Contain("cannot be removed");
        var cutOffs = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/cut-offs");
        cutOffs.GetProperty("bestPriceSeenAt").GetProperty("storeName").GetString().Should().Be("Maxi Laurier");
        (await StoreAsync(client, storeId)).GetProperty("name").GetString().Should().Be("Maxi Laurier");

        // Once its Sightings are gone, the Store can be removed.
        (await client.DeleteAsync($"/api/sightings/{cheap}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.DeleteAsync($"/api/stores/{storeId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Chains_are_created_listed_by_name_renamed_and_removed()
    {
        var client = await Host.SignedInClientAsync();
        await AddChainAsync(client, "maxi");
        var iga = await AddChainAsync(client, "  IGA ");
        await AddChainAsync(client, "Adonis");
        iga.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(["id", "name"]);
        iga.GetProperty("name").GetString().Should().Be("IGA");

        var renamed = await client.PutAsJsonAsync($"/api/chains/{Id(iga)}", new { name = "IGA Extra" });

        renamed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetFromJsonAsync<JsonElement>("/api/chains")).EnumerateArray()
            .Select(c => c.GetProperty("name").GetString()).Should().Equal("Adonis", "IGA Extra", "maxi");
        (await client.DeleteAsync($"/api/chains/{Id(iga)}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetFromJsonAsync<JsonElement>("/api/chains")).GetArrayLength().Should().Be(2);
        (await client.DeleteAsync($"/api/chains/{Id(iga)}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.PutAsJsonAsync("/api/chains/99999", new { name = "x" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_Chain_name_is_required_short_and_unique_ignoring_case()
    {
        var client = await Host.SignedInClientAsync();
        var maxi = await AddChainAsync(client, "Maxi");
        var iga = await AddChainAsync(client, "IGA");

        (await client.PostAsJsonAsync("/api/chains", new { name = " " })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync("/api/chains", new { name = new string('a', 101) })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var duplicate = await client.PostAsJsonAsync("/api/chains", new { name = " MAXI" });
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString().Should().Contain("MAXI");
        (await client.PutAsJsonAsync($"/api/chains/{Id(iga)}", new { name = "maxi" })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        // Renaming a Chain to a different casing of its own name is fine.
        (await client.PutAsJsonAsync($"/api/chains/{Id(maxi)}", new { name = "MAXI" })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Removing_a_Chain_detaches_its_Stores_and_keeps_their_Sightings()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SightingApiTests.SetUpAsync(client);
        var maxi = Id(await AddChainAsync(client, "Maxi"));
        await EditStoreAsync(client, storeId, "Maxi Laurier", maxi);
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(itemId, storeId, 5m));

        (await client.DeleteAsync($"/api/chains/{maxi}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var store = await StoreAsync(client, storeId);
        store.GetProperty("name").GetString().Should().Be("Maxi Laurier");
        store.GetProperty("chainId").ValueKind.Should().Be(JsonValueKind.Null);
        (await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/sightings")).GetArrayLength().Should().Be(1);
    }
}
