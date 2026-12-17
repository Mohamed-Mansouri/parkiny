# API: M2 Réservations (`/api/bookings`)

Same conventions as 001 and 002: JSON, cookie session (BFF), problem details with a `type` code and never
UI text (`Problem_<code>` keys in `UiText`). Times follow research.md R4: requests carry **Tunisia local**
dates and times, start and end both explicit (`startDate`, `start`, `endDate`, `end`); an end equal to or
before the start is `validation`. Responses carry local strings (`"2026-12-20T23:00"`) and the UTC instants.

## Access

| Group | Policy | Extra check |
|---|---|---|
| Search, parking page, booking, « Mes réservations », Driver cancel, QR | `Driver` (active user with the Driver role) | A Driver sees and changes only their own bookings (`404` otherwise) |
| Scanner, check-in, day view, Owner cancel | `ParkingOwner` | The booking's parking must be the caller's (M1 `IParkingDirectory` owner, research.md R3); `404` otherwise, the same as an unknown code |

Policies only, never `IsInRole` (suspended users are refused by the policy). Every endpoint gets rows in
`AuthorizationMatrixTests` (anonymous, Driver, Owner, Administrator, suspended, wrong owner).

## Driver

| Method and path | Request | Success | Problems |
|---|---|---|---|
| `GET /api/bookings/search` | `startDate`, `start`, `endDate`, `end`, `lat`, `lng`, `radiusKm` (2, 5, 10), `pmr` (007, optional `true`/`1`/`false`/`0`) | `200 { results: [ParkingResult], more, recommended }` | `validation`, `slot_past`, `slot_too_far`, `slot_too_long` |
| `GET /api/bookings/parkings/{id}` | `startDate`, `start`, `endDate`, `end` | `200 ParkingAvailability` (levels with spaces, aisles, entrances, each space `free` / `taken` / `unavailable`) | `not_found` (draft, archived, unknown), slot codes |
| `POST /api/bookings` | `{ parkingId, spaceId?, pickForMe, pmr, vehicleId, startDate, start, endDate, end, pmrCardConfirmed }` | `201 Booking` | `validation`, `slot_past`, `slot_too_far`, `slot_too_long`, `outside_opening_hours`, `parking_unavailable`, `space_taken`, `space_unavailable`, `vehicle_busy`, `booking_limit`, `no_space_fits`, `pmr_card_required`, `too_many_requests` (429) |
| `GET /api/bookings/mine` | — | `200 { upcoming, current, past }` of `Booking` | — |
| `GET /api/bookings/{id}` | — | `200 Booking` (own) with `qrSvg`, `Cache-Control: private, no-store` | `not_found` |
| `POST /api/bookings/{id}/cancel` | — | `200 Booking` | `not_found`, `not_cancellable` (current, past, cancelled) |

`ParkingResult`: `id, name, address, lat, lng, distanceKm, freeSpaces, full, openingHours, priceNote,
freePmrSpaces` — `priceNote` is always `"set_by_m3"` (the client shows « Prix : fixé par M3 »).
007 (P-0108) added `freePmrSpaces`, the `pmr` parameter and `recommended` (`{ parkingId, reason: nearest |
most_free, pmrFree }` or null): see `specs/007-reservation-ai/contracts/api.md`. The assistant endpoints
`GET` / `POST /api/bookings/assist` are also there.

`Booking`: `id, code` (`ABCDE-FGHJK`), `parking { id, name, address }`, `levelName, spaceCode, spaceType,
plate, startLocal, endLocal, startUtc, endUtc, status` (`Upcoming`, `Current`, `CheckedIn`, `Ended`,
`NoShow`, `Cancelled`; enum names as JSON strings, `CheckedIn` wins over `Current`, R7), `cancelledBy`
(`Driver`, `Owner`), `cancelReason` (owner only), `checkedInAt, priceNote`, `qrSvg` (the QR code as inline SVG, only in `GET /api/bookings/{id}`: an `<img>`
request can't send the CSRF header, so there is no separate image URL, P-0101).

## Owner

| Method and path | Request | Success | Problems |
|---|---|---|---|
| `GET /api/bookings/owner/day` | `date`, `parkingId?` | `200 [ { parking, bookings: [OwnerBooking] } ]` | `validation` |
| `GET /api/bookings/owner/checkin/{code}` | code as scanned (`PARKINY:` prefix allowed) or typed | `200 OwnerBooking` + `checkIn`: `Open`, `TooEarly`, `Ended`, `Already`, `Cancelled`, `DriverSuspended` | `not_found`, `too_many_requests` (429) |
| `POST /api/bookings/owner/checkin/{code}` | — | `200 OwnerBooking` | `not_found`, `checkin_not_open`, `checkin_closed`, `already_checked_in`, `booking_cancelled`, `driver_suspended` (G1) |
| `POST /api/bookings/owner/{id}/cancel` | `{ reason }` (1–200 chars) | `200 OwnerBooking` | `not_found`, `validation`, `not_cancellable` |
| `POST /api/bookings/owner/{id}/checkin` | — (day view's « Marquer l'arrivée », P-0102) | `200 OwnerBooking` | same as check-in by code |
| `GET /api/bookings/owner/parkings` | — | `200 [ { id, name, address } ]`: the caller's non-archived parkings, by name (day view filter, P-0102) | — |

`OwnerBooking`: `id, levelName, spaceCode, spaceType, plate, driverName, startLocal, endLocal, status,
checkedInAt, cancelledBy, cancelReason`. No Driver email or phone.

## Problem codes (new, `BookingProblemTypes`)

`slot_past`, `slot_too_far`, `slot_too_long`, `outside_opening_hours`, `parking_unavailable`, `space_taken`,
`space_unavailable`, `vehicle_busy`, `booking_limit`, `no_space_fits`, `pmr_card_required`,
`not_cancellable`, `checkin_not_open`, `checkin_closed`, `already_checked_in`, `booking_cancelled`,
`driver_suspended`, `too_many_requests`, `spaces_booked_out_of_service` (M1 refusal below). Each gets `Problem_<code>` in `UiText.resx` and `UiText.en.resx`.

## M3 changes (feature 005, for Baha)

Feature 005 changes these M2 endpoints (prices, payment states, refunds). The full list, with the new fields and
problem codes, is in [005's contracts/api.md](../../005-payment-pricing/contracts/api.md), section « Changes to M2's API »:
search and availability prices (`priceFromMillimes`, `prices`, `rates_not_set`), `POST /api/bookings` answering
`AwaitingPayment` with `paymentDueUtc`, `payment` and `paymentReference` on bookings, the new statuses `AwaitingPayment` and
`Expired`, cancel answers carrying `refund`, `GET /api/bookings/{id}/cancel-preview`, and check-in refusing `Unpaid` and
`Expired` bookings (`booking_unpaid`, `booking_expired`).

## M1 change (FR-022a)

`PUT /api/builder/parkings/{id}/levels/{levelId}/layout` gets one more refusal: `409
spaces_booked_out_of_service` with `bookings: [ { spaceCode, startLocal, endLocal } ]`, when the save sets
« Hors service » on a space with future bookings. The builder's error banner shows « N réservations à
venir : annulez-les d'abord depuis la vue du jour » and the list. The level delete and the layout save take
the shared space locks before this check (D7). Unpublish keeps its `has_future_bookings` check without space
locks (P-0102: D7 covers spaces).
