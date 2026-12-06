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
        You read grocery store receipts, in French or English. Copy what is printed; do not guess or invent anything.
        Use null for anything not printed. Numbers are plain decimals with a dot ("12,49" becomes 12.49), without currency symbols.

        Header
        - store.name: the store and its branch from the header, including a welcome line: "BIENVENUE CHEZ COOP IGA EXTRA CARAQUET"
          is the name "COOP IGA EXTRA CARAQUET", not just "IGA". "WELCOME TO ..." works the same way.
        - store.address: the street address, city and postal code printed under the name, when printed.
        - date: the purchase date as YYYY-MM-DD.

        lines: one entry for every purchased item, top to bottom, with its text exactly as printed.
        - List a line once for every time it is printed, even when it is identical to the line before. Never merge or drop repeats.
        - quantity: a weight such as 1.234 for items sold by weight, otherwise the count; 1 when not printed.
        - price: the price printed for the line.
        - Skip anything that is not a purchase: section headings ("EPICERIE", "PRODUITS LAITIERS"), loyalty points ("POINTS OBTENUS"),
          payment method and amount tendered, card or member numbers, change, and the item count line.

        adjustment: a rebate, discount, coupon or member-price line ("RABAIS SUR LE PRIX COURANT", "COUPON", "PRIX MEMBRE").
        - Attach it to the line printed directly above it (the item it follows), never to the item below, and never list it as a line of its own.
        - kind is "discount" or "memberPrice"; text is the line as printed; amount is the saving printed, negative for money off.
          Do not work out whether the line's price already has it taken off.

        Totals
        - subtotal: the "SOUS-TOTAL" / "Subtotal" amount. total: the final amount due, "TOTAL" / "Total".
        - taxes: one entry per tax line ("Taxe", "TPS", "TVQ", "TVH", "GST", "HST", "QST") with its name and amount.
        - itemCount: the number of articles printed on the receipt, such as "Nombre d'articles 10" or "Items 10".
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
                      "amount": { "type": "number", "description": "the saving printed on the line, negative for money off; do not decide whether it was already taken off" }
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
            new ReceiptStoreHeader(Clean(read.Store?.Name), Clean(read.Store?.Address)), date, lines, read.Subtotal, taxes, read.Total, WholeCount(read.ItemCount));
    }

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

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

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
