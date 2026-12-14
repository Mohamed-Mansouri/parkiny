namespace Parkiny.Shared.ParkingBuilder;

/// <summary>
/// Accepted suggestion → Space (003 FR-011, research.md R6, data-model.md "Accepted suggestion → Space"):
/// a Standard space, in service, at the suggestion's geometry. It joins the zone whose rectangle contains
/// its centre (the first in drawing order when zones overlap) and takes that zone's next free code;
/// outside any zone it takes the next free loose code (P01, P02…). Free means not used in the parking.
/// </summary>
public static class SuggestionAcceptance
{
    /// <summary>Prefix of a loose space's code (as the builder's "Place" tool).</summary>
    public const string LoosePrefix = "P";

    /// <summary>
    /// The spaces for <paramref name="suggestions"/>, in order. <paramref name="usedCodes"/> holds every code
    /// of the parking (other levels and this one); codes given here are not given twice.
    /// </summary>
    public static IReadOnlyList<SpaceDto> Accept(IEnumerable<Shape> suggestions, IReadOnlyList<ZoneDto> zones, IEnumerable<string> usedCodes)
    {
        ArgumentNullException.ThrowIfNull(suggestions);
        ArgumentNullException.ThrowIfNull(zones);
        var used = usedCodes.Select(LayoutValidation.NormalizeCode).ToHashSet(StringComparer.Ordinal);
        var spaces = new List<SpaceDto>();
        foreach (var s in suggestions)
        {
            var zone = ZoneOf(s, zones);
            var code = NextCode(zone?.Letter is { Length: > 0 } letter ? letter : LoosePrefix, used);
            spaces.Add(new SpaceDto(Guid.NewGuid(), zone?.Id, code, SpaceType.Standard, false, s.X, s.Y, s.Width, s.Length, s.Rotation));
        }

        return spaces;
    }

    /// <summary>The first zone, in drawing order, whose rectangle contains the suggestion's centre.</summary>
    public static ZoneDto? ZoneOf(Shape suggestion, IReadOnlyList<ZoneDto> zones) =>
        zones.FirstOrDefault(z => new Shape(z.X, z.Y, z.Width, z.Length, z.Rotation).Contains(suggestion.X, suggestion.Y));

    /// <summary>The first free <c>prefix</c> + 2 digits code, which is then marked used.</summary>
    private static string NextCode(string prefix, HashSet<string> used)
    {
        for (var n = 1; ; n++)
        {
            var code = $"{prefix}{n:00}";
            if (used.Add(code))
            {
                return code;
            }
        }
    }
}
