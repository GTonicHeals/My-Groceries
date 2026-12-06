using System.Threading.Channels;

namespace MyGroceries.Features.Receipts.Services;

/// <summary>A receipt waiting to be read: whose it is, and which.</summary>
public sealed record ReceiptJob(string AccountId, int ReceiptId);

/// <summary>
/// The in-process queue of receipts to read, fed by uploads and Try again, and drained one at a time by
/// <see cref="ReceiptReadingWorker"/>. Not persisted: the worker re-queues the receipts still <c>Queued</c> in the
/// database when the server starts. Unbounded, since the daily limit already bounds what can be queued.
/// </summary>
public sealed class ReceiptQueue
{
    private readonly Channel<ReceiptJob> _channel = Channel.CreateUnbounded<ReceiptJob>(new UnboundedChannelOptions { SingleReader = true });

    public void Enqueue(string accountId, int receiptId) => _channel.Writer.TryWrite(new ReceiptJob(accountId, receiptId));

    internal ChannelReader<ReceiptJob> Reader => _channel.Reader;
}
