namespace Parkiny.Shared.Payments;

/// <summary>
/// M3's problem type codes (005 contracts/api.md "Problem codes"). The client shows <c>Problem_&lt;code&gt;</c>
/// from <c>UiText</c>; the shared codes (<c>validation</c>, <c>not_found</c>…) are in <see cref="Core.ProblemTypes"/>.
/// </summary>
public static class PaymentProblemTypes
{
    /// <summary>The space's type (or every candidate type) has no rate in this parking (FR-005).</summary>
    public const string RatesNotSet = "rates_not_set";

    /// <summary>The booking is no longer awaiting payment (paid, cancelled or expired).</summary>
    public const string PaymentNotPending = "payment_not_pending";

    /// <summary>The 15-minute hold is over (FR-013).</summary>
    public const string HoldExpired = "hold_expired";

    /// <summary>The booking has no fixed price, so it can't be paid (contracts/services.md).</summary>
    public const string ChargeMissing = "charge_missing";

    /// <summary>The gateway can't be reached (503).</summary>
    public const string GatewayUnavailable = "gateway_unavailable";

    /// <summary>The gateway answered the registration with an error code (502).</summary>
    public const string GatewayRefused = "gateway_refused";

    /// <summary>The gateway says the payment was declined or not made (redirect code of <c>GET /return</c>).</summary>
    public const string PaymentDeclined = "payment_declined";

    /// <summary>Check-in of a booking awaiting payment (FR-016).</summary>
    public const string BookingUnpaid = "booking_unpaid";

    /// <summary>Check-in of an expired booking (FR-016).</summary>
    public const string BookingExpired = "booking_expired";

    /// <summary>008: the rate changed since the suggestion was made, « Appliquer » is refused (409, FR-010).</summary>
    public const string RateChanged = "rate_changed";

    /// <summary>008: the suggestion was already applied or ignored (409, FR-010).</summary>
    public const string AlreadyDecided = "already_decided";

    /// <summary>008: the Owner already has an AI run in progress (409, FR-004).</summary>
    public const string PricingRunning = "pricing_running";

    /// <summary>008: no type of the parking has a rate, so there is nothing to suggest from (422, clarify Q4).</summary>
    public const string NoRate = "no_rate";

    /// <summary>008: the suggested rate equals the current one, nothing to apply (422).</summary>
    public const string Unchanged = "unchanged";

    /// <summary>008: M2's booking statistics failed, no suggestion can be made (503).</summary>
    public const string StatsUnavailable = "stats_unavailable";

    public static readonly IReadOnlyList<string> All =
    [
        RatesNotSet, PaymentNotPending, HoldExpired, ChargeMissing, GatewayUnavailable, GatewayRefused,
        PaymentDeclined, BookingUnpaid, BookingExpired, RateChanged, AlreadyDecided, PricingRunning, NoRate,
        Unchanged, StatsUnavailable,
    ];
}
