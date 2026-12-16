using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings.Assistant;

/// <summary>
/// <c>GET</c> / <c>POST /api/bookings/assist</c> (007 contracts/api.md, US1). In the Driver group (policy
/// <c>Driver</c>); the POST has its own rate limit. Nothing is stored and nothing is booked: the reply is
/// only a suggestion for the search form.
/// </summary>
public static class AssistEndpoints
{
    public const string Path = "/assist";

    public static RouteGroupBuilder MapAssistEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet(Path, (AssistantService assistant) => Results.Ok(new AssistInfo(assistant.IsAvailable)));
        group.MapPost(Path, AssistAsync).RequireRateLimiting(BookingsModule.AssistLimit);
        return group;
    }

    private static async Task<IResult> AssistAsync(
        AssistRequest? request,
        AssistantService assistant,
        AssistGate gate,
        ICurrentUser user,
        IOptions<AssistantOptions> options,
        ILoggerFactory loggers,
        CancellationToken ct)
    {
        var sentence = request?.Sentence?.Trim();
        if (string.IsNullOrEmpty(sentence) || sentence.Length > AssistRules.MaxSentenceLength)
        {
            return BookingProblems.Validation("sentence");
        }

        if (!assistant.IsAvailable || user.UserId is not { } driverId)
        {
            return BookingProblems.Conflict(BookingProblemTypes.AssistUnavailable, StatusCodes.Status503ServiceUnavailable);
        }

        var (lease, refusal) = gate.TryEnter(driverId);
        if (lease is null)
        {
            return refusal == AssistRefusal.DriverBusy
                ? BookingProblems.Conflict(BookingProblemTypes.AssistRunning)
                : BookingProblems.Conflict(BookingProblemTypes.AssistUnavailable, StatusCodes.Status503ServiceUnavailable);
        }

        using (lease)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.Value.TimeoutSeconds)));
            try
            {
                var suggestion = await assistant.AnalyseAsync(sentence, limit.Token);
                return suggestion is null
                    ? BookingProblems.Conflict(BookingProblemTypes.AssistNotUnderstood, StatusCodes.Status422UnprocessableEntity)
                    : Results.Ok(suggestion);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return BookingProblems.Conflict(BookingProblemTypes.AssistTimeout, StatusCodes.Status504GatewayTimeout);
            }
            catch (AssistantUnavailableException e)
            {
                loggers.CreateLogger(typeof(AssistEndpoints)).LogWarning("Assistant unavailable: {Reason}", e.Message);
                return BookingProblems.Conflict(BookingProblemTypes.AssistUnavailable, StatusCodes.Status503ServiceUnavailable);
            }
        }
    }
}
