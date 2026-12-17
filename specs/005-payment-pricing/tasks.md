---

description: "Task list for M3 Paiement & Tarification"
---

# Tasks: M3 Paiement & Tarification (rates, booking payment, receipts, refunds, earnings)

**Input**: Design documents from `/specs/005-payment-pricing/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/api.md](contracts/api.md),
[contracts/services.md](contracts/services.md), [contracts/gateway.md](contracts/gateway.md),
[quickstart.md](quickstart.md)

**Tests**: Included (constitution V, and Med's list: price calculation with 15-minute steps and overnight slots,
the 15-minute expiry with the fake clock, the refund rules, `ClicToPayGateway` against a fake HTTP handler,
pending or failed bookings refused at check-in, and M1/M2 tests still passing).

**Organization**: grouped by user story (spec.md US1–US6), Setup & Foundation first, Polish last.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on unfinished tasks)
- Paths follow plan.md; `R1`–`R10` refer to research.md, `D1`–`D10` to the decisions of P-0123
- Owner: Mohamed Chaouachi (M3). Changes in M2 (`Modules/Bookings`) and M1 (`Modules/ParkingBuilder`) are the
  ones listed in contracts/services.md, reviewed by Baha Eddine Trabelsi and Med at the end of the feature
- Each phase ends with the tests in Debug; M1 and M2 suites must stay green at every checkpoint
- Jira: Epic PARK-135 "005 M3 Paiement & Tarification". One Story per phase (PARK-136, PARK-143, PARK-137 to
  PARK-142, key on each phase header), unassigned, labels `m3-payment`, `owner-mohamed-chaouachi` and the phase
  label. Each Story holds its tasks as a checklist, ticked when done; a Story whose tasks are all done moves to
  In Review (never Done: a human does that)

---

## Phase 1: Setup & Foundation [PARK-136]

**Purpose**: M3's module and schema, M2's new states and ports (harmless defaults), M1's addition, the price
rule, the gateway contract and the simulator, the test infrastructure. Nothing changes for users yet: M2 still
confirms bookings without payment (`NoPricing.HoldFor = null`).

- [x] T001 [P] Shared types in `src/Parkiny.Shared/Payments/`: `PaymentDtos.cs` (contracts/api.md DTOs),
  `PaymentProblemTypes.cs` (codes of contracts/api.md), `RateRules.cs` (data-model.md `Rates.HourlyMillimes`:
  100–100 000, TND input with ≤ 3 decimals ↔ millimes), `Money.cs` (millimes → « 3,500 TND » / "3.500 TND")
- [x] T002 [P] Unit tests `tests/Parkiny.Tests/Unit/Payments/RateRulesTests.cs` and `MoneyTests.cs` (limits,
  decimals, parsing FR/EN, formatting both cultures)
- [x] T003 Entities `Rate`, `BookingCharge`, `Payment` and `PaymentsDbContext` (schema `payments`, own history
  table) in `src/Parkiny.Api/Modules/Payments/Data/`; migration `InitialPayments`. Columns and indexes as in
  data-model.md: `Rates.HourlyMillimes`, `Rates.SpaceType`; `BookingCharges.Quarters`,
  `BookingCharges.AmountMillimes`, `BookingCharges.SpaceType`; `Payments.Reference`, `Payments.GatewayOrderId`
  (unique when set), `Payments.Provider`, `Payments.State`, `Payments.RefundState`, `Payments.RefundReason`,
  `Payments.RefundLastError`, `Payments.SimulatedOutcome`, and the filtered unique index of
  data-model.md `payments.Payments` (one `Succeeded` payment with `RefundState = 'None'` per booking)
- [x] T004 `PaymentsModule.cs` (`AddPayments`, options section `Payments`, endpoints groups owner / driver /
  admin, rate limit `payments-start`), `Program.cs` migrates `PaymentsDbContext`, `appsettings.json` `Payments`
  defaults (contracts/gateway.md "Configuration"), `SqlServerFixture.ResetAsync` clears the `payments` tables
- [x] T005 M2 states (D4, R7): `BookingState.Pending` / `Expired`, `Booking.PaymentDueUtc` (data-model.md
  "M2 changes": `Booking.PaymentDueUtc`, `BookingState`), `BookingQueries.Active()`
  and the three filtered indexes exclude `Expired`, index `IX_Bookings_Pending_Due`; M2 migration
  `PaymentStates`; `BookingStatus.AwaitingPayment` / `Expired` in `BookingRules.StatusAt` and `GroupOf`
  (`src/Parkiny.Shared/Bookings/`, `src/Parkiny.Api/Modules/Bookings/Data/`)
- [x] T006 [P] Unit tests for the new states in `tests/Parkiny.Tests/Unit/Bookings/BookingStatusTests.cs`
  (Pending → AwaitingPayment / upcoming group, Expired → past group)
- [x] T007 M2 ports (D5, contracts/services.md): `IBookingPricing`, `IBookingPayments` with defaults `NoPricing`
  (no rates, `HoldFor = null`) and `NoPayments`, registered in `BookingsModule`; `IBookingStates` implemented by
  M2's `BookingStates` (`GetForPaymentAsync`, `MarkPaidAsync`, `ExpireDueAsync`, `GetForReceiptAsync`) in
  `src/Parkiny.Api/Modules/Bookings/Contracts/`
- [x] T008 [P] Integration tests `tests/Parkiny.Tests/Integration/Bookings/BookingStatesTests.cs`:
  `MarkPaidAsync` only from Pending before the deadline; `ExpireDueAsync` with `TestClock`; FutureBookings and
  the 3-booking count include Pending and exclude Expired (FR-017, FR-018)
- [x] T009 [P] M1 addition (D6): `IParkingDirectory.GetSpaceTypesAsync` in
  `src/Parkiny.Api/Modules/ParkingBuilder/Contracts/` (drafts included, removed spaces excluded) with a test in
  `tests/Parkiny.Tests/Integration/ParkingBuilder/`
- [x] T010 [P] `PriceRules` in `src/Parkiny.Api/Modules/Payments/Pricing/PriceRules.cs` (R2: quarters, half-up
  rounding) with `tests/Parkiny.Tests/Unit/Payments/PriceRulesTests.cs`: 15-minute steps (1 to 96 quarters),
  overnight slots (22:00–01:30), 24 h, rounding examples of R2, max value
- [x] T011 Gateway contract and simulator (D9, contracts/gateway.md): `IPaymentGateway` and its records,
  `ClicToPaySimulator`, provider choice by `Payments:Provider`, startup failure for `ClicToPay` without
  credentials, in `src/Parkiny.Api/Modules/Payments/Gateways/`
- [x] T012 Test infrastructure: `ParkinyApiFactory` sets `Payments:WorkerEnabled = false` and the simulator;
  `tests/Parkiny.Tests/Integration/Payments/PaymentsTestHelper.cs` with `SeedRatesAsync` and
  `BookAndPayAsync` (books through `POST /api/bookings`, pays through the simulator endpoints; D10)

**Checkpoint**: full suite green in Debug; M2 behaves as in 004.

---

## Phase 2: User Story 1 - Owner sets the hourly rates of a parking (P1) [PARK-143]

**Goal**: « Tarifs » page per parking, one rate per space type present.

**Independent Test**: An Owner saves 2,500 TND for Standard; the page shows it; another Owner gets 404.

- [x] T013 [US1] `RateService` (read with the parking's types from `GetSpaceTypesAsync`, ownership through
  `FindAsync`, save = upsert/delete per type, FR-002, FR-006) in `src/Parkiny.Api/Modules/Payments/Pricing/`
- [x] T014 [US1] Endpoints `GET` / `PUT /api/payments/owner/parkings/{parkingId}/rates` (contracts/api.md) in
  `src/Parkiny.Api/Modules/Payments/PaymentsEndpoints.cs`
- [x] T015 [P] [US1] Integration tests `tests/Parkiny.Tests/Integration/Payments/RatesEndpointsTests.cs`:
  save, read, validation codes per field, unknown type for the parking, other Owner 404, Driver 403, suspended
  Owner refused; authorization matrix entries
- [x] T016 [US1] Client: `PaymentsApi.cs`, page `src/Parkiny.Client/Modules/Payments/Pages/Rates.razor`
  (`/mes-parkings/{id}/tarifs`, one field per type, TND, save message, errors next to fields), « Tarifs »
  button on M1's `ParkingDetailsPage.razor` (D6), `Payments_*` keys FR/EN
- [x] T017 [P] [US1] bUnit `tests/Parkiny.Tests/Components/Payments/RatesPageTests.cs` (only present types,
  validation message, save)

**Checkpoint**: rates can be set; nothing uses them yet.

---

## Phase 3: User Story 2 - Driver sees the price of a slot (P1) [PARK-137]

**Goal**: prices instead of « Prix : fixé par M3 »; unrated types can't be booked (Q1).

**Independent Test**: Standard 2,000 TND/h, search 09:00–10:30 → 3,000 TND; the confirmation shows it.

- [x] T018 [US2] M3's `BookingPricing : IBookingPricing` (`RatesAsync` in one query, `Price` from `PriceRules`,
  `ChargeAsync` writes `BookingCharges`; `HoldFor` still null in this phase) replacing `NoPricing` in
  `PaymentsModule`
- [x] T019 [US2] M2 search and parking page: `ParkingResult.priceFromMillimes` / `priceVaries` (lowest rated type
  with free spaces, FR-009), availability `prices` per type and unrated spaces `Unavailable` (`rates_not_set`);
  `SearchService.cs`, `AvailabilityService.cs`, `BookingDtos.cs`
- [x] T020 [US2] M2 booking: refuse `409 rates_not_set` for an unrated space, « Choisir pour moi » picks rated
  types only, `ChargeAsync` after commit (contracts/services.md) in `Flow/BookingService.cs`; `BookingDto`
  gets `priceMillimes` from `IBookingPayments.GetAsync` (M3 `BookingPayments`, price part)
- [x] T021 [US2] Update M2 test seeding so test parkings have rates (`PaymentsTestHelper.SeedRatesAsync` in the
  existing booking fixtures); M2 tests that asserted `priceNote = set_by_m3` now assert the price
- [x] T022 [P] [US2] Integration tests `tests/Parkiny.Tests/Integration/Payments/PricingTests.cs`: search price
  and « à partir de », no-rate parking, partial rates (Q1), overnight slot price, price fixed after a rate change
  (FR-006, FR-010), `rates_not_set` on booking
- [x] T023 [US2] Client: `Money.razor` component; price in `Search.razor` results, `ParkingBooking.razor` summary
  and dialog, `MyBookingsPage.razor`, `BookingDetail.razor`; « Tarifs non définis » texts; bUnit updates in
  `tests/Parkiny.Tests/Components/Bookings/`
- [x] T024 [US2] 007's recommendation skips parkings without rates (spec Assumptions):
  `RecommendationRules.Pick` in `src/Parkiny.Api/Modules/Bookings/Search/RecommendationRules.cs` ignores results
  with `priceFromMillimes == null`; tests in `tests/Parkiny.Tests/Integration/Bookings/SearchEndpointsTests.cs`
  (an unrated parking is never « Recommandé ») and `AssistEndpointsTests.cs`

**Checkpoint**: prices visible everywhere; bookings still confirmed without payment.

---

## Phase 4: User Story 3 - Driver pays for a booking within 15 minutes (P1) 🎯 MVP [PARK-138]

**Goal**: Pending with a 15-minute hold, payment through the gateway, expiry, check-in only when paid.

**Independent Test**: book, pay on the simulator → « À venir » + receipt; refuse → retry; 15 minutes (test clock)
→ « Expirée », space free.

- [x] T025 [US3] Turn the hold on: `BookingPricing.HoldFor = Payments:HoldMinutes` (15); M2 creates `Pending` with
  `PaymentDueUtc` (FR-012) in `Flow/BookingService.cs`
- [x] T026 [US3] `PaymentService` (`src/Parkiny.Api/Modules/Payments/Checkout/`): start (checks Pending, deadline,
  charge; creates `Payment` Started with a new `Payments.Reference` per data-model.md (unique, `PK-` + 9
  random base-32 characters, retried on collision); `RegisterAsync` stores `Payments.GatewayOrderId`; returns
  `formUrl`), settle (one method used by the return and the sweep: `GetStatusAsync`, amount check, sets
  `Payments.State` and `Payments.SettledAt`, `MarkPaidAsync`; on the Driver's return `NotPaid` → `Declined`,
  in the sweep it stays `Started`, R5), late, cancelled and duplicate payments → full refund request with
  `Payments.RefundReason` `Late` / `Cancelled` / `Duplicate`, written with `State = Succeeded` and
  `Payments.RefundState = Requested` in one update (Q2, FR-021); minimal `RefundService.RequestAsync` +
  immediate try, failures stored in `Payments.RefundLastError`
- [x] T027 [US3] Endpoints `POST /bookings/{id}/start`, `GET /return`, `GET /bookings/{id}/pay`, simulator
  `GET`/`POST /simulator/{orderId}` (simulator only), rate limit `payments-start`, in
  `src/Parkiny.Api/Modules/Payments/PaymentsEndpoints.cs`
- [x] T028 [US3] `ClicToPayGateway` + `ClicToPayOptions` (typed `HttpClient`, D8, contracts/gateway.md table)
- [x] T029 [P] [US3] Unit tests `tests/Parkiny.Tests/Unit/Payments/ClicToPayGatewayTests.cs` with a fake
  `HttpMessageHandler`: `register.do` form fields (amount in millimes, currency 788, URLs, language), success and
  error answers, `getOrderStatusExtended.do` status mapping and amount, `refund.do` ok / error, HTTP 500,
  malformed JSON, timeout → `gateway_unavailable`, credentials never logged
- [x] T030 [US3] `PaymentsSweep.RunOnceAsync`, in this order (R9): settle `Started` payments older than
  5 minutes (D7; `NotPaid` stays `Started` and is asked again next run; it becomes `Declined` only once the
  booking's hold has expired plus the gateway page lifetime, `HoldMinutes + 10` minutes after `StartedAt`; a
  `Paid` found after the hold follows the late-payment rule), then expire due holds via `ExpireDueAsync`, then
  retry refunds; and `PaymentsWorker` (`PeriodicTimer` 30 s, off when `WorkerEnabled = false`)
- [x] T031 [US3] M2 check-in: `CheckInState.Unpaid` / `Expired`, problem codes `booking_unpaid`,
  `booking_expired` in `Owner/CheckInService.cs`; scanner and day view show them
- [x] T032 [US3] M2 lists: Pending shows time left and « Payer », no QR (`qrSvg` null); Expired in past; Owner day
  view shows « En attente de paiement »; Driver and Owner cancel accept Pending (nothing to refund)
  (`MyBookingsService.cs`, `OwnerBookingService.cs`, `BookingEndpoints.cs`)
- [x] T033 [US3] Update every test under `tests/Parkiny.Tests/Integration/Bookings/` to the new flow (D10):
  `POST /api/bookings` answers `AwaitingPayment`; tests needing « À venir » use `BookAndPayAsync`; at least
  `BookingTestData`, `BookingEndpointsTests`, `MyBookingsEndpointsTests`, `ConcurrentBookingTests`,
  `FutureBookingsTests`, `CheckInEndpointsTests`, `OwnerDayEndpointsTests`, `SearchEndpointsTests`,
  `BookingsAuthorizationTests` and `AssistEndpointsTests`
- [x] T034 [P] [US3] Integration tests `tests/Parkiny.Tests/Integration/Payments/PaymentFlowTests.cs`: pay →
  Confirmed + Succeeded; decline → stays Pending, retry works; forged or replayed return changes nothing
  (FR-014, SC-004); start after the deadline → `hold_expired`; late payment → refunded `Late`, stays Expired
  (Q2); two successes on one booking (two tabs) → the second is saved and refunded `Duplicate`; booking
  cancelled while a payment is open, then the gateway confirms it → refunded `Cancelled`; 3-booking limit with
  a Pending (Q5); suspended Driver can't start a payment; gateway failing on register (fake gateway) →
  `503 gateway_unavailable`, booking stays Pending; authorization of every endpoint
- [x] T035 [P] [US3] Integration tests `tests/Parkiny.Tests/Integration/Payments/PaymentsSweepTests.cs` with
  `TestClock`: hold expires at 15 min (not at 14:59), space bookable again, unreturned paid order settled
  after 5 minutes and before its hold is expired in the same run, `NotPaid` order still `Started` at 6 and
  24 minutes and `Declined` at 25 minutes (`HoldMinutes + 10`), an order found `Paid` after the hold →
  refunded `Late`, one failing step doesn't stop the others
- [x] T036 [P] [US3] Integration tests in `tests/Parkiny.Tests/Integration/Bookings/CheckInEndpointsTests.cs`:
  pending → `booking_unpaid`, expired → `booking_expired`, declined-and-pending → `booking_unpaid`, paid → ok;
  a slot starting within its hold (booked at 10:00 for 10:00–11:00): at 10:05 still « En attente de paiement »
  and check-in → `booking_unpaid`; paid at 10:10 → current and check-in ok
- [x] T037 [US3] Client: `Pay.razor` (`/reservations/{id}/payer`: amount, time left counting down, « Payer »,
  error message and « Réessayer le paiement », late-refund message), `Simulator.razor`
  (`/paiement/simulateur/{orderId}`: since P-0137 a card step and a code step, card data never sent), booking flow goes
  to `Pay.razor` after confirming; « Mes réservations » shows the late-refund message for
  `?info=late_refunded` (key `Payments_Info_late_refunded`); FR/EN keys
- [x] T038 [P] [US3] bUnit `tests/Parkiny.Tests/Components/Payments/PayPagesTests.cs` (countdown, retry after
  decline, expired message, simulator has no input for card data)

**Checkpoint**: MVP: rates, prices and paid bookings work end to end with the simulator.

---

## Phase 5: User Story 4 - Receipt and « Mes paiements » (P2) [PARK-139]

**Goal**: printable receipt, list of payments.

**Independent Test**: pay; the receipt shows every field and prints alone; « Mes paiements » lists it.

- [x] T039 [US4] `ReceiptService` (with `IBookingStates.GetForReceiptAsync`) and `MyPaymentsService` in
  `src/Parkiny.Api/Modules/Payments/Receipts/`; endpoints `GET /{paymentId}/receipt`, `GET /mine`; M3's
  `BookingPayments.GetAsync` gives the payment state and reference to M2's lists
- [x] T040 [P] [US4] Integration tests `tests/Parkiny.Tests/Integration/Payments/ReceiptEndpointsTests.cs`
  (fields, refund block, other Driver 404, declined payment has no receipt, list order and states)
- [x] T041 [US4] Client: `Receipt.razor` (`/paiements/{id}/recu`, « Imprimer »), `@media print` rules in
  `wwwroot/css/app.css` (only the receipt, one page), `MyPayments.razor` (`/mes-paiements`; a `Started`
  payment shows « En cours » / "In progress", no receipt link), menu entry « Mes paiements » (Driver group),
  FR/EN keys
- [x] T042 [P] [US4] bUnit `tests/Parkiny.Tests/Components/Payments/ReceiptPagesTests.cs` (fields, refund line,
  print class on non-receipt parts, list states)

**Checkpoint**: Drivers can prove and review their payments.

---

## Phase 6: User Story 5 - Refunds on cancellation (P2) [PARK-140]

**Goal**: refund rules on Driver and Owner cancels, retries, failed-refunds list.

**Independent Test**: cancel paid bookings starting in 3 h and 1 h → refunded / not; Owner cancel → refunded.

- [x] T043 [US5] Pure refund rule `RefundRules.Decide(by, startUtc, nowUtc)` in
  `src/Parkiny.Shared/Payments/RefundRules.cs` (Shared, so M2, the client and the tests use it) with
  `tests/Parkiny.Tests/Unit/Payments/RefundRulesTests.cs`: Driver at 2 h 01 → full, exactly 2 h → none, 1 h →
  none, Owner always full, no-show never (FR-030–FR-032)
- [x] T044 [US5] `BookingPayments.OnCancelledAsync` applies the rule and requests the refund (one per payment,
  conditional on `RefundState = None`); `RefundService` retries with back-off (R9) in `PaymentsSweep`
- [x] T045 [US5] M2: call `OnCancelledAsync` after Driver and Owner cancels; new
  `GET /api/bookings/{id}/cancel-preview` (`Full` / `None`); cancel answers carry `refund`
- [x] T046 [US5] Failed refunds (FR-033a): `src/Parkiny.Api/Modules/Payments/Admin/FailedRefundsService.cs`,
  `GET /api/payments/admin/failed-refunds` in `PaymentsEndpoints.cs`, page
  `src/Parkiny.Client/Modules/Payments/Pages/FailedRefunds.razor` (Administrator menu « Remboursements en
  échec »)
- [x] T047 [P] [US5] Integration tests `tests/Parkiny.Tests/Integration/Payments/RefundTests.cs` with
  `TestClock` and the simulator: the four rules end to end, refund visible on booking / receipt / list,
  `FailRefunds` → « Remboursement en cours » then retried, listed after 24 h, refunded once only, preview
  matches the outcome; authorization of the admin endpoint
- [x] T048 [US5] Client: the Driver's cancel `ConfirmDialog` says full refund / no refund (from the preview);
  refund states on `MyBookingsPage.razor`, `BookingDetail.razor`, receipt and « Mes paiements »; bUnit updates

**Checkpoint**: cancellations move money correctly.

---

## Phase 7: User Story 6 - Owner's earnings (P3) [PARK-141]

**Goal**: paid, refunded and net per parking, per day and per month.

**Independent Test**: 3,000 + 2,000 paid on one day, 2,000 refunded → net 3,000 that day.

- [x] T049 [US6] `EarningsService` (Q4: payments by `Payments.SettledAt`, refunds by `Payments.RefundedAt`,
  Tunisia days; Owner's parkings via `GetOwnedAsync` + `FindAsync`) and `GET /api/payments/owner/earnings` in
  `src/Parkiny.Api/Modules/Payments/Earnings/`; the day and month bucketing is a pure helper
  `Earnings/EarningsDays.cs` with `tests/Parkiny.Tests/Unit/Payments/EarningsDaysTests.cs` (23:59 and 00:00
  Tunisia time, month ends, a refund on another day than its payment)
- [x] T050 [P] [US6] Tests `tests/Parkiny.Tests/Integration/Payments/EarningsTests.cs`: day and month totals,
  refund on its own day (30 Nov / 1 Dec), Tunisia midnight boundary, parking filter, other Owner's parking 404
- [x] T051 [US6] Client `Earnings.razor` (`/revenus`, month/year switch, parking filter, table per parking),
  menu « Revenus » (Owner group), FR/EN keys; bUnit test

**Checkpoint**: all six stories work.

---

## Phase 8: Polish & Cross-Cutting [PARK-142]

- [x] T052 README section « Paiement & Tarification (005) »: simulator default, ClicToPay setup with
  user-secrets and IP whitelisting, the check of field names against SMT's documentation, refund rules
- [x] T053 `specs/design/design.md`: « Tarifs », payment page, simulator, receipt (print), payment status chips;
  004 `contracts/api.md`: the M2 changes listed in this feature's contracts/api.md
- [x] T054 [P] Resource parity and problem-code coverage: every `Payments_*` and `Problem_<code>` key in FR and EN
  (existing `UiTextTests`), every new endpoint in the authorization matrix and `SecurityPassTests`
- [x] T055 Responsive check of every M3 page and the changed M2 pages at 1536 × 730 and 360 px (CSS review;
  browser check by Med from quickstart.md), plus two browser checks in quickstart.md: from « Confirmer » to the
  receipt in under 1 minute and at most 5 actions with the simulator (SC-001), and the receipt printing on one
  page without menu or buttons in French and in English (SC-008)
- [x] T056 Full test run in Debug (default + `Category=Slow`): M1, M2 and M3 suites all green (SC-010)
- [x] T057 `validation.md`: what is tested automatically, what Med checks in the browser, decisions for Mohamed
  Chaouachi and the reviews for Baha (M2) and Med (M1)

---

## Dependencies & Execution Order

- Phase 1 blocks everything. T005 → T007 → T008; T003 → T004; T010 and T011 are independent.
- US1 (Phase 2) before US2 (rates must exist to price). US2 before US3 (the hold needs a charge).
- US3 before US4 and US5 (receipts and refunds need payments). US6 needs US3 (and shows refunds from US5).
- Within US3: T025 → T026 → T027; T028–T029 in parallel; T030 after T026; T033 right after T025 (the M2 suite
  must be green again before the phase ends).
- Polish last.

## Parallel examples

- Phase 1: T001 + T002, T009, T010, T011 together.
- US3: T028–T029 (ClicToPay) while T030–T032 are done; T034–T036 test files in parallel.
- US5 and US4 can run side by side once US3 is done.

## Implementation Strategy

1. **MVP** = Phases 1–4: rates, prices, paid bookings with the simulator, expiry, check-in refusal.
2. Then US4 (receipts), US5 (refunds), US6 (earnings), Polish.
3. One worker prompt per phase, ending with the Debug tests and a commit (stage `implement`; fixes found while
   testing are their own prompts with stage `bug`).
