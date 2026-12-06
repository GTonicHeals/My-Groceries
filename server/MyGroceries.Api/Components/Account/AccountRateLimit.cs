using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace MyGroceries.Components.Account;

/// <summary>
/// Limits the account pages that mail someone (sign-up, Forgot password, Resend confirmation): one client may post
/// them <c>AccountRateLimit:PermitLimit</c> times (default 5, together) per <c>AccountRateLimit:Window</c> (default
/// 10 minutes). The client is its IP as the reverse proxy forwards it (<c>X-Forwarded-For</c>, applied by
/// <c>UseForwardedHeaders</c> before this). Past the limit it gets a friendly 429 page, the same for every email,
/// so it never tells whether an account exists. Viewing the pages and signing in are not limited.
/// </summary>
public static class AccountRateLimit
{
    public const string SectionName = "AccountRateLimit";

    private static readonly string[] LimitedPaths = ["/Account/Register", "/Account/ForgotPassword", "/Account/ResendEmailConfirmation"];

    private const string TooManyPage = """
        <!DOCTYPE html>
        <html lang="en">
        <head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>Try again later - My Groceries</title></head>
        <body>
        <main>
        <h1>Try again in a few minutes</h1>
        <p>Too many attempts from this device. Wait a few minutes, then try again.</p>
        <p><a href="/Account/Login">Back to sign in</a></p>
        </main>
        </body>
        </html>
        """;

    public static IServiceCollection AddAccountRateLimit(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var permitLimit = section.GetValue<int?>("PermitLimit") ?? 5;
        var window = section.GetValue<TimeSpan?>("Window") ?? TimeSpan.FromMinutes(10);

        return services.AddRateLimiter(o =>
        {
            o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
                IsLimited(ctx.Request)
                    ? RateLimitPartition.GetFixedWindowLimiter(
                        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = window, QueueLimit = 0 })
                    : RateLimitPartition.GetNoLimiter(""));
            o.OnRejected = async (context, ct) =>
            {
                var response = context.HttpContext.Response;
                response.StatusCode = StatusCodes.Status429TooManyRequests;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                response.ContentType = "text/html; charset=utf-8";
                await response.WriteAsync(TooManyPage, ct);
            };
        });
    }

    private static bool IsLimited(HttpRequest request) =>
        HttpMethods.IsPost(request.Method)
        && LimitedPaths.Any(path => request.Path.StartsWithSegments(path, StringComparison.OrdinalIgnoreCase));
}
