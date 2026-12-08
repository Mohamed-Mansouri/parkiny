using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Http;

/// <summary>
/// contracts/api.md common rules: a request body that can't be read (malformed JSON, wrong type, missing
/// body) is <c>400 validation</c> on every endpoint, with <c>errors</c> keyed by the top-level property or
/// <c>"body"</c>. Minimal APIs throw <see cref="BadHttpRequestException"/> for these once
/// <see cref="RouteHandlerOptions.ThrowOnBadRequest"/> is on (see <see cref="AddUnreadableRequestProblems"/>);
/// this turns them into problems. Runs after authorization, so 401/403 still come first.
/// </summary>
public sealed class UnreadableRequestMiddleware(RequestDelegate next)
{
    public const string BodyField = "body";
    public const string BodyMessage = "The request body could not be read.";
    public const string ValueMessage = "This value could not be read.";

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (BadHttpRequestException ex) when (!context.Response.HasStarted)
        {
            await ProblemFor(ex, context).ExecuteAsync(context);
        }
    }

    private static IResult ProblemFor(BadHttpRequestException ex, HttpContext context)
    {
        if (ex.StatusCode != StatusCodes.Status400BadRequest)
        {
            // e.g. 415 for a body that is not JSON: keep the status, answer with a problem.
            return Results.Problem(statusCode: ex.StatusCode, title: ex.Message);
        }

        var json = ex.InnerException as JsonException;
        var (field, message) = json is not null && !IsSyntaxError(json) && TopLevelProperty(json.Path, context) is { } property
            ? (property, ValueMessage)
            : (BodyField, BodyMessage);

        return Results.ValidationProblem(
            new Dictionary<string, string[]> { [field] = [message] },
            type: ProblemTypes.Validation);
    }

    /// <summary>Malformed JSON (reader error) as opposed to a well-formed value of the wrong type.</summary>
    private static bool IsSyntaxError(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e.GetType().Name == "JsonReaderException")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary><c>$.roles[0]</c> → <c>roles</c> (camelCase, as the API's JSON).</summary>
    private static string? TopLevelProperty(string? path, HttpContext context)
    {
        if (string.IsNullOrEmpty(path) || !path.StartsWith("$.", StringComparison.Ordinal))
        {
            return null;
        }

        var name = path[2..].Split('.', '[')[0].Trim('\'', '[', ']');
        if (name.Length == 0)
        {
            return null;
        }

        var policy = context.RequestServices.GetService<Microsoft.Extensions.Options.IOptions<JsonOptions>>()?
            .Value.SerializerOptions.PropertyNamingPolicy ?? JsonNamingPolicy.CamelCase;
        return policy.ConvertName(name);
    }
}

public static class UnreadableRequestProblems
{
    /// <summary>Makes minimal APIs throw on unreadable requests so the middleware can answer.</summary>
    public static IServiceCollection AddUnreadableRequestProblems(this IServiceCollection services) =>
        services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
}
