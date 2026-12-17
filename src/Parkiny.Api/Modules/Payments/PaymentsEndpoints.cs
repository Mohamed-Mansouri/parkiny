namespace Parkiny.Api.Modules.Payments;

/// <summary>
/// Every <c>/api/payments</c> endpoint (005 contracts/api.md), in the three groups of
/// <see cref="PaymentsModule"/>. The user stories add theirs: rates (US1), payment and simulator (US3),
/// receipts and « Mes paiements » (US4), failed refunds (US5), earnings (US6).
/// </summary>
internal sealed class PaymentsEndpoints : IModuleEndpoints
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapOwnerPaymentsGroup();
        endpoints.MapDriverPaymentsGroup();
        endpoints.MapAdminPaymentsGroup();
    }
}
