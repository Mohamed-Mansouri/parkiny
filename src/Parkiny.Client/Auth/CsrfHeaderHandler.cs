namespace Parkiny.Client.Auth;

/// <summary>Adds <c>X-CSRF: 1</c> to every API call (research.md R2).</summary>
public sealed class CsrfHeaderHandler : DelegatingHandler
{
    public const string HeaderName = "X-CSRF";
    public const string HeaderValue = "1";

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.TryAddWithoutValidation(HeaderName, HeaderValue);
        return base.SendAsync(request, cancellationToken);
    }
}
