using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Bookings.Search;

/// <summary>
/// Pure rules of the search (004 spec FR-002, FR-003, FR-013; research.md R4, R5): distance, radius and
/// whether the opening hours cover a whole slot.
/// </summary>
public static class SearchRules
{
    /// <summary>The radii the Driver can choose, in km (Q5); 5 is the default.</summary>
    public static readonly IReadOnlyList<int> Radii = [2, 5, 10];

    public const int DefaultRadiusKm = 5;

    /// <summary>At most this many parkings per search (FR-002).</summary>
    public const int MaxResults = 20;

    private const double EarthRadiusKm = 6371.0088;

    /// <summary>Straight-line (great-circle) distance in km between two points (haversine).</summary>
    public static double DistanceKm(double lat1, double lng1, double lat2, double lng2)
    {
        static double Rad(double degrees) => degrees * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLng = Rad(lng2 - lng1);
        var a = (Math.Sin(dLat / 2) * Math.Sin(dLat / 2))
            + (Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2));
        return EarthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    /// <summary>
    /// True when the parking is open at every moment of [start, end) (local times; FR-013). Openness only
    /// changes at an opening or closing time (or at midnight), so it is checked at the start and at each of
    /// those moments inside the slot. A period ending after midnight covers the next morning (M1's
    /// <see cref="OpeningHours.IsOpen"/>), and two periods that join without a gap cover a slot across
    /// them (spec edge case).
    /// </summary>
    public static bool IsOpenForSlot(bool alwaysOpen, IReadOnlyList<DayPeriod> periods, DateTime startLocal, DateTime endLocal)
    {
        if (alwaysOpen)
        {
            return true;
        }

        if (endLocal <= startLocal || !OpeningHours.IsOpen(false, periods, startLocal))
        {
            return false;
        }

        for (var day = startLocal.Date.AddDays(-1); day <= endLocal.Date; day = day.AddDays(1))
        {
            var moments = new List<DateTime> { day };
            foreach (var period in periods.Where(p => p.Day == OpeningHours.DayIndex(day.DayOfWeek)))
            {
                moments.Add(day + period.Opens.ToTimeSpan());
                moments.Add((period.CrossesMidnight ? day.AddDays(1) : day) + period.Closes.ToTimeSpan());
            }

            if (moments.Any(m => m > startLocal && m < endLocal && !OpeningHours.IsOpen(false, periods, m)))
            {
                return false;
            }
        }

        return true;
    }
}
