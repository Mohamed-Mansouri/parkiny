# Feature Specification: M3 AI price suggestion (Tarification IA)

**Feature Branch**: `008-pricing-ai`

**Created**: 2026-12-17

**Status**: Draft

**Owner**: Mohamed Chaouachi (M3 Paiement & Tarification)

**Input**: User description (Med, P-0140): "The AI proposes, the human validates, for prices. On the Owner's
« Tarifs » page (005), a « Suggérer un prix » button per parking; it never changes a rate by itself. The input is
aggregated numbers only (no names, e-mails, plates or user ids): for the parking, the space count per type
(Standard / PMR / Électrique), the current hourly rate per type and, from the last 30 days of bookings (read
through an M2 interface, not M2's tables), the occupancy rate per type, the occupancy by hour of day and by
weekday, the number of bookings and the share of cancelled and expired bookings. The output is validated
strictly: for each space type a suggested hourly rate in TND (3 decimals), a short reason in French (and
English) and a confidence (Faible / Moyenne / Élevée), clamped to ±30 % of the current rate and to a sane
minimum and maximum; invalid or out-of-range output is rejected and counts as a failure. `claude -p` is called
and locked down exactly like 003 and 007 (no tools, text through stdin, temp folder, timeouts, one request at a
time per user, at most 2 concurrent), reusing the existing runner and its fake; the data sent is never logged
or recorded beyond the aggregate numbers. Mandatory non-AI fallback when Claude is unavailable, times out or
returns invalid output: a rule-based suggestion labelled « Suggestion automatique (sans IA) » (occupancy above
80 % → +10 %, below 30 % → −10 %, otherwise unchanged), same screen and same accept/ignore flow. For each type
the Owner can « Appliquer » (through the same M3 rates service as manual edits; existing bookings keep their
price; a ConfirmDialog shows the old and the new rate) or « Ignorer ». Fewer than 10 bookings in 30 days: say
so and show only the clearly marked fallback. A small history of past suggestions (date, type, old rate,
suggested rate, source IA or automatique, decision Appliquée or Ignorée) on the Tarifs page. A
Development-only seeding command (never run automatically) creates clearly labelled sample past bookings for
one demo parking, documented in the README. FR/EN, desktop-first, responsive at 360 px, per design.md, with
the AI badge style of 003 and 007 (« Proposé par l'IA » versus « Suggestion automatique »)."

## Context

- This is M3's AI feature (constitution IV), after 005 as 003 follows 002 and 007 follows 004. It replaces
  nothing: manual rate editing on « Tarifs » (005 FR-001–FR-006) stays the way to set a price and is also the
  non-AI path for the task.
- The AI only **suggests numbers**. Nothing is saved, applied or shown to anyone but the parking's Owner until
  the Owner presses « Appliquer » and confirms. « Ignorer » changes nothing.
- The AI runs as in 003 and 007: the developer's own signed-in Claude Code CLI (`claude -p`), no tools, no MCP
  servers, no saved session, text on stdin, in an empty temp folder, killed at a time limit. The existing runner
  (007's `IAssistant` / `ClaudeCliAssistant`, with its scripted `FakeAssistant` for tests) is reused; 008 adds no
  second way of starting `claude`. It is off by default; the screen then shows the automatic suggestion.
- Rates are per space type and parking, in millimes, between 0.100 and 100.000 TND (005 FR-002). A type with
  no rate has nothing to compare with: it gets no suggestion (see Edge Cases).
- M3 never reads M2's tables (constitution I): the booking statistics come through `IBookingStatistics`, a
  read contract in M2's `Contracts` folder, and the space counts through M1's existing parking directory. The
  demo seeding writes bookings, so it goes through `IDemoBookingSeeder`, also in M2's `Contracts` folder.
  008 adds both interfaces and their M2-side implementations; M3 calls only the interfaces (see Clarifications).
- UI follows `specs/design/design.md`, FR (default) and EN from the resource files; the API returns codes.

## Clarifications

### Session 2026-12-17

- Q: Who adds the M2 read contract for the 30-day booking aggregates and the M2 helper that creates the demo
  bookings, and where does that code live? → A: Option A (Med, P-0142): 008 adds both to M2's `Contracts`
  folder, each behind a small interface: `IBookingStatistics` (read-only aggregates of the last 30 days) and
  `IDemoBookingSeeder` (labelled sample bookings, Development only). M3 calls only the interfaces.
  **Review point**: Baha Eddine Trabelsi (M2 owner) reviews this M2 part (the two interfaces, their
  implementations and tests) before 008 is merged.
- Q: When the AI suggests a rate beyond ±30 % of the current rate, should the page clamp it and keep it as an
  AI suggestion, or reject the whole answer? → A: Option A (Med, P-0143): clamp to ±30 % and to
  0.100–100.000 TND, mark the row « Limité à ±30 % », and keep « Proposé par l'IA ». Reject the whole answer
  only if a rate is not a positive number or is more than 3 times or less than a third of the current rate;
  the automatic suggestion is then shown.
- Q: Which bookings count as "occupied" when the occupancy rate is computed, and over which hours? → A: Option A
  (Med, P-0144): occupancy is the booked space-hours of bookings that took place or are confirmed (not
  cancelled, not expired) divided by the available space-hours (spaces of the type × the parking's opening
  hours) over the last 30 days; hour-of-day and weekday occupancy use the same rule for the whole parking.
- Q: When a space type in the parking has no current rate, should « Suggérer un prix » still produce a
  suggestion for it? → A: Option A (Med, P-0145): no suggestion for that type. Its row says « Définissez
  d'abord un tarif » and points to the rate field; the other types still get theirs; if no type has a rate the
  button is disabled with that hint.
- Q: If the Owner changes a rate by hand after a suggestion was made and then presses « Appliquer » on the
  older suggestion, what happens? → A: Option A (Med, P-0146): refused with `409 rate_changed`. The row says
  « Le tarif a changé depuis la suggestion : demandez-en une nouvelle » and « Appliquer » is disabled for it.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Get an AI price suggestion and decide (Priority: P1)

An Owner opens « Tarifs » for a parking with a few weeks of bookings and presses « Suggérer un prix ». After a few
seconds a panel shows, per space type, the current rate, a suggested rate, a short reason, a confidence and
the badge « Proposé par l'IA ». The Owner reads the Standard suggestion (+8 %), presses « Appliquer »,
sees the old and the new rate in a confirmation, confirms, and the rate on the page changes. For the PMR
suggestion the Owner presses « Ignorer » and nothing changes.

**Why this priority**: it is the whole feature: AI proposes, the human validates.

**Independent Test**: with the fake runner scripted to answer, press the button, check each type's row, apply
one and ignore another, and check the stored rates and the history.

**Acceptance Scenarios**:

1. **Given** a parking with Standard at 2.000 TND and 40 bookings in the last 30 days, **When** the Owner
   presses « Suggérer un prix », **Then** the screen shows « Analyse… », then one row per space type present
   with a rate to compare with, each with the suggested rate (3 decimals), the reason in the page language,
   the confidence and « Proposé par l'IA »; no rate has changed.
2. **Given** a suggestion of 2.160 TND for Standard, **When** the Owner presses « Appliquer », **Then** a
   confirmation shows « 2.000 TND → 2.160 TND »; on « Confirmer » the Standard rate becomes 2.160 TND through
   the rates service, the row shows « Appliquée », and bookings made before keep their price.
3. **Given** a suggestion, **When** the Owner presses « Ignorer », **Then** the rate is unchanged and the row
   shows « Ignorée ».
4. **Given** the confirmation dialog, **When** the Owner cancels it, **Then** nothing changes and the row can
   still be applied or ignored.
5. **Given** the AI suggests 3.000 TND for a rate of 2.000 TND (+50 %), **Then** the row shows 2.600 TND
   (the ±30 % limit, also clamped to 0.100–100.000 TND), says « Limité à ±30 % », keeps « Proposé par l'IA »
   and its reason, and can be applied or ignored.
5a. **Given** the AI suggests a rate that is not a positive number, or more than 3 times or less than a third
   of the current rate (e.g. 7.000 for 2.000, or 0.500), **Then** the whole answer is rejected and the
   automatic suggestion is shown for every type (US2).
6. **Given** a parking that is not the Owner's (or an archived one), **When** the suggestion or its decision is
   requested, **Then** it looks as if the parking did not exist (`404`); a suspended Owner is refused with `403`
   and an anonymous caller with `401`.
6a. **Given** a parking with a Standard rate and a PMR type that has no rate, **When** the Owner presses the
   button, **Then** Standard gets a suggestion and PMR shows « Définissez d'abord un tarif » with a link to its
   rate field; if neither has a rate the button is disabled with that hint.
6b. **Given** a suggestion made from 2.000 TND and the Owner has since set the rate to 2.300 TND by hand,
   **When** the Owner presses « Appliquer » on it, **Then** the answer is `409 rate_changed`, the rate stays
   2.300 TND, the row says « Le tarif a changé depuis la suggestion : demandez-en une nouvelle » and
   « Appliquer » is disabled for that row.
7. **Given** an AI run in progress for the same Owner, **When** a second one is asked, **Then** it is refused
   (`409 pricing_running`); the button is disabled while waiting. Requests that need no AI call (not enough
   data, AI off) are not refused.

---

### User Story 2 - Automatic suggestion when the AI cannot answer (Priority: P1)

Claude is not installed, times out, or answers something unusable. The same screen shows, per type, a
suggestion computed by simple rules, with the badge « Suggestion automatique (sans IA) » and a calm line saying
the AI was not available. The Owner applies or ignores it exactly as in US1.

**Why this priority**: constitution IV makes the fallback mandatory; the feature must work with the AI off.

**Independent Test**: script the fake runner to fail, to time out and to answer invalid text; each time the
rule-based rows appear and apply/ignore work.

**Acceptance Scenarios**:

1. **Given** Standard occupancy of 85 % over 30 days and a rate of 2.000 TND, **When** the AI is unavailable,
   **Then** the suggestion is 2.200 TND (+10 %), with a reason that says the occupancy is above 80 %.
2. **Given** an occupancy of 25 %, **Then** the suggestion is −10 %; at 50 % it is the current rate and the row
   says « Tarif inchangé » with « Appliquer » disabled.
3. **Given** exactly 80 % or exactly 30 %, **Then** the rate is unchanged (the thresholds are strict).
4. **Given** the AI times out, fails to start, exits with an error, or answers text that is not the expected
   JSON, **Then** the automatic suggestion is shown, labelled « Suggestion automatique (sans IA) », within the
   time limit; no half-AI, half-rules mix.
5. **Given** the AI is switched off in the configuration, **Then** the button still works and returns the
   automatic suggestion at once, with a line saying the AI is off.
6. **Given** the result of the rules is outside 0.100–100.000 TND, **Then** it is clamped like an AI value.

---

### User Story 3 - Not enough data (Priority: P2)

For a new parking with fewer than 10 bookings in the last 30 days the Owner presses « Suggérer un prix » and
sees « Pas assez de réservations (moins de 10 sur 30 jours) pour une suggestion fiable » and only the
automatic suggestion, clearly marked; the AI is not called.

**Independent Test**: seed 9 bookings → only the fallback and the notice; 10 bookings → the AI is called.

**Acceptance Scenarios**:

1. **Given** 9 bookings in the last 30 days, **Then** the AI is not called, the notice is shown and the rows
   are « Suggestion automatique (sans IA) ».
2. **Given** exactly 10, **Then** the AI is called.
3. **Given** no booking at all, **Then** the rules see an occupancy of 0 % (−10 % suggested), shown with the
   same notice.

---

### User Story 4 - History of suggestions (Priority: P2)

Below the rates, a small list shows past suggestions of that parking: date, space type, old rate, suggested
rate, source (« IA » or « Automatique ») and decision (« Appliquée » or « Ignorée »), newest first.

**Independent Test**: apply one suggestion and ignore another; both appear with the right decision.

**Acceptance Scenarios**:

1. **Given** decided suggestions, **Then** each shows its date, type, old rate, suggested rate, source and
   decision; nothing from the data sent to the AI is shown.
2. **Given** a suggestion never decided, **Then** it is not in the list (it has no decision yet).
3. **Given** another Owner's parking, **Then** the history is not reachable (`404`).
4. **Given** no decided suggestion, **Then** the list says so in one line.

---

### User Story 5 - Demo data (Priority: P3)

A developer runs a seeding command in Development against one demo parking: it adds clearly labelled sample
past bookings (about 30 days, busy on weekday mornings and Friday evenings, quiet at night) so the
suggestion can be shown with realistic occupancy. The command is never run automatically and refuses to run
in any other environment.

**Independent Test**: run it in Development: the parking has more than 10 bookings with a visible pattern;
running it again adds nothing; in a Production configuration it refuses.

**Acceptance Scenarios**:

1. **Given** the Development environment and an existing parking, **When** the command is run with its id,
   **Then** sample bookings labelled as demo data are created for it through M2, and the suggestion works.
2. **Given** a second run, **Then** no duplicates are made.
3. **Given** any other environment, or no parking id, **Then** it refuses with a clear message and changes
   nothing.
4. **Given** normal start-up of the API in any environment, **Then** the command does not run.

### Edge Cases

- A space type with no current rate: no suggestion for it, from the AI or the rules, and it is left out of the
  input; its row says « Définissez d'abord un tarif » and points to its rate field. The other types still get
  theirs. A parking with no rate at all: the button is disabled with that hint.
- A type with no spaces in the parking is not shown (as on « Tarifs »).
- A parking that is not published (a draft) has no published spaces and no bookings: it is treated as not enough
  data (the notice of US3 is shown and only the automatic rows, computed with an occupancy of 0 %); the AI is
  not called.
- The Owner changes a rate by hand after a suggestion was made: applying that suggestion is refused with
  `409 rate_changed`; the row says « Le tarif a changé depuis la suggestion : demandez-en une nouvelle » and
  « Appliquer » is disabled for it (« Ignorer » still works and records the decision). Nothing is written.
  The same happens if the rate was changed in another tab, or removed.
- The AI answer is not JSON, misses a type, names a type the parking has not, repeats a type, has a rate that
  is not a number, zero, negative, or more than three times / less than a third of the current rate, has more
  than 3 decimals, an unknown confidence, or an empty or over-long reason: the whole answer is rejected and the
  automatic suggestion is shown (one failure, no partial use).
- A rate beyond ±30 % or outside 0.100–100.000 TND that is otherwise valid (a positive number within 3× and
  ⅓ of the current rate) is clamped, marked « Limité à ±30 % » (or « Limité à la plage autorisée » when only
  the absolute range cut it), and stays « Proposé par l'IA »; it is not rejected.
- The suggested rate equals the current one (AI or rules): « Tarif inchangé », no « Appliquer »; « Ignorer »
  still records it.
- The Owner presses the button again: the previous undecided suggestions of that parking are replaced; decided
  ones stay in the history.
- The Owner leaves the page with undecided rows: nothing is applied; asking again produces new ones.
- The Owner's session ends or the role is lost while waiting: the answer is discarded (`401`/`403`/`404` as
  usual) and nothing is stored.
- Two Owners (or one in two tabs) ask at the same time: each Owner's request is independent; the same Owner
  gets `409 pricing_running` for the second **AI** run (a request that needs no AI call is never refused).
- The server already runs the maximum number of AI runs for pricing (2): this is not an error; the request
  answers `200` with the automatic suggestion and `aiNote = ai_busy`, and the page shows a line saying the AI
  is busy.
- The bookings read contract is down or errors: the request fails with `503 stats_unavailable` and the page
  shows a calm message (no automatic suggestion is possible without the numbers); nothing is stored.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The Owner's « Tarifs » page MUST show, for each of the Owner's parkings, a « Suggérer un prix »
  button. Pressing it MUST NOT change any rate. A parking whose types have no rate at all MUST have the
  button disabled with the hint « Définissez d'abord un tarif ».
- **FR-002**: The input of a suggestion MUST be aggregated numbers only, built by the API for one parking:
  the number of spaces in service per type (Standard, PMR, Électrique), the current hourly rate per type, and from the
  last 30 days of bookings: the occupancy rate per type, the occupancy by hour of day (24 values) and by
  weekday (7 values) for the parking, the number of bookings, and the share of cancelled and of expired
  bookings. It MUST NOT contain a name, an e-mail address, a plate, a user id, a booking id or a parking name
  or address. Occupancy MUST be computed as in FR-002a.
- **FR-002a**: **Occupancy** over the last 30 days (Tunisia time, the window ending now) is the booked space-hours of
  bookings that took place or are confirmed (not cancelled, not expired) divided by the available space-hours,
  that is the spaces **in service** of the type × the parking's opening hours in the period. A booking that
  straddles the edge of the window counts for its hours inside it only (clipped), so occupancy stays between 0
  and 100 %; out-of-service spaces are left out of the available space-hours, as in the search. The occupancy by hour of day and by weekday uses the same
  rule for the whole parking (all types together). A booking still waiting for payment does not count. The
  number of bookings and the shares of cancelled and expired bookings are taken over all bookings **starting**
  in the period, whatever their state. `IBookingStatistics` returns these figures.
- **FR-003**: The booking figures MUST be read through `IBookingStatistics` (read-only, in M2's `Contracts`
  folder, constitution I) and never from M2's tables; the space counts through M1's parking directory. The
  interface returns aggregates only (no booking, user or plate data). It is added by 008, with its M2-side
  implementation and tests, and reviewed by M2's owner.
- **FR-004**: The AI MUST be called like 003 and 007: the existing runner, `claude -p` with no tools, no MCP
  servers, project settings only, no saved session, a fixed prompt with the numbers as text on stdin, in an
  empty temp folder removed afterwards, killed at the server's time limit; one AI run at a time per Owner and
  at most 2 pricing runs at once on the server (007's assistant has its own cap). The prompt, the numbers sent and the raw answer MUST NOT be logged
  or stored; only the validated suggestion is.
- **FR-005**: The answer MUST be read strictly as JSON with, for each space type of the parking that has a current rate, a suggested
  hourly rate in TND with at most 3 decimals, a reason in French, a reason in English (each 1–200
  characters) and a confidence among Faible, Moyenne, Élevée (low, medium, high). Anything else (extra or
  missing type, wrong kinds, a rate that is not a positive number or is more than three times or less than a
  third of the current rate, unknown confidence, empty or over-long reason, text around the JSON) MUST
  reject the whole answer as a failure.
- **FR-006**: A valid suggested rate MUST be clamped to ±30 % of the current rate and to 0.100–100.000 TND,
  and rounded to the millime; the response MUST say when a value was limited and by which limit (± 30 % or the
  absolute range), the row shows « Limité à ±30 % » (or « Limité à la plage autorisée »), and the
  source stays AI. Clamping never turns an AI suggestion into an automatic one.
- **FR-007**: When the AI is off, unavailable, too slow, fails or is rejected (FR-005), the API MUST return
  instead a rule-based suggestion for every type: occupancy strictly above 80 % → current rate +10 %,
  strictly below 30 % → −10 %, otherwise unchanged; rounded to the millime and clamped like FR-006. It MUST be
  labelled « Suggestion automatique (sans IA) » with a reason built from the rule and the occupancy, and be
  decided on with the same actions as an AI suggestion.
- **FR-008**: With fewer than 10 bookings (any state) in the last 30 days the API MUST NOT call the AI; it
  MUST return only the rule-based suggestion with a flag that the data is insufficient, and the page MUST
  say so.
- **FR-009**: For each type the Owner MUST be able to « Appliquer » or « Ignorer ». « Appliquer » MUST first
  show a ConfirmDialog with the old and the new rate and, on confirmation, write the new rate through the
  same M3 rates service as manual edits (same validation, same ownership rules); existing bookings keep the
  price stored with them (005 FR-006). Applying a rate equal to the current one is not offered.
- **FR-010**: Applying MUST be refused when the current rate is no longer the one the suggestion was made
  from, including when it was changed by hand, in another tab or removed (`409 rate_changed`; the row says
  « Le tarif a changé depuis la suggestion : demandez-en une nouvelle » and « Appliquer » is disabled), and a suggestion can be decided only once (`409 already_decided`).
- **FR-011**: Every shown suggestion MUST be stored for the parking with its date, type, old rate, suggested
  rate, source (AI or automatic), reason code or text, confidence and decision (none yet, Applied, Ignored).
  The page MUST list the decided ones, newest first, at most 20 (date, type, old rate, suggested rate, source,
  decision).
  The list is visible only to the parking's Owner.
- **FR-012**: Access: every endpoint of this feature MUST be allowed only to an active Parking Owner who owns
  the parking (authorization policy, never `IsInRole`), with the CSRF header; for any other parking the answer
  is `404`. The parking must not be archived.
- **FR-013**: The page MUST show « Analyse… » while waiting, a calm line after 5 s, and the response of the
  server within its time limit (AI call stops at the limit, then the rules answer). Buttons are disabled while
  waiting.
- **FR-014**: AI rows MUST carry the badge « Proposé par l'IA » and automatic rows « Suggestion automatique
  (sans IA) » (the badge style of 003 and 007); the page MUST say that nothing is applied until the Owner
  decides.
- **FR-015**: A Development-only seeding command, never run automatically (not at start-up, not by tests unless
  they call it explicitly), MUST create clearly labelled sample past bookings, through `IDemoBookingSeeder`
  (M2's `Contracts` folder, implemented in M2, Development only), for one parking
  given to it, with a believable pattern, without duplicates when re-run, and MUST refuse to run outside the
  Development environment. It MUST be documented in the README.
- **FR-016**: All text MUST be in FR and EN from the resource files with the same keys in both; the API
  returns codes. The reasons written by the AI come in both languages and the page shows the one of the
  current language; the reasons of the rules come from resource keys.
- **FR-017**: The README MUST document the `claude -p` lock-down of this feature, as it does for 003 and 007.
- **FR-018**: The feature MUST use M3's own schema `payments` and the same DbContext as 005, with a new
  migration for the suggestion history; no other module's table is changed.

### Key Entities

- **Pricing input** (not stored): one parking's aggregates (FR-002) sent to the AI or to the rules.
- **Price suggestion** (stored, new, M3): parking, space type, old rate (millimes), suggested rate
  (millimes), source (AI or automatic), reason (code and occupancy percent for automatic rows, short text in FR
  and EN for AI rows), confidence, whether it was limited (and by which limit), whether the data was
  insufficient, why it is automatic (the AI note), created at, decision (none, Applied, Ignored), decided at, decided by.
- **Rate** (005, unchanged): the hourly rate per parking and space type, written only by the rates service.

## Success Criteria *(mandatory)*

- **SC-001**: The Owner gets a suggestion for a parking within 20 s of pressing the button in every case
  (AI answer, or rule-based fallback), tested with the fake runner for success, failure, timeout and invalid
  answers.
- **SC-002**: No rate ever changes without the Owner confirming « Appliquer » (tested: asking, ignoring,
  cancelling the dialog and failing answers leave every rate as it was).
- **SC-003**: The data sent contains no personal data: a test builds the input from bookings that have
  recognisable names, e-mails and plates and finds none of them in the text sent.
- **SC-004**: Every accepted AI suggestion is within ±30 % of the current rate and within 0.100–100.000 TND
  (tested on boundary and wild answers).
- **SC-005**: The rule-based thresholds behave exactly as stated at 29 %, 30 %, 50 %, 80 % and 81 % (tested).
- **SC-006**: The page, the dialog and the history are usable at 360 px and at 1536 × 730.
- **SC-007**: The M1, M2, M3 (005) and 003/007 tests still pass.

## Assumptions

- Booking counts and occupancy cover the last 30 days (Tunisia time); the definition is FR-002a (clarify Q3).
  Hour-of-day and weekday occupancy are for the whole parking (not per type) to keep the input small.
- The suggestion is for the Owner of the parking and a parking has 1–3 types; no suggestion history is kept
  for archived parkings beyond what exists.
- `IBookingStatistics` and `IDemoBookingSeeder` are small additions to M2 made by 008 and reviewed by Baha
  Eddine Trabelsi (M2 owner); M1 already gives the per-type space count (no M1 change); the seeding command
  relies on `IDemoBookingSeeder` to create the sample bookings, labelled by their plate and by a fixed demo
  driver id that has no user row.
- The AI is the developer's own Claude Code CLI as for 003 and 007, a university demo; its answers are checked
  but never trusted.
- Amounts are shown with the app's money format (3 decimals, TND); rates are stored in millimes.
- Reasons from the AI are shown as given (plain text, no markup); they are stored with the suggestion.
- No notification, scheduling, automatic repricing or per-hour rates: out of scope.
