using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// Zone letters (002 tasks.md T037, research.md B7, D2): given per parking, A … Z then AA, AB …; letters
/// used on any level are skipped.
/// </summary>
public sealed class ZoneLettersTests
{
    [Fact]
    public void The_first_zone_is_A() => Assert.Equal("A", ZoneLetters.Next([]));

    [Fact]
    public void Letters_used_on_other_levels_are_skipped()
    {
        // Level -1 holds A and B, level 0 holds D: the next zone of the parking is C.
        Assert.Equal("C", ZoneLetters.Next(["A", "B", "D"]));
        Assert.Equal("E", ZoneLetters.Next(["a", " b ", "C", "D"]));
    }

    [Fact]
    public void After_Z_comes_AA_then_AB()
    {
        var all = Enumerable.Range(1, 26).Select(ZoneLetters.FromNumber).ToList();
        Assert.Equal("Z", all[^1]);
        Assert.Equal("AA", ZoneLetters.Next(all));
        Assert.Equal("AB", ZoneLetters.Next([.. all, "AA"]));
    }

    [Theory]
    [InlineData(1, "A")]
    [InlineData(26, "Z")]
    [InlineData(27, "AA")]
    [InlineData(52, "AZ")]
    [InlineData(53, "BA")]
    [InlineData(702, "ZZ")]
    [InlineData(703, "AAA")]
    public void Letters_count_like_spreadsheet_columns(int n, string expected) => Assert.Equal(expected, ZoneLetters.FromNumber(n));

    [Theory]
    [InlineData("A", true)]
    [InlineData("ZZZ", true)]
    [InlineData("AAAA", false)]
    [InlineData("a", false)]
    [InlineData("A1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_letter_is_one_to_three_capitals(string? letter, bool valid) => Assert.Equal(valid, ZoneLetters.IsValid(letter));
}
