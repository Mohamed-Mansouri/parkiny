using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.Payments.Admin;
using Parkiny.Api.Modules.Payments.Earnings;
using Parkiny.Shared.Bookings;
using Parkiny.Api.Modules.Payments.Checkout;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Api.Modules.Payments.Pricing;
using Parkiny.Api.Modules.Payments.Pricing.Suggestions;
using Parkiny.Api.Modules.Payments.Receipts;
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
        owner.MapGet("/earnings", EarningsAsync);
        owner.MapPriceSuggestionEndpoints(); // 008: AI price suggestion

        var driver = endpoints.MapDriverPaymentsGroup();
        driver.MapPost(StartPath, StartAsync).RequireRateLimiting(PaymentsModule.StartLimit);
        driver.MapGet(PayPath, PayPageAsync);
        driver.MapGet("/return", ReturnAsync);
        driver.MapGet("/mine", MineAsync);
        driver.MapGet("/{paymentId:guid}/receipt", ReceiptAsync);

        // The simulator's page and its choice exist only when it is the provider (contracts/gateway.md).
        var provider = endpoints.ServiceProvider.GetRequiredService<IOptions<PaymentsOptions>>().Value.Provider;
        if (string.Equals(provider, PaymentsOptions.SimulatorProvider, StringComparison.OrdinalIgnoreCase))
        {
            driver.MapGet("/simulator/{orderId}", SimulatorOrderAsync);
            driver.MapPost("/simulator/{orderId}", SimulatorPayAsync);
        }

        endpoints.MapAdminPaymentsGroup().MapGet("/failed-refunds", FailedRefundsAsync);
    }

    /// <summary>US6 (T049): the Owner's paid, refunded and net amounts per day of a month or per month of a year.</summary>
    private static async Task<IResult> EarningsAsync(
        int? year, int? month, Guid? parkingId, EarningsService earnings, TimeProvider time, CancellationToken ct)
    {
        var result = await earnings.GetAsync(year ?? TunisTime.LocalNow(time).Year, month, parkingId, ct);
        return result.Outcome switch
        {
            EarningsOutcome.Done => Results.Ok(result.Earnings),
            EarningsOutcome.Invalid => Results.ValidationProblem(result.Errors!, type: ProblemTypes.Validation),
            _ => NotFound(),
        };
    }

    /// <summary>US5 (T046): refunds still failing 24 hours after their first try (Administrator).</summary>
    private static async Task<IResult> FailedRefundsAsync(FailedRefundsService failed, CancellationToken ct) =>
        Results.Ok(await failed.ListAsync(ct));

    /// <summary>US3 (T027), under the Driver group.</summary>
    public const string StartPath = "/bookings/{bookingId:guid}/start";

    public const string PayPath = "/bookings/{bookingId:guid}/pay";

    private static async Task<IResult> StartAsync(
        Guid bookingId, StartPaymentRequest? request, ICurrentUser user, PaymentService payments, HttpContext context, CancellationToken ct)
    {
        var baseUri = new Uri($"{context.Request.Scheme}://{context.Request.Host}");
        var result = await payments.StartAsync(user.UserId!.Value, bookingId, request?.Language, baseUri, ct);
        return result.Started is { } started ? Results.Ok(started) : Problem(result);
    }

    private static async Task<IResult> PayPageAsync(Guid bookingId, ICurrentUser user, PaymentService payments, CancellationToken ct)
    {
        var result = await payments.GetPayPageAsync(user.UserId!.Value, bookingId, ct);
        return result.Page is { } page ? Results.Ok(page) : Problem(result);
    }

    /// <summary>
    /// Where the gateway sends the Driver back (never trusted: the gateway is asked what happened). Answers
    /// a redirect to the receipt, the payment page, or « Mes réservations » for a refunded payment.
    /// </summary>
    private static async Task<IResult> ReturnAsync(Guid paymentId, ICurrentUser user, PaymentsDbContext db, PaymentService payments, CancellationToken ct)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == paymentId && p.DriverId == user.UserId!.Value, ct);
        if (payment is null)
        {
            return NotFound();
        }

        var outcome = await payments.SettleAsync(paymentId, fromReturn: true, ct);
        var pay = $"/reservations/{payment.BookingId:D}/payer";
        return Results.Redirect(outcome switch
        {
            SettleOutcome.Paid => $"/paiements/{payment.Id:D}/recu",
            SettleOutcome.LateRefunded => "/mes-reservations?info=" + LateRefundedInfo,
            SettleOutcome.CancelledRefunded => "/mes-reservations?info=" + RefundedInfo,
            SettleOutcome.DuplicateRefunded => "/mes-reservations",
            SettleOutcome.Unsettled => $"{pay}?erreur={PaymentProblemTypes.GatewayUnavailable}",
            _ => $"{pay}?erreur={PaymentProblemTypes.PaymentDeclined}",
        });
    }

    /// <summary>Information codes of <c>/mes-reservations?info=</c> (not problems).</summary>
    public const string LateRefundedInfo = "late_refunded";

    public const string RefundedInfo = "refunded";

    private static async Task<IResult> SimulatorOrderAsync(
        string orderId, ICurrentUser user, PaymentsDbContext db, IBookingStates bookings, TimeProvider time, CancellationToken ct)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.GatewayOrderId == orderId && p.DriverId == user.UserId!.Value, ct);
        if (payment is null)
        {
            return NotFound();
        }

        var booking = await bookings.GetForPaymentAsync(payment.DriverId, payment.BookingId, ct);
        // The time left of the hold, as the pay page shows it (0 when the booking isn't waiting for payment any more).
        var left = booking?.PaymentDueUtc is { } due ? (int)Math.Max(0, (due - time.GetUtcNow().UtcDateTime).TotalSeconds) : 0;
        return Results.Ok(new SimulatorOrderDto(payment.AmountMillimes, booking?.ParkingName ?? "", $"{PaymentsModule.BasePath}/return?paymentId={payment.Id:D}", left));
    }

    private static async Task<IResult> SimulatorPayAsync(
        string orderId, SimulatorPayRequest? request, ICurrentUser user, PaymentsDbContext db, CancellationToken ct)
    {
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.GatewayOrderId == orderId && p.DriverId == user.UserId!.Value, ct);
        if (payment is null || request is null)
        {
            return NotFound();
        }

        if (payment.State != PaymentState.Started)
        {
            return Results.Problem(statusCode: StatusCodes.Status409Conflict, type: PaymentProblemTypes.PaymentNotPending);
        }

        payment.SimulatedOutcome = request.Decline ? SimulatedOutcome.Declined : SimulatedOutcome.Paid;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>US4 (T039): the Driver's payments, newest first.</summary>
    private static async Task<IResult> MineAsync(int? page, ICurrentUser user, ReceiptService receipts, CancellationToken ct) =>
        Results.Ok(await receipts.GetMineAsync(user.UserId!.Value, page ?? 1, ct));

    /// <summary>US4 (T039): the receipt of a successful payment; another Driver's or an unsuccessful one is <c>404</c>.</summary>
    private static async Task<IResult> ReceiptAsync(Guid paymentId, ICurrentUser user, ReceiptService receipts, CancellationToken ct) =>
        await receipts.GetReceiptAsync(user.UserId!.Value, paymentId, ct) is { } receipt ? Results.Ok(receipt) : NotFound();

    private static IResult Problem(StartResult result) =>
        result.Status == StatusCodes.Status404NotFound ? NotFound() : Results.Problem(statusCode: result.Status, type: result.Problem);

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
