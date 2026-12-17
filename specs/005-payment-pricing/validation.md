# Validation: Paiement & Tarification (M3)

Checks of feature 005 (tasks.md T055–T057), on branch `005-payment-pricing`, recorded in P-0135.
Automated checks, all in Debug (P-0135): the default run passes (1648 passed, 1 opt-in test skipped) and the `Slow`
category passes (3 tests); no Release run and no merge, as asked.

**Status: waiting for Med's browser checks** (below). Nothing was run against a real ClicToPay account.

## Browser checks by Med

From [quickstart.md](quickstart.md); run with the simulator (`Payments:Provider = Simulator`).

| Check | What Med runs | Result |
|---|---|---|
| Tarifs | Owner → « Mes parkings » → a parking → « Tarifs »: only the parking's types show; 2,000 saves; 0, 200,000 and 1,2345 are refused next to the field | |
| No rate | A parking with no rate shows « Tarifs non définis » in search and can't be booked | |
| Price | 09:00–10:45 at 2,000/h = 3,500 TND; 22:00–01:30 = 7,000 TND; same price in search, summary and dialog | |
| Pay, SC-001 | From « Confirmer » to the receipt in under 1 minute, at most 5 actions (Confirmer, Payer, then « Payer » and « Valider » on the simulator) | |
| Refused | A wrong code (not `0000`) or « Annuler » → payment page with the message and « Réessayer le paiement »; « Mes paiements » shows « Refusé » | |
| Expiry | Confirm, wait 15 minutes: « Expirée », the space is free again | |
| Check-in | A pending booking's code → « Réservation non payée »; an expired one is refused | |
| Refunds | Cancel a paid booking starting in 3 h → dialog says full refund → « Remboursé » on the booking, receipt and « Mes paiements »; one starting in 1 h → no refund; Owner cancel → refunded | |
| Receipt print, SC-008 | Ctrl+P on a receipt → one page, no menu or buttons, in French and in English | |
| « Revenus » | Owner: per day and per month, parking filter, a refund on its own day | |
| Failed refunds | With `Payments:Simulator:FailRefunds = true`, a cancelled paid booking stays « Remboursement en cours » and (after 24 h) appears in « Remboursements en échec » | |
| English | The pages above in English | |
| 360 px and 1536 × 730 | Every M3 page and the changed M2 pages (booking card, detail, payment page, « Revenus » table scrolls inside its panel) | |

CSS review done in P-0135 (T055): « Revenus » had no styles and got them (wrapping filters, scrolling table, stacked
filters below 480 px); the other M3 pages reuse existing classes; the receipt print rules were checked in P-0132.

## Simulator card page (P-0137, restyled in P-0138)

The simulator asks for a test card and a confirmation code (`0000` pays), on a standalone page like ClicToPay's. Med checks it in the
browser: no app menu, a 400 px white panel with the Parkiny logo, « Numéro de la commande » and `REF…`, the live countdown of the hold,
the fields (card number, month, year, security code, name, optional e-mail), the test-page line and « Paiement 4.000 TND »; a badly
formed field is refused next to it; the button opens the code step (same panel); `0000` lands on the receipt, another code or
« Annuler » on the payment page with the refusal; « Paiement sécurisé » and the generic marks under the panel; the page in English and at 360 px.
Automated (P-0138, only these classes were run, not the full suite): `SimulatorCardTests`, `SimulatorPageTests` (both steps, the new
fields and proof that no typed value reaches the server), `PayPagesTests`, `PaymentFlowTests`, `UiTextTests`, `PaymentsUiTextTests`.

## Automated coverage (passing, P-0135)

| Story | Tests |
|---|---|
| Foundation, rates (US1) | `PaymentsFoundationTests`, `RatesEndpointsTests`, `RateRulesTests`, `MoneyTests`, rates bUnit tests |
| Price (US2) | `PriceRulesTests`, `PricingTests`, booking and search tests of M2 |
| Pay (US3) | `PaymentFlowTests`, `PaymentsSweepTests` (hold, late and duplicate payments, gateway failures), `ClicToPayGatewayTests`, check-in `Unpaid` / `Expired` |
| Receipt, « Mes paiements » (US4) | `ReceiptEndpointsTests`, `ReceiptPagesTests` |
| Refunds (US5) | `RefundRulesTests`, `RefundTests` (four rules, once only, preview, `FailRefunds`, 24 h list), `FailedRefundsPageTests` |
| Earnings (US6) | `EarningsDaysTests`, `EarningsTests`, `EarningsPageTests` |
| Access and security | `AuthorizationMatrixTests` (every M3 endpoint), `SecurityPassTests`, `BookingsAuthorizationTests` |
| Text in FR and EN | `UiTextTests`, `PaymentsUiTextTests` (keys built at run time), `NavigationTests` |
| Slow category | `SearchPerformanceTests`, `LayoutPerformanceTests`, `LevelImageSizeLimitTests` |

## Decisions for Mohamed Chaouachi to review

Each feature decision is in [research.md](research.md); the ones that change a contract or a task:

- **R11 (US3)**: payment start is claim-first, a held `Pending` booking with a 15-minute deadline, late and duplicate payments
  refunded in full, the sweep and worker.
- **R12 (US4)**: receipt only for a `Succeeded` payment (`404` otherwise), the booking's payment state, print rules.
- **R13 (US5)**: `RefundRules` in `Parkiny.Shared` (not the Api); `IBookingPayments.OnCancelledAsync` returns the outcome and
  `PreviewCancelAsync` is new; the preview is `Full` only for a paid booking; the failed list is `Requested` for 24 h or more.
- **R14 (US6)**: earnings read the Owner's parkings through `FindAsync` (archived ones included) instead of `GetOwnedAsync`;
  only periods with activity are listed.
- **R15 (Polish)**: see research.md (README and design sections, the run-time key test).

## Reviews

- **Baha (M2)**: M2 was changed by 005: `IBookingPricing` / `IBookingPayments` ports with M3 implementations, the new booking
  states `Pending` and `Expired`, `BookingDto` (`priceMillimes`, `paymentDueUtc`, `payment`, `paymentReference`, `refund`),
  `cancel-preview`, check-in refusals, and the cancel flows calling `OnCancelledAsync` (list in
  [contracts/api.md](contracts/api.md) and in 004's `contracts/api.md`).
- **Med (M1)**: one addition, `IParkingDirectory.GetSpaceTypesAsync` (the types present in a parking, for « Tarifs »), and the
  « Tarifs » button on M1's parking page.

## Not covered

- ClicToPay against SMT's real server: the request and status field names follow the public description and must be
  checked against SMT's documentation with a test merchant account before going live (README, « Payment provider »).
