using Parkiny.Api.Modules.Reviews.Analysis;
using Parkiny.Shared.Feedback;

namespace Parkiny.Tests.Unit.Feedback.Analysis;

/// <summary><see cref="ReviewNumbers"/> (009 T006, D2): shares, theme counts and sentiments, top themes.</summary>
public sealed class ReviewNumbersTests
{
    private static ReviewTagResult Tag(ReviewSentiment sentiment, params ReviewTheme[] themes) =>
        new(sentiment, ReviewAnalysisRules.ToBits(themes));

    private static List<ReviewTagResult> Many(ReviewSentiment sentiment, int count, params ReviewTheme[] themes) =>
        Enumerable.Range(0, count).Select(_ => Tag(sentiment, themes)).ToList();

    [Fact]
    public void Seven_reviews_give_57_29_14()
    {
        var tags = Many(ReviewSentiment.Positive, 4, ReviewTheme.Other);
        tags.AddRange(Many(ReviewSentiment.Neutral, 2, ReviewTheme.Other));
        tags.AddRange(Many(ReviewSentiment.Negative, 1, ReviewTheme.Other));

        Assert.Equal(new ReviewSharesDto(57, 29, 14), ReviewNumbers.Shares(tags));
    }

    [Fact]
    public void Three_equal_thirds_give_the_extra_point_to_positive()
    {
        var tags = Many(ReviewSentiment.Positive, 1, ReviewTheme.Other);
        tags.AddRange(Many(ReviewSentiment.Neutral, 1, ReviewTheme.Other));
        tags.AddRange(Many(ReviewSentiment.Negative, 1, ReviewTheme.Other));

        Assert.Equal(new ReviewSharesDto(34, 33, 33), ReviewNumbers.Shares(tags));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(11)]
    [InlineData(50)]
    public void The_shares_always_add_up_to_100(int n)
    {
        var tags = Many(ReviewSentiment.Positive, n / 2, ReviewTheme.Other);
        tags.AddRange(Many(ReviewSentiment.Neutral, n / 3, ReviewTheme.Other));
        tags.AddRange(Many(ReviewSentiment.Negative, n - tags.Count, ReviewTheme.Other));

        var shares = ReviewNumbers.Shares(tags);
        Assert.Equal(100, shares.Positive + shares.Neutral + shares.Negative);
    }

    [Fact]
    public void A_review_with_two_themes_is_counted_in_both()
    {
        var tags = new List<ReviewTagResult> { Tag(ReviewSentiment.Positive, ReviewTheme.Cleanliness, ReviewTheme.Price) };

        var themes = ReviewNumbers.Themes(tags);

        Assert.Equal(
            [new ReviewThemeDto("cleanliness", 1, "positive"), new ReviewThemeDto("price", 1, "positive")],
            themes);
    }

    [Fact]
    public void A_sentiment_tie_gives_neutral_and_the_most_frequent_wins_otherwise()
    {
        var tie = new List<ReviewTagResult>
        {
            Tag(ReviewSentiment.Positive, ReviewTheme.Price),
            Tag(ReviewSentiment.Negative, ReviewTheme.Price),
        };
        Assert.Equal("neutral", ReviewNumbers.Themes(tie).Single().Sentiment);

        var majority = new List<ReviewTagResult>
        {
            Tag(ReviewSentiment.Negative, ReviewTheme.Price),
            Tag(ReviewSentiment.Negative, ReviewTheme.Price),
            Tag(ReviewSentiment.Positive, ReviewTheme.Price),
        };
        Assert.Equal(new ReviewThemeDto("price", 3, "negative"), ReviewNumbers.Themes(majority).Single());
    }

    [Fact]
    public void The_top_themes_are_five_by_count_then_the_fixed_order_and_other_only_when_among_them()
    {
        var tags = new List<ReviewTagResult>();
        tags.AddRange(Many(ReviewSentiment.Positive, 3, ReviewTheme.Staff));
        tags.AddRange(Many(ReviewSentiment.Positive, 2, ReviewTheme.Price));
        foreach (var theme in new[] { ReviewTheme.Cleanliness, ReviewTheme.Safety, ReviewTheme.Access, ReviewTheme.Lighting })
        {
            tags.AddRange(Many(ReviewSentiment.Neutral, 1, theme));
        }

        tags.AddRange(Many(ReviewSentiment.Neutral, 1, ReviewTheme.Other));

        var themes = ReviewNumbers.Themes(tags);

        Assert.Equal(["staff", "price", "cleanliness", "safety", "access"], themes.Select(t => t.Theme));
        Assert.DoesNotContain(themes, t => t.Theme == "other");
    }

    [Fact]
    public void Other_is_listed_when_it_is_among_the_top_five()
    {
        var themes = ReviewNumbers.Themes(Many(ReviewSentiment.Neutral, 3, ReviewTheme.Other));
        Assert.Equal(new ReviewThemeDto("other", 3, "neutral"), themes.Single());
    }

    [Fact]
    public void An_empty_list_gives_no_theme_and_zero_shares()
    {
        Assert.Empty(ReviewNumbers.Themes([]));
        Assert.Equal(new ReviewSharesDto(0, 0, 0), ReviewNumbers.Shares([]));
    }
}
