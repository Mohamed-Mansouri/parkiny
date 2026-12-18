# Validation: M3 AI price suggestion (008)

Run P-0162 (Polish, Claude). Tests run in Debug on branch `008-pricing-ai`; the Release run and the merge come
later and only when Med says the feature is validated.

## Automated (all in `dotnet test tests/Parkiny.Tests`, default filter `Category!=Slow`)

| Area | Tests | What they prove |
|---|---|---|
| Limits and rules | `Unit/Payments/Suggestions/PriceLimitsTests`, `RuleBasedSuggesterTests` | ±30 % and 0.100–100.000 TND clamps (and which one applied); > 80 % → +10 %, < 30 % → −10 %, otherwise unchanged. |
| Prompt and answer | `PricingPromptTests`, `PricingAnswerParserTests` | The prompt holds numbers only; the answer is read strictly (JSON, wrong kinds dropped, unknown type ignored, reason length). |
| Gate | `PricingGateTests` | One run per Owner, at most 2 at once, released after a failure. |
| Statistics input (M2) | `Integration/Payments/PricingInputBuilderTests`, `Unit/Bookings/BookingStatisticsResultTests`, `Integration/Bookings/BookingStatisticsTests` | Occupancy per type, by hour and weekday over 30 Tunisia days, clipped at the window edge; cancelled and expired excluded from occupancy, counted in shares. |
| Endpoints | `Integration/Payments/PriceSuggestionEndpointsTests` | State, run, apply, ignore; the AI never changes a rate; apply goes through `RateService.SaveAsync`; `rate_changed`, `already_decided`, `unchanged`, `no_rate`, `pricing_running`, 404 for another Owner's parking; CSRF. |
| Fallback | `PriceSuggestionFallbackTests`, `Components/Payments/PriceSuggestionFallbackComponentTests` | Provider off, busy, timeout (18 s), bad answer, CLI failure: the automatic rows and the right note, nothing stored from the data sent. |
| Not enough data | `PriceSuggestionInsufficientDataTests` | 9 bookings → no AI call; 10 → AI; cancelled, expired and unpublished do not count; simultaneous presses. |
| History | `PriceSuggestionHistoryTests`, `Components/Payments/PriceSuggestionHistoryComponentTests` | Decisions listed newest first, at most 20, source and decision shown, stacked cards markup at 480 px. |
| Demo data (M2) | `Integration/Bookings/DemoSeederTests`, `Integration/Payments/PricingDemoCommandTests` | `DEMO-nnnn` bookings, re-run safe, only for types with a rate; the command refuses outside Development (exit 2) and never runs without its argument. |
| UI | `Components/Payments/PriceSuggestionsTests` | Button states, rows, badges, dialog, apply/ignore messages, slow line, no-rate links. |
| Access (T046) | `Integration/Core/AuthorizationMatrixTests` (4 `price-suggestions` calls), `PriceSuggestionEndpointsTests` (CSRF) | Every caller gets exactly the access the contract gives; no CSRF header → 403. |
| Texts (T046) | `Unit/Core/UiTextTests` (every literal key, FR = EN), `Unit/Payments/PricingUiTextTests` (14 run-time keys: confidence, reasons, notes, space types) | No hard-coded text in `PriceSuggestions.razor` (checked by search: every visible string is `L[...]`). |

Result of the full run (2026-12-18, Debug, P-0162): 1956 tests, 1953 passed, 2 failed, 1 skipped (the real-CLI test, skipped as before). The 2 failures are SQL timeouts under load, outside 008: `AdminEndpointsTests.Non_admin_gets_403_on_every_admin_endpoint(Driver)` and `ConcurrentBookingTests.Twenty_drivers_on_one_space_give_exactly_one_booking` (500 after 35–38 s). The two classes re-run alone: 29 passed, 0 failed. Left for a separate "bug" prompt. `Category=Slow` (once): 3 passed, 0 failed.

## Waiting for Med

Browser check of [quickstart.md](quickstart.md), at 1536 × 730 and at 360 px, in French and in English:

1. With the real CLI (`Assistant:Provider` = `ClaudeCli`, signed in): scenarios 1 to 4 (AI suggestion, apply,
   ignore and cancel, limited), plus the confirm dialog text and the history.
2. With `Assistant:Provider` = `None`: scenario 5 (automatic rows, « L'IA n'est pas disponible »), then 6 (not
   enough data), 7 (rate changed), 8 (no rate) and 9 (360 px).
3. `dotnet run --project src/Parkiny.Api -- seed-pricing-demo <parkingId>` in Development, then again (safe to
   re-run), and in another environment (`ASPNETCORE_ENVIRONMENT=Production`): it must refuse and change nothing.
4. Check that no real request data shows in the API log during a suggestion.

## Hand-over to Baha Eddine Trabelsi (T049, M2 owner)

008 touches M2 only through two small interfaces (aggregated numbers out, demo rows in); nothing in 004's
behaviour, endpoints or tables changed. To review:

| File | What |
|---|---|
| `src/Parkiny.Api/Modules/Bookings/Contracts/IBookingStatistics.cs` | Contract: per parking and window, booked hours per type, by hour and weekday, counts, shares. |
| `src/Parkiny.Api/Modules/Bookings/Contracts/BookingStatistics.cs` | Implementation (read-only queries on `bookings`, Tunisia time, clipped window). |
| `src/Parkiny.Api/Modules/Bookings/Contracts/IDemoBookingSeeder.cs` | Contract: seed labelled demo bookings for a parking (Development only caller). |
| `src/Parkiny.Api/Modules/Bookings/Contracts/DemoBookingSeeder.cs` | Implementation (`DEMO-nnnn` plates, fixed demo driver and vehicles, replaces its own rows). |
| `src/Parkiny.Api/Modules/Bookings/BookingsModule.cs` | The two registrations (`TryAddScoped`). |
| `tests/Parkiny.Tests/Integration/Bookings/BookingStatisticsTests.cs`, `Unit/Bookings/BookingStatisticsResultTests.cs`, `Integration/Bookings/DemoSeederTests.cs` | Their tests. |

Not part of this hand-over: the Release run and the merge of 008 into `main`.

## Responsive (CSS review, to check by eye)

- **1536 × 730**: the panel sits under the rates form; the button and the first row fit in the first screen, the
  rows are one per space type, the history table is full width.
- **360 px**: the rows stay one column; the head wraps (badge under the name when it doesn't fit), the numbers
  wrap; « Appliquer » / « Ignorer » stack at full width; the history becomes stacked cards (≤ 480 px) with the
  column name on the left. No fixed widths were added, so no horizontal scroll is expected.
