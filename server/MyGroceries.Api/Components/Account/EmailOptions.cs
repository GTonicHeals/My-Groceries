namespace MyGroceries.Components.Account;

/// <summary>
/// SMTP settings bound from the <c>Email:Smtp</c> configuration section (the same shape as My Budget). Setting
/// <see cref="Host"/> turns email on: the real <see cref="SmtpEmailSender"/>, email confirmation before sign-in and
/// password reset by email. Leave it unset and the app runs without mail (<see cref="IdentityNoOpEmailSender"/>);
/// the host then resets passwords on the server (<see cref="HostPasswordReset"/>).
/// <para>
/// <see cref="Username"/> and <see cref="Password"/> are secrets: supply them through environment variables,
/// never <c>appsettings.json</c>.
/// </para>
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email:Smtp";

    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool UseStartTls { get; set; } = true;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "no-reply@example.invalid";
    public string FromName { get; set; } = "My Groceries";

    /// <summary>Whether email is on: an SMTP host is set.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);
}
