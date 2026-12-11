# In-process Contracts between M1 and M2

Modules talk through services, never through each other's tables (constitution I). Both interfaces
live in `src/Parkiny.Api/Modules/ParkingBuilder/Contracts/`.

## What M1 offers M2: `IParkingDirectory`

```csharp
/// <summary>Published parkings and their spaces, for M2 (search, map, booking). Drafts and archived
/// parkings are never returned (FR-015, FR-023); removed spaces and levels are never returned (B9).</summary>
public interface IParkingDirectory
{
    /// Every published parking: id, name, address, latitude, longitude, opening hours.
    Task<IReadOnlyList<PublishedParking>> GetPublishedAsync(CancellationToken ct = default);

    /// One parking's spaces (id, level id and name, code, type, out of service). Null when the
    /// parking is not published.
    Task<IReadOnlyList<PublishedSpace>?> GetSpacesAsync(Guid parkingId, CancellationToken ct = default);

    /// Any parking by id, including archived ones, so M2/M3 history can still show its name and
    /// address (Q2).
    Task<ParkingReference?> FindAsync(Guid parkingId, CancellationToken ct = default);

    /// Same for a space, including removed ones (B9).
    Task<SpaceReference?> FindSpaceAsync(Guid spaceId, CancellationToken ct = default);
}
```

- **Out-of-service spaces**: returned, flagged. M2 doesn't offer them (spec assumption).
- **Opening hours**: returned with `OpeningHours.IsOpen(at)` from `Parkiny.Shared/ParkingBuilder`
  (B10), so M2 applies the midnight rule the same way.
- **Prices**: none. M3 owns rates (FR-021), and a published parking isn't bookable until M3 has its
  rates; that check is M2's and M3's.

## What M1 needs from M2: `IFutureBookings`

```csharp
/// <summary>Future bookings, as M2 knows them (FR-017, FR-022). M1 defines the port; M2 implements it.</summary>
public interface IFutureBookings
{
    /// The ids, among the given spaces, that have at least one booking ending after now.
    Task<IReadOnlySet<Guid>> BookedSpacesAsync(IEnumerable<Guid> spaceIds, CancellationToken ct = default);

    /// True when any space of the parking has such a booking.
    Task<bool> HasAnyAsync(Guid parkingId, CancellationToken ct = default);
}
```

- Until M2 exists, M1 registers `NoFutureBookings`, which returns none and false.
- M2 replaces the registration with its own implementation and changes nothing in M1.
- Integration tests use a fake that marks chosen spaces as booked.
