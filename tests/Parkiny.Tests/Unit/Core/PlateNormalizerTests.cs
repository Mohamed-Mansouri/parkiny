using Parkiny.Shared.Core;

namespace Parkiny.Tests.Unit.Core;

/// <summary>
/// Licence plates (tasks.md T054; data-model.md <c>Vehicle.Plate</c>; FR-021, FR-022, research.md R9):
/// upper-cased, spaces and dashes removed, then 2–15 letters (A–Z) and digits. Vehicle types are
/// Car, Motorcycle, Van.
/// </summary>
public sealed class PlateNormalizerTests
{
    [Theory]
    [InlineData("ab-123-cd", "AB123CD")]
    [InlineData("ab-123 cd", "AB123CD")]
    [InlineData("  AB 123 CD  ", "AB123CD")]
    [InlineData("AB123CD", "AB123CD")]
    [InlineData("a-b", "AB")]
    [InlineData("--", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Plate_is_upper_cased_without_spaces_or_dashes(string? input, string expected)
    {
        Assert.Equal(expected, PlateNormalizer.Normalize(input));
    }

    [Fact]
    public void Same_plate_typed_differently_gives_the_same_value()
    {
        Assert.Equal(PlateNormalizer.Normalize("ab-123 cd"), PlateNormalizer.Normalize("AB123CD"));
    }

    [Theory]
    [InlineData("AB")]                 // 2
    [InlineData("AB123CD")]
    [InlineData("123456789012345")]    // 15
    [InlineData("1234")]
    public void Two_to_fifteen_letters_and_digits_are_valid(string normalized)
    {
        Assert.True(PlateNormalizer.IsValid(normalized));
    }

    [Theory]
    [InlineData("")]
    [InlineData("A")]                  // 1
    [InlineData("1234567890123456")]   // 16
    [InlineData("AB_123")]
    [InlineData("AB.123")]
    [InlineData("ÉT123")]              // letters A–Z only
    [InlineData("ab123")]              // not normalised
    public void Other_values_are_invalid(string normalized)
    {
        Assert.False(PlateNormalizer.IsValid(normalized));
    }

    [Theory]
    [InlineData("ab-123-cd", "Car", VehicleType.Car)]
    [InlineData("AB 12", "motorcycle", VehicleType.Motorcycle)]
    [InlineData("xy-99", "VAN", VehicleType.Van)]
    public void Valid_request_passes(string plate, string type, VehicleType expected)
    {
        var request = new SaveVehicleRequest(plate, type);

        Assert.Empty(VehicleValidator.Validate(request));
        Assert.Equal(expected, VehicleValidator.TypeOf(request));
    }

    [Theory]
    [InlineData("A", "Car", "plate")]
    [InlineData("-- --", "Car", "plate")]
    [InlineData(null, "Car", "plate")]
    [InlineData("AB123", "Truck", "type")]
    [InlineData("AB123", "0", "type")]     // numbers are not type names
    [InlineData("AB123", null, "type")]
    public void Invalid_field_is_named(string? plate, string? type, string field)
    {
        Assert.Equal([field], VehicleValidator.Validate(new SaveVehicleRequest(plate, type)).Keys);
    }
}
