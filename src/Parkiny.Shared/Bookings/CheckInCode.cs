using System.Security.Cryptography;
using System.Text;

namespace Parkiny.Shared.Bookings;

/// <summary>
/// A booking's check-in code (004 research.md R2, D4; data-model.md <c>Booking.Code</c>): 10 random
/// characters from Crockford's Base32 alphabet (50 bits), never the booking id. People see it as
/// <c>ABCDE-FGHJK</c>; the QR code holds <c>PARKINY:&lt;code&gt;</c>. Typed input is forgiving: prefix,
/// case, spaces and dashes are ignored, and <c>O</c> / <c>I</c> / <c>L</c> read as <c>0</c> / <c>1</c> / <c>1</c>.
/// </summary>
public static class CheckInCode
{
    public const int Length = 10;

    public const string QrPrefix = "PARKINY:";

    /// <summary>Crockford's Base32: digits and letters without I, L, O and U.</summary>
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>A new random code.</summary>
    public static string New()
    {
        Span<char> chars = stackalloc char[Length];
        for (var i = 0; i < Length; i++)
        {
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return new string(chars);
    }

    /// <summary><c>ABCDE-FGHJK</c>.</summary>
    public static string Display(string code) => code.Length == Length ? $"{code[..5]}-{code[5..]}" : code;

    /// <summary>The text of the QR code: <c>PARKINY:ABCDEFGHJK</c>.</summary>
    public static string QrText(string code) => QrPrefix + code;

    /// <summary>A scanned or typed code → the stored form; false when it can't be a code.</summary>
    public static bool TryParse(string? input, out string code)
    {
        code = "";
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var text = input.Trim();
        if (text.StartsWith(QrPrefix, StringComparison.OrdinalIgnoreCase))
        {
            text = text[QrPrefix.Length..];
        }

        var builder = new StringBuilder(Length);
        foreach (var raw in text)
        {
            if (raw is ' ' or '-')
            {
                continue;
            }

            var c = char.ToUpperInvariant(raw) switch
            {
                'O' => '0',
                'I' or 'L' => '1',
                var other => other,
            };
            if (!Alphabet.Contains(c) || builder.Length == Length)
            {
                return false;
            }

            builder.Append(c);
        }

        if (builder.Length != Length)
        {
            return false;
        }

        code = builder.ToString();
        return true;
    }
}
