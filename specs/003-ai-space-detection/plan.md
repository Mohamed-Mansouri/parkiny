# Implementation Plan: AI Space Detection (M1)

**Branch**: `003-ai-space-detection` | **Date**: 2026-12-14 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/003-ai-space-detection/spec.md`

**Note**: This template is filled in by the `/speckit-plan` command; its definition describes the execution workflow.

## Summary

In the builder, the Owner puts a photo or plan behind a level, lines it up with the drawing, and asks
the AI for parking spaces. Suggestions appear in the AI colours. Nothing joins the layout until the
Owner accepts it, and accepted suggestions become ordinary spaces with codes, in one undo step. If the
AI is unavailable, slow or finds nothing, a message says so and manual drawing goes on.

- **Image**: one per level, stored in a new table `builder.LevelImages` (bytes, size, placement,
  hidden), served only to the parking's Owner (R4).
- **Detection**: behind one interface, `ISpaceDetector`, that returns rotated rectangles in image
  pixels (R2). **The technique is open (D1)**: on-device YOLO OBB (A), vision API (B) or hybrid rows +
  002 auto-fill geometry (C). The research recommends C, subject to D2.
- **Geometry on the client**, in pure shared C#:
  - image → board placement;
  - the 30 % overlap filter;
  - zone and code of accepted spaces.
  Accepted spaces are saved by 002's layout autosave (R3, R5, R6).
- **Timing**: a line at 10 s, a stop at 60 s, and cancelling at any time (R7).
- **Evaluation**: 5 Tunisian parkings with hand-counted spaces, recorded in
  [validation.md](validation.md) (R8).

Decisions are in [research.md](research.md) (R1–R9). Several web sources could not be read in this
session; research.md marks each claim [verified] or [unverified].

## Technical Context

**Language/Version**: C# 14 / .NET 10

**Primary Dependencies**:
- Existing (001, 002): ASP.NET Core 10 minimal APIs, Blazor WebAssembly 10, EF Core 10 on SQL
  Server, MudBlazor, `UiText` FR/EN resources, `builder-canvas.js`, `ConfirmDialog`.
- New, **depending on D1**:
  - A: `Microsoft.ML.OnnxRuntime` 1.32.0 (verified latest on NuGet), an image decoding/resizing
    library (e.g. SkiaSharp, licence to check), and a model file (~10–30 MB).
  - B or C: no new package (`HttpClient`, `System.Text.Json`). The provider's API key is kept in user
    secrets or an environment variable, never in the repo.

**Storage**: SQL Server, schema `builder`, new table `LevelImages` (one per level, `varbinary(max)` ≤
10 MB) in `ParkingBuilderDbContext` with a new migration ([data-model.md](data-model.md)).

**Testing**:
- xUnit, WebApplicationFactory and SQL Server Express, as in 002, plus bUnit for the builder UI.
- The detector is replaced by a test fake in the test host, so no test needs network, key or model.
- Unit tests: placement maths, overlap filter (30 % edges), acceptance codes, row expansion (if C),
  upload checks.

**Target Platform**: builder editing on desktop and tablet (≥ 768 px), as 002 FR-018.

**Project Type**: Web application (ASP.NET Core API hosting a Blazor WebAssembly client)

**Performance Goals**:
- Detection: an answer or a message within 60 s (SC-003). The server gives the detector 55 s.
- Upload of 10 MB: accepted in one request.
- Overlap filter and acceptance: under 50 ms for 300 spaces × 100 suggestions.
- Owner time to a finished 20-space level: under 2 min (SC-001, measured in validation.md).

**Constraints**:
- The AI suggests only (constitution IV, FR-008).
- The image is never shown to drivers or M2 (FR-005).
- FR-023 notice when the image leaves Parkiny; FR-024 terms (D2).
- No hard-coded UI text; the API returns codes; policies only, never `IsInRole`.
- No metre scale (002).

**Scale/Scope**:
- 002's scale: about 100 Owners, 10 parkings × 10 levels each, so at most about 10 000 level images
  (in practice far fewer).
- 5 new endpoints, 1 table, 1 interface with 1–2 implementations.
- Builder UI: the assistant panel, the image layer and the suggestion layer.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Check | Status |
|---|---|---|
| I. Modular Ownership | The image table is in M1's schema `builder`, in `ParkingBuilderDbContext`. Detection is M1's own service. Accepted spaces go through M1's existing layout save. No other module is touched. | ✅ Pass |
| II. Secure Authentication | New endpoints use policy `ParkingOwner` with ownership checks (`404` otherwise), as 002 B15. The image GET is cookie-authenticated and same-origin, with `Cache-Control: private, no-store`. API keys stay on the server. | ✅ Pass |
| III. Desktop-First, Responsive | Editing only at ≥ 768 px (002 FR-018); the read-only view and the phone view never load the image. It follows mockup 5 and the design.md AI colours. All text is FR/EN in `UiText`; the browser's `beforeunload` text is the browser's own (FR-022, noted in the spec). | ✅ Pass |
| IV. Human-Validated AI with Fallback | Suggestions are on screen only and never saved (FR-020). They enter the layout only by the Owner's accept. Fallback: the `UnavailableSpaceDetector` default, the messages of FR-015, and manual drawing untouched (FR-016). | ✅ Pass |
| V. Tests | Unit tests for every geometry rule. Integration tests for every new endpoint × caller kind (anonymous, non-Owner, other Owner, Owner), upload limits, detection outcomes (fake detector: suggestions, none, unavailable, timeout, cancel). bUnit for the warning, counts and accept/undo. | ✅ Pass |
| Stack | No new framework for B or C. For A: ONNX Runtime and an image library, to justify in Complexity Tracking if A is chosen. A hosted vision API (B/C) is an outside service, not infrastructure, but it is listed in Complexity Tracking because it is a new external dependency. | ✅ Pass (justified per D1) |

**Post-design re-check (after Phase 1)**: data-model.md, the contracts and quickstart.md keep every
check above. The image GET is the only binary endpoint, and it is owner-only. Suggestions never reach
the database: the detect endpoint stores nothing, and the layout save is unchanged.

## Project Structure

### Documentation (this feature)

```text
specs/003-ai-space-detection/
├── plan.md              # This file
├── research.md          # Phase 0: R1–R9 (R1 technique comparison, open)
├── data-model.md        # Phase 1: LevelImage, SpaceSuggestion (client only)
├── quickstart.md        # Phase 1: run + validation scenarios
├── validation.md        # Evaluation method on 5 Tunisian parkings (results to fill)
├── contracts/
│   ├── api.md           # image + detection endpoints, problem codes
│   └── detector.md      # ISpaceDetector, per-option output, prompt/JSON shape for B/C
├── checklists/requirements.md
└── tasks.md             # Phase 2 (/speckit-tasks, after Med's D1 decision; not created here)
```

### Source Code (repository root)

```text
src/
├── Parkiny.Api/Modules/ParkingBuilder/
│   ├── Data/LevelImage.cs + Migrations/          # new table builder.LevelImages
│   ├── Images/                                   # upload/get/placement/delete endpoints + LevelImageService
│   └── Detection/                                # detect endpoint, ISpaceDetector, UnavailableSpaceDetector,
│                                                 # the D1 implementation, DetectionOptions (timeout, provider)
├── Parkiny.Client/Modules/ParkingBuilder/
│   ├── Canvas/ImageLayer.razor, SuggestionLayer.razor, AssistantPanel.razor
│   ├── Canvas/EditorState (+ suggestions, warnings, single undo entry for acceptance)
│   └── BuilderApi.cs                             # + image and detection calls
├── Parkiny.Client/Resources/UiText(.en).resx     # new Builder_Ai_* / Problem_* keys
├── Parkiny.Client/wwwroot/js/builder-canvas.js   # + beforeunload on/off (FR-022)
└── Parkiny.Shared/ParkingBuilder/
    ├── ImagePlacement.cs                         # image pixels ↔ board units
    ├── SuggestionFilter.cs                       # 30 % overlap rule (R5), counts
    ├── SuggestionAcceptance.cs                   # zone + code of accepted spaces (R6)
    ├── RowExpansion.cs                           # only if C: rows → spaces with auto-fill geometry
    └── LevelImageRules.cs                        # PNG/JPG magic bytes, 10 MB
tests/Parkiny.Tests/
├── Unit/ParkingBuilder/                          # placement, filter, acceptance, rows, upload rules
└── Integration/ParkingBuilder/                   # image + detect endpoints, authorization matrix rows
```

**Structure Decision**: 003 extends M1's existing folders; there is no new project. Outside M1, only
these change:
- `SqlServerFixture.ResetAsync` also clears `LevelImages`;
- `ProblemMessages` gets the new codes;
- the authorization matrix test gets the new endpoints.

## Decisions for Med (before /speckit-tasks)

| # | Decision | Options | Recommended |
|---|---|---|---|
| D1 | Detection technique (R1) | A. On-device YOLO OBB in the API (train our own: 10–40 h labelling, ~1 day GPU, AGPL question) · B. Vision API returning every space · C. Hybrid: vision API returns rows, 002 auto-fill geometry makes the spaces | **C**, if D2 allows; otherwise **A** |
| D2 | What "not kept" means in FR-024 (R1 FR-024 table) | A. Strict: no retention at all, so a vision API needs a zero-retention agreement or is out · B. No training use, and retention only for a limited abuse-monitoring period, deleted after | Med's reading of his own rule. On the sources checked, B/C need reading **B** unless a zero-retention agreement is obtained |
| D3 | Provider for B/C (only if D1 = B or C) | Azure OpenAI (terms verified today), Anthropic, Google Gemini paid tier, OpenAI (terms unverified: check the URLs in research.md first). Gemini's free tier is excluded (may train on content) | Choose after the unverified terms are checked, and after the evaluation (validation.md) runs B and C prompts on the 5 images |
| D4 | One detection at a time per Owner (R7) | A. Yes: a second while one runs is `409 detection_running` · B. No limit | **A**: protects cost and quota; the spec's flow never needs two |
| D5 | The FR-021 warning's look (R9) | A. `ConfirmDialog` (design.md "Confirmations"): "Rester" / "Continuer" · B. A small inline bar in the builder | **A**: one dialog style in the app; it names the count as Med asked |

FR-024 asks the plan to record the chosen technique and how it meets the constraint. This is open
until D1 and D2 are decided. After Med's choice, the chosen row of research.md R1 is recorded here, with
its terms link, before `/speckit-tasks`.

## Complexity Tracking

> **Fill ONLY if Constitution Check has violations that must be justified**

| Addition | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| `builder.LevelImages` with image bytes in SQL Server | FR-001–FR-005: the image belongs to the level and is shown only to its Owner | Disk or blob storage is new infrastructure; browser-only storage loses the image on another device |
| External vision API (if D1 = B or C) | Detection is the M1 AI feature (constitution IV); a hosted model needs no training | Option A needs labelled data, GPU training and C# post-processing (research.md R1) |
| ONNX Runtime + image library + model file (if D1 = A) | Runs detection inside Parkiny, so FR-024 is met without any outside service | A hosted API sends the image outside (D2) |
