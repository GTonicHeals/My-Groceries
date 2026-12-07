using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MyGroceries.Features.Receipts.Domain;
using MyGroceries.Features.Receipts.Services;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Receipts;

/// <summary>
/// The Ollama receipt reader at its HTTP boundary: the real reader over a stub message handler that records the
/// request and returns a scripted Ollama /api/chat response. These cover the contract with Ollama, not the prompt.
/// </summary>
public sealed partial class OllamaReceiptReaderTests
{
    private const string FullReceiptJson = """
        {
          "store": { "name": "Corner Market", "address": "1 Main St" },
          "date": "2026-11-30",
          "lines": [
            { "text": "NATRL 2% 2L", "quantity": 1, "price": 4.50, "adjustment": null },
            { "text": "BANANAS", "quantity": 1.234, "price": 1.80,
              "adjustment": { "kind": "memberPrice", "text": "MEMBER PRICE", "amount": -0.30 } }
          ],
          "subtotal": 6.00,
          "taxes": [ { "name": "GST", "amount": 0.30 } ],
          "total": 6.30
        }
        """;

    private static readonly FixedTimeProvider Today = new(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));

    private static string Answer(string content, string? doneReason = "stop") =>
        JsonSerializer.Serialize(new { message = new { role = "assistant", content }, done = true, done_reason = doneReason });

    private static async Task<(ReceiptReading Reading, JsonElement Request)> ReadAsync(
        string ollamaResponse, OllamaOptions? options = null, HttpStatusCode status = HttpStatusCode.OK, TimeProvider? clock = null)
    {
        var handler = new StubOllama(ollamaResponse, status);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://ollama.test:11434") };
        var reader = new OllamaReceiptReader(
            http, Options.Create(options ?? new OllamaOptions()), clock ?? Today, NullLogger<OllamaReceiptReader>.Instance);

        var reading = await reader.ReadAsync(new ReceiptPhoto([1, 2, 3], ReceiptPhotoType.Jpeg), CancellationToken.None);

        return (reading, handler.Request!.Value);
    }

    [Fact]
    public async Task Every_chat_request_carries_the_context_length_16384_by_default()
    {
        var (_, request) = await ReadAsync(Answer(FullReceiptJson));

        request.GetProperty("options").GetProperty("num_ctx").GetInt32().Should().Be(16384);
    }

    [Fact]
    public async Task The_context_length_setting_is_what_is_sent()
    {
        var (_, request) = await ReadAsync(Answer(FullReceiptJson), new OllamaOptions { ContextLength = 8192 });

        request.GetProperty("options").GetProperty("num_ctx").GetInt32().Should().Be(8192);
    }

    [Fact]
    public async Task Every_chat_request_caps_the_answer_at_4096_tokens_by_default()
    {
        var (_, request) = await ReadAsync(Answer(FullReceiptJson));

        request.GetProperty("options").GetProperty("num_predict").GetInt32().Should().Be(4096);
    }

    [Fact]
    public async Task The_answer_length_setting_is_what_is_sent()
    {
        var (_, request) = await ReadAsync(Answer(FullReceiptJson), new OllamaOptions { AnswerLength = 2048 });

        request.GetProperty("options").GetProperty("num_predict").GetInt32().Should().Be(2048);
    }

    [Fact]
    public async Task The_request_asks_for_structured_output_and_sends_the_photo()
    {
        var (_, request) = await ReadAsync(Answer(FullReceiptJson));

        request.GetProperty("format").GetProperty("properties").TryGetProperty("lines", out _).Should().BeTrue();
        request.GetProperty("stream").GetBoolean().Should().BeFalse();
        request.GetProperty("messages")[1].GetProperty("images")[0].GetString().Should().Be(Convert.ToBase64String([1, 2, 3]));
    }

    [Fact]
    public async Task A_normal_answer_is_read_into_the_parsed_receipt()
    {
        var (reading, _) = await ReadAsync(Answer(FullReceiptJson));

        reading.Failure.Should().BeNull();
        var receipt = reading.Receipt!;
        receipt.Store.Should().Be(new ReceiptStoreHeader("Corner Market", "1 Main St"));
        receipt.Date.Should().Be(new DateOnly(2026, 11, 30));
        receipt.Lines.Should().Equal(
            new ReceiptLine("NATRL 2% 2L", 1m, 4.50m, null),
            new ReceiptLine("BANANAS", 1.234m, 1.80m, new ReceiptAdjustment(ReceiptAdjustmentKind.MemberPrice, "MEMBER PRICE", -0.30m)));
        receipt.Subtotal.Should().Be(6.00m);
        receipt.Taxes.Should().Equal(new ReceiptTax("GST", 0.30m));
        receipt.Total.Should().Be(6.30m);
    }

    // Today is 2026-12-06 (see Today).
    [Theory]
    [InlineData("26/11/10", "2026-11-10")]
    [InlineData("26/11/07", "2026-11-07")]
    [InlineData("26/11/17", "2026-11-17")]
    [InlineData("11/7/2026", "2026-11-07")]
    [InlineData("11/17/2026", "2026-11-17")]
    [InlineData("2026/11/11", "2026-11-11")]
    [InlineData("2026-11-11", "2026-11-11")]
    [InlineData("2026.11.11", "2026-11-11")]
    [InlineData("2026-11-11 14:32", "2026-11-11")]
    [InlineData("12/11/2026", "2026-11-12")]
    [InlineData("2026-12-07", null)]
    [InlineData("２０２６-11-11", null)]
    [InlineData("garbage", null)]
    [InlineData("99/99/99", null)]
    [InlineData(null, null)]
    public async Task The_printed_date_is_read_as_a_date_on_or_before_today(string? printed, string? expected)
    {
        var date = printed is null ? "null" : JsonSerializer.Serialize(printed);

        var (reading, _) = await ReadAsync(Answer(FullReceiptJson.Replace("\"2026-11-30\"", date)));

        reading.Failure.Should().BeNull();
        reading.Receipt!.Date.Should().Be(expected is null ? null : DateOnly.Parse(expected));
    }

    [Fact]
    public async Task The_request_schema_asks_for_the_printed_item_count()
    {
        var (_, request) = await ReadAsync(Answer(FullReceiptJson));

        var format = request.GetProperty("format");
        format.GetProperty("properties").TryGetProperty("itemCount", out var itemCount).Should().BeTrue();
        itemCount.GetProperty("description").GetString().Should().Contain("number of articles printed");
        format.GetProperty("required").EnumerateArray().Select(e => e.GetString()).Should().Contain("itemCount");
    }

    [Fact]
    public async Task An_answer_with_an_item_count_maps_to_the_parsed_receipt()
    {
        var (reading, _) = await ReadAsync(Answer(FullReceiptJson.Replace("\"total\": 6.30", "\"total\": 6.30, \"itemCount\": 2")));

        reading.Receipt!.ItemCount.Should().Be(2);
    }

    [Theory]
    [InlineData("10.5")]
    [InlineData("-3")]
    [InlineData("99999999999")]
    public async Task An_item_count_that_is_not_a_whole_usable_number_is_left_null_and_the_rest_is_read(string itemCount)
    {
        var (reading, _) = await ReadAsync(Answer(FullReceiptJson.Replace("\"total\": 6.30", $"\"total\": 6.30, \"itemCount\": {itemCount}")));

        reading.Failure.Should().BeNull();
        reading.Receipt!.ItemCount.Should().BeNull();
        reading.Receipt.Total.Should().Be(6.30m);
        reading.Receipt.Lines.Should().HaveCount(2);
    }

    [Fact]
    public async Task An_answer_without_an_item_count_leaves_it_null()
    {
        var (reading, _) = await ReadAsync(Answer(FullReceiptJson));

        reading.Receipt!.ItemCount.Should().BeNull();
    }

    [Fact]
    public async Task An_answer_cut_off_by_the_context_length_is_reader_unavailable_and_names_the_setting()
    {
        // The half-written JSON holds receipt text that must never reach the failure reason.
        var (reading, _) = await ReadAsync(Answer("""{ "store": { "name": "Corner Market", "addr""", "length"));

        reading.Receipt.Should().BeNull();
        reading.Failure.Should().Be(ReceiptReadFailure.ReaderUnavailable);
        reading.Reason.Should().Contain("cut off").And.Contain("Ollama:ContextLength").And.Contain("Ollama:AnswerLength")
            .And.Contain("16384").And.Contain("4096").And.NotContain("Corner Market");
    }

    [Fact]
    public async Task A_cut_off_answer_fails_even_when_the_partial_text_would_parse()
    {
        var (reading, _) = await ReadAsync(Answer(FullReceiptJson, "length"));

        reading.Failure.Should().Be(ReceiptReadFailure.ReaderUnavailable);
    }

    [Fact]
    public async Task An_answer_that_is_not_JSON_is_reader_unavailable()
    {
        var (reading, _) = await ReadAsync("<html>not ollama</html>");

        reading.Failure.Should().Be(ReceiptReadFailure.ReaderUnavailable);
        reading.Reason.Should().Be("Ollama's answer was not JSON");
    }

    [Fact]
    public async Task An_answer_that_does_not_follow_the_schema_is_unreadable()
    {
        var (reading, _) = await ReadAsync(Answer("this is not a receipt"));

        reading.Failure.Should().Be(ReceiptReadFailure.Unreadable);
        reading.Reason.Should().Be("the model's answer did not follow the schema");
    }

    [Fact]
    public async Task An_empty_answer_is_unreadable()
    {
        var (reading, _) = await ReadAsync(Answer(""));

        reading.Failure.Should().Be(ReceiptReadFailure.Unreadable);
        reading.Reason.Should().Be("the model answered nothing");
    }

    [Fact]
    public async Task An_answer_with_no_lines_or_total_is_unreadable()
    {
        var (reading, _) = await ReadAsync(Answer("""{ "lines": [], "total": null }"""));

        reading.Failure.Should().Be(ReceiptReadFailure.Unreadable);
        reading.Reason.Should().Be("no lines or total were read");
    }

    [Fact]
    public async Task An_Ollama_error_status_is_reader_unavailable()
    {
        var (reading, _) = await ReadAsync("""{ "error": "model not found" }""", status: HttpStatusCode.NotFound);

        reading.Failure.Should().Be(ReceiptReadFailure.ReaderUnavailable);
        reading.Reason.Should().Be("Ollama answered 404");
    }

    /// <summary>Stands in for Ollama: records the chat request's JSON and answers with the scripted response.</summary>
    private sealed class StubOllama(string response, HttpStatusCode status) : HttpMessageHandler
    {
        public JsonElement? Request { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            request.RequestUri!.AbsolutePath.Should().Be("/api/chat");
            Request = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)).RootElement.Clone();
            return new HttpResponseMessage(status) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
        }
    }
}
