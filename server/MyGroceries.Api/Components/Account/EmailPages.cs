using Microsoft.Extensions.Options;

namespace MyGroceries.Components.Account;

/// <summary>
/// The account pages that only make sense with email: confirming an email, resending the confirmation, and resetting a
/// forgotten password. Without SMTP they do not exist (404, for GET and POST alike), and the sign-in page does not
/// link to them.
/// </summary>
internal static class EmailPages
{
    private static readonly PathString[] Paths =
    [
        "/Account/ConfirmEmail",
        "/Account/ResendEmailConfirmation",
        "/Account/ForgotPassword",
        "/Account/ResetPassword",
    ];

    /// <summary>Answers 404 for the email pages when no SMTP host is configured.</summary>
    public static IApplicationBuilder UseEmailPagesOnlyWithSmtp(this IApplicationBuilder app)
    {
        var emailConfigured = app.ApplicationServices.GetRequiredService<IOptions<EmailOptions>>().Value.IsConfigured;
        if (emailConfigured)
            return app;

        return app.Use((context, next) =>
        {
            if (!Paths.Any(p => context.Request.Path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase)))
                return next(context);
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        });
    }
}
