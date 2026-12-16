using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings.Owner;

/// <summary>
/// The Owner's M2 endpoints under <c>/api/bookings/owner</c> (policy <c>ParkingOwner</c>; 004
/// contracts/api.md "Owner"): day view and its parking filter, check-in lookup (10 per minute, D4) and
/// check-in by code or (day view) by id, Owner cancel.
/// </summary>
public static class OwnerEndpoints
{
    public static RouteGroupBuilder MapOwnerEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/day", DayAsync);
        group.MapGet("/checkin/{code}", LookupAsync).RequireRateLimiting(BookingsModule.CheckInLimit);
        group.MapPost("/checkin/{code}", CheckInAsync);
        group.MapPost("/{id:guid}/cancel", CancelAsync);
        group.MapPost("/{id:guid}/checkin", CheckInByIdAsync);
        group.MapGet("/parkings", ParkingsAsync);
        return group;
    }

    /// <summary>The Owner's non-archived parkings, by name (the day view's filter).</summary>
    private static async Task<IResult> ParkingsAsync(
        ICurrentUser user, Parkiny.Api.Modules.ParkingBuilder.Contracts.IParkingDirectory directory, CancellationToken ct) =>
        Results.Ok((await directory.GetOwnedAsync(user.UserId!.Value, ct)).Select(p => new BookingParking(p.Id, p.Name, p.Address)).ToList());

    private static async Task<IResult> CheckInByIdAsync(Guid id, ICurrentUser user, CheckInService checkIn, CancellationToken ct) =>
        ToResult(await checkIn.CheckInByIdAsync(user.UserId!.Value, id, ct));

    private static IResult ToResult(CheckInResult? result) =>
        result is null ? BookingProblems.NotFound()
        : CheckInService.ProblemOf(result.State) is { } problem ? BookingProblems.Conflict(problem)
        : Results.Ok(result.Booking);

    private static async Task<IResult> DayAsync(
        string? date, string? parkingId, ICurrentUser user, OwnerBookingService owner, CancellationToken ct)
    {
        if (TunisTime.ParseDate(date) is not { } day)
        {
            return BookingProblems.Validation("date");
        }

        Guid? parking = null;
        if (!string.IsNullOrWhiteSpace(parkingId))
        {
            if (!Guid.TryParse(parkingId, out var id))
            {
                return BookingProblems.Validation("parkingId");
            }

            parking = id;
        }

        return Results.Ok(await owner.GetDayAsync(user.UserId!.Value, day, parking, ct));
    }

    private static async Task<IResult> LookupAsync(string code, ICurrentUser user, CheckInService checkIn, CancellationToken ct) =>
        await checkIn.LookupAsync(user.UserId!.Value, code, ct) is { } found
            ? Results.Ok(new CheckInLookup(found.Booking!, found.State))
            : BookingProblems.NotFound();

    private static async Task<IResult> CheckInAsync(string code, ICurrentUser user, CheckInService checkIn, CancellationToken ct) =>
        ToResult(await checkIn.CheckInAsync(user.UserId!.Value, code, ct));

    private static async Task<IResult> CancelAsync(
        Guid id, OwnerCancelRequest? request, ICurrentUser user, OwnerBookingService owner, CancellationToken ct)
    {
        var (outcome, booking) = await owner.CancelAsync(user.UserId!.Value, id, request?.Reason, ct);
        return outcome switch
        {
            OwnerCancelOutcome.Cancelled => Results.Ok(booking),
            OwnerCancelOutcome.InvalidReason => BookingProblems.Validation("reason"),
            OwnerCancelOutcome.NotCancellable => BookingProblems.Conflict(BookingProblemTypes.NotCancellable),
            _ => BookingProblems.NotFound(),
        };
    }
}
