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
    public const int SecurityDigits = 3;
    public const int NameMaxLength = 50;

    /// <summary>16 digits, spaces allowed anywhere (« 1234 5678 9012 3456 »). Any number is accepted: this is a test page.</summary>
    public static bool IsNumber(string? value)
    {
        var digits = (value ?? "").Replace(" ", "", StringComparison.Ordinal);
        return digits.Length == NumberDigits && digits.All(char.IsAsciiDigit);
    }

    /// <summary><c>MM/YY</c> with a month from 01 to 12 (the date isn't checked against today: test page).</summary>
    public static bool IsExpiry(string? value) => value is not null && ExpiryPattern().IsMatch(value.Trim());

    /// <summary>The month (<c>01</c>–<c>12</c>) and year (4 digits) chosen in the two drop-downs; only their format is checked.</summary>
    public static bool IsExpiryParts(string? month, string? year) =>
        month is { Length: 2 } && year is { Length: 4 } && year.All(char.IsAsciiDigit) && IsExpiry($"{month}/{year[2..]}");

    /// <summary>The security code (CVV) of the card: exactly 3 digits.</summary>
    public static bool IsSecurityCode(string? value) => value is { Length: SecurityDigits } && value.All(char.IsAsciiDigit);

    /// <summary>The optional e-mail: blank is fine, otherwise something like <c>name@host.tld</c> (format only).</summary>
    public static bool IsOptionalEmail(string? value) =>
        string.IsNullOrWhiteSpace(value) || EmailPattern().IsMatch(value.Trim());

    /// <summary>The order reference shown on the page: « REF » and the first 12 characters of the order id's number.</summary>
    public static string Reference(string orderId)
    {
        var id = new string(orderId.Where(char.IsAsciiLetterOrDigit).ToArray());
        id = id.StartsWith("SIM", StringComparison.OrdinalIgnoreCase) ? id[3..] : id;
        return "REF" + id[..Math.Min(12, id.Length)].ToUpperInvariant();
    }

    /// <summary>A non-blank name of at most <see cref="NameMaxLength"/> characters.</summary>
    public static bool IsName(string? value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= NameMaxLength;

    /// <summary>Exactly 4 digits.</summary>
    public static bool IsCode(string? value) => value is { Length: CodeDigits } && value.All(char.IsAsciiDigit);

    /// <summary>Whether the code pays: only <see cref="ValidCode"/>.</summary>
    public static bool Pays(string code) => string.Equals(code, ValidCode, StringComparison.Ordinal);

    [GeneratedRegex(@"^(0[1-9]|1[0-2])/[0-9]{2}$")]
    private static partial Regex ExpiryPattern();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();
}
