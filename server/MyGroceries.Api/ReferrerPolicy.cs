namespace MyGroceries;

/// <summary>
/// Sends <c>Referrer-Policy: no-referrer</c> on every response, so no address of the app reaches another site.
/// A password reset link carries its token in the address (<c>/Account/ResetPassword?code=…</c>).
/// </summary>
public static class ReferrerPolicy
{
    public static IApplicationBuilder UseNoReferrer(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            return next(context);
        });
}
