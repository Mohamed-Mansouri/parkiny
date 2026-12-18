namespace Parkiny.Api.Modules.Reviews.Contracts;

/// <summary>
/// The extension point for feature 009 (006 contracts/services.md, decision D5): the visible, non-empty comments of
/// one parking, with their stars, and nothing else (no author, booking, user id or date). Nothing of 009 is built here.
/// </summary>
public interface IReviewTexts
{
    /// <summary>Newest first, at most <paramref name="max"/> (default 50, never more than 200).</summary>
    Task<IReadOnlyList<ReviewText>> GetAsync(Guid parkingId, int max = 50, CancellationToken ct = default);
}

public sealed record ReviewText(int Stars, string Comment);
