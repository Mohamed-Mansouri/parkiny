# Research: 008 AI price suggestion

Decisions taken while planning, each with the alternatives seen. D1–D6 were open when the plan was written and were answered by Med in P-0148 (all the recommended options); they are recorded at the end.

## R1. The runner: what 008 reuses from 007

- **Found**: 007's `IAssistant` (`Task<string> AskAsync(prompt, ct)`, `IsAvailable`) with `ClaudeCliAssistant`
  (lock-down in 007 contracts/assistant.md), `UnavailableAssistant` and the tests' `FakeAssistant`, registered
  once as a singleton by `BookingsModule` from `Assistant:Provider`. It is generic (prompt in, text out); the
  wrapper reading (`AssistantAnswerParser.ResultText`) is inside `ClaudeCliAssistant`. M2 also owns `AssistGate`
  and the options (`TimeoutSeconds`, `MaxConcurrent`).
- **Decision**: M3 injects `IAssistant` and starts nothing itself: the same CLI, same flags, same stdin, same
  temp folder and same wrapper reading, so 008 adds no second way of starting `claude`. The provider switch stays
  `Assistant:Provider` (one switch for both AI features); `IsAvailable` false → the rules answer.
- **What M3 owns**: its own `PricingGate` (one run per Owner, cap) and `PricingAiOptions` (`TimeoutSeconds`,
  `MaxConcurrent`) because the gate and options of 007 belong to M2's endpoint (D1, D2).
- **Alternatives**: move the runner to a shared folder (D1 option B); copy it (D1 option C, what 007 did with 003).

## R2. Input: numbers only (FR-002)

- The input is built in M3 by `PricingInputBuilder` from three sources: `IParkingDirectory.GetSpacesAsync`
  (spaces per type, out-of-service ones excluded from the count, D4), `RateService.GetAsync` (current rates per
  type, which also checks ownership) and `IBookingStatistics` (the 30-day aggregates). It is a record of
  numbers and enum names only: no parking name, address, id, booking or user data ever enters it, so a leak is
  impossible by construction; a unit test feeds bookings with names, e-mails and plates and searches the prompt.
- Types without a current rate are left out (clarify Q4). Occupancy values are whole percents (0–100), rates
  decimal TND with 3 decimals, hour and weekday occupancy arrays of 24 and 7 whole percents (weekday Monday first).

## R3. Time window and "now"

- The window is the 30 days ending now: `[now − 30 d, now]` as instants, read from `TimeProvider` (tests use
  `TestClock`). Hours of day and weekdays are in Tunisia local time (`TunisTime`, UTC+1, no DST), as everywhere in
  M2.
- **Counts**: bookings whose start is inside the window, any state (threshold 10, shares of cancelled and
  expired). **Hours**: the overlap of each counted booking with the window (D3: clipped to the window).

## R4. Occupancy by M2 (FR-002a)

`BookingStatistics` (M2) reads `BookingsDbContext` and `IParkingDirectory`:
- occupied space-hours of a type = Σ overlap of Confirmed and CheckedIn bookings of that type with the window
  (Pending, Cancelled, Expired do not count);
- available space-hours of a type = spaces of the type × the parking's open hours inside the window, per Tunisia
  day, from `PublishedParking.OpeningPeriods` / `AlwaysOpen` (the midnight rule of `OpeningHours`);
- by hour of day (24) and by weekday (7): the same two sums over all types, cut per hour of day / weekday.
- A parking that is not published (draft) has no published spaces and no bookings: the statistics are all zero
  with `Bookings = 0`, so the answer is « pas assez de données » (insufficient data: the notice and only the
  automatic rows with an occupancy of 0 %, the AI is not called; spec edge case, T035).
- Ratios are returned as 0.0–1.0 doubles; M3 turns them into whole percents.

## R5. The prompt and the answer

See [contracts/pricing-ai.md](contracts/pricing-ai.md). The prompt is a fixed text (embedded resource) with one
JSON block of numbers; the answer is one JSON object with a result per type; both reasons (FR, EN) come from the
model. The whole answer is rejected on any structural problem (spec FR-005); values are clamped otherwise.

## R6. Rule-based fallback

`RuleBasedSuggester`: occupancy of the type strictly above 80 % → +10 %, strictly below 30 % → −10 %, otherwise
unchanged; computed on integer millimes with rounding half up, then clamped like an AI value (`PriceLimits`). The
reason is a code (`occupancy_high` / `occupancy_low` / `occupancy_stable`) plus the occupancy percent, rendered
from resource keys in the page language; no confidence (null). With fewer than 10 bookings the AI is not called.

## R7. Storage and history

One table (data-model.md). A request deletes the parking's undecided rows and inserts one row per type with a
rate; decisions update the row. The history lists decided rows (newest first, last 20). The stored fields are
the validated ones; neither the prompt nor the raw answer is kept. Reasons are kept in FR and EN (max 200 each).

## R8. Apply and ignore

`PriceSuggestionService.ApplyAsync`: ownership through `RateService.GetAsync` (`404` if not the Owner's), the row
must be undecided (`409 already_decided`), the current rate of the type must equal the row's old rate
(`409 rate_changed`), the suggested rate must differ (`422 unchanged`); then, in one database transaction on the
same scoped `PaymentsDbContext`, `RateService.SaveAsync(parkingId, [type → new rate])` (same validation, same
`UpdatedAt/UpdatedBy`, existing `BookingCharges` untouched) and the row's decision. `IgnoreAsync` only sets the
decision. Both are allowed once.

## R9. The answer to the Owner when the AI cannot help

`POST …/price-suggestions` always returns `200` with the rows; a field `aiNote` says why the rows are
automatic: `insufficient_data`, `ai_off`, `ai_busy` (cap reached), `ai_timeout`, `ai_failed` (process error or
unreadable answer), or none for an AI answer. Only a second **AI** run of the same Owner is an error
(`409 pricing_running`, the gate being taken just before the AI call, see R12); no rate at all is `422 no_rate`; an
M2 failure is `503 stats_unavailable`.

## R10. Client

`PriceSuggestions.razor` under the rates form: the button, an `aria-live` status line, a row per type (current
rate, suggested rate, reason in the page language, confidence, badge, « Limité à … », « Appliquer » /
« Ignorer »), the ConfirmDialog (`Layout/ConfirmDialog.razor`) with the old and the new rate, and the history
table (cards at 360 px). The AI row uses the existing `.ai-suggestion` dashed outline; the automatic row a plain
panel with a neutral `.badge-auto`. The page keeps working with the AI off.

## R11. Seeding (FR-015)

`IDemoBookingSeeder.SeedAsync(parkingId)` (M2, Development only, refuses otherwise): deletes then re-creates the
labelled bookings of that parking (plate `DEMO-nnnn`, a fixed demo driver id that has no user row) over the last
30 days: busy weekday mornings and Friday evenings, quiet nights, ~8 % cancelled, ~4 % expired, deterministic
from the parking id so a second run gives the same rows. Each slot books an exact share of the spaces in service (90 %
at the peaks) and the cancelled and expired rows are extra rows on the same slot, so peak occupancy stays above 80 %.
They are Confirmed or CheckedIn (past) and have no payment (they are not in « Revenus »). `PricingDemoCommand` (M3) calls it (see D5).

## R12. Consistency fixes after the analysis (P-0150, applied in P-0151)

- **Gate order (A4)**: ownership → `no_rate` → aggregates → insufficient data or `ai_off` (rules, no gate) → gate (Owner
  lease `409 pricing_running`, global cap → `ai_busy`) → AI. A press that needs no AI call is never refused; two such
  presses at once are harmless because the replacement of the undecided rows is one serializable transaction.
- **Unpublished parking (A5)**: insufficient data, rules only.
- **`503 stats_unavailable` (A8)**: nothing stored, calm message, no fallback (the numbers are missing).
- **Logging and storage (A6)**: a test captures the logs and the stored rows while the fake runner answers and finds no
  prompt text, number block or raw answer.
- **Rate limit (A16)**: 5 runs per minute per Owner stays; the 6th is `429` and is tested.
- **Spec alignment (A1, A9, A11, A13, A14)**: D3 and D4 are now in spec FR-002 and FR-002a, the demo driver is a fixed id
  without a user row, the pricing cap is 2 pricing runs (007 has its own), the history shows at most 20.

## Decisions (D1–D6, answered by Med in P-0148: all the recommended options)

Review note: **Baha Eddine Trabelsi (M2 owner) reviews the M2 part of 008 before it is merged**: the interfaces
`IBookingStatistics` and `IDemoBookingSeeder`, their implementations `BookingStatistics` and `DemoBookingSeeder`,
their registration in `BookingsModule` and their tests. Nothing else in M2 changes (D1).

### D1. How M3 reuses 007's runner: option A

M3 consumes 007's `IAssistant` as is; nothing moves, no file of M2's `Assistant` folder is edited (Baha's files stay
untouched). One switch (`Assistant:Provider`) serves both features; M3 keeps its own gate and options (D2). `FakeAssistant`
is the test double for both. Rejected: B (move the runner to `Modules/Core/Ai`: renames namespaces in M2's files and tests
late in the week), C (a copy: two copies of a security-sensitive lock-down). If the team later wants a shared home, it is
a rename that does not change behaviour.

### D2. How many AI runs at once: option A

A separate `PricingGate` for pricing: one AI run per Owner and at most 2 AI runs at once (`Pricing:Ai:MaxConcurrent`, default 2).
Together with 007's own cap of 2, at most 4 `claude` processes can run on the machine. A refused cap is not an error for
the Owner: the rules answer with `aiNote = ai_busy`. Rejected: B (a shared cap needs M2's gate to change), C (cap 1).

### D3. A booking that straddles the 30-day window: option A

A booking is counted by its start (it is in `Bookings`, `Cancelled` or `Expired` only if it starts inside the window). Its
space-hours are clipped to the window `[now − 30 d, now]`: a booking running now counts until now, one that began before the
window counts from the window's start. Occupancy therefore stays between 0 and 100 %. A booking starting in the future is
outside the window. Rejected: B (only fully inside bookings: drops the longest), C (whole booking: can exceed 100 %).

### D4. Out-of-service spaces: option A

The count of spaces and the available space-hours use the spaces in service now (`PublishedSpace.OutOfService = false`),
as the search does; a type with no space in service is left out of the occupancy and of the input. Past outages are not
tracked. Rejected: B (every space counts, a faulty space lowers the occupancy).

### D5. The seeding command: option A

A start argument of the API host: `dotnet run --project src/Parkiny.Api -- seed-pricing-demo <parkingId>`. `Program.cs`
checks `args` before serving: when the first argument is `seed-pricing-demo` it builds the host, refuses unless the
environment is Development (non-zero exit and a clear message, nothing changed), calls `IDemoBookingSeeder`
(through `PricingDemoCommand`) and exits without starting the web server. Without that argument nothing runs, not at
start-up and not in tests unless they call it. Rejected: B (a separate project), C (an endpoint in the running app).

### D6. Applying and the old rate: option A

`ApplyAsync` reads the type's current rate, compares it with the row's old rate (`409 rate_changed` if different or
removed), then calls `RateService.SaveAsync` and records the decision, all in one database transaction on the scoped
`PaymentsDbContext`; `RateService` is not changed (005 code and tests untouched).

**Known limit (the millisecond race)**: the transaction uses the default isolation and the rate row is not locked by the
check. If the Owner saves the same rate by hand (another tab) in the few milliseconds between the check and the write,
the suggestion overwrites that hand edit and the row is recorded as `Applied`; the Owner sees the new rate on the page
and the history shows the old rate that was replaced. The window is a few milliseconds and needs two actions of the same
Owner at once, so it is accepted for this demo. Rejected: B (an expected-rate parameter on `RateService.SaveAsync`, fully
atomic: touches 005's code and tests); it stays the fix if the race ever matters.
