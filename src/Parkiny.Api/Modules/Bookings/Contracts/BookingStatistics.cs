using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Bookings.Contracts;

/// <summary>
/// M2's <see cref="IBookingStatistics"/> (008 contracts/services.md, decisions D3 and D4). Works by the minute
/// over the window: a minute is available when the parking is open then (the midnight rule of
/// <see cref="OpeningHours"/>, in Tunisia time) and a booking occupies the minutes it overlaps with the window
/// (clipped, so occupancy stays between 0 and 100 %). Only the spaces in service count as available.
/// </summary>
public sealed class BookingStatistics(BookingsDbContext db, IParkingDirectory directory) : IBookingStatistics
{
    public async Task<BookingStatisticsResult> GetAsync(Guid parkingId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var from = TruncateToMinute(AsUtc(fromUtc));
        var to = AsUtc(toUtc);
        var minutes = (int)Math.Floor((to - from).TotalMinutes);
        if (minutes <= 0)
        {
            return BookingStatisticsResult.Empty;
        }

        var parking = (await directory.GetPublishedAsync(ct)).FirstOrDefault(p => p.Id == parkingId);
        var spaces = parking is null ? null : await directory.GetSpacesAsync(parkingId, ct);
        if (parking is null || spaces is null)
        {
            return BookingStatisticsResult.Empty;
        }

        var end = from.AddMinutes(minutes);
        var rows = await db.Bookings.AsNoTracking()
            .Where(b => b.ParkingId == parkingId
                && ((b.StartUtc >= from && b.StartUtc <= to) || (b.StartUtc < end && b.EndUtc > from)))
            .Select(b => new Row(b.StartUtc, b.EndUtc, b.Status, b.SpaceType))
            .ToListAsync(ct);

        var counted = rows.Where(r => r.StartUtc >= from && r.StartUtc <= to).ToList();

        // The calendar of the window: for each minute its Tunisia hour, weekday and whether the parking is open.
        var hour = new byte[minutes];
        var weekday = new byte[minutes];
        var open = new bool[minutes];
        for (var m = 0; m < minutes; m++)
        {
            var local = TunisTime.ToLocal(from.AddMinutes(m));
            hour[m] = (byte)local.Hour;
            weekday[m] = (byte)OpeningHours.DayIndex(local.DayOfWeek);
            open[m] = OpeningHours.IsOpen(parking.AlwaysOpen, parking.OpeningPeriods, local);
        }

        var inService = spaces.Where(s => !s.OutOfService).GroupBy(s => s.Type).ToDictionary(g => g.Key, g => g.Count());
        var totalSpaces = inService.Values.Sum();

        var openMinutes = 0L;
        var openByHour = new long[BookingStatisticsResult.Hours];
        var openByWeekday = new long[BookingStatisticsResult.Weekdays];
        for (var m = 0; m < minutes; m++)
        {
            if (open[m])
            {
                openMinutes++;
                openByHour[hour[m]]++;
                openByWeekday[weekday[m]]++;
            }
        }

        var bookedByType = new Dictionary<SpaceType, long>();
        var bookedByHour = new long[BookingStatisticsResult.Hours];
        var bookedByWeekday = new long[BookingStatisticsResult.Weekdays];
        foreach (var row in rows.Where(r => r.Status is BookingState.Confirmed or BookingState.CheckedIn))
        {
            var first = Math.Max(0, (int)Math.Floor((row.StartUtc - from).TotalMinutes));
            var last = Math.Min(minutes, (int)Math.Ceiling((row.EndUtc - from).TotalMinutes));
            for (var m = first; m < last; m++)
            {
                bookedByType[row.SpaceType] = bookedByType.GetValueOrDefault(row.SpaceType) + 1;
                bookedByHour[hour[m]]++;
                bookedByWeekday[weekday[m]]++;
            }
        }

        var byType = inService.ToDictionary(
            t => t.Key, t => Ratio(bookedByType.GetValueOrDefault(t.Key), openMinutes * t.Value));
        return new BookingStatisticsResult(
            counted.Count,
            counted.Count(r => r.Status == BookingState.Cancelled),
            counted.Count(r => r.Status == BookingState.Expired),
            byType,
            Enumerable.Range(0, BookingStatisticsResult.Hours).Select(h => Ratio(bookedByHour[h], openByHour[h] * totalSpaces)).ToList(),
            Enumerable.Range(0, BookingStatisticsResult.Weekdays).Select(d => Ratio(bookedByWeekday[d], openByWeekday[d] * totalSpaces)).ToList());
    }

    private static double Ratio(long booked, long available) =>
        available <= 0 ? 0 : Math.Clamp((double)booked / available, 0, 1);

    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static DateTime TruncateToMinute(DateTime value) => new(value.Ticks - (value.Ticks % TimeSpan.TicksPerMinute), DateTimeKind.Utc);

    private sealed record Row(DateTime StartUtc, DateTime EndUtc, BookingState Status, SpaceType SpaceType);
}
