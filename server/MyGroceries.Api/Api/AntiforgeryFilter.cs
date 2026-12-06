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
    /// <summary>The ProblemDetails <c>type</c> of a rejected token.</summary>
    public const string ProblemType = "urn:my-groceries:antiforgery";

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
            // Its own problem type: the client then fetches a fresh token and tries again (a page open across a
            // new sign-in holds a stale one), rather than taking it for a refusal of what was sent.
            return Results.Problem(
                "Invalid or missing antiforgery token.", statusCode: StatusCodes.Status400BadRequest, type: ProblemType);
        }

        return await next(context);
    }
}
