---

description: "Task list for M3 AI price suggestion (Tarification IA)"
---

# Tasks: M3 AI price suggestion (Tarification IA)

**Input**: Design documents from `/specs/008-pricing-ai/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/api.md](contracts/api.md), [contracts/pricing-ai.md](contracts/pricing-ai.md),
[contracts/services.md](contracts/services.md), [quickstart.md](quickstart.md)

**Tests**: Included (constitution V, and Med's list: the input aggregation contains no personal data, output
validation and clamping, the fallback rules, the apply and ignore flow and that applying goes through the rates
service, ownership (only the parking's Owner), the timeout and invalid-output paths with the fake runner, and that the
M1, M2 and M3 tests still pass).

**Organization**: grouped by user story (spec.md US1–US5), Setup & Foundation first, Polish last.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on unfinished tasks)
- Paths follow plan.md; `R1`–`R11` refer to research.md, `D1`–`D6` to the decisions of P-0148, `FR-nnn` / `SC-nnn` to spec.md
- Owner: Mohamed Chaouachi (M3). The only code in M2 (`Modules/Bookings`) is the two interfaces of
  contracts/services.md, their implementations and tests (T007, T008, T040, T041): **Baha Eddine Trabelsi reviews them
  before 008 is merged**. No file of M1 changes (M1 already gives the per-type space count) and 007's `Assistant`
  files are not edited (D1)
- Each phase ends with its tests in Debug; the M1, M2 and M3 (005) suites must stay green at every checkpoint
- Jira: Epic PARK-144 "008 M3 Tarification IA". One Story per phase (PARK-145 to PARK-151, key on each phase header),
  unassigned, labels `m3-pricing-ai`, `owner-mohamed-chaouachi` and the phase label. Each Story holds its tasks as a
  checklist, ticked when done; a Story whose tasks are all done moves to In Review (never Done: a human does that).
  The Polish and US5 Stories note that Baha Eddine Trabelsi reviews the M2 tasks

---

## Phase 1: Setup & Foundation [PARK-145]

**Purpose**: shared types, the pure price logic (limits, rules), the new table, M2's read contract, the gate, the input
builder and the module wiring. Nothing is visible to users yet: no endpoint is mapped before Phase 2.

- [x] T001 [P] Shared types in `src/Parkiny.Shared/Payments/`: `PriceSuggestionDtos.cs` (contracts/api.md DTOs and the
  enums `PriceSource`, `PriceConfidence`, `PriceLimit`, `PriceDecision`), `PricingRules.cs` (the constants of spec FR-005
  to FR-008: window 30 days, minimum 10 bookings, thresholds 80 % / 30 %, steps ±10 %, bound ±30 %, ratio 3, reason
  length 200, history size 20) and the new problem codes in `PaymentProblemTypes.cs` (`rate_changed`,
  `already_decided`, `pricing_running`, `no_rate`, `unchanged`, `stats_unavailable`)
- [x] T002 [P] `src/Parkiny.Api/Modules/Payments/Pricing/Suggestions/PriceLimits.cs`: ±30 % of the old rate then
  100–100 000 millimes (005 `RateRules`), half-up rounding, the `Limited` result (`Percent`, `Range`, `None`) as in
  contracts/pricing-ai.md "Limits"
- [x] T003 [P] Unit tests `tests/Parkiny.Tests/Unit/Payments/Suggestions/PriceLimitsTests.cs` (clamping at +30 % and −30 %,
  the absolute range at both ends, rounding to the millime, `Limited` flag, a value already inside, and **every result
  satisfies 005's `RateRules.IsValid`**, so applying an out-of-range value cannot happen)
- [x] T004 [P] `RuleBasedSuggester.cs` (same folder): occupancy strictly above 80 % → +10 %, strictly below 30 % → −10 %,
  otherwise unchanged; millime rounding, then `PriceLimits`; reason code and occupancy percent (R6)
- [x] T005 [P] Unit tests `RuleBasedSuggesterTests.cs`: 29 %, 30 %, 50 %, 80 %, 81 % (SC-005), results clamped to the
  absolute range, rounding on odd millimes, unchanged result
- [x] T006 Entity `PriceSuggestion` (`Data/PriceSuggestion.cs`), `DbSet` and mapping in `PaymentsDbContext`
  (data-model.md `payments.PriceSuggestions`: `PriceSuggestion.OldMillimes` and `SuggestedMillimes` with
  `CK` 100–100 000, `Source`, `Confidence`, `Limited`, `ReasonCode`, `OccupancyPercent`, `ReasonFr`, `ReasonEn` (200),
  `InsufficientData`, `AiNote`, `Decision`, `DecidedAt`, `DecidedBy`, the two indexes); migration `AddPriceSuggestions`;
  `SqlServerFixture.ResetAsync` clears the table
- [x] T007 M2 read contract (Baha reviews): `IBookingStatistics`, `BookingStatisticsResult` and `BookingStatistics` in
  `src/Parkiny.Api/Modules/Bookings/Contracts/` as in contracts/services.md (FR-002a: Confirmed and CheckedIn bookings
  clipped to the window, D3; spaces in service and opening hours from `IParkingDirectory`, D4; counts by start; Tunisia
  hours and weekdays; all zero for an unpublished parking), registered in `BookingsModule` with `TryAddScoped`
- [x] T008 [P] Tests `tests/Parkiny.Tests/Unit/Bookings/BookingStatisticsTests.cs` and
  `tests/Parkiny.Tests/Integration/Bookings/BookingStatisticsTests.cs`: Pending, Cancelled and Expired do not count as
  occupied; a booking straddling the window start and the end is clipped (0–100 %); an out-of-service space is out of
  the denominator; per-type, per-hour and per-weekday values on a known set; cancelled and expired shares; an
  unpublished parking gives zeros; the result holds no id, plate or name
  (done: the calculation needs the database, so it is tested in `Integration/Bookings/BookingStatisticsTests.cs`;
  the unit file `Unit/Bookings/BookingStatisticsResultTests.cs` covers the empty result and the numbers-only shape)
- [x] T009 `PricingAiOptions.cs` (section `Pricing:Ai`: `TimeoutSeconds` 18, `MaxConcurrent` 2) and `PricingGate.cs` (one
  run per Owner id, a global cap, lease disposed on leaving; D2), plus `appsettings.json` defaults
- [x] T010 [P] Unit tests `PricingGateTests.cs` (the same Owner twice is refused, a third run beyond the cap is refused, a
  disposed lease frees its place, two Owners run side by side)
- [x] T011 `PricingInput.cs` and `PricingInputBuilder.cs`: build the numbers of contracts/pricing-ai.md from
  `IParkingDirectory.GetSpacesAsync` (spaces in service per type), `RateService.GetAsync` (current rates, ownership,
  types without a rate left out) and `IBookingStatistics` (window `[now − 30 d, now]` from `TimeProvider`); occupancy as
  whole percents
- [x] T012 [P] Unit tests `PricingInputBuilderTests.cs`: types without a rate are left out, percents and weekday order,
  the window uses the clock, and **no personal data** (SC-003): bookings with recognisable names, e-mails and plates are
  put in the fake statistics source and none of those strings is found in the serialised input
  (done: `RateService` is sealed and needs the database, so the file is `Integration/Payments/PricingInputBuilderTests.cs`)
- [x] T013 `PaymentsModule.cs`: register `PricingAiOptions`, `PricingGate`, `PricingInputBuilder` and the rate limit
  `pricing-suggest` (5 per minute per Owner) only; the services and the endpoint mapping are registered in Phase 2
  (T020, T022); the AI uses the existing `IAssistant` without touching M2's `Assistant` files (D1)
- [x] T014 [P] Test infrastructure: `ParkinyApiFactory` gets `PricingTimeoutSeconds` (like `AssistTimeoutSeconds`) and a
  helper `PricingTestData` that sets rates and writes past bookings of known states, types and times for a parking
  (tests may write M2's tables directly; the app never does)
- [x] T015 Checkpoint: build, T003, T005, T008, T010 and T012 in Debug; the M1 and M2 suites still green

---

## Phase 2: User Story 1 - Get an AI price suggestion and decide (P1) 🎯 MVP [PARK-146]

**Goal**: « Suggérer un prix » returns an AI suggestion per type with a rate; the Owner applies (after a confirmation) or
ignores each row; nothing changes a rate by itself.

**Independent Test**: with `FakeAssistant` scripted, press the button, see the rows, apply one and ignore another, and
check the stored rates and the decisions.

- [x] T016 [P] [US1] `PricingPrompt.cs` and the embedded `pricing-prompt.txt` (contracts/pricing-ai.md "What is sent": a
  fixed instruction text, the numbers as one JSON block, the answer format)
- [x] T017 [P] [US1] Unit tests `PricingPromptTests.cs`: the prompt contains the numbers and the type names, and none of
  a parking name, address, id, e-mail or plate (SC-003); the same input gives the same text
- [x] T018 [P] [US1] `PricingAnswerParser.cs` (strict JSON, one fence tolerated, whole-answer rejection rules of
  contracts/pricing-ai.md "What is read", then `PriceLimits` per type)
- [x] T019 [P] [US1] Unit tests `PricingAnswerParserTests.cs`: a valid answer; clamped at +30 % (3.000 for 2.000 → 2.600
  marked `Percent`) and at the absolute range; rejected: not JSON, text around the object, a type missing, repeated or
  unknown, a rate that is a string, zero, negative, with 4 decimals, above 3× or below ⅓ of the current rate, an unknown
  confidence, a missing, empty or 201-character reason; extra fields ignored; confidence case-insensitive
- [x] T020 [US1] `PriceSuggestionService.SuggestAsync` (AI path), in the order of contracts/api.md: ownership and rates
  through `RateService.GetAsync`, `422 no_rate`, the input (an `IBookingStatistics` failure is `503 stats_unavailable`,
  nothing stored), then **the gate, taken only just before the AI call** (the Owner's lease `409 pricing_running`),
  `IAssistant.AskAsync` under the linked 18 s token, the parser, replacement of the parking's undecided rows in one
  serializable transaction, one stored row per type (no prompt, numbers or raw answer stored or logged, FR-004);
  `GetAsync` returns `pending` and the last 20 decided rows; registers `PriceSuggestionService` in `PaymentsModule`
- [x] T021 [US1] `PriceSuggestionService.ApplyAsync` and `IgnoreAsync` (R8, D6): ownership, undecided
  (`already_decided`), the type's current rate equals the row's old rate (`rate_changed`, also when removed), the new
  rate differs (`unchanged`), then `RateService.SaveAsync` for that type and the decision in one transaction on the
  scoped `PaymentsDbContext`; `RateService` is not changed; ignore only records the decision
- [x] T022 [US1] `PriceSuggestionEndpoints.cs`: the four calls of contracts/api.md in the Owner group, rate limit on the
  run, status mapping of the service outcomes (including `stats_unavailable`); mapped from `PaymentsEndpoints` and
  registered there, not in T013
- [x] T023 [US1] Integration tests `tests/Parkiny.Tests/Integration/Payments/PriceSuggestionEndpointsTests.cs` (AI path,
  `FakeAssistant` scripted): the run returns an AI row per type with a rate, **no rate changed** and nothing in the
  fake's `LastPrompt` beyond the numbers; a clamped answer is stored clamped with `Limited`; apply writes the rate **through
  `RateService`** (the `Rates` row changes with `UpdatedBy` and `UpdatedAt`, the types not sent are untouched, an
  existing `BookingCharges` price is unchanged); ignore records the
  decision and changes no rate; `rate_changed` after a hand edit and when the rate was removed; `already_decided` on a
  second apply or ignore; `unchanged`; `no_rate`; a second concurrent **AI** run `pricing_running`; the previous
  undecided rows are replaced and decided ones stay; `IBookingStatistics` failing gives `503 stats_unavailable` and
  stores nothing; **privacy of what is kept (FR-004)**: with a capturing logger and the fake runner, no log line holds
  the prompt, the number block or the raw answer, and the stored rows hold only the validated fields
- [x] T024 [US1] Ownership and access in the same file and in the authorization matrix tests: each of the four calls with
  anonymous (401), a Driver (403), a suspended Owner (403), another Owner (404, for the parking and for a suggestion id),
  the Owner (200); a POST without the CSRF header (403); an archived parking (404); **the rate limit**: a sixth run of
  the same Owner inside a minute is `429` (use the no-AI path so no runner is involved)
- [x] T025 [P] [US1] Client `PaymentsApi.cs`: the four calls; `PriceSuggestions.razor` (button, `aria-live` status,
  rows with current and suggested rate, reason in the page language, confidence Faible / Moyenne / Élevée, badge
  « Proposé par l'IA » with `.ai-suggestion`, « Limité à ±30 % » / « Limité à la plage autorisée », « Appliquer » /
  « Ignorer », the ConfirmDialog with « old → new », the `rate_changed` and `already_decided` messages, a type without a
  rate shown as « Définissez d'abord un tarif » with a link to its field, the button disabled when no type has a rate,
  the calm message for `503 stats_unavailable` and for `409 pricing_running`,
  « Tarif inchangé » without « Appliquer »); hosted by `Rates.razor` under the form; the page refreshes its rate fields
  after an apply
- [x] T026 [P] [US1] FR and EN keys `Pricing_*` for this story in `UiText.resx` and `UiText.en.resx` (plan.md list:
  heading, intro, button, analysing and slow lines, AI badge, current, suggested, confidences, limits, unchanged, no
  rate, apply, ignore, dialog texts, applied, ignored, rate changed, already decided, running, stats unavailable,
  reasons) and the
  styles in `app.css` (row layout, stacked at 360 px)
- [x] T027 [US1] bUnit tests `tests/Parkiny.Tests/Components/Payments/PriceSuggestionsTests.cs`: rows and badge, the
  dialog shows the old and the new rate, cancelling it changes nothing and calls nothing, confirming calls apply and
  refreshes, ignore, the rate-changed message disables « Appliquer », a type without a rate and the disabled button,
  unchanged rows without « Appliquer », the reason follows the language toggle, the « Analyse… » line while waiting, the
  calm line after 5 s (fake timer), the button disabled while waiting, the line saying nothing is applied until you
  decide (FR-014), and the `stats_unavailable` and `pricing_running` messages
- [x] T028 [US1] Checkpoint: T017, T019, T023, T024 and T027 in Debug; the M3 (005) suite still green

---

## Phase 3: User Story 2 - Automatic suggestion when the AI cannot answer (P1) [PARK-147]

**Goal**: whatever goes wrong with the AI (off, busy, slow, failing, rejected), the same screen shows the rule-based
suggestion labelled « Suggestion automatique (sans IA) », with the same apply and ignore flow.

**Independent Test**: script the fake runner to fail, to time out and to answer invalid text; each time the automatic rows
appear and apply and ignore work.

- [x] T029 [US2] `PriceSuggestionService.SuggestAsync` failure paths: `IAssistant.IsAvailable` false → `ai_off`; a refused
  gate cap (the gate is taken just before the AI call, after the insufficient-data and `ai_off` checks) → `ai_busy`; the linked token cancelled by the 18 s limit (and not by the client) → `ai_timeout`;
  `AssistantUnavailableException` or a parser rejection → `ai_failed`; each stores `Rules` rows from `RuleBasedSuggester`
  with the `AiNote`, never a mix of AI and rules; only the client leaving cancels the request
- [x] T030 [US2] Integration tests (same file as T023, or `PriceSuggestionFallbackTests.cs`) with `FakeAssistant`:
  `Fails` gives `ai_failed`; `Delay` beyond `PricingTimeoutSeconds` (a short value set by the factory) gives `ai_timeout`
  within the limit; invalid answers (not JSON, a type missing, a negative rate, a rate 4× the current one) give
  `ai_failed` with every row automatic; `IsAvailable = false` gives `ai_off` and the fake's `Calls` stays 0; a busy gate
  gives `ai_busy`; occupancy 85 % → +10 %, 25 % → −10 %, 50 % unchanged on seeded bookings; thresholds exactly at 80 %
  and 30 % unchanged; a result outside the range is clamped; the automatic rows are applied and ignored through the same
  calls and the apply goes through `RateService`
- [x] T031 [P] [US2] Client: badge « Suggestion automatique (sans IA) » (`.badge-auto`), the note lines for `ai_off`,
  `ai_busy`, `ai_timeout` and `ai_failed`, the rule reasons rendered from `Pricing_Reason_*` with the occupancy
  percent, no confidence column for automatic rows; keys `Pricing_Note*`, `Pricing_BadgeAuto`, `Pricing_Reason_*` in both
  resource files
- [x] T032 [US2] bUnit tests: each `aiNote` shows its line and the automatic badge, the apply and ignore flow is the same
  as for an AI row, no row mixes both badges
- [x] T033 [US2] Checkpoint: T030 and T032 in Debug; the whole pricing test set from Phases 1 and 2 still green

---

## Phase 4: User Story 3 - Not enough data (P2) [PARK-148]

**Goal**: under 10 bookings in 30 days the AI is not called; the Owner is told and sees only the automatic rows.

**Independent Test**: 9 bookings → notice and automatic rows, the fake never called; 10 → the AI is called.

- [x] T034 [US3] `SuggestAsync`: fewer than `PricingRules.MinBookings` bookings (any state, by start, from
  `IBookingStatistics`) → `Rules` rows, `InsufficientData = true`, `aiNote = insufficient_data`, **no gate taken** and no call
  to the runner; zero bookings gives occupancy 0 % (−10 %) with the same notice; an unpublished parking is the same case
- [x] T035 [US3] Integration tests: 9 bookings (the fake's `Calls` is 0, the notice flag and automatic rows), exactly 10
  (the AI is called), 0 bookings, cancelled and expired bookings counting toward the 10, **an unpublished parking**
  (notice and automatic rows with 0 %, the fake's `Calls` is 0) and two simultaneous no-AI presses (neither is refused,
  one set of rows remains)
- [x] T036 [P] [US3] Client notice « Pas assez de réservations (moins de 10 sur 30 jours)… » and keys
  `Pricing_NoteInsufficient` in both resource files; bUnit test of the notice with only automatic rows
- [x] T037 [US3] Checkpoint: T035 and T036's test in Debug

---

## Phase 5: User Story 4 - History of suggestions (P2) [PARK-149]

**Goal**: a small list of decided suggestions on the Tarifs page.

**Independent Test**: apply one suggestion and ignore another; both appear with the right decision, newest first.

- [x] T038 [US4] History in `PriceSuggestions.razor` (date, type, old rate, suggested rate, source « IA » or
  « Automatique », decision « Appliquée » or « Ignorée »; a table on desktop, stacked cards at 360 px; an empty-line
  message); keys `Pricing_History*`, `Pricing_Col_*`, `Pricing_Source_*`, `Pricing_DecisionApplied`, `Pricing_DecisionIgnored` in
  both resource files (`Pricing_Applied` and `Pricing_Ignored` stay the status sentences after a decision)
- [x] T039 [US4] Tests: integration (the history returns decided rows only, newest first, at most 20, nothing of the data sent,
  another Owner gets `404`) and bUnit (both decisions listed after apply and ignore, the empty message, undecided rows
  absent from the list)

---

## Phase 6: User Story 5 - Demo data (P3) [PARK-150]

**Goal**: a Development-only command that fills one parking with labelled sample bookings so the feature can be shown.

**Independent Test**: run it in Development: the parking has 10+ bookings with a visible pattern; a second run adds nothing;
any other environment refuses.

- [x] T040 [US5] M2 seeding contract (Baha reviews): `IDemoBookingSeeder`, `DemoSeedResult` and `DemoBookingSeeder` in
  `src/Parkiny.Api/Modules/Bookings/Contracts/` as in contracts/services.md (plate `DEMO-nnnn`, the fixed demo driver id
  with no user row, past Confirmed or CheckedIn rows with about 8 % Cancelled and 4 % Expired, busy weekday mornings and
  Friday evenings, quiet nights, deterministic from the parking id, previous demo rows of that parking deleted first, real
  bookings never touched, refuses outside `IHostEnvironment.IsDevelopment()` or for an unpublished parking or one
  without spaces); registered in `BookingsModule`
- [x] T041 [P] [US5] Tests `tests/Parkiny.Tests/Integration/Bookings/DemoSeederTests.cs`: rows are labelled, a second run
  gives the same rows (no duplicates), real bookings are untouched, the pattern gives a Standard occupancy above 80 % at
  peak hours and under 30 % at night, the suggestion endpoint then returns rows (more than 10 bookings), and the seeder
  throws outside Development and for an unpublished parking
- [x] T042 [US5] `src/Parkiny.Api/Modules/Payments/Pricing/Demo/PricingDemoCommand.cs` and `Program.cs` (D5): when the first
  argument is `seed-pricing-demo` with a parking id, build the host, refuse unless Development (non-zero exit, clear
  message, nothing changed), call `IDemoBookingSeeder` and exit without serving; no other argument or environment runs it
- [x] T043 [P] [US5] Tests `PricingDemoCommandTests.cs`: a bad or missing id and a non-Development environment refuse and
  leave the database unchanged; starting the host without the argument creates no demo row (it never runs automatically)

---

## Phase 7: Polish & Cross-Cutting [PARK-151]

- [ ] T044 [P] README « Tarification IA (008) »: what the button does, the human-validated rule, `Assistant:Provider` and
  `Pricing:Ai`, **the `claude -p` lock-down** as for 003 and 007 (no tools, no MCP servers, project settings only, no
  saved session, prompt on stdin, empty temp folder, 18 s limit, one request per Owner, at most 2 at once, numbers only,
  nothing logged or stored of the data sent), the automatic fallback, and **the Development-only seeding command**
  (`dotnet run --project src/Parkiny.Api -- seed-pricing-demo <parkingId>`: never run automatically, refuses outside
  Development, labelled `DEMO-nnnn` bookings, safe to re-run)
- [ ] T045 [P] `specs/design/design.md`: the « Suggérer un prix » panel (row layout, AI badge versus automatic badge,
  dialog, history, 360 px)
- [ ] T046 [P] Authorization matrix and CSRF theory tests list the four new calls; key-parity tests pass for every
  `Pricing_*` key (FR and EN); no hard-coded text in the new component
- [ ] T047 [P] `specs/008-pricing-ai/validation.md`: Med's browser checks (the quickstart scenarios at 1536 × 730 and 360 px,
  FR and EN, with the real CLI and with `Assistant:Provider` = `None`)
- [ ] T048 Full Debug run: the M1, M2 and M3 (005) suites, 003 and 007 and the new tests all pass; no change in M1, and in
  M2 only the two interfaces, their implementations and tests; note the counts in validation.md
- [ ] T049 Hand over: list the M2 files for Baha Eddine Trabelsi's review (`IBookingStatistics`, `BookingStatistics`,
  `IDemoBookingSeeder`, `DemoBookingSeeder`, their registration and tests) in validation.md; the Release run and the
  merge are not part of this list

---

## Dependencies & Execution Order

- Phase 1 blocks everything. T002 → T003 and T004 → T005; T006 before T020; T007 → T008 and T011; T009 → T010; T011 → T012.
- US1 (Phase 2) before US2 (its failure paths are in the same service) and before US3 (the threshold sits in
  `SuggestAsync`). US4's list needs the decisions of US1. US5 needs only Phase 1 (T007) and the endpoint of US1 to be shown
  end to end.
- Within US1: T016 and T018 in parallel → T020 → T021 → T022 → T023, T024; the client tasks T025 and T026 can start once
  T022's DTOs (T001) exist.
- Polish last; T048 after everything.

## Parallel examples

- Phase 1: T001, T002, T004 (and their tests T003, T005) together, then T006, T007, T009.
- US1: T016 + T018 (and T017 + T019), then T025 + T026 while T023 and T024 are written.
- US5 (T040 to T043) can run next to US3 and US4 once Phase 2 is done.

## Implementation Strategy

1. **MVP** = Phases 1 and 2 with Phase 3: a suggestion that always answers (AI or automatic), applied or ignored by the
   Owner. Phase 4 and 5 add the notice and the history; Phase 6 the demo data.
2. One worker prompt per phase, ending with the Debug tests and a commit (stage `implement`; fixes found while testing
   are their own prompts with stage `bug`).
3. Every phase leaves the M1, M2 and M3 (005) suites green.
