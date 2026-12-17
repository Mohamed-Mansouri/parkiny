using Parkiny.Api.Modules.Bookings.Contracts;

namespace Parkiny.Tests.Unit.Bookings;

/// <summary>
/// <see cref="BookingStatisticsResult"/> (008 T008, unit part): the empty result of an unpublished parking.
/// The calculation itself needs the database and is in the integration tests.
/// </summary>
public sealed class BookingStatisticsResultTests
{
    [Fact]
    public void The_empty_result_is_all_zero_with_24_hours_and_7_weekdays()
    {
        var empty = BookingStatisticsResult.Empty;
        Assert.Equal(0, empty.Bookings);
        Assert.Equal(0, empty.Cancelled);
        Assert.Equal(0, empty.Expired);
        Assert.Empty(empty.OccupancyByType);
        Assert.Equal(BookingStatisticsResult.Hours, empty.OccupancyByHour.Count);
        Assert.Equal(BookingStatisticsResult.Weekdays, empty.OccupancyByWeekday.Count);
        Assert.All(empty.OccupancyByHour, v => Assert.Equal(0, v));
        Assert.All(empty.OccupancyByWeekday, v => Assert.Equal(0, v));
    }

    [Fact]
    public void The_result_type_holds_numbers_only()
    {
        // No id, plate or name: every property is a number, a list of numbers or a dictionary of numbers.
        foreach (var p in typeof(BookingStatisticsResult).GetProperties().Where(p => p.Name != "EqualityContract"))
        {
            Assert.DoesNotContain(typeof(Guid), p.PropertyType.GetGenericArguments().Append(p.PropertyType));
            Assert.DoesNotContain(typeof(string), p.PropertyType.GetGenericArguments().Append(p.PropertyType));
        }
    }
}
