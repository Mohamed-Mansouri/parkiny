using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 008 T014: data for the AI price suggestion tests. Sets rates and writes past bookings of known state, type
/// and time for a parking. Tests may write M2's tables directly; the app never does.
/// </summary>
public static class PricingTestData
{
    /// <summary>The rates of a parking, only for the types given (the others keep what they have).</summary>
    public static Task SetRatesAsync(this ParkinyApiFactory api, TestParking parking, params (SpaceType Type, int HourlyMillimes)[] rates) =>
        api.SeedRatesAsync(parking, rates);

    /// <summary>
    /// <paramref name="count"/> one-hour bookings of <paramref name="state"/>, one per day backwards from
    /// <paramref name="firstStartUtc"/> (so none overlaps another on the same space), on the given space.
    /// </summary>
    public static async Task SeedPastBookingsAsync(
        this ParkinyApiFactory api,
        TestParking parking,
        SeededDriver driver,
        string spaceCode,
        DateTime firstStartUtc,
        int count,
        BookingState state = BookingState.Confirmed,
        int hours = 1)
    {
        var space = parking.Space(spaceCode);
        for (var i = 0; i < count; i++)
        {
            var start = firstStartUtc.AddDays(-i);
            await api.SeedBookingAsync(parking, space, driver, start, start.AddHours(hours), state);
        }
    }
}
