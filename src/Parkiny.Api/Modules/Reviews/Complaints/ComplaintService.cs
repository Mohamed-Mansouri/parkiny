using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Api.Modules.Reviews.Reviews;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Complaints;

/// <summary>
/// Who is asking and with which role: the role is set by the endpoint group the call came through, never by the request
/// (a Driver's complaint is theirs, an Owner's is of a parking they own, an Administrator reads and moves any).
/// </summary>
public sealed record ComplaintViewer(Guid UserId, AuthorRole Role);

/// <summary>
/// Complaints (006 US4, FR-010–FR-016): filing on a booking in any state, the Driver's, the Owner's and the Administrator's
/// lists and detail, the conversation, and the Administrator's status moves (<see cref="ComplaintRules"/>). Every « not yours » answer
/// is the same <c>404</c>. The payment line of a <see cref="ComplaintCategory.Payment"/> complaint is read from M3 through
/// <see cref="FeedbackAccess.GetPaymentAsync"/> (read-only: no refund or payment is ever changed from here).
/// </summary>
public sealed class ComplaintService(FeedbackDbContext db, FeedbackAccess access, TimeProvider time)
{
    // ---- Driver ---------------------------------------------------------------------------------------------

    /// <summary>Call #7: the Driver's complaints, newest first (without <c>DriverName</c>).</summary>
    public async Task<IReadOnlyList<ComplaintSummaryDto>> ListMineAsync(Guid driverId, CancellationToken ct = default) =>
        await SummariesAsync(db.Complaints.AsNoTracking().Where(c => c.DriverId == driverId), withDriver: false, skip: 0, take: int.MaxValue, ct);

    /// <summary>
    /// Call #8: files a complaint on a booking of the Driver in any state (clarify Q1). 404 if it is not theirs, 400 on a wrong
    /// field, 409 <c>complaint_open</c> while another complaint of the booking is not final.
    /// </summary>
    public async Task<FeedbackResult<ComplaintDto>> FileAsync(Guid driverId, Guid bookingId, ComplaintRequest request, CancellationToken ct = default)
    {
        var booking = await access.GetDriverBookingAsync(driverId, bookingId, ct);
        if (booking is null)
        {
            return FeedbackResult<ComplaintDto>.NotFound();
        }

        var errors = new Dictionary<string, string>();
        if (!Enum.IsDefined(request.Category))
        {
            errors["category"] = FeedbackProblemTypes.Invalid;
        }

        var length = FeedbackRules.TrimmedLength(request.Description);
        if (length is < FeedbackRules.MinDescription or > FeedbackRules.MaxDescription)
        {
            errors["description"] = FeedbackProblemTypes.DescriptionLength;
        }

        if (errors.Count > 0)
        {
            return FeedbackResult<ComplaintDto>.Invalid(errors);
        }

        if (await OpenComplaintExistsAsync(bookingId, ct))
        {
            return FeedbackResult<ComplaintDto>.Conflict(FeedbackProblemTypes.ComplaintOpen);
        }

        var complaint = new Complaint
        {
            Id = Guid.NewGuid(),
            BookingId = bookingId,
            ParkingId = booking.ParkingId,
            DriverId = driverId,
            Category = request.Category,
            Description = request.Description!.Trim(),
            Status = ComplaintStatus.Open,
            BookingStartUtc = booking.StartUtc,
            BookingEndUtc = booking.EndUtc,
            CreatedAt = time.GetUtcNow(),
        };
        db.Complaints.Add(complaint);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (ReviewService.IsUniqueViolation(e))
        {
            return FeedbackResult<ComplaintDto>.Conflict(FeedbackProblemTypes.ComplaintOpen);
        }

        return FeedbackResult<ComplaintDto>.Ok(await ToDtoAsync(complaint, ct));
    }

    private Task<bool> OpenComplaintExistsAsync(Guid bookingId, CancellationToken ct) =>
        db.Complaints.AnyAsync(c => c.BookingId == bookingId && (c.Status == ComplaintStatus.Open || c.Status == ComplaintStatus.InProgress), ct);

    // ---- Shared by the three roles ----------------------------------------------------------------------------

    /// <summary>Calls #9, #14, #21: one complaint with its conversation, if the viewer may read it (else 404).</summary>
    public async Task<FeedbackResult<ComplaintDto>> GetAsync(ComplaintViewer viewer, Guid complaintId, CancellationToken ct = default)
    {
        var complaint = await FindReadableAsync(viewer, complaintId, track: false, ct);
        return complaint is null ? FeedbackResult<ComplaintDto>.NotFound() : FeedbackResult<ComplaintDto>.Ok(await ToDtoAsync(complaint, ct));
    }

    /// <summary>Calls #10, #15, #22: one message of the conversation; 409 <c>complaint_closed</c> when final, 400 unless 1–1000 characters.</summary>
    public async Task<FeedbackResult<ComplaintMessageDto>> AddMessageAsync(
        ComplaintViewer viewer, Guid complaintId, ComplaintMessageRequest request, CancellationToken ct = default)
    {
        var complaint = await FindReadableAsync(viewer, complaintId, track: true, ct);
        if (complaint is null)
        {
            return FeedbackResult<ComplaintMessageDto>.NotFound();
        }

        if (ComplaintRules.IsClosed(complaint.Status))
        {
            return FeedbackResult<ComplaintMessageDto>.Conflict(FeedbackProblemTypes.ComplaintClosed);
        }

        var text = request.Text?.Trim() ?? "";
        if (text.Length is 0 or > FeedbackRules.MaxMessage)
        {
            return FeedbackResult<ComplaintMessageDto>.Invalid(new Dictionary<string, string> { ["text"] = FeedbackProblemTypes.MessageLength });
        }

        var message = new ComplaintMessage
        {
            Id = Guid.NewGuid(),
            ComplaintId = complaint.Id,
            AuthorId = viewer.UserId,
            AuthorRole = viewer.Role,
            Text = text,
            CreatedAt = time.GetUtcNow(),
        };
        db.ComplaintMessages.Add(message);
        await db.SaveChangesAsync(ct);

        var names = await access.GetNamesAsync([viewer.UserId], ct);
        return FeedbackResult<ComplaintMessageDto>.Ok(ToMessageDto(message, names));
    }

    // ---- Owner ----------------------------------------------------------------------------------------------

    /// <summary>Call #13: the complaints of one parking of the Owner (an archived one included), newest first, 20 a page; 404 for another's parking.</summary>
    public async Task<FeedbackResult<IReadOnlyList<ComplaintSummaryDto>>> ListForParkingAsync(
        Guid ownerId, Guid parkingId, ComplaintStatus? status, int page, CancellationToken ct = default)
    {
        var parking = await access.FindParkingAsync(parkingId, ct);
        if (parking is null || parking.OwnerId != ownerId)
        {
            return FeedbackResult<IReadOnlyList<ComplaintSummaryDto>>.NotFound();
        }

        var query = db.Complaints.AsNoTracking().Where(c => c.ParkingId == parkingId);
        if (status is { } wanted)
        {
            query = query.Where(c => c.Status == wanted);
        }

        return FeedbackResult<IReadOnlyList<ComplaintSummaryDto>>.Ok(
            await SummariesAsync(query, withDriver: true, (Math.Max(page, 1) - 1) * FeedbackRules.PageSize, FeedbackRules.PageSize, ct));
    }

    // ---- Administrator --------------------------------------------------------------------------------------

    /// <summary>Call #20: every complaint, optionally by status and parking, newest first, 20 a page.</summary>
    public async Task<IReadOnlyList<ComplaintSummaryDto>> ListAllAsync(ComplaintStatus? status, Guid? parkingId, int page, CancellationToken ct = default)
    {
        var query = db.Complaints.AsNoTracking().AsQueryable();
        if (status is { } wanted)
        {
            query = query.Where(c => c.Status == wanted);
        }

        if (parkingId is { } parking)
        {
            query = query.Where(c => c.ParkingId == parking);
        }

        return await SummariesAsync(query, withDriver: true, (Math.Max(page, 1) - 1) * FeedbackRules.PageSize, FeedbackRules.PageSize, ct);
    }

    /// <summary>Call #23: the Administrator moves the status (<see cref="ComplaintRules.CanMove"/>); who and when are recorded.</summary>
    public async Task<FeedbackResult<ComplaintDto>> SetStatusAsync(Guid adminId, Guid complaintId, ComplaintStatus status, CancellationToken ct = default)
    {
        var complaint = await db.Complaints.Include(c => c.Messages).FirstOrDefaultAsync(c => c.Id == complaintId, ct);
        if (complaint is null)
        {
            return FeedbackResult<ComplaintDto>.NotFound();
        }

        if (!Enum.IsDefined(status) || !ComplaintRules.CanMove(complaint.Status, status))
        {
            return FeedbackResult<ComplaintDto>.Conflict(FeedbackProblemTypes.InvalidTransition);
        }

        complaint.Status = status;
        complaint.StatusChangedAt = time.GetUtcNow();
        complaint.StatusChangedBy = adminId;
        await db.SaveChangesAsync(ct);
        return FeedbackResult<ComplaintDto>.Ok(await ToDtoAsync(complaint, ct));
    }

    // ---- Helpers --------------------------------------------------------------------------------------------

    /// <summary>The complaint with its messages if <paramref name="viewer"/> may read it; null otherwise (the same answer as unknown).</summary>
    private async Task<Complaint?> FindReadableAsync(ComplaintViewer viewer, Guid complaintId, bool track, CancellationToken ct)
    {
        var query = db.Complaints.Include(c => c.Messages).Where(c => c.Id == complaintId);
        if (!track)
        {
            query = query.AsNoTracking();
        }

        var complaint = await query.FirstOrDefaultAsync(ct);
        if (complaint is null)
        {
            return null;
        }

        switch (viewer.Role)
        {
            case AuthorRole.Administrator:
                return complaint;
            case AuthorRole.Driver:
                return complaint.DriverId == viewer.UserId ? complaint : null;
            default:
                var parking = await access.FindParkingAsync(complaint.ParkingId, ct);
                return parking is not null && parking.OwnerId == viewer.UserId ? complaint : null;
        }
    }

    private async Task<IReadOnlyList<ComplaintSummaryDto>> SummariesAsync(
        IQueryable<Complaint> query, bool withDriver, int skip, int take, CancellationToken ct)
    {
        var rows = await query
            .OrderByDescending(c => c.CreatedAt)
            .ThenBy(c => c.Id)
            .Skip(skip)
            .Take(take)
            .Select(c => new
            {
                c.Id,
                c.BookingId,
                c.ParkingId,
                c.DriverId,
                c.Category,
                c.Status,
                c.CreatedAt,
                Last = c.Messages.Max(m => (DateTimeOffset?)m.CreatedAt),
            })
            .ToListAsync(ct);

        var parkingNames = new Dictionary<Guid, string>();
        foreach (var parkingId in rows.Select(r => r.ParkingId).Distinct())
        {
            parkingNames[parkingId] = (await access.FindParkingAsync(parkingId, ct))?.Name ?? "";
        }

        var names = withDriver ? await access.GetNamesAsync(rows.Select(r => r.DriverId), ct) : new Dictionary<Guid, string>();
        return rows
            .Select(r => new ComplaintSummaryDto(
                r.Id, r.BookingId, parkingNames[r.ParkingId], r.Category, r.Status, r.CreatedAt, r.Last ?? r.CreatedAt,
                withDriver ? names.GetValueOrDefault(r.DriverId, "") : null))
            .ToList();
    }

    private async Task<ComplaintDto> ToDtoAsync(Complaint complaint, CancellationToken ct)
    {
        var messages = complaint.Messages.OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).ToList();
        var names = await access.GetNamesAsync(messages.Select(m => m.AuthorId).Append(complaint.DriverId), ct);
        var parking = await access.FindParkingAsync(complaint.ParkingId, ct);

        // The description is the first message of the conversation, the Driver's.
        var conversation = new List<ComplaintMessageDto>
        {
            new(complaint.Id, AuthorRole.Driver, names.GetValueOrDefault(complaint.DriverId, ""), complaint.Description, complaint.CreatedAt),
        };
        conversation.AddRange(messages.Select(m => ToMessageDto(m, names)));

        return new ComplaintDto(
            complaint.Id,
            complaint.BookingId,
            complaint.ParkingId,
            parking?.Name ?? "",
            names.GetValueOrDefault(complaint.DriverId, ""),
            complaint.Category,
            complaint.Description,
            complaint.Status,
            complaint.CreatedAt,
            DateTime.SpecifyKind(complaint.BookingStartUtc, DateTimeKind.Utc),
            DateTime.SpecifyKind(complaint.BookingEndUtc, DateTimeKind.Utc),
            conversation,
            complaint.Category == ComplaintCategory.Payment ? await access.GetPaymentAsync(complaint.BookingId, ct) : null);
    }

    private static ComplaintMessageDto ToMessageDto(ComplaintMessage message, IReadOnlyDictionary<Guid, string> names) =>
        new(message.Id, message.AuthorRole, names.GetValueOrDefault(message.AuthorId, ""), message.Text, message.CreatedAt);
}
