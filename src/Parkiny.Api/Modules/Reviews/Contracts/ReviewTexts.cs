using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Contracts;

/// <summary>
/// <see cref="IReviewTexts"/>: hidden reviews and reviews without a comment are never returned; the count is clamped
/// to 1–200 (a value below 1 gives nothing).
/// </summary>
public sealed class ReviewTexts(FeedbackDbContext db) : IReviewTexts
{
    public async Task<IReadOnlyList<ReviewText>> GetAsync(Guid parkingId, int max = FeedbackRules.DefaultTexts, CancellationToken ct = default)
    {
        if (max < 1)
        {
            return [];
        }

        var take = Math.Min(max, FeedbackRules.MaxTexts);
        var rows = await db.Reviews
            .AsNoTracking()
            .Where(r => r.ParkingId == parkingId && !r.IsHidden && r.Comment != null && r.Comment != "")
            .OrderByDescending(r => r.CreatedAt)
            .Take(take)
            .Select(r => new { r.Stars, r.Comment })
            .ToListAsync(ct);

        return rows.Select(r => new ReviewText(r.Stars, r.Comment!)).ToList();
    }
}
