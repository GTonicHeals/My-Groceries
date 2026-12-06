using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;
using static MyGroceries.Tests.Api.ReceiptApiTests;

namespace MyGroceries.Tests.Api;

/// <summary>
/// Receipt reading can be turned off (no Ollama URL), and each account may upload a limited number of receipts per
/// server (UTC) day. Each test runs its own server, with its own settings and clock.
/// </summary>
public sealed class ReceiptLimitApiTests
{
    private static ApiTestHost HostWithLimit(int limit) =>
        new(new Dictionary<string, string?> { ["Receipts:DailyLimit"] = limit.ToString() });

    /// <summary>Puts the clock on today's date (UTC) at the given time.</summary>
    private static void SetTimeOfDay(ApiTestHost host, int hour, int minute) =>
        host.Clock.Now = new DateTimeOffset(host.Clock.Now.UtcDateTime.Date, TimeSpan.Zero).AddHours(hour).AddMinutes(minute);

    [Fact]
    public async Task With_no_Ollama_URL_receipt_reading_is_unavailable_and_uploads_are_refused()
    {
        using var host = new ApiTestHost(new Dictionary<string, string?> { ["Ollama:Url"] = "" });
        var client = await host.SignedInClientAsync();

        var availability = await client.GetFromJsonAsync<JsonElement>("/api/receipts/availability");
        var upload = await UploadAsync(client, ReceiptPhotos.Jpeg());

        availability.GetProperty("available").GetBoolean().Should().BeFalse();
        upload.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Problem(upload)).Should().Contain("turned off");
        (await client.GetFromJsonAsync<JsonElement>("/api/receipts")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task With_no_Ollama_URL_the_rest_of_the_app_works()
    {
        using var host = new ApiTestHost(new Dictionary<string, string?> { ["Ollama:Url"] = "" });
        var client = await host.SignedInClientAsync();

        (await SightingApiTests.AddStoreAsync(client, "Maxi Laurier")).GetProperty("name").GetString().Should().Be("Maxi Laurier");
        (await client.GetAsync("/api/products")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_limit_is_20_receipts_a_day_by_default()
    {
        using var host = new ApiTestHost();
        var client = await host.SignedInClientAsync();
        SetTimeOfDay(host, 12, 0);
        for (var i = 0; i < 20; i++)
            (await UploadAsync(client, ReceiptPhotos.Jpeg())).StatusCode.Should().Be(HttpStatusCode.Created);

        var res = await UploadAsync(client, ReceiptPhotos.Jpeg());

        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await Problem(res)).Should().Contain("20 receipts").And.Contain("tomorrow");
    }

    [Fact]
    public async Task Over_the_limit_uploads_are_refused_until_the_next_UTC_day()
    {
        using var host = HostWithLimit(2);
        var client = await host.SignedInClientAsync();
        SetTimeOfDay(host, 23, 58);
        await UploadedAsync(client, ReceiptPhotos.Jpeg());
        await UploadedAsync(client, ReceiptPhotos.Jpeg());

        var refused = await UploadAsync(client, ReceiptPhotos.Jpeg());
        host.Clock.Advance(TimeSpan.FromMinutes(1)); // 23:59, still the same day
        var stillRefused = await UploadAsync(client, ReceiptPhotos.Jpeg());
        host.Clock.Advance(TimeSpan.FromMinutes(1)); // 00:00, the next day
        var nextDay = await UploadAsync(client, ReceiptPhotos.Jpeg());

        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        stillRefused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        nextDay.StatusCode.Should().Be(HttpStatusCode.Created);
        (await client.GetFromJsonAsync<JsonElement>("/api/receipts")).GetArrayLength().Should().Be(3);
    }

    [Fact]
    public async Task Refused_uploads_do_not_count_against_the_limit()
    {
        using var host = HostWithLimit(1);
        var client = await host.SignedInClientAsync();
        (await UploadAsync(client, ReceiptPhotos.Gif())).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await UploadAsync(client, ReceiptPhotos.Jpeg())).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Deleting_a_receipt_does_not_give_an_upload_back()
    {
        using var host = HostWithLimit(1);
        var client = await host.SignedInClientAsync();
        var id = (await UploadedAsync(client, ReceiptPhotos.Jpeg())).GetProperty("id").GetInt32();
        await ReadOutcomeAsync(client, id);
        (await client.DeleteAsync($"/api/receipts/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await UploadAsync(client, ReceiptPhotos.Jpeg())).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Try_again_does_not_count_against_the_limit()
    {
        using var host = HostWithLimit(1);
        var client = await host.SignedInClientAsync();
        var photo = ReceiptPhotos.Jpeg();
        host.Receipts.Fails(photo);
        var id = (await UploadedAsync(client, photo)).GetProperty("id").GetInt32();
        await ReadOutcomeAsync(client, id);

        (await client.PostAsync($"/api/receipts/{id}/try-again", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        await ReadOutcomeAsync(client, id);
        (await client.PostAsync($"/api/receipts/{id}/try-again", null)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Each_account_has_its_own_limit()
    {
        using var host = HostWithLimit(1);
        var (alice, bob) = await host.TwoAccountsAsync();
        await UploadedAsync(alice, ReceiptPhotos.Jpeg());

        (await UploadAsync(bob, ReceiptPhotos.Jpeg())).StatusCode.Should().Be(HttpStatusCode.Created);
        (await UploadAsync(alice, ReceiptPhotos.Jpeg())).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }
}
