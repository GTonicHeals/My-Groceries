using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using MyGroceries.Features.Receipts.Domain;

namespace MyGroceries.Features.Receipts.Services;

/// <summary>
/// The v1 Receipt reader: a local Ollama vision model (<c>Ollama:Url</c>, <c>Ollama:Model</c>, <c>Ollama:ContextLength</c>), asked through
/// <c>/api/chat</c> for JSON that follows <see cref="Schema"/>, with the photo as base64. A thin typed HttpClient
/// (registered in Program.cs, no timeout of its own: the worker's read timeout cancels it). Tested at its HTTP
/// boundary (a stub handler standing in for Ollama); the model itself is checked by hand. Never logs what is on the receipt, only statuses and error types.
/// </summary>
public sealed partial class OllamaReceiptReader(HttpClient http, IOptions<OllamaOptions> options, TimeProvider clock, ILogger<OllamaReceiptReader> logger) : IReceiptReader
{
    private static readonly string Instructions = Embedded("ReceiptReadingInstructions.txt");

    /// <summary>The JSON schema Ollama's structured output must follow.</summary>
    private static readonly JsonElement Schema = JsonDocument.Parse(Embedded("ReceiptReadingSchema.json")).RootElement;

    /// <summary>An embedded text file next to this reader (shared with tools/receipt-eval, which reads the same files from the repo).</summary>
    private static string Embedded(string name)
    {
        using var stream = typeof(OllamaReceiptReader).Assembly.GetManifestResourceStream($"MyGroceries.Features.Receipts.Services.{name}")
            ?? throw new InvalidOperationException($"Embedded resource {name} is missing.");
        using var reader = new StreamReader(stream);
        // LF whatever the checkout's line endings, so the app sends the same bytes as tools/receipt-eval.
        return reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd();
    }

    private static readonly JsonSerializerOptions ContentJson = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public async Task<ReceiptReading> ReadAsync(ReceiptPhoto photo, CancellationToken ct)
    {
        var request = new ChatRequest(
            options.Value.Model,
            [
                new ChatMessage("system", Instructions, null),
                new ChatMessage("user", "Read this receipt.", [Convert.ToBase64String(photo.Bytes)]),
            ],
            Stream: false,
            Format: Schema,
            Options: new ChatOptions(Temperature: 0, NumCtx: options.Value.ContextLength, NumPredict: options.Value.AnswerLength));

        ChatResponse? response;
        try
        {
            using var res = await http.PostAsJsonAsync("api/chat", request, ct);
            if (!res.IsSuccessStatusCode)
            {
                // 404 usually means the model has not been pulled.
                logger.LogWarning("Ollama answered {Status} to a receipt read with model {Model}.", (int)res.StatusCode, options.Value.Model);
                return ReceiptReading.Failed(ReceiptReadFailure.ReaderUnavailable, $"Ollama answered {(int)res.StatusCode}");
            }
            response = await res.Content.ReadFromJsonAsync<ChatResponse>(ct);
        }
        catch (HttpRequestException ex)
        {
            return ReceiptReading.Failed(ReceiptReadFailure.ReaderUnavailable, $"Ollama could not be reached ({ex.HttpRequestError})");
        }
        catch (JsonException)
        {
            return ReceiptReading.Failed(ReceiptReadFailure.ReaderUnavailable, "Ollama's answer was not JSON");
        }

        // Ollama stops with "length" when the context is full or the answer cap is reached: what it wrote is cut short, so it is not worth parsing.
        if (response?.DoneReason == "length")
        {
            logger.LogWarning("Ollama cut a receipt read off at the context length ({ContextLength} tokens) or the answer length ({AnswerLength} tokens).",
                options.Value.ContextLength, options.Value.AnswerLength);
            return ReceiptReading.Failed(ReceiptReadFailure.ReaderUnavailable,
                $"Ollama's answer was cut off at its context or answer length; raise Ollama:ContextLength (now {options.Value.ContextLength}) or Ollama:AnswerLength (now {options.Value.AnswerLength})");
        }
        if (response?.Message?.Content is not { Length: > 0 } content)
            return ReceiptReading.Failed(ReceiptReadFailure.Unreadable, "the model answered nothing");
        ModelReceipt? read;
        try
        {
            read = JsonSerializer.Deserialize<ModelReceipt>(content, ContentJson);
        }
        catch (JsonException)
        {
            return ReceiptReading.Failed(ReceiptReadFailure.Unreadable, "the model's answer did not follow the schema");
        }

        var parsed = read is null ? null : ToParsed(read);
        return parsed is null
            ? ReceiptReading.Failed(ReceiptReadFailure.Unreadable, "no lines or total were read")
            : ReceiptReading.Read(parsed);
    }

    private ParsedReceipt? ToParsed(ModelReceipt read)
    {
        var lines = ReceiptPlausibility.Lines(
            (read.Lines ?? [])
                .Where(l => !string.IsNullOrWhiteSpace(l.Text))
                .Select(l => new ReceiptLine(
                    l.Text!.Trim(), ReceiptPlausibility.Quantity(l.Quantity), l.Price, ReceiptPlausibility.Adjustment(ToAdjustment(l.Adjustment), l.Price)))
                .ToList(),
            read.Subtotal, read.Total);
        if (lines.Count == 0 && read.Total is null) return null;
        var taxes = ReceiptPlausibility.Taxes(
            (read.Taxes ?? [])
                .Where(t => !string.IsNullOrWhiteSpace(t.Name) && t.Amount is not null)
                .Select(t => new ReceiptTax(t.Name!.Trim(), t.Amount!.Value))
                .ToList(),
            read.Subtotal, read.Total);
        var date = ParsePrintedDate(read.Date, DateOnly.FromDateTime(clock.GetLocalNow().DateTime));
        return new ParsedReceipt(
            new ReceiptStoreHeader(Clean(read.Store?.Name), Clean(read.Store?.Address)), date, lines, read.Subtotal, taxes, read.Total, WholeCount(read.ItemCount));
    }

    [GeneratedRegex(@"^([0-9]{1,4})[/.-]([0-9]{1,2})[/.-]([0-9]{1,4})(?![0-9])")]
    private static partial Regex PrintedDate();

    /// <summary>
    /// The purchase date as the model copied it from the receipt: three numbers split by <c>/</c>, <c>-</c> or <c>.</c> (text after them, such as a time, is ignored).
    /// A four-digit year leads (Y/M/D) or trails (M/D/Y, else D/M/Y when M/D is not a real date on or before today); with a two-digit year the order is ambiguous, so of
    /// YY/MM/DD, DD/MM/YY and MM/DD/YY the latest real date not after today wins. A date in the future, or none that reads, is null.
    /// </summary>
    private static DateOnly? ParsePrintedDate(string? printed, DateOnly today)
    {
        if (printed is null || PrintedDate().Match(printed.Trim()) is not { Success: true } m) return null;
        var (a, b, c) = (m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value);
        var (x, y, z) = (int.Parse(a), int.Parse(b), int.Parse(c));

        IEnumerable<DateOnly?> candidates =
            a.Length == 4 && c.Length <= 2 ? [Date(x, y, z)]
            : c.Length == 4 && a.Length <= 2 ? [Date(z, x, y), Date(z, y, x)]
            : a.Length <= 2 && c.Length <= 2 ? [Date(2000 + x, y, z), Date(2000 + z, y, x), Date(2000 + z, x, y)]
            : [];

        return a.Length == 4 || c.Length == 4
            ? candidates.FirstOrDefault(d => d is not null && d <= today)
            : candidates.Where(d => d is not null && d <= today).Max();
    }

    private static DateOnly? Date(int year, int month, int day) =>
        year is >= 1 and <= 9999 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month)
            ? new DateOnly(year, month, day)
            : null;

    /// <summary>The printed item count when it is a whole, non-negative, int-sized number; anything else is ignored, not fatal.</summary>
    private static int? WholeCount(decimal? count) =>
        count is { } c && c >= 0 && c <= int.MaxValue && c == decimal.Truncate(c) ? (int)c : null;

    private static ReceiptAdjustment? ToAdjustment(ModelAdjustment? a) =>
        a?.Amount is { } amount
            ? new ReceiptAdjustment(
                string.Equals(a.Kind, "memberPrice", StringComparison.OrdinalIgnoreCase) ? ReceiptAdjustmentKind.MemberPrice : ReceiptAdjustmentKind.Discount,
                Clean(a.Text),
                amount)
            : null;

    private static string? Clean(string? text) => ReceiptPlausibility.Text(text);

    private sealed record ChatRequest(
        string Model, IReadOnlyList<ChatMessage> Messages, bool Stream, JsonElement Format, ChatOptions Options);

    private sealed record ChatMessage(
        string Role, string Content, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Images);

    private sealed record ChatOptions(
        double Temperature,
        [property: JsonPropertyName("num_ctx")] int NumCtx,
        [property: JsonPropertyName("num_predict")] int NumPredict);

    private sealed record ChatResponse(
        ChatResponseMessage? Message, [property: JsonPropertyName("done_reason")] string? DoneReason);

    private sealed record ChatResponseMessage(string? Content);

    private sealed record ModelReceipt(
        ModelStore? Store, string? Date, List<ModelLine>? Lines, decimal? Subtotal, List<ModelTax>? Taxes, decimal? Total, decimal? ItemCount);

    private sealed record ModelStore(string? Name, string? Address);

    private sealed record ModelLine(string? Text, decimal? Quantity, decimal? Price, ModelAdjustment? Adjustment);

    private sealed record ModelAdjustment(string? Kind, string? Text, decimal? Amount);

    private sealed record ModelTax(string? Name, decimal? Amount);
}
