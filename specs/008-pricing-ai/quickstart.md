# Quickstart: 008 AI price suggestion

Review: Baha Eddine Trabelsi reviews the M2 interfaces (`IBookingStatistics`, `IDemoBookingSeeder`) before merge.

Prerequisites: SQL Server Express and the API as in [005 quickstart](../005-payment-pricing/quickstart.md); for the AI,
the Claude Code CLI signed in on this machine (`claude -p`). No API key.

## Run

1. In `src/Parkiny.Api/appsettings.Development.json` (or user-secrets): `"Assistant": { "Provider": "ClaudeCli" }`.
   Without it the screen shows the automatic suggestion and says the AI is off. `Pricing:Ai:TimeoutSeconds` (18) and
   `Pricing:Ai:MaxConcurrent` (2) are optional.
2. Start the API (Development applies the migrations, including `AddPriceSuggestions`).
3. Sign in as an Owner with a published parking and set rates on « Tarifs ».
4. Seed demo bookings (Development only, never automatic):
   `dotnet run --project src/Parkiny.Api -- seed-pricing-demo <parkingId>` (the id is in the parking's address bar).
   It builds the host, seeds and exits without serving (D5). Running it again replaces the same labelled bookings
   (plate `DEMO-nnnn`). In any other environment it refuses and changes nothing.

## Scenarios

1. **AI suggestion**: « Tarifs » → « Suggérer un prix »: « Analyse… », then one row per type with a rate, badge
   « Proposé par l'IA », reason in the page language, confidence. No rate has changed.
2. **Apply**: « Appliquer » on a row → dialog « 2.000 TND → 2.160 TND » → « Confirmer »: the rate field shows the new rate,
   the row says « Appliquée », it appears in the history. Existing bookings keep their price.
3. **Ignore / cancel**: « Ignorer » records « Ignorée »; the dialog's « Annuler » changes nothing.
4. **Limited**: a suggestion beyond ±30 % shows « Limité à ±30 % ».
5. **Fallback**: set `Assistant:Provider` to `None` (or stop the CLI): the same button shows « Suggestion automatique
   (sans IA) » and the line « L'IA n'est pas disponible ». 85 % occupancy → +10 %, 25 % → −10 %, 50 % → unchanged.
6. **Not enough data**: a parking with fewer than 10 bookings in 30 days: the notice and only the automatic rows.
7. **Rate changed**: ask for a suggestion, edit a rate by hand and save, then « Appliquer » the old row: « Le tarif a
   changé depuis la suggestion : demandez-en une nouvelle ».
8. **No rate**: a type without a rate shows « Définissez d'abord un tarif »; with no rate at all the button is disabled.
9. **Small screen**: 360 px, rows and history stack, nothing is cut.

## Tests

`dotnet test tests/Parkiny.Tests -c Debug` (the fake runner replaces `claude`; no real AI call in tests).
Checks to look at: `Unit/Payments/Suggestions/*`, `Integration/Payments/PriceSuggestionEndpointsTests`,
`Integration/Bookings/BookingStatisticsTests`, `DemoSeederTests`, `Components/Payments/PriceSuggestionsTests`, the
authorization matrix and the key-parity tests. The M1, M2, M3 (005) and 003/007 tests must still pass.
