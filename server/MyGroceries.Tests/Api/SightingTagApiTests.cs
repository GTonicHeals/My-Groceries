using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>
/// Tags as they are printed: per-weight prices, MultiBuy and Member Conditions, and the claimed regular
/// price, recorded through <c>/api/sightings</c>.
/// </summary>
[Collection(ApiHostCollection.Name)]
public sealed class SightingTagApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    private static object Tag(int itemId, int storeId, decimal price, string? basis = null, bool isSpecial = false,
        object? condition = null, decimal? claimedRegularPrice = null) =>
        new { id = Guid.NewGuid(), itemId, storeId, date = "2026-12-05", price, isSpecial, basis, condition, claimedRegularPrice };

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, object body) =>
        await client.PostAsJsonAsync("/api/sightings", body);

    private static async Task<JsonElement> RecordAsync(HttpClient client, object body) =>
        await SightingApiTests.RecordAsync(client, body);

    private static async Task<string> RejectionAsync(HttpResponseMessage res)
    {
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()!;
    }

    [Fact]
    public async Task A_price_per_kg_is_kept_as_printed_and_gives_the_Unit_price_whatever_the_Item_size()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client, "Weight", packageSize: 0.35);

        var sighting = await RecordAsync(client, Tag(itemId, storeId, 8.99m, "Kg"));

        sighting.GetProperty("price").GetDecimal().Should().Be(8.99m);
        sighting.GetProperty("basis").GetString().Should().Be("Kg");
        sighting.GetProperty("unitPrice").GetDecimal().Should().Be(8.99m);
    }

    [Theory]
    [InlineData("Weight", "Kg", 8.99, 8.99)]
    [InlineData("Weight", "G", 0.012, 12)]
    [InlineData("Weight", "Lb", 3.99, 8.7964)] // per 0.45359237 kg
    [InlineData("Weight", "Oz", 0.5, 17.637)]
    [InlineData("Volume", "L", 1.8, 1.8)]
    [InlineData("Volume", "Ml", 0.002, 2)]
    [InlineData("Volume", "FlOz", 0.1, 3.3814)]
    public async Task A_per_weight_or_volume_price_is_converted_to_a_Unit_price_in_the_base_unit(
        string measure, string basis, decimal price, decimal expected)
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SightingApiTests.SetUpAsync(client, measure, packageSize: 3);

        var sighting = await RecordAsync(client, Tag(itemId, storeId, price, basis));

        sighting.GetProperty("price").GetDecimal().Should().Be(price); // money is never rescaled
        sighting.GetProperty("unitPrice").GetDecimal().Should().Be(expected);
        var history = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/sightings");
        history[0].GetProperty("basis").GetString().Should().Be(basis);
        history[0].GetProperty("unitPrice").GetDecimal().Should().Be(expected);
    }

    [Fact]
    public async Task A_Sighting_without_a_basis_is_a_package_price()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client, "Volume", packageSize: 2);

        var sighting = await RecordAsync(client, Tag(itemId, storeId, 5m));

        sighting.GetProperty("basis").GetString().Should().Be("Package");
        sighting.GetProperty("unitPrice").GetDecimal().Should().Be(2.5m);
        sighting.GetProperty("condition").ValueKind.Should().Be(JsonValueKind.Null);
        sighting.GetProperty("claimedRegularPrice").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("Weight", "L")]
    [InlineData("Volume", "Lb")]
    [InlineData("Count", "Kg")]
    public async Task A_basis_must_match_the_Measure_of_the_Product(string measure, string basis)
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client, measure, packageSize: 1);

        var res = await PostAsync(client, Tag(itemId, storeId, 3m, basis));

        (await RejectionAsync(res)).Should().Contain("does not fit");
    }

    [Fact]
    public async Task A_MultiBuy_uses_the_total_divided_by_the_quantity_and_gets_default_wording()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client, "Volume", packageSize: 2);

        var sighting = await RecordAsync(client,
            Tag(itemId, storeId, 5m, isSpecial: true, condition: new { kind = "MultiBuy", quantity = 2 }));

        sighting.GetProperty("price").GetDecimal().Should().Be(5m); // the total, as printed
        sighting.GetProperty("unitPrice").GetDecimal().Should().Be(1.25m); // (5 / 2) / 2 L
        var condition = sighting.GetProperty("condition");
        condition.GetProperty("kind").GetString().Should().Be("MultiBuy");
        condition.GetProperty("quantity").GetInt32().Should().Be(2);
        condition.GetProperty("text").GetString().Should().Be("2 for $5");
    }

    [Fact]
    public async Task A_MultiBuy_keeps_the_wording_it_is_given_and_defaults_with_the_accounts_currency()
    {
        var client = await Host.SignedInClientAsync();
        await client.PutAsJsonAsync("/api/settings", SettingsApiTests.ValidSettings); // €
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client, "Count", packageSize: 1);

        var worded = await RecordAsync(client, Tag(itemId, storeId, 7.5m, isSpecial: true,
            condition: new { kind = "MultiBuy", quantity = 3, text = "  3 for 7.50 limit 6  " }));
        var defaulted = await RecordAsync(client, Tag(itemId, storeId, 7.5m, isSpecial: true,
            condition: new { kind = "MultiBuy", quantity = 3, text = "  " }));

        worded.GetProperty("condition").GetProperty("text").GetString().Should().Be("3 for 7.50 limit 6");
        defaulted.GetProperty("condition").GetProperty("text").GetString().Should().Be("3 for €7.5");
        defaulted.GetProperty("unitPrice").GetDecimal().Should().Be(2.5m);
    }

    [Fact]
    public async Task A_Member_Condition_prices_at_the_entered_price_and_defaults_its_wording()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client, "Volume", packageSize: 2);

        var plain = await RecordAsync(client, Tag(itemId, storeId, 4m, isSpecial: true, condition: new { kind = "Member" }));
        var worded = await RecordAsync(client, Tag(itemId, storeId, 4m, isSpecial: true,
            condition: new { kind = "Member", text = "Club card price" }));

        plain.GetProperty("unitPrice").GetDecimal().Should().Be(2m);
        plain.GetProperty("condition").GetProperty("kind").GetString().Should().Be("Member");
        plain.GetProperty("condition").GetProperty("quantity").ValueKind.Should().Be(JsonValueKind.Null);
        plain.GetProperty("condition").GetProperty("text").GetString().Should().Be("Member price");
        worded.GetProperty("condition").GetProperty("text").GetString().Should().Be("Club card price");
    }

    [Theory]
    [InlineData(null, "A MultiBuy quantity")]
    [InlineData(1, "A MultiBuy quantity")]
    [InlineData(1001, "A MultiBuy quantity")]
    public async Task A_MultiBuy_needs_a_whole_quantity_of_two_or_more(int? quantity, string reason)
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client);

        var res = await PostAsync(client, Tag(itemId, storeId, 5m, isSpecial: true, condition: new { kind = "MultiBuy", quantity }));

        (await RejectionAsync(res)).Should().StartWith(reason);
    }

    [Fact]
    public async Task A_MultiBuy_total_is_a_package_price_and_a_Member_price_has_no_quantity()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client, "Weight", packageSize: 1);

        var perKg = await PostAsync(client, Tag(itemId, storeId, 5m, "Kg", isSpecial: true, condition: new { kind = "MultiBuy", quantity = 2 }));
        var member = await PostAsync(client, Tag(itemId, storeId, 5m, isSpecial: true, condition: new { kind = "Member", quantity = 2 }));
        var noKind = await PostAsync(client, Tag(itemId, storeId, 5m, isSpecial: true, condition: new { quantity = 2 }));

        (await RejectionAsync(perKg)).Should().Be("A MultiBuy is priced per package.");
        (await RejectionAsync(member)).Should().Be("Only a MultiBuy has a quantity.");
        (await RejectionAsync(noKind)).Should().Be("A Condition is a MultiBuy or a Member price.");
    }

    [Fact]
    public async Task A_Condition_text_is_limited_to_60_characters()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client);

        (await RejectionAsync(await PostAsync(client, Tag(itemId, storeId, 4m, isSpecial: true,
            condition: new { kind = "Member", text = new string('a', 61) })))).Should().Contain("60");
        (await PostAsync(client, Tag(itemId, storeId, 4m, isSpecial: true,
            condition: new { kind = "Member", text = new string('a', 60) }))).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_Condition_and_a_claimed_regular_price_are_only_for_a_Special()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client);

        var condition = await PostAsync(client, Tag(itemId, storeId, 4m, condition: new { kind = "Member" }));
        var claimed = await PostAsync(client, Tag(itemId, storeId, 4m, claimedRegularPrice: 6m));

        (await RejectionAsync(condition)).Should().Be("A Condition can only be recorded on a Special.");
        (await RejectionAsync(claimed)).Should().Be("A regular price can only be claimed on a Special.");
    }

    [Fact]
    public async Task A_claimed_regular_price_is_stored_in_the_basis_of_the_tag()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SightingApiTests.SetUpAsync(client, "Weight", packageSize: 1);

        await RecordAsync(client, Tag(itemId, storeId, 3.99m, "Lb", isSpecial: true, claimedRegularPrice: 5.69m));

        var history = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/sightings");
        history[0].GetProperty("claimedRegularPrice").GetDecimal().Should().Be(5.69m);
        history[0].GetProperty("unitPrice").GetDecimal().Should().Be(8.7964m); // the claim never changes the Unit price
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100001)]
    public async Task A_claimed_regular_price_is_above_zero_and_within_the_limit(decimal claimed)
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client);

        var res = await PostAsync(client, Tag(itemId, storeId, 4m, isSpecial: true, claimedRegularPrice: claimed));

        (await RejectionAsync(res)).Should().StartWith("Regular price");
    }

    [Fact]
    public async Task Editing_a_Sighting_can_add_change_and_remove_its_tag_details()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client, "Weight", packageSize: 2);
        var created = await RecordAsync(client, Tag(itemId, storeId, 5m));
        var id = created.GetProperty("id").GetGuid();
        created.GetProperty("unitPrice").GetDecimal().Should().Be(2.5m);

        var perLb = await client.PutAsJsonAsync($"/api/sightings/{id}", new
        {
            itemId, storeId, date = "2026-12-05", price = 3.99m, isSpecial = true, basis = "Lb",
            condition = new { kind = "Member" }, claimedRegularPrice = 5.69m,
        });
        perLb.StatusCode.Should().Be(HttpStatusCode.OK);
        var edited = await perLb.Content.ReadFromJsonAsync<JsonElement>();
        edited.GetProperty("unitPrice").GetDecimal().Should().Be(8.7964m);
        edited.GetProperty("condition").GetProperty("text").GetString().Should().Be("Member price");
        edited.GetProperty("claimedRegularPrice").GetDecimal().Should().Be(5.69m);

        var plain = await client.PutAsJsonAsync($"/api/sightings/{id}",
            new { itemId, storeId, date = "2026-12-05", price = 5m, isSpecial = false });
        var back = await plain.Content.ReadFromJsonAsync<JsonElement>();
        back.GetProperty("basis").GetString().Should().Be("Package");
        back.GetProperty("condition").ValueKind.Should().Be(JsonValueKind.Null);
        back.GetProperty("claimedRegularPrice").ValueKind.Should().Be(JsonValueKind.Null);
        back.GetProperty("unitPrice").GetDecimal().Should().Be(2.5m);
    }

    [Fact]
    public async Task Taking_Special_away_is_refused_while_a_Condition_is_still_sent()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client);
        var created = await RecordAsync(client, Tag(itemId, storeId, 4m, isSpecial: true, condition: new { kind = "Member" }));

        var res = await client.PutAsJsonAsync($"/api/sightings/{created.GetProperty("id").GetGuid()}", new
        {
            itemId, storeId, date = "2026-12-05", price = 4m, isSpecial = false, condition = new { kind = "Member" },
        });

        (await RejectionAsync(res)).Should().Be("A Condition can only be recorded on a Special.");
    }

    [Fact]
    public async Task An_unknown_basis_is_refused()
    {
        var client = await Host.SignedInClientAsync();
        var (_, itemId, storeId) = await SightingApiTests.SetUpAsync(client);

        var res = await PostAsync(client, Tag(itemId, storeId, 4m, "Stone"));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Cut_offs_are_built_from_the_effective_Unit_prices_of_per_weight_and_MultiBuy_tags()
    {
        var client = await Host.SignedInClientAsync();
        var (productId, itemId, storeId) = await SightingApiTests.SetUpAsync(client, "Weight", packageSize: 2);
        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");
        async Task See(decimal price, string? basis = null, object? condition = null) =>
            await RecordAsync(client, new
            {
                id = Guid.NewGuid(), itemId, storeId, date = today, price, isSpecial = condition is not null, basis, condition,
            });

        await See(6m, "Kg"); // 6 / kg
        await See(10m, condition: new { kind = "MultiBuy", quantity = 2 }); // (10 / 2) / 2 kg = 2.50 / kg
        await See(8m); // 4 / kg

        var cutOffs = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/cut-offs");
        cutOffs.GetProperty("status").GetString().Should().Be("Ready");
        cutOffs.GetProperty("bestPriceAtOrBelow").GetDecimal().Should().Be(2.5m);
        cutOffs.GetProperty("typicalPrice").GetDecimal().Should().Be(4m);
    }
}
