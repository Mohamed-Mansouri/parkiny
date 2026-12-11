namespace Parkiny.Shared.ParkingBuilder;

/// <summary>
/// Rules of a parking's details (data-model.md <c>Parking.Name</c>, <c>Parking.Address</c>,
/// <c>Parking.Latitude</c>, <c>Parking.Longitude</c>, <c>Level.Name</c>; research.md B13), shared by the
/// details form and the API, which checks them again (same pattern as 001 R9). The location may be empty
/// while the parking is a draft: it is required only to publish (FR-015).
/// </summary>
public static class ParkingValidation
{
    public const string NameField = "name";
    public const string AddressField = "address";
    public const string LocationField = "location";
    public const string PeriodsField = "periods";
    public const string FirstLevelNameField = "firstLevelName";

    public const int NameMin = 2;
    public const int NameMax = 100;
    public const int AddressMin = 5;
    public const int AddressMax = 200;
    public const int LevelNameMin = 1;
    public const int LevelNameMax = 30;

    // The API's errors carry these (never shown: the client uses its own localized text per field).
    public const string NameMessage = "The name must have 2 to 100 characters.";
    public const string AddressMessage = "The address must have 5 to 200 characters.";
    public const string LocationMessage = "Place the pin on the map, or leave the location empty.";
    public const string PeriodsMessage = "Each day has at most one period, with valid times and a close time different from the open time.";
    public const string LevelNameMessage = "The level name must have 1 to 30 characters.";
    public const string LevelNameUsedMessage = "Another level of the parking already has this name.";
    public const string LevelOrderMessage = "Give every level of the parking exactly once.";
    public const string LevelIdsField = "levelIds";

    /// <summary>Empty = valid. Keys are camelCase field names, ready for the problem's <c>errors</c>.</summary>
    public static IReadOnlyDictionary<string, string[]> Validate(SaveParkingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();

        if (!HasLength(request.Name, NameMin, NameMax))
        {
            errors[NameField] = [NameMessage];
        }

        if (!HasLength(request.Address, AddressMin, AddressMax))
        {
            errors[AddressField] = [AddressMessage];
        }

        if (!IsValidLocation(request.Latitude, request.Longitude))
        {
            errors[LocationField] = [LocationMessage];
        }

        if (!OpeningHours.IsValid(request.Periods))
        {
            errors[PeriodsField] = [PeriodsMessage];
        }

        return errors;
    }

    /// <summary>The rules of <see cref="Validate(SaveParkingRequest)"/> plus the first level's name.</summary>
    public static IReadOnlyDictionary<string, string[]> Validate(CreateParkingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>(Validate(request.Parking));
        if (!IsValidLevelName(request.FirstLevelName))
        {
            errors[FirstLevelNameField] = [LevelNameMessage];
        }

        return errors;
    }

    /// <summary>A level name: trimmed, 1–30 characters (uniqueness in the parking is checked by the API).</summary>
    public static bool IsValidLevelName(string? name) => HasLength(name, LevelNameMin, LevelNameMax);

    /// <summary>
    /// No location yet (both null), or a point on the map: latitude −90…90 and longitude −180…180. One
    /// without the other is invalid.
    /// </summary>
    public static bool IsValidLocation(decimal? latitude, decimal? longitude) =>
        (latitude, longitude) switch
        {
            (null, null) => true,
            ({ } lat, { } lng) => lat is >= -90 and <= 90 && lng is >= -180 and <= 180,
            _ => false,
        };

    /// <summary>The text as stored: trimmed (null becomes "").</summary>
    public static string Clean(string? text) => (text ?? "").Trim();

    private static bool HasLength(string? text, int min, int max) => Clean(text).Length is var n && n >= min && n <= max;
}
