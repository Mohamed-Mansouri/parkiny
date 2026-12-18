using Parkiny.Shared.Core;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Pricing.Suggestions;

/// <summary>
/// The four calls of 008 contracts/api.md, in the Owner group (policy <c>ParkingOwner</c>, never <c>IsInRole</c>):
/// the page's state, a run (rate limited), apply and ignore. A parking or suggestion that is not the caller's is
/// <c>404 not_found</c>, as on « Tarifs ». Nothing here logs the prompt, the numbers or the raw answer.
/// </summary>
public static class PriceSuggestionEndpoints
{
    public const string ParkingPath = "/parkings/{parkingId:guid}/price-suggestions";

    public const string ApplyPath = "/price-suggestions/{id:guid}/apply";

    public const string IgnorePath = "/price-suggestions/{id:guid}/ignore";

    public static RouteGroupBuilder MapPriceSuggestionEndpoints(this RouteGroupBuilder owner)
    {
        owner.MapGet(ParkingPath, GetAsync);
        owner.MapPost(ParkingPath, SuggestAsync).RequireRateLimiting(PaymentsModule.SuggestLimit);
        owner.MapPost(ApplyPath, ApplyAsync);
        owner.MapPost(IgnorePath, IgnoreAsync);
        return owner;
    }

    private static async Task<IResult> GetAsync(Guid parkingId, PriceSuggestionService suggestions, CancellationToken ct) =>
        await suggestions.GetAsync(parkingId, ct) is { } page ? Results.Ok(page) : NotFound();

    private static async Task<IResult> SuggestAsync(Guid parkingId, PriceSuggestionService suggestions, CancellationToken ct)
    {
        var result = await suggestions.SuggestAsync(parkingId, ct);
        return result.Outcome switch
        {
            SuggestOutcome.Done => Results.Ok(result.Run),
            SuggestOutcome.NoRate => Problem(StatusCodes.Status422UnprocessableEntity, PaymentProblemTypes.NoRate),
            SuggestOutcome.Running => Problem(StatusCodes.Status409Conflict, PaymentProblemTypes.PricingRunning),
            SuggestOutcome.StatsUnavailable => Problem(StatusCodes.Status503ServiceUnavailable, PaymentProblemTypes.StatsUnavailable),
            _ => NotFound(),
        };
    }

    private static async Task<IResult> ApplyAsync(Guid id, PriceSuggestionService suggestions, CancellationToken ct) =>
        Decision(await suggestions.ApplyAsync(id, ct));

    private static async Task<IResult> IgnoreAsync(Guid id, PriceSuggestionService suggestions, CancellationToken ct) =>
        Decision(await suggestions.IgnoreAsync(id, ct));

    private static IResult Decision(DecisionResult result) => result.Outcome switch
    {
        DecisionOutcome.Done => Results.Ok(result.Suggestion),
        DecisionOutcome.AlreadyDecided => Problem(StatusCodes.Status409Conflict, PaymentProblemTypes.AlreadyDecided),
        DecisionOutcome.RateChanged => Problem(StatusCodes.Status409Conflict, PaymentProblemTypes.RateChanged),
        DecisionOutcome.Unchanged => Problem(StatusCodes.Status422UnprocessableEntity, PaymentProblemTypes.Unchanged),
        _ => NotFound(),
    };

    private static IResult Problem(int status, string type) => Results.Problem(statusCode: status, type: type);

    private static IResult NotFound() => Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
}
