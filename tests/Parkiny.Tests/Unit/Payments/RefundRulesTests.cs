using Parkiny.Shared.Bookings;
using Parkiny.Shared.Payments;

namespace Parkiny.Tests.Unit.Payments;

/// <summary>
/// <see cref="RefundRules"/> (005 T043; FR-030, FR-031): a Driver who cancels more than 2 hours before the start
/// is refunded in full, at 2 hours or less not at all; an Owner's cancellation is always refunded in full.
/// </summary>
public sealed class RefundRulesTests
{
    private static readonly DateTime Start = new(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(22 * 60, RefundOutcome.Full)]
    [InlineData(121, RefundOutcome.Full)]
    [InlineData(120, RefundOutcome.None)]
    [InlineData(119, RefundOutcome.None)]
    [InlineData(60, RefundOutcome.None)]
    [InlineData(1, RefundOutcome.None)]
    [InlineData(0, RefundOutcome.None)]
    [InlineData(-30, RefundOutcome.None)]
    public void A_driver_is_refunded_only_when_cancelling_more_than_two_hours_before_the_start(int minutesBefore, RefundOutcome expected) =>
        Assert.Equal(expected, RefundRules.Decide(CancelledBy.Driver, Start, Start.AddMinutes(-minutesBefore)));

    [Theory]
    [InlineData(22 * 60)]
    [InlineData(120)]
    [InlineData(30)]
    [InlineData(0)]
    [InlineData(-45)]
    public void An_owner_cancellation_is_always_refunded_in_full(int minutesBefore) =>
        Assert.Equal(RefundOutcome.Full, RefundRules.Decide(CancelledBy.Owner, Start, Start.AddMinutes(-minutesBefore)));

    [Fact]
    public void The_driver_notice_is_two_hours() => Assert.Equal(TimeSpan.FromHours(2), RefundRules.DriverNotice);
}
