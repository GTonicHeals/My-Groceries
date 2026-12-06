using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;
using static MyGroceries.Tests.Api.ReceiptApiTests;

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
}
