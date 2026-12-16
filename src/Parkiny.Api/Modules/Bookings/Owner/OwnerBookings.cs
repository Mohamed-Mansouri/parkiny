using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings.Owner;

/// <summary>A booking as the parking's Owner sees it (contracts/api.md <c>OwnerBooking</c>): no Driver email or phone.</summary>
public static class OwnerBookings
{
    public static OwnerBookingDto ToDto(Booking b, string driverName, DateTime nowUtc) => new(
        b.Id,
        b.LevelName,
        b.SpaceCode,
        b.SpaceType,
        b.Plate,
        driverName,
        TunisTime.FormatUtc(b.StartUtc),
        TunisTime.FormatUtc(b.EndUtc),
        BookingRules.StatusAt(b.Status, b.StartUtc, b.EndUtc, nowUtc),
        b.CheckedInAt,
        b.CancelledBy,
        b.CancelReason);
}
