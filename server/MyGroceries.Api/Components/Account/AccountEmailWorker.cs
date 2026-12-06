namespace MyGroceries.Components.Account;

/// <summary>
/// Sends the queued account emails (<see cref="AccountEmailQueue"/>) in the background, one at a time. A failure is
/// logged (kind and error type only: never the address or the link) and the next email is still sent.
/// <para>
/// At most one email of a kind goes to an address every <see cref="Cooldown"/>: a request within it after a sent
/// one is dropped silently (the page's reply is the same either way), so the pages cannot be used to flood an
/// inbox through the host's relay.
/// </para>
/// </summary>
internal sealed class AccountEmailWorker(
    AccountEmailQueue queue, IServiceScopeFactory scopes, TimeProvider clock, ILogger<AccountEmailWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(5);

    // When an email of a kind last went to an address (upper-cased). Only the worker's one loop touches it.
    private readonly Dictionary<(AccountEmailKind Kind, string Address), DateTimeOffset> _lastSent = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var request in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                var key = (request.Kind, request.Email.Trim().ToUpperInvariant());
                var now = clock.GetUtcNow();
                if (_lastSent.TryGetValue(key, out var last) && now - last < Cooldown)
                    continue;

                using var scope = scopes.CreateScope();
                if (await scope.ServiceProvider.GetRequiredService<AccountEmails>().SendAsync(request))
                {
                    Forget(now);
                    _lastSent[key] = now;
                }
            }
            catch (Exception ex)
            {
                // Not the exception itself: an SMTP error message can quote the recipient.
                logger.LogError("Sending a {Kind} email failed ({Error}).", request.Kind, ex.GetType().Name);
            }
            finally
            {
                queue.Handled();
            }
        }
    }

    /// <summary>Drops the addresses whose cooldown is over, so the record only holds the last few minutes.</summary>
    private void Forget(DateTimeOffset now)
    {
        foreach (var (key, sent) in _lastSent)
            if (now - sent >= Cooldown)
                _lastSent.Remove(key);
    }
}
