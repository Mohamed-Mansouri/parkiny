using Parkiny.Api.Modules.Bookings.Qr;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Bookings.Flow;

/// <summary>
/// The Driver's booking endpoints (004 contracts/api.md "Driver", US2, US3). The group requires policy
/// <c>Driver</c>; a Driver only sees and changes their own bookings (<c>404</c> for anyone else's).
/// </summary>
public static class BookingEndpoints
{
    public static RouteGroupBuilder MapBookingEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/parkings/{id:guid}", AvailabilityAsync);
        group.MapPost("", CreateAsync).RequireRateLimiting(BookingsModule.CreateLimit);
        group.MapGet("/mine", MineAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/{id:guid}/cancel", CancelAsync);
        group.MapGet("/{id:guid}/cancel-preview", CancelPreviewAsync);
        return group;
    }

    private static async Task<IResult> AvailabilityAsync(
        Guid id, string? startDate, string? start, string? endDate, string? end,
        AvailabilityService availability, TimeProvider time, CancellationToken ct)
    {
        var (slot, error) = BookingProblems.ReadSlot(startDate, start, endDate, end, time);
        if (error != SlotError.None)
        {
            return BookingProblems.Slot(error);
        }

        return await availability.GetAsync(id, slot, ct) is { } page ? Results.Ok(page) : BookingProblems.NotFound();
    }

    private static async Task<IResult> CreateAsync(
        CreateBookingRequest? request, ICurrentUser user, BookingService bookings, MyBookingsService mine, TimeProvider time, CancellationToken ct)
    {
        if (request is null)
        {
            return BookingProblems.Validation("body");
        }

        var result = await bookings.CreateAsync(user.UserId!.Value, request, ct);
        if (result.Booking is { } booking)
        {
            var dto = (await mine.ToDtosAsync([booking], time.GetUtcNow().UtcDateTime, ct))[0];
            return Results.Created($"/api/bookings/{booking.Id}", dto);
        }

        return result.Problem switch
        {
            ProblemTypes.Validation => BookingProblems.Validation([.. result.Fields!]),
            ProblemTypes.NotFound => BookingProblems.NotFound(),
            _ when result.SlotError != SlotError.None => BookingProblems.Slot(result.SlotError),
            _ => BookingProblems.Conflict(result.Problem!),
        };
    }

    private static async Task<IResult> MineAsync(ICurrentUser user, MyBookingsService mine, CancellationToken ct) =>
        Results.Ok(await mine.GetMineAsync(user.UserId!.Value, ct));

    /// <summary>The detail, with the QR code inline (an &lt;img&gt; can't send the CSRF header); never cached.</summary>
    private static async Task<IResult> GetAsync(Guid id, HttpContext context, ICurrentUser user, MyBookingsService mine, CancellationToken ct)
    {
        if (await mine.GetAsync(user.UserId!.Value, id, ct, withQr: true) is not { } booking)
        {
            return BookingProblems.NotFound();
        }

        context.Response.Headers.CacheControl = "private, no-store";
        return Results.Ok(booking);
    }

    /// <summary>005 (FR-030): « Remboursement intégral » or none, before the Driver confirms.</summary>
    private static async Task<IResult> CancelPreviewAsync(Guid id, ICurrentUser user, MyBookingsService mine, CancellationToken ct)
    {
        var (refund, cancellable) = await mine.PreviewCancelAsync(user.UserId!.Value, id, ct);
        return refund is null ? BookingProblems.NotFound()
            : cancellable ? Results.Ok(new CancelPreviewDto(refund.Value))
            : BookingProblems.Conflict(BookingProblemTypes.NotCancellable);
    }

    private static async Task<IResult> CancelAsync(Guid id, ICurrentUser user, MyBookingsService mine, CancellationToken ct)
    {
        var (outcome, booking) = await mine.CancelAsync(user.UserId!.Value, id, ct);
        return outcome switch
        {
            DriverCancelOutcome.Cancelled => Results.Ok(booking),
            DriverCancelOutcome.NotCancellable => BookingProblems.Conflict(BookingProblemTypes.NotCancellable),
            _ => BookingProblems.NotFound(),
        };
    }
}
