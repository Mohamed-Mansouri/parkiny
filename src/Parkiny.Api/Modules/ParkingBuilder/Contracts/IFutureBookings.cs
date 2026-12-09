namespace Parkiny.Api.Modules.ParkingBuilder.Contracts;

/// <summary>
/// Future bookings, as M2 knows them (FR-017, FR-022; contracts/services.md). M1 defines this port and M2
/// implements it, so M1 never reads M2's tables (constitution I). Until M2 exists M1 registers
/// <see cref="NoFutureBookings"/>; M2 replaces that registration and changes nothing in M1.
/// </summary>
public interface IFutureBookings
{
    /// <summary>The ids, among the given spaces, that have at least one booking ending after now.</summary>
    Task<IReadOnlySet<Guid>> BookedSpacesAsync(IEnumerable<Guid> spaceIds, CancellationToken ct = default);

    /// <summary>True when any space of the parking has such a booking.</summary>
    Task<bool> HasAnyAsync(Guid parkingId, CancellationToken ct = default);
}
