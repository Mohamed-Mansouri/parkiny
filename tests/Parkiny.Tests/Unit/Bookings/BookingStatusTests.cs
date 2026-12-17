using Parkiny.Shared.Bookings;

namespace Parkiny.Tests.Unit.Bookings;

/// <summary><see cref="BookingRules.StatusAt"/> and the « Mes réservations » groups (004 T038; R7; 005 T006).</summary>
public sealed class BookingStatusTests
{
    private static readonly DateTime Start = new(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End = Start.AddHours(2);

    [Theory]
    [InlineData(BookingState.Confirmed, -1, BookingStatus.Upcoming)]
    [InlineData(BookingState.Confirmed, 0, BookingStatus.Current)]
    [InlineData(BookingState.Confirmed, 60, BookingStatus.Current)]
    [InlineData(BookingState.Confirmed, 120, BookingStatus.NoShow)]
    [InlineData(BookingState.CheckedIn, 30, BookingStatus.CheckedIn)]
    [InlineData(BookingState.CheckedIn, -10, BookingStatus.CheckedIn)]
    [InlineData(BookingState.CheckedIn, 120, BookingStatus.Ended)]
    [InlineData(BookingState.Cancelled, -60, BookingStatus.Cancelled)]
    [InlineData(BookingState.Cancelled, 180, BookingStatus.Cancelled)]
    [InlineData(BookingState.Pending, -60, BookingStatus.AwaitingPayment)]
    [InlineData(BookingState.Pending, 10, BookingStatus.AwaitingPayment)] // slot starting within its hold (P-0126 M7)
    [InlineData(BookingState.Pending, 180, BookingStatus.AwaitingPayment)]
    [InlineData(BookingState.Expired, -60, BookingStatus.Expired)]
    [InlineData(BookingState.Expired, 180, BookingStatus.Expired)]
    public void The_status_follows_from_the_state_and_now(BookingState state, int minutesAfterStart, BookingStatus expected) =>
        Assert.Equal(expected, BookingRules.StatusAt(state, Start, End, Start.AddMinutes(minutesAfterStart)));

    [Theory]
    [InlineData(BookingStatus.Upcoming, MyBookingsGroup.Upcoming)]
    [InlineData(BookingStatus.Current, MyBookingsGroup.Current)]
    [InlineData(BookingStatus.CheckedIn, MyBookingsGroup.Current)]
    [InlineData(BookingStatus.Ended, MyBookingsGroup.Past)]
    [InlineData(BookingStatus.NoShow, MyBookingsGroup.Past)]
    [InlineData(BookingStatus.Cancelled, MyBookingsGroup.Past)]
    [InlineData(BookingStatus.AwaitingPayment, MyBookingsGroup.Upcoming)]
    [InlineData(BookingStatus.Expired, MyBookingsGroup.Past)]
    public void Each_status_has_its_group(BookingStatus status, MyBookingsGroup group) =>
        Assert.Equal(group, BookingRules.GroupOf(status));

    [Fact]
    public void Only_upcoming_or_awaiting_payment_bookings_can_be_cancelled() =>
        Assert.Equal(
            [BookingStatus.Upcoming, BookingStatus.AwaitingPayment],
            Enum.GetValues<BookingStatus>().Where(BookingRules.CanCancel));
}
