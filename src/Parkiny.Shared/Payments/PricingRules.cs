namespace Parkiny.Shared.Payments;

/// <summary>
/// The numbers of the AI price suggestion (008 spec FR-005–FR-008, contracts/pricing-ai.md). The absolute range
/// is 005's <see cref="RateRules"/> (100–100 000 millimes), not repeated here.
/// </summary>
public static class PricingRules
{
    /// <summary>Days of bookings the suggestion looks at (FR-002).</summary>
    public const int WindowDays = 30;

    /// <summary>Fewer bookings than this in the window: not enough data, the AI is not called (FR-008).</summary>
    public const int MinBookings = 10;

    /// <summary>Rule-based suggestion: occupancy strictly above this percent raises the rate (FR-007).</summary>
    public const int HighOccupancyPercent = 80;

    /// <summary>Rule-based suggestion: occupancy strictly below this percent lowers the rate (FR-007).</summary>
    public const int LowOccupancyPercent = 30;

    /// <summary>Size of the rule-based step: +10 % or −10 % (FR-007).</summary>
    public const int StepPercent = 10;

    /// <summary>An accepted suggestion stays within ±30 % of the current rate (FR-006).</summary>
    public const int MaxChangePercent = 30;

    /// <summary>An AI rate above this multiple of the current rate (or below its inverse) rejects the whole answer (FR-005).</summary>
    public const int RejectRatio = 3;

    /// <summary>Longest reason, in characters, for each language (FR-005).</summary>
    public const int MaxReasonLength = 200;

    /// <summary>The history shows at most this many decided suggestions (FR-011).</summary>
    public const int HistorySize = 20;

    /// <summary>The <c>ReasonCode</c> values of a rule-based suggestion.</summary>
    public static class Reasons
    {
        public const string OccupancyHigh = "occupancy_high";
        public const string OccupancyLow = "occupancy_low";
        public const string OccupancyStable = "occupancy_stable";
    }

    /// <summary>The <c>AiNote</c> values: why the rows are automatic (contracts/api.md).</summary>
    public static class Notes
    {
        public const string InsufficientData = "insufficient_data";
        public const string AiOff = "ai_off";
        public const string AiBusy = "ai_busy";
        public const string AiTimeout = "ai_timeout";
        public const string AiFailed = "ai_failed";
    }
}
