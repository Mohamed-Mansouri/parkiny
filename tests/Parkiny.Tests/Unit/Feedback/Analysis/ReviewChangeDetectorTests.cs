using Parkiny.Api.Modules.Reviews.Analysis;

namespace Parkiny.Tests.Unit.Feedback.Analysis;

/// <summary><see cref="ReviewChangeDetector"/> (009 T009, R7): new, changed and gone reviews.</summary>
public sealed class ReviewChangeDetectorTests
{
    private static readonly DateTime T0 = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

    private static CorpusReview Review(DateTime? stamp = null) => new(Guid.NewGuid(), 4, "Bien", stamp ?? T0);

    private static StoredTag TagOf(CorpusReview review) => new(review.Id, review.Stamp);

    [Fact]
    public void Nothing_changed_gives_zero_and_every_tag_is_current()
    {
        var reviews = Enumerable.Range(0, 5).Select(_ => Review()).ToList();

        var changes = ReviewChangeDetector.Detect(reviews, reviews.Select(TagOf).ToList(), 5);

        Assert.Equal((0, 0), (changes.NewReviews, changes.ChangedReviews));
        Assert.Equal(5, changes.CurrentTagIds.Count);
    }

    [Fact]
    public void A_review_with_no_tag_is_new()
    {
        var reviews = Enumerable.Range(0, 5).Select(_ => Review()).ToList();
        var tags = reviews.Select(TagOf).ToList();
        var corpus = reviews.Append(Review()).ToList();

        var changes = ReviewChangeDetector.Detect(corpus, tags, 5);

        Assert.Equal((1, 0), (changes.NewReviews, changes.ChangedReviews));
    }

    [Fact]
    public void An_edited_review_is_changed_and_loses_its_current_tag()
    {
        var reviews = Enumerable.Range(0, 5).Select(_ => Review()).ToList();
        var tags = reviews.Select(TagOf).ToList();
        var edited = reviews[2] with { Stamp = T0.AddDays(1) };
        var corpus = reviews.Select(r => r.Id == edited.Id ? edited : r).ToList();

        var changes = ReviewChangeDetector.Detect(corpus, tags, 5);

        Assert.Equal((0, 1), (changes.NewReviews, changes.ChangedReviews));
        Assert.DoesNotContain(edited.Id, changes.CurrentTagIds);
    }

    [Fact]
    public void A_hidden_review_whose_tag_was_deleted_is_changed()
    {
        var reviews = Enumerable.Range(0, 5).Select(_ => Review()).ToList();
        var tags = reviews.Skip(1).Select(TagOf).ToList(); // the hide deleted the first tag
        var corpus = reviews.Skip(1).ToList();

        var changes = ReviewChangeDetector.Detect(corpus, tags, 5);

        Assert.Equal((0, 1), (changes.NewReviews, changes.ChangedReviews));
    }

    [Fact]
    public void A_restored_review_is_changed_not_new()
    {
        var reviews = Enumerable.Range(0, 5).Select(_ => Review()).ToList();
        var tags = reviews.Skip(1).Select(TagOf).ToList(); // its tag was deleted by the hide
        // Hidden then restored: it is back in the corpus without a tag.

        var changes = ReviewChangeDetector.Detect(reviews, tags, 5);

        Assert.Equal((0, 1), (changes.NewReviews, changes.ChangedReviews));
    }

    [Fact]
    public void A_deleted_review_keeps_its_tag_and_is_changed()
    {
        var reviews = Enumerable.Range(0, 5).Select(_ => Review()).ToList();
        var tags = reviews.Select(TagOf).ToList();
        var corpus = reviews.Skip(1).ToList();

        var changes = ReviewChangeDetector.Detect(corpus, tags, 5);

        Assert.Equal((0, 1), (changes.NewReviews, changes.ChangedReviews));
    }

    [Fact]
    public void A_review_pushed_out_of_the_newest_fifty_is_changed_and_the_new_one_is_new()
    {
        var old = Enumerable.Range(0, 50).Select(_ => Review()).ToList();
        var tags = old.Select(TagOf).ToList();
        var corpus = old.Take(49).Prepend(Review(T0.AddDays(1))).ToList(); // one newer review, the oldest left

        var changes = ReviewChangeDetector.Detect(corpus, tags, 50);

        Assert.Equal((1, 1), (changes.NewReviews, changes.ChangedReviews));
    }
}
