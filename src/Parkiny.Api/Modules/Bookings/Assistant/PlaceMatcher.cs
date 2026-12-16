using System.Globalization;
using System.Text;

namespace Parkiny.Api.Modules.Bookings.Assistant;

/// <summary>A published parking as the place matcher sees it.</summary>
public sealed record PlaceCandidate(Guid Id, string Name, string Address, decimal Lat, decimal Lng);

/// <summary>
/// Matches the place phrase of a sentence against published parkings only (007 FR-008, clarification 2,
/// research.md R7): words compared without case, accents or punctuation, filler words dropped; the best
/// parking has the most place words in its name, then in its address, then comes first by name. At least
/// one word must match. No outside geocoding.
/// </summary>
public static class PlaceMatcher
{
    private static readonly HashSet<string> Filler =
    [
        "le", "la", "les", "l", "de", "du", "des", "d", "a", "au", "aux", "en", "et", "pres", "proche", "cote",
        "near", "the", "of", "at", "in", "to", "parking", "parkings", "car", "park", "place",
    ];

    public static PlaceCandidate? Match(string? phrase, IEnumerable<PlaceCandidate> parkings)
    {
        var words = Words(phrase).Where(w => !Filler.Contains(w)).ToHashSet();
        if (words.Count == 0)
        {
            return null;
        }

        return parkings
            .Select(p => (Parking: p, Name: Score(words, p.Name), Address: Score(words, p.Address)))
            .Where(x => x.Name + x.Address > 0)
            .OrderByDescending(x => x.Name)
            .ThenByDescending(x => x.Address)
            .ThenBy(x => x.Parking.Name, StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase))
            .Select(x => x.Parking)
            .FirstOrDefault();
    }

    /// <summary>The lower-case words of a text, accents removed, split on anything that isn't a letter or digit.</summary>
    public static IReadOnlyList<string> Words(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var plain = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            plain.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        return plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private static int Score(HashSet<string> words, string text)
    {
        var own = Words(text).ToHashSet();
        return words.Count(own.Contains);
    }
}
