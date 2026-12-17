using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Payments.Checkout;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Pricing;

/// <summary>
/// M3's <see cref="IBookingPayments"/> (005 contracts/services.md). This story (US2, T020) gives the price part
/// for M2's lists: the amount fixed in <c>BookingCharges</c>, no payment yet. US3/US4 add the payment state and
/// reference from <c>Payments</c>, and US5 the refund on cancel (T044); until then a cancellation changes nothing.
/// </summary>
public sealed class BookingPayments(PaymentsDbContext db, RefundService refunds, TimeProvider time, ILogger<BookingPayments> logger) : IBookingPayments
{
    public async Task<IReadOnlyDictionary<Guid, BookingPaymentInfo>> GetAsync(
        IReadOnlyCollection<Guid> bookingIds, CancellationToken ct = default)
    {
        if (bookingIds.Count == 0)
        {
            return new Dictionary<Guid, BookingPaymentInfo>();
        }

        var ids = bookingIds.Distinct().ToList();
        var charges = await db.BookingCharges.AsNoTracking()
            .Where(c => ids.Contains(c.BookingId))
            .Select(c => new { c.BookingId, c.AmountMillimes })
            .ToListAsync(ct);

        // The booking's successful payment, if any (a refused attempt shows nothing; a duplicate or late success
        // is refunded and the booking's own payment, when there is one, comes first).
        var paid = (await db.Payments.AsNoTracking()
                .Where(p => ids.Contains(p.BookingId) && p.State == PaymentState.Succeeded)
                .Select(p => new { p.BookingId, p.Reference, p.RefundState, p.RefundReason, p.SettledAt })
                .ToListAsync(ct))
            .GroupBy(p => p.BookingId)
            .ToDictionary(g => g.Key, g => g.OrderBy(p => p.RefundReason is null ? 0 : 1).ThenByDescending(p => p.SettledAt).First());

        return charges.ToDictionary(c => c.BookingId, c => paid.TryGetValue(c.BookingId, out var p)
            ? new BookingPaymentInfo(c.AmountMillimes, p.Reference, p.RefundState switch
            {
                RefundState.Requested => PaymentDisplayState.RefundInProgress,
                RefundState.Refunded => PaymentDisplayState.Refunded,
                _ => PaymentDisplayState.Paid,
            })
            : new BookingPaymentInfo(c.AmountMillimes, null, PaymentDisplayState.None));
    }

    /// <summary>
    /// Applies the refund rule to the booking's live successful payment (US5, T044; FR-030–FR-033): one conditional
    /// update asks for the refund (so a payment is refunded once), then the gateway is tried at once; if it fails the
    /// cancellation stands and the sweep retries. Never throws into M2's cancel.
    /// </summary>
    public async Task<RefundOutcome> OnCancelledAsync(Guid bookingId, CancelledBy by, DateTime startUtc, CancellationToken ct = default)
    {
        try
        {
            var outcome = await PreviewCancelAsync(bookingId, by, startUtc, ct);
            if (outcome == RefundOutcome.Full)
            {
                var paymentId = await LivePaymentAsync(bookingId, ct);
                if (paymentId is { } id)
                {
                    await refunds.RequestAsync(id, by == CancelledBy.Owner ? RefundReason.Owner : RefundReason.Driver, ct);
                }
            }

            return outcome;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "The refund of booking {BookingId} could not be requested.", bookingId);
            return RefundOutcome.None;
        }
    }

    public async Task<RefundOutcome> PreviewCancelAsync(Guid bookingId, CancelledBy by, DateTime startUtc, CancellationToken ct = default) =>
        await LivePaymentAsync(bookingId, ct) is null
            ? RefundOutcome.None // nothing paid, nothing to give back
            : RefundRules.Decide(by, startUtc, time.GetUtcNow().UtcDateTime);

    /// <summary>The booking's successful payment that is not refunded or being refunded yet.</summary>
    private async Task<Guid?> LivePaymentAsync(Guid bookingId, CancellationToken ct) =>
        await db.Payments.AsNoTracking()
            .Where(p => p.BookingId == bookingId && p.State == PaymentState.Succeeded && p.RefundState == RefundState.None)
            .Select(p => (Guid?)p.Id)
            .FirstOrDefaultAsync(ct);
}
