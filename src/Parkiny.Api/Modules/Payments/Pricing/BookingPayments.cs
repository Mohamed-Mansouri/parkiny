using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Payments.Pricing;

/// <summary>
/// M3's <see cref="IBookingPayments"/> (005 contracts/services.md). This story (US2, T020) gives the price part
/// for M2's lists: the amount fixed in <c>BookingCharges</c>, no payment yet. US3/US4 add the payment state and
/// reference from <c>Payments</c>, and US5 the refund on cancel (T044); until then a cancellation changes nothing.
/// </summary>
public sealed class BookingPayments(PaymentsDbContext db) : IBookingPayments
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

        return charges.ToDictionary(c => c.BookingId, c => new BookingPaymentInfo(c.AmountMillimes, null, PaymentDisplayState.None));
    }

    public Task OnCancelledAsync(Guid bookingId, CancelledBy by, DateTime startUtc, CancellationToken ct = default) =>
        Task.CompletedTask; // the refund rule comes with US5 (T044)
}
