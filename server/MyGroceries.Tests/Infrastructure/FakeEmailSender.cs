using System.Collections.Concurrent;
using Microsoft.AspNetCore.Identity;
using MyGroceries.Data;

namespace MyGroceries.Tests.Infrastructure;

/// <summary>What kind of account email was sent.</summary>
public enum EmailKind
{
    Confirmation,
    PasswordReset,
}

/// <summary>One account email the app sent: who to, what kind, and the link in it.</summary>
public sealed record SentEmail(string To, EmailKind Kind, string Link);

/// <summary>
/// Stands in for the SMTP sender: captures every account email instead of delivering it, so a test can follow
/// the link the way the recipient would. The app sends account emails in the background, so every read first waits
/// until the app's mail queue is empty.
/// </summary>
public sealed class FakeEmailSender : IEmailSender<AppUser>
{
    private readonly ConcurrentQueue<SentEmail> _sent = new();

    /// <summary>Waits for the app's queued account emails to be handled; set by <see cref="ApiTestHost"/>.</summary>
    internal Func<Task> WaitForQueue { get; set; } = () => Task.CompletedTask;

    /// <summary>When true, every send throws, like an unreachable relay.</summary>
    public bool Fail { get; set; }

    /// <summary>The emails sent to <paramref name="email"/>, oldest first, once the app's mail queue is empty.</summary>
    public async Task<IReadOnlyList<SentEmail>> SentToAsync(string email)
    {
        await WaitForQueue();
        return _sent.Where(m => string.Equals(m.To, email, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>The link of the latest email of this kind sent to <paramref name="email"/>.</summary>
    public async Task<string> LatestLinkAsync(string email, EmailKind kind) =>
        (await SentToAsync(email)).LastOrDefault(m => m.Kind == kind)?.Link
        ?? throw new InvalidOperationException($"No {kind} email was sent to {email}.");

    public Task SendConfirmationLinkAsync(AppUser user, string email, string confirmationLink) =>
        Capture(new SentEmail(email, EmailKind.Confirmation, confirmationLink));

    public Task SendPasswordResetLinkAsync(AppUser user, string email, string resetLink) =>
        Capture(new SentEmail(email, EmailKind.PasswordReset, resetLink));

    /// <summary>The app sends links, never codes.</summary>
    public Task SendPasswordResetCodeAsync(AppUser user, string email, string resetCode) =>
        throw new InvalidOperationException("The app sends reset links, not codes.");

    private Task Capture(SentEmail mail)
    {
        if (Fail)
            throw new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.HostNotFound);
        _sent.Enqueue(mail);
        return Task.CompletedTask;
    }
}
