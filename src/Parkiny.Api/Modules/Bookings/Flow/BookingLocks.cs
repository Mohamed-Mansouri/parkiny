using Microsoft.EntityFrameworkCore.Infrastructure;
using Parkiny.Api.Modules.Core.Locks;

namespace Parkiny.Api.Modules.Bookings.Flow;

/// <summary>
/// The vehicle and Driver locks of a booking (004 research.md R1, D1). Order for one booking: the space
/// (<see cref="SpaceLocks"/>), then the vehicle, then the Driver, always.
/// </summary>
public static class BookingLocks
{
    public static string VehicleResource(Guid vehicleId) => $"vehicle:{vehicleId:D}";

    public static string DriverResource(Guid driverId) => $"driver:{driverId:D}";

    /// <summary>Locks the vehicle, then the Driver, in the context's open transaction.</summary>
    public static async Task AcquireAsync(DatabaseFacade db, Guid vehicleId, Guid driverId, CancellationToken ct = default)
    {
        await AppLocks.AcquireAsync(db, VehicleResource(vehicleId), ct);
        await AppLocks.AcquireAsync(db, DriverResource(driverId), ct);
    }
}
