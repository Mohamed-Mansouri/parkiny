namespace Parkiny.Api.Modules.Reviews.Contracts;

/// <summary>
/// M4's rating for M2's search results and parking page (006 contracts/services.md, decision D3). One grouped
/// query. Hidden reviews count for nothing; no text and no user data leave through it.
/// </summary>
public interface IReviewsDirectory
{
    /// <summary>The rating of each parking that has at least one visible review; the others are absent.</summary>
    Task<IReadOnlyDictionary<Guid, RatingSummary>> GetRatingsAsync(
        IReadOnlyCollection<Guid> parkingIds, CancellationToken ct = default);
}

/// <summary><see cref="Average"/>: the mean of the visible stars, one decimal, half up.</summary>
public sealed record RatingSummary(double Average, int Count);
