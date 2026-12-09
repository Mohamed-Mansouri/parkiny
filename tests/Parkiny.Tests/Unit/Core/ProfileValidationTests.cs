using Parkiny.Shared.Core;

namespace Parkiny.Tests.Unit.Core;

/// <summary>
/// Profile rules (tasks.md T049; data-model.md <c>User.DisplayName</c>, <c>User.Phone</c>; research.md R9):
/// display name 2–100 characters after trim; phone optional, E.164 (+ and 8–15 digits), spaces removed.
/// </summary>
public sealed class ProfileValidationTests
{
    [Theory]
    [InlineData("Jo")]
    [InlineData("Mohamed Mansouri")]
    [InlineData("  Ana  ")] // 3 characters after trim
    public void Valid_display_name_passes(string name)
    {
        Assert.Empty(ProfileValidator.Validate(new UpdateProfileRequest(name, null)));
    }

    [Fact]
    public void Display_name_of_100_characters_passes_and_101_fails()
    {
        Assert.Empty(ProfileValidator.Validate(new UpdateProfileRequest(new string('a', 100), null)));
        Assert.Equal([ProfileValidator.DisplayNameField], ProfileValidator.Validate(new UpdateProfileRequest(new string('a', 101), null)).Keys);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("A")]
    [InlineData("  A  ")] // 1 character after trim
    public void Empty_or_too_short_display_name_fails(string? name)
    {
        var errors = ProfileValidator.Validate(new UpdateProfileRequest(name, null));

        Assert.Equal([ProfileValidator.DisplayNameField], errors.Keys);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("+33612345678")]
    [InlineData("+12345678")]          // 8 digits
    [InlineData("+123456789012345")]   // 15 digits
    [InlineData("+33 6 12 34 56 78")]  // spaces allowed on input
    public void Empty_or_e164_phone_passes(string? phone)
    {
        Assert.Empty(ProfileValidator.Validate(new UpdateProfileRequest("Valid Name", phone)));
    }

    [Theory]
    [InlineData("0612345678")]          // no +
    [InlineData("+1234567")]            // 7 digits
    [InlineData("+1234567890123456")]   // 16 digits
    [InlineData("+33-6-12-34-56-78")]   // dashes are not removed
    [InlineData("+33 6 12 AB 56 78")]
    [InlineData("++33612345678")]
    public void Other_phone_fails(string phone)
    {
        var errors = ProfileValidator.Validate(new UpdateProfileRequest("Valid Name", phone));

        Assert.Equal([ProfileValidator.PhoneField], errors.Keys);
    }

    [Fact]
    public void Both_fields_wrong_gives_both_errors()
    {
        var errors = ProfileValidator.Validate(new UpdateProfileRequest(" ", "123"));

        Assert.Equal([ProfileValidator.DisplayNameField, ProfileValidator.PhoneField], errors.Keys.Order());
    }

    [Theory]
    [InlineData("+33 6 12 34 56 78", "+33612345678")]
    [InlineData(" +33612345678 ", "+33612345678")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Phone_is_stored_without_spaces(string? input, string? stored)
    {
        Assert.Equal(stored, ProfileValidator.NormalizePhone(input));
    }

    [Fact]
    public void Display_name_is_stored_trimmed()
    {
        Assert.Equal("Mohamed Mansouri", ProfileValidator.NormalizeDisplayName("  Mohamed Mansouri "));
    }

    [Theory]
    [InlineData("ParkingOwner", Role.ParkingOwner)]
    [InlineData("parkingowner", Role.ParkingOwner)]
    public void Driver_can_add_parking_owner(string value, Role expected)
    {
        var request = new AddRoleRequest(value);

        Assert.Empty(ProfileValidator.Validate(request, [Role.Driver]));
        Assert.Equal(expected, ProfileValidator.RoleOf(request));
    }

    [Theory]
    [InlineData("Administrator")]
    [InlineData("Foo")]
    [InlineData("0")]
    [InlineData("")]
    [InlineData(null)]
    public void Only_driver_or_parking_owner_can_be_added(string? value)
    {
        var errors = ProfileValidator.Validate(new AddRoleRequest(value), [Role.Driver]);

        Assert.Equal([ProfileValidator.RoleNotAllowedMessage], errors[ProfileValidator.RoleField]);
    }

    [Fact]
    public void Role_already_held_is_refused()
    {
        var errors = ProfileValidator.Validate(new AddRoleRequest("Driver"), [Role.Driver]);

        Assert.Equal([ProfileValidator.RoleAlreadyHeldMessage], errors[ProfileValidator.RoleField]);
    }

    [Theory]
    [InlineData(new[] { Role.Driver }, Role.ParkingOwner)]
    [InlineData(new[] { Role.ParkingOwner }, Role.Driver)]
    [InlineData(new[] { Role.Driver, Role.Administrator }, Role.ParkingOwner)]
    public void Holder_of_one_role_is_offered_the_other(Role[] held, Role offered)
    {
        Assert.Equal(offered, ProfileValidator.OtherRoleToOffer(held));
    }

    [Theory]
    [InlineData(new[] { Role.Driver, Role.ParkingOwner })]
    [InlineData(new[] { Role.Administrator })]
    public void Holder_of_both_or_neither_is_offered_nothing(Role[] held)
    {
        Assert.Null(ProfileValidator.OtherRoleToOffer(held));
    }
}
