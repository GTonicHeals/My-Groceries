using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Features.Receipts.Domain;
using MyGroceries.Tests.Infrastructure;
using static MyGroceries.Tests.Api.ReceiptConfirmationApiTests;

namespace MyGroceries.Tests.Api;

/// <summary>
/// Receipt names: matching a receipt line to an Item remembers the line text for the Store's Chain (or the Store
/// without a Chain), so a later receipt proposes that Item; and discount or member-price lines make Specials.
/// </summary>
[Collection(ApiHostCollection.Name)]
public sealed class ReceiptNamesApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    private static int Id(JsonElement e) => e.GetProperty("id").GetInt32();

    private static ParsedReceipt Receipt(string header, params ReceiptLine[] lines) =>
        new(new ReceiptStoreHeader(header, null), new DateOnly(2026, 12, 5), lines, null, [], 10m);

    private static ReceiptLine Plain(string text, decimal price = 5m) => new(text, 1m, price, null);

    private static async Task<JsonElement> ProposalAsync(HttpClient client, int receiptId, int? storeId = null) =>
        await client.GetFromJsonAsync<JsonElement>($"/api/receipts/{receiptId}/proposal" + (storeId is { } id ? $"?storeId={id}" : ""));

    private static int?[] Suggested(JsonElement proposal) =>
        proposal.GetProperty("lines").EnumerateArray()
            .Select(l => l.GetProperty("itemId").ValueKind == JsonValueKind.Null ? (int?)null : l.GetProperty("itemId").GetInt32()).ToArray();

    private static async Task ConfirmAsync(HttpClient client, int receiptId, int storeId, params object[] lines)
    {
        var res = await ReceiptConfirmationApiTests.ConfirmAsync(client, receiptId, storeId, lines);
        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
    }

    private static async Task<int> StoreAsync(HttpClient client, string name, int? chainId = null)
    {
        var id = Id(await SightingApiTests.AddStoreAsync(client, name));
        if (chainId is not null)
            (await client.PutAsJsonAsync($"/api/stores/{id}", new { name, chainId })).StatusCode.Should().Be(HttpStatusCode.OK);
        return id;
    }

    private static async Task<int> ItemAsync(HttpClient client, string name)
    {
        var product = Id(await CatalogApiTests.CreateProductAsync(client, name, "Volume"));
        return Id(await CatalogApiTests.CreateItemAsync(client, product, name, null, packageSize: 2));
    }

    private async Task<int> ReadAsync(HttpClient client, ParsedReceipt parsed, int? proposedStoreId = null) =>
        await ReadReceiptAsync(Host, client, parsed, proposedStoreId);

    private static async Task<JsonElement> SightingsOfAsync(HttpClient client, int itemId)
    {
        var products = await client.GetFromJsonAsync<JsonElement>("/api/products");
        var product = products.EnumerateArray().Single(p => p.GetProperty("items").EnumerateArray().Any(i => Id(i) == itemId));
        return await client.GetFromJsonAsync<JsonElement>($"/api/products/{Id(product)}/sightings");
    }

    // ---- Learned and reused per Chain ----

    [Fact]
    public async Task A_line_matched_by_hand_is_proposed_on_a_later_receipt_from_the_same_Chain_even_at_another_branch()
    {
        var client = await Host.SignedInClientAsync();
        var maxi = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        var laurier = await StoreAsync(client, "Maxi Laurier", maxi);
        var rachel = await StoreAsync(client, "Maxi Rachel", maxi);
        var milk = await ItemAsync(client, "2% milk");
        var first = await ReadAsync(client, Receipt("MAXI LAURIER", Plain("NATRL 2% 2L")));
        (await ProposalAsync(client, first)).GetProperty("lines")[0].GetProperty("itemId").ValueKind.Should().Be(JsonValueKind.Null);
        await ConfirmAsync(client, first, laurier, Line(0, milk, 5m));

        var later = await ReadAsync(client, Receipt("MAXI RACHEL", Plain("NATRL 2% 2L"), Plain("OTHER THING")));

        Suggested(await ProposalAsync(client, later)).Should().Equal(milk, null);
    }

    [Fact]
    public async Task Line_text_matches_ignoring_case_and_spacing()
    {
        var client = await Host.SignedInClientAsync();
        var maxi = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        var store = await StoreAsync(client, "Maxi Laurier", maxi);
        var milk = await ItemAsync(client, "2% milk");
        await ConfirmAsync(client, await ReadAsync(client, Receipt("MAXI", Plain("  NATRL   2% 2L "))), store, Line(0, milk, 5m));

        var later = await ReadAsync(client, Receipt("MAXI", Plain("natrl 2% 2l")));

        Suggested(await ProposalAsync(client, later)).Should().Equal(milk);
    }

    [Fact]
    public async Task Receipt_names_are_not_reused_for_another_Chain()
    {
        var client = await Host.SignedInClientAsync();
        var maxi = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        var iga = Id(await StoreManagementApiTests.AddChainAsync(client, "IGA"));
        var maxiStore = await StoreAsync(client, "Maxi Laurier", maxi);
        await StoreAsync(client, "IGA Rachel", iga);
        var milk = await ItemAsync(client, "2% milk");
        await ConfirmAsync(client, await ReadAsync(client, Receipt("MAXI", Plain("NATRL 2% 2L"))), maxiStore, Line(0, milk, 5m));

        var later = await ReadAsync(client, Receipt("IGA", Plain("NATRL 2% 2L")));

        Suggested(await ProposalAsync(client, later)).Should().Equal((int?)null);
    }

    [Fact]
    public async Task A_Store_without_a_Chain_uses_its_own_Receipt_names()
    {
        var client = await Host.SignedInClientAsync();
        var corner = await StoreAsync(client, "Corner shop");
        var other = await StoreAsync(client, "Other shop");
        var milk = await ItemAsync(client, "2% milk");
        await ConfirmAsync(client, await ReadAsync(client, Receipt("CORNER SHOP", Plain("LAIT 2L"))), corner, Line(0, milk, 5m));

        var same = await ReadAsync(client, Receipt("CORNER SHOP", Plain("LAIT 2L")));
        var another = await ReadAsync(client, Receipt("OTHER SHOP", Plain("LAIT 2L")));

        Suggested(await ProposalAsync(client, same)).Should().Equal(milk);
        Suggested(await ProposalAsync(client, another)).Should().Equal((int?)null);
        Suggested(await ProposalAsync(client, another, other)).Should().Equal((int?)null);
    }

    [Fact]
    public async Task Choosing_another_Store_proposes_again_for_that_Stores_Chain()
    {
        var client = await Host.SignedInClientAsync();
        var maxi = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        var iga = Id(await StoreManagementApiTests.AddChainAsync(client, "IGA"));
        var maxiStore = await StoreAsync(client, "Maxi Laurier", maxi);
        var igaStore = await StoreAsync(client, "IGA Rachel", iga);
        var milk = await ItemAsync(client, "2% milk");
        await ConfirmAsync(client, await ReadAsync(client, Receipt("MAXI", Plain("NATRL 2% 2L"))), maxiStore, Line(0, milk, 5m));
        var later = await ReadAsync(client, Receipt("UNKNOWN HEADER", Plain("NATRL 2% 2L")));

        Suggested(await ProposalAsync(client, later)).Should().Equal((int?)null);
        Suggested(await ProposalAsync(client, later, maxiStore)).Should().Equal(milk);
        Suggested(await ProposalAsync(client, later, igaStore)).Should().Equal((int?)null);
    }

    [Fact]
    public async Task Changing_an_auto_matched_line_updates_the_Receipt_name_and_skipping_leaves_it()
    {
        var client = await Host.SignedInClientAsync();
        var maxi = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        var store = await StoreAsync(client, "Maxi Laurier", maxi);
        var milk = await ItemAsync(client, "2% milk");
        var better = await ItemAsync(client, "Organic milk");
        var parsed = Receipt("MAXI", Plain("NATRL 2% 2L"));
        await ConfirmAsync(client, await ReadAsync(client, parsed), store, Line(0, milk, 5m));

        var skipped = await ReadAsync(client, parsed);
        await ConfirmAsync(client, skipped, store);
        var changed = await ReadAsync(client, parsed);
        Suggested(await ProposalAsync(client, changed)).Should().Equal(milk);
        await ConfirmAsync(client, changed, store, Line(0, better, 6m));

        Suggested(await ProposalAsync(client, await ReadAsync(client, parsed))).Should().Equal(better);
    }

    // ---- The basis a line is priced per ----

    private static string?[] SuggestedBases(JsonElement proposal) =>
        proposal.GetProperty("lines").EnumerateArray()
            .Select(l => l.GetProperty("basis").ValueKind == JsonValueKind.Null ? null : l.GetProperty("basis").GetString()).ToArray();

    /// <summary>Bananas counted by weight and sold each, one about 120 g.</summary>
    private static async Task<(int ProductId, int ItemId)> BananasSoldEachAsync(HttpClient client)
    {
        var product = Id(await CatalogApiTests.CreateProductAsync(client, "Bananas", "Weight"));
        var res = await client.PostAsJsonAsync(
            $"/api/products/{product}/items", new { name = "Banana", packageSize = 1, soldAs = "Count", conversion = 0.12 });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (product, Id(await res.Content.ReadFromJsonAsync<JsonElement>()));
    }

    [Fact]
    public async Task A_weighed_line_confirmed_per_kg_gets_the_Unit_price_per_kg_and_a_later_receipt_proposes_per_kg_again()
    {
        var client = await Host.SignedInClientAsync();
        var maxi = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        var store = await StoreAsync(client, "Maxi Laurier", maxi);
        var (bananaProduct, bananas) = await BananasSoldEachAsync(client);
        var weighed = Receipt("MAXI", new ReceiptLine("BANANES", 1.234m, 2.12m, null));
        var first = await ReadAsync(client, weighed);
        var proposal = await ProposalAsync(client, first);
        proposal.GetProperty("lines")[0].GetProperty("price").GetDecimal().Should().Be(1.72m);
        SuggestedBases(proposal).Should().Equal((string?)null);

        await ConfirmAsync(client, first, store, Line(0, bananas, 1.72m, "Kg"));

        var sighting = (await client.GetFromJsonAsync<JsonElement>($"/api/products/{bananaProduct}/sightings")).EnumerateArray().Single();
        sighting.GetProperty("basis").GetString().Should().Be("Kg");
        sighting.GetProperty("unitPrice").GetDecimal().Should().Be(1.72m);
        var later = await ProposalAsync(client, await ReadAsync(client, weighed));
        Suggested(later).Should().Equal(bananas);
        SuggestedBases(later).Should().Equal("Kg");
    }

    [Fact]
    public async Task A_line_confirmed_per_package_is_proposed_per_package_and_changing_the_basis_is_remembered()
    {
        var client = await Host.SignedInClientAsync();
        var store = await StoreAsync(client, "Corner shop");
        var (_, bananas) = await BananasSoldEachAsync(client);
        var parsed = Receipt("CORNER SHOP", Plain("BANANE", 0.25m));
        await ConfirmAsync(client, await ReadAsync(client, parsed), store, Line(0, bananas, 0.25m));

        var again = await ReadAsync(client, parsed);
        SuggestedBases(await ProposalAsync(client, again)).Should().Equal("Package");
        await ConfirmAsync(client, again, store, Line(0, bananas, 1.72m, "Kg"));

        SuggestedBases(await ProposalAsync(client, await ReadAsync(client, parsed))).Should().Equal("Kg");
    }

    // ---- Lifecycle ----

    [Fact]
    public async Task Removing_a_Chain_deletes_its_Receipt_names()
    {
        var client = await Host.SignedInClientAsync();
        var maxi = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        var store = await StoreAsync(client, "Maxi Laurier", maxi);
        var milk = await ItemAsync(client, "2% milk");
        await ConfirmAsync(client, await ReadAsync(client, Receipt("MAXI", Plain("NATRL 2% 2L"))), store, Line(0, milk, 5m));

        (await client.DeleteAsync($"/api/chains/{maxi}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var again = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        (await client.PutAsJsonAsync($"/api/stores/{store}", new { name = "Maxi Laurier", chainId = again })).StatusCode.Should().Be(HttpStatusCode.OK);

        Suggested(await ProposalAsync(client, await ReadAsync(client, Receipt("MAXI", Plain("NATRL 2% 2L"))), store)).Should().Equal((int?)null);
    }

    [Fact]
    public async Task Deleting_an_Item_deletes_its_Receipt_names_and_they_never_block_it()
    {
        var client = await Host.SignedInClientAsync();
        var maxi = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        var store = await StoreAsync(client, "Maxi Laurier", maxi);
        var milk = await ItemAsync(client, "2% milk");
        await ConfirmAsync(client, await ReadAsync(client, Receipt("MAXI", Plain("NATRL 2% 2L"))), store, Line(0, milk, 5m));
        foreach (var sighting in (await SightingsOfAsync(client, milk)).EnumerateArray())
            (await client.DeleteAsync($"/api/sightings/{sighting.GetProperty("id").GetGuid()}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await client.DeleteAsync($"/api/items/{milk}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        Suggested(await ProposalAsync(client, await ReadAsync(client, Receipt("MAXI", Plain("NATRL 2% 2L"))))).Should().Equal((int?)null);
    }

    [Fact]
    public async Task Moving_an_Item_keeps_its_Receipt_names()
    {
        var client = await Host.SignedInClientAsync();
        var maxi = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        var store = await StoreAsync(client, "Maxi Laurier", maxi);
        var milk = await ItemAsync(client, "2% milk");
        var target = Id(await CatalogApiTests.CreateProductAsync(client, "Milk", "Volume"));
        await ConfirmAsync(client, await ReadAsync(client, Receipt("MAXI", Plain("NATRL 2% 2L"))), store, Line(0, milk, 5m));

        (await client.PostAsJsonAsync($"/api/items/{milk}/move", new { productId = target })).StatusCode.Should().Be(HttpStatusCode.OK);

        Suggested(await ProposalAsync(client, await ReadAsync(client, Receipt("MAXI", Plain("NATRL 2% 2L"))))).Should().Equal(milk);
    }

    // ---- Discounts as Specials ----

    private async Task<JsonElement> ConfirmedSightingAsync(ParsedReceipt parsed, decimal paid)
    {
        var client = await Host.SignedInClientAsync();
        var store = await StoreAsync(client, "Maxi Laurier");
        var milk = await ItemAsync(client, "2% milk");
        var receipt = await ReadAsync(client, parsed);

        var proposal = await ProposalAsync(client, receipt);
        proposal.GetProperty("lines")[0].GetProperty("price").GetDecimal().Should().Be(paid);
        await ConfirmAsync(client, receipt, store, Line(0, milk, paid));

        return (await SightingsOfAsync(client, milk)).EnumerateArray().Single();
    }

    [Fact]
    public async Task A_discount_line_makes_the_Sighting_a_Special_at_the_price_paid()
    {
        var sighting = await ConfirmedSightingAsync(
            Receipt("MAXI", new ReceiptLine("NATRL 2% 2L", 1m, 5.49m, new ReceiptAdjustment(ReceiptAdjustmentKind.Discount, "RABAIS", -1m))), 4.49m);

        sighting.GetProperty("isSpecial").GetBoolean().Should().BeTrue();
        sighting.GetProperty("price").GetDecimal().Should().Be(4.49m);
        sighting.GetProperty("condition").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_discount_the_reader_gave_a_positive_sign_is_still_money_off()
    {
        var sighting = await ConfirmedSightingAsync(
            Receipt("MAXI", new ReceiptLine("NATRL 2% 2L", 1m, 5.49m, new ReceiptAdjustment(ReceiptAdjustmentKind.Discount, "RABAIS", 1m))), 4.49m);

        sighting.GetProperty("isSpecial").GetBoolean().Should().BeTrue();
        sighting.GetProperty("price").GetDecimal().Should().Be(4.49m);
    }

    [Fact]
    public async Task A_member_price_line_makes_a_Special_with_a_Member_Condition()
    {
        var sighting = await ConfirmedSightingAsync(
            Receipt("MAXI", new ReceiptLine("NATRL 2% 2L", 1m, 5.49m, new ReceiptAdjustment(ReceiptAdjustmentKind.MemberPrice, "PRIX MEMBRE", -0.5m))), 4.99m);

        sighting.GetProperty("isSpecial").GetBoolean().Should().BeTrue();
        sighting.GetProperty("price").GetDecimal().Should().Be(4.99m);
        var condition = sighting.GetProperty("condition");
        condition.GetProperty("kind").GetString().Should().Be("Member");
        condition.GetProperty("text").GetString().Should().Be("Member price");
    }

    [Fact]
    public async Task A_line_without_an_adjustment_is_not_a_Special()
    {
        var sighting = await ConfirmedSightingAsync(Receipt("MAXI", Plain("NATRL 2% 2L", 5.49m)), 5.49m);

        sighting.GetProperty("isSpecial").GetBoolean().Should().BeFalse();
        sighting.GetProperty("condition").ValueKind.Should().Be(JsonValueKind.Null);
    }

    // ---- Isolation ----

    [Fact]
    public async Task Another_accounts_Receipt_names_never_match()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var aliceStore = await StoreAsync(alice, "Maxi Laurier");
        var bobStore = await StoreAsync(bob, "Maxi Laurier");
        var milk = await ItemAsync(alice, "2% milk");
        await ConfirmAsync(alice, await ReadAsync(alice, Receipt("MAXI LAURIER", Plain("NATRL 2% 2L"))), aliceStore, Line(0, milk, 5m));

        var bobs = await ReadAsync(bob, Receipt("MAXI LAURIER", Plain("NATRL 2% 2L")));

        Suggested(await ProposalAsync(bob, bobs)).Should().Equal((int?)null);
        Suggested(await ProposalAsync(bob, bobs, aliceStore)).Should().Equal((int?)null);
        Suggested(await ProposalAsync(bob, bobs, bobStore)).Should().Equal((int?)null);
    }
}
