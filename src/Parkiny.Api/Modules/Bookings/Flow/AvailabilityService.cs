using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Bookings.Search;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.Reviews.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Bookings.Flow;

/// <summary>
/// The booking page of a parking for a slot (004 US2, FR-006): M1's levels with their layout, each space
/// free, taken or unavailable (out of service) for the slot. 005 (FR-005, FR-009): the slot's price for each space
/// type, and the spaces of a type without a rate are unavailable (clarification Q1).
/// </summary>
public sealed class AvailabilityService(IParkingDirectory directory, BookingsDbContext db, IBookingPricing pricing, IReviewsDirectory reviews)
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

        var (startUtc, endUtc) = (TunisTime.ToUtc(slot.StartLocal), TunisTime.ToUtc(slot.EndLocal));
        var taken = await db.TakenSpacesAsync([parkingId], startUtc, endUtc, ct);

        // Every type of the parking gets an entry: its price for the slot, or null without a rate.
        IReadOnlyDictionary<SpaceType, int?>? prices = null;
        if (pricing.Enabled)
        {
            var rates = (await pricing.RatesAsync([parkingId], ct)).GetValueOrDefault(parkingId);
            prices = levels
                .SelectMany(l => l.Layout.Spaces)
                .Select(s => s.Type)
                .Distinct()
                .OrderBy(t => t)
                .ToDictionary(t => t, t => rates is not null && rates.TryGetValue(t, out var hourly) ? pricing.Price(hourly, startUtc, endUtc) : (int?)null);
        }

        // 006 (D3): the parking's rating from M4, in one call; a failure leaves it empty (spec US2.5).
        RatingSummary? rating = null;
        try
        {
            rating = (await reviews.GetRatingsAsync([parkingId], ct)).GetValueOrDefault(parkingId);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // no rating shown
        }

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
                        s => s.OutOfService || (prices is not null && prices[s.Type] is null) ? SpaceAvailability.Unavailable
                            : taken.Contains(s.Id) ? SpaceAvailability.Taken
                            : SpaceAvailability.Free)))
                .ToList(),
            prices is null ? PriceNote.SetByM3 : prices.Values.Any(p => p is not null) ? PriceNote.Price : PriceNote.RatesNotSet,
            prices,
            rating?.Average,
            rating?.Count ?? 0);
    }
}
