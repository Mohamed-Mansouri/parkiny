# Quickstart: M3 Paiement & Tarification

**Feature**: `005-payment-pricing` | How to run and check it. Details: [contracts/api.md](contracts/api.md),
[contracts/gateway.md](contracts/gateway.md), [data-model.md](data-model.md).

## Run (simulator, the default)

1. SQL Server Express as for 004 (`ConnectionStrings:Parkiny`); the app migrates `payments` at startup.
2. `Payments:Provider` = `Simulator` (default in `appsettings.json`); nothing else to set.
3. `dotnet run --project src/Parkiny.Api`, sign in with Google as an Owner and as a Driver (two browsers).

## Tests

- `dotnet test Parkiny.sln -c Debug` (the worker is off in tests; the sweep is called directly with
  `TestClock`).
- Payment-specific: `--filter "FullyQualifiedName~Payments"`.

## Browser checks

1. **Tarifs**: Owner → « Mes parkings » → a parking → « Tarifs ». Only the parking's space types show. Save
   Standard 2,000 TND; 0, 200,000 and 1,2345 are refused next to the field.
2. **No rate**: a published parking with no rate shows « Tarifs non définis » in search and can't be booked; with
   only Standard set, its PMR spaces show « Tarifs non définis » (clarification Q1).
3. **Price**: search 09:00–10:45 → 3,500 TND (Standard 2,000/h); open the parking, pick a space: same price in
   the summary and the dialog; 22:00–01:30 → 7,000 TND.
4. **Pay**: confirm → payment page with the amount and the time left → the simulator's card page (any 16-digit test number, a month and a year, a 3-digit security code, a name, « Paiement … »), then the code `0000` → receipt;
   « Mes réservations » shows « À venir » with the QR code. Timed (SC-001): from « Confirmer » to the receipt in
   under 1 minute and at most 5 actions (Confirmer, Payer on the payment page, « Payer » and « Valider » on the simulator).
5. **Refused**: any other code (for example `1234`) or « Annuler » → back on the payment page with the message and « Réessayer le paiement »;
   « Mes paiements » lists the attempt « Refusé » (an attempt still open at the gateway shows « En cours »).
6. **Expiry**: confirm and wait 15 minutes (or set the server clock in a test): « Expirée » in past, the space is
   free again. Pending bookings count in the 3-booking limit meanwhile (Q5).
7. **Check-in**: scanning a pending booking's code → « Réservation non payée »; an expired one → refused.
8. **Refunds**: cancel a paid booking starting in 3 h → dialog says full refund → « Remboursé » on the booking,
   the receipt and « Mes paiements »; one starting in 1 h → no refund; Owner cancels a paid one → refunded.
9. **Receipt print** (SC-008): Ctrl+P on the receipt → one page, no menu or buttons, in French and in English.
10. **Earnings**: Owner → « Revenus »: paid, refunded and net per day and month; a refund shows on its own day (Q4).
11. **Failed refunds**: with `Payments:Simulator:FailRefunds = true`, cancel a paid booking → « Remboursement en
    cours »; after 24 h (test clock) it appears for the Administrator in « Remboursements en échec ».
12. **Responsive**: every page at 1536 × 730 and 360 px.

## Going live with ClicToPay (not testable in this project)

1. Get the merchant account (test then production) from SMT; give SMT the server's public IP for whitelisting.
2. `dotnet user-secrets set "Payments:ClicToPay:UserName" "<user>"` and `... "Password" "<password>"` in
   `src/Parkiny.Api` (never in `appsettings*.json`).
3. `Payments:Provider` = `ClicToPay`; `Payments:ClicToPay:BaseUrl` = the URL SMT gives (default: test).
4. Check the field names and status codes in contracts/gateway.md against SMT's documentation, then pay a test
   booking with SMT's test card and refund it.
