using System.Threading.Channels;

namespace MyGroceries.Components.Account;

/// <summary>Which account email to send.</summary>
public enum AccountEmailKind
{
    /// <summary>A link to confirm the email; sent only while the account's email is unconfirmed.</summary>
    Confirmation,

    /// <summary>A link to reset the password; sent only to a confirmed email.</summary>
    PasswordReset,
}

/// <summary>An account email asked for by a page: what kind, and the email address typed in (known or not).</summary>
public sealed record AccountEmailRequest(AccountEmailKind Kind, string Email);

/// <summary>
/// The in-process queue of account emails. Pages hand every request over as typed, without looking the address up,
/// and reply at once: whether an account has the email, and whether sending works, never shows in the reply or its
/// timing. <see cref="AccountEmailWorker"/> looks the account up and sends. Bounded: past
/// <see cref="Capacity"/> waiting requests, new ones are dropped (a flood of requests cannot exhaust memory or the relay).
/// </summary>
public sealed class AccountEmailQueue(ILogger<AccountEmailQueue> logger)
{
    public const int Capacity = 100;

    private readonly Channel<AccountEmailRequest> _channel = Channel.CreateBounded<AccountEmailRequest>(
        new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    private int _pending;

    public void Enqueue(AccountEmailKind kind, string email)
    {
        Interlocked.Increment(ref _pending);
        if (_channel.Writer.TryWrite(new AccountEmailRequest(kind, email)))
            return;
        Interlocked.Decrement(ref _pending);
        logger.LogWarning("The account email queue is full; a {Kind} email was dropped.", kind);
    }

    internal ChannelReader<AccountEmailRequest> Reader => _channel.Reader;

    /// <summary>Called by the worker once a request has been handled (sent, skipped or failed).</summary>
    internal void Handled() => Interlocked.Decrement(ref _pending);

    /// <summary>Completes once every queued request has been handled (for tests: wait for the mail to go out).</summary>
    internal async Task WhenIdleAsync(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (Volatile.Read(ref _pending) > 0)
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("Account emails were still waiting to be sent.");
            await Task.Delay(5);
        }
    }
}
