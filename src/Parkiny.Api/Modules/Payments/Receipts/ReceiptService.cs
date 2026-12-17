using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Receipts;

/// <summary>
/// Receipts and « Mes paiements » (005 US4; FR-026–FR-029, FR-034). A Driver only reads their own payments: a
/// payment of someone else, or one that did not succeed (started, declined), is simply not found. The booking's
/// facts come from M2 through <see cref="IBookingStates.GetForReceiptAsync"/> (archived parkings and removed
/// spaces included), the parking name of the list from M1's directory.
/// </summary>
public sealed class ReceiptService(PaymentsDbContext db, IBookingStates bookings, IParkingDirectory directory)
{
    /// <summary>Payments per page of « Mes paiements ».</summary>
    public const int PageSize = 50;

    /// <summary>The receipt of a successful payment of this Driver; null otherwise (404).</summary>
    public async Task<ReceiptDto?> GetReceiptAsync(Guid driverId, Guid paymentId, CancellationToken ct = default)
    {
        var payment = await db.Payments.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == paymentId && p.DriverId == driverId && p.State == PaymentState.Succeeded, ct);
        if (payment is null || await bookings.GetForReceiptAsync(payment.BookingId, ct) is not { } booking)
        {
            return null;
        }

        var refund = payment.RefundState == RefundState.None
            ? null
            : new ReceiptRefundDto(payment.AmountMillimes, payment.RefundedAt, payment.RefundState == RefundState.Requested);
        return new ReceiptDto(
            payment.Reference,
            booking.ParkingName,
            booking.ParkingAddress,
            booking.LevelName,
            booking.SpaceCode,
            booking.StartLocal + " → " + booking.EndLocal,
            booking.Plate,
            payment.AmountMillimes,
            payment.SettledAt ?? payment.StartedAt,
            payment.State,
            refund);
    }

    /// <summary>The Driver's payments, newest first, 50 per page (<paramref name="page"/> starts at 1).</summary>
    public async Task<IReadOnlyList<MyPaymentDto>> GetMineAsync(Guid driverId, int page, CancellationToken ct = default)
    {
        var rows = await db.Payments.AsNoTracking()
            .Where(p => p.DriverId == driverId)
            .OrderByDescending(p => p.StartedAt).ThenByDescending(p => p.Id)
            .Skip((Math.Max(page, 1) - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(ct);

        var names = new Dictionary<Guid, string>();
        foreach (var id in rows.Select(p => p.ParkingId).Distinct())
        {
            names[id] = (await directory.FindAsync(id, ct))?.Name ?? "";
        }

        return rows.Select(p => new MyPaymentDto(
            p.Id,
            p.Reference,
            p.BookingId,
            names[p.ParkingId],
            p.AmountMillimes,
            p.State,
            p.RefundState switch
            {
                RefundState.Requested => RefundDisplay.InProgress,
                RefundState.Refunded => RefundDisplay.Refunded,
                _ => RefundDisplay.None,
            },
            p.SettledAt)).ToList();
    }
}
