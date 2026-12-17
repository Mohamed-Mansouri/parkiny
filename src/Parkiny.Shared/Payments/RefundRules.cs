using System.Text.Json.Serialization;

namespace Parkiny.Shared.Payments;

/// <summary>What a cancellation does to the money of a paid booking (005 FR-030–FR-032).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RefundOutcome>))]
public enum RefundOutcome
{
    /// <summary>Nothing is refunded (late Driver cancel, or nothing was paid).</summary>
    None,

    /// <summary>The whole amount is refunded.</summary>
    Full,
}

/// <summary>
/// The refund rule of a cancellation (005 US5, FR-030–FR-032; decision Q-refund), pure so the server, the dialog's
/// preview and the tests share it: a Driver who cancels strictly more than 2 hours before the start is refunded in
/// full, at exactly 2 hours or less not at all; the Owner's cancellation is always refunded in full. A no-show is
/// never cancelled, so never refunded.
/// </summary>
public static class RefundRules
{
    /// <summary>The Driver is refunded only when the start is further away than this.</summary>
    public static readonly TimeSpan DriverNotice = TimeSpan.FromHours(2);

    /// <summary>The refund of a paid booking cancelled <paramref name="by"/> a Driver or an Owner at <paramref name="nowUtc"/>.</summary>
    public static RefundOutcome Decide(Bookings.CancelledBy by, DateTime startUtc, DateTime nowUtc) => by switch
    {
        Bookings.CancelledBy.Owner => RefundOutcome.Full,
        _ => startUtc - nowUtc > DriverNotice ? RefundOutcome.Full : RefundOutcome.None,
    };
}
