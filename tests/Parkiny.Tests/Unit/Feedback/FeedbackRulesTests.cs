using Parkiny.Shared.Feedback;

namespace Parkiny.Tests.Unit.Feedback;

/// <summary>
/// <see cref="FeedbackRules"/> (006 T002; FR-003–FR-005, FR-010, research R3, R4): limits at both ends after
/// trimming, the reviewer name, the average rounded half up.
/// </summary>
public sealed class FeedbackRulesTests
{
    [Theory]
    [InlineData("Sami Ben Ali", "Sami A.")]
    [InlineData("Sami Ben", "Sami B.")]
    [InlineData("Sami B.", "Sami B.")]
    [InlineData("  Sami   Ben  ", "Sami B.")]
    [InlineData("Sami", "Sami")]
    [InlineData("Élodie Éluard", "Élodie É.")]
    [InlineData("Zoé élan", "Zoé É.")]
    [InlineData("Ines   ben\tsalah", "Ines S.")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void The_reviewer_is_shown_as_first_word_and_initial_of_the_last_word(string name, string expected) =>
        Assert.Equal(expected, FeedbackRules.ReviewerName(name));

    [Fact]
    public void A_missing_name_gives_an_empty_reviewer_name() => Assert.Equal("", FeedbackRules.ReviewerName(null));

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    [InlineData(-1, false)]
    public void Stars_are_1_to_5(int stars, bool valid) => Assert.Equal(valid, FeedbackRules.StarsInRange(stars));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   \t ", null)]
    [InlineData("  très bien  ", "très bien")]
    public void A_blank_comment_is_stored_as_none_and_the_rest_is_trimmed(string? comment, string? expected) =>
        Assert.Equal(expected, FeedbackRules.NormalizeComment(comment));

    [Theory]
    [InlineData(null, 0)]
    [InlineData("  ", 0)]
    [InlineData(" abc ", 3)]
    public void The_length_is_counted_after_trimming(string? text, int expected) =>
        Assert.Equal(expected, FeedbackRules.TrimmedLength(text));

    [Fact]
    public void Limits_are_the_ones_of_the_spec()
    {
        Assert.Equal(500, FeedbackRules.MaxComment);
        Assert.Equal(500, FeedbackRules.MaxReply);
        Assert.Equal((10, 1000), (FeedbackRules.MinDescription, FeedbackRules.MaxDescription));
        Assert.Equal(1000, FeedbackRules.MaxMessage);
        Assert.Equal((5, 300), (FeedbackRules.MinReason, FeedbackRules.MaxReason));
        Assert.Equal(20, FeedbackRules.PageSize);
        Assert.Equal((50, 200), (FeedbackRules.DefaultTexts, FeedbackRules.MaxTexts));
    }

    [Theory]
    [InlineData(13, 4, 3.3)] // 3.25 rounds half up
    [InlineData(17, 4, 4.3)] // 4.25
    [InlineData(10, 3, 3.3)] // 3.333
    [InlineData(11, 3, 3.7)] // 3.667
    [InlineData(5, 1, 5.0)]
    [InlineData(1, 1, 1.0)]
    [InlineData(9, 2, 4.5)]
    [InlineData(44, 10, 4.4)]
    [InlineData(43, 10, 4.3)]
    public void The_average_has_one_decimal_rounded_half_up(long sum, int count, double expected) =>
        Assert.Equal(expected, FeedbackRules.RoundAverage(sum, count));

    [Theory]
    [InlineData(3.25, 3.3)]
    [InlineData(3.24, 3.2)]
    [InlineData(4.95, 5.0)]
    [InlineData(1.0, 1.0)]
    public void A_double_average_rounds_the_same_way(double average, double expected) =>
        Assert.Equal(expected, FeedbackRules.RoundAverage(average));
}
