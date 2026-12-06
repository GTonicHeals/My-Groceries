using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>Another account's Stores and Chains are invisible and cannot be changed, removed or referenced.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class StoreIsolationTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    private static int Id(JsonElement e) => e.GetProperty("id").GetInt32();

    [Fact]
    public async Task Chain_lists_never_include_another_accounts_chains()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        await StoreManagementApiTests.AddChainAsync(alice, "Alice's Chain");
        await StoreManagementApiTests.AddChainAsync(bob, "Bob's Chain");

        var bobs = await bob.GetFromJsonAsync<JsonElement>("/api/chains");

        bobs.EnumerateArray().Select(c => c.GetProperty("name").GetString()).Should().Equal("Bob's Chain");
    }

    [Fact]
    public async Task Another_account_gets_404_when_changing_or_removing_my_Store()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var store = Id(await SightingApiTests.AddStoreAsync(alice, "Alice's corner shop"));

        (await bob.PutAsJsonAsync($"/api/stores/{store}", new { name = "Hijacked" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.DeleteAsync($"/api/stores/{store}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var mine = await alice.GetFromJsonAsync<JsonElement>("/api/stores");
        mine.EnumerateArray().Select(s => s.GetProperty("name").GetString()).Should().Equal("Alice's corner shop");
    }

    [Fact]
    public async Task Another_account_gets_404_when_renaming_or_removing_my_Chain()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var chain = Id(await StoreManagementApiTests.AddChainAsync(alice, "Maxi"));

        (await bob.PutAsJsonAsync($"/api/chains/{chain}", new { name = "Hijacked" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.DeleteAsync($"/api/chains/{chain}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await alice.GetFromJsonAsync<JsonElement>("/api/chains"))[0].GetProperty("name").GetString().Should().Be("Maxi");
    }

    [Fact]
    public async Task A_Store_cannot_be_put_in_another_accounts_Chain()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var aliceChain = Id(await StoreManagementApiTests.AddChainAsync(alice, "Maxi"));
        var bobStore = Id(await SightingApiTests.AddStoreAsync(bob, "Bob's market"));

        var res = await bob.PutAsJsonAsync($"/api/stores/{bobStore}", new { name = "Bob's market", chainId = aliceChain });

        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.GetFromJsonAsync<JsonElement>("/api/stores"))[0].GetProperty("chainId").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task The_same_Chain_name_is_allowed_in_two_accounts()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        await StoreManagementApiTests.AddChainAsync(alice, "Maxi");

        await StoreManagementApiTests.AddChainAsync(bob, "Maxi");
    }

    [Fact]
    public async Task Removing_my_Chain_leaves_another_accounts_Stores_alone()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var aliceChain = Id(await StoreManagementApiTests.AddChainAsync(alice, "Maxi"));
        var bobChain = Id(await StoreManagementApiTests.AddChainAsync(bob, "Maxi"));
        var bobStore = Id(await SightingApiTests.AddStoreAsync(bob, "Maxi Laurier"));
        await bob.PutAsJsonAsync($"/api/stores/{bobStore}", new { name = "Maxi Laurier", chainId = bobChain });

        (await alice.DeleteAsync($"/api/chains/{aliceChain}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await bob.GetFromJsonAsync<JsonElement>("/api/stores"))[0].GetProperty("chainId").GetInt32().Should().Be(bobChain);
    }
}
