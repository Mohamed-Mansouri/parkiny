using System.Text.RegularExpressions;

namespace Parkiny.Shared.Core;

/// <summary>A Driver's vehicle as the API returns it (contracts/api.md "My vehicles").</summary>
public sealed record VehicleDto(Guid Id, string Plate, VehicleType Type);

/// <summary>
/// Body of <c>POST /api/core/me/vehicles</c> and <c>PUT /api/core/me/vehicles/{id}</c>. The type is
/// read as a string so an unknown value becomes a validation error, not a deserialization error.
/// </summary>
public sealed record SaveVehicleRequest(string? Plate, string? Type);

/// <summary>
/// Licence plate normalisation (data-model.md <c>Vehicle.Plate</c>, FR-021, FR-022, research.md R9):
/// the Arabic word تونس (Tunisia) becomes <c>TU</c>, then upper-case, spaces and dashes removed, then
/// 2–15 letters (A–Z) and digits, so the same plate typed differently counts as a duplicate
/// ("123 تونس 4567" = "123 TU 4567" = <c>123TU4567</c>). No other Arabic text is accepted.
/// </summary>
public static partial class PlateNormalizer
{
    public const int MinLength = 2;
    public const int MaxLength = 15;

    /// <summary>"Tunisia" in Arabic, as written on Tunisian plates.</summary>
    public const string TunisiaArabic = "تونس";

    /// <summary>What <see cref="TunisiaArabic"/> becomes.</summary>
    public const string TunisiaLatin = "TU";

    /// <summary>
    /// The plate as stored: تونس replaced by TU, upper-case, without spaces, dashes or the invisible
    /// left-to-right / right-to-left marks that mixed Arabic and Latin input often carries; "" when
    /// nothing is left.
    /// </summary>
    public static string Normalize(string? plate) =>
        string.Concat((plate ?? "").Replace(TunisiaArabic, TunisiaLatin, StringComparison.Ordinal)
                .Where(c => !char.IsWhiteSpace(c) && c != '-' && !IsDirectionMark(c)))
            .ToUpperInvariant();

    // LEFT-TO-RIGHT MARK, RIGHT-TO-LEFT MARK, ARABIC LETTER MARK: formatting only, never part of a plate.
    private static bool IsDirectionMark(char c) => c is '‎' or '‏' or '؜';

    /// <summary>True when a normalised plate has 2–15 characters, each A–Z or 0–9.</summary>
    public static bool IsValid(string normalized) => Allowed().IsMatch(normalized);

    [GeneratedRegex("^[A-Z0-9]{2,15}$")]
    private static partial Regex Allowed();
}

/// <summary>Vehicle rules, shared by the vehicles page and the API (FR-021, R9).</summary>
public static class VehicleValidator
{
    public const string PlateField = "plate";
    public const string TypeField = "type";

    public const string PlateMessage = "The licence plate must have 2 to 15 letters and digits (spaces and dashes are ignored).";
    public const string TypeMessage = "Choose a vehicle type: Car, Motorcycle or Van.";

    /// <summary>Empty = valid. Keys are camelCase field names, ready for the problem's <c>errors</c>.</summary>
    public static IReadOnlyDictionary<string, string[]> Validate(SaveVehicleRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();

        if (!PlateNormalizer.IsValid(PlateNormalizer.Normalize(request.Plate)))
        {
            errors[PlateField] = [PlateMessage];
        }

        if (!TryParseType(request.Type, out _))
        {
            errors[TypeField] = [TypeMessage];
        }

        return errors;
    }

    /// <summary>The type of a request that passed <see cref="Validate"/>.</summary>
    /// <exception cref="InvalidOperationException">The type is not a vehicle type name.</exception>
    public static VehicleType TypeOf(SaveVehicleRequest request) =>
        TryParseType(request.Type, out var type)
            ? type
            : throw new InvalidOperationException("The vehicle request is not valid; call Validate first.");

    // Names only (case-insensitive): no numbers, which Enum.TryParse would accept.
    private static bool TryParseType(string? value, out VehicleType type)
    {
        foreach (var candidate in Enum.GetValues<VehicleType>())
        {
            if (string.Equals(candidate.ToString(), value, StringComparison.OrdinalIgnoreCase))
            {
                type = candidate;
                return true;
            }
        }

        type = default;
        return false;
    }
}
