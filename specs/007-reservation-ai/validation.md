# Validation: M2 AI search assistant (007)

Run P-0108 (autopilot, Claude). Tests run in Release on branch `007-reservation-ai`.

## Automated (all in `dotnet test Parkiny.sln -c Release`)

| Area | Tests | What they prove |
|---|---|---|
| Masking, prompt, CLI flags, gate | `Unit/Bookings/AssistantTextTests` | Emails, phones, plates → « … »; dates/times/places kept; the prompt holds only the date, weekday and masked sentence (last line); the eval script reads the same prompt file and flags; `claude` gets no prompt argument; one analysis per Driver + global cap. |
| Answer reading | `Unit/Bookings/AssistantAnswerParserTests` | CLI wrapper errors → unavailable; each field read strictly, wrong kinds dropped one by one; non-JSON → nothing. |
| Days and slots | `Unit/Bookings/AssistSlotTests` | today / tomorrow / after tomorrow / weekdays (next after today) / dates (past → next year); rounding; duration; next-day end; no-day rule; 30 days, 24 h and "already past" as hints. |
| Place | `Unit/Bookings/PlaceMatcherTests` | Name then address, accents/case ignored, tie by name, no match. |
| Fixtures (SC-001) | `Unit/Bookings/AssistantFixtureTests` | The 16 FR/EN evaluation sentences through the whole server reading; ≥ 80 % right, no field wrong more than twice; every fixture is a real CLI answer and gives exactly the expected suggestion. **Real outputs** from Med's run `eval/runs/20261216-110545/` (P-0113): 16/16 sentences right. |
| Recommendation | `Unit/Bookings/RecommendationRulesTests`, `Integration/Bookings/SearchEndpointsTests` (4 new) | Nearest / most free, PMR preference, ≥ 2 parkings, free PMR counts, `pmr` validation. |
| Endpoints | `Integration/Bookings/AssistEndpointsTests` | Fill, hints, my position, limits, 422 / 503 / 504 / 409 / 400, only masked text reaches the assistant (no name, plate, email, id), **a bad or hostile answer never creates a booking** (SC-003). |
| Access | `BookingsAuthorizationTests` (+2 endpoints), `SecurityPassTests` | Only an active Driver; CSRF on POST; 14 M2 endpoints with their policy; rate limit on POST /assist; `ClaudeCliAssistant` uses `ArgumentList`, no shell, prompt on stdin. |
| UI | `Components/Bookings/AssistantBoxTests`, `BookingPagesTests` (+1) | A sentence fills the form and hints; « Rechercher » asks to complete hinted fields; place, vehicle and its hint; unavailable / not understood / slow (calm line, stop) messages with the form still searching; off → read-only, no mic; no Web Speech API → no mic; voice language, transcript, refusal; « Recommandé » badge and reason; PMR and vehicle preselected on the parking page. |

Result of the full run (2026-12-16, Release): 1340 passed, 0 failed, 1 skipped (1341); `Category=Slow`: 3 passed.

## Waiting for Med

1. **Real CLI outputs (SC-001)**: done. Med ran `tools/assistant-eval.ps1` on 2026-12-16 (claude 2.1.340,
   folder `eval/runs/20261216-110545/`, all 16 exit 0, stdin with `-p` works). The `.out` files replaced the
   hand-written fixtures in P-0113; Claude read all 16 sentences correctly (every field, after the server's
   rules).
2. **Browser check**: quickstart.md scenarios 1–10 with `Assistant:Provider` = `ClaudeCli`, including voice in
   Chrome/Edge and Firefox, and the two sizes below.

## Merge into main (P-0111, 2026-12-16)

- Validated by Med and merged with `--no-ff`. Med waived the Debug and Release test runs on `main` for this
  merge; the last run is the branch's (P-0110): Release 1340 passed / 0 failed / 1 skipped, Slow 3 passed.
- **Still open after the merge**: the parser tests (`AssistantFixtureTests`) still use the 16 hand-written
  fixtures. Med's real run is in `eval/runs/20261216-110545/` (16 answers, all exit 0, not committed);
  copying it into the fixtures is a separate follow-up.

## Responsive (T032, CSS review)

- **1536 × 730**: the box (about 230 px high) sits above the two columns; the form and the top of the map
  stay in the first screen; the map keeps its 420 px minimum, so its lower part needs a short scroll, as the
  results already did in 004. To check by eye.
- **360 px**: the field is 100 % wide; « Dicter » and « Analyser » take one full-width row each (≤ 480 px);
  hints wrap; « Place PMR » and « Véhicule » wrap onto two rows (`flex: 1 1 160px`); the badge wraps after
  the name in the card head. No fixed widths were added, so no horizontal scroll is expected. To check by eye.
