using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Analysis;

/// <summary>One review of the corpus: the id the tags point at and the stamp that tells whether it changed since.</summary>
public sealed record CorpusReview(Guid Id, int Stars, string Comment, DateTime Stamp);

/// <summary>
/// The reviews an analysis reads (009 decision D1): the newest 50 visible reviews that have a comment, newest first
/// (<c>CreatedAt</c> descending, then <c>Id</c>). Internal to M4; <see cref="Contracts.IReviewTexts"/> stays unchanged and
/// a test checks both return the same reviews in the same order.
/// </summary>
public sealed class ReviewCorpus(FeedbackDbContext db)
{
    public async Task<IReadOnlyList<CorpusReview>> GetAsync(Guid parkingId, CancellationToken ct = default)
    {
        var rows = await db.Reviews
            .AsNoTracking()
            .Where(r => r.ParkingId == parkingId && !r.IsHidden && r.Comment != null && r.Comment != "")
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Take(ReviewAnalysisRules.MaxReviews)
            .Select(r => new { r.Id, r.Stars, r.Comment, r.CreatedAt, r.EditedAt })
            .ToListAsync(ct);

        return rows
            .Select(r => new CorpusReview(r.Id, r.Stars, r.Comment!, (r.EditedAt ?? r.CreatedAt).UtcDateTime))
            .ToList();
    }
}
