using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using MyGroceries.Features.Receipts.Domain;

namespace MyGroceries.Features.Receipts.Services;

/// <summary>
/// The v1 Receipt reader: a local Ollama vision model (<c>Ollama:Url</c>, <c>Ollama:Model</c>, <c>Ollama:ContextLength</c>), asked through
/// <c>/api/chat</c> for JSON that follows <see cref="Schema"/>, with the photo as base64. A thin typed HttpClient
/// (registered in Program.cs, no timeout of its own: the worker's read timeout cancels it). Tested at its HTTP
/// boundary (a stub handler standing in for Ollama); the model itself is checked by hand. Never logs what is on the receipt, only statuses and error types.
/// </summary>
public sealed class OllamaReceiptReader(HttpClient http, IOptions<OllamaOptions> options, ILogger<OllamaReceiptReader> logger) : IReceiptReader
{
    private const string Instructions = """
        You read grocery store receipts. Copy what is printed; do not guess or invent anything.
        - store: the store's name and street address from the header (null when not printed).
        - date: the purchase date as YYYY-MM-DD (null when not printed).
        - lines: every purchased item line, top to bottom, with its text exactly as printed, the quantity bought
          (a weight such as 1.234 for items sold by weight, otherwise the count, 1 when not printed) and the price
          charged for the line.
        - adjustment: a discount, coupon or member-price line printed right under an item belongs to that item:
          kind "discount" or "memberPrice", its text, and its amount (negative for money off). Never list it as a line.
        - subtotal, taxes (each tax line's name and amount) and total, as printed.
        - itemCount: the number of articles printed on the receipt, such as "Nombre d'articles 10" or "Items 10" (null when not printed).
        Numbers are plain decimals with a dot, without currency symbols.
        """;

    /// <summary>The JSON schema Ollama's structured output must follow.</summary>
    private static readonly JsonElement Schema = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "store": {
              "type": "object",
              "properties": { "name": { "type": ["string", "null"] }, "address": { "type": ["string", "null"] } },
              "required": ["name", "address"]
            },
            "date": { "type": ["string", "null"] },
            "lines": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "text": { "type": "string" },
                  "quantity": { "type": ["number", "null"] },
                  "price": { "type": ["number", "null"] },
                  "adjustment": {
                    "type": ["object", "null"],
                    "properties": {
                      "kind": { "type": "string", "enum": ["discount", "memberPrice"] },
                      "text": { "type": ["string", "null"] },
                      "amount": { "type": "number" }
                    },
                    "required": ["kind", "text", "amount"]
                  }
                },
                "required": ["text", "quantity", "price", "adjustment"]
              }
            },
            "subtotal": { "type": ["number", "null"] },
            "taxes": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": { "name": { "type": "string" }, "amount": { "type": "number" } },
                "required": ["name", "amount"]
              }
            },
            "total": { "type": ["number", "null"] },
            "itemCount": {
              "type": ["integer", "null"],
              "description": "the number of articles printed on the receipt, such as 'Nombre d'articles 10', or null"
            }
          },
          "required": ["store", "date", "lines", "subtotal", "taxes", "total", "itemCount"]
        }
        """).RootElement;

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
            Options: new ChatOptions(Temperature: 0, NumCtx: options.Value.ContextLength));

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

        // Ollama stops with "length" when the context is full: what it wrote is cut short, so it is not worth parsing.
        if (response?.DoneReason == "length")
        {
            logger.LogWarning("Ollama cut a receipt read off at the context length ({ContextLength} tokens).", options.Value.ContextLength);
            return ReceiptReading.Failed(ReceiptReadFailure.ReaderUnavailable,
                $"Ollama's answer was cut off at its context length; raise Ollama:ContextLength (now {options.Value.ContextLength})");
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

    private static ParsedReceipt? ToParsed(ModelReceipt read)
    {
        var lines = (read.Lines ?? [])
            .Where(l => !string.IsNullOrWhiteSpace(l.Text))
            .Select(l => new ReceiptLine(l.Text!.Trim(), l.Quantity, l.Price, ToAdjustment(l.Adjustment)))
            .ToList();
        if (lines.Count == 0 && read.Total is null) return null;
        var taxes = (read.Taxes ?? [])
            .Where(t => !string.IsNullOrWhiteSpace(t.Name) && t.Amount is not null)
            .Select(t => new ReceiptTax(t.Name!.Trim(), t.Amount!.Value))
            .ToList();
        DateOnly? date = DateOnly.TryParseExact(read.Date?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : null;
        return new ParsedReceipt(
            new ReceiptStoreHeader(Clean(read.Store?.Name), Clean(read.Store?.Address)), date, lines, read.Subtotal, taxes, read.Total, read.ItemCount);
    }

    private static ReceiptAdjustment? ToAdjustment(ModelAdjustment? a) =>
        a?.Amount is { } amount
            ? new ReceiptAdjustment(
                string.Equals(a.Kind, "memberPrice", StringComparison.OrdinalIgnoreCase) ? ReceiptAdjustmentKind.MemberPrice : ReceiptAdjustmentKind.Discount,
                Clean(a.Text),
                amount)
            : null;

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private sealed record ChatRequest(
        string Model, IReadOnlyList<ChatMessage> Messages, bool Stream, JsonElement Format, ChatOptions Options);

    private sealed record ChatMessage(
        string Role, string Content, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Images);

    private sealed record ChatOptions(
        double Temperature, [property: JsonPropertyName("num_ctx")] int NumCtx);

    private sealed record ChatResponse(
        ChatResponseMessage? Message, [property: JsonPropertyName("done_reason")] string? DoneReason);

    private sealed record ChatResponseMessage(string? Content);

    private sealed record ModelReceipt(
        ModelStore? Store, string? Date, List<ModelLine>? Lines, decimal? Subtotal, List<ModelTax>? Taxes, decimal? Total, int? ItemCount);

    private sealed record ModelStore(string? Name, string? Address);

    private sealed record ModelLine(string? Text, decimal? Quantity, decimal? Price, ModelAdjustment? Adjustment);

    private sealed record ModelAdjustment(string? Kind, string? Text, decimal? Amount);

    private sealed record ModelTax(string? Name, decimal? Amount);
}
