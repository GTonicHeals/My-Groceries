using MyGroceries.Data;

namespace MyGroceries.Features.Receipts.Domain;

/// <summary>
/// Where a receipt is: waiting to be read, read, or not readable (the user can try again or retake it); once the
/// user has checked what was read, confirmed into a Trip.
/// </summary>
public enum ReceiptStatus
{
    Queued,
    Read,
    Failed,
    Confirmed,
}

/// <summary>
/// A receipt photo uploaded to be read in the background. The photo itself is a file named by <see cref="Id"/>
/// (never the name it was uploaded with), in the account's folder (<c>ReceiptPhotoStore</c>).
/// </summary>
public class Receipt : IAccountOwned
{
    public int Id { get; set; }
    public string AccountId { get; set; } = "";
    public ReceiptStatus Status { get; set; }
    public DateTimeOffset UploadedAt { get; set; }

    /// <summary>The photo's format (it decides the file's extension and how it is served).</summary>
    public ReceiptPhotoType PhotoType { get; set; }

    /// <summary>The Store the phone picked from GPS when the photo was uploaded, if any (never the position itself).</summary>
    public int? ProposedStoreId { get; set; }

    /// <summary>The <see cref="ParsedReceipt"/> as JSON, once <see cref="ReceiptStatus.Read"/>.</summary>
    public string? ParsedJson { get; set; }

    /// <summary>Why it could not be read, in words for the user, once <see cref="ReceiptStatus.Failed"/>.</summary>
    public string? Problem { get; set; }
}

/// <summary>
/// How many receipts an account uploaded on one server (UTC) day. Kept apart from the receipts so that deleting
/// one does not give an upload back.
/// </summary>
public class ReceiptDailyCount : IAccountOwned
{
    public string AccountId { get; set; } = "";
    public DateOnly Day { get; set; }
    public int Count { get; set; }
}
