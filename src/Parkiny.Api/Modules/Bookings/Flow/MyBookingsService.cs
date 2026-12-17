using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Bookings.Qr;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Bookings.Flow;

/// <summary>What happened to a Driver's cancel request.</summary>
public enum DriverCancelOutcome
{
    Cancelled,
    NotFound,
    NotCancellable,
}

/// <summary>
/// « Mes réservations » (004 US3; FR-016, FR-017; research.md R7): a Driver's own bookings only, statuses
/// derived from the server's "now", and cancelling an upcoming booking. 005 (FR-009, FR-010): each booking
/// carries the price M3 fixed when it was made (<see cref="IBookingPayments"/>).
/// </summary>
public sealed class MyBookingsService(BookingsDbContext db, IParkingDirectory directory, IBookingPayments payments, TimeProvider time)
{
    /// <summary>Past bookings shown at most (most recent first).</summary>
    public const int MaxPast = 50;

    /// <summary>Upcoming soonest first, current by start, past most recent first.</summary>
    public async Task<MyBookings> GetMineAsync(Guid driverId, CancellationToken ct = default)
    {
        var nowUtc = time.GetUtcNow().UtcDateTime;
        var active = await db.Bookings.AsNoTracking()
            .Where(b => b.DriverId == driverId && b.Status != BookingState.Cancelled && b.Status != BookingState.Expired && b.EndUtc > nowUtc)
            .OrderBy(b => b.StartUtc)
            .ToListAsync(ct);
        var past = await db.Bookings.AsNoTracking()
            .Where(b => b.DriverId == driverId && (b.Status == BookingState.Cancelled || b.Status == BookingState.Expired || b.EndUtc <= nowUtc))
            .OrderByDescending(b => b.StartUtc)
            .Take(MaxPast)
            .ToListAsync(ct);

        var dtos = await ToDtosAsync([.. active, .. past], nowUtc, ct);
        return new MyBookings(
            dtos.Where(d => BookingRules.GroupOf(d.Status) == MyBookingsGroup.Upcoming).ToList(),
            dtos.Where(d => BookingRules.GroupOf(d.Status) == MyBookingsGroup.Current).ToList(),
            dtos.Where(d => BookingRules.GroupOf(d.Status) == MyBookingsGroup.Past).ToList());
    }

    /// <summary>
    /// One of the Driver's bookings; null when it doesn't exist or is someone else's. With
    /// <paramref name="withQr"/> (the detail page) it carries its QR code as SVG (FR-014, P-0101).
    /// </summary>
    public async Task<BookingDto?> GetAsync(Guid driverId, Guid bookingId, CancellationToken ct = default, bool withQr = false)
    {
        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bookingId && b.DriverId == driverId, ct);
        if (booking is null)
        {
            return null;
        }

        var dto = (await ToDtosAsync([booking], time.GetUtcNow().UtcDateTime, ct))[0];
        // No QR while the booking awaits payment (FR-016): it can't be checked in.
        return withQr && dto.Status != BookingStatus.AwaitingPayment ? dto with { QrSvg = QrImage.Svg(booking.Code) } : dto;
    }

    /// <summary>
    /// Cancels an upcoming booking (FR-017). One conditional update, so a booking that started, was
    /// checked in or cancelled meanwhile is refused; the space is free again at once (FR-004).
    /// </summary>
    public async Task<(DriverCancelOutcome Outcome, BookingDto? Booking)> CancelAsync(Guid driverId, Guid bookingId, CancellationToken ct = default)
    {
        var now = time.GetUtcNow();
        var nowUtc = now.UtcDateTime;
        var changed = await db.Bookings
            .Where(b => b.Id == bookingId && b.DriverId == driverId
                && ((b.Status == BookingState.Confirmed && b.StartUtc > nowUtc) || b.Status == BookingState.Pending)) // 005: a held booking can always be given up
            .ExecuteUpdateAsync(
                s => s.SetProperty(b => b.Status, BookingState.Cancelled)
                    .SetProperty(b => b.CancelledBy, CancelledBy.Driver)
                    .SetProperty(b => b.CancelledAt, now),
                ct);

        var refund = RefundOutcome.None;
        if (changed == 1)
        {
            // After the commit (FR-033): the refund is M3's, a failure there never undoes the cancellation.
            var start = await db.Bookings.AsNoTracking().Where(b => b.Id == bookingId).Select(b => b.StartUtc).FirstAsync(ct);
            refund = await payments.OnCancelledAsync(bookingId, CancelledBy.Driver, start, ct);
        }

        var booking = await GetAsync(driverId, bookingId, ct);
        return booking is null ? (DriverCancelOutcome.NotFound, null)
            : changed == 1 ? (DriverCancelOutcome.Cancelled, booking with { Refund = refund })
            : (DriverCancelOutcome.NotCancellable, booking);
    }

    /// <summary>
    /// What cancelling would do to the money, for the dialog (FR-030): null when the booking isn't the Driver's,
    /// <c>NotCancellable</c> through <paramref name="cancellable"/> when it can't be cancelled any more.
    /// </summary>
    public async Task<(RefundOutcome? Refund, bool Cancellable)> PreviewCancelAsync(Guid driverId, Guid bookingId, CancellationToken ct = default)
    {
        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bookingId && b.DriverId == driverId, ct);
        if (booking is null)
        {
            return (null, false);
        }

        var nowUtc = time.GetUtcNow().UtcDateTime;
        var cancellable = (booking.Status == BookingState.Confirmed && booking.StartUtc > nowUtc) || booking.Status == BookingState.Pending;
        return (cancellable ? await payments.PreviewCancelAsync(bookingId, CancelledBy.Driver, booking.StartUtc, ct) : RefundOutcome.None, cancellable);
    }

    /// <summary>Booking rows → the Driver's view, with each parking's name and address from M1 (archived included).</summary>
    public async Task<List<BookingDto>> ToDtosAsync(IReadOnlyList<Booking> bookings, DateTime nowUtc, CancellationToken ct)
    {
        var parkings = new Dictionary<Guid, BookingParking>();
        foreach (var id in bookings.Select(b => b.ParkingId).Distinct())
        {
            var reference = await directory.FindAsync(id, ct);
            parkings[id] = new BookingParking(id, reference?.Name ?? "", reference?.Address ?? "");
        }

        var facts = await payments.GetAsync(bookings.Select(b => b.Id).ToList(), ct);
        return bookings.Select(b => ToDto(b, parkings[b.ParkingId], nowUtc, facts.GetValueOrDefault(b.Id))).ToList();
    }

    /// <summary>
    /// A booking as its Driver sees it. <paramref name="payment"/> is what M3 knows (null: no price stored,
    /// then the placeholder note and no amount).
    /// </summary>
    public static BookingDto ToDto(Booking b, BookingParking parking, DateTime nowUtc, BookingPaymentInfo? payment = null) => new(
        b.Id,
        CheckInCode.Display(b.Code),
        parking,
        b.LevelName,
        b.SpaceCode,
        b.SpaceType,
        b.Plate,
        TunisTime.FormatUtc(b.StartUtc),
        TunisTime.FormatUtc(b.EndUtc),
        b.StartUtc,
        b.EndUtc,
        BookingRules.StatusAt(b.Status, b.StartUtc, b.EndUtc, nowUtc),
        b.CancelledBy,
        b.CancelledBy == CancelledBy.Owner ? b.CancelReason : null,
        b.CheckedInAt,
        payment is null ? PriceNote.SetByM3 : PriceNote.Price,
        PriceMillimes: payment?.AmountMillimes,
        PaymentDueUtc: b.Status == BookingState.Pending ? b.PaymentDueUtc : null,
        Payment: payment?.Payment ?? PaymentDisplayState.None,
        PaymentReference: payment?.PaymentReference);
}
