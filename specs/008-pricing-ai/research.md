# Research: 008 AI price suggestion

Decisions taken while planning, each with the alternatives seen. The open decisions (D1–D6) are at the end.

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
  `MaxConcurrent`) because the gate and options of 007 belong to M2's endpoint (see D1, D2).
- **Alternatives**: move the runner to a shared folder (see D1 B); copy it (see D1 C, what 007 did with 003).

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
  expired). **Hours**: the overlap of each counted booking with the window (see D3 for the alternatives).

## R4. Occupancy by M2 (FR-002a)

`BookingStatistics` (M2) reads `BookingsDbContext` and `IParkingDirectory`:
- occupied space-hours of a type = Σ overlap of Confirmed and CheckedIn bookings of that type with the window
  (Pending, Cancelled, Expired do not count);
- available space-hours of a type = spaces of the type × the parking's open hours inside the window, per Tunisia
  day, from `PublishedParking.OpeningPeriods` / `AlwaysOpen` (the midnight rule of `OpeningHours`);
- by hour of day (24) and by weekday (7): the same two sums over all types, cut per hour of day / weekday.
- A parking that is not published (draft) has no published spaces and no bookings: the statistics are all zero
  with `Bookings = 0`, so the answer is « pas assez de données » (see data-model.md).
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
unreadable answer), or none for an AI answer. Only a second request from the same Owner is an error
(`409 pricing_running`); no rate at all is `422 no_rate`.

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
from the parking id so a second run gives the same rows. They are Confirmed or CheckedIn (past) and have no
payment (they are not in « Revenus »). `PricingDemoCommand` (M3) calls it (see D5).

## Open decisions

### D1. How does M3 reuse 007's runner?

| Option | Description |
|---|---|
| **A (recommended)** | M3 injects M2's `IAssistant` as is; nothing is moved. One switch (`Assistant:Provider`) for both features; M3 keeps its own gate and options. Smallest change, no edit to M2's files, the same `FakeAssistant` works. Cost: M3 references a type in M2's `Assistant` namespace (a service seam, no table). |
| B | Move `IAssistant`, `ClaudeCliAssistant`, `UnavailableAssistant` and the wrapper reading to `Modules/Core/Ai` (shared core), both modules use them. Cleaner ownership, but renames namespaces in M2's files and tests (Baha's code) late in the week. |
| C | Copy the runner into M3 (what 007 did with 003). No coupling, but two copies of a security-sensitive lock-down. |

### D2. How many AI runs at once?

| Option | Description |
|---|---|
| **A (recommended)** | A separate gate for pricing: one run per Owner and at most 2 at once (`Pricing:Ai:MaxConcurrent`). Up to 4 `claude` processes in all if both features are busy; simple and independent. |
| B | One shared cap of 2 for both features (needs M2's gate to become shared, so a change in M2 code). |
| C | Separate gate with a cap of 1 for pricing (the Owner's button is rarely pressed). |

### D3. How is a booking that straddles the edge of the 30-day window cut?

| Option | Description |
|---|---|
| **A (recommended)** | Count a booking by its start (inside the window); its hours are clipped to the window (a booking running now counts until now, one that began before the window counts from its start). Occupancy stays between 0 and 100 %. |
| B | Count only bookings that lie fully inside the window (simplest, but drops the longest ones). |
| C | Count the whole booking if it starts inside the window (can exceed 100 % on the last day). |

### D4. Do out-of-service spaces count as available?

| Option | Description |
|---|---|
| **A (recommended)** | No: the count of spaces and the available space-hours use the spaces in service now (what `IParkingDirectory` returns flagged `OutOfService`), as the search does. Past outages are not tracked. |
| B | Yes: every space counts, a faulty space lowers the occupancy. |

### D5. Shape of the Development-only seeding command

| Option | Description |
|---|---|
| **A (recommended)** | A start argument of the API host: `dotnet run --project src/Parkiny.Api -- seed-pricing-demo <parkingId>`; `Program.cs` builds the host, refuses unless the environment is Development, calls `IDemoBookingSeeder` and exits without serving. Reuses the DI and the connection string. |
| B | A separate console project `tools/Parkiny.Seed` (own project and references, no risk to the app, more setup). |
| C | A Development-only HTTP endpoint (easy to call, but it lives in the running app and needs an Owner session). |

### D6. Should applying check the old rate atomically?

| Option | Description |
|---|---|
| **A (recommended)** | Check the current rate, then call `RateService.SaveAsync`, in one database transaction on the same context. A hand edit landing in those few milliseconds could be overwritten; accepted for the demo and documented. No change to 005's service. |
| B | Add an optional "expected current rate" to `RateService.SaveAsync` and make the write conditional (fully atomic, but touches the 005 code and its tests). |
