using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Contracts;

/// <summary>
/// <see cref="IReviewsDirectory"/>: one <c>GROUP BY ParkingId</c> over the visible reviews (index
/// <c>(ParkingId, IsHidden, CreatedAt)</c>, research R3). The average is computed from integers, so 3.25 is 3.3.
/// </summary>
public sealed class ReviewsDirectory(FeedbackDbContext db) : IReviewsDirectory
{
    public async Task<IReadOnlyDictionary<Guid, RatingSummary>> GetRatingsAsync(
        IReadOnlyCollection<Guid> parkingIds, CancellationToken ct = default)
    {
        var ids = parkingIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, RatingSummary>();
        }

        // One GROUP BY (parking, stars) with a count: at most 5 rows per parking, and no SUM over a tinyint column.
        var groups = await db.Reviews
            .AsNoTracking()
            .Where(r => ids.Contains(r.ParkingId) && !r.IsHidden)
            .GroupBy(r => new { r.ParkingId, r.Stars })
            .Select(g => new { g.Key.ParkingId, g.Key.Stars, Count = g.Count() })
            .ToListAsync(ct);

        return groups
            .GroupBy(g => g.ParkingId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var count = g.Sum(x => x.Count);
                    var sum = g.Sum(x => (long)x.Stars * x.Count);
                    return new RatingSummary(FeedbackRules.RoundAverage(sum, count), count);
                });
    }
}
