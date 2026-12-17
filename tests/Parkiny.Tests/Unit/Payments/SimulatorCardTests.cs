using Parkiny.Shared.Payments;

namespace Parkiny.Tests.Unit.Payments;

/// <summary>
/// <see cref="SimulatorCard"/> (P-0137, FR-024/FR-025): the format checks of the simulator's card page, which run in the
/// browser only. The numbers are obviously fake test values.
/// </summary>
public sealed class SimulatorCardTests
{
    [Theory]
    [InlineData("1234567890123456", true)]
    [InlineData("1234 5678 9012 3456", true)]
    [InlineData(" 1234  5678 9012 3456 ", true)]
    [InlineData("1234 5678 9012 345", false)]
    [InlineData("1234 5678 9012 34567", false)]
    [InlineData("1234-5678-9012-3456", false)]
    [InlineData("1234 5678 9012 345a", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_card_number_is_16_digits_with_spaces_allowed(string? value, bool expected) =>
        Assert.Equal(expected, SimulatorCard.IsNumber(value));

    [Theory]
    [InlineData("01/26", true)]
    [InlineData("12/29", true)]
    [InlineData(" 12/29 ", true)]
    [InlineData("00/29", false)]
    [InlineData("13/29", false)]
    [InlineData("1/29", false)]
    [InlineData("12/2029", false)]
    [InlineData("1229", false)]
    [InlineData("ab/cd", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void An_expiry_is_MM_slash_YY_with_a_month_from_01_to_12(string? value, bool expected) =>
        Assert.Equal(expected, SimulatorCard.IsExpiry(value));

    [Theory]
    [InlineData("Salma Ben Ali", true)]
    [InlineData("A", true)]
    [InlineData("   ", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_name_is_not_blank(string? value, bool expected) => Assert.Equal(expected, SimulatorCard.IsName(value));

    [Fact]
    public void A_name_is_at_most_50_characters()
    {
        Assert.True(SimulatorCard.IsName(new string('a', 50)));
        Assert.False(SimulatorCard.IsName(new string('a', 51)));
    }

    [Theory]
    [InlineData("0000", true)]
    [InlineData("1234", true)]
    [InlineData("000", false)]
    [InlineData("00000", false)]
    [InlineData("00a0", false)]
    [InlineData(" 000", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_code_is_exactly_4_digits(string? value, bool expected) => Assert.Equal(expected, SimulatorCard.IsCode(value));

    [Theory]
    [InlineData("0000", true)]
    [InlineData("0001", false)]
    [InlineData("1234", false)]
    [InlineData("9999", false)]
    public void Only_0000_pays(string code, bool pays) => Assert.Equal(pays, SimulatorCard.Pays(code));

    [Fact]
    public void The_server_is_only_ever_given_the_outcome()
    {
        // The simulator's request has no field that could carry a card value: one boolean (FR-025).
        var properties = typeof(SimulatorPayRequest).GetProperties().Select(p => (p.Name, p.PropertyType)).ToArray();

        Assert.Equal([(nameof(SimulatorPayRequest.Decline), typeof(bool))], properties);
    }
}
