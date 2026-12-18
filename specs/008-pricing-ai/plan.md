# Implementation Plan: M3 AI price suggestion (Tarification IA)

**Branch**: `008-pricing-ai` | **Date**: 2026-12-17 | **Spec**: [spec.md](spec.md)
**Owner**: Mohamed Chaouachi (M3) | **M2 review point**: Baha Eddine Trabelsi reviews `IBookingStatistics` and `IDemoBookingSeeder` (interfaces, implementations, tests)

## Summary

On « Tarifs » (005 US1, `/mes-parkings/{id}/tarifs`) the Owner presses « Suggérer un prix ». The API reads the
parking's space counts from M1 (`IParkingDirectory`), its current rates from M3's `RateService`, and the last
30 days of booking aggregates from M2's new read contract `IBookingStatistics`. With 10 bookings or more it sends
**numbers only** to the developer's signed-in `claude -p` through 007's runner (`IAssistant`), reads the answer
strictly, clamps each rate to ±30 % and 0.100–100.000 TND, and stores the suggestions. With fewer bookings, or
when the AI is off, busy, slow, failing or rejected, a rule-based suggestion (occupancy above 80 % → +10 %,
below 30 % → −10 %) takes its place, labelled « Suggestion automatique (sans IA) ». The Owner then
« Appliquer »s (a ConfirmDialog, then `RateService.SaveAsync`, refused with `409 rate_changed` if the rate moved)
or « Ignorer »s each row. Decided suggestions form a small history on the page. A Development-only command
`seed-pricing-demo` fills one parking with labelled sample bookings through M2's `IDemoBookingSeeder`.

## Technical Context

**Language/Version**: C# 14 / .NET 10 (API, Blazor WebAssembly client, shared library)
**Primary Dependencies**: ASP.NET Core minimal APIs, MudBlazor, EF Core (SQL Server), the Claude Code CLI on the
demo machine (as 003 and 007). No new package.
**Storage**: one new table `payments.PriceSuggestions` in M3's own context (`PaymentsDbContext`), a new migration
`AddPriceSuggestions`. Nothing of the prompt, the numbers sent or the raw answer is stored (FR-004).
**Testing**: xUnit unit tests, integration tests on the real API (`ParkinyApiFactory`, SQL Server Express) with the
existing `FakeAssistant`, bUnit component tests. No evaluation script (numbers, not free text).
**Target Platform**: the existing API + WASM client.
**Project Type**: web application (modular monolith): `Parkiny.Api` module Payments (+ two small additions in
Bookings), `Parkiny.Client` module Payments, `Parkiny.Shared/Payments`.
**Performance Goals**: the server answers within 20 s in every case (the gate is taken just before the AI call, R12); the AI call is killed at 18 s
(`Pricing:Ai:TimeoutSeconds`), then the rules answer; the page shows « Analyse… » and a calm line after 5 s.
**Constraints**: constitution IV (AI suggests, human decides, fallback), no personal data to the AI (FR-002), one
request at a time per Owner and at most 2 AI runs at once (FR-004), FR/EN resources, 360 px, M3 never touches
M2's tables.
**Scale/Scope**: university demo; 4 endpoints, 1 table, 2 M2 interfaces, 1 CLI command, 1 page section.

## Constitution Check

*GATE: checked before research and again after design.*

| Principle | How this plan meets it | Status |
|---|---|---|
| I. Modular ownership | New table in M3's schema `payments` and `PaymentsDbContext`; no foreign key out. Bookings are read only through `IBookingStatistics` and written (demo) only through `IDemoBookingSeeder`, both in M2's `Contracts` folder and implemented by M2's classes (Baha reviews). Spaces and opening hours through M1's `IParkingDirectory`. Rates are written only by `RateService`. The runner is consumed as a service seam (`IAssistant`), not by reaching into M2's tables (research.md R1, D1). | Pass |
| II. Security by default | Owner group (policy `ParkingOwner`, never `IsInRole`), ownership checked through `RateService`/`IParkingDirectory` (`404` otherwise), CSRF header on POSTs, rate limit 5 per minute per Owner. `claude` started with `ArgumentList`, no shell, prompt on **stdin**, no tools, no MCP, no saved session, empty temp folder (unchanged runner). The prompt holds no name, e-mail, plate, id or parking name. Nothing sent or received is logged. The seeding command refuses outside Development. | Pass |
| III. FR/EN, accessible, responsive | All text in `UiText.resx` / `UiText.en.resx` (keys `Pricing_*`); the API returns codes. `aria-live` on the analysing line; rows readable at 360 px (stacked). | Pass |
| IV. AI suggests, human decides, fallback | Nothing changes a rate except « Appliquer » + confirmation. The rule-based suggestion is the mandatory fallback with the same flow. Suggestions are visible to the parking's Owner only. | Pass |
| V. Tests | Unit: aggregation, input privacy, prompt, parser and clamping, rules, apply checks. Integration: every endpoint with its authorization, `rate_changed`, applying through the rates service, timeout and invalid-output paths with `FakeAssistant`, the M2 interfaces, the seeding refusal. bUnit: the panel, the dialog, badges, history. | Pass |

Post-design re-check (after data-model.md and contracts/): no change, all Pass. The two M2 additions are the
only cross-module change, justified by the user's decision (clarify Q1). No complexity to justify.

## Project Structure

### Documentation (this feature)

```text
specs/008-pricing-ai/
├── spec.md, plan.md, research.md, data-model.md, quickstart.md, tasks.md (later)
├── contracts/api.md          # the 4 endpoints, codes, access
├── contracts/pricing-ai.md   # the CLI run, prompt, answer format, validation and clamping, rules
├── contracts/services.md     # IBookingStatistics, IDemoBookingSeeder (M2), reuse of IAssistant
└── checklists/requirements.md
```

### Source Code

```text
src/Parkiny.Api/Modules/Bookings/                      # M2: two small additions (Baha reviews)
├── Contracts/IBookingStatistics.cs, BookingStatistics.cs      # read-only aggregates of a window
├── Contracts/IDemoBookingSeeder.cs, DemoBookingSeeder.cs      # labelled sample bookings, Development only
└── BookingsModule.cs                                          # registers both (TryAddScoped)

src/Parkiny.Api/Modules/Payments/                      # M3
├── Pricing/Suggestions/
│   ├── PricingAiOptions.cs        # section "Pricing:Ai": TimeoutSeconds 18, MaxConcurrent 2
│   ├── PricingGate.cs             # one AI run per Owner, cap 2, taken just before the AI call (M3's own gate, D2, R12)
│   ├── PricingInput.cs, PricingInputBuilder.cs   # numbers only, from IBookingStatistics + M1 + rates
│   ├── PricingPrompt.cs, pricing-prompt.txt      # embedded prompt, filled with the numbers
│   ├── PricingAnswerParser.cs     # strict JSON → validated answer or null
│   ├── PriceLimits.cs             # ±30 %, 0.100–100.000, millime rounding, 3×/⅓ rejection
│   ├── RuleBasedSuggester.cs      # > 80 % → +10 %, < 30 % → −10 %
│   ├── PriceSuggestionService.cs  # suggest, pending + history, apply, ignore
│   └── PriceSuggestionEndpoints.cs
├── Pricing/Demo/PricingDemoCommand.cs   # `seed-pricing-demo <parkingId>` (Development only)
├── Data/PriceSuggestion.cs, PaymentsDbContext.cs (+ DbSet), Migrations/…AddPriceSuggestions
└── PaymentsModule.cs                    # registers options, gate, services, rate limit, endpoints
src/Parkiny.Api/Program.cs               # D5: runs the command and exits when the first argument is seed-pricing-demo

src/Parkiny.Shared/Payments/PriceSuggestionDtos.cs, PricingRules.cs   # DTOs, codes, thresholds
src/Parkiny.Client/Modules/Payments/
├── Components/PriceSuggestions.razor    # button, rows, badges, ConfirmDialog, history
├── Pages/Rates.razor                    # hosts the component under the rates form
└── PaymentsApi.cs                       # 4 calls
src/Parkiny.Client/wwwroot/css/app.css   # .badge-auto, row layout (the AI row reuses .ai-suggestion)
src/Parkiny.Client/Resources/UiText.resx, UiText.en.resx   # Pricing_* keys

tests/Parkiny.Tests/
├── Unit/Payments/Suggestions/*Tests.cs (input, prompt, parser, limits, rules, service)
├── Unit/Bookings/BookingStatisticsTests.cs
├── Integration/Payments/PriceSuggestionEndpointsTests.cs, Integration/Bookings/BookingStatisticsTests.cs, DemoSeederTests.cs
└── Components/Payments/PriceSuggestionsTests.cs
README.md                                # « Tarification IA (008) » incl. the claude -p lock-down and the seeding command
```

**Structure Decision**: existing modular monolith; M3 code sits in `Modules/Payments/Pricing/Suggestions`; the only
code in M2 is the two interfaces and their implementations.

## FR/EN keys (`UiText.resx` / `UiText.en.resx`, same set in both; the key-parity tests check it)

`Pricing_Heading`, `Pricing_Intro` (nothing is applied until you decide), `Pricing_Suggest`, `Pricing_Analysing`,
`Pricing_SlowLine`, `Pricing_BadgeAi` (« Proposé par l'IA »), `Pricing_BadgeAuto` (« Suggestion automatique (sans IA) »),
`Pricing_NoteAiOff`, `Pricing_NoteAiBusy`, `Pricing_NoteAiFailed`, `Pricing_NoteAiTimeout`, `Pricing_NoteInsufficient`,
`Pricing_Current`, `Pricing_Suggested`, `Pricing_Confidence_Low|Medium|High` (Faible / Moyenne / Élevée),
`Pricing_LimitedPercent`, `Pricing_LimitedRange`, `Pricing_Unchanged`, `Pricing_NoRate`, `Pricing_NoRateAtAll`,
`Pricing_Apply`, `Pricing_Ignore`, `Pricing_ConfirmTitle`, `Pricing_ConfirmBody` (old → new), `Pricing_Confirm`,
`Pricing_Cancel`, `Pricing_Applied`, `Pricing_Ignored`, `Pricing_RateChanged`, `Pricing_AlreadyDecided`,
`Pricing_Running`, `Pricing_StatsUnavailable`, `Pricing_Reason_occupancy_high|low|stable` (with the occupancy %),
`Pricing_HistoryHeading`, `Pricing_HistoryEmpty`, `Pricing_Col_Date|Type|Old|Suggested|Source|Decision`,
`Pricing_Source_Ai` (« IA »), `Pricing_Source_Rules` (« Automatique »), `Pricing_DecisionApplied` (« Appliquée »),
`Pricing_DecisionIgnored` (« Ignorée ») for the history column (`Pricing_Applied` / `Pricing_Ignored` are the status
sentences shown right after a decision). The API returns codes (`rate_changed`,
`already_decided`, `pricing_running`, `no_rate`, `stats_unavailable`, the `aiNote` values); space-type names reuse
`SpaceType_*`.

## Complexity Tracking

None.

## Decisions (D1–D6 answered by Med in P-0148, all the recommended options)

Details in [research.md](research.md) "Decisions".

| # | Decision | Answer |
|---|---|---|
| D1 | How M3 reuses 007's runner | A: consume `IAssistant` as is; nothing moves, M2's `Assistant` files untouched |
| D2 | Concurrency cap | A: a separate `PricingGate`, 2 AI runs at once (4 `claude` processes at most with 007), taken only just before the AI call: the insufficient-data and `ai_off` paths need none and `pricing_running` covers only AI runs (P-0151) |
| D3 | A booking straddling the 30-day window | A: counted by its start, hours clipped to the window (occupancy stays within 0–100 %) |
| D4 | Out-of-service spaces | A: excluded from the spaces and the available space-hours |
| D5 | The seeding command | A: a start argument of the API host, Development only |
| D6 | Applying and the old rate | A: check, then save, in one transaction; `RateService` unchanged; the millisecond race is documented in research.md D6 |

**Review note**: Baha Eddine Trabelsi (M2 owner) reviews the M2 interfaces `IBookingStatistics` and `IDemoBookingSeeder`,
their implementations and their tests before 008 is merged. They are the only M2 change.
