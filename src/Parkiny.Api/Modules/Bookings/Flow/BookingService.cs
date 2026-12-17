using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Bookings.Search;
using Parkiny.Api.Modules.Core.Locks;
using Parkiny.Api.Modules.Core.Vehicles;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Bookings.Flow;

/// <summary>
/// The outcome of a booking request: the booking, or the problem code (and, for <c>validation</c>, the
/// fields) to answer with.
/// </summary>
public sealed record CreateResult(Booking? Booking, string? Problem = null, IReadOnlyList<string>? Fields = null, SlotError SlotError = SlotError.None);

/// <summary>
/// Booking a space (004 US2; FR-007–FR-015; research.md R1, R6; D1, D4, U2). Everything that can change
/// between two requests is checked inside one transaction holding, in this order, the space lock (one
/// space at a time, also with « Choisir pour moi »), then the vehicle lock, then the Driver lock, so two
/// requests can never both pass the overlap, vehicle or limit checks, and never wait for each other in
/// a cycle. M1 holds the same space locks when it removes a space or puts it out of service (D7).
/// 005 (FR-005, FR-010): a space whose type has no rate is refused with <c>rates_not_set</c> (« Choisir pour
/// moi » only picks rated types), and the price is fixed through <see cref="IBookingPricing.ChargeAsync"/> once
/// the booking is saved.
/// </summary>
public sealed class BookingService(
    BookingsDbContext db,
    IParkingDirectory directory,
    IVehicleService vehicles,
    IBookingPricing pricing,
    TimeProvider time,
    ILogger<BookingService> logger)
{
    /// <summary>How many times a new check-in code is drawn when the unique index refuses one.</summary>
    private const int CodeAttempts = 5;

    public async Task<CreateResult> CreateAsync(Guid driverId, CreateBookingRequest request, CancellationToken ct = default)
    {
        // 1. The request itself.
        if (!SlotRules.TryParse(request.StartDate, request.Start, request.EndDate, request.End, out var slot))
        {
            return Invalid("startDate", "start", "endDate", "end");
        }

        var slotError = SlotRules.Check(slot, TunisTime.LocalNow(time));
        if (slotError != SlotError.None)
        {
            return slotError == SlotError.Invalid
                ? Invalid("startDate", "start", "endDate", "end")
                : new CreateResult(null, SlotRules.ProblemType(slotError), SlotError: slotError);
        }

        if (request.SpaceId is null && !request.PickForMe)
        {
            return Invalid("spaceId");
        }

        var vehicle = (await vehicles.GetForDriverAsync(driverId, ct)).FirstOrDefault(v => v.Id == request.VehicleId);
        if (vehicle is null)
        {
            return Invalid("vehicleId"); // none, or another Driver's: never say which
        }

        // 2. The parking, its hours and its spaces as M1 has them now.
        var check = await CheckParkingAsync(request.ParkingId, slot, ct);
        if (check.Problem is not null)
        {
            return new CreateResult(null, check.Problem);
        }

        var (startUtc, endUtc) = (TunisTime.ToUtc(slot.StartLocal), TunisTime.ToUtc(slot.EndLocal));
        var spaces = check.Spaces!;

        // The parking's rates (null without a pricing module: 004 behaviour, nothing refused for want of a rate).
        var rates = pricing.Enabled
            ? (await pricing.RatesAsync([request.ParkingId], ct)).GetValueOrDefault(request.ParkingId) ?? new Dictionary<SpaceType, int>()
            : null;
        var pickFrom = rates is null ? spaces : spaces.Where(s => rates.ContainsKey(s.Type)).ToList();

        List<PublishedSpace> candidates;
        if (request.PickForMe)
        {
            var taken = await db.TakenSpacesAsync([request.ParkingId], startUtc, endUtc, ct);
            var order = BookingRules.PickOrder(PickCandidates(pickFrom), taken, request.Pmr).Select(c => c.Id).ToList();
            if (request.SpaceId is { } preferred && order.Remove(preferred))
            {
                order.Insert(0, preferred); // the space the summary named, if still a candidate
            }

            candidates = order.Select(id => spaces.First(s => s.Id == id)).ToList();
            if (candidates.Count == 0)
            {
                // Spaces would fit if their type had a rate: say so rather than "no space fits" (FR-005).
                return new CreateResult(null, rates is not null && BookingRules.PickOrder(PickCandidates(spaces), taken, request.Pmr).Any()
                    ? PaymentProblemTypes.RatesNotSet
                    : BookingProblemTypes.NoSpaceFits);
            }
        }
        else
        {
            var space = spaces.FirstOrDefault(s => s.Id == request.SpaceId);
            if (space is null || space.OutOfService)
            {
                return new CreateResult(null, BookingProblemTypes.SpaceUnavailable);
            }

            if (rates is not null && !rates.ContainsKey(space.Type))
            {
                return new CreateResult(null, PaymentProblemTypes.RatesNotSet); // « Tarifs non définis » (Q1)
            }

            candidates = [space];
        }

        // A PMR space needs the card box (FR-007a): the one chosen by hand, or any picked with « Place PMR ».
        var pmrSpace = request.PickForMe ? request.Pmr : candidates[0].Type == SpaceType.Pmr;
        if (pmrSpace && !request.PmrCardConfirmed)
        {
            return new CreateResult(null, BookingProblemTypes.PmrCardRequired); // FR-007a
        }

        // 3. One transaction: space, then vehicle, then Driver locks; checks; insert.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        PublishedSpace? chosen = null;
        foreach (var candidate in candidates)
        {
            await SpaceLocks.AcquireAsync(db.Database, [candidate.Id], ct);
            var busy = await db.Bookings.Where(b => b.SpaceId == candidate.Id).Overlapping(startUtc, endUtc).AnyAsync(ct);
            if (!busy)
            {
                chosen = candidate;
                break;
            }

            await SpaceLocks.ReleaseAsync(db.Database, candidate.Id, ct); // never more than one space lock (U2)
        }

        if (chosen is null)
        {
            return new CreateResult(null, request.PickForMe ? BookingProblemTypes.NoSpaceFits : BookingProblemTypes.SpaceTaken);
        }

        await BookingLocks.AcquireAsync(db.Database, vehicle.Id, driverId, ct);

        // M1 may have changed the parking or the space since step 2: read it again under the space lock.
        var recheck = await CheckParkingAsync(request.ParkingId, slot, ct);
        if (recheck.Problem is not null)
        {
            return new CreateResult(null, recheck.Problem);
        }

        var current = recheck.Spaces!.FirstOrDefault(s => s.Id == chosen.Id);
        if (current is null || current.OutOfService)
        {
            return new CreateResult(null, BookingProblemTypes.SpaceUnavailable);
        }

        if (await db.Bookings.Where(b => b.VehicleId == vehicle.Id).Overlapping(startUtc, endUtc).AnyAsync(ct))
        {
            return new CreateResult(null, BookingProblemTypes.VehicleBusy); // FR-011
        }

        var nowUtc = time.GetUtcNow().UtcDateTime;
        if (await db.Bookings.Active().CountAsync(b => b.DriverId == driverId && b.EndUtc > nowUtc, ct) >= BookingRules.MaxActiveBookings)
        {
            return new CreateResult(null, BookingProblemTypes.BookingLimit); // FR-009a
        }

        if (current.Type == SpaceType.Pmr && !request.PmrCardConfirmed)
        {
            return new CreateResult(null, BookingProblemTypes.PmrCardRequired); // M1 changed the type meanwhile
        }

        var hourly = 0;
        if (rates is not null && !rates.TryGetValue(current.Type, out hourly))
        {
            return new CreateResult(null, PaymentProblemTypes.RatesNotSet); // M1 changed the type meanwhile
        }

        // 005 (FR-012): with a payment module the booking is held for payment (Pending) until its deadline.
        var hold = rates is not null ? pricing.HoldFor : null;
        var createdAt = time.GetUtcNow();
        var booking = new Booking
        {
            Id = Guid.NewGuid(),
            Code = CheckInCode.New(),
            DriverId = driverId,
            VehicleId = vehicle.Id,
            Plate = vehicle.Plate,
            ParkingId = request.ParkingId,
            LevelId = current.LevelId,
            SpaceId = current.Id,
            SpaceCode = current.Code,
            LevelName = current.LevelName,
            SpaceType = current.Type,
            PmrCardConfirmed = current.Type == SpaceType.Pmr && request.PmrCardConfirmed,
            StartUtc = startUtc,
            EndUtc = endUtc,
            Status = hold is null ? BookingState.Confirmed : BookingState.Pending,
            PaymentDueUtc = hold is null ? null : createdAt.UtcDateTime + hold.Value,
            CreatedAt = createdAt,
        };

        db.Bookings.Add(booking);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.SaveChangesAsync(ct);
                break;
            }
            catch (DbUpdateException e) when (attempt < CodeAttempts && e.InnerException is SqlException { Number: 2601 or 2627 })
            {
                booking.Code = CheckInCode.New(); // the code was already used (50 random bits: very rare)
            }
        }

        await transaction.CommitAsync(ct);
        if (rates is not null)
        {
            await ChargeAsync(booking, hourly, ct);
        }

        return new CreateResult(booking);
    }

    /// <summary>
    /// Fixes the price right after the commit (FR-010). If M3 fails, the booking stays and shows no price: it is
    /// logged, never thrown into the Driver's request (contracts/services.md).
    /// </summary>
    private async Task ChargeAsync(Booking booking, int hourlyMillimes, CancellationToken ct)
    {
        try
        {
            await pricing.ChargeAsync(
                new BookingCharge(booking.Id, booking.DriverId, booking.ParkingId, booking.SpaceType, hourlyMillimes, booking.StartUtc, booking.EndUtc), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "The price of booking {BookingId} could not be stored.", booking.Id);
        }
    }

    /// <summary>The parking must be published, open for the whole slot, and have its spaces (FR-012, FR-013).</summary>
    private async Task<(string? Problem, IReadOnlyList<PublishedSpace>? Spaces)> CheckParkingAsync(Guid parkingId, LocalSlot slot, CancellationToken ct)
    {
        var parking = (await directory.GetPublishedAsync(ct)).FirstOrDefault(p => p.Id == parkingId);
        if (parking is null)
        {
            return (await directory.FindAsync(parkingId, ct) is null ? ProblemTypes.NotFound : BookingProblemTypes.ParkingUnavailable, null);
        }

        if (!SearchRules.IsOpenForSlot(parking.AlwaysOpen, parking.OpeningPeriods, slot.StartLocal, slot.EndLocal))
        {
            return (BookingProblemTypes.OutsideOpeningHours, null);
        }

        var spaces = await directory.GetSpacesAsync(parkingId, ct);
        return spaces is null ? (BookingProblemTypes.ParkingUnavailable, null) : (null, spaces);
    }

    /// <summary>M1 lists spaces by level position then code; the level's rank in that list is its position.</summary>
    private static IEnumerable<PickCandidate> PickCandidates(IReadOnlyList<PublishedSpace> spaces)
    {
        var levels = spaces.Select(s => s.LevelId).Distinct().Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        return spaces.Select(s => new PickCandidate(s.Id, levels[s.LevelId], s.Code, s.Type, s.OutOfService));
    }

    private static CreateResult Invalid(params string[] fields) => new(null, ProblemTypes.Validation, fields);
}
