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
/// the link the way the recipient would.
/// </summary>
public sealed class FakeEmailSender : IEmailSender<AppUser>
{
    private readonly ConcurrentQueue<SentEmail> _sent = new();

    public IReadOnlyList<SentEmail> Sent => _sent.ToList();

    /// <summary>The emails sent to <paramref name="email"/>, oldest first.</summary>
    public IReadOnlyList<SentEmail> SentTo(string email) =>
        _sent.Where(m => string.Equals(m.To, email, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>The link of the latest email of this kind sent to <paramref name="email"/>.</summary>
    public string LatestLink(string email, EmailKind kind) =>
        SentTo(email).LastOrDefault(m => m.Kind == kind)?.Link
        ?? throw new InvalidOperationException($"No {kind} email was sent to {email}.");

    public Task SendConfirmationLinkAsync(AppUser user, string email, string confirmationLink)
    {
        _sent.Enqueue(new SentEmail(email, EmailKind.Confirmation, confirmationLink));
        return Task.CompletedTask;
    }

    public Task SendPasswordResetLinkAsync(AppUser user, string email, string resetLink)
    {
        _sent.Enqueue(new SentEmail(email, EmailKind.PasswordReset, resetLink));
        return Task.CompletedTask;
    }

    /// <summary>The app sends links, never codes.</summary>
    public Task SendPasswordResetCodeAsync(AppUser user, string email, string resetCode) =>
        throw new InvalidOperationException("The app sends reset links, not codes.");
}
