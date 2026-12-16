using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Bookings.Search;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Bookings.Flow;

/// <summary>
/// The booking page of a parking for a slot (004 US2, FR-006): M1's levels with their layout, each space
/// free, taken or unavailable (out of service) for the slot.
/// </summary>
public sealed class AvailabilityService(IParkingDirectory directory, BookingsDbContext db)
{
    /// <summary>Null when the parking is not published (draft, archived, unknown).</summary>
    public async Task<ParkingAvailability?> GetAsync(Guid parkingId, LocalSlot slot, CancellationToken ct = default)
    {
        var parking = (await directory.GetPublishedAsync(ct)).FirstOrDefault(p => p.Id == parkingId);
        var levels = parking is null ? null : await directory.GetLevelsAsync(parkingId, ct);
        if (parking is null || levels is null)
        {
            return null;
        }

        var taken = await db.TakenSpacesAsync([parkingId], TunisTime.ToUtc(slot.StartLocal), TunisTime.ToUtc(slot.EndLocal), ct);
        return new ParkingAvailability(
            parking.Id,
            parking.Name,
            parking.Address,
            parking.AlwaysOpen,
            parking.OpeningPeriods.Select(OpeningHours.ToDto).ToList(),
            SearchRules.IsOpenForSlot(parking.AlwaysOpen, parking.OpeningPeriods, slot.StartLocal, slot.EndLocal),
            levels
                .Select(l => new AvailabilityLevel(
                    l.Id,
                    l.Name,
                    l.Layout,
                    l.Layout.Spaces.ToDictionary(
                        s => s.Id,
                        s => s.OutOfService ? SpaceAvailability.Unavailable
                            : taken.Contains(s.Id) ? SpaceAvailability.Taken
                            : SpaceAvailability.Free)))
                .ToList(),
            PriceNote.SetByM3);
    }
}
