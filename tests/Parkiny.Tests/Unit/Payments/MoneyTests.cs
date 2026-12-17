using System.Globalization;
using Parkiny.Shared.Payments;

namespace Parkiny.Tests.Unit.Payments;

/// <summary><see cref="Money"/>: millimes shown as TND with 3 decimals in the language's format (005 T002; FR-011).</summary>
public sealed class MoneyTests
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    [Theory]
    [InlineData(3500, "3,500 TND", "3.500 TND")]
    [InlineData(0, "0,000 TND", "0.000 TND")]
    [InlineData(1, "0,001 TND", "0.001 TND")]
    [InlineData(250, "0,250 TND", "0.250 TND")]
    public void Amounts_have_three_decimals_and_the_currency(int millimes, string french, string english)
    {
        Assert.Equal(french, Money.Format(millimes, French));
        Assert.Equal(english, Money.Format(millimes, English));
    }

    [Fact]
    public void Large_amounts_use_the_languages_thousands_separator()
    {
        Assert.Equal("1,234.500 TND", Money.Format(1_234_500, English));
        Assert.Equal($"1{French.NumberFormat.NumberGroupSeparator}234,500 TND", Money.Format(1_234_500, French));
    }
}
