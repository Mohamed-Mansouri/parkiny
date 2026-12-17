using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings.Contracts;

/// <summary>
/// The booking facts and state changes M3's payment flow needs (005 contracts/services.md "Service owned by
/// M2"; decision D5). M2 keeps owning the booking: M3 changes states only through this service.
/// </summary>
public interface IBookingStates
{
    /// <summary>The booking as payment needs it; null if unknown or not this Driver's.</summary>
    Task<PayableBooking?> GetForPaymentAsync(Guid driverId, Guid bookingId, CancellationToken ct = default);

    /// <summary>Pending → Confirmed if still pending and before its payment deadline; false otherwise (late, cancelled, paid).</summary>
    Task<bool> MarkPaidAsync(Guid bookingId, CancellationToken ct = default);

    /// <summary>Pending with a payment deadline at or before now → Expired. Returns how many.</summary>
    Task<int> ExpireDueAsync(CancellationToken ct = default);

    /// <summary>What the receipt shows (any booking, archived parkings and removed spaces included); null if unknown.</summary>
    Task<ReceiptBooking?> GetForReceiptAsync(Guid bookingId, CancellationToken ct = default);
}

public sealed record PayableBooking(
    Guid Id, Guid DriverId, Guid ParkingId, string ParkingName, BookingState State, DateTime? PaymentDueUtc, DateTime StartUtc, DateTime EndUtc);

public sealed record ReceiptBooking(
    Guid Id, Guid DriverId, string ParkingName, string ParkingAddress, string LevelName, string SpaceCode, string Plate,
    string StartLocal, string EndLocal, BookingStatus Status);

/// <summary>M2's <see cref="IBookingStates"/>: conditional updates, so a late or repeated call changes nothing.</summary>
public sealed class BookingStates(BookingsDbContext db, IParkingDirectory directory, TimeProvider time) : IBookingStates
{
    public async Task<PayableBooking?> GetForPaymentAsync(Guid driverId, Guid bookingId, CancellationToken ct = default)
    {
        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bookingId && b.DriverId == driverId, ct);
        if (booking is null)
        {
            return null;
        }

        var parking = await directory.FindAsync(booking.ParkingId, ct);
        return new PayableBooking(
            booking.Id, booking.DriverId, booking.ParkingId, parking?.Name ?? "", booking.Status, booking.PaymentDueUtc,
            booking.StartUtc, booking.EndUtc);
    }

    public async Task<bool> MarkPaidAsync(Guid bookingId, CancellationToken ct = default)
    {
        var nowUtc = time.GetUtcNow().UtcDateTime;
        var changed = await db.Bookings
            .Where(b => b.Id == bookingId && b.Status == BookingState.Pending && b.PaymentDueUtc > nowUtc)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, BookingState.Confirmed), ct);
        return changed == 1;
    }

    public Task<int> ExpireDueAsync(CancellationToken ct = default)
    {
        var nowUtc = time.GetUtcNow().UtcDateTime;
        return db.Bookings
            .Where(b => b.Status == BookingState.Pending && b.PaymentDueUtc <= nowUtc)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, BookingState.Expired), ct);
    }

    public async Task<ReceiptBooking?> GetForReceiptAsync(Guid bookingId, CancellationToken ct = default)
    {
        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null)
        {
            return null;
        }

        var parking = await directory.FindAsync(booking.ParkingId, ct);
        return new ReceiptBooking(
            booking.Id,
            booking.DriverId,
            parking?.Name ?? "",
            parking?.Address ?? "",
            booking.LevelName,
            booking.SpaceCode,
            booking.Plate,
            TunisTime.FormatUtc(booking.StartUtc),
            TunisTime.FormatUtc(booking.EndUtc),
            BookingRules.StatusAt(booking.Status, booking.StartUtc, booking.EndUtc, time.GetUtcNow().UtcDateTime));
    }
}
