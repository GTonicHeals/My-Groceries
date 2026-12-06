using Microsoft.AspNetCore.Identity;
using MyGroceries.Data;

namespace MyGroceries.Components.Account;

/// <summary>
/// The sender when no SMTP host is configured: delivers nothing. Nothing asks it to either: without mail, new accounts
/// are confirmed as they register and the pages that send mail do not exist (see <see cref="EmailPages"/>).
/// </summary>
internal sealed class IdentityNoOpEmailSender : IEmailSender<AppUser>
{
    public Task SendConfirmationLinkAsync(AppUser user, string email, string confirmationLink) => Task.CompletedTask;

    public Task SendPasswordResetLinkAsync(AppUser user, string email, string resetLink) => Task.CompletedTask;

    public Task SendPasswordResetCodeAsync(AppUser user, string email, string resetCode) => Task.CompletedTask;
}
