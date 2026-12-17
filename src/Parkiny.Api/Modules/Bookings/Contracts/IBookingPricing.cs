using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Bookings.Contracts;

/// <summary>
/// Prices for search, the parking page and booking (005 contracts/services.md; FR-005, FR-007–FR-010;
/// decision D5). Owned by M2 with the harmless default <see cref="NoPricing"/>; M3 replaces it with
/// <c>services.Replace</c>, so M2 never reads M3's tables.
/// </summary>
public interface IBookingPricing
{
    /// <summary>
    /// False for <see cref="NoPricing"/>: no module prices anything, so M2 keeps its placeholder and doesn't
    /// refuse unrated spaces. True once M3 is registered: a space whose type has no rate can't be booked (FR-005).
    /// </summary>
    bool Enabled { get; }

    /// <summary>Rates of these parkings by space type (a type without a rate is absent). One call per search.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<SpaceType, int>>> RatesAsync(
        IReadOnlyCollection<Guid> parkingIds, CancellationToken ct = default);

    /// <summary>The price in millimes of a slot at an hourly rate in millimes (pure rule, R2).</summary>
    int Price(int hourlyMillimes, DateTime startUtc, DateTime endUtc);

    /// <summary>How long a new booking is held for payment; null = no payment step (004 behaviour).</summary>
    TimeSpan? HoldFor { get; }

    /// <summary>Fixes the booking's price (called by M2 right after the booking is saved).</summary>
    Task ChargeAsync(BookingCharge charge, CancellationToken ct = default);
}

/// <summary>What M2 tells M3 about a new booking to fix its price.</summary>
public sealed record BookingCharge(
    Guid BookingId, Guid DriverId, Guid ParkingId, SpaceType SpaceType, int HourlyMillimes, DateTime StartUtc, DateTime EndUtc);

/// <summary>
/// M2's default until M3 is registered: no rates (M2 keeps its « Prix : fixé par M3 » placeholder), no hold
/// (bookings are created <c>Confirmed</c> as in 004), nothing charged.
/// </summary>
public sealed class NoPricing : IBookingPricing
{
    private static readonly IReadOnlyDictionary<Guid, IReadOnlyDictionary<SpaceType, int>> None =
        new Dictionary<Guid, IReadOnlyDictionary<SpaceType, int>>();

    public bool Enabled => false;

    public TimeSpan? HoldFor => null;

    public Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<SpaceType, int>>> RatesAsync(
        IReadOnlyCollection<Guid> parkingIds, CancellationToken ct = default) => Task.FromResult(None);

    public int Price(int hourlyMillimes, DateTime startUtc, DateTime endUtc) => 0;

    public Task ChargeAsync(BookingCharge charge, CancellationToken ct = default) => Task.CompletedTask;
}
