# Implementation Plan: M3 Paiement & Tarification

**Branch**: `005-payment-pricing` | **Date**: 2026-12-17 (P-0122) | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/005-payment-pricing/spec.md` (clarified, P-0116–P-0121)

**Owner**: Mohamed Chaouachi (M3)

## Summary

Owners set one hourly rate per space type on a « Tarifs » page; M2 shows the price of every slot. Confirming a
booking now creates it « En attente de paiement » with a 15-minute hold; the Driver pays through a payment
gateway (the real ClicToPay or a local simulator, chosen by `Payments:Provider`); the server confirms the
payment with the gateway, then M2 marks the booking paid. Unpaid holds expire in the background; refunds follow
the cancellation rules and are retried until they succeed. Drivers get receipts and « Mes paiements »; Owners
get an earnings view; Administrators see refunds that keep failing.

- **New module** `Modules/Payments` with its own schema `payments`, its own `PaymentsDbContext` and migrations
  (tables `Rates`, `BookingCharges`, `Payments`; [data-model.md](data-model.md)).
- **Prices**: integer millimes everywhere on the server; price = rate × quarters / 4, rounded half up to the
  millime (research.md R2); fixed in `BookingCharges` when the booking is created.
- **Gateway**: `IPaymentGateway` (register → redirect → status; refund) with `ClicToPayGateway` (typed
  `HttpClient`, form-encoded calls to `register.do`, `getOrderStatusExtended.do`, `refund.do`) and
  `ClicToPaySimulator` (default); [contracts/gateway.md](contracts/gateway.md), research.md R4–R6.
- **M2 changes** (through ports, like M1's `IFutureBookings`): two new booking states `Pending` and `Expired`,
  a payment deadline on the booking, check-in refused when unpaid, the price instead of the placeholder, and a
  refund hook on cancel ([contracts/services.md](contracts/services.md), research.md R7–R8).
- **Background**: one hosted `PaymentsWorker` every 30 s runs `PaymentsSweep.RunOnceAsync()`: settle payments
  whose Driver never came back (a `NotPaid` one stays `Started` until the hold plus 10 minutes), then expire
  overdue holds, then retry refunds. Tests call `RunOnceAsync` directly with
  the fake clock; the worker is off in tests (research.md R9).

## Technical Context

**Language/Version**: C# 14 / .NET 10

**Primary Dependencies**:
- Existing: ASP.NET Core 10 minimal APIs, Blazor WebAssembly 10, EF Core 10 on SQL Server, MudBlazor,
  `UiText` FR/EN, `ConfirmDialog`, bUnit, `TimeProvider` / `TestClock`, ASP.NET Core rate limiter.
- New: none. `HttpClient` (typed client via `IHttpClientFactory`, built in), `BackgroundService` and
  `PeriodicTimer` (built in). No payment SDK: ClicToPay is called with plain form posts (research.md R4).

**Storage**: SQL Server, new schema `payments`, new `PaymentsDbContext` and migration; one M2 migration
(two booking columns, the filtered indexes now exclude `Expired`; research.md R7).

**Testing**: xUnit, WebApplicationFactory on SQL Server Express, bUnit, as before. `TestClock` for the hold,
the 2-hour refund rule and the earnings days. `ClicToPayGateway` against a fake `HttpMessageHandler` with
recorded request/response examples. The authorization matrix gets every new endpoint. M1 and M2 suites run
unchanged except where the booking flow changes (research.md R10).

**Target Platform**: browsers on desktop, tablet and phone (Drivers pay on phones); the receipt prints from
desktop browsers.

**Project Type**: Web application (ASP.NET Core API hosting a Blazor WebAssembly client)

**Performance Goals**: from « Confirmer » to the receipt in under 1 minute with the simulator (SC-001); expired
holds freed within 1 minute of the deadline (SC-003: worker every 30 s); price shown with the search results
without extra round trips (rates read in one query per search).

**Constraints**: constitution I (M3 owns `payments`; M1/M2 read rates only through M3's service; M3 reads M1
through `IParkingDirectory` and changes bookings only through M2's `IBookingStates`), II (policies, ownership
checks, the gateway's confirmation only, no card data, credentials in user-secrets), III (FR/EN, 360 px,
design.md, print CSS), V (tests). Amounts computed on the server only.

**Scale/Scope**: same as 004 (a few thousand bookings a day at most); 3 tables, about 12 endpoints, 6 pages
(« Tarifs », payment, simulator, receipt, « Mes paiements », « Revenus ») plus « Remboursements en échec ».

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Check | Status |
|---|---|---|
| I. Modular Ownership | `payments` schema and `PaymentsDbContext` belong to M3; no cross-schema foreign key. M2 reads prices and payment facts only through M3's ports (`IBookingPricing`, `IBookingPayments`); M3 reads parkings through `IParkingDirectory` and changes booking states only through M2's `IBookingStates`. The additions to M1's and M2's contracts are listed for their owners to review at the end of the feature (D4–D6, contracts/services.md). | ✅ Pass (additions to approve) |
| II. Secure Authentication | Policies `Driver`, `ParkingOwner`, `Administrator`; own-booking, own-payment and own-parking checks return `404`. A booking is paid only after the server's own status call to the gateway (FR-014). No card data reaches or is stored by the server (the simulator's test card fields are checked in the browser only); ClicToPay credentials only from user-secrets; startup fails if `ClicToPay` is chosen without them. Rate limit on starting payments. | ✅ Pass |
| III. Desktop-First, Responsive | All pages from 360 px; design.md colours and `ConfirmDialog` (cancel with the refund rule); FR/EN keys; money formatted per culture; receipt with a print stylesheet. | ✅ Pass |
| IV. Human-Validated AI with Fallback | M3's AI feature is a separate later feature (008); this feature is its fallback. No AI here. | ✅ Pass (AI deferred, by the spec) |
| V. Tests | Unit tests: price, rounding, overnight slots, refund rule, hold, earnings days, ClicToPay request/response handling; integration tests for every endpoint and its authorization, the sweep with the fake clock, late and double payments, check-in refusals; bUnit for the main page states. | ✅ Pass |
| Stack | No new library or framework. | ✅ Pass |

**Post-design re-check**: data-model.md and the contracts keep every check above.

## Project Structure

### Documentation (this feature)

```text
specs/005-payment-pricing/
├── OWNER.md
├── spec.md
├── plan.md              # This file
├── research.md          # R1–R10, decisions D1–D10 (P-0123)
├── data-model.md        # payments.Rates, BookingCharges, Payments; M2 booking changes
├── quickstart.md        # run with the simulator + checks
├── contracts/
│   ├── api.md           # /api/payments endpoints, problem codes, M2 response changes
│   ├── services.md      # ports between M1, M2 and M3
│   └── gateway.md       # IPaymentGateway, ClicToPay calls, simulator
├── checklists/requirements.md
└── tasks.md             # Phase 2 (/speckit-tasks, P-0124; analysis fixes P-0126)
```

### Source Code (repository root)

```text
src/
├── Parkiny.Api/Modules/Payments/
│   ├── PaymentsModule.cs                 # DbContext, provider choice, Replace(ports), worker, rate limit
│   ├── PaymentsEndpoints.cs              # all /api/payments endpoints (contracts/api.md)
│   ├── Data/Rate.cs, BookingCharge.cs, Payment.cs, PaymentsDbContext.cs, Migrations/
│   ├── Pricing/PriceRules.cs             # quarters, rounding (pure, unit-tested)
│   ├── Pricing/RateService.cs            # « Tarifs » read/save (Owner)
│   ├── Pricing/BookingPricing.cs         # M2's IBookingPricing (quotes, charge at booking)
│   ├── Checkout/PaymentService.cs        # start, return, late/double payment refunds
│   ├── Checkout/RefundService.cs         # refund rule, request, retries
│   ├── Checkout/PaymentsSweep.cs         # RunOnceAsync: expire, settle, retry
│   ├── Checkout/PaymentsWorker.cs        # BackgroundService, PeriodicTimer 30 s
│   ├── Gateways/IPaymentGateway.cs, ClicToPayGateway.cs, ClicToPayOptions.cs, ClicToPaySimulator.cs
│   ├── Receipts/ReceiptService.cs, MyPaymentsService.cs
│   ├── Earnings/EarningsService.cs, EarningsDays.cs   # EarningsDays: Tunisia day/month bucketing (pure)
│   ├── Admin/FailedRefundsService.cs
│   └── Contracts/BookingPayments.cs      # M2's IBookingPayments (price, payment and refund facts)
├── Parkiny.Api/Modules/Bookings/         # M2 changes (contracts/services.md, for Baha's approval)
│   ├── Contracts/IBookingPricing.cs, IBookingPayments.cs (+ no-op defaults), BookingStates.cs (IBookingStates)
│   ├── Data/Booking.cs (+ PaymentDueUtc), BookingsDbContext.cs (filters), Migrations/
│   ├── Flow/BookingService.cs (Pending + hold), MyBookingsService.cs (cancel Pending/Confirmed, refund hook)
│   ├── Owner/CheckInService.cs (Unpaid, Expired), OwnerBookingService.cs (refund hook)
│   └── Search/SearchService.cs, Flow/AvailabilityService.cs (prices), Search/RecommendationRules.cs (skip unrated)
├── Parkiny.Api/Modules/ParkingBuilder/Contracts/   # + GetSpaceTypesAsync (decision D6, Med)
├── Parkiny.Client/Modules/Payments/
│   ├── Pages/Rates.razor, Pay.razor, Simulator.razor, Receipt.razor, MyPayments.razor, Earnings.razor,
│   │   FailedRefunds.razor
│   ├── Components/Money.razor, PaymentStatusChip.razor
│   ├── PaymentsApi.cs
│   └── wwwroot/css: print rules for the receipt (app.css @media print)
├── Parkiny.Client/Modules/Bookings/       # price instead of the placeholder, « Payer », pending/expired states
├── Parkiny.Client/Modules/ParkingBuilder/Pages/ParkingDetailsPage.razor   # « Tarifs » button (D6)
├── Parkiny.Client/Resources/UiText(.en).resx   # Payments_* and Problem_* keys
└── Parkiny.Shared/Payments/PaymentDtos.cs, Money.cs, PaymentProblemTypes.cs, RateRules.cs
tests/Parkiny.Tests/
├── Unit/Payments/          # PriceRules, RateRules, refund rule, earnings days, ClicToPayGateway (fake handler)
├── Integration/Payments/   # endpoints + authorization, sweep with TestClock, late/double payment, refunds
├── Integration/Bookings/   # updated: Pending after POST, pay helper, check-in refusals
└── Components/Payments/    # bUnit: rates form, pay page timer, simulator, receipt, my payments
```

**Structure Decision**: one module folder per layer, like `Bookings`. Outside M3: `Program.cs` migrates
`PaymentsDbContext`; `SqlServerFixture.ResetAsync` clears the `payments` tables; `ProblemMessages`,
`Navigation.BuildMenu` (« Mes paiements », « Revenus », « Remboursements en échec ») and the authorization
matrix get the new entries; M1 and M2 get the additions in [contracts/services.md](contracts/services.md).

## Decisions confirmed (2026-12-17, P-0123)

Each is detailed in [research.md](research.md) with its options. All ten take the recommended option A.

| # | Decision | Options | Chosen |
|---|---|---|---|
| D1 | Where the booking's price and payment deadline live (R1) | A: price in M3 `BookingCharges`, deadline on M2's booking · B: both on M2's booking · C: both in M3 | **A** |
| D2 | Money type (R2) | A: integer millimes in the database and DTOs, formatted at the edge · B: `decimal(10,3)` TND | **A** |
| D3 | How fast a hold expires (R3) | A: worker every 30 s, and pay/return refuse after the deadline · B: A plus expiring overdue holds inside booking and availability · C: no state change, queries treat overdue holds as free | **A** |
| D4 | Booking states in M2 (R7) | A: new `Pending` and `Expired` states, M2 migration updates the filtered indexes · B: expired stored as `Cancelled` by "system" | **A** |
| D5 | How M2 and M3 call each other (R8) | A: ports owned by M2 with no-op defaults that M3 replaces, plus M2's `IBookingStates` · B: direct references both ways | **A** |
| D6 | Space types for « Tarifs » (R8) | A: new M1 `GetSpaceTypesAsync(parkingId)` (drafts included) and a « Tarifs » button on M1's parking page · B: always show the three types, no M1 change | **A** |
| D7 | Payments whose Driver never comes back (R5) | A: the worker asks the gateway for payments started more than 5 minutes ago · B: only the Driver's return settles a payment | **A** |
| D8 | ClicToPay calls (R4) | A: `register.do`, `getOrderStatusExtended.do`, `refund.do`, currency 788, form posts · B: also `reverse.do` for same-day cancels | **A** |
| D9 | Simulator page (R6) | A: a Blazor page `/paiement/simulateur/{orderId}` with simulator-only endpoints · B: a server-rendered HTML page | **A** |
| D10 | Existing M2 tests (R10) | A: a shared helper books and pays through the simulator; tests that expect « À venir » right after POST are updated · B: a test-only switch that keeps 004's confirm-without-payment | **A** |

## Complexity Tracking

| Addition | Why Needed | Simpler Alternative Rejected Because |
|---|---|---|
| Hosted `PaymentsWorker` | FR-013 (expiry without user action), FR-033 (refund retries), D7 | Expiring only when someone reads the data leaves holds and refunds stuck when nobody visits |
| Two gateway implementations | FR-022–FR-024: real ClicToPay can't be tried without a merchant account | A single fake would leave the real flow unbuilt; a single real gateway can't be demoed |
| Ports between M2 and M3 | Constitution I (no access to another module's tables) | Direct table access breaks ownership; direct class references make the modules depend on each other both ways |
