# Validation: Réservations (M2)

Browser checks of feature 004 (tasks.md T066), on branch `004-reservations`, recorded in P-0105.
Automated checks: the default run passes (1212 passed, 1 opt-in test skipped) and the `Slow` category
passes (3 tests), both in P-0102.

**Status: validated by Med** (2026-12-16).

## Browser checks by Med

| Check | What Med ran | Result |
|---|---|---|
| QR code on the booking detail (P-0101 fix) | The detail page shows the inline QR code; the separate image request and its 403 are gone | OK, confirmed by Med ("the qr is fied") |
| US4 Scanner, camera | The Owner scans a Driver's QR code with the webcam and checks the booking in | OK |
| US4 Scanner, typed code | The Owner types the booking code and checks it in | OK |
| US5 day view | The Owner's « Réservations » page, with an Owner cancel (reason required, seen by the Driver) | OK |
| US6 « Hors service » | Setting a booked space « Hors service » in the builder is refused with the bookings listed; after the booking is cancelled, the space can be set « Hors service » (unlock) | OK |
| English | The pages above in English | OK |
| 360 px | The pages above at 360 px | OK |

## Automated coverage (passing, P-0102)

| Story | Tests |
|---|---|
| US4 check-in | `CheckInEndpointsTests`, `OwnerPagesTests` (Scanner) |
| US5 day view and Owner cancel | `OwnerDayEndpointsTests`, `OwnerPagesTests` (day view, FR and EN) |
| US6 future bookings for M1 | `FutureBookingsTests` (real check, « Hors service » list, unpublish, race), `BookedSpacesTests` |
| Access and security | `BookingsAuthorizationTests` (Driver and Owner matrices, CSRF), `SecurityPassTests` (004 section) |
| Search speed (SC-002) | `SearchPerformanceTests` (category `Slow`) |
