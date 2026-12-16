namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// The test host's clock (004 T019): the real time until a test calls <see cref="Set"/>, so M2's rules
/// ("in the future", "30 days ahead", check-in window, statuses) can be checked at a fixed "now".
/// </summary>
public sealed class TestClock : TimeProvider
{
    private readonly object gate = new();
    private DateTimeOffset? fixedNow;

    public override DateTimeOffset GetUtcNow()
    {
        lock (gate)
        {
            return fixedNow ?? System.GetUtcNow();
        }
    }

    /// <summary>Stops the clock at <paramref name="utcNow"/>.</summary>
    public void Set(DateTimeOffset utcNow)
    {
        lock (gate)
        {
            fixedNow = utcNow;
        }
    }

    /// <summary>Moves a stopped clock (or the real time) forward.</summary>
    public void Advance(TimeSpan by) => Set(GetUtcNow() + by);

    /// <summary>Back to the real time.</summary>
    public void Reset()
    {
        lock (gate)
        {
            fixedNow = null;
        }
    }
}
