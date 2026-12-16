using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Parkiny.Api.Modules.Core.Locks;

/// <summary>
/// The <c>space:{id}</c> locks shared by M1 and M2 (004 contracts/services.md "Shared space locks", D1,
/// D7). A booking holds its space's lock from its checks to its commit; M1's layout and level saves hold
/// the same locks from their future-bookings re-check to their commit, so one always sees the other's
/// result. Locks are taken in id order, so two savers never wait for each other in a cycle.
/// </summary>
public static class SpaceLocks
{
    /// <summary>The lock name of a space.</summary>
    public static string Resource(Guid spaceId) => $"space:{spaceId:D}";

    /// <summary>Locks the spaces, sorted by id, in the context's open transaction (throws without one).</summary>
    public static async Task AcquireAsync(DatabaseFacade db, IEnumerable<Guid> spaceIds, CancellationToken ct = default)
    {
        foreach (var id in spaceIds.Distinct().Order())
        {
            await AppLocks.AcquireAsync(db, Resource(id), ct);
        }
    }

    /// <summary>Gives one space's lock back before the transaction ends.</summary>
    public static Task ReleaseAsync(DatabaseFacade db, Guid spaceId, CancellationToken ct = default) =>
        AppLocks.ReleaseAsync(db, Resource(spaceId), ct);
}
