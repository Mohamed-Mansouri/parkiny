using System.Text.Json;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Unit.Core;

/// <summary>
/// Onboarding validator (tasks.md T032, contracts/api.md "Onboarding", FR-003): 1–2 distinct role names,
/// Driver / ParkingOwner only; anything else is an error under <c>roles</c>.
/// </summary>
public sealed class OnboardingRequestTests
{
    [Theory]
    [InlineData("Driver", new[] { Role.Driver })]
    [InlineData("ParkingOwner", new[] { Role.ParkingOwner })]
    [InlineData("Driver,ParkingOwner", new[] { Role.Driver, Role.ParkingOwner })]
    [InlineData("ParkingOwner,Driver", new[] { Role.ParkingOwner, Role.Driver })]
    [InlineData("driver", new[] { Role.Driver })]
    [InlineData("PARKINGOWNER,driver", new[] { Role.ParkingOwner, Role.Driver })]
    public void Valid_choices_have_no_errors_and_give_the_roles(string roleList, Role[] expected)
    {
        var request = Request(roleList);

        Assert.Empty(OnboardingValidator.Validate(request));
        Assert.Equal(expected, OnboardingValidator.Roles(request));
    }

    [Fact]
    public void Missing_roles_is_required()
    {
        AssertOnlyRolesErrors(new OnboardingRequest(null), OnboardingValidator.RequiredMessage);
    }

    [Fact]
    public void Empty_list_is_required()
    {
        AssertOnlyRolesErrors(Request(""), OnboardingValidator.RequiredMessage);
    }

    [Fact]
    public void More_than_two_roles_is_too_many()
    {
        AssertOnlyRolesErrors(Request("Driver,ParkingOwner,Driver"),
            OnboardingValidator.TooManyMessage, OnboardingValidator.DuplicateMessage);
    }

    [Theory]
    [InlineData("Driver,Driver")]
    [InlineData("Driver,driver")]
    public void Duplicate_role_is_rejected(string roleList)
    {
        AssertOnlyRolesErrors(Request(roleList), OnboardingValidator.DuplicateMessage);
    }

    [Theory]
    [InlineData("Administrator")]
    [InlineData("administrator")]
    [InlineData("Driver,Administrator")]
    public void Administrator_cannot_be_chosen(string roleList)
    {
        AssertOnlyRolesErrors(Request(roleList), OnboardingValidator.AdministratorMessage);
    }

    [Theory]
    [InlineData("Foo")]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData(" Driver")]
    [InlineData("Driver, ParkingOwner")] // one value holding a comma-joined pair
    public void Unknown_value_is_an_error_naming_it(string value)
    {
        AssertOnlyRolesErrors(new OnboardingRequest([value]), OnboardingValidator.UnknownMessage(value));
    }

    [Fact]
    public void Null_value_in_the_list_is_unknown()
    {
        AssertOnlyRolesErrors(new OnboardingRequest([null!]), OnboardingValidator.UnknownMessage(null));
    }

    [Fact]
    public void Unknown_value_next_to_a_valid_role_is_still_rejected()
    {
        AssertOnlyRolesErrors(Request("Driver,Foo"), OnboardingValidator.UnknownMessage("Foo"));
    }

    [Fact]
    public void Unknown_value_in_json_body_reads_fine_and_fails_validation()
    {
        // The API reads roles as strings: "Foo" must reach the validator, not fail deserialization.
        var request = JsonSerializer.Deserialize<OnboardingRequest>("""{ "roles": ["Driver", "Foo"] }""", JsonSerializerOptions.Web)!;

        Assert.Equal(["Driver", "Foo"], request.Roles);
        AssertOnlyRolesErrors(request, OnboardingValidator.UnknownMessage("Foo"));
    }

    [Fact]
    public void Roles_of_an_invalid_request_throws()
    {
        Assert.Throws<InvalidOperationException>(() => OnboardingValidator.Roles(Request("Administrator")));
    }

    private static OnboardingRequest Request(string roleList) =>
        new(roleList.Split(',', StringSplitOptions.RemoveEmptyEntries));

    private static void AssertOnlyRolesErrors(OnboardingRequest request, params string[] expected)
    {
        var errors = OnboardingValidator.Validate(request);

        var field = Assert.Single(errors);
        Assert.Equal(OnboardingValidator.RolesField, field.Key);
        Assert.Equal(expected.Order(), field.Value.Order());
    }
}
