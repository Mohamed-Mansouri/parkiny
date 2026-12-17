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

    /// <summary>
    /// 005 (P-0136): the page the payment gateway sends the browser back to. A redirect or a link is a plain navigation, which
    /// cannot carry a custom header, so this one GET is the only <c>/api</c> call that may do without it. It is safe because the
    /// endpoint never trusts the browser: it asks the gateway what happened (US3), so opening it from another site can't
    /// make anything happen that the gateway didn't already settle. Exact path, GET and HEAD only.
    /// </summary>
    public const string GatewayReturnPath = "/api/payments/return";

    private static bool RequiresHeader(HttpRequest request) =>
        (request.Path.StartsWithSegments("/api") && !IsGatewayReturn(request))
        || (HttpMethods.IsPost(request.Method) && request.Path.Equals("/bff/logout", StringComparison.OrdinalIgnoreCase));

    private static bool IsGatewayReturn(HttpRequest request) =>
        (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        && request.Path.Equals(GatewayReturnPath, StringComparison.OrdinalIgnoreCase);
}
