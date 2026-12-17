using System.Globalization;

namespace Parkiny.Shared.Payments;

/// <summary>Result of reading a rate typed on the « Tarifs » page.</summary>
public enum RateInput
{
    Ok,

    /// <summary>Nothing typed: the type has no rate.</summary>
    Empty,

    /// <summary>Not a number (letters, thousands separators, signs…).</summary>
    Invalid,

    /// <summary>More than 3 decimals.</summary>
    TooManyDecimals,

    /// <summary>Below 0,100 or above 100,000 TND per hour.</summary>
    OutOfRange,
}

/// <summary>
/// Hourly rates (005 spec FR-002; data-model.md <c>Rates.HourlyMillimes</c>; research.md R2): integer
/// millimes from 100 to 100 000 (0,100–100,000 TND per hour). The form takes TND with at most 3 decimals;
/// the server checks the millimes again.
/// </summary>
public static class RateRules
{
    public const int MillimesPerTnd = 1000;
    public const int MinMillimes = 100;
    public const int MaxMillimes = 100_000;
    public const int MaxDecimals = 3;

    /// <summary>A stored rate is valid (FR-002).</summary>
    public static bool IsValid(int hourlyMillimes) => hourlyMillimes is >= MinMillimes and <= MaxMillimes;

    /// <summary>
    /// Reads a rate in TND as typed in <paramref name="culture"/>: digits with an optional decimal part, no
    /// sign and no thousands separator. French accepts « , » and « . » as the decimal mark; other cultures
    /// accept their own mark and « . ». Returns the millimes when <see cref="RateInput.Ok"/>.
    /// </summary>
    public static RateInput Parse(string? text, CultureInfo culture, out int hourlyMillimes)
    {
        hourlyMillimes = 0;
        var input = text?.Trim() ?? "";
        if (input.Length == 0)
        {
            return RateInput.Empty;
        }

        var marks = new HashSet<char> { '.' };
        var own = culture.NumberFormat.NumberDecimalSeparator;
        if (own.Length == 1)
        {
            marks.Add(own[0]);
        }

        var markAt = -1;
        for (var i = 0; i < input.Length; i++)
        {
            var c = input[i];
            if (c is >= '0' and <= '9')
            {
                continue;
            }

            if (marks.Contains(c) && markAt < 0)
            {
                markAt = i;
                continue;
            }

            return RateInput.Invalid;
        }

        var whole = markAt < 0 ? input : input[..markAt];
        var fraction = markAt < 0 ? "" : input[(markAt + 1)..];
        if (whole.Length == 0 && fraction.Length == 0)
        {
            return RateInput.Invalid;
        }

        if (fraction.Length > MaxDecimals)
        {
            return RateInput.TooManyDecimals;
        }

        // More than 6 digits before the mark is above the maximum anyway; this also keeps the sum in range.
        var trimmed = whole.TrimStart('0');
        if (trimmed.Length > 6)
        {
            return RateInput.OutOfRange;
        }

        var tnd = trimmed.Length == 0 ? 0 : int.Parse(trimmed, CultureInfo.InvariantCulture);
        var millimes = fraction.Length == 0 ? 0 : int.Parse(fraction.PadRight(MaxDecimals, '0'), CultureInfo.InvariantCulture);
        var total = ((long)tnd * MillimesPerTnd) + millimes;
        if (total is < MinMillimes or > MaxMillimes)
        {
            return RateInput.OutOfRange;
        }

        hourlyMillimes = (int)total;
        return RateInput.Ok;
    }

    /// <summary><c>PUT …/rates</c>: the body's list (missing or null list).</summary>
    public const string RatesField = "rates";

    /// <summary><c>PUT …/rates</c>: the field of the <paramref name="index"/>-th rate of the body (contracts/api.md).</summary>
    public static string RateField(int index) => $"rates[{index}]";

    /// <summary>Codes in a <c>validation</c> problem's <c>errors</c> (the client shows its own text for each).</summary>
    public static class Errors
    {
        /// <summary>No list in the body.</summary>
        public const string Required = "required";

        /// <summary>Below 100 or above 100 000 millimes per hour (FR-002).</summary>
        public const string OutOfRange = "out_of_range";

        /// <summary>The parking has no space of this type.</summary>
        public const string TypeNotInParking = "type_not_in_parking";

        /// <summary>The same type twice in one body.</summary>
        public const string DuplicateType = "duplicate_type";
    }

    /// <summary>A rate as the form shows it: TND with 3 decimals, no thousands separator (« 2,500 » / "2.500").</summary>
    public static string ToInput(int hourlyMillimes, CultureInfo culture) =>
        (hourlyMillimes / (decimal)MillimesPerTnd).ToString("0.000", culture);
}
