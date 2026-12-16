# Research: M2 AI search assistant

Decisions taken in the autopilot run P-0108 (Claude), for Baha's review. Each lists what was chosen, why,
and what else was considered.

## R1. Who reads the sentence: the CLI, as in 003

- **Decision**: the developer's signed-in Claude Code CLI in print mode (`claude -p`), same lock-down as
  003's `ClaudeCliRowDetector` (no tools, `--strict-mcp-config` with no servers, `--setting-sources project`,
  `--no-session-persistence`, `--max-turns 3`, `--output-format json`, an empty temp folder as working
  directory, the process tree killed on timeout). Off by default (`Assistant:Provider` = `None`).
- **Why**: Med's scope says "same lock-down, timeouts and one request at a time per user as 003's detector";
  no API key exists in the project.
- **Alternatives**: the Anthropic API with a key (no key, and secrets handling); local rules only (that is the
  fallback: the form itself).

## R2. The prompt goes on stdin, not on the command line

- **Decision**: unlike 003 (whose prompt is fixed text), the prompt is written to the process's **standard
  input** and `-p` is given no prompt argument. `claude -p` reads its prompt from stdin.
- **Why**: the prompt now contains the Driver's text. On Windows `claude` is usually a `.cmd` shim, and a
  batch file's arguments are re-parsed by `cmd.exe`, so characters like `&` or `|` in an argument can escape
  even with `ArgumentList` ("BatBadBut"). Nothing of the Driver's text is ever on a command line this way.
  The sentence is also cut to 300 characters and its control characters become spaces.
- **Alternatives**: escaping for `cmd.exe` (fragile); refusing special characters (hurts real sentences).
- **Risk**: if a CLI version ignores stdin with `-p`, Med's `tools/assistant-eval.ps1` run shows empty
  answers at once (it uses the same stdin path).

## R3. M2 has its own runner, gate and options (no reuse of M1's)

- **Decision**: `Modules/Bookings/Assistant` has its own `AssistantOptions` (section `Assistant`),
  `AssistGate` and `ClaudeCliAssistant`, modelled on 003's files; it does not reference
  `Modules/ParkingBuilder/Detection`.
- **Why**: constitution I (module ownership, M1 is Med's, M2 is Baha's); 003's types are internal to M1.
- **Alternatives**: move 003's runner to Core (a refactor of a validated feature, out of scope).

## R4. Answer format: the model extracts, the server decides

- **Decision**: the model returns only what the sentence says, as JSON:
  `place` (text as written), `myPosition`, `day` (`today` | `tomorrow` | `after_tomorrow` | an English
  weekday | `yyyy-MM-dd`), `start`, `end` (`HH:mm`), `durationMinutes`, `pmr`, `vehicle` (`car` |
  `motorcycle` | `van`). The **server** turns `day` into a date with its own clock (Tunisia time), rounds
  times, computes the end, matches the place and applies 004's limits.
- **Why**: FR-005 says relative dates are resolved with the server's clock; rules in code are testable and
  can't drift with the model. The model gets today's date only so it can turn « le 24 décembre » into a
  full date.
- **Alternatives**: the model returns final dates and times (untestable rules, depends on its date math).

## R5. Masking before sending

- **Decision**: `SentenceMask` replaces email addresses, Tunisian phone numbers (8 digits, optionally
  `+216`, grouped 2-3-3 or 2-2-2-2) and Tunisian plates (`123 TU 4567`, `123TU4567`, `123 تونس 4567`,
  `RS 1234`) with « … » before the prompt is built. The Driver's name, email, vehicles and plates are never
  read by the assistant code. Dates like `2026-12-20` are not touched.
- **Why**: FR-002, Med's constraint "no names, emails, plates".
- **Known limit**: a person's name typed into the sentence can't be told from a place name and is sent as
  typed (said in the README).

## R6. Days and times (clarification 1)

- `today` (also « ce soir », "tonight"), `tomorrow`, `after_tomorrow`; a weekday is the next such day
  **after** today (1–7 days ahead); a date `yyyy-MM-dd` already past this year moves to next year.
- **No day said but a time said**: today when that time is still ahead, else tomorrow (*decision*: the most
  likely meaning of « à 20h »; the date field is filled so the Driver sees it).
- Times are rounded to the nearest 15 minutes. The end comes from `end`, else from `start + durationMinutes`
  (rounded to 15, at least 15). An end time earlier than the start ends the next day; an end equal to the
  start is not understood (end hint).
- 004 limits (`SlotRules`): start already past → start (and end) left empty with `slot_past`; start more
  than 30 days ahead → date left empty with `slot_too_far` (times kept); longer than 24 h → end left empty
  with `slot_too_long`. Missing day / start / end get `day_missing` / `start_missing` / `end_missing`.
  Opening hours are not checked here: the search lists only parkings open for the whole slot (004 FR-003).

## R7. Place matching (clarification 2)

- **Decision**: normalise (lower case, accents removed, punctuation → spaces), split into words, drop a short
  list of filler words (`le la les l de du des d a au aux en et pres proche near the of at in parking
  parkings car park`). Score each published parking by the place words found in its **name**, then in its
  **address**; keep the best (name score, then address score, then name order); at least one word must
  match. The parking's position becomes the search place; the radius stays as chosen.
- **Why**: Med: "matched only against published parkings' names and addresses (no outside geocoding)".
- **Alternatives**: fuzzy distance (more false matches on short names); asking the model to pick from the
  list (would send all parking names each time and let the model decide the place).

## R8. Timeouts and statuses

- Server limit **18 s** (`Assistant:TimeoutSeconds`), so the server answers before the client's 20 s stop.
  The client shows « Analyse… », a calm line after 5 s, and cancels at 20 s (`assist_timeout` message).
- `GET /api/bookings/assist` → `{ available }`. `POST` → `200` suggestion, `400 validation` (sentence 1–300
  characters), `409 assist_running`, `422 assist_not_understood` (nothing usable), `503 assist_unavailable`
  (off, CLI missing or failed, global cap), `504 assist_timeout`, `429 too_many_requests` (10/min/Driver).

## R9. Voice: the browser's Web Speech API

- **Decision**: `wwwroot/js/speech.js` wraps `SpeechRecognition` / `webkitSpeechRecognition` with `lang`
  `fr-FR` or `en-US` from the current UI culture, `interimResults = true`, `continuous = false`. Interim and
  final text go to the box; recognition stops on the Driver's second press, at the end of speech, or on
  error. `not-allowed` / `service-not-allowed` hide the button for the page's life with one line « Micro
  refusé : la saisie vocale est désactivée. ». No audio goes to Parkiny; the box says the browser's
  service (Google or Microsoft) transcribes it.
- **Alternatives**: recording audio and sending it to a server-side speech service (audio would reach a
  server; out of scope).

## R10. « Place PMR » and « Véhicule » on the search form (clarification 5)

- The search form gets a « Place PMR » checkbox and a « Véhicule » select (the Driver's vehicles from
  `GET /api/core/me/vehicles`, « Indifférent » first). Both go into the URL (`pmr=1`, `vehicleId=`) and to
  the parking page, which opens with « Place PMR » on and that vehicle chosen. `pmr` is also sent to the
  search, only for the recommendation (the list itself is unchanged).

## R11. Recommendation (clarification 4)

- **Decision**: computed in `SearchService` after the free counts, by `RecommendationRules.Pick`: only when
  at least two listed parkings have free spaces; with « Place PMR », among those with a free PMR space when
  any has one; nearest first with a place (ties: more free spaces, then list order), otherwise most free
  spaces (ties: list order). The answer carries `Recommended { parkingId, reason: nearest | most_free,
  pmrFree }`; the client writes the line (« Le plus proche (0,8 km) · 12 places libres · places PMR
  libres »). `ParkingResult` gains `FreePmrSpaces`.

## R12. Fixtures and the evaluation script

- `tools/assistant-eval.ps1` runs each sentence of `eval/sentences.json` through the app's own prompt file
  (`assistant-prompt.txt`, filled with the fixed evaluation day Monday 2026-12-14, the test clock's day) and
  the app's flags, prompt on stdin, in an empty temp folder; it saves `<id>.out/.err/.exit` and
  `summary.txt` under `specs/007-reservation-ai/eval/runs/<stamp>/`.
- Until Med's run, `tests/Parkiny.Tests/Unit/Bookings/Fixtures/assistant/<id>.out` were **hand-written** CLI outputs, each
  marked with `"handwritten": true` in the wrapper (a field the real CLI never prints). Since P-0113 they are
  Med's real outputs (`eval/runs/20261216-110545/`, kept with `summary.txt`); the fixture test measures
  SC-001 on them and checks that none is hand-written.
