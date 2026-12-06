namespace MyGroceries.Components.Account;

/// <summary>
/// Sends the queued account emails (<see cref="AccountEmailQueue"/>) in the background, one at a time. A failure is
/// logged (kind and error type only: never the address or the link) and the next email is still sent.
/// </summary>
internal sealed class AccountEmailWorker(
    AccountEmailQueue queue, IServiceScopeFactory scopes, ILogger<AccountEmailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var request in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<AccountEmails>().SendAsync(request);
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
}
