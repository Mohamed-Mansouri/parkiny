# Research: M3 Paiement & Tarification

**Feature**: `005-payment-pricing` | **Date**: 2026-12-17 (P-0122)

Each topic ends with its decision. D1–D10 were decided in P-0123: the recommended option A each time
(plan.md, "Decisions confirmed").

## R1. Where the price and the payment deadline live (D1)

- **Price** is M3 data (constitution I: "M3 Payment & Pricing"): `payments.BookingCharges` keeps, per booking,
  the amount, the hourly rate and the number of quarter-hours used, fixed when the booking is created (FR-010).
  M2 asks for it through `IBookingPayments` when it lists bookings (one batched call per list).
- **Payment deadline** is part of the booking's state (M2 decides when a booking stops holding its space):
  M2's booking gets `PaymentDueUtc` (null for bookings made before 005 or seeded as paid). The length of the
  hold (15 minutes) is M3's rule: M2 gets it from `IBookingPricing` when it creates the booking.
- Options: **A** (above); B: both on M2's booking (simpler joins, but M2 then stores money it doesn't own);
  C: both in M3 (M2's availability would need M3 to know which holds are over, a call per search).
- **Decided: A** (P-0123).

## R2. Money and the price rule (D2)

- Amounts are **integer millimes** (`int`; 1 TND = 1 000 millimes) in the database, services and DTOs; the
  client formats them (`3500` → « 3,500 TND » in French, "3.500 TND" in English). This matches ClicToPay,
  which takes amounts in millimes, and avoids rounding drift.
- Rates: 100 to 100 000 millimes per hour (0,100–100,000 TND, spec Assumptions); the « Tarifs » form takes
  TND with up to 3 decimals and the server converts and validates (`RateRules`).
- Price: `quarters = (end − start) / 15 min` (slots are already in 15-minute steps, 004; overnight slots use
  their UTC start and end, so the whole duration counts); `price = (rate × quarters + 2) / 4` in integer
  arithmetic = rate × quarters / 4 rounded half up. Example: 2 000/h × 7 quarters = 3 500; 1 001/h × 1 quarter
  = 250,25 → 250; 1 002/h × 1 → 250,5 → 251. Max 100 000 × 96 / 4 = 2 400 000 fits an `int`.
- Options: **A** integer millimes; B `decimal(10,3)` (fine too, but every comparison and the gateway call
  need conversions).
- **Decided: A** (P-0123).

## R3. Expiring the 15-minute hold (D3)

- The booking is created `Pending` with `PaymentDueUtc = now + 15 min`. A pending booking holds its space like
  any active booking (004's overlap and limit checks, FR-012, FR-017, FR-018).
- `PaymentsSweep.RunOnceAsync()` calls M2's `IBookingStates.ExpireDueAsync(now)`: one conditional update
  `Status = Expired where Status = Pending and PaymentDueUtc <= now`. The worker runs it every 30 s, so a hold
  is freed at most 30 s after its deadline (SC-003 asks within 1 minute).
- Paying is refused after the deadline even if the sweep hasn't run yet: starting a payment and marking a
  booking paid both check `PaymentDueUtc > now` in their conditional update (FR-013, FR-021).
- Options: **A** (above); B: A plus expiring overdue holds inside the booking and availability queries (exact
  to the second, but touches every M2 query); C: never store `Expired`, treat overdue `Pending` as free in
  queries (no background step for expiry, but M2's filtered indexes and the M1 check would need "now").
- **Decided: A** (P-0123).

## R4. ClicToPay (D8)

ClicToPay (SMT, Tunisia) exposes the usual REST merchant API (form-encoded `POST`, JSON answers) under
`https://test.clictopay.com/payment/rest/` (test) and the production host given with the merchant account.
Calls used:

| Call | Sent | Answer used |
|---|---|---|
| `register.do` | `userName`, `password`, `orderNumber` (our payment id, 32 hex chars), `amount` (millimes), `currency=788` (TND), `returnUrl`, `failUrl`, `language` (`fr`/`en`) | `orderId`, `formUrl`; or `errorCode` ≠ 0 and `errorMessage` |
| `getOrderStatusExtended.do` | `userName`, `password`, `orderId` | `orderStatus` (2 = paid; 3, 6 = declined/cancelled; 0 = not paid yet; 4 = refunded), `errorCode`, `amount` |
| `refund.do` | `userName`, `password`, `orderId`, `amount` (millimes) | `errorCode` (0 = done) |

- A payment is "paid" only when `orderStatus = 2` **and** the amount equals the booking's price.
- The gateway is a typed `HttpClient` (`IHttpClientFactory`), timeout 20 s; credentials from user-secrets
  `Payments:ClicToPay:UserName` / `Password`; `BaseUrl` defaults to the test URL. Errors map to codes
  (`gateway_unavailable`, `gateway_refused`) and are logged without the credentials.
- The exact field names and status values are taken from SMT's merchant documentation and must be checked
  against it when the merchant account exists (quickstart.md "Going live"). Tests use recorded examples.
- Options: **A** the three calls above; B also `reverse.do` (cancel before settlement, same day) — not needed
  while every cancellation is a refund.
- **Decided: A** (P-0123).

## R5. Return from the gateway and unreturned payments (D7)

- Starting a payment: `POST /api/payments/bookings/{id}/start` creates a `Payment` (`Started`), calls
  `Register`, stores the gateway's order id and returns the `formUrl`; the client navigates there.
- `returnUrl` and `failUrl` both point to `GET /api/payments/return?paymentId=…` (the session cookie is
  `SameSite=Lax`, so it comes along on this top-level navigation). The server calls `GetStatus`, never trusts
  the query string, settles the payment (FR-014), asks M2 to mark the booking paid (conditional on `Pending`
  and before the deadline), and redirects to the receipt or back to the payment page with a code.
- Settling is idempotent: a second return, or the sweep, finds the payment already settled.
- A Driver who pays and closes the tab never returns: the sweep asks the gateway for every `Started` payment
  older than 5 minutes and settles it the same way (then late-payment rule if the hold is over).
- `NotPaid` (P-0126): when the Driver comes back and the gateway says not paid, the payment is `Declined` at
  once (US3 scenario 3). In the sweep, a `NotPaid` payment stays `Started` and is asked again at the next run,
  because the Driver may still be on the gateway's page; it becomes `Declined` only once the hold has expired
  plus the gateway page lifetime, i.e. `StartedAt + HoldMinutes + 10 min`. A `Paid` answer found after the
  hold follows the late-payment rule (full refund, booking stays `Expired`).
- Options: **A** (sweep settles unreturned payments); B only the Driver's return settles (a paid order could
  stay unknown and unrefunded).
- **Decided: A** (P-0123).

## R6. The simulator (D9)

- `ClicToPaySimulator : IPaymentGateway` keeps orders in `payments.Payments` itself (its "order id" is
  `SIM-<payment id>`), so it survives restarts and works with the sweep.
- `Register` returns `formUrl = /paiement/simulateur/{orderId}`: a Blazor page that shows the amount and, since P-0137, a card step
  and a code step (R17; at first « Payer » and a switch « Simuler un refus »). The buttons call simulator-only endpoints (mapped only when
  `Payments:Provider = Simulator`) that set the simulated order's state, then the page navigates to the
  `returnUrl`, exactly like ClicToPay. Since P-0137 the page has two steps and card fields (R17); before, two buttons and no fields.
- `GetStatus` reads the simulated state; `Refund` marks it refunded at once. A test setting can make the next
  refund fail, to test retries.
- Options: **A** Blazor page; B a server-rendered HTML page (closer to an external site, but needs its own
  styling and FR/EN outside the resource files).
- **Decided: A** (P-0123).

## R7. Booking states in M2 (D4)

- `BookingState` gains `Pending` and `Expired` (both ≤ 10 characters, the column stays `nvarchar(10)`).
- "Active" (holds a space, counts in the limit and for M1) = `Confirmed`, `CheckedIn`, `Pending`; not
  `Cancelled`, not `Expired`. `BookingQueries.Active()` and the filtered indexes (`[Status] <> 'Cancelled' AND [Status] <>
  'Expired'`; SQL Server's filtered indexes don't accept `NOT IN`) change in one M2 migration, which also adds `PaymentDueUtc` (nullable).
- `BookingStatus` (derived) gains `AwaitingPayment` (group « À venir ») and `Expired` (group « Passées »).
- Check-in: `CheckInState` gains `Unpaid` and `Expired` (problem codes `booking_unpaid`, `booking_expired`);
  the conditional update already requires `Confirmed`, so a pending booking can never be checked in (FR-016).
- Cancel (Driver and Owner): allowed for `Pending` (nothing to refund) and `Confirmed` before the start.
- Options: **A** new states; B expired stored as `Cancelled` with a "system" canceller (no index change, but
  « Expirée » and « Annulée » would be mixed in every query and count).
- **Decided: A** (P-0123).

## R8. Ports between M1, M2 and M3 (D5, D6)

Same pattern as 004's `IFutureBookings`: the module that needs something owns the port and a harmless default;
the module that knows replaces it with `services.Replace` ([contracts/services.md](contracts/services.md)).

- M2 owns `IBookingPricing` (quotes for search and the parking page, the hold length, `ChargeAsync` when a
  booking is created) and `IBookingPayments` (price and payment facts for lists, `OnCancelledAsync` for
  refunds). Defaults keep 004's behaviour (placeholder price, no hold); M3 replaces both.
- M2 implements `IBookingStates` for M3: `GetForPaymentAsync`, `MarkPaidAsync`, `ExpireDueAsync`, and the
  booking facts the receipt needs.
- M1 gains `IParkingDirectory.GetSpaceTypesAsync(parkingId)` (types present, drafts included, null if the
  parking doesn't exist) so « Tarifs » shows only the types the parking has (spec US1 #1), and a « Tarifs »
  button on its parking details page. Options: **A** (this addition, for Med as M1 owner); B always show the
  three types (no M1 change; spec US1 #1 would change).
- **Decided: A for D5 and D6** (P-0123).

## R9. Background work and the fake clock

- `PaymentsWorker : BackgroundService` with a `PeriodicTimer` (30 s) creates a scope and calls
  `PaymentsSweep.RunOnceAsync(ct)`, which does, in order: settle `Started` payments older than 5 minutes (R5);
  then expire due holds, so a payment made in time but never returned confirms its booking before the hold is
  expired in the same run (P-0126); then retry refunds whose next try is due (back-off 1, 5, 15, 60 minutes, then every hour). Each step
  catches and logs its own errors so one failure doesn't stop the others.
- `Payments:WorkerEnabled` (default true) is false in the test host; tests call `RunOnceAsync` with `TestClock`.
- Refund retries: a refund is requested in the database first (`RefundState = Requested`), then tried; only a
  gateway success sets `Refunded`. One refund per payment (FR-033): the request is a conditional update on
  `RefundState = None`.
- Failed-refunds list (FR-033a): requested refunds whose first try is more than 24 hours old and not done.

## R10. Existing M1 and M2 tests (D10)

- Bookings created through `POST /api/bookings` are now `Pending`. A shared test helper `BookAndPayAsync`
  books and pays through the simulator endpoints; tests about 004 behaviour that need an « À venir » booking
  use it. Tests that seed rows directly with `Confirmed` keep working (no charge → no refund, price shown as
  unknown).
- Options: **A** (helper, tests updated where the flow changed, as SC-010 allows); B a test-only switch keeping
  004's confirm-without-payment (fewer edits, but the tests would no longer cover the real flow).
- **Decided: A** (P-0123).

## R11. Implementation decisions of US3 (P-0131, to review)

- **Amount mismatch**: if the gateway says « paid » for another amount than the payment's, nothing is confirmed;
  the payment stays `Started` (logged as an error) and is asked again by the sweep.
- **Claim first**: a confirmed payment is claimed with one conditional update (`Started` → `Succeeded`), then the
  booking is confirmed through `IBookingStates.MarkPaidAsync`; if that fails (hold ended, cancelled) the payment
  is switched to `RefundState = Requested` at once. For a short moment it is `Succeeded` + `None`. A late,
  cancelled or already-paid booking is detected before the claim whenever possible, so the payment is then
  written `Succeeded` + `Requested` in one update.
- **Pay page and start**: a pending booking past its deadline, and an `Expired` one, both answer `409 hold_expired`
  (the page shows the expiry message); `payment_not_pending` is for paid, checked-in and cancelled bookings.
- **Return redirects**: late → `/mes-reservations?info=late_refunded`; cancelled meanwhile →
  `?info=refunded`; duplicate success → `/mes-reservations`; gateway can't tell yet → pay page with
  `erreur=gateway_unavailable`.
- **Cancel**: a `Pending` booking can be cancelled by the Driver or the Owner whatever its start time (no refund,
  nothing was paid); the Confirmed rule (start in the future) is unchanged.
- **Failed registration** (gateway down or refusing): the `Payments` row is deleted, the booking stays pending.
- **Rate limit** `payments-start` applies to `POST /bookings/{id}/start` only.

## R12. Implementation decisions of US4 (P-0132, to review)

- **Receipt access**: `GET /{paymentId}/receipt` answers `404` for another Driver's payment and for any payment that is
  not `Succeeded` (started, declined). A succeeded payment keeps its receipt after a refund, with the refund line
  (`inProgress` or amount and date, FR-034).
- **Receipt fields**: `slot` is `"<start local> → <end local>"` (`yyyy-MM-ddTHH:mm`), formatted by the client; `paidAt` is
  `SettledAt`. The parking name and address come from M2's `GetForReceiptAsync`, so archived parkings still print.
- **« Mes paiements »**: the parking name comes from M1's directory per distinct parking; refunded display is `InProgress`
  for `Requested` and `Refunded` for `Refunded`.
- **Booking payment state** (`BookingPayments.GetAsync`): from the booking's successful payment (the one that is not a
  late/cancelled/duplicate refund first); `Paid`, `RefundInProgress`, `Refunded`; a refused or unsettled attempt shows `None`.
- **Print**: `@media print` hides `.topbar`, `.sidebar`, `.backdrop`, `.no-print`; the receipt avoids page breaks on A4.
- **Menu**: « Mes paiements » (`/mes-paiements`) added to the Driver group after « Mes réservations ».

## R13. Implementation decisions of US5 (P-0133, to review)

- **Where the rule lives**: `RefundRules` and `RefundOutcome` are in `Parkiny.Shared/Payments` (not `Api/.../Checkout`), so M2,
  the client and the unit tests share one rule. `Decide(by, startUtc, nowUtc)`: Owner → `Full`; Driver → `Full` only when
  strictly more than 2 hours remain (exactly 2 h → `None`). A no-show never reaches it (there is no cancel).
- **Port change**: `IBookingPayments.OnCancelledAsync` now returns the `RefundOutcome`, and `PreviewCancelAsync` is new
  (contracts/services.md); `NoPayments` answers `None`. M2's Driver and Owner cancel answers carry `refund`.
- **Preview**: `GET /api/bookings/{id}/cancel-preview` is `Full` only when the booking has a live successful payment; a
  pending (unpaid) booking previews `None`. `404` for another Driver's or an unknown booking, `409 not_cancellable` when it
  can't be cancelled. The decision at confirmation uses the time of the cancel call, so a preview at 2 h 01 can turn into
  `None` if the Driver waits.
- **Pending bookings** can still be cancelled by the Driver and the Owner (no payment, so nothing to refund).
- **Failed refunds**: a payment is listed when its refund is still `Requested` and was asked for at least 24 hours ago,
  oldest first (`FailedRefundsService`); the sweep keeps retrying it. Page `/admin/remboursements`, menu « Remboursements en
  échec » for the Administrator, policy Administrator.
- **Client**: the Driver's cancel dialog appends « Vous serez remboursé intégralement. » or « Aucun remboursement… » from the
  preview (only when the booking has a payment); `BookingCard` shows « Remboursement en cours » / « Remboursé ».

## R14. Implementation decisions of US6 (P-0134, to review)

- **Parkings of the Owner**: not `GetOwnedAsync` (it hides archived parkings, so their history would vanish from « Revenus »).
  The service reads the payments of the period, then asks M1's `FindAsync` for each distinct parking and keeps those whose
  `OwnerId` is the caller (archived included). With `parkingId`, `FindAsync` must return the caller's parking, else `404`.
- **What counts**: paid = `Succeeded` payments by `SettledAt` (a payment whose refund is still `Requested` is paid and not yet
  refunded); refunded = payments with `RefundState = Refunded` by `RefundedAt`. Declined and `Started` payments never count.
  A later refund therefore never changes an earlier day (Q4); a day or month can have a negative net.
- **Buckets**: `EarningsDays` (pure): Tunisia day `yyyy-MM-dd` / month `yyyy-MM`; the UTC range of a month or a year comes from
  `TunisTime.DayToUtc`. `year` is 2000–2100, `month` 1–12 (`400 validation` otherwise); `year` defaults to the current Tunisia year.
- **Rows**: only periods with activity, by parking name then period; no zero rows (the client doesn't fill gaps).
- **Client** (`/revenus`, Owner menu « Revenus » after « Réservations »): native selects for year, month (« Toute l'année » = per
  month) and parking; the parking choices are those with activity in the unfiltered view; a table per parking with a total row.

## R15. Decisions of the Polish phase (P-0135, to review)

- **T054**: `UiTextTests` already checks that FR and EN have the same keys, every literal key exists and every
  `PaymentProblemTypes` code has a `Problem_<code>`. Keys the pages build at run time (`Payments_State_*`, `Payments_Refund_*`,
  `BookingStatus_*`, `CheckInState_*`, `Payments_Info_*`, `Payments_RateError_*`) were not covered, so `PaymentsUiTextTests`
  checks each enum value. Every M3 endpoint is in `AuthorizationMatrixTests` (the Driver booking endpoints stay in
  `BookingsAuthorizationTests` and `SecurityPassTests`).
- **T055**: the CSS review found « Revenus » unstyled; styles were added (wrapping filters, a table that scrolls inside its
  panel, stacked filters below 480 px). The browser checks (1536 × 730, 360 px, SC-001, SC-008) are Med's, listed in validation.md.
- **T056**: run in Debug only, as asked (no Release run, no merge): default run and `Category=Slow`, both green.
- **T052/T053**: README section « Paiement & Tarification (M3, 005) » with the simulator default, the ClicToPay setup (user-secrets,
  IP whitelisting, check of field names against SMT's documentation) and the refund rules; design.md section 7; 004's
  contracts/api.md points to the M2 changes listed in 005's contracts/api.md.

## R16. Bug P-0136: the gateway return and the CSRF header (parent P-0131)

- **Cause**: `CsrfHeaderMiddleware` demands `X-CSRF: 1` on every `/api/*` call, GET included. The simulator's « Payer »
  (and ClicToPay later) end with `Nav.NavigateTo(returnUrl, forceLoad: true)`: a browser navigation to
  `/api/payments/return?paymentId=…` cannot add a header, so it got `403 Missing anti-forgery header` before the endpoint ran.
- **Fix**: exactly `GET` and `HEAD` on `/api/payments/return` skip the check (`CsrfHeaderMiddleware.GatewayReturnPath`). The
  endpoint still needs a signed-in Driver and settles only by asking the gateway, so a cross-site link can't pay or refuse
  anything. Every other call, including `POST` on the same path and other paths that merely start with it, still needs the header.
- **Same path**: « Simuler un refus », the late-payment, cancelled-meanwhile and duplicate redirects are all answers of this one
  endpoint, so the same fix covers them (tested: paid, refused, second return, unknown payment, anonymous).
- **Not changed**: the paid redirect goes to the receipt (`/paiements/{id}/recu`), as decided in US3 and contracts/api.md.

## R17. The simulator looks like ClicToPay (P-0137, parent P-0131)

- **Page** (`Simulator.razor`, `/paiement/simulateur/{orderId}`): step 1 « Paiement par carte » (merchant « Parkiny », the
  booking's parking, the amount, a test-page notice, then card number, expiry MM/AA, name and « Payer »); step 2 « Code de
  confirmation » (4 digits, « Valider », and an « Annuler » link). MudBlazor fields, FR and EN keys `Payments_Sim*`.
- **Formats** (`Parkiny.Shared/Payments/SimulatorCard`, tested): number = 16 digits, spaces allowed, any number accepted;
  expiry `MM/YY` with a month 01–12 (not compared with today: test page); name not blank, at most 50 characters; code = 4 digits.
  Only `0000` pays. A badly formed field shows its error and nothing happens; a code that isn't 4 digits is an error too.
- **Never sent**: the three card fields are emptied as soon as step 2 opens, the code as soon as it is read, and the only
  request that carries a choice is `POST /simulator/{orderId}` with `{ "decline": bool }` (unchanged API, so
  `ClicToPayGateway`, the gateway contract and the test helper are unchanged). A bUnit test records every request the page
  makes and searches them and the address for the typed values.
- **The helper** (D10, `PayAsync(bookingId, decline)`) stands for « any fake number and the code 0000 » (or another code with
  `decline: true`) and still posts the one boolean.
- **The valid code is shown on the page** (« seul le code 0000 est accepté ») since it is a test page; the tests use obviously
  fake numbers (`1234 5678 9012 3456`).
- **SC-001** now counts 5 actions instead of 3 (the two simulator steps), still under 1 minute.
- **Landing**: unchanged (a paid return goes to the receipt, `/paiements/{id}/recu`, as decided in US3).

## R18. The simulator page is restyled like ClicToPay's hosted page (P-0138, parent P-0137)

- **Layout**: `GatewayLayout` (own layout, no app header or menu): a light grey page, a 400 px white panel, then « Paiement
  sécurisé » and three plain text marks (CARTE / DÉBIT / CRÉDIT) under it. Parkiny's own logo and name only; no ClicToPay,
  Monétique Tunisie, Visa or Mastercard logo or name. Dark blue buttons (`#1a2f6e`), square-ish inputs, thin grey borders.
- **Fields**: card number (card icon), « Mois » / « Année » native drop-downs (year = this year to +10), « Code de sûreté »
  (3 digits, password field), holder name, optional e-mail (checkbox ticked by default; only format-checked when ticked and
  not empty). Month and year are only format-checked, not compared with today (`SimulatorCard.IsExpiryParts`). The button reads
  « Paiement {amount} » with the booking's real amount.
- **Reference**: `REF` + the first 12 characters of the simulator order id, upper case (`SimulatorCard.Reference`), computed in the browser.
- **Countdown**: `SimulatorOrderDto` gains `SecondsLeft` (from the booking's `PaymentDueUtc`, 0 when it is not pending); the page
  counts down from it like `Pay.razor` and shows the expired state at zero.
- **Never sent**: unchanged. The new fields (month, year, security code, e-mail) are emptied when step 2 opens and never leave the
  browser; the only request that carries a choice is still `POST /simulator/{orderId}` `{ "decline": bool }`. `ClicToPayGateway` is unchanged.
- **Removed**: the « Commerçant : Parkiny » line of R17.
