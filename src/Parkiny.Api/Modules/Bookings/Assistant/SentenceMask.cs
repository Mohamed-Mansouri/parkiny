using System.Text.RegularExpressions;

namespace Parkiny.Api.Modules.Bookings.Assistant;

/// <summary>
/// Masks personal data in the Driver's sentence before it leaves the server (007 FR-002, research.md R5):
/// email addresses, Tunisian phone numbers (8 digits, optionally +216 / 00216, grouped 2-3-3 or 2-2-2-2) and
/// Tunisian plates (<c>123 TU 4567</c>, <c>123TU4567</c>, <c>123 تونس 4567</c>, <c>RS 1234</c>) become « … ».
/// Dates such as <c>2026-12-20</c> and times are left alone.
/// </summary>
public static partial class SentenceMask
{
    public const string Mask = "…";

    public static string Apply(string sentence)
    {
        var text = Email().Replace(sentence, Mask);
        text = Plate().Replace(text, Mask);
        text = SpecialPlate().Replace(text, Mask);
        return Phone().Replace(text, Mask);
    }

    [GeneratedRegex(@"[^\s@]+@[^\s@]+", RegexOptions.CultureInvariant)]
    private static partial Regex Email();

    [GeneratedRegex(@"(?<!\d)\d{1,3}\s*(?:TUN|TU|TN|تونس)\s*\d{1,4}(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Plate();

    [GeneratedRegex(@"\bRS\s*\d{1,6}(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SpecialPlate();

    [GeneratedRegex(@"(?<![\d-])(?:(?:\+|00)216[\s.]?)?(?:\d{8}|\d{2}[\s.]\d{3}[\s.]\d{3}|\d{2}[\s.]\d{2}[\s.]\d{2}[\s.]\d{2})(?![\d-])", RegexOptions.CultureInvariant)]
    private static partial Regex Phone();
}
