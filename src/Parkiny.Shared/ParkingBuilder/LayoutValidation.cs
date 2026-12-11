using System.Text.RegularExpressions;

namespace Parkiny.Shared.ParkingBuilder;

/// <summary>
/// Rules of a level's layout (data-model.md Zone, Space, Aisle, Entrance; research.md B7, B13), shared by
/// the builder and the API, which checks them again (same pattern as 001 R9). Errors are keyed by element
/// and field, e.g. <c>spaces[3].code</c>. What needs the rest of the parking (codes and letters used on
/// other levels, ids of other levels) is checked by the API only.
/// </summary>
public static partial class LayoutValidation
{
    public const int CodeMaxLength = 10;

    /// <summary>Auto-fill angles (research.md B6).</summary>
    public static readonly IReadOnlyList<int> Angles = [90, 60, 45, 0];

    // The API's errors carry these (never shown: the builder uses its own localized text).
    public const string IdMessage = "Each element needs its own id.";
    public const string CodeMessage = "A code has 1 to 10 characters: letters, digits and '-'.";
    public const string DuplicateCodeMessage = "Two spaces of the level have this code.";
    public const string LetterMessage = "A zone letter has 1 to 3 letters A-Z.";
    public const string DuplicateLetterMessage = "Two zones of the level have this letter.";
    public const string SizeMessage = "Width and length must be greater than 0.";
    public const string PositionMessage = "The shape must be inside the board.";
    public const string ValueMessage = "This value isn't allowed.";
    public const string ZoneMessage = "The space's zone isn't on this level.";

    /// <summary>A code as stored: trimmed and upper-cased (B7).</summary>
    public static string NormalizeCode(string? code) => (code ?? "").Trim().ToUpperInvariant();

    /// <summary>True for a code that is valid once normalized: 1–10 of A–Z, 0–9 and <c>-</c>.</summary>
    public static bool IsValidCode(string? code) => CodePattern().IsMatch(NormalizeCode(code));

    /// <summary>The layout with codes and letters normalized and missing lists made empty.</summary>
    public static LevelLayout Normalize(LevelLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return new LevelLayout(
            [.. (layout.Zones ?? []).Select(z => z is null ? z! : z with { Letter = NormalizeCode(z.Letter) })],
            [.. (layout.Spaces ?? []).Select(s => s is null ? s! : s with { Code = NormalizeCode(s.Code) })],
            [.. layout.Aisles ?? []],
            [.. layout.Entrances ?? []]);
    }

    /// <summary>Empty = valid. Checks the layout on its own (normalizing codes and letters first).</summary>
    public static IReadOnlyDictionary<string, string[]> Validate(LevelLayout layout)
    {
        var level = Normalize(layout);
        var errors = new Dictionary<string, string[]>();
        var ids = new HashSet<Guid>();

        void Add(string key, string message) => errors.TryAdd(key, [message]);

        void CheckId(string prefix, Guid id)
        {
            if (id == Guid.Empty || !ids.Add(id))
            {
                Add($"{prefix}.id", IdMessage);
            }
        }

        void CheckShape(string prefix, double x, double y, double width, double length, double rotation)
        {
            if (!(width > 0) || !double.IsFinite(width))
            {
                Add($"{prefix}.width", SizeMessage);
            }

            if (!(length > 0) || !double.IsFinite(length))
            {
                Add($"{prefix}.length", SizeMessage);
            }

            if (width > 0 && length > 0 && !new Shape(x, y, width, length, rotation).IsInsideBoard())
            {
                Add($"{prefix}.position", PositionMessage);
            }
        }

        var letters = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < level.Zones.Count; i++)
        {
            var zone = level.Zones[i];
            var prefix = $"zones[{i}]";
            if (zone is null)
            {
                Add(prefix, ValueMessage);
                continue;
            }

            CheckId(prefix, zone.Id);
            if (!ZoneLetters.IsValid(zone.Letter))
            {
                Add($"{prefix}.letter", LetterMessage);
            }
            else if (!letters.Add(zone.Letter!))
            {
                Add($"{prefix}.letter", DuplicateLetterMessage);
            }

            CheckShape(prefix, zone.X, zone.Y, zone.Width, zone.Length, zone.Rotation);
            if (zone.SpaceCount is <= 0)
            {
                Add($"{prefix}.spaceCount", ValueMessage);
            }

            if (zone.Angle is { } angle && !Angles.Contains(angle))
            {
                Add($"{prefix}.angle", ValueMessage);
            }
        }

        var zoneIds = level.Zones.Where(z => z is not null).Select(z => z.Id).ToHashSet();
        var codes = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < level.Spaces.Count; i++)
        {
            var space = level.Spaces[i];
            var prefix = $"spaces[{i}]";
            if (space is null)
            {
                Add(prefix, ValueMessage);
                continue;
            }

            CheckId(prefix, space.Id);
            if (!IsValidCode(space.Code))
            {
                Add($"{prefix}.code", CodeMessage);
            }
            else if (!codes.Add(space.Code!))
            {
                Add($"{prefix}.code", DuplicateCodeMessage);
            }

            if (!Enum.IsDefined(space.Type))
            {
                Add($"{prefix}.type", ValueMessage);
            }

            if (space.ZoneId is { } zoneId && !zoneIds.Contains(zoneId))
            {
                Add($"{prefix}.zoneId", ZoneMessage);
            }

            CheckShape(prefix, space.X, space.Y, space.Width, space.Length, space.Rotation);
        }

        for (var i = 0; i < level.Aisles.Count; i++)
        {
            var aisle = level.Aisles[i];
            var prefix = $"aisles[{i}]";
            if (aisle is null)
            {
                Add(prefix, ValueMessage);
                continue;
            }

            CheckId(prefix, aisle.Id);
            if (!Enum.IsDefined(aisle.Direction))
            {
                Add($"{prefix}.direction", ValueMessage);
            }

            CheckShape(prefix, aisle.X, aisle.Y, aisle.Width, aisle.Length, aisle.Rotation);
        }

        for (var i = 0; i < level.Entrances.Count; i++)
        {
            var entrance = level.Entrances[i];
            var prefix = $"entrances[{i}]";
            if (entrance is null)
            {
                Add(prefix, ValueMessage);
                continue;
            }

            CheckId(prefix, entrance.Id);
            if (!Enum.IsDefined(entrance.Kind))
            {
                Add($"{prefix}.kind", ValueMessage);
            }

            if (!Shape.IsOnBoard(entrance.X, entrance.Y))
            {
                Add($"{prefix}.position", PositionMessage);
            }
        }

        return errors;
    }

    [GeneratedRegex("^[A-Z0-9-]{1,10}$")]
    private static partial Regex CodePattern();
}
