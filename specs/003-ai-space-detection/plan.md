# Implementation Plan: AI Space Detection (M1)

**Branch**: `003-ai-space-detection` | **Date**: 2026-12-14 (decisions: P-0081) | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/003-ai-space-detection/spec.md`

**Note**: This template is filled in by the `/speckit-plan` command; its definition describes the execution workflow.

## Summary

In the builder, the Owner puts a photo or plan behind a level, lines it up with the drawing, and asks
the AI for parking spaces. Suggestions appear in the AI colours. Nothing joins the layout until the
Owner accepts it; accepted suggestions become ordinary spaces with codes, in one undo step. If the AI
is unavailable, slow or finds nothing, a message says so and manual drawing goes on.

- **Image**: one per level, in a new table `builder.LevelImages` (bytes, size, placement, hidden),
  served only to the parking's Owner (R4).
- **Detection (Med, P-0081)**: option **C, hybrid**.
  - The vision model finds **rows**: end points, depth, count, angle and side. 002's auto-fill
    geometry draws the exact spaces (`RowExpansion`).
  - It runs through the developer's signed-in **Claude Code** (`claude -p`), started by the API in an
    empty temp folder with a fixed instruction. Parkiny holds no API key (R10).
  - It sits behind `ISpaceDetector`, so a paid production service can replace it later (FR-024,
    future work).
- **Detection copy**: the browser sends a ≤ 1600 px JPEG copy of the image with each detection. The
  server never decodes images (R10).
- **Geometry on the client**, in pure shared C#: image → board placement, the 30 % overlap filter, and
  the zone and code of accepted spaces. Accepted spaces are saved by 002's layout autosave (R3, R5,
  R6).
- **Timing**: a line at 10 s and a stop at 60 s (server limit 55 s), cancel at any time, and one
  detection per Owner (R7, D4).
- **Evaluation**: one Tunisian parking image (Med, P-0087); the manual result of the US2 check is recorded, the measured evaluation and the other cases are future work (P-0088), in [validation.md](validation.md)
  (R8).

The decisions are in [research.md](research.md) (R1–R10). Claims there are tagged [verified],
[checked by Med] or [unverified].

## Technical Context

**Language/Version**: C# 14 / .NET 10

**Primary Dependencies**:
- Existing (001, 002): ASP.NET Core 10 minimal APIs, Blazor WebAssembly 10, EF Core 10 on SQL
  Server, MudBlazor, `UiText` FR/EN resources, `builder-canvas.js`, `ConfirmDialog`, bUnit (tests).
- New:
  - **No new NuGet or JS package.**
  - An **external tool at run time**: the Claude Code CLI (`claude`), installed and signed in on the
    machine running the API. It is started with `System.Diagnostics.Process`.

**Storage**: SQL Server, schema `builder`, new table `LevelImages` (one per level, `varbinary(max)` ≤
10 MB) in `ParkingBuilderDbContext`, with a new migration ([data-model.md](data-model.md)).

**Testing**:
- xUnit, WebApplicationFactory and SQL Server Express, plus bUnit, as in 002.
- The detector is a test fake in the test host, so tests need no CLI or network.
- `ClaudeCliRowDetector`'s answer parsing is unit-tested on recorded CLI outputs. Its process part is
  covered by one opt-in test that runs only when `claude` is available (skipped otherwise, with the
  reason).

**Target Platform**: builder editing on desktop and tablet (≥ 768 px), as 002 FR-018. Detection works
where the API runs on a machine with Claude Code signed in (developer machine, demos).

**Project Type**: Web application (ASP.NET Core API hosting a Blazor WebAssembly client)

**Performance Goals**:
- Detection: an answer or a message within 60 s (SC-003). The server gives the CLI 55 s.
- Upload of 10 MB in one request.
- Overlap filter and acceptance: under 50 ms for 300 spaces × 100 suggestions.
- Owner time to a finished 20-space level: under 2 min (SC-001, measured in validation.md).

**Constraints**:
- The AI suggests only (constitution IV, FR-008). The image is never shown to drivers or M2 (FR-005).
- The FR-023 notice is always shown. Test images only (FR-024).
- No hard-coded UI text. The API returns codes. Policies only, never `IsInRole`. No metre scale.
- The CLI runs without a shell, in an empty temp folder, with no MCP, and either **no tools at all**
  (the image goes in the prompt) or Read allowed for `./image.jpg` alone, whichever passes the
  lock-down check first in Med's order (R10, P-0083). Its answer is parsed as numbers only (R10).

**Scale/Scope**:
- 002's scale (about 100 Owners × 10 parkings × 10 levels). Detection is used only by the team, with
  test images.
- 7 new endpoints, 1 table, 1 interface with 1 real implementation.
- Builder UI: assistant panel, image layer, suggestion layer.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Check | Status |
|---|---|---|
| I. Modular Ownership | The image table is in M1's schema `builder`, in `ParkingBuilderDbContext`. Detection is M1's own service. Accepted spaces go through M1's layout save. No other module is touched. | ✅ Pass |
| II. Secure Authentication | New endpoints use policy `ParkingOwner` with ownership checks (`404` otherwise), as 002 B15. The image GET is cookie-authenticated and same-origin, with `Cache-Control: private, no-store`. No secret in Parkiny (the CLI holds the developer's own sign-in). | ✅ Pass |
| III. Desktop-First, Responsive | Editing only at ≥ 768 px; the read-only and phone views never load the image. It follows mockup 5 and the design.md AI colours. All text is FR/EN in `UiText`, including the FR-023 notice. The `beforeunload` prompt shows the browser's own text (FR-022, in the spec). | ✅ Pass |
| IV. Human-Validated AI with Fallback | Suggestions are on screen only (FR-020) and enter the layout only on the Owner's accept. Fallback: `UnavailableSpaceDetector` by default, the FR-015 messages, and manual drawing untouched (FR-016). | ✅ Pass |
| V. Tests | Unit tests for every geometry rule and for the CLI answer parsing. Integration tests for every new endpoint × caller kind, the upload limits and the detection outcomes (fake). bUnit for the warning, counts, notice and accept/undo. | ✅ Pass |
| Stack | No new framework or package. Running an external CLI from the API is new; it is justified in Complexity Tracking. | ✅ Pass (justified) |

**Post-design re-check (after Phase 1, and again after Med's decisions in P-0081)**: data-model.md,
the contracts and quickstart.md keep every check above. Suggestions and detection copies never reach
the database or the disk beyond the temp folder of one call.

## Project Structure

### Documentation (this feature)

```text
specs/003-ai-space-detection/
├── plan.md              # This file
├── research.md          # Phase 0: R1–R10 (R1 comparison, decided C; R10 claude -p)
├── data-model.md        # Phase 1: LevelImage, SpaceSuggestion, Row, detection copy
├── quickstart.md        # Phase 1: run + validation scenarios
├── validation.md        # Evaluation on one Tunisian parking image (results to fill)
├── contracts/
│   ├── api.md           # image + detection endpoints, problem codes, wording
│   └── detector.md      # ISpaceDetector, ClaudeCliRowDetector, row instruction and JSON
├── checklists/requirements.md
└── tasks.md             # Phase 2 (/speckit-tasks)
```

### Source Code (repository root)

```text
src/
├── Parkiny.Api/Modules/ParkingBuilder/
│   ├── Data/LevelImage.cs + Migrations/          # new table builder.LevelImages
│   ├── Images/                                   # upload/get/info/placement/delete endpoints, LevelImageService
│   └── Detection/                                # detect + detection-info endpoints, ISpaceDetector,
│                                                 # UnavailableSpaceDetector, ClaudeCliRowDetector,
│                                                 # ClaudeAnswerParser, DetectionGate (one per Owner, cap 2),
│                                                 # DetectionOptions
├── Parkiny.Client/Modules/ParkingBuilder/
│   ├── Canvas/ImageLayer.razor, SuggestionLayer.razor, AssistantPanel.razor
│   ├── Canvas/EditorState (+ image, suggestions, warnings, one undo entry per acceptance)
│   └── BuilderApi.cs                             # + image and detection calls
├── Parkiny.Client/Resources/UiText(.en).resx     # new Builder_Ai_* / Problem_* keys
├── Parkiny.Client/wwwroot/js/builder-canvas.js   # + detection copy (≤ 1600 px JPEG), beforeunload on/off
└── Parkiny.Shared/ParkingBuilder/
    ├── LevelImageRules.cs                        # PNG/JPG magic bytes, sizes, header dimensions + EXIF orientation
    ├── ImagePlacement.cs                         # image pixels ↔ board units, fit on upload
    ├── RowExpansion.cs                           # rows → rotated rectangles with auto-fill geometry
    ├── SuggestionFilter.cs                       # 30 % overlap rule (R5), counts, wording case
    └── SuggestionAcceptance.cs                   # zone + code of accepted spaces (R6)
tests/Parkiny.Tests/
├── Unit/ParkingBuilder/                          # rules, placement, rows, filter, acceptance, answer parsing
└── Integration/ParkingBuilder/                   # image + detect endpoints, authorization matrix rows
```

**Structure Decision**: 003 extends M1's existing folders; there is no new project. Outside M1, only
these change:
- `SqlServerFixture.ResetAsync` also clears `LevelImages`;
- `ProblemMessages` gets the new codes;
- the authorization-matrix test gets the new endpoints.

## Decisions confirmed by Med (2026-12-14, P-0081)

| # | Decision | Chosen |
|---|---|---|
| D1 | Detection technique (R1) | **C, hybrid**: the vision model finds rows; 002 auto-fill geometry draws the spaces |
| D2 | Meaning of FR-024 | **Reworded**: "University project: detection is used only with test images. A production version would use a paid service that doesn't train on or keep Owners' images (listed as future work)." The FR-023 notice says so (contracts/api.md) |
| D3 | Provider | **The developer's signed-in Claude Code via `claude -p`**. No paid API key (R10) |
| D4 | One detection at a time per Owner | **Yes**: `409 detection_running` |
| D5 | The "suggestions will be lost" warning | **`ConfirmDialog`**: "Rester" / "Continuer" |

**FR-024 record**:
- Chosen technique: C through `claude -p`.
- How it is met: detection is used only with test images, and the FR-023 notice tells the Owner so.
  The providers' terms Med checked are in research.md R1.
- Future work: a paid service that doesn't train on or keep Owners' images, as another
  `ISpaceDetector`.

## Complexity Tracking

> **Fill ONLY if Constitution Check has violations that must be justified**

| Addition | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| `builder.LevelImages` with image bytes in SQL Server | FR-001–FR-005: the image belongs to the level and only its Owner sees it | Disk or blob storage is new infrastructure; browser-only storage loses the image on another device |
| Running the Claude Code CLI (`claude -p`) from the API | M1's AI feature (constitution IV) without a paid key, decided by Med (D3) | A paid vision API needs a key and billing (future work, FR-024); an on-device model needs labelling and training (option A, rejected for the deadline) |
| Detection copy made in the browser (`builder-canvas.js`, a few lines) | Keeps the image sent to the model small, and avoids a server image library | Sending the 10 MB original may exceed model limits [unverified] and would need server-side resizing |
