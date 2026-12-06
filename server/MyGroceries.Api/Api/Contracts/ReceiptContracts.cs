using MyGroceries.Features.Receipts.Domain;
using MyGroceries.Features.Receipts.Services;
using MyGroceries.Features.Sightings.Domain;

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

/// <summary>
/// What confirming a read receipt would save, to start from: the Store proposed from the header (or GPS at upload),
/// null when the user must pick; the receipt's date, printed subtotal and total; whether the reading adds up
/// (<c>addUp</c>: each check's counted, printed and difference, or null when it could not be made, and <c>addsUp</c>:
/// true when every check made matches, null when none could be); and each line with the price paid for one.
/// </summary>
public sealed record ReceiptProposalResponse(
    int? StoreId, DateOnly? Date, decimal? Subtotal, decimal? Total, AddUpCheck AddUp, IReadOnlyList<ProposedLine> Lines)
{
    public static ReceiptProposalResponse From(ReceiptProposal p) =>
        new(p.StoreId, p.Date, p.Subtotal, p.Total, p.AddUp, p.Lines);
}

/// <summary>A receipt line matched to an Item: its position on the receipt, the price paid and what it is per (a package when omitted).</summary>
public sealed record MatchedLineBody(int Line, int ItemId, decimal Price, PriceBasis? Basis);

/// <summary>A confirmed receipt: the Store, date and total with taxes the user settled on, and the lines matched (the rest are skipped).</summary>
public sealed record ConfirmReceiptRequest(int StoreId, DateOnly? Date, decimal? Total, IReadOnlyList<MatchedLineBody>? Lines)
{
    public ReceiptConfirmation ToConfirmation() => new(
        StoreId, Date, Total, (Lines ?? []).Select(l => new MatchedLine(l.Line, l.ItemId, l.Price, l.Basis ?? PriceBasis.Package)).ToList());
}
