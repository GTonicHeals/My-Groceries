using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>Products and Items: <c>/api/products</c> and <c>/api/items</c>.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class CatalogApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    public static async Task<JsonElement> CreateProductAsync(HttpClient client, string name = "2% milk", string measure = "Volume")
    {
        var res = await client.PostAsJsonAsync("/api/products", new { name, measure });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    public static async Task<JsonElement> CreateItemAsync(
        HttpClient client, int productId, string name = "Natrel 2% milk 2 L", string? brand = "Natrel", double packageSize = 2)
    {
        var res = await client.PostAsJsonAsync($"/api/products/{productId}/items", new { name, brand, packageSize });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Creating_a_product_returns_it_with_its_measure_and_no_items()
    {
        var client = await Host.SignedInClientAsync();

        var res = await client.PostAsJsonAsync("/api/products", new { name = "  2% milk ", measure = "Volume" });

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var p = await res.Content.ReadFromJsonAsync<JsonElement>();
        p.EnumerateObject().Select(x => x.Name).Should().BeEquivalentTo(["id", "name", "measure", "items"]);
        p.GetProperty("name").GetString().Should().Be("2% milk");
        p.GetProperty("measure").GetString().Should().Be("Volume");
        p.GetProperty("items").GetArrayLength().Should().Be(0);
        res.Headers.Location!.ToString().Should().Be($"/api/products/{p.GetProperty("id").GetInt32()}");
    }

    [Theory]
    [InlineData("", "Volume")]
    [InlineData("   ", "Count")]
    [InlineData("Milk", "Litres")]
    public async Task Creating_a_product_needs_a_name_and_a_known_measure(string name, string measure)
    {
        var client = await Host.SignedInClientAsync();

        var res = await client.PostAsJsonAsync("/api/products", new { name, measure });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_missing_name_is_explained()
    {
        var client = await Host.SignedInClientAsync();

        var res = await client.PostAsJsonAsync("/api/products", new { name = "", measure = "Weight" });

        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString().Should().Be("Name is required.");
    }

    [Fact]
    public async Task A_product_can_be_read_by_id()
    {
        var client = await Host.SignedInClientAsync();
        var created = await CreateProductAsync(client, "Bananas", "Weight");

        var got = await client.GetFromJsonAsync<JsonElement>($"/api/products/{created.GetProperty("id").GetInt32()}");

        got.GetProperty("name").GetString().Should().Be("Bananas");
        got.GetProperty("measure").GetString().Should().Be("Weight");
    }

    [Fact]
    public async Task Renaming_a_product_keeps_its_measure_and_items()
    {
        var client = await Host.SignedInClientAsync();
        var p = await CreateProductAsync(client);
        var id = p.GetProperty("id").GetInt32();
        await CreateItemAsync(client, id);

        var res = await client.PutAsJsonAsync($"/api/products/{id}", new { name = "Lactantia 2% milk" });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var renamed = await res.Content.ReadFromJsonAsync<JsonElement>();
        renamed.GetProperty("name").GetString().Should().Be("Lactantia 2% milk");
        renamed.GetProperty("measure").GetString().Should().Be("Volume");
        renamed.GetProperty("items").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task A_products_measure_cannot_be_changed()
    {
        var client = await Host.SignedInClientAsync();
        var id = (await CreateProductAsync(client)).GetProperty("id").GetInt32();

        var res = await client.PutAsJsonAsync($"/api/products/{id}", new { name = "2% milk", measure = "Weight" });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()
            .Should().Be("A Product's Measure cannot be changed after it is created.");
        (await client.GetFromJsonAsync<JsonElement>($"/api/products/{id}")).GetProperty("measure").GetString().Should().Be("Volume");
    }

    [Fact]
    public async Task Restating_the_same_measure_on_rename_is_fine()
    {
        var client = await Host.SignedInClientAsync();
        var id = (await CreateProductAsync(client)).GetProperty("id").GetInt32();

        var res = await client.PutAsJsonAsync($"/api/products/{id}", new { name = "Milk", measure = "Volume" });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deleting_a_product_deletes_its_items()
    {
        var client = await Host.SignedInClientAsync();
        var id = (await CreateProductAsync(client)).GetProperty("id").GetInt32();
        var itemId = (await CreateItemAsync(client, id)).GetProperty("id").GetInt32();

        var res = await client.DeleteAsync($"/api/products/{id}");

        res.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetAsync($"/api/products/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync($"/api/items/{itemId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Several_items_can_belong_to_one_product()
    {
        var client = await Host.SignedInClientAsync();
        var id = (await CreateProductAsync(client)).GetProperty("id").GetInt32();
        await CreateItemAsync(client, id, "Natrel 2% milk 2 L", "Natrel", 2);
        await CreateItemAsync(client, id, "Lactantia 2% milk 1 L", "Lactantia", 1);
        await CreateItemAsync(client, id, "Store-brand 2% milk 4 L", null, 4);

        var p = await client.GetFromJsonAsync<JsonElement>($"/api/products/{id}");

        p.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString())
            .Should().BeEquivalentTo(["Natrel 2% milk 2 L", "Lactantia 2% milk 1 L", "Store-brand 2% milk 4 L"]);
    }

    [Fact]
    public async Task An_item_has_a_name_an_optional_brand_and_a_package_size_in_the_base_unit()
    {
        var client = await Host.SignedInClientAsync();
        var id = (await CreateProductAsync(client)).GetProperty("id").GetInt32();

        var res = await client.PostAsJsonAsync($"/api/products/{id}/items",
            new { name = " Natrel 2% milk 2 L ", brand = " Natrel ", packageSize = 2 });

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var item = await res.Content.ReadFromJsonAsync<JsonElement>();
        item.EnumerateObject().Select(x => x.Name).Should().BeEquivalentTo(["id", "productId", "name", "brand", "soldAs", "packageSize", "conversion", "barcode"]);
        item.GetProperty("productId").GetInt32().Should().Be(id);
        item.GetProperty("name").GetString().Should().Be("Natrel 2% milk 2 L");
        item.GetProperty("brand").GetString().Should().Be("Natrel");
        item.GetProperty("packageSize").GetDouble().Should().Be(2);
        res.Headers.Location!.ToString().Should().Be($"/api/items/{item.GetProperty("id").GetInt32()}");
    }

    [Fact]
    public async Task A_blank_brand_is_stored_as_no_brand()
    {
        var client = await Host.SignedInClientAsync();
        var id = (await CreateProductAsync(client)).GetProperty("id").GetInt32();

        var item = await CreateItemAsync(client, id, "Plain milk", "  ", 1);

        item.GetProperty("brand").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("", 1.0, "Name is required.")]
    [InlineData("Milk", 0.0, "Package size must be more than zero.")]
    [InlineData("Milk", -1.0, "Package size must be more than zero.")]
    public async Task An_invalid_item_is_refused_with_a_reason(string name, double size, string detail)
    {
        var client = await Host.SignedInClientAsync();
        var id = (await CreateProductAsync(client)).GetProperty("id").GetInt32();

        var res = await client.PostAsJsonAsync($"/api/products/{id}/items", new { name, packageSize = size });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString().Should().Be(detail);
    }

    [Fact]
    public async Task An_item_can_be_edited_and_read_by_id()
    {
        var client = await Host.SignedInClientAsync();
        var id = (await CreateProductAsync(client)).GetProperty("id").GetInt32();
        var itemId = (await CreateItemAsync(client, id)).GetProperty("id").GetInt32();

        var res = await client.PutAsJsonAsync($"/api/items/{itemId}", new { name = "Natrel 2% milk 1.5 L", brand = (string?)null, packageSize = 1.5 });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var got = await client.GetFromJsonAsync<JsonElement>($"/api/items/{itemId}");
        got.GetProperty("name").GetString().Should().Be("Natrel 2% milk 1.5 L");
        got.GetProperty("brand").ValueKind.Should().Be(JsonValueKind.Null);
        got.GetProperty("packageSize").GetDouble().Should().Be(1.5);
    }

    [Fact]
    public async Task Deleting_an_item_leaves_its_product_and_other_items()
    {
        var client = await Host.SignedInClientAsync();
        var id = (await CreateProductAsync(client)).GetProperty("id").GetInt32();
        var gone = (await CreateItemAsync(client, id, "A", null, 1)).GetProperty("id").GetInt32();
        await CreateItemAsync(client, id, "B", null, 2);

        (await client.DeleteAsync($"/api/items/{gone}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await client.GetAsync($"/api/items/{gone}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var p = await client.GetFromJsonAsync<JsonElement>($"/api/products/{id}");
        p.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()).Should().Equal("B");
    }

    [Fact]
    public async Task Adding_an_item_to_a_missing_product_is_404()
    {
        var client = await Host.SignedInClientAsync();

        var res = await client.PostAsJsonAsync("/api/products/999999/items", new { name = "Milk", packageSize = 1 });

        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_list_is_sorted_by_name_and_includes_items()
    {
        var client = await Host.SignedInClientAsync();
        var b = (await CreateProductAsync(client, "butter", "Weight")).GetProperty("id").GetInt32();
        await CreateProductAsync(client, "Apples", "Weight");
        await CreateProductAsync(client, "Zucchini", "Weight");
        await CreateProductAsync(client, "apricots", "Weight");
        await CreateItemAsync(client, b, "Salted butter 454 g", null, 0.454);

        var list = await client.GetFromJsonAsync<JsonElement>("/api/products");

        // Case-insensitive: "butter" comes before "Zucchini", "Apples" before "apricots".
        list.EnumerateArray().Select(p => p.GetProperty("name").GetString())
            .Should().Equal("Apples", "apricots", "butter", "Zucchini");
        list[2].GetProperty("items")[0].GetProperty("packageSize").GetDouble().Should().Be(0.454);
    }

    [Fact]
    public async Task Searching_finds_products_by_name_ignoring_case()
    {
        var client = await Host.SignedInClientAsync();
        var tag = Guid.NewGuid().ToString("N")[..8];
        await CreateProductAsync(client, $"{tag} Oat milk");
        await CreateProductAsync(client, $"{tag} Bread", "Count");

        var found = await client.GetFromJsonAsync<JsonElement>($"/api/products?q={tag.ToUpperInvariant()}+OAT");

        found.EnumerateArray().Select(p => p.GetProperty("name").GetString()).Should().Equal($"{tag} Oat milk");
    }

    [Fact]
    public async Task Searching_finds_the_product_of_a_matching_item_by_name_or_brand()
    {
        var client = await Host.SignedInClientAsync();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var milk = (await CreateProductAsync(client, $"{tag} milk")).GetProperty("id").GetInt32();
        var bread = (await CreateProductAsync(client, $"{tag} bread", "Count")).GetProperty("id").GetInt32();
        await CreateItemAsync(client, milk, "Whole 1 L", $"Lactantia{tag}", 1);
        await CreateItemAsync(client, milk, "Other 2 L", null, 2);
        await CreateItemAsync(client, bread, $"{tag}-grain loaf", null, 1);

        var byBrand = await client.GetFromJsonAsync<JsonElement>($"/api/products?q=lactantia{tag}");
        var byItemName = await client.GetFromJsonAsync<JsonElement>($"/api/products?q={tag}-grain");

        byBrand.EnumerateArray().Select(p => p.GetProperty("id").GetInt32()).Should().Equal(milk);
        byItemName.EnumerateArray().Select(p => p.GetProperty("id").GetInt32()).Should().Equal(bread);
        // The product comes back whole, with all its items, not only the matching one.
        byBrand[0].GetProperty("items").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task Search_treats_percent_literally()
    {
        var client = await Host.SignedInClientAsync();
        var tag = Guid.NewGuid().ToString("N")[..8];
        await CreateProductAsync(client, $"{tag}% milk");
        await CreateProductAsync(client, $"{tag} apples");

        var found = await client.GetFromJsonAsync<JsonElement>($"/api/products?q={tag}%25");

        found.EnumerateArray().Select(p => p.GetProperty("name").GetString()).Should().Equal($"{tag}% milk");
    }
}
