using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>
/// The Verdict rule, through the cut-offs the server serves: <c>GET /api/products/{id}/cut-offs</c> and
/// <c>GET /api/cut-offs</c>. Items are 1 kg (or 1 L) here, so a Unit price equals the price entered.
/// </summary>
[Collection(ApiHostCollection.Name)]
public sealed class VerdictApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd");

    private static async Task<JsonElement> CutOffsAsync(HttpClient client, int productId) =>
        await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/cut-offs");

    private static async Task<int> StoreAsync(HttpClient client, string name) =>
        (await SightingApiTests.AddStoreAsync(client, name)).GetProperty("id").GetInt32();

    private static async Task<(int ProductId, int ItemId, int StoreId)> OneKiloProductAsync(HttpClient client) =>
        await SightingApiTests.SetUpAsync(client, "Weight", 1);

    private static async Task SeeAsync(HttpClient client, int itemId, int storeId, decimal price, string date) =>
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(itemId, storeId, price, date));

    private static async Task SeeAllAsync(HttpClient client, int itemId, int storeId, params decimal[] prices)
    {
        foreach (var price in prices) await SeeAsync(client, itemId, storeId, price, Day(DateOnly.FromDateTime(DateTime.UtcNow)));
    }

    private static string Ago(int days) => Day(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-days));

    private static decimal Number(JsonElement e, string name) => e.GetProperty(name).GetDecimal();

    [Fact]
    public async Task A_Product_with_no_Sightings_has_not_enough_history()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, _, _) = await OneKiloProductAsync(client);

        var cutOffs = await CutOffsAsync(client, productId);

        cutOffs.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(
            ["productId", "status", "sightingCount", "bestPriceAtOrBelow", "bestPriceSeenAt", "typicalPrice", "dealBelow", "plausibleRange"]);
        cutOffs.GetProperty("productId").GetInt32().Should().Be(productId);
        cutOffs.GetProperty("status").GetString().Should().Be("NotEnoughHistory");
        cutOffs.GetProperty("sightingCount").GetInt32().Should().Be(0);
        foreach (var name in new[] { "bestPriceAtOrBelow", "bestPriceSeenAt", "typicalPrice", "dealBelow", "plausibleRange" })
            cutOffs.GetProperty(name).ValueKind.Should().Be(JsonValueKind.Null, name);
    }

    [Fact]
    public async Task Two_Sightings_are_not_enough_history_but_what_is_known_is_still_returned()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await OneKiloProductAsync(client);
        await SeeAllAsync(client, itemId, storeId, 4m, 6m);

        var cutOffs = await CutOffsAsync(client, productId);

        cutOffs.GetProperty("status").GetString().Should().Be("NotEnoughHistory");
        cutOffs.GetProperty("sightingCount").GetInt32().Should().Be(2);
        Number(cutOffs, "bestPriceAtOrBelow").Should().Be(4m);
        Number(cutOffs, "typicalPrice").Should().Be(5m);
    }

    [Fact]
    public async Task Three_Sightings_are_enough_and_the_typical_price_is_the_median()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await OneKiloProductAsync(client);
        await SeeAllAsync(client, itemId, storeId, 9m, 4m, 5m);

        var cutOffs = await CutOffsAsync(client, productId);

        cutOffs.GetProperty("status").GetString().Should().Be("Ready");
        Number(cutOffs, "typicalPrice").Should().Be(5m);
    }

    [Fact]
    public async Task With_an_even_count_the_typical_price_is_the_mean_of_the_two_middle_values()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await OneKiloProductAsync(client);
        await SeeAllAsync(client, itemId, storeId, 10m, 2m, 4m, 5m);

        var cutOffs = await CutOffsAsync(client, productId);

        Number(cutOffs, "typicalPrice").Should().Be(4.5m);
    }

    [Fact]
    public async Task The_deal_threshold_is_the_typical_price_less_the_deal_margin_and_the_plausible_range_is_a_third_to_three_times()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await OneKiloProductAsync(client);
        await SeeAllAsync(client, itemId, storeId, 10m, 10m, 10m);

        var cutOffs = await CutOffsAsync(client, productId);

        Number(cutOffs, "dealBelow").Should().Be(9m); // default margin 10%
        var range = cutOffs.GetProperty("plausibleRange");
        Number(range, "low").Should().Be(3.3333m);
        Number(range, "high").Should().Be(30m);
    }

    [Fact]
    public async Task Changing_the_deal_margin_changes_the_deal_threshold()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await OneKiloProductAsync(client);
        await SeeAllAsync(client, itemId, storeId, 10m, 10m, 10m);

        await client.PutAsJsonAsync("/api/settings", new { currencySymbol = "$", displayUnits = "Metric", lookbackDays = 180, dealMarginPercent = 25 });

        Number(await CutOffsAsync(client, productId), "dealBelow").Should().Be(7.5m);
    }

    [Fact]
    public async Task The_best_price_is_the_lowest_Unit_price_with_where_and_when_it_was_seen()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, maxi) = await OneKiloProductAsync(client);
        var iga = await StoreAsync(client, "IGA");
        await SeeAsync(client, itemId, maxi, 6m, Ago(5));
        await SeeAsync(client, itemId, iga, 3.5m, Ago(4));
        await SeeAsync(client, itemId, maxi, 5m, Ago(3));

        var best = await CutOffsAsync(client, productId);

        Number(best, "bestPriceAtOrBelow").Should().Be(3.5m);
        best.GetProperty("bestPriceSeenAt").GetProperty("storeName").GetString().Should().Be("IGA");
        best.GetProperty("bestPriceSeenAt").GetProperty("date").GetString().Should().Be(Ago(4));
    }

    [Fact]
    public async Task When_the_best_price_is_tied_the_most_recent_Sighting_gives_the_Store_and_date()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, maxi) = await OneKiloProductAsync(client);
        var iga = await StoreAsync(client, "IGA");
        await SeeAsync(client, itemId, iga, 3m, Ago(2));
        await SeeAsync(client, itemId, maxi, 3m, Ago(4));
        await SeeAsync(client, itemId, maxi, 8m, Ago(1));

        var best = (await CutOffsAsync(client, productId)).GetProperty("bestPriceSeenAt");

        best.GetProperty("storeName").GetString().Should().Be("IGA");
        best.GetProperty("date").GetString().Should().Be(Ago(2));
    }

    [Fact]
    public async Task Unit_prices_are_compared_across_every_Item_and_Store_of_the_Product()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, maxi) = await SightingApiTests.SetUpAsync(client, "Volume", 2);
        var bigItem = (await CatalogApiTests.CreateItemAsync(client, productId, "Value 4 L", null, 4)).GetProperty("id").GetInt32();
        var iga = await StoreAsync(client, "IGA");
        var today = Day(DateOnly.FromDateTime(DateTime.UtcNow));
        await SeeAsync(client, itemId, maxi, 5m, today); // 2.50 / L
        await SeeAsync(client, bigItem, iga, 8m, today); // 2.00 / L
        await SeeAsync(client, bigItem, maxi, 12m, today); // 3.00 / L

        var cutOffs = await CutOffsAsync(client, productId);

        cutOffs.GetProperty("status").GetString().Should().Be("Ready");
        Number(cutOffs, "bestPriceAtOrBelow").Should().Be(2m);
        cutOffs.GetProperty("bestPriceSeenAt").GetProperty("storeName").GetString().Should().Be("IGA");
        Number(cutOffs, "typicalPrice").Should().Be(2.5m);
    }

    [Fact]
    public async Task Only_Sightings_inside_the_lookback_window_count_and_one_exactly_on_the_edge_does()
    {
        using var host = new ApiTestHost();
        var client = await host.SignedInClientAsync();
        var (productId, itemId, storeId) = await OneKiloProductAsync(client);
        var today = DateOnly.FromDateTime(host.Clock.Now.UtcDateTime);
        await SeeAsync(client, itemId, storeId, 1m, Day(today.AddDays(-181))); // a day too old
        await SeeAsync(client, itemId, storeId, 6m, Day(today.AddDays(-180))); // on the edge
        await SeeAsync(client, itemId, storeId, 8m, Day(today));
        await SeeAsync(client, itemId, storeId, 10m, Day(today));

        var cutOffs = await CutOffsAsync(client, productId);

        cutOffs.GetProperty("sightingCount").GetInt32().Should().Be(3);
        cutOffs.GetProperty("status").GetString().Should().Be("Ready");
        Number(cutOffs, "bestPriceAtOrBelow").Should().Be(6m);
        Number(cutOffs, "typicalPrice").Should().Be(8m);
    }

    [Fact]
    public async Task As_the_clock_moves_a_Sighting_leaves_the_window_the_day_it_becomes_too_old()
    {
        using var host = new ApiTestHost();
        var client = await host.SignedInClientAsync();
        var (productId, itemId, storeId) = await OneKiloProductAsync(client);
        var today = DateOnly.FromDateTime(host.Clock.Now.UtcDateTime);
        await SeeAsync(client, itemId, storeId, 2m, Day(today.AddDays(-179)));
        await SeeAsync(client, itemId, storeId, 4m, Day(today));
        await SeeAsync(client, itemId, storeId, 6m, Day(today));
        (await CutOffsAsync(client, productId)).GetProperty("sightingCount").GetInt32().Should().Be(3);

        host.Clock.Advance(TimeSpan.FromDays(1)); // now exactly 180 days old: still counts
        (await CutOffsAsync(client, productId)).GetProperty("sightingCount").GetInt32().Should().Be(3);

        host.Clock.Advance(TimeSpan.FromDays(1)); // 181 days old: out
        var cutOffs = await CutOffsAsync(client, productId);
        cutOffs.GetProperty("sightingCount").GetInt32().Should().Be(2);
        cutOffs.GetProperty("status").GetString().Should().Be("NotEnoughHistory");
    }

    [Fact]
    public async Task The_lookback_window_is_an_account_setting()
    {
        using var host = new ApiTestHost();
        var client = await host.SignedInClientAsync();
        var (productId, itemId, storeId) = await OneKiloProductAsync(client);
        var today = DateOnly.FromDateTime(host.Clock.Now.UtcDateTime);
        await SeeAsync(client, itemId, storeId, 5m, Day(today.AddDays(-30)));
        await SeeAsync(client, itemId, storeId, 5m, Day(today.AddDays(-10)));
        await SeeAsync(client, itemId, storeId, 5m, Day(today));

        await client.PutAsJsonAsync("/api/settings", new { currencySymbol = "$", displayUnits = "Metric", lookbackDays = 10, dealMarginPercent = 10 });

        var cutOffs = await CutOffsAsync(client, productId);
        cutOffs.GetProperty("sightingCount").GetInt32().Should().Be(2);
        cutOffs.GetProperty("status").GetString().Should().Be("NotEnoughHistory");
    }

    [Fact]
    public async Task Another_Products_Sightings_do_not_count()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await OneKiloProductAsync(client);
        var other = await CatalogApiTests.CreateProductAsync(client, "Butter", "Weight");
        var otherItem = (await CatalogApiTests.CreateItemAsync(client, other.GetProperty("id").GetInt32(), "Butter 1 kg", null, 1)).GetProperty("id").GetInt32();
        await SeeAllAsync(client, itemId, storeId, 5m, 5m);
        await SeeAllAsync(client, otherItem, storeId, 1m);

        var cutOffs = await CutOffsAsync(client, productId);

        cutOffs.GetProperty("sightingCount").GetInt32().Should().Be(2);
        Number(cutOffs, "bestPriceAtOrBelow").Should().Be(5m);
    }

    [Fact]
    public async Task An_unknown_Product_has_no_cut_offs()
    {
        var client = await Host.SignedInClientAsync();

        (await client.GetAsync("/api/products/999999/cut-offs")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_bulk_form_has_the_cut_offs_of_every_Product_of_the_account()
    {
        var client = await Host.SignedInClientAsync();
        var (readyProduct, itemId, storeId) = await OneKiloProductAsync(client);
        await SeeAllAsync(client, itemId, storeId, 4m, 5m, 6m);
        var empty = (await CatalogApiTests.CreateProductAsync(client, "Butter", "Weight")).GetProperty("id").GetInt32();

        var all = await client.GetFromJsonAsync<JsonElement>("/api/cut-offs");

        var byProduct = all.EnumerateArray().ToDictionary(c => c.GetProperty("productId").GetInt32());
        byProduct.Keys.Should().BeEquivalentTo([readyProduct, empty]);
        byProduct[readyProduct].GetProperty("status").GetString().Should().Be("Ready");
        Number(byProduct[readyProduct], "typicalPrice").Should().Be(5m);
        byProduct[empty].GetProperty("status").GetString().Should().Be("NotEnoughHistory");
    }

    [Fact]
    public async Task Another_accounts_Sightings_never_count_and_its_Products_are_not_found()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var (aliceProduct, aliceItem, aliceStore) = await OneKiloProductAsync(alice);
        await SeeAllAsync(alice, aliceItem, aliceStore, 4m, 5m, 6m);
        var (bobProduct, _, _) = await OneKiloProductAsync(bob);

        (await bob.GetAsync($"/api/products/{aliceProduct}/cut-offs")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var bobs = await bob.GetFromJsonAsync<JsonElement>("/api/cut-offs");
        bobs.EnumerateArray().Select(c => c.GetProperty("productId").GetInt32()).Should().Equal(bobProduct);
        bobs[0].GetProperty("sightingCount").GetInt32().Should().Be(0);
    }
}
