using Parkiny.Shared.Core;

namespace Parkiny.Api.Bff;

/// <summary>
/// Requires the header <c>X-CSRF: 1</c> on every <c>/api/*</c> call and on <c>POST /bff/logout</c>
/// (research.md R2). A cross-site page cannot add this header without a CORS preflight, which the
/// API never allows.
/// </summary>
public sealed class CsrfHeaderMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-CSRF";
    public const string HeaderValue = "1";

    public async Task InvokeAsync(HttpContext context)
    {
        if (RequiresHeader(context.Request) && context.Request.Headers[HeaderName] != HeaderValue)
        {
            await Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    type: ProblemTypes.Forbidden,
                    title: "Missing anti-forgery header.")
                .ExecuteAsync(context);
            return;
        }

        await next(context);
    }

    private static bool RequiresHeader(HttpRequest request) =>
        request.Path.StartsWithSegments("/api")
        || (HttpMethods.IsPost(request.Method) && request.Path.Equals("/bff/logout", StringComparison.OrdinalIgnoreCase));
}
