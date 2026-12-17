using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Core.Users;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Bookings.Owner;

/// <summary>What a check-in request did (null booking: not found, or not this Owner's parking).</summary>
public sealed record CheckInResult(OwnerBookingDto? Booking, CheckInState State);

/// <summary>
/// The « Scanner » (004 US4, FR-018–FR-020): only the Owner of the booking's parking finds it, by the
/// scanned text (<c>PARKINY:</c> prefix) or the typed code. Check-in is open from 15 minutes before the
/// start until the end (server time), once, never for a cancelled booking, and never for a suspended
/// Driver (spec edge case; the Owner still sees the booking). Another Owner's booking is "not found".
/// </summary>
public sealed class CheckInService(BookingsDbContext db, IParkingDirectory directory, ICoreUserService users, TimeProvider time)
{
    /// <summary>Check-in opens this long before the start (FR-020).</summary>
    public static readonly TimeSpan OpensBefore = TimeSpan.FromMinutes(15);

    /// <summary>The check-in state of a booking now, in the order the rules are checked.</summary>
    public static CheckInState StateOf(Booking b, bool driverSuspended, DateTime nowUtc) =>
        b.Status == BookingState.Cancelled ? CheckInState.Cancelled
        : b.Status == BookingState.CheckedIn ? CheckInState.Already
        : b.Status == BookingState.Expired ? CheckInState.Expired // 005 (FR-016)
        : b.Status == BookingState.Pending ? CheckInState.Unpaid
        : nowUtc < b.StartUtc - OpensBefore ? CheckInState.TooEarly
        : nowUtc >= b.EndUtc ? CheckInState.Ended
        : driverSuspended ? CheckInState.DriverSuspended
        : CheckInState.Open;

    /// <summary>The problem code of a state that refuses check-in; null for <see cref="CheckInState.Open"/>.</summary>
    public static string? ProblemOf(CheckInState state) => state switch
    {
        CheckInState.TooEarly => BookingProblemTypes.CheckInNotOpen,
        CheckInState.Ended => BookingProblemTypes.CheckInClosed,
        CheckInState.Already => BookingProblemTypes.AlreadyCheckedIn,
        CheckInState.Cancelled => BookingProblemTypes.BookingCancelled,
        CheckInState.DriverSuspended => BookingProblemTypes.DriverSuspended,
        CheckInState.Unpaid => PaymentProblemTypes.BookingUnpaid,
        CheckInState.Expired => PaymentProblemTypes.BookingExpired,
        _ => null,
    };

    /// <summary>The booking of a scanned or typed code with its check-in state; null when not found or not the Owner's.</summary>
    public async Task<CheckInResult?> LookupAsync(Guid ownerId, string? input, CancellationToken ct = default)
    {
        var booking = await FindAsync(ownerId, input, ct);
        return booking is null ? null : await DescribeAsync(booking, ct);
    }

    /// <summary>Marks the arrival when the state is <see cref="CheckInState.Open"/>; otherwise returns the refusing state, changing nothing.</summary>
    public async Task<CheckInResult?> CheckInAsync(Guid ownerId, string? input, CancellationToken ct = default) =>
        await FindAsync(ownerId, input, ct) is { } booking ? await MarkAsync(ownerId, booking, ct) : null;

    /// <summary>The same from the day view, by booking id (US5 « Marquer l'arrivée »).</summary>
    public async Task<CheckInResult?> CheckInByIdAsync(Guid ownerId, Guid bookingId, CancellationToken ct = default)
    {
        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null || (await directory.FindAsync(booking.ParkingId, ct))?.OwnerId != ownerId)
        {
            return null;
        }

        return await MarkAsync(ownerId, booking, ct);
    }

    private async Task<CheckInResult> MarkAsync(Guid ownerId, Booking booking, CancellationToken ct)
    {
        var current = await DescribeAsync(booking, ct);
        if (current.State != CheckInState.Open)
        {
            return current;
        }

        // One conditional update: a second scan, a cancel or the end in between makes it change nothing.
        var now = time.GetUtcNow();
        var nowUtc = now.UtcDateTime;
        var opensFrom = nowUtc + OpensBefore; // StartUtc - 15 min <= now  ⇔  StartUtc <= now + 15 min
        var changed = await db.Bookings
            .Where(b => b.Id == booking.Id && b.Status == BookingState.Confirmed && b.StartUtc <= opensFrom && b.EndUtc > nowUtc)
            .ExecuteUpdateAsync(
                s => s.SetProperty(b => b.Status, BookingState.CheckedIn)
                    .SetProperty(b => b.CheckedInAt, now)
                    .SetProperty(b => b.CheckedInBy, ownerId),
                ct);

        var after = await db.Bookings.AsNoTracking().FirstAsync(b => b.Id == booking.Id, ct);
        var result = await DescribeAsync(after, ct);
        return changed == 1 ? result with { State = CheckInState.Open } : result;
    }

    private async Task<Booking?> FindAsync(Guid ownerId, string? input, CancellationToken ct)
    {
        if (!CheckInCode.TryParse(input, out var code))
        {
            return null;
        }

        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Code == code, ct);
        if (booking is null)
        {
            return null;
        }

        var parking = await directory.FindAsync(booking.ParkingId, ct);
        return parking?.OwnerId == ownerId ? booking : null; // another Owner: same answer as an unknown code
    }

    private async Task<CheckInResult> DescribeAsync(Booking booking, CancellationToken ct)
    {
        var driver = await users.GetAsync(booking.DriverId, ct);
        var nowUtc = time.GetUtcNow().UtcDateTime;
        var state = StateOf(booking, driver?.Status == UserStatus.Suspended, nowUtc);
        return new CheckInResult(OwnerBookings.ToDto(booking, driver?.DisplayName ?? "", nowUtc), state);
    }
}
