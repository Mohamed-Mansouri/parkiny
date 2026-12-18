namespace Parkiny.Api.Modules.Reviews.Analysis;

/// <summary>A stored tag as the detector needs it.</summary>
public sealed record StoredTag(Guid ReviewId, DateTime Stamp);

/// <summary>What happened to the reviews since the stored analysis (009 R7).</summary>
public sealed record ReviewChanges(int NewReviews, int ChangedReviews, IReadOnlySet<Guid> CurrentTagIds);

/// <summary>
/// Compares the corpus with the stored tags. A review with no tag is <b>new</b>; a tag whose stamp differs (edited) or whose
/// review left the corpus (hidden, deleted, pushed out of the newest 50) is <b>changed</b>. A hide or a restore deletes the tag
/// (D5): the tags that are missing from the analysis' <c>ReviewCount</c> count as changed, and a review with no tag is first
/// taken as one of them, so a restore is « changed », not « new ».
/// </summary>
public static class ReviewChangeDetector
{
    public static ReviewChanges Detect(IReadOnlyList<CorpusReview> corpus, IReadOnlyList<StoredTag> tags, int analysedCount)
    {
        var byId = corpus.ToDictionary(r => r.Id);
        var current = new HashSet<Guid>();
        var changed = 0;
        foreach (var tag in tags)
        {
            if (byId.TryGetValue(tag.ReviewId, out var review) && review.Stamp == tag.Stamp)
            {
                current.Add(tag.ReviewId);
            }
            else
            {
                changed++;
            }
        }

        var tagged = tags.Select(t => t.ReviewId).ToHashSet();
        var untagged = corpus.Count(r => !tagged.Contains(r.Id));
        var deletedTags = Math.Max(0, analysedCount - tags.Count);
        changed += deletedTags;
        return new ReviewChanges(Math.Max(0, untagged - deletedTags), changed, current);
    }
}
