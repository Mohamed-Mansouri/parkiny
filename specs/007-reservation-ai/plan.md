# Implementation Plan: M2 AI search assistant (natural language, voice, recommendation)

**Branch**: `007-reservation-ai` | **Date**: 2026-12-16 | **Spec**: [spec.md](spec.md)
**Owner**: Baha Eddine Trabelsi (M2) | **Run**: P-0108 (autopilot, decisions listed in research.md for Baha's review)

## Summary

« Trouver une place » (004 US1) gets a box above its form. The Driver types (or dictates, with the browser's
Web Speech API) one sentence in French or English; the API sends that sentence, with personal data masked,
and today's Tunisia date to the developer's signed-in `claude -p` (locked down like 003's detector), reads
the answer strictly, resolves days and times on the server's clock, matches the place against published
parkings only, applies 004's slot limits and returns **suggested field values with hints**. The client fills
the form, which stays visible; the Driver checks it and presses « Rechercher ». The results then mark one
parking « Recommandé » with a reason built from the data (distance, free spaces, free PMR spaces). No AI
answer can create a booking: the assistant endpoint only returns suggestions and stores nothing.

## Technical Context

**Language/Version**: C# 14 / .NET 10 (API, Blazor WebAssembly client, shared library)
**Primary Dependencies**: ASP.NET Core minimal APIs, MudBlazor, EF Core (SQL Server, M2's `bookings` schema,
unchanged), the Claude Code CLI on the demo machine (as 003), the browser's Web Speech API (no package)
**Storage**: none new (nothing of the assistant is stored; no migration)
**Testing**: xUnit unit tests, integration tests on the real API (`ParkinyApiFactory`, SQL Server Express),
bUnit component tests; a fake assistant in tests; `tools/assistant-eval.ps1` for the real CLI (Med runs it)
**Target Platform**: the existing API + WASM client; voice in Chrome / Edge (hidden elsewhere)
**Project Type**: web application (existing modular monolith: `Parkiny.Api` module Bookings, `Parkiny.Client`
module Bookings, `Parkiny.Shared/Bookings`)
**Performance Goals**: server limit 18 s per analysis; the page says « Analyse… », a calm line after 5 s, stops
at 20 s (FR-010). The recommendation adds no query (computed on the search results).
**Constraints**: constitution IV (AI suggests only, non-AI fallback), no personal data to the AI (FR-002), one
analysis at a time per Driver and a global cap (FR-003), FR/EN resources, 360 px
**Scale/Scope**: university demo; 2 endpoints added, 1 search parameter and 2 result fields added

## Constitution Check

*GATE: checked before research and again after design.*

| Principle | How this plan meets it | Status |
|---|---|---|
| I. Modular monolith, module ownership | All server code in `Modules/Bookings/Assistant` and `Modules/Bookings/Search` (M2, Baha). M1 is used only through `IParkingDirectory`. 003's detector is not reused across modules: M2 has its own gate, options and CLI runner (research.md R3). | Pass |
| II. Security by default | Policy `Driver` on both endpoints (no `IsInRole`), CSRF header on POST, a per-Driver rate limit (10/min), one analysis at a time per Driver. `claude` started with `ArgumentList`, no shell, **the prompt passed on stdin** (no user text on a command line, R2), no tools, no MCP, no session saved, empty temp folder. Emails, phones and plates masked before sending (R5). | Pass |
| III. FR/EN, accessible, responsive | All text in `UiText.resx` / `UiText.en.resx`; the API returns codes (`assist_*`, hint codes, reason codes). `aria-live` on the box status; the microphone button has a label and a pressed state. Checked at 360 px and 1536 × 730 (quickstart). | Pass |
| IV. AI suggests, human decides, fallback | The answer only fills form fields; the form is 004's and stays usable when the assistant is off, slow, unavailable or not understood. Searching and booking need the Driver's own clicks. The recommendation is plain rules on the data, not AI. | Pass |
| V. Tests | Unit: parser, day rules, slot builder, place matcher, masking, recommendation, prompt, fixtures (SC-001). Integration: both endpoints incl. authorization matrix and CSRF, fallback statuses, "a bad answer never creates a booking", search PMR + recommendation. bUnit: box fills the form, fallback message, voice hidden, badge. | Pass |

Post-design re-check (after data-model.md and contracts/): no change, all Pass. No complexity to justify.

## Project Structure

### Documentation (this feature)

```text
specs/007-reservation-ai/
├── spec.md, plan.md, research.md, data-model.md, quickstart.md, tasks.md, OWNER.md
├── contracts/api.md          # the 2 assistant endpoints, search changes
├── contracts/assistant.md    # the CLI run, prompt, answer format, server rules
├── checklists/requirements.md
└── eval/sentences.json       # 10 FR + 6 EN sentences with expected fields (SC-001); runs/ from Med
```

### Source Code

```text
src/Parkiny.Api/Modules/Bookings/
├── Assistant/
│   ├── AssistantOptions.cs        # section "Assistant" (Provider None|ClaudeCli, ClaudePath, TimeoutSeconds 18, MaxConcurrent 2)
│   ├── IAssistant.cs              # seam + AssistantUnavailableException
│   ├── ClaudeCliAssistant.cs      # claude -p, prompt on stdin, killed on timeout
│   ├── UnavailableAssistant.cs    # Provider None
│   ├── AssistantPrompt.cs         # reads assistant-prompt.txt (embedded), fills today/weekday/sentence
│   ├── assistant-prompt.txt       # the prompt (also read by tools/assistant-eval.ps1)
│   ├── SentenceMask.cs            # emails, phones, plates → « … »
│   ├── AssistantAnswerParser.cs   # CLI wrapper + strict per-field reading
│   ├── DayResolver.cs, AssistSlotBuilder.cs, PlaceMatcher.cs
│   ├── AssistantService.cs        # mask → prompt → assistant → parse → suggestion
│   ├── AssistGate.cs              # one per Driver, global cap
│   └── AssistEndpoints.cs         # GET/POST /api/bookings/assist
├── Search/RecommendationRules.cs  # « Recommandé »
└── Search/SearchService.cs, SearchEndpoints.cs (pmr param, FreePmrSpaces, Recommended)

src/Parkiny.Shared/Bookings/AssistDtos.cs   # AssistRequest, AssistInfo, AssistSuggestion, AssistPlace, Recommendation, codes
src/Parkiny.Client/Modules/Bookings/
├── Components/AssistantBox.razor  # box, « Analyser », timers, microphone, privacy line
├── Pages/Search.razor             # box above the form, « Place PMR », « Véhicule », hints, badge
├── Pages/ParkingBooking.razor     # reads pmr / vehicleId from the URL
├── SlotChoice.cs                  # Apply(...) for a suggestion
└── BookingsApi.cs                 # AssistInfoAsync, AssistAsync, search pmr
src/Parkiny.Client/wwwroot/js/speech.js     # Web Speech API wrapper
tools/assistant-eval.ps1                    # Med runs the real CLI on eval/sentences.json

tests/Parkiny.Tests/
├── Unit/Bookings/Assistant*Tests.cs, RecommendationRulesTests.cs
├── Unit/Bookings/Fixtures/assistant/*.out  # CLI outputs (hand-written until Med's run, marked "handwritten": true)
├── Integration/Bookings/AssistEndpointsTests.cs, FakeAssistant.cs, SearchEndpointsTests.cs (+)
└── Components/Bookings/AssistantBoxTests.cs
```

**Structure Decision**: existing modular monolith; everything new sits in M2's module folders.

## Complexity Tracking

None.
