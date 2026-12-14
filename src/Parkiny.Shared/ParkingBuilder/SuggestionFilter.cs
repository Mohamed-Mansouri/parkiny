namespace Parkiny.Shared.ParkingBuilder;

/// <summary>Which result line the builder shows after a detection (003 contracts/api.md "Result wording").</summary>
public enum DetectionWording
{
    /// <summary>« Aucune place détectée »: nothing found, no suggestion layer.</summary>
    NoneFound,

    /// <summary>« N places détectées ».</summary>
    NoneHidden,

    /// <summary>« S places détectées · H déjà dessinées ».</summary>
    SomeHidden,

    /// <summary>« H places détectées, toutes déjà dessinées ».</summary>
    AllHidden,
}

/// <summary>The suggestions to show, and how many were hidden as already drawn.</summary>
public sealed record FilteredSuggestions(IReadOnlyList<int> Shown, int AlreadyDrawn);

/// <summary>
/// The overlap rule of 003 FR-013 (research.md R5, data-model.md "Overlap rule"): a suggestion is hidden
/// when its overlap with an existing space of the level is more than 30 % of that space's area or more than
/// 30 % of its own; touching edges, or 30 % or less of both, leave it shown. Before that, a suggestion
/// with a side under the 20-unit minimum, or not wholly on the board, is dropped and not counted.
/// </summary>
public static class SuggestionFilter
{
    /// <summary>Share of either area above which a suggestion counts as already drawn.</summary>
    public const double OverlapLimit = 0.30;

    /// <summary>
    /// Filters suggestions (board units) against the level's spaces. Returns the indexes of the suggestions
    /// to show, in order, and the number hidden as already drawn.
    /// </summary>
    public static FilteredSuggestions Apply(IReadOnlyList<Shape> suggestions, IEnumerable<Shape> existing)
    {
        ArgumentNullException.ThrowIfNull(suggestions);
        var spaces = existing.ToList();
        var shown = new List<int>(suggestions.Count);
        var alreadyDrawn = 0;
        for (var i = 0; i < suggestions.Count; i++)
        {
            var s = suggestions[i];
            if (!IsUsable(s))
            {
                continue; // dropped and not counted
            }

            if (spaces.Any(e => IsAlreadyDrawn(s, e)))
            {
                alreadyDrawn++;
            }
            else
            {
                shown.Add(i);
            }
        }

        return new FilteredSuggestions(shown, alreadyDrawn);
    }

    /// <summary>True when the suggestion overlaps the space by more than 30 % of either area.</summary>
    public static bool IsAlreadyDrawn(Shape suggestion, Shape space)
    {
        var overlap = suggestion.OverlapArea(space);
        var tolerance = 1e-7 * Math.Max(space.Area, suggestion.Area); // exactly 30 % stays shown despite rounding
        return overlap > (OverlapLimit * space.Area) + tolerance || overlap > (OverlapLimit * suggestion.Area) + tolerance;
    }

    /// <summary>A side of at least 20 units and every corner on the board: a suggestion that can become a space.</summary>
    public static bool IsUsable(Shape suggestion) =>
        Math.Min(suggestion.Width, suggestion.Length) >= Board.MinSpaceSize && suggestion.IsInsideBoard();

    /// <summary>The result line for <paramref name="shown"/> waiting suggestions and <paramref name="alreadyDrawn"/> hidden ones.</summary>
    public static DetectionWording Wording(int shown, int alreadyDrawn) => (shown, alreadyDrawn) switch
    {
        (0, 0) => DetectionWording.NoneFound,
        (_, 0) => DetectionWording.NoneHidden,
        (0, _) => DetectionWording.AllHidden,
        _ => DetectionWording.SomeHidden,
    };
}
