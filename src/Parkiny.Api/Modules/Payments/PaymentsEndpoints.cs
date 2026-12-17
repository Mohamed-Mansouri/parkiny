using Parkiny.Api.Modules.Payments.Pricing;
using Parkiny.Shared.Core;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments;

/// <summary>
/// Every <c>/api/payments</c> endpoint (005 contracts/api.md), in the three groups of
/// <see cref="PaymentsModule"/>. The user stories add theirs: rates (US1), payment and simulator (US3),
/// receipts and « Mes paiements » (US4), failed refunds (US5), earnings (US6).
/// </summary>
internal sealed class PaymentsEndpoints : IModuleEndpoints
{
    /// <summary>US1 « Tarifs » (T014), under the Owner group.</summary>
    public const string RatesPath = "/parkings/{parkingId:guid}/rates";

    public void Map(IEndpointRouteBuilder endpoints)
    {
        var owner = endpoints.MapOwnerPaymentsGroup();
        owner.MapGet(RatesPath, GetRatesAsync);
        owner.MapPut(RatesPath, SaveRatesAsync);

        endpoints.MapDriverPaymentsGroup();
        endpoints.MapAdminPaymentsGroup();
    }

    private static async Task<IResult> GetRatesAsync(Guid parkingId, RateService rates, CancellationToken ct) =>
        await rates.GetAsync(parkingId, ct) is { } dto ? Results.Ok(dto) : NotFound();

    private static async Task<IResult> SaveRatesAsync(Guid parkingId, SaveRatesRequest? request, RateService rates, CancellationToken ct)
    {
        var result = await rates.SaveAsync(parkingId, request, ct);
        return result.Outcome switch
        {
            RatesOutcome.Done => Results.Ok(result.Rates),
            RatesOutcome.Invalid => Results.ValidationProblem(result.Errors!, type: ProblemTypes.Validation),
            _ => NotFound(),
        };
    }

    private static IResult NotFound() => Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
}
