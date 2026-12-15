# In-process contracts: M2 with M1 and the shared core

Modules talk through services, never through each other's tables (constitution I). 002
[contracts/services.md](../../002-parking-builder/contracts/services.md) defines the two M1 ports; this
file lists what 004 implements and what it adds to M1. **The additions to M1 were approved by Med (M1
owner), P-0098 (plan.md D5).**

## M2 implements M1's port: `IFutureBookings`

```csharp
// src/Parkiny.Api/Modules/Bookings/Contracts/FutureBookings.cs
public sealed class FutureBookings(BookingsDbContext db, TimeProvider time) : IFutureBookings
{
    // Ids among spaceIds with an active booking (not cancelled) ending after now (spec FR-022).
    Task<IReadOnlySet<Guid>> BookedSpacesAsync(IEnumerable<Guid> spaceIds, CancellationToken ct = default);

    // True when any space of the parking has such a booking.
    Task<bool> HasAnyAsync(Guid parkingId, CancellationToken ct = default);

    // NEW (FR-022a): those bookings' space and times, for the out-of-service message. No Driver data.
    Task<IReadOnlyList<FutureBookingSlot>> ListForSpacesAsync(IEnumerable<Guid> spaceIds, CancellationToken ct = default);
}

public sealed record FutureBookingSlot(Guid SpaceId, DateTime StartUtc, DateTime EndUtc);
```

- `BookingsModule` registers it with `services.Replace(ServiceDescriptor.Scoped<IFutureBookings, FutureBookings>())`,
  so `NoFutureBookings` is no longer used and module order doesn't matter.
- **M1 change for FR-022a** (small): `LayoutService.SaveAsync` calls `ListForSpacesAsync` for spaces whose
  `OutOfService` turns true, and refuses with outcome `SpacesBookedOutOfService` (API `409
  spaces_booked_out_of_service`, [api.md](api.md)). `NoFutureBookings` returns an empty list.

## M2 asks M1 to add to `IParkingDirectory`

```csharp
// Owner of any parking, archived included (check-in, day view, Owner cancel).
public sealed record ParkingReference(Guid Id, string Name, string Address, ParkingStatus Status, Guid OwnerId); // + OwnerId

// The Owner's non-archived parkings, for the day view's filter.
Task<IReadOnlyList<ParkingReference>> GetOwnedAsync(Guid ownerId, CancellationToken ct = default);

// A published parking's levels for the Driver's read-only view: spaces (with shapes), aisles, entrances.
// Null when not published. No level image (003 FR-005).
Task<IReadOnlyList<PublishedLevel>?> GetLevelsAsync(Guid parkingId, CancellationToken ct = default);
```

- `PublishedLevel` reuses 002's layout DTOs (`SpaceDto`, `AisleDto`, `EntranceDto` in
  `Parkiny.Shared/ParkingBuilder`), so the client's read-only canvas (002 US7) draws M2's booking page
  with the same component, adding the free / taken / chosen colours.

## M2 reads from the shared core

- `IVehicleService.GetForDriverAsync(userId)` — the Driver's vehicles (already offered "for other
  modules" [verified in repo]).
- `ICoreUserService` — Driver display names for the Owner's day view: new read-only
  `GetDisplayNamesAsync(ids) → IReadOnlyDictionary<Guid, string>` (shared core; approved by Med, P-0098).

## Shared space locks (D7)

```csharp
// src/Parkiny.Api/Modules/Core/Locks/SpaceLocks.cs — shared core, used by M1 and M2.
public static class SpaceLocks
{
    // Takes exclusive app locks "space:{id}" owned by the current transaction, sorted by id.
    // Throws when no transaction is open. Released at commit or rollback.
    public static Task AcquireAsync(DatabaseFacade db, IEnumerable<Guid> spaceIds, CancellationToken ct = default);
}
```

- M2 `BookingService.CreateAsync`: space lock, then vehicle and Driver locks, then checks, then insert.
- M1 `LayoutService.SaveAsync` and `LevelService` (level delete): inside their transaction, lock the
  spaces being deleted or set out of service, re-check `IFutureBookings`, then write.

## Tests

- Integration tests for M1's FR-017 / FR-022a paths run with M2's real `FutureBookings` (bookings made
  through M2's API), plus the existing fake for M1-only tests.
