using System.Text.RegularExpressions;

namespace Parkiny.Shared.Payments;

/// <summary>
/// The format checks of the simulator's card page (005 FR-024, P-0137): a test page that looks like ClicToPay's, with a
/// card number, an expiry, a name and then a 4-digit confirmation code. They run in the browser only, to tell the
/// Driver a field is badly formed: the card number, expiry, name and code are never sent to the server, stored, logged or
/// put in a URL. Only the outcome (paid or refused) goes through <c>POST /simulator/{orderId}</c> and the normal return.
/// </summary>
public static partial class SimulatorCard
{
    /// <summary>The only confirmation code that pays; any other 4 digits (or « Annuler ») is a refusal.</summary>
    public const string ValidCode = "0000";

    public const int NumberDigits = 16;
    public const int CodeDigits = 4;
    public const int NameMaxLength = 50;

    /// <summary>16 digits, spaces allowed anywhere (« 1234 5678 9012 3456 »). Any number is accepted: this is a test page.</summary>
    public static bool IsNumber(string? value)
    {
        var digits = (value ?? "").Replace(" ", "", StringComparison.Ordinal);
        return digits.Length == NumberDigits && digits.All(char.IsAsciiDigit);
    }

    /// <summary><c>MM/YY</c> with a month from 01 to 12 (the date isn't checked against today: test page).</summary>
    public static bool IsExpiry(string? value) => value is not null && ExpiryPattern().IsMatch(value.Trim());

    /// <summary>A non-blank name of at most <see cref="NameMaxLength"/> characters.</summary>
    public static bool IsName(string? value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= NameMaxLength;

    /// <summary>Exactly 4 digits.</summary>
    public static bool IsCode(string? value) => value is { Length: CodeDigits } && value.All(char.IsAsciiDigit);

    /// <summary>Whether the code pays: only <see cref="ValidCode"/>.</summary>
    public static bool Pays(string code) => string.Equals(code, ValidCode, StringComparison.Ordinal);

    [GeneratedRegex(@"^(0[1-9]|1[0-2])/[0-9]{2}$")]
    private static partial Regex ExpiryPattern();
}
