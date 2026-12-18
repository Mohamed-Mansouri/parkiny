# Service contracts: what M3 asks of M2 and M1 (008)

Both new interfaces live in M2's `Contracts` folder (`Parkiny.Api/Modules/Bookings/Contracts`), are implemented by M2
classes on `BookingsDbContext` and registered by `BookingsModule` (`TryAddScoped`). They are the clarify Q1 decision;
Baha Eddine Trabelsi reviews them (the interfaces, `BookingStatistics`, `DemoBookingSeeder`, their registration and
tests) before 008 is merged; nothing else in M2 changes.

## IBookingStatistics (read-only)

```csharp
public interface IBookingStatistics
{
    // Aggregates of one parking over [fromUtc, toUtc]; all zero (Bookings = 0) for an unpublished parking.
    Task<BookingStatisticsResult> GetAsync(Guid parkingId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
}

public sealed record BookingStatisticsResult(
    int Bookings,                                        // bookings starting in the window, any state
    int Cancelled,                                       // of them, Cancelled
    int Expired,                                         // of them, Expired
    IReadOnlyDictionary<SpaceType, double> OccupancyByType,   // 0.0–1.0, one entry per type with spaces in service
    IReadOnlyList<double> OccupancyByHour,               // 24 values, Tunisia hour of day, 0.0–1.0
    IReadOnlyList<double> OccupancyByWeekday);           // 7 values, Monday first, 0.0–1.0
```

Definition (spec FR-002a, decisions D3 and D4): occupancy = space-hours of Confirmed and CheckedIn bookings, **clipped to
the window** `[fromUtc, toUtc]`, ÷ available space-hours (**spaces in service** × open hours of the parking in the
window). `Bookings`, `Cancelled` and `Expired` count bookings whose **start** is inside the window, whatever their state;
a type with no space in service has no entry in `OccupancyByType`. Returns aggregates only:
no booking id, user id, plate or parking name. Reads opening hours and spaces through M1's `IParkingDirectory`
(`GetPublishedAsync`, `GetSpacesAsync`). No write of any kind.

## IDemoBookingSeeder (Development only)

```csharp
public interface IDemoBookingSeeder
{
    // Replaces the parking's demo bookings by about 30 days of labelled ones; throws InvalidOperationException
    // unless the host environment is Development, or when the parking is not published or has no space.
    Task<DemoSeedResult> SeedAsync(Guid parkingId, CancellationToken ct = default);
}

public sealed record DemoSeedResult(int Removed, int Created);
```

Rows: ordinary `Booking`s of the parking's real spaces (copies of level name and space code as usual), plate
`DEMO-0001`…, the fixed demo driver id `DemoBookings.DriverId` (no user row), states Confirmed or CheckedIn (past),
~8 % Cancelled (`CancelledBy` Driver) and ~4 % Expired, with a deterministic pattern from the parking id (seeded
generator): each slot of the day books an exact share of the spaces in service (weekday mornings 07–10 and Friday
evenings 18–21: 90 %; 11–13, 14–16 and other evenings: 30–40 %; nights: none), and the Cancelled and Expired rows are
extra rows on the same slot, so they never lower the occupancy of a peak. Only past slots of the last 30 days. Existing
demo rows of that parking are deleted first (recognised by plate prefix and driver id), so a second run does not
duplicate. Real bookings are never touched. Registered always, but refuses outside Development
(`IHostEnvironment.IsDevelopment()`); the command (`Pricing/Demo/PricingDemoCommand`) is the only caller.

## Used from M1 and M3 (unchanged)

- `IParkingDirectory.GetSpacesAsync` gives the spaces with their type and `OutOfService` flag, so **M1 already gives
  the per-type space count**; no M1 change.
- `RateService.GetAsync` (current rates, ownership) and `RateService.SaveAsync` (the write used by « Appliquer »).
- `IAssistant` (007): see [pricing-ai.md](pricing-ai.md).
