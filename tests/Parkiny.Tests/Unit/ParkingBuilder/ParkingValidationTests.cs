using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// A parking's details (002 tasks.md T020, data-model.md Parking and Level, research.md B13): name 2–100,
/// address 5–200, location empty or both coordinates in range, valid opening hours, first level name 1–30;
/// text is trimmed before it is measured.
/// </summary>
public sealed class ParkingValidationTests
{
    private static SaveParkingRequest Valid(
        string? name = "Parking Lac 2",
        string? address = "Rue du Lac Léman, Tunis",
        decimal? lat = 36.8381m,
        decimal? lng = 10.2386m,
        IReadOnlyList<OpeningPeriodDto>? periods = null) =>
        new(name, address, lat, lng, false, periods ?? [new("Monday", "07:00", "22:00")]);

    private static string Of(int length) => new('a', length);

    [Fact]
    public void A_complete_parking_is_valid() => Assert.Empty(ParkingValidation.Validate(Valid()));

    [Fact]
    public void A_draft_may_have_no_location_and_no_hours() =>
        Assert.Empty(ParkingValidation.Validate(Valid(lat: null, lng: null, periods: [])));

    public static TheoryData<SaveParkingRequest, string> Invalid => new()
    {
        { Valid(name: null), ParkingValidation.NameField },
        { Valid(name: " a "), ParkingValidation.NameField },
        { Valid(name: Of(101)), ParkingValidation.NameField },
        { Valid(address: "Tuni"), ParkingValidation.AddressField },
        { Valid(address: "    "), ParkingValidation.AddressField },
        { Valid(address: Of(201)), ParkingValidation.AddressField },
        { Valid(lat: 36.8m, lng: null), ParkingValidation.LocationField },
        { Valid(lat: null, lng: 10.2m), ParkingValidation.LocationField },
        { Valid(lat: 90.1m), ParkingValidation.LocationField },
        { Valid(lng: -180.5m), ParkingValidation.LocationField },
        { Valid(periods: [new("Monday", "08:00", "08:00")]), ParkingValidation.PeriodsField },
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public void Each_rule_names_its_field(SaveParkingRequest request, string field) =>
        Assert.Equal([field], ParkingValidation.Validate(request).Keys);

    [Fact]
    public void Limits_are_inclusive_after_trimming()
    {
        Assert.Empty(ParkingValidation.Validate(Valid(name: "  " + Of(2) + "  ", address: Of(5))));
        Assert.Empty(ParkingValidation.Validate(Valid(name: Of(100), address: Of(200), lat: -90, lng: 180)));
    }

    [Fact]
    public void Every_wrong_field_is_reported_at_once()
    {
        var errors = ParkingValidation.Validate(new SaveParkingRequest("", "", 1m, null, false, [new("Monday", "x", "y")]));

        Assert.Equal(
            new[] { ParkingValidation.NameField, ParkingValidation.AddressField, ParkingValidation.LocationField, ParkingValidation.PeriodsField }.Order(),
            errors.Keys.Order());
    }

    [Theory]
    [InlineData("Niveau 0", true)]
    [InlineData("-1", true)]
    [InlineData(" ", false)]
    [InlineData(null, false)]
    public void Create_also_checks_the_first_level_name(string? levelName, bool valid)
    {
        var parking = Valid();
        var request = new CreateParkingRequest(
            parking.Name, parking.Address, parking.Latitude, parking.Longitude, parking.AlwaysOpen, parking.Periods, levelName);

        var errors = ParkingValidation.Validate(request);

        Assert.Equal(valid ? [] : [ParkingValidation.FirstLevelNameField], errors.Keys);
    }

    [Fact]
    public void A_level_name_has_1_to_30_characters()
    {
        Assert.True(ParkingValidation.IsValidLevelName(Of(30)));
        Assert.False(ParkingValidation.IsValidLevelName(Of(31)));
    }
}
