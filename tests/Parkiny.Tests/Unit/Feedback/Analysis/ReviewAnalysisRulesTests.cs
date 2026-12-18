using Parkiny.Shared.Feedback;

namespace Parkiny.Tests.Unit.Feedback.Analysis;

/// <summary><see cref="ReviewAnalysisRules"/> (009 T001): bits, wire codes and limits.</summary>
public sealed class ReviewAnalysisRulesTests
{
    [Fact]
    public void Every_theme_has_its_bit_and_its_code_and_round_trips()
    {
        var expected = new Dictionary<ReviewTheme, (int Bit, string Code)>
        {
            [ReviewTheme.Cleanliness] = (1, "cleanliness"),
            [ReviewTheme.Safety] = (2, "safety"),
            [ReviewTheme.Price] = (4, "price"),
            [ReviewTheme.Access] = (8, "access"),
            [ReviewTheme.Lighting] = (16, "lighting"),
            [ReviewTheme.Availability] = (32, "availability"),
            [ReviewTheme.Staff] = (64, "staff"),
            [ReviewTheme.Other] = (128, "other"),
        };

        Assert.Equal(expected.Keys.OrderBy(t => (int)t), ReviewAnalysisRules.Themes.OrderBy(t => (int)t));
        foreach (var (theme, (bit, code)) in expected)
        {
            Assert.Equal(bit, (int)theme);
            Assert.Equal(code, ReviewAnalysisRules.ThemeCode(theme));
            Assert.True(ReviewAnalysisRules.TryParseTheme(code, out var parsed));
            Assert.Equal(theme, parsed);
        }

        Assert.Equal(ReviewAnalysisRules.AllThemesMask, ReviewAnalysisRules.ToBits(ReviewAnalysisRules.Themes));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Price")]
    [InlineData("parking")]
    [InlineData(null)]
    public void An_unknown_theme_code_is_refused(string? code) =>
        Assert.False(ReviewAnalysisRules.TryParseTheme(code, out _));

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(7, true)]
    [InlineData(15, false)]
    [InlineData(255, false)]
    [InlineData(256, false)]
    [InlineData(-1, false)]
    public void A_theme_set_holds_one_to_three_known_themes(int bits, bool valid) =>
        Assert.Equal(valid, ReviewAnalysisRules.IsValidThemeSet(bits));

    [Fact]
    public void Themes_of_a_bit_set_come_back_in_display_order()
    {
        Assert.Equal(
            [ReviewTheme.Cleanliness, ReviewTheme.Price, ReviewTheme.Staff],
            ReviewAnalysisRules.ThemesOf(1 | 4 | 64));
    }

    [Fact]
    public void Sentiments_flags_and_sources_round_trip_on_their_codes()
    {
        foreach (var s in Enum.GetValues<ReviewSentiment>())
        {
            Assert.True(ReviewAnalysisRules.TryParseSentiment(ReviewAnalysisRules.SentimentCode(s), out var back));
            Assert.Equal(s, back);
        }

        foreach (var f in Enum.GetValues<ReviewFlagCode>())
        {
            Assert.True(ReviewAnalysisRules.TryParseFlag(ReviewAnalysisRules.FlagCodeText(f), out var back));
            Assert.Equal(f, back);
        }

        Assert.Equal((byte)0, (byte)ReviewSentiment.Negative);
        Assert.Equal((byte)2, (byte)ReviewSentiment.Positive);
        Assert.Equal("rules", ReviewAnalysisRules.SourceCode(AnalysisSource.Rules));
        Assert.Equal("ai", ReviewAnalysisRules.SourceCode(AnalysisSource.Ai));
        Assert.False(ReviewAnalysisRules.TryParseSentiment("happy", out _));
        Assert.False(ReviewAnalysisRules.TryParseFlag("rude", out _));
    }

    [Fact]
    public void The_limits_and_codes_are_the_specified_ones()
    {
        Assert.Equal(5, ReviewAnalysisRules.MinimumReviews);
        Assert.Equal(50, ReviewAnalysisRules.MaxReviews);
        Assert.Equal(500, ReviewAnalysisRules.MaxText);
        Assert.Equal(600, ReviewAnalysisRules.MaxSummary);
        Assert.Equal(200, ReviewAnalysisRules.MaxSuggestion);
        Assert.Equal(120, ReviewAnalysisRules.MaxFlagReason);
        Assert.Equal(["ai_off", "ai_busy", "ai_failed", "ai_timeout"], ReviewAnalysisRules.AiNotes);
        Assert.Equal("analysis_running", ReviewAnalysisRules.AnalysisRunning);
        Assert.Equal("not_enough_reviews", ReviewAnalysisRules.NotEnoughReviews);
    }
}
