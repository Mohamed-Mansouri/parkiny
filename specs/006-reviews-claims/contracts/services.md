# Service contracts: M4 Reviews & Complaints (006)

In-process interfaces (constitution I). M4 owns two; it uses four that already exist; M2 changes in three places.

## Owned by M4 (`Parkiny.Api/Modules/Reviews/Contracts`)

### `IReviewsDirectory` (for M2: search results and parking page)

```csharp
public interface IReviewsDirectory
{
    /// One grouped query. A parking with no visible review is absent from the result.
    Task<IReadOnlyDictionary<Guid, RatingSummary>> GetRatingsAsync(
        IReadOnlyCollection<Guid> parkingIds, CancellationToken ct = default);
}

public sealed record RatingSummary(double Average, int Count);   // Average: mean of visible stars, 1 decimal, half up
```

- Hidden reviews are excluded from both numbers. No text, no user data.
- Registered by `AddReviews` (always registered; Program.cs calls it after M2 and M3). M2 catches any exception from it
  and shows no rating (spec US2.5).

### `IReviewTexts` (the extension point for feature 009; nothing else of 009 is built)

```csharp
public interface IReviewTexts
{
    /// Visible, non-empty comments of one parking, newest first, at most `max` (default 50, never more than 200).
    Task<IReadOnlyList<ReviewText>> GetAsync(Guid parkingId, int max = 50, CancellationToken ct = default);
}

public sealed record ReviewText(int Stars, string Comment);
```

No author, booking, user id or date. Hidden and empty-comment reviews are never returned (decision D5, P-0171).

## Used by M4, unchanged (decision D1, P-0171)

| Interface (owner) | Call | Used for |
|---|---|---|
| `IBookingStates` (M2) | `GetForPaymentAsync(driverId, bookingId)` | the booking's parking id, state and slot; `null` unless it is this Driver's (review eligibility, complaint filing, snapshot of the slot) |
| `IBookingPayments` (M2's port, implemented by M3) | `GetAsync(bookingIds)` | the payment line of a `Payment` complaint (`PaymentDisplayState` Paid / RefundInProgress / Refunded; absent = unpaid) and the amount; read-only, never `OnCancelledAsync` |
| `IParkingDirectory` (M1) | `FindAsync(parkingId)`, `GetOwnedAsync(ownerId)` | parking name, **Owner id** (ownership of reviews and complaints), the Owner's parking list (active parkings only); archived parkings are found too by `FindAsync`; its `Status` decides that the public list is answered only for a published parking |
| `ICoreUserService` (Core) | `GetDisplayNamesAsync(ids)` | author, Owner and Administrator names (live, one call per page) |

If `IBookingPayments` throws, the complaint's payment line is `Unavailable` and the rest works. M4 never calls
`IBookingStates.MarkPaidAsync`, `ExpireDueAsync` or any refund call.

## M2 changes (review point for Baha Eddine Trabelsi)

1. **Rating on results**: `ParkingResult` and `ParkingAvailability` (`Parkiny.Shared/Bookings/BookingDtos.cs`) get two
   optional trailing fields `double? RatingAverage = null, int ReviewCount = 0` (the same pattern as 005's price fields:
   existing callers and tests compile unchanged). `SearchService` calls `IReviewsDirectory.GetRatingsAsync` once with the
   page's parking ids; `AvailabilityService` once for its parking; both inside a try/catch that leaves the fields empty.
2. **Client**: `Search.razor` (and its result card) shows the stars and count; `ParkingBooking.razor` shows them and hosts
   M4's `ReviewsSection`; `BookingCard.razor` / `MyBookingsPage.razor` show « Laisser un avis », « Modifier mon avis »,
   « Signaler un problème », « Voir ma réclamation » from one M4 call for the page (`GET /driver/booking-states`).

3. **Demo data (P-0183, Development only)**: `IDemoBookingSeeder` (008) gets three members for M4's `seed-feedback-demo`
   command, `SeedPastForDriverAsync(parkingId, driverId)`, `ListPastForDriverAsync` and `RemovePastForDriverAsync` (plus the
   `PastDemoBooking` record and `DemoBookings.PastPlatePrefix = "AVIS-"`), implemented in `DemoBookingSeeder`. They create,
   list and delete five ordinary past bookings of a real Driver (3 checked in, 1 confirmed and never checked in, 1 cancelled)
   labelled by the plate `AVIS-1` … `AVIS-5`, idempotent, refused outside Development. Nothing of M2 runs unless the
   command is started; M4 deletes its own reviews, replies, moderations and complaints of those bookings itself.

No M2 table, migration, endpoint or rule changes. No M3 change (Mohamed Chaouachi only needs to know that
`IBookingPayments.GetAsync` is read by M4).
