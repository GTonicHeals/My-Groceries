using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>Another account's Products and Items are invisible: 404 by id, absent from lists and search.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class CatalogIsolationTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    [Fact]
    public async Task Another_account_gets_404_on_my_product_by_id()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var id = (await CatalogApiTests.CreateProductAsync(alice, "Alice's milk")).GetProperty("id").GetInt32();
        await CatalogApiTests.CreateItemAsync(alice, id);

        (await bob.GetAsync($"/api/products/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.PutAsJsonAsync($"/api/products/{id}", new { name = "Bob's now" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.DeleteAsync($"/api/products/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.PostAsJsonAsync($"/api/products/{id}/items", new { name = "Sneaky", packageSize = 1 }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        var mine = await alice.GetFromJsonAsync<JsonElement>($"/api/products/{id}");
        mine.GetProperty("name").GetString().Should().Be("Alice's milk");
        mine.GetProperty("items").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Another_account_gets_404_on_my_item_by_id()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var productId = (await CatalogApiTests.CreateProductAsync(alice)).GetProperty("id").GetInt32();
        var itemId = (await CatalogApiTests.CreateItemAsync(alice, productId)).GetProperty("id").GetInt32();

        (await bob.GetAsync($"/api/items/{itemId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.PutAsJsonAsync($"/api/items/{itemId}", new { name = "Bob's", packageSize = 9 })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.DeleteAsync($"/api/items/{itemId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var mine = await alice.GetFromJsonAsync<JsonElement>($"/api/items/{itemId}");
        mine.GetProperty("name").GetString().Should().Be("Natrel 2% milk 2 L");
        mine.GetProperty("packageSize").GetDouble().Should().Be(2);
    }

    [Fact]
    public async Task Lists_and_search_never_include_another_accounts_records()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var id = (await CatalogApiTests.CreateProductAsync(alice, $"{tag} cheese", "Weight")).GetProperty("id").GetInt32();
        await CatalogApiTests.CreateItemAsync(alice, id, $"{tag} cheddar", $"Brand{tag}", 0.2);

        (await bob.GetFromJsonAsync<JsonElement>("/api/products")).GetArrayLength().Should().Be(0);
        (await bob.GetFromJsonAsync<JsonElement>($"/api/products?q={tag}")).GetArrayLength().Should().Be(0);
        (await bob.GetFromJsonAsync<JsonElement>($"/api/products?q=Brand{tag}")).GetArrayLength().Should().Be(0);
        (await alice.GetFromJsonAsync<JsonElement>($"/api/products?q={tag}")).GetArrayLength().Should().Be(1);
    }
}
