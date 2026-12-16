# Quickstart: M2 Réservations

How to run and check 004. Setup is the same as 001/002 (SQL Server Express, Google sign-in, `dotnet run`
in `src/Parkiny.Api`); the new `bookings` migration applies at startup like the others.

## Data for the checks

- Owner O1 with two published parkings near Les Berges du Lac (Tunis): P1 open 24/7 with 10 spaces
  (2 PMR, 1 electric, 1 out of service), P2 open Friday 18:00–02:00 only. A draft P3 and an archived P4.
- Owner O2 with one published parking P5.
- Drivers D1 (vehicles V1, V2) and D2 (vehicle V3); D3 with no vehicle.

## Scenarios

| # | Story | Steps | Expected |
|---|---|---|---|
| 1 | US1 | D1 searches tomorrow 10:00–12:00 at Les Berges du Lac, radius 5 km | P1 and P5 listed and pinned, nearest first, free counts, distance, hours, « Prix : fixé par M3 »; P2 (closed), P3, P4 absent |
| 2 | US1 | Same search with radius 2 km, then 10 km | The set changes with the radius; the circle on the map too |
| 3 | US1 | D1 searches Friday 23:00 → 01:30, then Friday 01:00 → 03:00 | P2 listed for the first, not the second |
| 4 | US1 | Start in the past; 31 days ahead; 25 hours long | Each refused with its message |
| 5 | US2 | D1 opens P1, picks a free space, V1, confirms | Booking shown with QR and code `ABCDE-FGHJK`; D2 then sees that space taken and one free fewer |
| 6 | US2 | D1 uses « Choisir pour moi » (no PMR toggle) with only PMR spaces left free | « Aucune place ne convient » with the hint to choose a PMR space |
| 7 | US2 | D1 picks a PMR space | Confirm disabled until « J'ai une carte de stationnement PMR » is ticked |
| 8 | US2 | D1 books V1 again for an overlapping slot elsewhere; then a 4th booking | « Ce véhicule a déjà une réservation… »; « Vous avez déjà 3 réservations… » |
| 9 | US2 | D3 opens a parking | Told to add a vehicle, with a link |
| 10 | US3 | D1 opens « Mes réservations », cancels an upcoming booking | `ConfirmDialog` « Annuler la réservation de la place **A12** ? »; booking in past as « Annulée »; space free again |
| 11 | US4 | O1 opens « Scanner », scans D1's QR (phone screen) 10 min before start | Booking shown; « Marquer l'arrivée » → « Arrivé » for O1 and D1 |
| 12 | US4 | O2 scans the same code; O1 types it with dashes and lower case | O2: not found; O1: same result as the scan |
| 13 | US4 | Camera refused | Typed code still works |
| 14 | US5 | O1 opens « Réservations » for today, filters P1, cancels an upcoming booking with a reason | `ConfirmDialog` with required reason; D1 sees « Annulée par le propriétaire » and the reason |
| 15 | US6 | O1 tries to delete a booked space, its zone, its level, regenerate its zone, unpublish P1 | Each refused; allowed after the booking is cancelled |
| 16 | US6 | O1 sets a booked space « Hors service » in the builder | Banner « 2 réservations à venir : annulez-les d'abord depuis la vue du jour » with the list |
| 17 | All | Every page at 1536 × 730, 1024 and 360 px, in FR and EN | No horizontal scroll at 360 px; all text translated |

## Automated

- `dotnet test Parkiny.sln` (Debug and Release). The parallel-booking test (SC-003) is in
  `Integration/Bookings/ConcurrentBookingTests`.
