# Quickstart: 006 Reviews & Complaints

Review: Baha Eddine Trabelsi reviews the two small M2 changes (rating fields and calls, entry buttons) listed in
[contracts/services.md](contracts/services.md).

Prerequisites: SQL Server Express and the API as in [005 quickstart](../005-payment-pricing/quickstart.md). No AI, no
configuration key. Start the API in Development: it applies the `feedback` migration with the others.

## Run

1. Three users: a Driver (with a vehicle), an Owner with a published parking and rates, an Administrator.
2. Make a booking that is over and was checked in: book a slot, pay, check in with the Owner's scanner during the slot,
   wait for the end (or use the integration tests' clock). It then shows « Terminée » in « Mes réservations ».
   **Shortcut (Development only)**: give the Driver already-over sample bookings (plates `AVIS-1` … `AVIS-5`):

   ```powershell
   dotnet run --project src/Parkiny.Api -- seed-feedback-demo <parkingId> <driverUserId>
   dotnet run --project src/Parkiny.Api -- seed-feedback-demo <parkingId> <driverUserId> --remove
   ```

   `<parkingId>` is a published parking, `<driverUserId>` the Driver's user id (both GUIDs). It creates 3 « Terminée »
   (checked in), 1 « Non présenté » and 1 « Annulée » on the parking's first space in service, on the 5 days before today,
   and prints their booking ids. Run twice it adds nothing; `--remove` deletes the sample bookings and the reviews, replies,
   moderations and complaints attached to them. It never creates a review or a complaint: do that in the screen. It refuses
   outside Development (exit code 2), on an unknown parking or user, and on a parking that is not published. It goes through
   M2's `IDemoBookingSeeder` (three small members added for it), so the bookings follow the real rules.

## Scenarios

1. **Review**: Driver, « Mes réservations » → « Laisser un avis » on the ended booking → 4 stars + comment → « Mes avis »
   lists it; the card shows « Modifier mon avis ». Try another state (upcoming, cancelled, no-show): no button, and the API
   answers `409 not_reviewable`. A second review of the same booking: `409 already_reviewed`.
2. **Edit / delete**: edit the stars and comment (« modifié »), then delete with the dialog; the booking can be reviewed again.
3. **Ratings**: « Trouver une place » shows the parking's stars and count; the parking page shows them and the « Avis » section
   (newest first, filter « 4 étoiles »). A parking without review shows « Pas encore d'avis ».
4. **Reply**: Owner, menu « Avis & réclamations » → the parking → « Avis » tab → reply; the reply shows under the review for
   everyone, « modifié » after an edit. The Owner has no way to edit or delete the review.
5. **Complaint**: Driver, any booking → « Signaler un problème » → category + description → « Mes réclamations » shows it
   « Ouverte »; the booking card shows « Voir ma réclamation ». Choose « Paiement »: the page shows the payment line.
6. **Conversation**: the Owner (tab « Réclamations »), the Driver and the Administrator write in turn; oldest first, each with
   its role and name. The Administrator sets « En cours », then « Résolue » or « Rejetée »; then nobody can write
   (`complaint_closed`) and no status can move (`invalid_transition`). Another Driver or another Owner gets `404`.
7. **Moderation**: Administrator, « Modération » → hide a review with a reason (ConfirmDialog): it leaves the public list and the
   average; the author sees « Masqué par l'administrateur » with the reason and cannot edit it but can delete it; the Owner
   cannot reply. « Rétablir » puts it back with its reply; the history lists both actions.
8. **Language and size**: switch FR/EN; check every page at 1536 × 730 and at 360 px (cards stack, no horizontal scroll).

## Tests

`dotnet test tests/Parkiny.Tests -c Debug` (default filter; no real service is called).
Look at: `Unit/Feedback/*`, `Integration/Feedback/*` (eligibility for every booking state, one review per booking including a
simultaneous pair, ownership, rating without hidden reviews, complaint transitions, hide/restore/history),
`Integration/Bookings/SearchRatingTests`, `Components/Feedback/*`, the authorization matrix (23 calls) and the key-parity tests.
The M1, M2, M3 (005, 008), 003 and 007 tests must still pass.
