# Research: 006 M4 Reviews & Complaints

Findings from the code as it stands on `main` (1b4a2ee) and the decisions taken while planning. D1–D6 were open when the plan was written (P-0170)
and were answered by Med in P-0171, all the recommended options (marked « chosen »).

## R1. What M4 can reuse without touching M2, M3 or M1

- **Booking facts**: `IBookingStates.GetForPaymentAsync(driverId, bookingId)` (M2) returns `PayableBooking` (id, driver,
  parking id and name, raw `BookingState`, start, end) and `null` unless it is the caller's booking. With the shared
  `BookingRules.StatusAt(state, start, end, now)` M4 computes the display status: `Ended` means `CheckedIn` state and the
  slot over; a booking never checked in is `NoShow`, so the spec's "checked in" is implied by `Ended`. Its name says
  "ForPayment" but it is the one existing per-booking read that carries the parking id.
- **Payment status**: `IBookingPayments.GetAsync(bookingIds)` (M2's port, implemented by `BookingPayments` in M3) returns
  `BookingPaymentInfo(AmountMillimes, PaymentReference, Payment)` with `PaymentDisplayState` `Paid | RefundInProgress |
  Refunded`; a booking without a charge is absent, which M4 shows as « Non payé ». So no M3 interface is added.
- **Parking and Owner**: `IParkingDirectory.FindAsync(parkingId)` returns `ParkingReference(Id, Name, Address, Status,
  OwnerId)`, archived parkings included; `GetOwnedAsync(ownerId)` lists the Owner's parkings.
- **Names**: `ICoreUserService.GetDisplayNamesAsync(ids)` (Core) returns `DisplayName` (one field, up to 100 characters).
- **Modules and startup**: each module has `AddX(services, config)` called in `Program.cs`, registers an
  `IModuleEndpoints`, and `Program.cs` calls `Database.Migrate()` per context (lines 30–33). `Modules/Reviews` already
  exists as an empty folder (API and client); `Navigation.Items` is the menu.
- **Patterns to copy**: 005's optional trailing DTO fields for M2's price (`ParkingResult.PriceFromMillimes`), 008's key
  parity test for run-time keys (`PricingUiTextTests`), 008's `PriceSuggestionHistory` for a small history list.

- **Suspended and non-matching roles** (analysis P-0173, A2/A3): every policy, including the fallback used by the public list,
  requires an Active user, so a suspended user is refused everywhere (`403`); a caller without the group's role is `403`
  (an Owner on a Driver route), and only another Driver's booking or review is `404`.
- **Published only** (A4): the public list asks `IParkingDirectory.FindAsync` and answers only for `Status == Published`; the
  Owner page lists `GetOwnedAsync` (active parkings), so no page links to an archived parking's complaints (A5).

## R2. Review eligibility and "ended"

`Ended` = `BookingState.CheckedIn` and `now ≥ EndUtc`. Evaluated with the server clock (`TimeProvider`, the tests' fixed
clock). The check and the insert are separate; a unique index on `BookingId` settles two simultaneous requests (one gets
`409 already_reviewed`, mapped from the `DbUpdateException`).

## R3. Ratings

- Average of visible stars, rounded to 1 decimal half up (`MidpointRounding.AwayFromZero`) on the server; the client shows
  it with the app's culture. `PerStar[5]` in the page summary lets the section show the distribution without a second call.
- `IReviewsDirectory` does one `GROUP BY ParkingId` over the index `(ParkingId, IsHidden, CreatedAt)`.
- M2 failure tolerance: `SearchService` and `AvailabilityService` wrap the call; on any exception the fields stay empty.

## R4. Reviewer name

`FeedbackRules.ReviewerName("Sami Ben Ali") = "Sami B."`: first word, then the first letter of the **last** word with a
period; a single word is returned as is; empty or whitespace gives « Utilisateur » (a resource key on the client side:
the API returns an empty name and the page shows `Reviews_Anonymous`). Unit-tested with accents, double spaces and one word.

## R5. Complaint conversation

One `ComplaintThread` component for the three roles. The endpoint group decides `AuthorRole` (never the request body).
The Administrator's and the Owner's access are checked by policy plus, for the Owner, `IParkingDirectory.FindAsync(parking).OwnerId`.
Closed complaints refuse messages (`409 complaint_closed`) and status moves (`409 invalid_transition`).

## R6. What never leaves the API

Public review DTOs: stars, comment, reviewer name, dates, reply. No user id, e-mail, plate, booking id or slot. Complaint
DTOs go only to the Driver, the Owner and the Administrator and carry names, never e-mails or plates. Tests serialize
the responses and search for the seeded e-mail, plate and ids (SC-006).

## R7. Rate limit

One fixed-window limiter `feedback-write`, 20 per minute per user, on every POST/PUT/DELETE of the module (same shape as
`bookings-create`); tests raise it with a setting like `Bookings:PermitsPerMinute`.

## R8. Client composition without crossing modules

M2's pages host M4 components (`ReviewsSection`, entry buttons) by referencing M4's client namespace, the same way
`Rates.razor` hosts 008's `PriceSuggestions`; data comes from M4's own API (`ReviewsApi`), so the client never reads
M2's data for M4.

## Decisions (D1–D6, answered in P-0171)

| # | Answer | What it fixes |
|---|---|---|
| D1 | A | M4 uses `IBookingStates.GetForPaymentAsync` and `IBookingPayments.GetAsync` unchanged: no new M2 or M3 interface |
| D2 | A | one M4 call per « Mes réservations » page (`GET /driver/booking-states`), no M2 server change |
| D3 | A | `SearchService` and `AvailabilityService` call `IReviewsDirectory`; two optional rating fields on two M2 DTOs |
| D4 | A | `ReviewModerations` has no foreign key; the history survives the deletion of its review |
| D5 | A | `IReviewTexts` returns `(Stars, Comment)`, visible and non-empty, newest first, default 50, cap 200 |
| D6 | A | one `/owner/avis` page with a parking selector and two tabs; no M1 page changes |

**Review note**: Baha Eddine Trabelsi (M2 owner) reviews the M2 changes: the two optional fields `RatingAverage` and
`ReviewCount` on `ParkingResult` and `ParkingAvailability`, the two `IReviewsDirectory` calls (`SearchService`,
`AvailabilityService`), and the client pages that show the rating, host the « Avis » section and the entry buttons. They are
the only M2 change. Mohamed Chaouachi (M3) is told that M4 reads `IBookingPayments.GetAsync`; nothing changes in M3.

Options considered:

### D1. How M4 reads booking facts and the payment status

- **A (chosen)**: reuse `IBookingStates.GetForPaymentAsync` and `IBookingPayments.GetAsync` exactly as they are.
  No new M2 or M3 interface, nothing for Baha or Mohamed to build; the only awkwardness is the name "ForPayment".
- B: add a small M2 read interface `IBookingLookup` (booking id → driver, parking, status, slot). A cleaner name, but
  one more M2 file, implementation and test to review before the deadline.
- C: store the facts M4 needs in the request from the client. Rejected: unsafe (the client could lie about the status).

### D2. How « Mes réservations » cards learn their review and complaint state

- **A (chosen)**: the page asks M4 once (`GET /driver/booking-states?ids=…`, call 6) and passes the answer to each card.
  No M2 server change; the buttons appear when the answer arrives.
- B: M2's `MyBookingsService` fills new fields on the booking DTO through a new M4 port. Fewer round trips but a new
  interface and an M2 server change.

### D3. How M2's pages get the rating

- **A (chosen)**: server-side: `SearchService` and `AvailabilityService` call `IReviewsDirectory` (one call per page)
  and fill two optional DTO fields. This is what the scope asks ("exposed to M2 through an M4 interface").
- B: the client asks M4 for each page's parking ids (`GET /reviews/ratings?ids=`) and merges. No M2 server change,
  but the rating then does not exist in M2's API and the search sort/recommendation can never use it.

### D4. The moderation history when the author deletes a review

- **A (chosen)**: the history is kept (no foreign key; entries stay with their `ReviewId`). Deleting a hidden review
  cannot erase the trace of the hide.
- B: cascade delete with the review. Simpler, but a hidden review can be deleted by its author to remove the evidence.

### D5. What `IReviewTexts` returns

- **A (chosen)**: `(Stars, Comment)` for visible, non-empty comments, newest first, at most `max` (default 50, cap 200).
  Stars are not personal and let 009 weigh the text.
- B: comment texts only (`string`). The strictest reading of "texts, nothing more"; 009 would lose the rating context.

### D6. Where the Owner reaches « Avis & réclamations »

- **A (chosen)**: one Owner page `/owner/avis` with a parking selector and two tabs (Avis, Réclamations), reached
  from a menu entry. No change to M1's parking pages.
- B: a link on each parking card in M1's « Mes parkings » to `/mes-parkings/{id}/avis`. Closer to "per parking" but edits an M1 page.
