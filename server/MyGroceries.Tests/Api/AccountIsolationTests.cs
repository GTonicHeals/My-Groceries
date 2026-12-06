using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>
/// Every record belongs to exactly one account and nothing is shared between accounts.
/// <para>The pattern for each account-owned resource: <c>var (alice, bob) = await Host.TwoAccountsAsync();</c>,
/// Alice creates or changes something, then Bob's list must not include it, Bob's GET/PUT/DELETE of its id must
/// answer 404, and Alice's copy must be unchanged by anything Bob did.</para>
/// </summary>
[Collection(ApiHostCollection.Name)]
public sealed class AccountIsolationTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    [Fact]
    public async Task Each_account_sees_only_its_own_email()
    {
        var aliceEmail = ApiTestHost.NewEmail();
        var bobEmail = ApiTestHost.NewEmail();
        var alice = await Host.SignedInClientAsync(aliceEmail);
        var bob = await Host.SignedInClientAsync(bobEmail);

        (await alice.GetFromJsonAsync<JsonElement>("/api/me")).GetProperty("email").GetString().Should().Be(aliceEmail);
        (await bob.GetFromJsonAsync<JsonElement>("/api/me")).GetProperty("email").GetString().Should().Be(bobEmail);
    }

    [Fact]
    public async Task Each_account_has_its_own_stable_id()
    {
        // The client tags its offline copy with this id, so another account signing in never sees it.
        var (alice, bob) = await Host.TwoAccountsAsync();

        var aliceId = (await alice.GetFromJsonAsync<JsonElement>("/api/me")).GetProperty("id").GetString();
        var bobId = (await bob.GetFromJsonAsync<JsonElement>("/api/me")).GetProperty("id").GetString();

        aliceId.Should().NotBeNullOrWhiteSpace();
        bobId.Should().NotBeNullOrWhiteSpace().And.NotBe(aliceId);
        (await alice.GetFromJsonAsync<JsonElement>("/api/me")).GetProperty("id").GetString().Should().Be(aliceId);
    }

    [Fact]
    public async Task One_accounts_settings_are_invisible_to_another()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();

        await alice.PutAsJsonAsync("/api/settings", SettingsApiTests.ValidSettings);

        var bobs = await bob.GetFromJsonAsync<JsonElement>("/api/settings");
        bobs.GetProperty("currencySymbol").GetString().Should().Be("$");
        bobs.GetProperty("lookbackDays").GetInt32().Should().Be(180);
    }

    [Fact]
    public async Task One_account_saving_its_settings_leaves_anothers_unchanged()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        await alice.PutAsJsonAsync("/api/settings", SettingsApiTests.ValidSettings);

        await bob.PutAsJsonAsync("/api/settings", new
        {
            currencySymbol = "kr", displayUnits = "Metric", lookbackDays = 30, dealMarginPercent = 20,
        });

        var alices = await alice.GetFromJsonAsync<JsonElement>("/api/settings");
        alices.GetProperty("currencySymbol").GetString().Should().Be("€");
        alices.GetProperty("lookbackDays").GetInt32().Should().Be(90);
    }

    [Fact]
    public async Task One_accounts_My_Budget_address_is_invisible_to_another()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();

        await alice.PutAsJsonAsync("/api/settings", new
        {
            currencySymbol = "$", displayUnits = "Metric", lookbackDays = 180, dealMarginPercent = 10,
            myBudgetAddress = "https://budget.example.test", myBudgetCategory = "Groceries",
        });

        var bobs = await bob.GetFromJsonAsync<JsonElement>("/api/settings");
        bobs.GetProperty("myBudgetAddress").GetString().Should().BeEmpty();
        bobs.GetProperty("myBudgetCategory").GetString().Should().BeEmpty();
    }
}
