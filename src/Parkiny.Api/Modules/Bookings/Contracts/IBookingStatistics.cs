using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Bookings.Contracts;

/// <summary>
/// 008 (M3's AI price suggestion, contracts/services.md): read-only aggregates of one parking's bookings over a
/// window, so M3 never reads M2's tables (constitution I). Returns numbers only: no booking id, user id, plate or
/// name. Added by 008 and reviewed by M2's owner.
/// </summary>
public interface IBookingStatistics
{
    /// <summary>
    /// Aggregates of one parking over [<paramref name="fromUtc"/>, <paramref name="toUtc"/>]. All zero
    /// (<see cref="BookingStatisticsResult.Bookings"/> = 0) when the parking is not published.
    /// </summary>
    Task<BookingStatisticsResult> GetAsync(Guid parkingId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
}

/// <summary>
/// What <see cref="IBookingStatistics"/> returns (008 spec FR-002a). Occupancy is 0.0–1.0: booked space-hours of
/// Confirmed and CheckedIn bookings, clipped to the window, over the available space-hours (spaces in service ×
/// opening hours). <see cref="Bookings"/>, <see cref="Cancelled"/> and <see cref="Expired"/> count the bookings
/// that <b>start</b> in the window, whatever their state.
/// </summary>
public sealed record BookingStatisticsResult(
    int Bookings,
    int Cancelled,
    int Expired,
    IReadOnlyDictionary<SpaceType, double> OccupancyByType,
    IReadOnlyList<double> OccupancyByHour,
    IReadOnlyList<double> OccupancyByWeekday)
{
    /// <summary>Hours of the day in <see cref="OccupancyByHour"/> (Tunisia time).</summary>
    public const int Hours = 24;

    /// <summary>Days in <see cref="OccupancyByWeekday"/>, Monday first.</summary>
    public const int Weekdays = 7;

    /// <summary>The result for a parking with no data: zeros everywhere.</summary>
    public static BookingStatisticsResult Empty { get; } = new(
        0, 0, 0, new Dictionary<SpaceType, double>(), new double[Hours], new double[Weekdays]);
}
