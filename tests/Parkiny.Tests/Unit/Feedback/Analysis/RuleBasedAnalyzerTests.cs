using Parkiny.Api.Modules.Reviews.Analysis;
using Parkiny.Shared.Feedback;

namespace Parkiny.Tests.Unit.Feedback.Analysis;

/// <summary><see cref="RuleBasedAnalyzer"/> (009 T005, R6): stars give the sentiment, FR/EN keywords give the themes.</summary>
public sealed class RuleBasedAnalyzerTests
{
    [Theory]
    [InlineData(1, ReviewSentiment.Negative)]
    [InlineData(2, ReviewSentiment.Negative)]
    [InlineData(3, ReviewSentiment.Neutral)]
    [InlineData(4, ReviewSentiment.Positive)]
    [InlineData(5, ReviewSentiment.Positive)]
    public void Stars_give_the_sentiment(int stars, ReviewSentiment expected) =>
        Assert.Equal(expected, RuleBasedAnalyzer.Tag(stars, "x").Sentiment);

    [Theory]
    [InlineData("Parking très propre", ReviewTheme.Cleanliness)]
    [InlineData("Clean and tidy", ReviewTheme.Cleanliness)]
    [InlineData("Je me sens en sécurité", ReviewTheme.Safety)]
    [InlineData("Felt very safe here", ReviewTheme.Safety)]
    [InlineData("Un tarif correct", ReviewTheme.Price)]
    [InlineData("Way too expensive", ReviewTheme.Price)]
    [InlineData("La barrière est lente", ReviewTheme.Access)]
    [InlineData("The entrance is narrow", ReviewTheme.Access)]
    [InlineData("Un éclairage faible", ReviewTheme.Lighting)]
    [InlineData("It is dark inside", ReviewTheme.Lighting)]
    [InlineData("Toujours complet", ReviewTheme.Availability)]
    [InlineData("Always full on Saturday", ReviewTheme.Availability)]
    [InlineData("Un agent aimable", ReviewTheme.Staff)]
    [InlineData("The staff was rude", ReviewTheme.Staff)]
    public void Every_keyword_family_matches_in_french_and_in_english(string text, ReviewTheme expected) =>
        Assert.Equal((int)expected, RuleBasedAnalyzer.ThemesOf(text));

    [Fact]
    public void Accents_and_case_do_not_matter_and_a_long_keyword_matches_a_word_start()
    {
        Assert.Equal((int)ReviewTheme.Lighting, RuleBasedAnalyzer.ThemesOf("ÉCLAIRAGE"));
        Assert.Equal((int)ReviewTheme.Safety, RuleBasedAnalyzer.ThemesOf("La SÉCURITÉ"));
        Assert.Equal((int)ReviewTheme.Cleanliness, RuleBasedAnalyzer.ThemesOf("Quelle propreté !"));
    }

    [Fact]
    public void A_short_keyword_needs_the_whole_word()
    {
        // « vol » must not match « volume », « lit » must not match « literie ».
        Assert.Equal((int)ReviewTheme.Other, RuleBasedAnalyzer.ThemesOf("Le volume de la musique, la literie"));
    }

    [Fact]
    public void No_match_gives_other()
    {
        Assert.Equal((int)ReviewTheme.Other, RuleBasedAnalyzer.ThemesOf("Bof."));
        Assert.Equal((int)ReviewTheme.Other, RuleBasedAnalyzer.ThemesOf(""));
        Assert.Equal((int)ReviewTheme.Other, RuleBasedAnalyzer.ThemesOf(null));
    }

    [Fact]
    public void More_than_three_matching_themes_keep_the_three_with_the_most_hits_then_the_fixed_order()
    {
        // price x2, staff x1, access x1, lighting x1, cleanliness x1: price first, then the fixed order (cleanliness, access).
        var bits = RuleBasedAnalyzer.ThemesOf("prix tarif personnel entrée éclairage propre");
        Assert.Equal(
            [ReviewTheme.Cleanliness, ReviewTheme.Price, ReviewTheme.Access],
            ReviewAnalysisRules.ThemesOf(bits));
    }

    [Fact]
    public void The_analyzer_returns_only_a_sentiment_and_themes()
    {
        var tag = RuleBasedAnalyzer.Tag(2, "Sale et cher");
        Assert.Equal(ReviewSentiment.Negative, tag.Sentiment);
        // SC-004: the result type has no room for a summary, a suggestion or a flag.
        Assert.Equal(["Sentiment", "ThemeBits"], typeof(ReviewTagResult).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.True(ReviewAnalysisRules.IsValidThemeSet(tag.ThemeBits));
    }
}
