using System.Collections.Concurrent;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// Stand-in for M2 in tests (002 contracts/services.md): marks chosen spaces or parkings as having
/// future bookings, so the refusals of FR-017 and FR-022 can be tested before M2 exists. Nothing is
/// booked until a test marks it.
/// </summary>
public sealed class FakeFutureBookings : IFutureBookings
{
    private readonly ConcurrentDictionary<Guid, byte> _spaces = new();
    private readonly ConcurrentDictionary<Guid, byte> _parkings = new();

    /// <summary>Marks spaces as having a future booking.</summary>
    public void BookSpaces(params Guid[] spaceIds)
    {
        foreach (var id in spaceIds)
        {
            _spaces[id] = 0;
        }
    }

    /// <summary>Marks a parking as having a future booking on some space.</summary>
    public void BookParking(Guid parkingId) => _parkings[parkingId] = 0;

    /// <summary>No booking anywhere, as <see cref="NoFutureBookings"/>.</summary>
    public void Clear()
    {
        _spaces.Clear();
        _parkings.Clear();
    }

    public Task<IReadOnlySet<Guid>> BookedSpacesAsync(IEnumerable<Guid> spaceIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<Guid>>(spaceIds.Where(_spaces.ContainsKey).ToHashSet());

    public Task<bool> HasAnyAsync(Guid parkingId, CancellationToken ct = default) =>
        Task.FromResult(_parkings.ContainsKey(parkingId));

    /// <summary>No times are known for marked spaces: empty, so M1-only tests behave as before.</summary>
    public Task<IReadOnlyList<FutureBookingSlot>> ListForSpacesAsync(IEnumerable<Guid> spaceIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FutureBookingSlot>>([]);
}
