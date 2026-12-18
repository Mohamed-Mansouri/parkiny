using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Core;
using Parkiny.Shared.Feedback;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Reviews.Reviews;

/// <summary>
/// Reviews (006 Story A; spec US1, US2; contracts/api.md calls #1–#6): a Driver reviews an <c>Ended</c> booking, edits
/// and deletes the review; everyone reads the visible reviews of a published parking. Every « not yours » answer is the
/// same <c>not_found</c>. Never returns an e-mail, a plate, a user id or a booking id to another user (research R6).
/// </summary>
public sealed class ReviewService(FeedbackDbContext db, FeedbackAccess access, TimeProvider time)
{
    /// <summary>Calls of <c>booking-states</c> are limited to this many ids (contracts/api.md #6).</summary>
    public const int MaxStateIds = 50;

    // ---- Public ---------------------------------------------------------------------------------------------

    /// <summary>
    /// Call #1: one page of the visible reviews, newest first, with the parking's totals (the star filter does not change
    /// them). Not found unless the parking is published (FR-008: archived, draft and unknown parkings are 404).
    /// </summary>
    public async Task<FeedbackResult<ReviewPage>> GetPublicAsync(Guid parkingId, int? stars, int page, CancellationToken ct = default)
    {
        if (stars is { } s && !FeedbackRules.StarsInRange(s))
        {
            return FeedbackResult<ReviewPage>.Invalid(new Dictionary<string, string> { ["stars"] = FeedbackProblemTypes.StarsRange });
        }

        var parking = await access.FindParkingAsync(parkingId, ct);
        if (parking is null || parking.Status != ParkingStatus.Published)
        {
            return FeedbackResult<ReviewPage>.NotFound();
        }

        var visible = db.Reviews.AsNoTracking().Where(r => r.ParkingId == parkingId && !r.IsHidden);

        // The parking's totals: how many reviews of each star (one grouped query), whatever the filter.
        var perStar = new int[5];
        foreach (var group in await visible.GroupBy(r => r.Stars).Select(g => new { Stars = g.Key, Count = g.Count() }).ToListAsync(ct))
        {
            perStar[group.Stars - 1] = group.Count;
        }

        var count = perStar.Sum();
        var sum = perStar.Select((n, i) => (long)n * (i + 1)).Sum();
        var summary = new RatingSummaryDto(count == 0 ? null : FeedbackRules.RoundAverage(sum, count), count, perStar);

        var pageNumber = Math.Max(page, 1);
        var filtered = stars is { } wanted ? visible.Where(r => r.Stars == wanted) : visible;
        var rows = await filtered
            .Include(r => r.Reply)
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Skip((pageNumber - 1) * FeedbackRules.PageSize)
            .Take(FeedbackRules.PageSize + 1)
            .ToListAsync(ct);

        var hasMore = rows.Count > FeedbackRules.PageSize;
        rows = rows.Take(FeedbackRules.PageSize).ToList();

        var names = await access.GetNamesAsync(rows.Select(r => r.AuthorId).Concat(rows.Where(r => r.Reply is not null).Select(r => r.Reply!.OwnerId)), ct);
        var items = rows
            .Select(r => new ReviewDto(
                r.Id,
                r.Stars,
                r.Comment,
                FeedbackRules.ReviewerName(names.GetValueOrDefault(r.AuthorId)),
                r.CreatedAt,
                r.EditedAt is not null,
                ToReplyDto(r.Reply, names)))
            .ToList();

        return FeedbackResult<ReviewPage>.Ok(new ReviewPage(summary, items, hasMore));
    }

    // ---- Driver ---------------------------------------------------------------------------------------------

    /// <summary>Call #2: the author's reviews, newest first, hidden ones included with the reason.</summary>
    public async Task<IReadOnlyList<MyReviewDto>> GetMineAsync(Guid driverId, CancellationToken ct = default)
    {
        var rows = await db.Reviews
            .AsNoTracking()
            .Include(r => r.Reply)
            .Where(r => r.AuthorId == driverId)
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .ToListAsync(ct);
        return await ToMyDtosAsync(rows, ct);
    }

    /// <summary>
    /// Call #3: reviews an <c>Ended</c> booking of the caller. 404 if it is not theirs, 400 on a wrong field, 409
    /// <c>not_reviewable</c> unless it is checked in and over, 409 <c>already_reviewed</c> (also for a lost race).
    /// </summary>
    public async Task<FeedbackResult<MyReviewDto>> CreateAsync(Guid driverId, Guid bookingId, ReviewRequest request, CancellationToken ct = default)
    {
        var booking = await access.GetDriverBookingAsync(driverId, bookingId, ct);
        if (booking is null)
        {
            return FeedbackResult<MyReviewDto>.NotFound();
        }

        if (Validate(request) is { } invalid)
        {
            return FeedbackResult<MyReviewDto>.Invalid(invalid);
        }

        if (!FeedbackAccess.IsReviewable(booking))
        {
            return FeedbackResult<MyReviewDto>.Conflict(FeedbackProblemTypes.NotReviewable);
        }

        if (await db.Reviews.AnyAsync(r => r.BookingId == bookingId, ct))
        {
            return FeedbackResult<MyReviewDto>.Conflict(FeedbackProblemTypes.AlreadyReviewed);
        }

        var review = new Review
        {
            Id = Guid.NewGuid(),
            BookingId = bookingId,
            ParkingId = booking.ParkingId,
            AuthorId = driverId,
            Stars = request.Stars,
            Comment = FeedbackRules.NormalizeComment(request.Comment),
            BookingStartUtc = booking.StartUtc,
            BookingEndUtc = booking.EndUtc,
            CreatedAt = time.GetUtcNow(),
        };
        db.Reviews.Add(review);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (IsUniqueViolation(e))
        {
            // Two simultaneous requests: the unique index let exactly one through.
            return FeedbackResult<MyReviewDto>.Conflict(FeedbackProblemTypes.AlreadyReviewed);
        }

        return FeedbackResult<MyReviewDto>.Ok((await ToMyDtosAsync([review], ct))[0]);
    }

    /// <summary>Call #4: edits the caller's review (sets « modifié », keeps its place); refused while it is hidden.</summary>
    public async Task<FeedbackResult<MyReviewDto>> EditAsync(Guid driverId, Guid reviewId, ReviewRequest request, CancellationToken ct = default)
    {
        var review = await db.Reviews.Include(r => r.Reply).FirstOrDefaultAsync(r => r.Id == reviewId && r.AuthorId == driverId, ct);
        if (review is null)
        {
            return FeedbackResult<MyReviewDto>.NotFound();
        }

        if (review.IsHidden)
        {
            return FeedbackResult<MyReviewDto>.Conflict(FeedbackProblemTypes.ReviewHidden);
        }

        if (Validate(request) is { } invalid)
        {
            return FeedbackResult<MyReviewDto>.Invalid(invalid);
        }

        review.Stars = request.Stars;
        review.Comment = FeedbackRules.NormalizeComment(request.Comment);
        review.EditedAt = time.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return FeedbackResult<MyReviewDto>.Ok((await ToMyDtosAsync([review], ct))[0]);
    }

    /// <summary>Call #5: deletes the caller's review, hidden or not; its reply goes with it and the booking can be reviewed again.</summary>
    public async Task<FeedbackResult<bool>> DeleteAsync(Guid driverId, Guid reviewId, CancellationToken ct = default)
    {
        var deleted = await db.Reviews.Where(r => r.Id == reviewId && r.AuthorId == driverId).ExecuteDeleteAsync(ct);
        return deleted == 0 ? FeedbackResult<bool>.NotFound() : FeedbackResult<bool>.Ok(true);
    }

    /// <summary>
    /// Call #6: the review and the open complaint of each of the caller's bookings among <paramref name="bookingIds"/> (at most
    /// 50). Bookings with neither are left out; a booking of someone else never matches, so nothing leaks.
    /// </summary>
    public async Task<FeedbackResult<IReadOnlyList<BookingFeedbackState>>> GetBookingStatesAsync(
        Guid driverId, IReadOnlyCollection<Guid> bookingIds, CancellationToken ct = default)
    {
        if (bookingIds.Count > MaxStateIds)
        {
            return FeedbackResult<IReadOnlyList<BookingFeedbackState>>.Invalid(new Dictionary<string, string> { ["ids"] = FeedbackProblemTypes.Invalid });
        }

        var ids = bookingIds.Distinct().ToList();
        var reviews = await db.Reviews.AsNoTracking()
            .Where(r => r.AuthorId == driverId && ids.Contains(r.BookingId))
            .Select(r => new { r.BookingId, r.Id })
            .ToListAsync(ct);
        var complaints = await db.Complaints.AsNoTracking()
            .Where(c => c.DriverId == driverId && ids.Contains(c.BookingId) && (c.Status == ComplaintStatus.Open || c.Status == ComplaintStatus.InProgress))
            .Select(c => new { c.BookingId, c.Id })
            .ToListAsync(ct);

        var states = ids
            .Select(id => new BookingFeedbackState(
                id,
                reviews.FirstOrDefault(r => r.BookingId == id)?.Id,
                complaints.FirstOrDefault(c => c.BookingId == id)?.Id))
            .Where(s => s.ReviewId is not null || s.OpenComplaintId is not null)
            .ToList();
        return FeedbackResult<IReadOnlyList<BookingFeedbackState>>.Ok(states);
    }

    // ---- Owner ----------------------------------------------------------------------------------------------

    /// <summary>Call #11: the Owner's active parkings with the number of open complaints (filled in by the complaint story).</summary>
    public async Task<IReadOnlyList<OwnerParkingDto>> GetOwnerParkingsAsync(Guid ownerId, CancellationToken ct = default)
    {
        var parkings = await access.GetOwnedParkingsAsync(ownerId, ct);
        var ids = parkings.Select(p => p.Id).ToList();
        var open = await db.Complaints.AsNoTracking()
            .Where(c => ids.Contains(c.ParkingId) && (c.Status == ComplaintStatus.Open || c.Status == ComplaintStatus.InProgress))
            .GroupBy(c => c.ParkingId)
            .Select(g => new { ParkingId = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        return parkings
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(p => new OwnerParkingDto(p.Id, p.Name, open.FirstOrDefault(o => o.ParkingId == p.Id)?.Count ?? 0))
            .ToList();
    }

    /// <summary>
    /// Call #12: the Owner of the review's parking posts the review's one reply, or edits it (sets « modifié »). 404 when the
    /// review is not of one of their parkings, 409 <c>review_hidden</c>, 400 unless 1–500 characters after trimming.
    /// </summary>
    public async Task<FeedbackResult<ReplyDto>> ReplyAsync(Guid ownerId, Guid reviewId, ReplyRequest request, CancellationToken ct = default)
    {
        var review = await db.Reviews.Include(r => r.Reply).FirstOrDefaultAsync(r => r.Id == reviewId, ct);
        var parking = review is null ? null : await access.FindParkingAsync(review.ParkingId, ct);
        if (review is null || parking is null || parking.OwnerId != ownerId)
        {
            return FeedbackResult<ReplyDto>.NotFound();
        }

        if (review.IsHidden)
        {
            return FeedbackResult<ReplyDto>.Conflict(FeedbackProblemTypes.ReviewHidden);
        }

        var text = request.Text?.Trim() ?? "";
        if (text.Length is 0 or > FeedbackRules.MaxReply)
        {
            return FeedbackResult<ReplyDto>.Invalid(new Dictionary<string, string> { ["text"] = FeedbackProblemTypes.ReplyLength });
        }

        var now = time.GetUtcNow();
        if (review.Reply is { } reply)
        {
            reply.Text = text;
            reply.EditedAt = now;
        }
        else
        {
            review.Reply = new ReviewReply { Id = Guid.NewGuid(), ReviewId = review.Id, OwnerId = ownerId, Text = text, CreatedAt = now };
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (IsUniqueViolation(e))
        {
            // Two first replies at once: the unique index let one through; this one is now an edit of it.
            db.ChangeTracker.Clear();
            return await ReplyAsync(ownerId, reviewId, request, ct);
        }

        var names = await access.GetNamesAsync([ownerId], ct);
        return FeedbackResult<ReplyDto>.Ok(ToReplyDto(review.Reply, names)!);
    }

    // ---- Helpers --------------------------------------------------------------------------------------------

    /// <summary>The wrong fields of a review body, or null: stars 1–5, comment at most 500 after trimming.</summary>
    private static Dictionary<string, string>? Validate(ReviewRequest? request)
    {
        var errors = new Dictionary<string, string>();
        if (request is null || !FeedbackRules.StarsInRange(request.Stars))
        {
            errors["stars"] = FeedbackProblemTypes.StarsRange;
        }

        if (request is not null && FeedbackRules.TrimmedLength(request.Comment) > FeedbackRules.MaxComment)
        {
            errors["comment"] = FeedbackProblemTypes.CommentTooLong;
        }

        return errors.Count == 0 ? null : errors;
    }

    internal static bool IsUniqueViolation(DbUpdateException e) =>
        e.InnerException is SqlException { Number: 2601 or 2627 };

    internal static ReplyDto? ToReplyDto(ReviewReply? reply, IReadOnlyDictionary<Guid, string> names) =>
        reply is null
            ? null
            : new ReplyDto(names.GetValueOrDefault(reply.OwnerId, ""), reply.Text, reply.CreatedAt, reply.EditedAt is not null);

    /// <summary>The author's view of reviews: parking names from M1, the reason of the latest hide, the Owner's reply.</summary>
    private async Task<IReadOnlyList<MyReviewDto>> ToMyDtosAsync(IReadOnlyList<Review> reviews, CancellationToken ct)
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

        var hiddenIds = reviews.Where(r => r.IsHidden).Select(r => r.Id).ToList();
        var reasons = hiddenIds.Count == 0
            ? []
            : (await db.ReviewModerations.AsNoTracking()
                    .Where(m => hiddenIds.Contains(m.ReviewId) && m.Action == ModerationAction.Hidden)
                    .OrderBy(m => m.At)
                    .Select(m => new { m.ReviewId, m.Reason })
                    .ToListAsync(ct))
                .GroupBy(m => m.ReviewId)
                .ToDictionary(g => g.Key, g => g.Last().Reason);

        var replies = reviews.Where(r => r.Reply is not null).Select(r => r.Reply!).ToList();
        var replyNames = replies.Count == 0
            ? new Dictionary<Guid, string>()
            : (await access.GetNamesAsync(replies.Select(p => p.OwnerId), ct)).ToDictionary(p => p.Key, p => p.Value);

        return reviews
            .Select(r => new MyReviewDto(
                r.Id,
                r.ParkingId,
                parkingNames[r.ParkingId],
                r.Stars,
                r.Comment,
                DateTime.SpecifyKind(r.BookingStartUtc, DateTimeKind.Utc),
                DateTime.SpecifyKind(r.BookingEndUtc, DateTimeKind.Utc),
                r.CreatedAt,
                r.EditedAt is not null,
                r.IsHidden,
                r.IsHidden ? reasons.GetValueOrDefault(r.Id) : null,
                ToReplyDto(r.Reply, replyNames)))
            .ToList();
    }
}
