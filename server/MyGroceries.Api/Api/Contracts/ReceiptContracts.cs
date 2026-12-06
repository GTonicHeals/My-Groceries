using MyGroceries.Features.Receipts.Domain;
using MyGroceries.Features.Receipts.Services;

namespace MyGroceries.Api;

/// <summary>Whether this server can read receipts (it has an Ollama URL). When not, the client hides receipts.</summary>
public sealed record ReceiptAvailabilityResponse(bool Available);

/// <summary>
/// A receipt: its status, the Store proposed from GPS at upload (if any), why it could not be read (<c>Failed</c>),
/// and what was read (<c>Read</c>). The photo is at <c>/api/receipts/{id}/photo</c>.
/// </summary>
public sealed record ReceiptResponse(
    int Id, ReceiptStatus Status, DateTimeOffset UploadedAt, int? ProposedStoreId, string? Problem, ParsedReceipt? Parsed)
{
    public static ReceiptResponse From(Receipt r) =>
        new(r.Id, r.Status, r.UploadedAt, r.ProposedStoreId, r.Problem, ReceiptService.Parsed(r));
}
