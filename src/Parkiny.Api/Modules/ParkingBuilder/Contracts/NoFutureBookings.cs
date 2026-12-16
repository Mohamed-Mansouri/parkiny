namespace Parkiny.Api.Modules.ParkingBuilder.Contracts;

/// <summary>
/// The <see cref="IFutureBookings"/> used until M2 exists: no space and no parking has a future booking
/// (spec assumption, FR-017, FR-022).
/// </summary>
public sealed class NoFutureBookings : IFutureBookings
{
    private static readonly IReadOnlySet<Guid> None = new HashSet<Guid>();

    public Task<IReadOnlySet<Guid>> BookedSpacesAsync(IEnumerable<Guid> spaceIds, CancellationToken ct = default) =>
        Task.FromResult(None);

    public Task<bool> HasAnyAsync(Guid parkingId, CancellationToken ct = default) => Task.FromResult(false);

    public Task<IReadOnlyList<FutureBookingSlot>> ListForSpacesAsync(IEnumerable<Guid> spaceIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FutureBookingSlot>>([]);
}
