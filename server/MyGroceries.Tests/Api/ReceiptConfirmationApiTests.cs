using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Features.Receipts.Domain;
using MyGroceries.Tests.Infrastructure;
using static MyGroceries.Tests.Api.ReceiptApiTests;

namespace MyGroceries.Tests.Api;

/// <summary>
/// A read receipt becomes a Trip: the proposal (<c>GET /api/receipts/{id}/proposal</c>) suggests the Store, date,
/// total and paid prices; confirming (<c>POST /api/receipts/{id}/confirm</c>) saves the Trip and its Receipt
/// Sightings in one write, replaces same-day Shelf Sightings and deletes the photo. The Trips are at <c>/api/trips</c>.
/// </summary>
[Collection(ApiHostCollection.Name)]
public sealed class ReceiptConfirmationApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    private static int Id(JsonElement e) => e.GetProperty("id").GetInt32();
    private static string? Status(JsonElement e) => e.GetProperty("status").GetString();

    /// <summary>A receipt the (fake) reader has read as <paramref name="parsed"/>.</summary>
    public static async Task<int> ReadReceiptAsync(ApiTestHost host, HttpClient client, ParsedReceipt parsed, int? proposedStoreId = null)
    {
        var photo = ReceiptPhotos.Jpeg();
        host.Receipts.Reads(photo, parsed);
        var id = Id(await UploadedAsync(client, photo, proposedStoreId));
        Status(await ReadOutcomeAsync(client, id)).Should().Be("Read");
        return id;
    }

    private static ParsedReceipt ReceiptFrom(string? header, DateOnly? date = null, decimal? total = 8.21m) =>
        MaxiReceipt() with { Store = new ReceiptStoreHeader(header, null), Date = date ?? new DateOnly(2026, 12, 5), Total = total };

    private static async Task<JsonElement> ProposalAsync(HttpClient client, int receiptId) =>
        await client.GetFromJsonAsync<JsonElement>($"/api/receipts/{receiptId}/proposal");

    private static int? ProposedStore(JsonElement proposal) =>
        proposal.GetProperty("storeId").ValueKind == JsonValueKind.Null ? null : proposal.GetProperty("storeId").GetInt32();

    public static object Line(int line, int itemId, decimal price, string? basis = null) => new { line, itemId, price, basis };

    public static Task<HttpResponseMessage> ConfirmAsync(
        HttpClient client, int receiptId, int storeId, object[] lines, string? date = "2026-12-05", decimal? total = 8.21m) =>
        client.PostAsJsonAsync($"/api/receipts/{receiptId}/confirm", new { storeId, date, total, lines });

    private static async Task<JsonElement> ConfirmedAsync(
        HttpClient client, int receiptId, int storeId, object[] lines, string? date = "2026-12-05", decimal? total = 8.21m)
    {
        var res = await ConfirmAsync(client, receiptId, storeId, lines, date, total);
        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> HistoryAsync(HttpClient client, int productId) =>
        await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/sightings");

    private static async Task<int> StoreInChainAsync(HttpClient client, string name, int chainId)
    {
        var id = Id(await SightingApiTests.AddStoreAsync(client, name));
        (await client.PutAsJsonAsync($"/api/stores/{id}", new { name, chainId })).StatusCode.Should().Be(HttpStatusCode.OK);
        return id;
    }

    /// <summary>A 1 kg bag of bananas (a Weight Product), for a line priced by weight.</summary>
    private static async Task<(int ProductId, int ItemId)> BananasAsync(HttpClient client)
    {
        var product = Id(await CatalogApiTests.CreateProductAsync(client, "Bananas", "Weight"));
        var item = Id(await CatalogApiTests.CreateItemAsync(client, product, "Bananas", null, packageSize: 1));
        return (product, item);
    }

    // ---- The Store proposal ----

    [Fact]
    public async Task The_Store_is_proposed_from_a_header_that_names_one_of_my_Stores_ignoring_case()
    {
        var client = await Host.SignedInClientAsync();
        await SightingApiTests.AddStoreAsync(client, "Adonis");
        var iga = Id(await SightingApiTests.AddStoreAsync(client, "IGA Duchemin"));
        var gps = Id(await SightingApiTests.AddStoreAsync(client, "Somewhere else"));
        var receipt = await ReadReceiptAsync(Host, client, ReceiptFrom("iga duchemin"), gps);

        ProposedStore(await ProposalAsync(client, receipt)).Should().Be(iga);
    }

    [Fact]
    public async Task The_Store_is_proposed_from_a_header_that_names_a_Chain_with_one_Store()
    {
        var client = await Host.SignedInClientAsync();
        var maxi = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        var laurier = await StoreInChainAsync(client, "Maxi Laurier", maxi);
        await SightingApiTests.AddStoreAsync(client, "IGA");
        var receipt = await ReadReceiptAsync(Host, client, ReceiptFrom("MAXI #8712"));

        ProposedStore(await ProposalAsync(client, receipt)).Should().Be(laurier);
    }

    [Fact]
    public async Task A_Chain_with_several_Stores_proposes_the_one_picked_from_GPS_at_upload()
    {
        var client = await Host.SignedInClientAsync();
        var maxi = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        await StoreInChainAsync(client, "Maxi Laurier", maxi);
        var rachel = await StoreInChainAsync(client, "Maxi Rachel", maxi);
        var receipt = await ReadReceiptAsync(Host, client, ReceiptFrom("MAXI #8712"), rachel);

        ProposedStore(await ProposalAsync(client, receipt)).Should().Be(rachel);
    }

    [Fact]
    public async Task A_Chain_with_several_Stores_and_no_Store_of_it_from_GPS_leaves_the_choice_to_the_user()
    {
        var client = await Host.SignedInClientAsync();
        var maxi = Id(await StoreManagementApiTests.AddChainAsync(client, "Maxi"));
        await StoreInChainAsync(client, "Maxi Laurier", maxi);
        await StoreInChainAsync(client, "Maxi Rachel", maxi);
        var iga = Id(await SightingApiTests.AddStoreAsync(client, "IGA"));
        var receipt = await ReadReceiptAsync(Host, client, ReceiptFrom("MAXI #8712"), iga);

        ProposedStore(await ProposalAsync(client, receipt)).Should().BeNull();
    }

    [Fact]
    public async Task A_header_that_names_no_Store_or_Chain_falls_back_to_the_Store_picked_from_GPS()
    {
        var client = await Host.SignedInClientAsync();
        var gps = Id(await SightingApiTests.AddStoreAsync(client, "Marché Jean-Talon"));
        var unreadable = await ReadReceiptAsync(Host, client, ReceiptFrom(null), gps);
        var unknown = await ReadReceiptAsync(Host, client, ReceiptFrom("SUPER C"), gps);
        var neither = await ReadReceiptAsync(Host, client, ReceiptFrom("SUPER C"));

        ProposedStore(await ProposalAsync(client, unreadable)).Should().Be(gps);
        ProposedStore(await ProposalAsync(client, unknown)).Should().Be(gps);
        ProposedStore(await ProposalAsync(client, neither)).Should().BeNull();
    }

    [Fact]
    public async Task The_proposal_gives_the_receipt_date_and_total_and_each_lines_price_paid_per_unit()
    {
        var client = await Host.SignedInClientAsync();
        var receipt = await ReadReceiptAsync(Host, client, MaxiReceipt() with
        {
            Lines =
            [
                .. MaxiReceipt().Lines,
                new ReceiptLine("YOGOURT 4X100G", 3m, 7.47m, new ReceiptAdjustment(ReceiptAdjustmentKind.Discount, "RABAIS", -1.50m)),
                new ReceiptLine("SAC", null, null, null),
            ],
        });

        var proposal = await ProposalAsync(client, receipt);

        proposal.GetProperty("date").GetString().Should().Be("2026-12-05");
        proposal.GetProperty("total").GetDecimal().Should().Be(8.21m);
        var lines = proposal.GetProperty("lines").EnumerateArray().ToList();
        lines.Select(l => l.GetProperty("text").GetString()).Should().Equal("NATRL 2% 2L", "BANANES", "YOGOURT 4X100G", "SAC");
        // Milk: 5.49 less the 0.50 member price. Bananas: 2.15 for 1.234 kg. Yogurt: (7.47 - 1.50) / 3.
        lines[0].GetProperty("price").GetDecimal().Should().Be(4.99m);
        lines[1].GetProperty("price").GetDecimal().Should().Be(1.74m);
        lines[2].GetProperty("price").GetDecimal().Should().Be(1.99m);
        lines[3].GetProperty("price").ValueKind.Should().Be(JsonValueKind.Null);
    }

    private static ReceiptLine Plain(string text, decimal price, decimal? rebate = null) =>
        new(text, 1m, price, rebate is { } r ? new ReceiptAdjustment(ReceiptAdjustmentKind.Discount, "RABAIS SUR LE PRIX COURANT", -r) : null);

    private static ParsedReceipt WithLines(decimal? subtotal, params ReceiptLine[] lines) =>
        MaxiReceipt() with { Lines = lines, Subtotal = subtotal };

    /// <summary>IGA prints each line at the price already paid, then a rebate line that only shows the saving.</summary>
    private static ParsedReceipt IgaReceipt() => new(
        new ReceiptStoreHeader("IGA", null),
        new DateOnly(2026, 12, 5),
        [
            Plain("SAUCE TOMATE", 5.49m, 0.80m),
            Plain("FROMAGE", 5.49m),
            .. Enumerable.Range(0, 4).Select(i => Plain($"PRODUIT A{i}", 4.99m, 1.30m)),
            .. Enumerable.Range(0, 4).Select(i => Plain($"PRODUIT B{i}", 4.99m, 0.30m)),
        ],
        50.90m,
        [new ReceiptTax("TPS", 0.00m)],
        50.90m);

    private async Task<List<decimal?>> ProposedPricesAsync(ParsedReceipt parsed)
    {
        var client = await Host.SignedInClientAsync();
        return (await ProposalAsync(client, await ReadReceiptAsync(Host, client, parsed))).GetProperty("lines").EnumerateArray()
        .Select(l => l.GetProperty("price").ValueKind == JsonValueKind.Null ? (decimal?)null : l.GetProperty("price").GetDecimal()).ToList();
    }

    [Fact]
    public async Task Rebates_already_in_the_printed_prices_are_not_subtracted_again()
    {
        var prices = await ProposedPricesAsync(IgaReceipt());

        prices.Should().Equal([5.49m, 5.49m, .. Enumerable.Repeat(4.99m, 8)]);
    }

    [Fact]
    public async Task Confirming_a_receipt_with_rebates_in_its_prices_saves_the_printed_prices_as_Specials()
    {
        var client = await Host.SignedInClientAsync();
        var (sauceProduct, sauce, store) = await SightingApiTests.SetUpAsync(client);
        var (productProduct, produce) = await BananasAsync(client);
        var receipt = await ReadReceiptAsync(Host, client, IgaReceipt());

        await ConfirmedAsync(client, receipt, store, [Line(0, sauce, 5.49m), Line(2, produce, 4.99m, "Kg")]);

        var sauceSighting = (await HistoryAsync(client, sauceProduct)).EnumerateArray().Single();
        sauceSighting.GetProperty("price").GetDecimal().Should().Be(5.49m);
        sauceSighting.GetProperty("isSpecial").GetBoolean().Should().BeTrue();
        var produceSighting = (await HistoryAsync(client, productProduct)).EnumerateArray().Single();
        produceSighting.GetProperty("price").GetDecimal().Should().Be(4.99m);
        produceSighting.GetProperty("isSpecial").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task A_receipt_that_prints_regular_prices_and_subtracts_its_rebates_still_proposes_price_minus_rebate()
    {
        // 5.49 + 3.00 = 8.49; less the 1.00 rebate = 7.49, the subtotal.
        var prices = await ProposedPricesAsync(WithLines(7.49m, Plain("SAUCE", 5.49m, 1.00m), Plain("PAIN", 3.00m)));

        prices.Should().Equal(4.49m, 3.00m);
    }

    [Fact]
    public async Task When_the_line_prices_alone_match_the_subtotal_the_rebates_are_in_them_even_if_subtracting_would_match_too()
    {
        // 0.00 rebate: both readings give 8.00; the prices alone are checked first.
        var prices = await ProposedPricesAsync(WithLines(8.00m, Plain("SAUCE", 5.00m, 0.00m), Plain("PAIN", 3.00m)));

        prices.Should().Equal(5.00m, 3.00m);
    }

    [Fact]
    public async Task Rebates_are_subtracted_when_there_is_no_subtotal()
    {
        (await ProposedPricesAsync(WithLines(null, Plain("SAUCE", 5.49m, 1.00m), Plain("PAIN", 3.00m)))).Should().Equal(4.49m, 3.00m);
    }

    [Fact]
    public async Task When_neither_reading_matches_the_subtotal_the_rebates_follow_the_reading_nearer_to_it()
    {
        // Prices alone 8.49, less the rebate 7.49: against 20.00 the prices are nearer, so the rebate is taken as in them.
        (await ProposedPricesAsync(WithLines(20.00m, Plain("SAUCE", 5.49m, 1.00m), Plain("PAIN", 3.00m)))).Should().Equal(5.49m, 3.00m);
        // Against 6.00 the prices less the rebate are nearer.
        (await ProposedPricesAsync(WithLines(6.00m, Plain("SAUCE", 5.49m, 1.00m), Plain("PAIN", 3.00m)))).Should().Equal(4.49m, 3.00m);
    }

    [Fact]
    public async Task A_subtracted_style_receipt_with_a_dropped_line_still_proposes_price_minus_rebate()
    {
        // Regular prices then rebates, with a line the reader dropped: the subtotal 8.00 matches neither reading.
        var parsed = WithLines(8.00m, Plain("SAUCE", 5.49m, 2.00m), Plain("PAIN", 3.00m), Plain("RIZ", 1.00m, 0.50m));
        var proposal = await ProposedAsync(parsed);

        // Prices 9.49, less rebates 6.99: 6.99 is 1.01 off 8.00, 9.49 is 1.49 off, so the rebates are subtracted.
        (await ProposedPricesAsync(parsed)).Should().Equal(3.49m, 3.00m, 0.50m);
        Check(proposal, "lines")!.Value.GetProperty("counted").GetDecimal().Should().Be(6.99m);
    }

    [Fact]
    public async Task A_subtotal_within_one_cent_per_line_still_matches()
    {
        // Two lines sum to 8.49; 8.51 is two cents off.
        var prices = await ProposedPricesAsync(WithLines(8.51m, Plain("SAUCE", 5.49m, 1.00m), Plain("PAIN", 3.00m)));

        prices.Should().Equal(5.49m, 3.00m);
    }

    // ---- Does the reading add up? ----

    private async Task<JsonElement> ProposedAsync(ParsedReceipt parsed)
    {
        var client = await Host.SignedInClientAsync();
        return await ProposalAsync(client, await ReadReceiptAsync(Host, client, parsed));
    }

    private static JsonElement? Check(JsonElement proposal, string name) =>
        proposal.GetProperty("addUp").GetProperty(name) is { ValueKind: not JsonValueKind.Null } check ? check : null;

    private static bool? AddsUp(JsonElement proposal) =>
        proposal.GetProperty("addUp").GetProperty("addsUp") is { ValueKind: not JsonValueKind.Null } v ? v.GetBoolean() : null;

    private static ParsedReceipt WithTotals(decimal? subtotal, decimal? total, params ReceiptTax[] taxes) =>
        MaxiReceipt() with { Lines = [Plain("SAUCE", 5.00m), Plain("PAIN", 3.00m)], Subtotal = subtotal, Taxes = taxes, Total = total };

    [Fact]
    public async Task The_proposal_carries_the_printed_subtotal_and_total()
    {
        var proposal = await ProposedAsync(IgaReceipt());

        proposal.GetProperty("subtotal").GetDecimal().Should().Be(50.90m);
        proposal.GetProperty("total").GetDecimal().Should().Be(50.90m);
    }

    [Fact]
    public async Task The_IGA_receipt_with_all_ten_lines_adds_up()
    {
        var proposal = await ProposedAsync(IgaReceipt());

        var lines = Check(proposal, "lines")!.Value;
        lines.GetProperty("counted").GetDecimal().Should().Be(50.90m);
        lines.GetProperty("printed").GetDecimal().Should().Be(50.90m);
        lines.GetProperty("difference").GetDecimal().Should().Be(0m);
        lines.GetProperty("matches").GetBoolean().Should().BeTrue();
        AddsUp(proposal).Should().BeTrue();
    }

    [Fact]
    public async Task The_IGA_receipt_missing_the_CLAS_SCE_TOM_BASILIC_line_reports_the_lines_against_the_subtotal()
    {
        // The reader dropped one 4.99 line (the CLAS SCE TOM BASILIC): nine lines are left.
        var iga = IgaReceipt();
        var proposal = await ProposedAsync(iga with { Lines = [.. iga.Lines.Take(9)] });

        var lines = Check(proposal, "lines")!.Value;
        lines.GetProperty("counted").GetDecimal().Should().Be(45.91m);
        lines.GetProperty("printed").GetDecimal().Should().Be(50.90m);
        lines.GetProperty("difference").GetDecimal().Should().Be(-4.99m);
        lines.GetProperty("matches").GetBoolean().Should().BeFalse();
        AddsUp(proposal).Should().BeFalse();
    }

    [Fact]
    public async Task The_IGA_receipt_missing_a_line_proposes_every_line_at_its_printed_price()
    {
        var iga = IgaReceipt();
        var parsed = iga with { Lines = [.. iga.Lines.Take(9)] };

        (await ProposedPricesAsync(parsed)).Should().Equal([5.49m, 5.49m, .. Enumerable.Repeat(4.99m, 7)]);
        var lines = Check(await ProposedAsync(parsed), "lines")!.Value;
        lines.GetProperty("counted").GetDecimal().Should().Be(45.91m);
        lines.GetProperty("printed").GetDecimal().Should().Be(50.90m);
    }

    // ---- Articles vs. the printed item count ----

    [Fact]
    public async Task The_IGA_receipt_with_item_count_10_and_all_ten_lines_passes_the_count_check()
    {
        var proposal = await ProposedAsync(IgaReceipt() with { ItemCount = 10 });

        var count = Check(proposal, "count")!.Value;
        count.GetProperty("counted").GetDecimal().Should().Be(10m);
        count.GetProperty("printed").GetDecimal().Should().Be(10m);
        count.GetProperty("matches").GetBoolean().Should().BeTrue();
        AddsUp(proposal).Should().BeTrue();
    }

    [Fact]
    public async Task The_IGA_receipt_with_item_count_10_and_nine_lines_reports_10_printed_9_read()
    {
        var iga = IgaReceipt();
        var proposal = await ProposedAsync(iga with { ItemCount = 10, Lines = [.. iga.Lines.Take(9)] });

        var count = Check(proposal, "count")!.Value;
        count.GetProperty("counted").GetDecimal().Should().Be(9m);
        count.GetProperty("printed").GetDecimal().Should().Be(10m);
        count.GetProperty("matches").GetBoolean().Should().BeFalse();
        AddsUp(proposal).Should().BeFalse();
    }

    [Fact]
    public async Task The_count_catches_a_dropped_line_even_when_the_prices_balance()
    {
        // Two lines read, three articles printed: the prices still match the subtotal, but the count does not.
        var proposal = await ProposedAsync(WithTotals(8.00m, null) with { ItemCount = 3 });

        Check(proposal, "lines")!.Value.GetProperty("matches").GetBoolean().Should().BeTrue();
        Check(proposal, "count")!.Value.GetProperty("matches").GetBoolean().Should().BeFalse();
        AddsUp(proposal).Should().BeFalse();
    }

    [Fact]
    public async Task A_weighed_line_counts_as_one_article_and_a_whole_quantity_as_its_count()
    {
        // 1 weighed (1.234 kg) + 3 of a kind + 1 with no quantity read = 5 articles.
        var parsed = WithLines(null,
            new ReceiptLine("BANANES", 1.234m, 1.80m, null),
            new ReceiptLine("YOGOURT", 3m, 6.00m, null),
            new ReceiptLine("PAIN", null, 3.00m, null)) with { Total = null, ItemCount = 5 };

        var count = Check(await ProposedAsync(parsed), "count")!.Value;

        count.GetProperty("counted").GetDecimal().Should().Be(5m);
        count.GetProperty("matches").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task A_receipt_that_prints_no_item_count_has_no_count_check()
    {
        var proposal = await ProposedAsync(IgaReceipt());

        Check(proposal, "count").Should().BeNull();
    }

    [Fact]
    public async Task A_receipt_read_before_the_item_count_existed_still_proposes_and_confirms()
    {
        var client = await Host.SignedInClientAsync();
        var (_, sauce, store) = await SightingApiTests.SetUpAsync(client);
        // Stored JSON from before this change has no itemCount.
        var old = JsonSerializer.Deserialize<ParsedReceipt>("""
            {"store":{"name":"IGA","address":null},"date":"2026-12-05","lines":[{"text":"SAUCE TOMATE","quantity":1,"price":5.49,"adjustment":null}],
             "subtotal":5.49,"taxes":[],"total":5.49}
            """, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        old.ItemCount.Should().BeNull();
        var receipt = await ReadReceiptAsync(Host, client, old);

        Check(await ProposalAsync(client, receipt), "count").Should().BeNull();
        await ConfirmedAsync(client, receipt, store, [Line(0, sauce, 5.49m)]);
    }

    [Fact]
    public async Task Lines_with_their_rebates_subtracted_are_checked_against_the_subtotal_that_way()
    {
        // 5.49 + 3.00 less the 1.00 rebate = 7.49, which is the subtotal.
        var proposal = await ProposedAsync(WithLines(7.49m, Plain("SAUCE", 5.49m, 1.00m), Plain("PAIN", 3.00m)) with { Total = null });

        Check(proposal, "lines")!.Value.GetProperty("counted").GetDecimal().Should().Be(7.49m);
        AddsUp(proposal).Should().BeTrue();
        // Neither reading matches 5.00: the closer one (7.49, rebate subtracted) is reported.
        var off = await ProposedAsync(WithLines(5.00m, Plain("SAUCE", 5.49m, 1.00m), Plain("PAIN", 3.00m)) with { Total = null });
        Check(off, "lines")!.Value.GetProperty("difference").GetDecimal().Should().Be(2.49m);
    }

    [Fact]
    public async Task A_rounding_difference_of_a_cent_per_line_still_adds_up_and_more_does_not()
    {
        AddsUp(await ProposedAsync(WithTotals(8.02m, null))).Should().BeTrue();
        var off = await ProposedAsync(WithTotals(8.03m, null));

        AddsUp(off).Should().BeFalse();
        Check(off, "lines")!.Value.GetProperty("difference").GetDecimal().Should().Be(-0.03m);
    }

    [Fact]
    public async Task A_subtotal_plus_taxes_that_makes_the_total_adds_up_within_a_cent()
    {
        var proposal = await ProposedAsync(WithTotals(8.00m, 9.20m, new ReceiptTax("TPS", 0.40m), new ReceiptTax("TVQ", 0.80m)));

        var total = Check(proposal, "total")!.Value;
        total.GetProperty("counted").GetDecimal().Should().Be(9.20m);
        total.GetProperty("matches").GetBoolean().Should().BeTrue();
        AddsUp(await ProposedAsync(WithTotals(8.00m, 9.21m, new ReceiptTax("TPS", 0.40m), new ReceiptTax("TVQ", 0.80m)))).Should().BeTrue();
    }

    [Fact]
    public async Task A_subtotal_plus_taxes_that_does_not_make_the_total_is_reported_with_its_difference()
    {
        var proposal = await ProposedAsync(WithTotals(8.00m, 10.00m, new ReceiptTax("TPS", 0.40m), new ReceiptTax("TVQ", 0.80m)));

        var total = Check(proposal, "total")!.Value;
        total.GetProperty("counted").GetDecimal().Should().Be(9.20m);
        total.GetProperty("printed").GetDecimal().Should().Be(10.00m);
        total.GetProperty("difference").GetDecimal().Should().Be(-0.80m);
        total.GetProperty("matches").GetBoolean().Should().BeFalse();
        Check(proposal, "lines")!.Value.GetProperty("matches").GetBoolean().Should().BeTrue();
        AddsUp(proposal).Should().BeFalse();
    }

    [Fact]
    public async Task Without_a_subtotal_neither_check_is_made_and_without_a_total_only_the_lines_are()
    {
        var none = await ProposedAsync(WithTotals(null, 9.20m));
        Check(none, "lines").Should().BeNull();
        Check(none, "total").Should().BeNull();
        AddsUp(none).Should().BeNull();

        var noTotal = await ProposedAsync(WithTotals(8.00m, null));
        Check(noTotal, "lines").Should().NotBeNull();
        Check(noTotal, "total").Should().BeNull();
        AddsUp(noTotal).Should().BeTrue();
    }

    [Fact]
    public async Task A_receipt_read_before_taxes_were_kept_still_proposes_with_the_taxes_counted_as_nothing()
    {
        var proposal = await ProposedAsync(WithTotals(8.00m, 8.00m) with { Taxes = null! });

        AddsUp(proposal).Should().BeTrue();
    }

    [Fact]
    public async Task Quantities_and_weighed_lines_divide_to_a_price_per_unit_whichever_style_the_receipt_prints()
    {
        var yogurt = new ReceiptLine("YOGOURT 4X100G", 3m, 7.47m, new ReceiptAdjustment(ReceiptAdjustmentKind.Discount, "RABAIS", -1.50m));
        var bananas = new ReceiptLine("BANANES", 1.234m, 2.15m, null);

        // Rebate in the prices: 7.47 + 2.15 = 9.62.
        (await ProposedPricesAsync(WithLines(9.62m, yogurt, bananas))).Should().Equal(2.49m, 1.74m);
        // Rebate subtracted: 9.62 - 1.50 = 8.12.
        (await ProposedPricesAsync(WithLines(8.12m, yogurt, bananas))).Should().Equal(1.99m, 1.74m);
    }

    [Fact]
    public async Task Only_a_read_receipt_has_a_proposal()
    {
        var client = await Host.SignedInClientAsync();
        var photo = ReceiptPhotos.Jpeg();
        Host.Receipts.Fails(photo);
        var failed = Id(await UploadedAsync(client, photo));
        await ReadOutcomeAsync(client, failed);

        (await client.GetAsync($"/api/receipts/{failed}/proposal")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await client.GetAsync("/api/receipts/987654/proposal")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---- Confirmation ----

    [Fact]
    public async Task Confirming_creates_the_Trip_and_Receipt_Sightings_at_the_price_paid_and_marks_the_receipt_Confirmed()
    {
        var client = await Host.SignedInClientAsync();
        var (milkProduct, milk, store) = await SightingApiTests.SetUpAsync(client);
        var (bananaProduct, bananas) = await BananasAsync(client);
        var receipt = await ReadReceiptAsync(Host, client, MaxiReceipt());

        var trip = await ConfirmedAsync(client, receipt, store, [Line(0, milk, 4.99m), Line(1, bananas, 1.74m, "Kg")]);

        trip.GetProperty("storeId").GetInt32().Should().Be(store);
        trip.GetProperty("storeName").GetString().Should().Be("Maxi Laurier");
        trip.GetProperty("date").GetString().Should().Be("2026-12-05");
        trip.GetProperty("total").GetDecimal().Should().Be(8.21m);
        trip.GetProperty("receiptId").GetInt32().Should().Be(receipt);
        Status(await client.GetFromJsonAsync<JsonElement>($"/api/receipts/{receipt}")).Should().Be("Confirmed");

        var milkSighting = (await HistoryAsync(client, milkProduct)).EnumerateArray().Single();
        milkSighting.GetProperty("source").GetString().Should().Be("Receipt");
        milkSighting.GetProperty("price").GetDecimal().Should().Be(4.99m);
        milkSighting.GetProperty("basis").GetString().Should().Be("Package");
        milkSighting.GetProperty("date").GetString().Should().Be("2026-12-05");
        milkSighting.GetProperty("storeId").GetInt32().Should().Be(store);
        milkSighting.GetProperty("isSpecial").GetBoolean().Should().BeTrue();   // the member price line under it
        milkSighting.GetProperty("unitPrice").GetDecimal().Should().Be(2.495m);
        var bananaSighting = (await HistoryAsync(client, bananaProduct)).EnumerateArray().Single();
        bananaSighting.GetProperty("basis").GetString().Should().Be("Kg");
        bananaSighting.GetProperty("unitPrice").GetDecimal().Should().Be(1.74m);
    }

    [Fact]
    public async Task Confirming_deletes_the_receipt_photo()
    {
        var client = await Host.SignedInClientAsync();
        var (_, _, store) = await SightingApiTests.SetUpAsync(client);
        var receipt = await ReadReceiptAsync(Host, client, MaxiReceipt());
        (await client.GetAsync($"/api/receipts/{receipt}/photo")).StatusCode.Should().Be(HttpStatusCode.OK);

        await ConfirmedAsync(client, receipt, store, []);

        (await client.GetAsync($"/api/receipts/{receipt}/photo")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Skipped_lines_create_nothing()
    {
        var client = await Host.SignedInClientAsync();
        var (milkProduct, milk, store) = await SightingApiTests.SetUpAsync(client);
        var (bananaProduct, _) = await BananasAsync(client);
        var receipt = await ReadReceiptAsync(Host, client, MaxiReceipt());

        await ConfirmedAsync(client, receipt, store, [Line(0, milk, 4.99m)]);

        (await HistoryAsync(client, milkProduct)).GetArrayLength().Should().Be(1);
        (await HistoryAsync(client, bananaProduct)).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Nothing_is_saved_before_confirmation()
    {
        var client = await Host.SignedInClientAsync();
        var (milkProduct, _, _) = await SightingApiTests.SetUpAsync(client);
        var receipt = await ReadReceiptAsync(Host, client, MaxiReceipt());

        await ProposalAsync(client, receipt);

        (await HistoryAsync(client, milkProduct)).GetArrayLength().Should().Be(0);
        (await client.GetFromJsonAsync<JsonElement>("/api/trips")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task The_Store_and_date_confirmed_are_the_users_whatever_the_receipt_says()
    {
        var client = await Host.SignedInClientAsync();
        var (milkProduct, milk, _) = await SightingApiTests.SetUpAsync(client);
        var iga = Id(await SightingApiTests.AddStoreAsync(client, "IGA"));
        var receipt = await ReadReceiptAsync(Host, client, MaxiReceipt());

        var trip = await ConfirmedAsync(client, receipt, iga, [Line(0, milk, 4.99m)], date: "2026-12-04");

        trip.GetProperty("storeName").GetString().Should().Be("IGA");
        trip.GetProperty("date").GetString().Should().Be("2026-12-04");
        var sighting = (await HistoryAsync(client, milkProduct)).EnumerateArray().Single();
        sighting.GetProperty("storeName").GetString().Should().Be("IGA");
        sighting.GetProperty("date").GetString().Should().Be("2026-12-04");
    }

    [Fact]
    public async Task A_Receipt_Sighting_replaces_my_Shelf_Sightings_of_the_same_Item_at_the_same_Store_that_day_only()
    {
        var client = await Host.SignedInClientAsync();
        var (milkProduct, milk, store) = await SightingApiTests.SetUpAsync(client);
        var other = Id(await CatalogApiTests.CreateItemAsync(client, milkProduct, "Québon 2% 2 L", "Québon"));
        var iga = Id(await SightingApiTests.AddStoreAsync(client, "IGA"));
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(milk, store, 5.49m, "2026-12-05"));   // replaced
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(milk, store, 5.29m, "2026-12-04"));   // another day
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(milk, iga, 5.19m, "2026-12-05"));     // another Store
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(other, store, 4.79m, "2026-12-05"));  // another Item
        var receipt = await ReadReceiptAsync(Host, client, MaxiReceipt());

        await ConfirmedAsync(client, receipt, store, [Line(0, milk, 4.99m)]);

        (await HistoryAsync(client, milkProduct)).EnumerateArray()
            .Select(s => (s.GetProperty("itemId").GetInt32(), s.GetProperty("storeId").GetInt32(), s.GetProperty("date").GetString(),
                s.GetProperty("price").GetDecimal(), s.GetProperty("source").GetString()))
            .Should().BeEquivalentTo([
                (milk, store, "2026-12-05", 4.99m, "Receipt"),
                (milk, iga, "2026-12-05", 5.19m, "Shelf"),
                (other, store, "2026-12-05", 4.79m, "Shelf"),
                (milk, store, "2026-12-04", 5.29m, "Shelf"),
            ]);
    }

    [Fact]
    public async Task An_old_receipt_gives_history_and_cut_offs_dated_from_the_receipt()
    {
        var client = await Host.SignedInClientAsync();
        var (product, item, store) = await SightingApiTests.SetUpAsync(client, "Weight", 1);
        var bought = DateOnly.FromDateTime(Host.Clock.Now.UtcDateTime).AddDays(-60);
        var date = bought.ToString("yyyy-MM-dd");
        var receipt = await ReadReceiptAsync(Host, client, ReceiptFrom("MAXI", bought));

        await ConfirmedAsync(client, receipt, store, [Line(0, item, 3m), Line(1, item, 4m)], date);

        (await HistoryAsync(client, product)).EnumerateArray().Select(s => s.GetProperty("date").GetString())
            .Should().Equal(date, date);
        var cutOffs = await client.GetFromJsonAsync<JsonElement>($"/api/products/{product}/cut-offs");
        cutOffs.GetProperty("sightingCount").GetInt32().Should().Be(2);
        cutOffs.GetProperty("bestPriceAtOrBelow").GetDecimal().Should().Be(3m);
        cutOffs.GetProperty("bestPriceSeenAt").GetProperty("date").GetString().Should().Be(date);
    }

    [Fact]
    public async Task The_Trip_total_is_the_one_confirmed_and_Trips_are_listed_newest_first()
    {
        var client = await Host.SignedInClientAsync();
        var (_, _, store) = await SightingApiTests.SetUpAsync(client);
        var iga = Id(await SightingApiTests.AddStoreAsync(client, "IGA"));
        var older = await ReadReceiptAsync(Host, client, ReceiptFrom("MAXI", new DateOnly(2026, 11, 20), total: 42.10m));
        var newer = await ReadReceiptAsync(Host, client, ReceiptFrom("IGA", new DateOnly(2026, 12, 1), total: 12.00m));

        await ConfirmedAsync(client, newer, iga, [], "2026-12-01", 12.50m);
        await ConfirmedAsync(client, older, store, [], "2026-11-20", 42.10m);

        var trips = await client.GetFromJsonAsync<JsonElement>("/api/trips");
        trips.EnumerateArray()
            .Select(t => (t.GetProperty("storeName").GetString(), t.GetProperty("date").GetString(), t.GetProperty("total").GetDecimal(),
                t.GetProperty("receiptId").GetInt32()))
            .Should().Equal(("IGA", "2026-12-01", 12.50m, newer), ("Maxi Laurier", "2026-11-20", 42.10m, older));
    }

    [Fact]
    public async Task A_receipt_is_confirmed_only_once()
    {
        var client = await Host.SignedInClientAsync();
        var (milkProduct, milk, store) = await SightingApiTests.SetUpAsync(client);
        var receipt = await ReadReceiptAsync(Host, client, MaxiReceipt());
        await ConfirmedAsync(client, receipt, store, [Line(0, milk, 4.99m)]);

        var again = await ConfirmAsync(client, receipt, store, [Line(0, milk, 4.99m)]);

        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Problem(again)).Should().Contain("already confirmed");
        (await HistoryAsync(client, milkProduct)).GetArrayLength().Should().Be(1);
        (await client.GetFromJsonAsync<JsonElement>("/api/trips")).GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task A_receipt_that_was_not_read_cannot_be_confirmed()
    {
        var client = await Host.SignedInClientAsync();
        var (_, _, store) = await SightingApiTests.SetUpAsync(client);
        var photo = ReceiptPhotos.Jpeg();
        Host.Receipts.Fails(photo);
        var failed = Id(await UploadedAsync(client, photo));
        await ReadOutcomeAsync(client, failed);

        var res = await ConfirmAsync(client, failed, store, []);

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await client.GetFromJsonAsync<JsonElement>("/api/trips")).GetArrayLength().Should().Be(0);
        (await ConfirmAsync(client, 987654, store, [])).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("no date")]
    [InlineData("no total")]
    [InlineData("negative total")]
    [InlineData("no such line")]
    [InlineData("a line twice")]
    [InlineData("zero price")]
    [InlineData("basis that does not fit")]
    [InlineData("unknown Item")]
    [InlineData("unknown Store")]
    public async Task A_confirmation_that_does_not_add_up_is_refused_and_saves_nothing(string problem)
    {
        var client = await Host.SignedInClientAsync();
        var (milkProduct, milk, store) = await SightingApiTests.SetUpAsync(client);
        await SightingApiTests.RecordAsync(client, SightingApiTests.Body(milk, store, 5.49m, "2026-12-05"));
        var receipt = await ReadReceiptAsync(Host, client, MaxiReceipt());
        var good = Line(0, milk, 4.99m);

        var res = problem switch
        {
            "no date" => await ConfirmAsync(client, receipt, store, [good], date: null),
            "no total" => await ConfirmAsync(client, receipt, store, [good], total: null),
            "negative total" => await ConfirmAsync(client, receipt, store, [good], total: -1m),
            "no such line" => await ConfirmAsync(client, receipt, store, [good, Line(2, milk, 1m)]),
            "a line twice" => await ConfirmAsync(client, receipt, store, [good, Line(0, milk, 1m)]),
            "zero price" => await ConfirmAsync(client, receipt, store, [Line(0, milk, 0m)]),
            "basis that does not fit" => await ConfirmAsync(client, receipt, store, [Line(0, milk, 4.99m, "Kg")]),
            "unknown Item" => await ConfirmAsync(client, receipt, store, [good, Line(1, 987654, 1m)]),
            _ => await ConfirmAsync(client, receipt, 987654, [good]),
        };

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest, await res.Content.ReadAsStringAsync());
        Status(await client.GetFromJsonAsync<JsonElement>($"/api/receipts/{receipt}")).Should().Be("Read");
        (await client.GetFromJsonAsync<JsonElement>("/api/trips")).GetArrayLength().Should().Be(0);
        (await HistoryAsync(client, milkProduct)).EnumerateArray().Select(s => s.GetProperty("source").GetString()).Should().Equal("Shelf");
        (await client.GetAsync($"/api/receipts/{receipt}/photo")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---- What a confirmed receipt changes elsewhere ----

    [Fact]
    public async Task A_confirmed_receipt_cannot_be_deleted()
    {
        var client = await Host.SignedInClientAsync();
        var (_, _, store) = await SightingApiTests.SetUpAsync(client);
        var receipt = await ReadReceiptAsync(Host, client, MaxiReceipt());
        await ConfirmedAsync(client, receipt, store, []);

        var res = await client.DeleteAsync($"/api/receipts/{receipt}");

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        Status(await client.GetFromJsonAsync<JsonElement>($"/api/receipts/{receipt}")).Should().Be("Confirmed");
    }

    [Fact]
    public async Task A_Store_with_Trips_cannot_be_removed()
    {
        var client = await Host.SignedInClientAsync();
        var store = Id(await SightingApiTests.AddStoreAsync(client, "Maxi Laurier"));
        var receipt = await ReadReceiptAsync(Host, client, MaxiReceipt());
        await ConfirmedAsync(client, receipt, store, []);

        var res = await client.DeleteAsync($"/api/stores/{store}");

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Problem(res)).Should().Contain("1 Trip").And.Contain("cannot be removed");
        (await client.GetFromJsonAsync<JsonElement>("/api/stores")).EnumerateArray().Select(Id).Should().Contain(store);
    }

    // ---- The photo ----

    [Fact]
    public async Task The_photo_is_served_as_its_own_type_only()
    {
        var client = await Host.SignedInClientAsync();
        var id = Id(await UploadedAsync(client, ReceiptPhotos.Jpeg()));

        var res = await client.GetAsync($"/api/receipts/{id}/photo");

        res.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
    }

    [Fact]
    public async Task A_photo_that_cannot_be_deleted_does_not_fail_deleting_the_receipt()
    {
        var client = await Host.SignedInClientAsync();
        var photo = ReceiptPhotos.Jpeg();
        Host.Receipts.Fails(photo);
        var id = Id(await UploadedAsync(client, photo));
        await ReadOutcomeAsync(client, id);
        await MakePhotoUndeletableAsync(client, id);

        (await client.DeleteAsync($"/api/receipts/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await client.GetAsync($"/api/receipts/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_photo_that_cannot_be_deleted_does_not_fail_the_confirmation()
    {
        var client = await Host.SignedInClientAsync();
        var (milkProduct, milk, store) = await SightingApiTests.SetUpAsync(client);
        var receipt = await ReadReceiptAsync(Host, client, MaxiReceipt());
        await MakePhotoUndeletableAsync(client, receipt);

        await ConfirmedAsync(client, receipt, store, [Line(0, milk, 4.99m)]);

        Status(await client.GetFromJsonAsync<JsonElement>($"/api/receipts/{receipt}")).Should().Be("Confirmed");
        (await HistoryAsync(client, milkProduct)).GetArrayLength().Should().Be(1);
    }

    /// <summary>Puts a folder where the receipt's photo file is, so deleting the photo fails.</summary>
    private async Task MakePhotoUndeletableAsync(HttpClient client, int receiptId)
    {
        var account = (await client.GetFromJsonAsync<JsonElement>("/api/me")).GetProperty("id").GetString()!;
        var path = Path.Combine(Host.ContentRoot, "App_Data", "receipts", account, $"{receiptId}.jpg");
        File.Exists(path).Should().BeTrue();
        File.Delete(path);
        Directory.CreateDirectory(path);
    }
}
