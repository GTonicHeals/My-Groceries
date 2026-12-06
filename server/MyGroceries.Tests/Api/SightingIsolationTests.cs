using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>Another account's Stores and Sightings are invisible, and cannot be referenced or touched.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class SightingIsolationTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    [Fact]
    public async Task Store_lists_never_include_another_accounts_stores()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        await SightingApiTests.AddStoreAsync(alice, "Alice's corner shop");
        await SightingApiTests.AddStoreAsync(bob, "Bob's market");

        var bobs = await bob.GetFromJsonAsync<JsonElement>("/api/stores");

        bobs.EnumerateArray().Select(s => s.GetProperty("name").GetString()).Should().Equal("Bob's market");
    }

    [Fact]
    public async Task Another_account_gets_404_on_my_sighting_and_my_product_history()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var (productId, itemId, storeId) = await SightingApiTests.SetUpAsync(alice);
        var id = Guid.NewGuid();
        await SightingApiTests.RecordAsync(alice, SightingApiTests.Body(itemId, storeId, 5m, id: id));
        var (_, bobItem, bobStore) = await SightingApiTests.SetUpAsync(bob);

        (await bob.PutAsJsonAsync($"/api/sightings/{id}",
            new { itemId = bobItem, storeId = bobStore, date = "2026-12-05", price = 1m, isSpecial = false }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.DeleteAsync($"/api/sightings/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.GetAsync($"/api/products/{productId}/sightings")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var mine = (await alice.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/sightings"))[0];
        mine.GetProperty("price").GetDecimal().Should().Be(5m);
    }

    [Fact]
    public async Task A_sighting_cannot_reference_another_accounts_item_or_store()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var (aliceProduct, aliceItem, aliceStore) = await SightingApiTests.SetUpAsync(alice);
        var (_, bobItem, bobStore) = await SightingApiTests.SetUpAsync(bob);
        var own = Guid.NewGuid();
        await SightingApiTests.RecordAsync(bob, SightingApiTests.Body(bobItem, bobStore, id: own));

        (await bob.PostAsJsonAsync("/api/sightings", SightingApiTests.Body(aliceItem, bobStore))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await bob.PostAsJsonAsync("/api/sightings", SightingApiTests.Body(bobItem, aliceStore))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await bob.PutAsJsonAsync($"/api/sightings/{own}",
            new { itemId = aliceItem, storeId = bobStore, date = "2026-12-05", price = 1m, isSpecial = false }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await bob.PutAsJsonAsync($"/api/sightings/{own}",
            new { itemId = bobItem, storeId = aliceStore, date = "2026-12-05", price = 1m, isSpecial = false }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await alice.GetFromJsonAsync<JsonElement>($"/api/products/{aliceProduct}/sightings")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Reusing_another_accounts_sighting_id_creates_my_own_and_leaves_theirs_alone()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var (aliceProduct, aliceItem, aliceStore) = await SightingApiTests.SetUpAsync(alice);
        var (bobProduct, bobItem, bobStore) = await SightingApiTests.SetUpAsync(bob);
        var id = Guid.NewGuid();
        await SightingApiTests.RecordAsync(alice, SightingApiTests.Body(aliceItem, aliceStore, 5m, id: id));

        var res = await bob.PostAsJsonAsync("/api/sightings", SightingApiTests.Body(bobItem, bobStore, 7m, id: id));

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var bobs = (await bob.GetFromJsonAsync<JsonElement>($"/api/products/{bobProduct}/sightings"))[0];
        bobs.GetProperty("price").GetDecimal().Should().Be(7m);
        var alices = await alice.GetFromJsonAsync<JsonElement>($"/api/products/{aliceProduct}/sightings");
        alices.GetArrayLength().Should().Be(1);
        alices[0].GetProperty("price").GetDecimal().Should().Be(5m);
    }
}
