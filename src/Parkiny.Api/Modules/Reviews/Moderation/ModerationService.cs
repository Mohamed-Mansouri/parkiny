using System.Data;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Api.Modules.Reviews.Reviews;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Moderation;

/// <summary>
/// The Administrator's moderation of reviews (006 US5, FR-017–FR-019, calls #16–#19): the list with filters, hide with a 5–300
/// character reason, restore, and the history. A hide or a restore flips <c>IsHidden</c> and writes its <see cref="ReviewModeration"/>
/// entry in one transaction; the flip is conditional, so two Administrators acting at once leave one entry. The history is kept when
/// the author deletes the review (decision D4): it has no foreign key.
/// </summary>
public sealed class ModerationService(FeedbackDbContext db, FeedbackAccess access, TimeProvider time)
{
    /// <summary>Call #16: reviews of any parking, newest first, 20 a page, by parking and visibility.</summary>
    public async Task<IReadOnlyList<AdminReviewDto>> ListAsync(
        Guid? parkingId, bool? hidden, int page, CancellationToken ct = default, bool? aiFlagged = null)
    {
        var query = db.Reviews.AsNoTracking().Include(r => r.Reply).AsQueryable();
        if (parkingId is { } parking)
        {
            query = query.Where(r => r.ParkingId == parking);
        }

        if (hidden is { } wanted)
        {
            query = query.Where(r => r.IsHidden == wanted);
        }

        if (aiFlagged == true)
        {
            // Only a flag of an AI analysis whose tag is still current (the stamp is the review's present one, 009 D5). The flagged
            // tags are few: they are read first and compared with the reviews' stamps here.
            var tags = await db.ReviewTags.AsNoTracking()
                .Where(t => t.FlagCode != null && t.Analysis!.Source == AnalysisSource.Ai)
                .Select(t => new { t.ReviewId, t.Stamp })
                .ToListAsync(ct);
            var tagIds = tags.Select(t => t.ReviewId).ToList();
            var stamps = await db.Reviews.AsNoTracking()
                .Where(r => tagIds.Contains(r.Id))
                .Select(r => new { r.Id, r.CreatedAt, r.EditedAt })
                .ToListAsync(ct);
            var current = stamps
                .Where(r => tags.Any(t => t.ReviewId == r.Id && t.Stamp == (r.EditedAt ?? r.CreatedAt).UtcDateTime))
                .Select(r => r.Id)
                .ToList();
            query = query.Where(r => current.Contains(r.Id));
        }

        var rows = await query
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Skip((Math.Max(page, 1) - 1) * FeedbackRules.PageSize)
            .Take(FeedbackRules.PageSize)
            .ToListAsync(ct);
        return await ToDtosAsync(rows, ct);
    }

    /// <summary>Call #17: hides a review with its reason. 404 unknown, 409 <c>already_hidden</c>, 400 <c>reason_length</c>.</summary>
    public async Task<FeedbackResult<AdminReviewDto>> HideAsync(Guid adminId, Guid reviewId, string? reason, CancellationToken ct = default)
    {
        var exists = await db.Reviews.AsNoTracking().AnyAsync(r => r.Id == reviewId, ct);
        if (!exists)
        {
            return FeedbackResult<AdminReviewDto>.NotFound();
        }

        var trimmed = reason?.Trim() ?? "";
        if (trimmed.Length is < FeedbackRules.MinReason or > FeedbackRules.MaxReason)
        {
            return FeedbackResult<AdminReviewDto>.Invalid(new Dictionary<string, string> { ["reason"] = FeedbackProblemTypes.ReasonLength });
        }

        return await FlipAsync(adminId, reviewId, hide: true, trimmed, ct);
    }

    /// <summary>Call #18: restores a hidden review (its reply comes back with it). 404 unknown, 409 <c>review_not_hidden</c>.</summary>
    public async Task<FeedbackResult<AdminReviewDto>> RestoreAsync(Guid adminId, Guid reviewId, CancellationToken ct = default)
    {
        var exists = await db.Reviews.AsNoTracking().AnyAsync(r => r.Id == reviewId, ct);
        return exists
            ? await FlipAsync(adminId, reviewId, hide: false, null, ct)
            : FeedbackResult<AdminReviewDto>.NotFound();
    }

    /// <summary>
    /// Call #19: the hides and restores of a review, oldest first. Still answered after the author deleted the review; 404 only when
    /// the review never existed (no review and no entry).
    /// </summary>
    public async Task<FeedbackResult<IReadOnlyList<ModerationEntryDto>>> HistoryAsync(Guid reviewId, CancellationToken ct = default)
    {
        var entries = await db.ReviewModerations.AsNoTracking()
            .Where(m => m.ReviewId == reviewId)
            .OrderBy(m => m.At)
            .ThenBy(m => m.Action)
            .ToListAsync(ct);
        if (entries.Count == 0 && !await db.Reviews.AsNoTracking().AnyAsync(r => r.Id == reviewId, ct))
        {
            return FeedbackResult<IReadOnlyList<ModerationEntryDto>>.NotFound();
        }

        var names = await access.GetNamesAsync(entries.Select(m => m.AdminId), ct);
        return FeedbackResult<IReadOnlyList<ModerationEntryDto>>.Ok(
            entries.Select(m => new ModerationEntryDto(m.Action, m.Reason, names.GetValueOrDefault(m.AdminId, ""), m.At)).ToList());
    }

    private async Task<FeedbackResult<AdminReviewDto>> FlipAsync(Guid adminId, Guid reviewId, bool hide, string? reason, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // Conditional flip: only the call that really changes the state writes a history entry.
        var changed = await db.Reviews
            .Where(r => r.Id == reviewId && r.IsHidden != hide)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.IsHidden, hide), ct);
        if (changed == 0)
        {
            return FeedbackResult<AdminReviewDto>.Conflict(hide ? FeedbackProblemTypes.AlreadyHidden : FeedbackProblemTypes.ReviewNotHidden);
        }

        // 009 D5: the review's chip and flag are gone until the next analysis (honest after a hide or a restore).
        await db.ReviewTags.Where(t => t.ReviewId == reviewId).ExecuteDeleteAsync(ct);

        db.ReviewModerations.Add(new ReviewModeration
        {
            Id = Guid.NewGuid(),
            ReviewId = reviewId,
            Action = hide ? ModerationAction.Hidden : ModerationAction.Restored,
            Reason = hide ? reason : null,
            AdminId = adminId,
            At = time.GetUtcNow(),
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var review = await db.Reviews.AsNoTracking().Include(r => r.Reply).FirstAsync(r => r.Id == reviewId, ct);
        return FeedbackResult<AdminReviewDto>.Ok((await ToDtosAsync([review], ct))[0]);
    }

    private async Task<IReadOnlyList<AdminReviewDto>> ToDtosAsync(IReadOnlyList<Review> reviews, CancellationToken ct)
    {
        if (reviews.Count == 0)
        {
            return [];
        }

        var parkingNames = new Dictionary<Guid, string>();
        foreach (var parkingId in reviews.Select(r => r.ParkingId).Distinct())
        {
            parkingNames[parkingId] = (await access.FindParkingAsync(parkingId, ct))?.Name ?? "";
        }

        var names = await access.GetNamesAsync(
            reviews.Select(r => r.AuthorId).Concat(reviews.Where(r => r.Reply is not null).Select(r => r.Reply!.OwnerId)), ct);

        // 009: the AI flags (current tags of AI analyses only) and whether each parking has an AI analysis.
        var ids = reviews.Select(r => r.Id).ToList();
        var parkingIds = reviews.Select(r => r.ParkingId).Distinct().ToList();
        var flagged = (await db.ReviewTags.AsNoTracking()
            .Where(t => ids.Contains(t.ReviewId) && t.FlagCode != null && t.Analysis!.Source == AnalysisSource.Ai)
            .ToListAsync(ct)).ToDictionary(t => t.ReviewId);
        var analysed = (await db.ReviewAnalyses.AsNoTracking()
            .Where(a => parkingIds.Contains(a.ParkingId) && a.Source == AnalysisSource.Ai)
            .Select(a => a.ParkingId)
            .ToListAsync(ct)).ToHashSet();

        return reviews
            .Select(r => new AdminReviewDto(
                r.Id,
                r.ParkingId,
                parkingNames[r.ParkingId],
                names.GetValueOrDefault(r.AuthorId, ""),
                r.Stars,
                r.Comment,
                r.CreatedAt,
                r.IsHidden,
                ReviewService.ToReplyDto(r.Reply, names),
                flagged.TryGetValue(r.Id, out var tag) && tag.Stamp == (r.EditedAt ?? r.CreatedAt).UtcDateTime
                    ? new ReviewAiFlagDto(ReviewAnalysisRules.FlagCodeText(tag.FlagCode!.Value), tag.FlagReasonFr!, tag.FlagReasonEn!)
                    : null,
                analysed.Contains(r.ParkingId)))
            .ToList();
    }
}
