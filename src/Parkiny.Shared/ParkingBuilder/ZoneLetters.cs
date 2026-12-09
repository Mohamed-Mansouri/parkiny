namespace Parkiny.Shared.ParkingBuilder;

/// <summary>
/// Zone letters (research.md B7, D2): given per parking, not per level: A, B … Z, then AA, AB … ZZ, then
/// AAA. A letter used anywhere in the parking is skipped, so the codes generated from it (A01…) never
/// repeat across levels.
/// </summary>
public static class ZoneLetters
{
    /// <summary>Longest letter (data-model.md <c>Zone.Letter</c>, string(3)).</summary>
    public const int MaxLength = 3;

    /// <summary>The first letter in the order A, B … Z, AA … that isn't in <paramref name="usedLetters"/> (case-insensitive).</summary>
    public static string Next(IEnumerable<string?> usedLetters)
    {
        var used = usedLetters
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l!.Trim().ToUpperInvariant())
            .ToHashSet(StringComparer.Ordinal);

        for (var n = 1; ; n++)
        {
            var letter = FromNumber(n);
            if (!used.Contains(letter))
            {
                return letter;
            }
        }
    }

    /// <summary>1 → A, 26 → Z, 27 → AA, 702 → ZZ, 703 → AAA (bijective base 26).</summary>
    public static string FromNumber(int n)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(n, 1);
        var letters = new Stack<char>();
        while (n > 0)
        {
            n--;
            letters.Push((char)('A' + (n % 26)));
            n /= 26;
        }

        return new string([.. letters]);
    }

    /// <summary>True for 1–3 upper-case letters A–Z.</summary>
    public static bool IsValid(string? letter) =>
        letter is { Length: >= 1 and <= MaxLength } && letter.All(c => c is >= 'A' and <= 'Z');
}
