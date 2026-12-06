using System.Text.Encodings.Web;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using MimeKit;
using MyGroceries.Data;

namespace MyGroceries.Components.Account;

/// <summary>
/// Sends the account emails (confirmation, password reset) over SMTP via MailKit (STARTTLS on port 587 by default),
/// as My Budget does. Registered only when <c>Email:Smtp:Host</c> is set; otherwise <see cref="IdentityNoOpEmailSender"/>.
/// Each mail carries only its link: never a password, never a code.
/// </summary>
internal sealed class SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender<AppUser>
{
    // Room for a cold relay's banner and STARTTLS handshake, still well under the HTTP request timeout, so a
    // misconfigured relay surfaces as an error rather than hanging.
    private const int SmtpTimeoutMs = 30_000;

    private readonly EmailOptions _options = options.Value;

    public Task SendConfirmationLinkAsync(AppUser user, string email, string confirmationLink) =>
        SendAsync(email, "Confirm your email",
            htmlBody: $"<p>Confirm the email of your My Groceries account by <a href=\"{Html(confirmationLink)}\">clicking here</a>.</p>" +
                      "<p>If the link doesn't work, paste this URL into your browser:</p>" +
                      $"<p>{Html(confirmationLink)}</p>",
            textBody: $"Confirm the email of your My Groceries account by visiting:\n\n{confirmationLink}");

    public Task SendPasswordResetLinkAsync(AppUser user, string email, string resetLink) =>
        SendAsync(email, "Reset your password",
            htmlBody: $"<p>Reset your My Groceries password by <a href=\"{Html(resetLink)}\">clicking here</a>.</p>" +
                      "<p>If you didn't ask for this, you can safely ignore this email.</p>",
            textBody: $"Reset your My Groceries password by visiting:\n\n{resetLink}\n\n" +
                      "If you didn't ask for this, you can safely ignore this email.");

    /// <summary>Not used: the app sends reset links, never codes.</summary>
    public Task SendPasswordResetCodeAsync(AppUser user, string email, string resetCode) =>
        throw new NotSupportedException("My Groceries sends password reset links, not codes.");

    private static string Html(string text) => HtmlEncoder.Default.Encode(text);

    private async Task SendAsync(string to, string subject, string htmlBody, string textBody)
    {
        var host = _options.Host ?? throw new InvalidOperationException("Email:Smtp:Host is not configured.");

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody, TextBody = textBody }.ToMessageBody();

        using var client = new SmtpClient { Timeout = SmtpTimeoutMs };
        // STARTTLS on port 587; Auto lets MailKit pick (SslOnConnect on the legacy port 465).
        var secureOptions = _options.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto;

        try
        {
            await client.ConnectAsync(host, _options.Port, secureOptions);
            if (!string.IsNullOrEmpty(_options.Username))
                await client.AuthenticateAsync(_options.Username, _options.Password ?? string.Empty);
            await client.SendAsync(message);
        }
        catch (AuthenticationException ex)
        {
            // The relay was reached but refused the credentials (with Gmail: use an App Password).
            logger.LogError(ex, "SMTP authentication failed for {Host}:{Port} as {Username}.", host, _options.Port, _options.Username);
            throw;
        }
        catch (SmtpCommandException ex)
        {
            // Protocol-level refusal (mailbox unavailable, policy). Codes only: the server's message can quote the
            // recipient, and the body (the link) is never logged.
            logger.LogError("SMTP command failed sending '{Subject}': {StatusCode} {ErrorCode}", subject, ex.StatusCode, ex.ErrorCode);
            throw;
        }
        catch (Exception ex) when (ex is SmtpProtocolException or System.Net.Sockets.SocketException or TimeoutException)
        {
            // Network-level failure (DNS, TCP, TLS handshake, timeout): an operational fix.
            logger.LogError(ex, "SMTP transport failure connecting to {Host}:{Port} while sending '{Subject}'.", host, _options.Port, subject);
            throw;
        }
        finally
        {
            if (client.IsConnected)
                await client.DisconnectAsync(true);
        }

        logger.LogInformation("Sent '{Subject}' email.", subject);
    }
}
