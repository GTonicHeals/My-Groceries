using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>Per-account settings: <c>GET</c> and <c>PUT /api/settings</c>.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class SettingsApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    public static readonly object ValidSettings = new
    {
        currencySymbol = "€", displayUnits = "US", lookbackDays = 90, dealMarginPercent = 15,
    };

    [Fact]
    public async Task A_new_account_has_the_default_settings()
    {
        var client = await Host.SignedInClientAsync();

        var s = await client.GetFromJsonAsync<JsonElement>("/api/settings");

        s.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(
            ["currencySymbol", "displayUnits", "lookbackDays", "dealMarginPercent", "myBudgetAddress", "myBudgetCategory"]);
        s.GetProperty("currencySymbol").GetString().Should().Be("$");
        s.GetProperty("displayUnits").GetString().Should().Be("Metric");
        s.GetProperty("lookbackDays").GetInt32().Should().Be(180);
        s.GetProperty("dealMarginPercent").GetInt32().Should().Be(10);
        s.GetProperty("myBudgetAddress").GetString().Should().BeEmpty();
        s.GetProperty("myBudgetCategory").GetString().Should().BeEmpty();
    }

    private static object WithMyBudget(string? address, string? category) => new
    {
        currencySymbol = "$", displayUnits = "Metric", lookbackDays = 180, dealMarginPercent = 10,
        myBudgetAddress = address, myBudgetCategory = category,
    };

    [Fact]
    public async Task The_My_Budget_address_and_category_are_saved_and_trimmed()
    {
        var client = await Host.SignedInClientAsync();

        var put = await client.PutAsJsonAsync("/api/settings", WithMyBudget("  https://budget.example.test/app  ", " Groceries "));

        put.StatusCode.Should().Be(HttpStatusCode.OK);
        var s = await client.GetFromJsonAsync<JsonElement>("/api/settings");
        s.GetProperty("myBudgetAddress").GetString().Should().Be("https://budget.example.test/app");
        s.GetProperty("myBudgetCategory").GetString().Should().Be("Groceries");
    }

    [Fact]
    public async Task The_My_Budget_address_and_category_can_be_cleared()
    {
        var client = await Host.SignedInClientAsync();
        await client.PutAsJsonAsync("/api/settings", WithMyBudget("http://budget.example.test", "Groceries"));

        var put = await client.PutAsJsonAsync("/api/settings", WithMyBudget(null, null));

        put.StatusCode.Should().Be(HttpStatusCode.OK);
        var s = await client.GetFromJsonAsync<JsonElement>("/api/settings");
        s.GetProperty("myBudgetAddress").GetString().Should().BeEmpty();
        s.GetProperty("myBudgetCategory").GetString().Should().BeEmpty();
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JaVaScRiPt:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("ftp://budget.example.test")]
    [InlineData("budget.example.test")]
    [InlineData("/activity")]
    [InlineData("https://")]
    public async Task A_My_Budget_address_that_is_not_an_absolute_http_or_https_address_is_refused(string address)
    {
        var client = await Host.SignedInClientAsync();

        var put = await client.PutAsJsonAsync("/api/settings", WithMyBudget(address, "Groceries"));

        put.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await put.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()
            .Should().Be("My Budget address must be a full web address starting with http:// or https://.");
        (await client.GetFromJsonAsync<JsonElement>("/api/settings")).GetProperty("myBudgetAddress").GetString().Should().BeEmpty();
    }

    [Fact]
    public async Task A_too_long_My_Budget_category_is_refused()
    {
        var client = await Host.SignedInClientAsync();

        var put = await client.PutAsJsonAsync("/api/settings", WithMyBudget("https://budget.example.test", new string('x', 101)));

        put.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await put.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()
            .Should().Be("My Budget category is at most 100 characters.");
    }

    [Fact]
    public async Task Saved_settings_are_returned_afterwards()
    {
        var client = await Host.SignedInClientAsync();

        var put = await client.PutAsJsonAsync("/api/settings", ValidSettings);

        put.StatusCode.Should().Be(HttpStatusCode.OK);
        var s = await client.GetFromJsonAsync<JsonElement>("/api/settings");
        s.GetProperty("currencySymbol").GetString().Should().Be("€");
        s.GetProperty("displayUnits").GetString().Should().Be("US");
        s.GetProperty("lookbackDays").GetInt32().Should().Be(90);
        s.GetProperty("dealMarginPercent").GetInt32().Should().Be(15);
    }

    [Fact]
    public async Task Saving_twice_keeps_the_latest_settings()
    {
        var client = await Host.SignedInClientAsync();
        await client.PutAsJsonAsync("/api/settings", ValidSettings);

        await client.PutAsJsonAsync("/api/settings", new
        {
            currencySymbol = "£", displayUnits = "Metric", lookbackDays = 365, dealMarginPercent = 5,
        });

        var s = await client.GetFromJsonAsync<JsonElement>("/api/settings");
        s.GetProperty("currencySymbol").GetString().Should().Be("£");
        s.GetProperty("lookbackDays").GetInt32().Should().Be(365);
    }

    public static TheoryData<string, object> InvalidSettings => new()
    {
        { "Currency symbol is required.", new { currencySymbol = " ", displayUnits = "Metric", lookbackDays = 180, dealMarginPercent = 10 } },
        { "Currency symbol is at most 5 characters.", new { currencySymbol = "dollars", displayUnits = "Metric", lookbackDays = 180, dealMarginPercent = 10 } },
        { "Lookback window is 1 to 3650 days.", new { currencySymbol = "$", displayUnits = "Metric", lookbackDays = 0, dealMarginPercent = 10 } },
        { "Deal margin is 0 to 99 percent.", new { currencySymbol = "$", displayUnits = "Metric", lookbackDays = 180, dealMarginPercent = 100 } },
    };

    [Theory]
    [MemberData(nameof(InvalidSettings))]
    public async Task Invalid_settings_are_refused_with_a_reason(string reason, object settings)
    {
        var client = await Host.SignedInClientAsync();

        var put = await client.PutAsJsonAsync("/api/settings", settings);

        put.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await put.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString().Should().Be(reason);
        (await client.GetFromJsonAsync<JsonElement>("/api/settings")).GetProperty("lookbackDays").GetInt32().Should().Be(180);
    }

    [Fact]
    public async Task The_currency_symbol_is_trimmed_and_may_be_one_to_five_characters()
    {
        var client = await Host.SignedInClientAsync();

        foreach (var (sent, kept) in new[] { ("  kr  ", "kr"), ("£", "£"), ("Fr.CH", "Fr.CH") })
        {
            var put = await client.PutAsJsonAsync("/api/settings", new
            {
                currencySymbol = sent, displayUnits = "Metric", lookbackDays = 180, dealMarginPercent = 10,
            });
            put.StatusCode.Should().Be(HttpStatusCode.OK);
            (await client.GetFromJsonAsync<JsonElement>("/api/settings")).GetProperty("currencySymbol").GetString().Should().Be(kept);
        }
    }

    [Fact]
    public async Task Settings_belong_to_the_account_that_saved_them()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();

        await alice.PutAsJsonAsync("/api/settings", ValidSettings);

        var s = await bob.GetFromJsonAsync<JsonElement>("/api/settings");
        s.GetProperty("currencySymbol").GetString().Should().Be("$");
        s.GetProperty("displayUnits").GetString().Should().Be("Metric");
    }

    [Fact]
    public async Task Unknown_display_units_are_refused()
    {
        var client = await Host.SignedInClientAsync();

        var put = await client.PutAsJsonAsync("/api/settings", new
        {
            currencySymbol = "$", displayUnits = "Imperial", lookbackDays = 180, dealMarginPercent = 10,
        });

        put.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
