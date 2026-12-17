# Contract: M3 HTTP API

**Feature**: `005-payment-pricing` | Base path `/api/payments` | JSON, problem details with codes (never UI
text), CSRF header (`X-CSRF: 1`) on every `/api` call as in the rest of the API, except `GET /return`: the gateway
sends the browser back by a plain navigation, which cannot carry a header (P-0136); the endpoint is safe without it because it
never trusts the browser and asks the gateway. Amounts are integer millimes.

## Access

| Group | Policy | Ownership |
|---|---|---|
| `/api/payments/owner/...` | `ParkingOwner` | the parking's `OwnerId` (M1 `FindAsync`) = the user, else `404` |
| `/api/payments/...` (Driver) | `Driver` | the booking's / payment's `DriverId` = the user, else `404` |
| `/api/payments/admin/...` | `Administrator` | — |
| `/api/payments/return` | `Driver` | the payment's `DriverId` = the user, else `404` |

Rate limit `payments-start`: 10 per minute per Driver on `POST .../start`.

## Endpoints

| Method and path | Body / query | Answer | Errors |
|---|---|---|---|
| `GET /owner/parkings/{parkingId}/rates` | — | `RatesDto { parkingId, parkingName, types: [{ type, hourlyMillimes? }] }` (types present in the parking) | `404` |
| `PUT /owner/parkings/{parkingId}/rates` | `{ rates: [{ type, hourlyMillimes? }] }` (null = clear) | `RatesDto` | `400 validation` (`rates[i]`: out of range, type not in parking), `404` |
| `GET /owner/earnings` | `year`, `month?`, `parkingId?` | `EarningsDto { rows: [{ parkingId, parkingName, period, paidMillimes, refundedMillimes, netMillimes }] }` (days of `month`, or months of `year`; `year` defaults to the current Tunisia year; only periods with a payment or a refund are listed, ordered by parking name then `period`) | `400 validation` (`year` outside 2000–2100, `month` outside 1–12), `404` (`parkingId` isn't their parking) |
| `POST /bookings/{bookingId}/start` | `{ language }` | `{ paymentId, redirectUrl }` | `404`; `409 payment_not_pending` (paid, checked in, cancelled); `409 hold_expired` (deadline passed, or already expired); `409 charge_missing`; `502 gateway_refused`; `503 gateway_unavailable` |
| `GET /return` | `paymentId` | `302` to `/paiements/{paymentId}/recu` (paid), `/reservations/{bookingId}/payer?erreur=payment_declined` (declined, abandoned) or `?erreur=gateway_unavailable` (the gateway can't tell yet), `/mes-reservations?info=late_refunded` (late payment), `/mes-reservations?info=refunded` (booking cancelled meanwhile) or `/mes-reservations` (duplicate success, already paid) | `404` |
| `GET /bookings/{bookingId}/pay` | — | `PayPageDto { bookingId, parking, slot, amountMillimes, dueUtc, secondsLeft, lastAttempt? }` | `404`, `409 payment_not_pending` (paid, checked in, cancelled), `409 hold_expired` (deadline passed or expired: the page says so), `409 charge_missing` |
| `GET /mine` | `page?` | `MyPaymentDto[] { id, reference, bookingId, parkingName, amountMillimes, state, refund, settledAt }` newest first, 50 per page | — |
| `GET /{paymentId}/receipt` | — | `ReceiptDto { reference, parking, address, level, space, slot, plate, amountMillimes, paidAt, state, refund? { amountMillimes, at, inProgress } }` | `404` (other Driver, not succeeded) |
| `GET /admin/failed-refunds` | — | `FailedRefundDto[] { paymentId, reference, bookingId, driverName, amountMillimes, requestedAt, tries, lastError }` | — |
| `GET /simulator/{orderId}` | — | `{ amountMillimes, parkingName, returnUrl, secondsLeft }` (simulator only) | `404` |
| `POST /simulator/{orderId}` | `{ decline }` | `204` (simulator only) | `404`, `409 payment_not_pending` |

`state` values: `Started`, `Succeeded`, `Declined`; `refund`: `None`, `InProgress`, `Refunded`. The client
shows « En cours » / "In progress" (`Started`, no receipt link), « Réussi » / « Refusé » / « Remboursé » /
« Remboursement en cours » from them (FR-026).

All endpoints are mapped in `src/Parkiny.Api/Modules/Payments/PaymentsEndpoints.cs`.

## Problem codes (`PaymentProblemTypes`)

`rates_not_set`, `payment_not_pending`, `hold_expired`, `charge_missing`, `gateway_unavailable`,
`gateway_refused`, `payment_declined`, `booking_unpaid`, `booking_expired`, plus the shared `validation`,
`not_found`, `forbidden`. Each has a `Problem_<code>` key in both resource files.

| Code | Where it is used |
|---|---|
| `gateway_refused` | `POST /bookings/{id}/start`: `502` when the gateway answers the registration with an error code (`clictopay_<n>`), as opposed to `503 gateway_unavailable` when it can't be reached |
| `payment_declined` | `GET /return`: the `erreur=` code of the redirect to the payment page when the gateway says declined or not paid |

Information codes (not problems): `late_refunded` and `refunded` in `/mes-reservations?info=…`, shown with the
keys `Payments_Info_late_refunded` and `Payments_Info_refunded` in both resource files (US3 scenario 10).
`/mes-reservations` is a second address of « Mes réservations » (`/bookings`).

## Changes to M2's API (004 contracts/api.md, for Baha)

| Endpoint | Change |
|---|---|
| `GET /api/bookings/search` | `ParkingResult` + `priceFromMillimes?` (null = « Tarifs non définis »), `priceVaries` (« à partir de ») ; `priceNote` becomes `rates_not_set` / `price` (`set_by_m3` only when no pricing module is registered). The price is the slot at the lowest rate among the rated types with free spaces (all in-service spaces for a full parking). « Recommandé » (007) skips results with `priceNote = rates_not_set` |
| `GET /api/bookings/parkings/{id}/availability` | + `prices: { type: millimes? }` for the slot, one entry per type present (null = no rate); spaces of unrated types are `Unavailable` (the client derives the reason from `prices`); `priceNote` = `price` when any type is rated, else `rates_not_set` |
| `POST /api/bookings` | `201` booking with `status = AwaitingPayment`, `priceMillimes`, `paymentDueUtc`; new `409 rates_not_set` |
| `GET /api/bookings/mine`, `/{id}` | `BookingDto` + `priceMillimes?` (the price fixed at booking time; null for a booking with no stored price, then `priceNote = set_by_m3` and no amount is shown), `paymentDueUtc?`, `payment` (`None`, `Paid`, `RefundInProgress`, `Refunded`), `paymentReference?`; no `qrSvg` while `AwaitingPayment`; new statuses `AwaitingPayment`, `Expired` |
| `POST /api/bookings/{id}/cancel`, Owner cancel | also accept `AwaitingPayment`; answer + `refund` (`None`, `Full`) so the dialog's promise is visible |
| `GET /api/bookings/{id}/cancel-preview` (new) | `{ refund: "Full" | "None" }` for the Driver's dialog (FR-030); `404` another Driver's or unknown booking, `409 not_cancellable` |
| Check-in lookup / check-in | new states `Unpaid`, `Expired` → `409 booking_unpaid`, `409 booking_expired` |
