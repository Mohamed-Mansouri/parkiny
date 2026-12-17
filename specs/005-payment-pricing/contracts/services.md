# Contract: services between M1, M2 and M3

**Feature**: `005-payment-pricing` (research.md R1, R7, R8; decisions D1, D4–D6)

Same pattern as 004's `IFutureBookings`: the module that needs a fact owns the port and a harmless default;
the module that has the fact replaces it (`services.Replace`). No module reads another's tables.

> **Review by the other module owners (decided in P-0123, reviewed at the end of the feature):**
> - **Baha Eddine Trabelsi (M2)**: the new booking states `Pending` / `Expired` and the M2 migration (D4), the
>   ports `IBookingPricing`, `IBookingPayments` and the service `IBookingStates` (D5), and the new
>   `GET /api/bookings/{id}/cancel-preview` endpoint (contracts/api.md).
> - **Med (M1)**: `IParkingDirectory.GetSpaceTypesAsync` and the « Tarifs » button on M1's parking details
>   page (D6).
>
> The ClicToPay field names and status values (contracts/gateway.md, D8) must still be checked against SMT's
> merchant documentation before going live.

## Ports owned by M2, implemented by M3 (for Baha Eddine Trabelsi, M2 owner)

```csharp
namespace Parkiny.Api.Modules.Bookings.Contracts;

// Prices for search, the parking page and booking (FR-005, FR-007–FR-010).
public interface IBookingPricing
{
    // False for M2's default NoPricing (no module prices anything: M2 keeps its placeholder and refuses nothing);
    // true for M3. Added in US2 (P-0130): without it M2 can't tell "no rates yet" from "no pricing module".
    bool Enabled { get; }

    // Rates of these parkings by space type (null type = no rate). One call per search.
    Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<SpaceType, int>>> RatesAsync(
        IReadOnlyCollection<Guid> parkingIds, CancellationToken ct = default);

    // The price of a slot at an hourly rate (pure rule, R2).
    int Price(int hourlyMillimes, DateTime startUtc, DateTime endUtc);

    // How long a new booking is held for payment; null = no payment step (default: 004 behaviour).
    TimeSpan? HoldFor { get; }

    // Fixes the booking's price (called by M2 right after the booking is saved).
    Task ChargeAsync(BookingCharge charge, CancellationToken ct = default);
}

public sealed record BookingCharge(Guid BookingId, Guid DriverId, Guid ParkingId, SpaceType SpaceType,
    int HourlyMillimes, DateTime StartUtc, DateTime EndUtc);

// Payment facts for M2's lists, and the refund hook on cancel (FR-019, FR-030–FR-034).
public interface IBookingPayments
{
    Task<IReadOnlyDictionary<Guid, BookingPaymentInfo>> GetAsync(
        IReadOnlyCollection<Guid> bookingIds, CancellationToken ct = default);

    // Called by M2 after a cancellation is committed; M3 applies the refund rule and answers what it decided
    // (`Full` when a refund was requested, else `None`), which M2 puts in the cancel answer (`refund`).
    Task<RefundOutcome> OnCancelledAsync(Guid bookingId, CancelledBy by, DateTime startUtc, CancellationToken ct = default);

    // What cancelling now would do, for the Driver's dialog (same rule, nothing is changed).
    Task<RefundOutcome> PreviewCancelAsync(Guid bookingId, CancelledBy by, DateTime startUtc, CancellationToken ct = default);
}

public sealed record BookingPaymentInfo(int AmountMillimes, string? PaymentReference,
    PaymentDisplayState Payment /* None, Paid, RefundInProgress, Refunded */);
```

- Defaults in M2: `NoPricing` (`Enabled = false` → placeholder price, no rate check, `HoldFor = null` → bookings
  created `Confirmed` as in 004) and `NoPayments` (nothing known, `OnCancelledAsync` does nothing). M3 replaces both.
- **Booking with prices** (M2's `BookingService`): before the transaction, refuse with `409 rates_not_set` when
  the chosen space's type (or, with « Choisir pour moi », every candidate) has no rate; « Choisir pour moi »
  only picks spaces of rated types. After the commit, `ChargeAsync`. If it fails, the booking stays `Pending`
  without a charge and can't be paid; it expires (logged).
- `OnCancelledAsync` must not throw into M2's endpoint: M3 records the refund request and tries it; failures
  are retried by the sweep (FR-033).
  An unexpected error is logged and answers `None`. `RefundRules` (`Decide(by, startUtc, nowUtc)`) lives in
  `Parkiny.Shared/Payments` so M2, the client and the tests share it.

## Service owned by M2, used by M3

```csharp
namespace Parkiny.Api.Modules.Bookings.Contracts;

public interface IBookingStates
{
    // The booking as payment needs it; null if unknown or not this Driver's.
    Task<PayableBooking?> GetForPaymentAsync(Guid driverId, Guid bookingId, CancellationToken ct = default);

    // Pending → Confirmed if still Pending and before PaymentDueUtc. False otherwise (late, cancelled, paid).
    Task<bool> MarkPaidAsync(Guid bookingId, CancellationToken ct = default);

    // Pending with PaymentDueUtc <= now → Expired. Returns how many.
    Task<int> ExpireDueAsync(CancellationToken ct = default);

    // What the receipt shows (any of the Driver's bookings, archived parkings included).
    Task<ReceiptBooking?> GetForReceiptAsync(Guid bookingId, CancellationToken ct = default);
}

public sealed record PayableBooking(Guid Id, Guid DriverId, Guid ParkingId, string ParkingName,
    BookingState State, DateTime? PaymentDueUtc, DateTime StartUtc, DateTime EndUtc);

public sealed record ReceiptBooking(Guid Id, Guid DriverId, string ParkingName, string ParkingAddress,
    string LevelName, string SpaceCode, string Plate, string StartLocal, string EndLocal, BookingStatus Status);
```

## Addition to M1 (for Med, M1 owner; decision D6)

```csharp
// IParkingDirectory
// The space types present in a parking (drafts included, removed spaces excluded); null if it doesn't exist.
Task<IReadOnlySet<SpaceType>?> GetSpaceTypesAsync(Guid parkingId, CancellationToken ct = default);
```

And a « Tarifs » button on M1's parking details page linking to `/mes-parkings/{id}/tarifs` (M3's page).
`IParkingDirectory.FindAsync` (existing) gives the parking's Owner for the ownership checks.

## Who calls what

| Caller | Callee | When |
|---|---|---|
| M2 search, parking page | `IBookingPricing.RatesAsync`, `Price` | each search / page load |
| M2 booking | `IBookingPricing.HoldFor`, `ChargeAsync` | create |
| M2 lists, detail, Owner day view | `IBookingPayments.GetAsync` | each list |
| M2 cancel (Driver, Owner) | `IBookingPayments.OnCancelledAsync` | after commit |
| M3 payment start / return / sweep | `IBookingStates.GetForPaymentAsync`, `MarkPaidAsync`, `ExpireDueAsync` | payment flow |
| M3 receipt | `IBookingStates.GetForReceiptAsync` | receipt page |
| M3 « Tarifs », earnings | `IParkingDirectory.FindAsync`, `GetSpaceTypesAsync`, `GetOwnedAsync` | Owner pages |
| M1 future-bookings check | M2's `FutureBookings` (unchanged code; "active" now includes `Pending`) | publish, delete, out of service |
