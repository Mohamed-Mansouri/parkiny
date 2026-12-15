using Parkiny.Shared.Bookings;

namespace Parkiny.Tests.Unit.Bookings;

/// <summary><see cref="CheckInCode"/> (004 T009; research.md R2, D4): alphabet, display and forgiving parsing.</summary>
public sealed class CheckInCodeTests
{
    [Fact]
    public void New_codes_are_10_crockford_characters_and_differ()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => CheckInCode.New()).ToList();

        Assert.All(codes, c =>
        {
            Assert.Equal(CheckInCode.Length, c.Length);
            Assert.All(c, ch => Assert.Contains(ch, CheckInCode.Alphabet));
        });
        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact]
    public void The_alphabet_has_no_I_L_O_or_U() =>
        Assert.DoesNotContain(CheckInCode.Alphabet, c => c is 'I' or 'L' or 'O' or 'U');

    [Fact]
    public void Codes_are_shown_in_two_groups_and_the_qr_holds_the_prefix()
    {
        Assert.Equal("ABCDE-FGHJK", CheckInCode.Display("ABCDEFGHJK"));
        Assert.Equal("PARKINY:ABCDEFGHJK", CheckInCode.QrText("ABCDEFGHJK"));
    }

    [Theory]
    [InlineData("ABCDEFGHJK")]
    [InlineData("PARKINY:ABCDEFGHJK")]
    [InlineData("parkiny:abcdefghjk")]
    [InlineData("ABCDE-FGHJK")]
    [InlineData("  abcde fghjk ")]
    public void Scanned_and_typed_forms_read_the_same(string input)
    {
        Assert.True(CheckInCode.TryParse(input, out var code));
        Assert.Equal("ABCDEFGHJK", code);
    }

    [Fact]
    public void Look_alike_letters_read_as_digits()
    {
        Assert.True(CheckInCode.TryParse("OIL23-45678", out var code));
        Assert.Equal("0112345678", code);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("ABCDEFGHJ")]
    [InlineData("ABCDEFGHJKM")]
    [InlineData("ABCDEFGHJU")]
    [InlineData("ABCDE_FGHJK")]
    [InlineData("OTHER:ABCDEFGHJK")]
    public void Anything_else_is_not_a_code(string? input) =>
        Assert.False(CheckInCode.TryParse(input, out _));
}
