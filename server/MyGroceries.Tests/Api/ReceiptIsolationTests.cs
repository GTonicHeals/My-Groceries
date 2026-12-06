using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;
using static MyGroceries.Tests.Api.ReceiptApiTests;
using static MyGroceries.Tests.Api.ReceiptConfirmationApiTests;

namespace MyGroceries.Tests.Api;

/// <summary>Another account's receipts, and their photos, are invisible and cannot be changed or removed.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class ReceiptIsolationTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    private static int Id(JsonElement e) => e.GetProperty("id").GetInt32();

    [Fact]
    public async Task Receipt_lists_never_include_another_accounts_receipts()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        await UploadedAsync(alice, ReceiptPhotos.Jpeg());
        var bobs = Id(await UploadedAsync(bob, ReceiptPhotos.Jpeg()));

        var list = await bob.GetFromJsonAsync<JsonElement>("/api/receipts");

        list.EnumerateArray().Select(Id).Should().Equal(bobs);
    }

    [Fact]
    public async Task Another_account_gets_404_for_my_receipt_and_its_photo()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var photo = ReceiptPhotos.Jpeg();
        Host.Receipts.Reads(photo, MaxiReceipt());
        var id = Id(await UploadedAsync(alice, photo));
        await ReadOutcomeAsync(alice, id);

        (await bob.GetAsync($"/api/receipts/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.GetAsync($"/api/receipts/{id}/photo")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Another_account_gets_404_when_trying_again_or_deleting_my_receipt()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var photo = ReceiptPhotos.Jpeg();
        Host.Receipts.Fails(photo);
        var id = Id(await UploadedAsync(alice, photo));
        await ReadOutcomeAsync(alice, id);

        (await bob.PostAsync($"/api/receipts/{id}/try-again", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.DeleteAsync($"/api/receipts/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var mine = await alice.GetFromJsonAsync<JsonElement>($"/api/receipts/{id}");
        mine.GetProperty("status").GetString().Should().Be("Failed");
        (await alice.GetAsync($"/api/receipts/{id}/photo")).StatusCode.Should().Be(HttpStatusCode.OK);
        Host.Receipts.TimesAsked(photo).Should().Be(1);
    }

    [Fact]
    public async Task A_receipt_cannot_propose_another_accounts_Store()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var aliceStore = Id(await SightingApiTests.AddStoreAsync(alice, "Maxi Laurier"));

        var res = await UploadAsync(bob, ReceiptPhotos.Jpeg(), aliceStore);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await bob.GetFromJsonAsync<JsonElement>("/api/receipts")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Another_account_cannot_see_the_proposal_for_or_confirm_my_receipt()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var receipt = await ReadReceiptAsync(Host, alice, MaxiReceipt());
        var bobStore = Id(await SightingApiTests.AddStoreAsync(bob, "Maxi Laurier"));

        (await bob.GetAsync($"/api/receipts/{receipt}/proposal")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ConfirmAsync(bob, receipt, bobStore, [])).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await alice.GetFromJsonAsync<JsonElement>($"/api/receipts/{receipt}")).GetProperty("status").GetString().Should().Be("Read");
        (await bob.GetFromJsonAsync<JsonElement>("/api/trips")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task The_proposal_never_names_another_accounts_Store()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        await SightingApiTests.AddStoreAsync(alice, "IGA Duchemin");
        var receipt = await ReadReceiptAsync(Host, bob, MaxiReceipt() with
        {
            Store = new MyGroceries.Features.Receipts.Domain.ReceiptStoreHeader("IGA DUCHEMIN", null),
        });

        var proposal = await bob.GetFromJsonAsync<JsonElement>($"/api/receipts/{receipt}/proposal");

        proposal.GetProperty("storeId").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_confirmation_cannot_use_another_accounts_Item_or_Store()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var (_, aliceItem, aliceStore) = await SightingApiTests.SetUpAsync(alice);
        var (bobProduct, bobItem, bobStore) = await SightingApiTests.SetUpAsync(bob);
        var receipt = await ReadReceiptAsync(Host, bob, MaxiReceipt());

        (await ConfirmAsync(bob, receipt, bobStore, [Line(0, aliceItem, 4.99m)])).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ConfirmAsync(bob, receipt, aliceStore, [Line(0, bobItem, 4.99m)])).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await bob.GetFromJsonAsync<JsonElement>($"/api/receipts/{receipt}")).GetProperty("status").GetString().Should().Be("Read");
        (await bob.GetFromJsonAsync<JsonElement>($"/api/products/{bobProduct}/sightings")).GetArrayLength().Should().Be(0);
        (await bob.GetFromJsonAsync<JsonElement>("/api/trips")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Trip_lists_never_include_another_accounts_Trips()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var aliceStore = Id(await SightingApiTests.AddStoreAsync(alice, "Maxi Laurier"));
        var bobStore = Id(await SightingApiTests.AddStoreAsync(bob, "IGA"));
        var alices = await ReadReceiptAsync(Host, alice, MaxiReceipt());
        var bobs = await ReadReceiptAsync(Host, bob, MaxiReceipt());
        (await ConfirmAsync(alice, alices, aliceStore, [])).StatusCode.Should().Be(HttpStatusCode.Created);
        (await ConfirmAsync(bob, bobs, bobStore, [])).StatusCode.Should().Be(HttpStatusCode.Created);

        var list = await bob.GetFromJsonAsync<JsonElement>("/api/trips");

        list.EnumerateArray().Select(t => t.GetProperty("receiptId").GetInt32()).Should().Equal(bobs);
    }

    [Fact]
    public async Task Confirming_my_receipt_leaves_another_accounts_Shelf_Sightings_alone()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var (aliceProduct, aliceItem, aliceStore) = await SightingApiTests.SetUpAsync(alice);
        await SightingApiTests.RecordAsync(alice, SightingApiTests.Body(aliceItem, aliceStore, 5.49m, "2026-12-05"));
        var (_, bobItem, bobStore) = await SightingApiTests.SetUpAsync(bob);
        var receipt = await ReadReceiptAsync(Host, bob, MaxiReceipt());

        (await ConfirmAsync(bob, receipt, bobStore, [Line(0, bobItem, 4.99m)])).StatusCode.Should().Be(HttpStatusCode.Created);

        (await alice.GetFromJsonAsync<JsonElement>($"/api/products/{aliceProduct}/sightings")).GetArrayLength().Should().Be(1);
    }
}
