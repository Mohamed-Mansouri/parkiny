using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Api.Modules.Payments.Gateways;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Checkout;

/// <summary>What <see cref="PaymentService.StartAsync"/> or <see cref="PaymentService.GetPayPageAsync"/> did.</summary>
public sealed record StartResult(StartPaymentResponse? Started = null, PayPageDto? Page = null, string? Problem = null, int Status = 0);

/// <summary>Where a payment stands after the gateway was asked (<see cref="PaymentService.SettleAsync"/>).</summary>
public enum SettleOutcome
{
    /// <summary>No such payment.</summary>
    NotFound,

    /// <summary>Paid: the booking is confirmed.</summary>
    Paid,

    /// <summary>Refused or abandoned: the Driver can try again while the hold lasts.</summary>
    Declined,

    /// <summary>Paid too late: refunded (<c>RefundReason = Late</c>).</summary>
    LateRefunded,

    /// <summary>Paid for a booking cancelled meanwhile: refunded.</summary>
    CancelledRefunded,

    /// <summary>A second success for a booking already paid: refunded.</summary>
    DuplicateRefunded,

    /// <summary>The gateway can't tell yet (or the amount didn't match): nothing changed, asked again later.</summary>
    Unsettled,
}

/// <summary>
/// The payment of a booking (005 US3; FR-012–FR-015, FR-021, FR-022; research.md R5, Q2). The browser's return
/// is never trusted: <see cref="SettleAsync"/> asks the gateway what happened, for the Driver's return and for
/// the sweep alike, and every state change is one conditional update so a repeated or racing call changes
/// nothing twice. The booking itself is only changed through <see cref="IBookingStates"/> (M2 owns it).
/// </summary>
public sealed class PaymentService(
    PaymentsDbContext db,
    IBookingStates bookings,
    IPaymentGateway gateway,
    RefundService refunds,
    IOptions<PaymentsOptions> options,
    TimeProvider time,
    ILogger<PaymentService> logger)
{
    private const string Base32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const int ReferenceAttempts = 5;

    /// <summary>How long after the hold the gateway's page can still be paid (research.md R5).</summary>
    public static readonly TimeSpan GatewayPageLife = TimeSpan.FromMinutes(10);

    private TimeSpan Hold => TimeSpan.FromMinutes(options.Value.HoldMinutes);

    /// <summary>The payment page of a pending booking, or why there is none.</summary>
    public async Task<StartResult> GetPayPageAsync(Guid driverId, Guid bookingId, CancellationToken ct = default)
    {
        var check = await CheckPayableAsync(driverId, bookingId, ct);
        if (check.Result is not null)
        {
            return check.Result;
        }

        var (booking, charge) = (check.Booking!, check.Charge!);
        var last = await db.Payments.AsNoTracking()
            .Where(p => p.BookingId == bookingId)
            .OrderByDescending(p => p.StartedAt)
            .Select(p => new PaymentAttemptDto(p.Id, p.State, p.StartedAt))
            .FirstOrDefaultAsync(ct);
        var due = booking.PaymentDueUtc!.Value;
        var left = (int)Math.Max(0, (due - time.GetUtcNow().UtcDateTime).TotalSeconds);
        var page = new PayPageDto(
            booking.Id,
            booking.ParkingName,
            TunisTime.FormatUtc(booking.StartUtc) + " → " + TunisTime.FormatUtc(booking.EndUtc),
            charge.AmountMillimes,
            DateTime.SpecifyKind(due, DateTimeKind.Utc),
            left,
            last);
        return new StartResult(Page: page);
    }

    /// <summary>
    /// Registers a new payment at the gateway for a pending booking (a refused attempt is a row of its own, so
    /// a retry is a new row). The gateway being down or refusing leaves the booking pending and no payment row.
    /// </summary>
    public async Task<StartResult> StartAsync(Guid driverId, Guid bookingId, string? language, Uri baseUri, CancellationToken ct = default)
    {
        var check = await CheckPayableAsync(driverId, bookingId, ct);
        if (check.Result is not null)
        {
            return check.Result;
        }

        var charge = check.Charge!;
        var payment = new Payment
        {
            Id = Guid.NewGuid(),
            Reference = NewReference(),
            BookingId = bookingId,
            DriverId = driverId,
            ParkingId = charge.ParkingId,
            AmountMillimes = charge.AmountMillimes,
            Provider = gateway.Provider,
            State = PaymentState.Started,
            StartedAt = time.GetUtcNow(),
        };

        db.Payments.Add(payment);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.SaveChangesAsync(ct);
                break;
            }
            catch (DbUpdateException e) when (attempt < ReferenceAttempts && e.InnerException is SqlException { Number: 2601 or 2627 })
            {
                payment.Reference = NewReference(); // the reference was already used (45 random bits: very rare)
            }
        }

        var returnUrl = new Uri(baseUri, $"{PaymentsModule.BasePath}/return?paymentId={payment.Id:D}");
        GatewayRegistration registration;
        try
        {
            registration = await gateway.RegisterAsync(
                new GatewayOrder(payment.Id, payment.AmountMillimes, returnUrl, returnUrl, language == "en" ? "en" : "fr"), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "Registering payment {PaymentId} failed unexpectedly.", payment.Id);
            registration = new GatewayRegistration(false, null, null, GatewayErrors.Unavailable);
        }

        if (!registration.Ok || registration.OrderId is null || registration.FormUrl is null)
        {
            // Nothing was paid or even opened: the attempt leaves no trace, the booking stays pending.
            await db.Payments.Where(p => p.Id == payment.Id).ExecuteDeleteAsync(CancellationToken.None);
            return registration.ErrorCode is null or GatewayErrors.Unavailable
                ? new StartResult(Problem: PaymentProblemTypes.GatewayUnavailable, Status: StatusCodes.Status503ServiceUnavailable)
                : new StartResult(Problem: PaymentProblemTypes.GatewayRefused, Status: StatusCodes.Status502BadGateway);
        }

        await db.Payments.Where(p => p.Id == payment.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.GatewayOrderId, registration.OrderId), ct);
        return new StartResult(new StartPaymentResponse(payment.Id, registration.FormUrl.ToString()));
    }

    /// <summary>
    /// Asks the gateway what happened to a started payment and applies it (once). <paramref name="fromReturn"/>:
    /// the Driver came back, so « not paid » means abandoned or refused; in the sweep it only means « not yet »
    /// until the gateway page can no longer be paid (<see cref="GatewayPageLife"/> after the hold).
    /// </summary>
    public async Task<SettleOutcome> SettleAsync(Guid paymentId, bool fromReturn, CancellationToken ct = default)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == paymentId, ct);
        if (payment is null)
        {
            return SettleOutcome.NotFound;
        }

        if (payment.State != PaymentState.Started)
        {
            return OutcomeOf(payment);
        }

        var now = time.GetUtcNow();
        if (payment.GatewayOrderId is null)
        {
            // The app stopped between the row and the registration: nothing can ever be paid.
            return await DeclineAsync(payment, ct);
        }

        var status = await gateway.GetStatusAsync(payment.GatewayOrderId, ct);
        switch (status.State)
        {
            case GatewayOrderState.Paid:
                if (status.AmountMillimes is { } paid && paid != payment.AmountMillimes)
                {
                    // Never confirm a booking for another amount: leave it started, an administrator can look.
                    logger.LogError("Payment {PaymentId}: the gateway says {Paid} millimes, expected {Expected}.", payment.Id, paid, payment.AmountMillimes);
                    return SettleOutcome.Unsettled;
                }

                return await ApplyPaidAsync(payment, ct);

            case GatewayOrderState.Declined:
                return await DeclineAsync(payment, ct);

            case GatewayOrderState.NotPaid:
                return fromReturn || now >= payment.StartedAt + Hold + GatewayPageLife
                    ? await DeclineAsync(payment, ct)
                    : SettleOutcome.Unsettled;

            default:
                return SettleOutcome.Unsettled; // unknown or unreachable: asked again later
        }
    }

    /// <summary>The payment's own state as an outcome (a repeated return shows the same answer).</summary>
    private static SettleOutcome OutcomeOf(Payment p) => p switch
    {
        { State: PaymentState.Declined } => SettleOutcome.Declined,
        { State: PaymentState.Succeeded, RefundReason: RefundReason.Late } => SettleOutcome.LateRefunded,
        { State: PaymentState.Succeeded, RefundReason: RefundReason.Cancelled } => SettleOutcome.CancelledRefunded,
        { State: PaymentState.Succeeded, RefundReason: RefundReason.Duplicate } => SettleOutcome.DuplicateRefunded,
        { State: PaymentState.Succeeded } => SettleOutcome.Paid,
        _ => SettleOutcome.Unsettled,
    };

    private async Task<SettleOutcome> DeclineAsync(Payment payment, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await db.Payments
            .Where(p => p.Id == payment.Id && p.State == PaymentState.Started)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.State, PaymentState.Declined).SetProperty(p => p.SettledAt, now), ct);
        return SettleOutcome.Declined;
    }

    /// <summary>
    /// The gateway confirmed the money. The payment is claimed first (one conditional update, so a racing
    /// return and sweep settle it once), then the booking is confirmed if it can still be; otherwise the
    /// money is given back in full (Q2): the booking was cancelled, expired, or already paid.
    /// </summary>
    private async Task<SettleOutcome> ApplyPaidAsync(Payment payment, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var booking = await bookings.GetForPaymentAsync(payment.DriverId, payment.BookingId, ct);
        var refundReason = booking switch
        {
            null => RefundReason.Late,
            { State: BookingState.Cancelled } => RefundReason.Cancelled,
            { State: BookingState.Pending } when booking.PaymentDueUtc > now.UtcDateTime => (RefundReason?)null,
            { State: BookingState.Pending or BookingState.Expired } => RefundReason.Late,
            _ => RefundReason.Duplicate, // confirmed, checked in: already paid by another attempt
        };

        if (refundReason is null && await HasLiveSuccessAsync(payment, ct))
        {
            refundReason = RefundReason.Duplicate;
        }

        if (refundReason is { } reason)
        {
            return await ClaimForRefundAsync(payment, reason, ct);
        }

        // Claim it as a live success; the unique index refuses a second one for the same booking.
        try
        {
            var claimed = await db.Payments
                .Where(p => p.Id == payment.Id && p.State == PaymentState.Started)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.State, PaymentState.Succeeded).SetProperty(p => p.SettledAt, now), ct);
            if (claimed == 0)
            {
                return OutcomeOf((await db.Payments.AsNoTracking().FirstAsync(p => p.Id == payment.Id, ct)));
            }
        }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return await ClaimForRefundAsync(payment, RefundReason.Duplicate, ct);
        }
        catch (SqlException e) when (e.Number is 2601 or 2627)
        {
            return await ClaimForRefundAsync(payment, RefundReason.Duplicate, ct);
        }

        if (await bookings.MarkPaidAsync(payment.BookingId, ct))
        {
            return SettleOutcome.Paid;
        }

        // The hold ran out, or the booking was cancelled, between the check and now.
        var after = await bookings.GetForPaymentAsync(payment.DriverId, payment.BookingId, ct);
        var late = after?.State == BookingState.Cancelled ? RefundReason.Cancelled : after?.State is BookingState.Confirmed or BookingState.CheckedIn ? RefundReason.Duplicate : RefundReason.Late;
        await refunds.RequestAsync(payment.Id, late, ct);
        return OutcomeFor(late);
    }

    /// <summary>A success for a booking that can't take it: stored as <c>Succeeded</c> with the refund requested, in one update.</summary>
    private async Task<SettleOutcome> ClaimForRefundAsync(Payment payment, RefundReason reason, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var claimed = await db.Payments
            .Where(p => p.Id == payment.Id && p.State == PaymentState.Started)
            .ExecuteUpdateAsync(
                s => s.SetProperty(p => p.State, PaymentState.Succeeded)
                    .SetProperty(p => p.SettledAt, now)
                    .SetProperty(p => p.RefundState, RefundState.Requested)
                    .SetProperty(p => p.RefundReason, reason)
                    .SetProperty(p => p.RefundRequestedAt, now)
                    .SetProperty(p => p.RefundNextTryAt, now),
                ct);
        if (claimed == 1)
        {
            await refunds.TryAsync(payment.Id, ct);
        }

        return OutcomeFor(reason);
    }

    private static SettleOutcome OutcomeFor(RefundReason reason) => reason switch
    {
        RefundReason.Cancelled => SettleOutcome.CancelledRefunded,
        RefundReason.Duplicate => SettleOutcome.DuplicateRefunded,
        _ => SettleOutcome.LateRefunded,
    };

    private Task<bool> HasLiveSuccessAsync(Payment payment, CancellationToken ct) =>
        db.Payments.AnyAsync(
            p => p.BookingId == payment.BookingId && p.Id != payment.Id && p.State == PaymentState.Succeeded && p.RefundState == RefundState.None, ct);

    /// <summary>A payable booking: the Driver's own, pending, in time, with a price.</summary>
    private async Task<(StartResult? Result, PayableBooking? Booking, Data.BookingCharge? Charge)> CheckPayableAsync(
        Guid driverId, Guid bookingId, CancellationToken ct)
    {
        var booking = await bookings.GetForPaymentAsync(driverId, bookingId, ct);
        if (booking is null)
        {
            return (new StartResult(Problem: Shared.Core.ProblemTypes.NotFound, Status: StatusCodes.Status404NotFound), null, null);
        }

        var nowUtc = time.GetUtcNow().UtcDateTime;
        if (booking.State == BookingState.Expired || (booking.State == BookingState.Pending && booking.PaymentDueUtc <= nowUtc))
        {
            return (Conflict(PaymentProblemTypes.HoldExpired), null, null);
        }

        if (booking.State != BookingState.Pending)
        {
            return (Conflict(PaymentProblemTypes.PaymentNotPending), null, null);
        }

        var charge = await db.BookingCharges.AsNoTracking().FirstOrDefaultAsync(c => c.BookingId == bookingId, ct);
        return charge is null ? (Conflict(PaymentProblemTypes.ChargeMissing), null, null) : (null, booking, charge);
    }

    private static StartResult Conflict(string problem) => new(Problem: problem, Status: StatusCodes.Status409Conflict);

    /// <summary><c>PK-</c> and 9 random base-32 characters (data-model.md <c>Payments.Reference</c>).</summary>
    public static string NewReference()
    {
        Span<char> chars = stackalloc char[Payment.ReferenceLength - Payment.ReferencePrefix.Length];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = Base32[RandomNumberGenerator.GetInt32(Base32.Length)];
        }

        return Payment.ReferencePrefix + new string(chars);
    }
}
