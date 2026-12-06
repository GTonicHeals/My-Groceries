using Microsoft.AspNetCore.Antiforgery;

namespace MyGroceries.Api;

/// <summary>
/// Validates the antiforgery token on every API request that is not GET or HEAD. It is added once, on the
/// <c>/api</c> group. The client fetches a token from <c>GET /api/antiforgery/token</c> and echoes it in the
/// <c>X-CSRF-TOKEN</c> header on every write; this filter rejects any write whose token is missing or invalid.
/// Defence-in-depth alongside the <c>SameSite=Lax</c> application cookie.
/// </summary>
internal sealed class AntiforgeryFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (HttpMethods.IsGet(context.HttpContext.Request.Method) || HttpMethods.IsHead(context.HttpContext.Request.Method))
            return await next(context);

        try
        {
            await antiforgery.ValidateRequestAsync(context.HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.Problem(
                "Invalid or missing antiforgery token.", statusCode: StatusCodes.Status400BadRequest);
        }

        return await next(context);
    }
}
