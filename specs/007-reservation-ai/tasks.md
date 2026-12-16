---

description: "Task list for M2 AI search assistant"
---

# Tasks: M2 AI search assistant (natural language, voice, recommendation)

**Input**: Design documents from `/specs/007-reservation-ai/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/api.md](contracts/api.md),
[contracts/assistant.md](contracts/assistant.md), [quickstart.md](quickstart.md)

**Tests**: Included (constitution V: unit tests for business logic, an integration test for every endpoint
including its authorization).

**Organization**: grouped by user story (spec.md US1–US3).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on unfinished tasks)
- Paths follow plan.md; `R1`–`R12` refer to research.md
- Owner: Baha Eddine Trabelsi (M2). All code is in M2's folders; no M1 or core change
- Jira: Epic PARK-129 "007 M2 AI search assistant" with one Story per phase (Setup & Foundation, US1, US2, US3, Polish), each holding its
  tasks as a checklist; keys on the phase headers. Backlog Story PARK-128 is superseded by this Epic: moved under PARK-129 with a comment; a human closes it (P-0108)

---

## Phase 1: Setup & Foundation [PARK-130]

**Purpose**: the assistant seam, its options and gate, the shared DTOs and codes, the test fake

- [x] T001 [P] Add `AssistRequest`, `AssistInfo`, `AssistPlace`, `AssistSuggestion`, `Recommendation`, the hint
  codes and reason codes in `src/Parkiny.Shared/Bookings/AssistDtos.cs` (data-model.md
  `AssistRequest.sentence`, `AssistSuggestion.*`, `AssistInfo.available`), and `assist_running`,
  `assist_not_understood`, `assist_unavailable`, `assist_timeout` in `BookingProblemTypes`
- [x] T002 [P] Add `AssistantOptions` (section `Assistant`), `IAssistant`, `AssistantUnavailableException`,
  `UnavailableAssistant` and `AssistGate` (one per Driver, global cap) in
  `src/Parkiny.Api/Modules/Bookings/Assistant/` (contracts/assistant.md, R3)
- [x] T003 Register them in `BookingsModule` (Provider `None` → `UnavailableAssistant`, `ClaudeCli` →
  `ClaudeCliAssistant`), rate limit `bookings-assist` (10/min/Driver), and `"Assistant"` defaults in
  `src/Parkiny.Api/appsettings.json`
- [x] T004 [P] Test fake `tests/Parkiny.Tests/Integration/Bookings/FakeAssistant.cs` registered by
  `ParkinyApiFactory` (contracts/assistant.md "Test fake"); `AssistGate` unit tests

**Checkpoint**: the seam exists, off by default; nothing visible yet.

---

## Phase 2: User Story 1 - Describe the search in a sentence (P1) 🎯 MVP [PARK-131]

**Goal**: a sentence fills 004's form (fields or hints); the Driver searches.

**Independent Test**: with the fake assistant, analyse a sentence; each field is filled or hinted; search.

### Server

- [x] T005 [P] [US1] `SentenceMask` (emails, phones, plates → « … », R5) with unit tests in
  `tests/Parkiny.Tests/Unit/Bookings/AssistantTextTests.cs`
- [x] T006 [P] [US1] `assistant-prompt.txt` (embedded resource) and `AssistantPrompt.Build(sentence, today)`
  (weekday, date, sentence last, control characters → spaces) with unit tests (no personal data, one
  sentence line) in `AssistantTextTests.cs`
- [x] T007 [P] [US1] `AssistantAnswerParser` (CLI wrapper → `AssistantUnavailableException`; model JSON read per
  field, data-model.md `AssistantAnswer.*`) with unit tests `AssistantAnswerParserTests.cs`
- [x] T008 [P] [US1] `DayResolver` (clarification 1, R6) and `AssistSlotBuilder` (rounding, duration, next-day
  end, no-day rule, 004 limits as hints) with unit tests `AssistSlotTests.cs`
- [x] T009 [P] [US1] `PlaceMatcher` (R7) with unit tests `PlaceMatcherTests.cs`
- [x] T010 [US1] `ClaudeCliAssistant` (contracts/assistant.md: `ArgumentList`, prompt on stdin, temp folder,
  kill on timeout) with an argument test and the security-pass checks (no shell, no prompt argument)
- [x] T011 [US1] `AssistantService` (mask → prompt → assistant → parse → day/slot/place → suggestion or not
  understood) in `src/Parkiny.Api/Modules/Bookings/Assistant/AssistantService.cs`
- [x] T012 [US1] `AssistEndpoints` `GET`/`POST /api/bookings/assist` (contracts/api.md statuses, 18 s limit,
  gate, rate limit) mapped in the Driver group
- [x] T013 [US1] Integration tests `tests/Parkiny.Tests/Integration/Bookings/AssistEndpointsTests.cs`: fill,
  hints, myPosition, not understood 422, unavailable 503 (off, failure), timeout 504, running 409,
  validation 400, masked text reaches the assistant, a bad or hostile answer never creates a booking;
  add both endpoints to `BookingsAuthorizationTests` and the endpoint count in `SecurityPassTests`
- [x] T014 [US1] Fixtures `tests/Parkiny.Tests/Unit/Bookings/Fixtures/assistant/<id>.out` (hand-written, marked) for the 16
  sentences of `eval/sentences.json`, and `AssistantFixtureTests.cs` measuring SC-001 through parser +
  rules (+ the 16 expected results). Done with hand-written fixtures, replaced in P-0113 by Med's real run of
  `tools/assistant-eval.ps1` (see validation.md)
- [x] T015 [P] [US1] `tools/assistant-eval.ps1` (R12): the app's prompt file and flags, prompt on stdin,
  fixed day, outputs and summary under `specs/007-reservation-ai/eval/runs/<stamp>/`

### Client

- [x] T016 [US1] `BookingsApi.AssistInfoAsync` / `AssistAsync`; `SlotChoice.Apply(...)`
- [x] T017 [US1] `Components/AssistantBox.razor`: input (300), « Analyser », « Analyse… », calm line at 5 s,
  stop at 20 s, messages per problem, read-only when off
- [x] T018 [US1] `Search.razor`: the box above the form; « Place PMR » checkbox and « Véhicule » select
  (clarification 5) kept in the URL; apply a suggestion (place → parking position or « Ma position »;
  empty fields with hints; vehicle by type with its hint); « Rechercher » asks to complete marked fields
- [x] T019 [US1] `ParkingBooking.razor`: read `pmr` and `vehicleId` from the URL; « Retour » keeps them
- [x] T020 [US1] FR/EN texts in `UiText.resx` / `UiText.en.resx`; styles in `wwwroot/css/app.css`
- [x] T021 [US1] bUnit `tests/Parkiny.Tests/Components/Bookings/AssistantBoxTests.cs`: a sentence fills the
  form and hints; 503 shows the message and the form still searches; off → read-only; PMR / vehicle carried
  to the parking page

**Checkpoint**: US1 works with the fake and with the real CLI.

---

## Phase 3: User Story 2 - Say it instead of typing (P2) [PARK-132]

**Goal**: dictate the sentence with the browser's speech service.

**Independent Test**: Chrome/Edge: dictate, edit, analyse; Firefox: no button.

- [x] T022 [P] [US2] `src/Parkiny.Client/wwwroot/js/speech.js` (R9): `isSupported`, `start(lang, dotNet)` with
  interim results, `stop`, errors
- [x] T023 [US2] Microphone button in `AssistantBox.razor` (fr-FR / en-US from the culture, pressed state,
  transcript in the box while listening, hidden when unsupported or refused with one line), privacy line
  « La voix est transcrite par le service vocal de votre navigateur (Google ou Microsoft). »
- [x] T024 [US2] bUnit tests in `AssistantBoxTests.cs`: hidden when unsupported, shown with the privacy line
  when supported, transcript fills the box, refusal hides the button

**Checkpoint**: voice works where the browser supports it.

---

## Phase 4: User Story 3 - See which result is recommended (P2) [PARK-133]

**Goal**: one « Recommandé » badge with a data-based reason.

**Independent Test**: seed parkings at known distances and free counts; search; check badge and reason.

- [x] T025 [P] [US3] `RecommendationRules.Pick` (clarification 4, R11) with unit tests
  `tests/Parkiny.Tests/Unit/Bookings/RecommendationRulesTests.cs`
- [x] T026 [US3] `SearchService` / `SearchEndpoints`: `pmr` parameter, `FreePmrSpaces`, `Recommended`
  (data-model.md "Search changes"); integration tests in `SearchEndpointsTests.cs`
- [x] T027 [US3] Badge « Recommandé » and the reason line in `Search.razor` (FR/EN, styles); bUnit test
- [x] T028 [US3] Update 004's `contracts/api.md` search section with the new parameter and fields

**Checkpoint**: all three stories work.

---

## Phase 5: Polish & Cross-Cutting [PARK-134]

- [x] T029 README section « Assistant de recherche (007) » (setup, privacy, fallback, evaluation, known limits)
- [x] T030 `specs/design/design.md`: the assistant box, microphone and « Recommandé » badge
- [x] T031 Full test run in Release (default + `Category=Slow`); fix failures
- [x] T032 Responsive check of the box, form fields, hints and badge at 1536 × 730 and 360 px (CSS review;
  Med's browser check in quickstart.md scenario 10). CSS reviewed; the browser check waits for Med
- [x] T033 `validation.md`: what was tested automatically, what Med checks in the browser, decisions for Baha

---

## Dependencies & Execution Order

- Phase 1 → Phase 2 (US1) → Phase 3 (US2, needs the box) ; Phase 4 (US3) needs only Phase 1 and can run
  beside US1 → Polish.
- Within US1: T005–T009 in parallel → T010–T012 → T013–T014; client T016 → T017 → T018–T021.

## Implementation Strategy

MVP = Phase 1 + US1 (sentence → form with fallback). Then US3 (data only) and US2 (browser only).
