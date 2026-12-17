using System.Globalization;

namespace Parkiny.Shared.Payments;

/// <summary>
/// Amounts are integer millimes on the server and in the API (research.md R2); they become TND with exactly
/// 3 decimals only when shown, in the language's number format (005 spec FR-011): « 3,500 TND » in French,
/// "3.500 TND" in English.
/// </summary>
public static class Money
{
    public const string Currency = "TND";

    /// <summary>The amount in TND, 3 decimals, with the culture's decimal mark and thousands separator.</summary>
    public static string Format(int millimes, CultureInfo culture) =>
        (millimes / (decimal)RateRules.MillimesPerTnd).ToString("N3", culture) + " " + Currency;
}
