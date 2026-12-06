using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MyGroceries.Features.Receipts.Domain;
using MyGroceries.Features.Receipts.Services;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>
/// A receipt photo is uploaded, stored and queued; the background worker reads it through the Receipt reader (a
/// fake here) and the receipt becomes Read, with what was read, or Failed, with a message for the user.
/// </summary>
[Collection(ApiHostCollection.Name)]
public sealed class ReceiptApiTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    /// <summary>A Maxi receipt: milk at the member price, bananas by weight, GST and QST.</summary>
    public static ParsedReceipt MaxiReceipt() => new(
        new ReceiptStoreHeader("MAXI #8712", "1500 AV LAURIER E, MONTREAL"),
        new DateOnly(2026, 12, 5),
        [
            new ReceiptLine("NATRL 2% 2L", 1m, 5.49m, new ReceiptAdjustment(ReceiptAdjustmentKind.MemberPrice, "PRIX MEMBRE", -0.50m)),
            new ReceiptLine("BANANES", 1.234m, 2.15m, null),
        ],
        7.14m,
        [new ReceiptTax("TPS", 0.36m), new ReceiptTax("TVQ", 0.71m)],
        8.21m);

    public static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client, byte[] photo, int? proposedStoreId = null, string fileName = "IMG_20261205_1832.jpg")
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(photo);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "photo", fileName);
        if (proposedStoreId is { } storeId)
            form.Add(new StringContent(storeId.ToString()), "proposedStoreId");
        return await client.PostAsync("/api/receipts", form);
    }

    /// <summary>Uploads a photo (expecting it accepted) and returns the new receipt.</summary>
    public static async Task<JsonElement> UploadedAsync(HttpClient client, byte[] photo, int? proposedStoreId = null)
    {
        var res = await UploadAsync(client, photo, proposedStoreId);
        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>The receipt once the worker is done with it (no longer Queued).</summary>
    public static async Task<JsonElement> ReadOutcomeAsync(HttpClient client, int id)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (true)
        {
            var receipt = await client.GetFromJsonAsync<JsonElement>($"/api/receipts/{id}");
            if (receipt.GetProperty("status").GetString() != "Queued") return receipt;
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Receipt {id} was still Queued.");
            await Task.Delay(20);
        }
    }

    private static int Id(JsonElement e) => e.GetProperty("id").GetInt32();
    private static string? Status(JsonElement e) => e.GetProperty("status").GetString();

    [Fact]
    public async Task Receipt_reading_is_reported_available_when_a_reader_is_configured()
    {
        var client = await Host.SignedInClientAsync();

        var availability = await client.GetFromJsonAsync<JsonElement>("/api/receipts/availability");

        availability.GetProperty("available").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task An_uploaded_photo_is_queued_then_read_in_the_background()
    {
        var client = await Host.SignedInClientAsync();
        var photo = ReceiptPhotos.Jpeg();
        Host.Receipts.Reads(photo, MaxiReceipt());

        var uploaded = await UploadedAsync(client, photo);

        Status(uploaded).Should().Be("Queued");
        var read = await ReadOutcomeAsync(client, Id(uploaded));
        Status(read).Should().Be("Read");
        read.GetProperty("problem").ValueKind.Should().Be(JsonValueKind.Null);
        var parsed = read.GetProperty("parsed");
        parsed.GetProperty("store").GetProperty("name").GetString().Should().Be("MAXI #8712");
        parsed.GetProperty("store").GetProperty("address").GetString().Should().Be("1500 AV LAURIER E, MONTREAL");
        parsed.GetProperty("date").GetString().Should().Be("2026-12-05");
        var milk = parsed.GetProperty("lines")[0];
        milk.GetProperty("text").GetString().Should().Be("NATRL 2% 2L");
        milk.GetProperty("quantity").GetDecimal().Should().Be(1m);
        milk.GetProperty("price").GetDecimal().Should().Be(5.49m);
        milk.GetProperty("adjustment").GetProperty("kind").GetString().Should().Be("MemberPrice");
        milk.GetProperty("adjustment").GetProperty("amount").GetDecimal().Should().Be(-0.50m);
        var bananas = parsed.GetProperty("lines")[1];
        bananas.GetProperty("quantity").GetDecimal().Should().Be(1.234m);
        bananas.GetProperty("adjustment").ValueKind.Should().Be(JsonValueKind.Null);
        parsed.GetProperty("subtotal").GetDecimal().Should().Be(7.14m);
        parsed.GetProperty("taxes").EnumerateArray().Select(t => (t.GetProperty("name").GetString(), t.GetProperty("amount").GetDecimal()))
            .Should().Equal(("TPS", 0.36m), ("TVQ", 0.71m));
        parsed.GetProperty("total").GetDecimal().Should().Be(8.21m);
    }

    [Fact]
    public async Task The_list_shows_the_accounts_receipts_newest_first_with_their_status()
    {
        var client = await Host.SignedInClientAsync();
        var readable = ReceiptPhotos.Jpeg();
        Host.Receipts.Reads(readable, MaxiReceipt());
        var first = Id(await UploadedAsync(client, readable));
        var second = Id(await UploadedAsync(client, ReceiptPhotos.Png()));
        await ReadOutcomeAsync(client, first);
        await ReadOutcomeAsync(client, second);

        var list = await client.GetFromJsonAsync<JsonElement>("/api/receipts");

        list.EnumerateArray().Select(r => (Id(r), Status(r))).Should().Equal((second, "Failed"), (first, "Read"));
    }

    [Fact]
    public async Task A_photo_the_reader_cannot_read_fails_with_a_message_to_retake_it()
    {
        var client = await Host.SignedInClientAsync();
        var photo = ReceiptPhotos.Jpeg();
        Host.Receipts.Fails(photo);

        var receipt = await ReadOutcomeAsync(client, Id(await UploadedAsync(client, photo)));

        Status(receipt).Should().Be("Failed");
        receipt.GetProperty("problem").GetString().Should().Contain("couldn't read this receipt").And.Contain("Retake the photo");
        receipt.GetProperty("parsed").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task When_the_reader_cannot_be_reached_the_receipt_fails_with_a_message_to_try_later()
    {
        var client = await Host.SignedInClientAsync();
        var photo = ReceiptPhotos.Jpeg();
        Host.Receipts.Fails(photo, ReceiptReadFailure.ReaderUnavailable);

        var receipt = await ReadOutcomeAsync(client, Id(await UploadedAsync(client, photo)));

        Status(receipt).Should().Be("Failed");
        receipt.GetProperty("problem").GetString().Should().Contain("try again later");
    }

    [Fact]
    public async Task A_read_that_takes_too_long_is_abandoned_and_fails()
    {
        using var host = new ApiTestHost(new Dictionary<string, string?> { ["Receipts:ReadTimeout"] = "00:00:00.300" });
        var client = await host.SignedInClientAsync();
        var photo = ReceiptPhotos.Jpeg();
        host.Receipts.Hangs(photo);

        var receipt = await ReadOutcomeAsync(client, Id(await UploadedAsync(client, photo)));

        Status(receipt).Should().Be("Failed");
        receipt.GetProperty("problem").GetString().Should().Contain("took too long");
    }

    [Fact]
    public async Task Try_again_reads_a_failed_receipt_again()
    {
        var client = await Host.SignedInClientAsync();
        var photo = ReceiptPhotos.Jpeg();
        Host.Receipts.Fails(photo);
        Host.Receipts.Reads(photo, MaxiReceipt());
        var id = Id(await UploadedAsync(client, photo));
        Status(await ReadOutcomeAsync(client, id)).Should().Be("Failed");

        var res = await client.PostAsync($"/api/receipts/{id}/try-again", null);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var queued = await res.Content.ReadFromJsonAsync<JsonElement>();
        Status(queued).Should().Be("Queued");
        queued.GetProperty("problem").ValueKind.Should().Be(JsonValueKind.Null);
        var read = await ReadOutcomeAsync(client, id);
        Status(read).Should().Be("Read");
        read.GetProperty("parsed").GetProperty("total").GetDecimal().Should().Be(8.21m);
        Host.Receipts.TimesAsked(photo).Should().Be(2);
    }

    [Fact]
    public async Task Only_a_failed_receipt_can_be_tried_again()
    {
        var client = await Host.SignedInClientAsync();
        var photo = ReceiptPhotos.Jpeg();
        Host.Receipts.Reads(photo, MaxiReceipt());
        var id = Id(await UploadedAsync(client, photo));
        await ReadOutcomeAsync(client, id);

        var res = await client.PostAsync($"/api/receipts/{id}/try-again", null);

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        Host.Receipts.TimesAsked(photo).Should().Be(1);
    }

    [Theory]
    [InlineData("jpeg")]
    [InlineData("png")]
    [InlineData("webp")]
    public async Task JPEG_PNG_and_WebP_photos_are_accepted_and_served_back_to_their_owner(string format)
    {
        var client = await Host.SignedInClientAsync();
        var (photo, type) = format switch
        {
            "jpeg" => (ReceiptPhotos.Jpeg(), "image/jpeg"),
            "png" => (ReceiptPhotos.Png(), "image/png"),
            _ => (ReceiptPhotos.WebP(), "image/webp"),
        };
        var id = Id(await UploadedAsync(client, photo));

        var res = await client.GetAsync($"/api/receipts/{id}/photo");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        res.Content.Headers.ContentType!.MediaType.Should().Be(type);
        (await res.Content.ReadAsByteArrayAsync()).Should().Equal(photo);
    }

    [Fact]
    public async Task A_file_that_is_not_a_JPEG_PNG_or_WebP_is_refused_whatever_it_is_called()
    {
        var client = await Host.SignedInClientAsync();

        var res = await UploadAsync(client, ReceiptPhotos.Gif(), fileName: "receipt.jpg");

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Problem(res)).Should().Contain("JPEG, PNG or WebP");
        (await client.GetFromJsonAsync<JsonElement>("/api/receipts")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task A_photo_over_15_MB_is_refused()
    {
        var client = await Host.SignedInClientAsync();

        var res = await UploadAsync(client, ReceiptPhotos.Jpeg(15 * 1024 * 1024 + 1));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Problem(res)).Should().Contain("15 MB");
        (await client.GetFromJsonAsync<JsonElement>("/api/receipts")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task A_photo_of_exactly_15_MB_is_accepted()
    {
        var client = await Host.SignedInClientAsync();

        (await UploadAsync(client, ReceiptPhotos.Jpeg(15 * 1024 * 1024))).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task An_upload_without_a_photo_is_refused()
    {
        var client = await Host.SignedInClientAsync();
        using var form = new MultipartFormDataContent { { new StringContent("3"), "proposedStoreId" } };

        var res = await client.PostAsync("/api/receipts", form);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Problem(res)).Should().Contain("photo");
    }

    [Fact]
    public async Task The_Store_proposed_from_GPS_is_kept_with_the_receipt()
    {
        var client = await Host.SignedInClientAsync();
        var store = Id(await SightingApiTests.AddStoreAsync(client, "Maxi Laurier"));

        var receipt = await UploadedAsync(client, ReceiptPhotos.Jpeg(), store);

        receipt.GetProperty("proposedStoreId").GetInt32().Should().Be(store);
        (await client.GetFromJsonAsync<JsonElement>($"/api/receipts/{Id(receipt)}")).GetProperty("proposedStoreId").GetInt32().Should().Be(store);
    }

    [Fact]
    public async Task An_unknown_proposed_Store_is_refused()
    {
        var client = await Host.SignedInClientAsync();

        var res = await UploadAsync(client, ReceiptPhotos.Jpeg(), proposedStoreId: 987654);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Deleting_a_receipt_removes_it_and_its_photo()
    {
        var client = await Host.SignedInClientAsync();
        var photo = ReceiptPhotos.Jpeg();
        Host.Receipts.Fails(photo);
        var id = Id(await UploadedAsync(client, photo));
        await ReadOutcomeAsync(client, id);

        (await client.DeleteAsync($"/api/receipts/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await client.GetAsync($"/api/receipts/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync($"/api/receipts/{id}/photo")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetFromJsonAsync<JsonElement>("/api/receipts")).GetArrayLength().Should().Be(0);
        (await client.DeleteAsync($"/api/receipts/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Receipts_still_queued_when_the_server_stopped_are_read_when_it_starts_again()
    {
        using var first = new ApiTestHost();
        var email = ApiTestHost.NewEmail();
        var client = await first.SignedInClientAsync(email);
        var photo = ReceiptPhotos.Jpeg();
        first.Receipts.Hangs(photo); // this server never finishes reading it
        var id = Id(await UploadedAsync(client, photo));

        using var restarted = first.Restart();
        restarted.Receipts.Reads(photo, MaxiReceipt());
        var again = restarted.CreateClient();
        (await AccountForms.SignInAsync(again, email)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        var receipt = await ReadOutcomeAsync(again, id);

        Status(receipt).Should().Be("Read");
    }

    internal static async Task<string?> Problem(HttpResponseMessage res) =>
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
}
