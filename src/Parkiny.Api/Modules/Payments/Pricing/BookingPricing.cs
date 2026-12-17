using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Payments.Pricing;

/// <summary>
/// M3's <see cref="IBookingPricing"/> (005 US2, T018; FR-005, FR-007, FR-008, FR-010): rates for M2's search,
/// parking page and booking in one query, the price of a slot from <see cref="PriceRules"/> (the server alone
/// computes it), and the price fixed in <c>BookingCharges</c> when M2 saves a booking. Replaces
/// <see cref="NoPricing"/> in <see cref="PaymentsModule"/>. <see cref="HoldFor"/> stays null until US3 turns
/// the payment step on (T025).
/// </summary>
public sealed class BookingPricing(PaymentsDbContext db, TimeProvider time, IOptions<PaymentsOptions> options) : IBookingPricing
{
    public bool Enabled => true;

    /// <summary>The payment hold of a new booking (FR-012, FR-013): <c>Payments:HoldMinutes</c>.</summary>
    public TimeSpan? HoldFor => TimeSpan.FromMinutes(options.Value.HoldMinutes);

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<SpaceType, int>>> RatesAsync(
        IReadOnlyCollection<Guid> parkingIds, CancellationToken ct = default)
    {
        if (parkingIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyDictionary<SpaceType, int>>();
        }

        var ids = parkingIds.Distinct().ToList();
        var rows = await db.Rates.AsNoTracking()
            .Where(r => ids.Contains(r.ParkingId))
            .Select(r => new { r.ParkingId, r.SpaceType, r.HourlyMillimes })
            .ToListAsync(ct);

        // A parking without any rate is absent from the answer, as a type without a rate is absent from its entry.
        return rows
            .GroupBy(r => r.ParkingId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyDictionary<SpaceType, int>)g.ToDictionary(r => r.SpaceType, r => r.HourlyMillimes));
    }

    public int Price(int hourlyMillimes, DateTime startUtc, DateTime endUtc) => PriceRules.Price(hourlyMillimes, startUtc, endUtc);

    /// <summary>
    /// Stores the booking's price, fixed at the rate M2 read when it chose the space (FR-010). A second call
    /// for the same booking changes nothing, so a retry can't change a price.
    /// </summary>
    public async Task ChargeAsync(Bookings.Contracts.BookingCharge charge, CancellationToken ct = default)
    {
        if (await db.BookingCharges.AnyAsync(c => c.BookingId == charge.BookingId, ct))
        {
            return;
        }

        var quarters = PriceRules.Quarters(charge.StartUtc, charge.EndUtc);
        db.BookingCharges.Add(new Data.BookingCharge
        {
            BookingId = charge.BookingId,
            DriverId = charge.DriverId,
            ParkingId = charge.ParkingId,
            SpaceType = charge.SpaceType,
            HourlyMillimes = charge.HourlyMillimes,
            Quarters = quarters,
            AmountMillimes = PriceRules.Price(charge.HourlyMillimes, quarters),
            CreatedAt = time.GetUtcNow(),
        });
        await db.SaveChangesAsync(ct);
    }
}
