using System.Globalization;
using Parkiny.Shared.Payments;

namespace Parkiny.Tests.Unit.Payments;

/// <summary><see cref="RateRules"/>: the « Tarifs » input and the stored range (005 T002; FR-002; R2).</summary>
public sealed class RateRulesTests
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    [Theory]
    [InlineData("2,500", 2500)]
    [InlineData("2.500", 2500)]
    [InlineData("2,5", 2500)]
    [InlineData("2", 2000)]
    [InlineData(" 0,100 ", 100)]
    [InlineData(",75", 750)]
    [InlineData("100", 100_000)]
    [InlineData("100,000", 100_000)]
    [InlineData("007,250", 7250)]
    public void French_rates_are_read_in_millimes(string text, int millimes)
    {
        Assert.Equal(RateInput.Ok, RateRules.Parse(text, French, out var read));
        Assert.Equal(millimes, read);
    }

    [Theory]
    [InlineData("2.500", 2500)]
    [InlineData("12.345", 12_345)]
    [InlineData("0.1", 100)]
    public void English_rates_use_the_dot(string text, int millimes)
    {
        Assert.Equal(RateInput.Ok, RateRules.Parse(text, English, out var read));
        Assert.Equal(millimes, read);
    }

    [Theory]
    [InlineData("", RateInput.Empty)]
    [InlineData("   ", RateInput.Empty)]
    [InlineData(null, RateInput.Empty)]
    [InlineData("abc", RateInput.Invalid)]
    [InlineData("-2", RateInput.Invalid)]
    [InlineData("+2", RateInput.Invalid)]
    [InlineData("1 000", RateInput.Invalid)]
    [InlineData("1,2,3", RateInput.Invalid)]
    [InlineData(",", RateInput.Invalid)]
    [InlineData("1,2345", RateInput.TooManyDecimals)]
    [InlineData("0", RateInput.OutOfRange)]
    [InlineData("0,099", RateInput.OutOfRange)]
    [InlineData("100,001", RateInput.OutOfRange)]
    [InlineData("200000", RateInput.OutOfRange)]
    [InlineData("99999999999", RateInput.OutOfRange)]
    public void Other_inputs_are_refused_with_their_reason(string? text, RateInput expected) =>
        Assert.Equal(expected, RateRules.Parse(text, French, out _));

    [Fact]
    public void English_doesnt_take_the_comma_as_a_decimal_mark() =>
        Assert.Equal(RateInput.Invalid, RateRules.Parse("2,500", English, out _));

    [Theory]
    [InlineData(99, false)]
    [InlineData(100, true)]
    [InlineData(100_000, true)]
    [InlineData(100_001, false)]
    [InlineData(-1, false)]
    public void Stored_rates_are_within_the_range(int millimes, bool valid) =>
        Assert.Equal(valid, RateRules.IsValid(millimes));

    [Fact]
    public void The_form_shows_three_decimals_in_the_language()
    {
        Assert.Equal("2,500", RateRules.ToInput(2500, French));
        Assert.Equal("2.500", RateRules.ToInput(2500, English));
        Assert.Equal("100,000", RateRules.ToInput(100_000, French));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(2500)]
    [InlineData(12_345)]
    [InlineData(100_000)]
    public void A_shown_rate_reads_back_the_same(int millimes)
    {
        foreach (var culture in new[] { French, English })
        {
            Assert.Equal(RateInput.Ok, RateRules.Parse(RateRules.ToInput(millimes, culture), culture, out var read));
            Assert.Equal(millimes, read);
        }
    }
}
