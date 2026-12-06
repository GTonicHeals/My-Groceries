using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>An Item's optional barcode: lookup, normalization, uniqueness per account, and isolation.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class ItemBarcodeApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    private static async Task<int> ProductAsync(HttpClient client, string name = "2% milk") =>
        (await CatalogApiTests.CreateProductAsync(client, name)).GetProperty("id").GetInt32();

    private static Task<HttpResponseMessage> AddItemAsync(HttpClient client, int productId, string name, string? barcode) =>
        client.PostAsJsonAsync($"/api/products/{productId}/items", new { name, packageSize = 2, barcode });

    private static async Task<JsonElement> SavedAsync(HttpResponseMessage res)
    {
        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Task<HttpResponseMessage> LookupAsync(HttpClient client, string barcode) =>
        client.GetAsync($"/api/items/by-barcode/{Uri.EscapeDataString(barcode)}");

    [Fact]
    public async Task A_barcode_finds_its_Item_with_its_Product()
    {
        var client = await Host.SignedInClientAsync();
        var productId = await ProductAsync(client, "Milk");
        var item = await SavedAsync(await AddItemAsync(client, productId, "Natrel 2 L", "0059749893133"));
        item.GetProperty("barcode").GetString().Should().Be("0059749893133");

        var res = await LookupAsync(client, "0059749893133");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var found = await res.Content.ReadFromJsonAsync<JsonElement>();
        found.GetProperty("item").GetProperty("id").GetInt32().Should().Be(item.GetProperty("id").GetInt32());
        found.GetProperty("item").GetProperty("name").GetString().Should().Be("Natrel 2 L");
        found.GetProperty("product").GetProperty("id").GetInt32().Should().Be(productId);
        found.GetProperty("product").GetProperty("name").GetString().Should().Be("Milk");
        found.GetProperty("product").GetProperty("measure").GetString().Should().Be("Volume");
    }

    [Fact]
    public async Task An_unknown_barcode_is_404()
    {
        var client = await Host.SignedInClientAsync();

        (await LookupAsync(client, "4006381333931")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_barcode_too_long_to_be_stored_is_not_found_rather_than_an_error()
    {
        var client = await Host.SignedInClientAsync();

        (await LookupAsync(client, new string('1', 33))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_barcode_too_long_to_save_is_refused()
    {
        var client = await Host.SignedInClientAsync();

        (await AddItemAsync(client, await ProductAsync(client), "Long", new string('1', 33))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_barcode_is_optional_and_many_Items_may_have_none()
    {
        var client = await Host.SignedInClientAsync();
        var productId = await ProductAsync(client);

        var first = await SavedAsync(await AddItemAsync(client, productId, "A", null));
        await SavedAsync(await AddItemAsync(client, productId, "B", "  "));

        first.GetProperty("barcode").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_barcode_is_trimmed_and_a_UPC_A_is_stored_and_found_as_EAN_13()
    {
        var client = await Host.SignedInClientAsync();
        var productId = await ProductAsync(client);

        var item = await SavedAsync(await AddItemAsync(client, productId, "Natrel", " 059749893133 "));

        item.GetProperty("barcode").GetString().Should().Be("0059749893133");
        (await LookupAsync(client, "059749893133")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await LookupAsync(client, " 0059749893133 ")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_duplicate_barcode_is_refused_naming_the_Item_that_has_it()
    {
        var client = await Host.SignedInClientAsync();
        var productId = await ProductAsync(client);
        await SavedAsync(await AddItemAsync(client, productId, "Natrel 2 L", "0059749893133"));

        // The same code typed as a UPC-A is the same barcode.
        var res = await AddItemAsync(client, productId, "Other milk", "059749893133");

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString().Should().Contain("Natrel 2 L");
        (await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}")).GetProperty("items").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Editing_an_Item_can_keep_its_barcode_but_not_take_another_Items()
    {
        var client = await Host.SignedInClientAsync();
        var productId = await ProductAsync(client);
        var a = await SavedAsync(await AddItemAsync(client, productId, "A", "0059749893133"));
        var b = await SavedAsync(await AddItemAsync(client, productId, "B", "4006381333931"));

        var keep = await client.PutAsJsonAsync($"/api/items/{a.GetProperty("id").GetInt32()}", new { name = "A renamed", packageSize = 2, barcode = "0059749893133" });
        var take = await client.PutAsJsonAsync($"/api/items/{b.GetProperty("id").GetInt32()}", new { name = "B", packageSize = 2, barcode = "0059749893133" });

        keep.StatusCode.Should().Be(HttpStatusCode.OK);
        take.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await take.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString().Should().Contain("A renamed");
        (await LookupAsync(client, "4006381333931")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Two_accounts_may_use_the_same_barcode_and_each_finds_only_their_own_Item()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        var aliceItem = await SavedAsync(await AddItemAsync(alice, await ProductAsync(alice, "Alice milk"), "Alice's", "0059749893133"));
        var bobItem = await SavedAsync(await AddItemAsync(bob, await ProductAsync(bob, "Bob milk"), "Bob's", "0059749893133"));

        var forAlice = await (await LookupAsync(alice, "0059749893133")).Content.ReadFromJsonAsync<JsonElement>();
        var forBob = await (await LookupAsync(bob, "0059749893133")).Content.ReadFromJsonAsync<JsonElement>();

        forAlice.GetProperty("item").GetProperty("id").GetInt32().Should().Be(aliceItem.GetProperty("id").GetInt32());
        forBob.GetProperty("item").GetProperty("id").GetInt32().Should().Be(bobItem.GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Another_account_never_finds_my_barcode()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        await SavedAsync(await AddItemAsync(alice, await ProductAsync(alice), "Alice's", "4006381333931"));

        (await LookupAsync(bob, "4006381333931")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
