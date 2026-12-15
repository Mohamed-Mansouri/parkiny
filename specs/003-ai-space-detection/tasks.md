---

description: "Task list for AI Space Detection (M1)"
---

# Tasks: AI Space Detection (M1)

**Input**: Design documents from `/specs/003-ai-space-detection/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/api.md](contracts/api.md),
[contracts/detector.md](contracts/detector.md), [quickstart.md](quickstart.md),
[validation.md](validation.md)

**Tests**: Included. Constitution principle V requires unit tests for business logic and an
integration test for every endpoint, including its authorization rules.

**Organization**: Tasks are grouped by user story so each story can be built and tested on its own.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies on unfinished tasks)
- **[Story]**: User story from spec.md (US1–US4)
- Paths follow plan.md: `src/Parkiny.Api`, `src/Parkiny.Client`, `src/Parkiny.Shared`, `tests/Parkiny.Tests`
- `R1`–`R10` refer to decisions in research.md; `D1`–`D5` to the decisions confirmed by Med in plan.md
- Jira: Epic PARK-112 "003 AI Space Detection". It has one Story for Setup & Foundation (PARK-113),
  one per user story (PARK-114 to PARK-117), and one for Polish (PARK-118). Each Story holds its tasks
  as a checklist, and its key is on the phase header.

---

## Phase 1: Setup (Shared Infrastructure) [PARK-113]

**Purpose**: Check the `claude -p` route and add the folders and configuration

- [x] T001 Spike `claude -p` (research.md R10, contracts/detector.md), findings in `specs/003-ai-space-detection/research.md` R10. Confirm on the developer machine:
  - the exact flags for print mode, JSON output, nothing readable but the image (no tools with the image in the prompt, else Read for `./image.jpg` alone; P-0083), no MCP servers, a turn limit, and user settings or memory switched off;
  - the shape of the CLI's JSON wrapper (`result`, error fields, exit codes);
  - that the model sees the JPEG (`image.jpg` in the working folder, or in the prompt);
  - its typical start-up and answer time on a 1600 px aerial test image.

  Save 3 real wrapper outputs (rows found, no rows, error) as test fixtures in `tests/Parkiny.Tests/Unit/ParkingBuilder/Fixtures/claude/`.
  **Open (P-0082)**: `claude` couldn't be run from the build session (approval not given). Scripted in `tools/claude-spike.ps1`
  (cases, timings and the lock-down check Med asked for: Read only, inside the temp folder); Med runs it on the demo machine.
  **Round 1 (P-0083)**: lockdown-read FAIL (`--allowedTools Read` approves Read everywhere), lockdown-bash PASS; rows 34.5 s.
  **Round 2**: the spike now tries Med's fixes in order (no tools + `@image.jpg`; no tools + image on stdin as stream-json;
  Read for `./image.jpg` only with `--permission-mode dontAsk`) and writes a verdict per variant.
  **Done (Med, P-0084)**: all three variants see the image and pass both lock-down lines; Med chose **notools-at**
  (`--tools ""`, `@image.jpg` in the fixed prompt, claude 2.1.340); rows 22–25 s; `Read(./image.jpg)` is the documented
  fallback (research.md R10, contracts/detector.md). The real "rows" output is the fixture `spike-rows.json` (P-0085);
  the no-rows and error fixtures are written from the same wrapper shape (fixtures README).
- [x] T002 [P] Create folders `src/Parkiny.Api/Modules/ParkingBuilder/{Images,Detection}/` and `tests/Parkiny.Tests/Unit/ParkingBuilder/Fixtures/claude/`
- [x] T003 [P] Add the `Detection` section to `src/Parkiny.Api/appsettings.json`: `Provider` `None`, `ClaudePath` `claude`, `TimeoutSeconds` 55, `MaxConcurrent` 2 (contracts/detector.md "Implementations"). Document `dotnet user-secrets set "Detection:Provider" "ClaudeCli"` in the README's Parking Builder section

---

## Phase 2: Foundational (Blocking Prerequisites) [PARK-113]

**Purpose**: Shared contracts, the `LevelImages` table, the detector seam and the test infrastructure that every story needs

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

### Shared contracts

- [x] T004 [P] Create DTOs in `src/Parkiny.Shared/ParkingBuilder/AiDtos.cs`, exactly as contracts/api.md: `LevelImageInfo`, `ImagePlacementDto`, `DetectionInfo` (`available`, `sendsImageOutside`), `DetectionResult` and `PixelRectDto`
- [x] T005 [P] Add problem codes `detection_unavailable`, `detection_timeout`, `detection_running` and the field codes `image_type`, `image_too_large` to `src/Parkiny.Shared/ParkingBuilder/BuilderProblemTypes.cs` (contracts/api.md "Problem types added by 003")

### Data (schema `builder`, R4)

- [x] T006 Create entity `LevelImage` in `src/Parkiny.Api/Modules/ParkingBuilder/Data/LevelImage.cs`, with data-model.md `LevelImage.Id`, `LevelImage.LevelId`, `LevelImage.ContentType`, `LevelImage.Bytes`, `LevelImage.PixelWidth`, `LevelImage.PixelHeight`, `LevelImage.X`, `LevelImage.Y`, `LevelImage.Scale`, `LevelImage.Rotation`, `LevelImage.Hidden`, `LevelImage.Version`, `LevelImage.UploadedAt`. Map it in `src/Parkiny.Api/Modules/ParkingBuilder/Data/ParkingBuilderDbContext.cs`:
  - unique index on `LevelImage.LevelId`;
  - cascade delete from `Level`;
  - length 20 for `LevelImage.ContentType`;
  - `varbinary(max)` for `LevelImage.Bytes`.
- [x] T007 Add migration `LevelImages` in `src/Parkiny.Api/Modules/ParkingBuilder/Data/Migrations/` (depends on T006)

### Detector seam (R2)

- [x] T008 [P] Create `ISpaceDetector`, `DetectionImage`, `PixelRect` and `DetectionUnavailableException` in `src/Parkiny.Api/Modules/ParkingBuilder/Detection/ISpaceDetector.cs` (contracts/detector.md)
- [x] T009 [P] Create `UnavailableSpaceDetector` (`IsAvailable = false`, `SendsImageOutside = false`) in `src/Parkiny.Api/Modules/ParkingBuilder/Detection/UnavailableSpaceDetector.cs`, and `DetectionOptions` (bound to the `Detection` section) in `src/Parkiny.Api/Modules/ParkingBuilder/Detection/DetectionOptions.cs`
- [x] T010 Register the detection services in `src/Parkiny.Api/Modules/ParkingBuilder/ParkingBuilderModule.cs`: `DetectionOptions`, and `ISpaceDetector` → `UnavailableSpaceDetector` unless `Provider = ClaudeCli` (that branch is added in T036) (depends on T008, T009)

### Client and tests

- [x] T011 [P] Add the 003 problem codes to `src/Parkiny.Client/Localization/ProblemMessages.cs`, with `Problem_<code>` keys in `src/Parkiny.Client/Resources/UiText.resx` and `UiText.en.resx`
- [x] T012 Extend `tests/Parkiny.Tests/Integration/SqlServerFixture.cs` `ResetAsync` to clear `builder.LevelImages` (depends on T007)
- [x] T013 [P] Create `FakeSpaceDetector` in `tests/Parkiny.Tests/Integration/ParkingBuilder/FakeSpaceDetector.cs`, and let `tests/Parkiny.Tests/Integration/ParkinyApiFactory.cs` register it in place of `ISpaceDetector`. It can return scripted rectangles or an empty list, wait for a delay, throw `DetectionUnavailableException`, honour cancellation, and set `SendsImageOutside`
- [x] T014 [P] Extend `tests/Parkiny.Tests/Integration/ParkingBuilder/BuilderTestData.cs` with a seeded level image (small PNG and JPEG byte arrays), plus test image files in `tests/Parkiny.Tests/Integration/ParkingBuilder/Images/`: a PNG, a JPEG with EXIF orientation 6, a `.txt` renamed `.png`, and a file of 10 485 761 bytes generated in the test. *Done as code, not files (P-0082): `tests/Parkiny.Tests/TestImages.cs` builds each of these, so every byte a test relies on is visible.*

**Checkpoint**: Foundation ready – user stories can start

---

## Phase 3: User Story 1 – Put a photo or plan behind a level (Priority: P1) 🎯 MVP [PARK-114]

**Goal**: The Owner uploads a PNG/JPG for the current level and sees it semi-transparent behind the drawing. They can move, scale, rotate, hide, replace and remove it, and it stays with that level. Drivers never see it.

**Independent Test**: quickstart.md scenarios 1–5 and 18; tests T015–T018 pass.

### Tests for User Story 1

- [x] T015 [P] [US1] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/LevelImageRulesTests.cs`, for data-model.md `LevelImage.ContentType`, `LevelImage.Bytes`, `LevelImage.PixelWidth`, `LevelImage.PixelHeight`:
  - PNG and JPEG are told apart by magic bytes, whatever the name;
  - other files are `image_type`;
  - 10 485 760 bytes is accepted and 10 485 761 is `image_too_large`;
  - PNG and JPEG header sizes are read correctly;
  - JPEG EXIF orientations 5–8 swap width and height.
- [x] T016 [P] [US1] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/ImagePlacementTests.cs`:
  - the upload fit puts the whole image inside the board, centred;
  - image pixel → board → image pixel round trips under scale and rotation;
  - a rotated rectangle in pixels maps to a board `Shape` with the rotation added (data-model.md `LevelImage.X`, `LevelImage.Y`, `LevelImage.Scale`, `LevelImage.Rotation`).
- [x] T017 [P] [US1] Integration tests in `tests/Parkiny.Tests/Integration/ParkingBuilder/LevelImageEndpointsTests.cs` (contracts/api.md "Level image"):
  - `PUT image` gives `200` `LevelImageInfo`, with the placement fitted and `version` 1;
  - a second `PUT` replaces the bytes, resets the placement and gives `version` 2;
  - a wrong type → `400 validation` `file: image_type`; 10 MB + 1 byte → `image_too_large`;
  - `GET image` returns the bytes with the stored `Content-Type` and `Cache-Control: private, no-store`;
  - `GET image/info`, `PUT image/placement` (scale ≤ 0 → `validation`) and `DELETE image` → `204`;
  - a level without an image → `404`; another Owner → `404`; Driver and Administrator → `403`; anonymous → `401`.
- [x] T018 [P] [US1] Integration tests in `tests/Parkiny.Tests/Integration/ParkingBuilder/LevelImageLifecycleTests.cs`:
  - deleting a level removes its image, also when the level is only soft-deleted on an ever-published parking;
  - deleting a never-published parking removes its images;
  - archiving keeps them;
  - `IParkingDirectory` and the layout `GET` never carry image data (FR-005).

### Implementation for User Story 1

- [x] T019 [P] [US1] Implement `LevelImageRules` (magic bytes, 10 MB limit, PNG/JPEG header size, JPEG EXIF orientation) in `src/Parkiny.Shared/ParkingBuilder/LevelImageRules.cs`, for data-model.md `LevelImage.ContentType`, `LevelImage.Bytes`, `LevelImage.PixelWidth`, `LevelImage.PixelHeight` (R4)
- [x] T020 [P] [US1] Implement `ImagePlacement` (fit to the board on upload; pixel ↔ board; pixel rectangle → board `Shape`) in `src/Parkiny.Shared/ParkingBuilder/ImagePlacement.cs`, reusing `Shape` from `ShapeGeometry.cs`
- [x] T021 [US1] Implement `LevelImageService` (upload/replace, get, info, placement, delete; ownership through `ParkingAccess`) in `src/Parkiny.Api/Modules/ParkingBuilder/Images/LevelImageService.cs` (depends on T006, T019, T020)
- [x] T022 [US1] Map the 5 image endpoints in `src/Parkiny.Api/Modules/ParkingBuilder/Images/LevelImageEndpoints.cs` and register them in `ParkingBuilderModule.cs`:
  - multipart part `file`, with an 11 MB request limit on the upload endpoint only (`image_too_large` above it);
  - `Cache-Control: private, no-store` on the image GET (contracts/api.md) (depends on T021).
- [x] T023 [US1] Remove level images physically:
  - when a level is deleted or soft-deleted, in `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/LevelService.cs` `DeleteAsync`;
  - when a never-published parking is deleted, in the same transaction, in `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/ParkingService.cs` `DeleteAsync` (data-model.md "Lifecycle").
- [x] T024 [P] [US1] Add `UploadLevelImageAsync`, `GetLevelImageInfoAsync`, `SaveImagePlacementAsync`, `DeleteLevelImageAsync` and the image URL helper (`?v=<version>`) to `src/Parkiny.Client/Modules/ParkingBuilder/BuilderApi.cs`
- [x] T025 [US1] Extend `src/Parkiny.Client/Modules/ParkingBuilder/Canvas/EditorState.cs` with the level image:
  - load it with the level, and drop it on a level switch;
  - the placement, hidden flag and "Ajuster l'image" mode;
  - a debounced placement save, like the layout autosave;
  - image changes are not undo steps (spec assumption).
- [x] T026 [US1] Create `ImageLayer.razor` in `src/Parkiny.Client/Modules/ParkingBuilder/Canvas/`:
  - an SVG `<image>` at 50 % opacity under the layout group, with the placement transform;
  - `pointer-events: none` outside "Ajuster l'image" (FR-002);
  - move, scale and rotate handles in that mode, reusing `builder-canvas.js`. *Changed by Med (P-0084): rotation is free while dragging, snaps to 15° only while Shift is held, and a small angle field in `AssistantPanel.razor` sets an exact value (`EditorState.SetImageRotation`).*

  Render it in `LevelCanvas.razor`.
- [x] T027 [US1] Create `AssistantPanel.razor` in `src/Parkiny.Client/Modules/ParkingBuilder/Canvas/`, in the "ASSISTANT" card of `ToolPanel.razor` (mockup 5, design.md AI colours):
  - "Détecter depuis une photo" opens upload (MudBlazor file input, PNG/JPG, with a client-side 10 MB check that gives the same messages);
  - "Ajuster l'image", "Masquer"/"Afficher", "Remplacer" and "Supprimer l'image".

  *Done with Blazor's `InputFile` opened by a real button (`wwwroot/js/builder-image.js`), not a MudBlazor input (P-0082). The image is shown through a blob URL: every `/api` call needs the `X-CSRF` header, so an `<image href="/api/…">` can't load it.*
- [x] T028 [P] [US1] Add `Builder_Ai_*` keys for US1 (card, upload, adjust, hide/show, replace, remove, type and size messages) to `src/Parkiny.Client/Resources/UiText.resx` and `UiText.en.resx`
- [x] T029 [US1] Check that `ParkingView.razor` and "Aperçu conducteur" never request the image (FR-005), and add a bUnit test in `tests/Parkiny.Tests/Unit/ParkingBuilder/BuilderImageTests.cs`: the builder shows the image layer for a level with an image; the read-only view doesn't. *Placed in `tests/Parkiny.Tests/Components/ParkingBuilder/` with the other bUnit page tests; `EditorStateImageTests.cs` (unit) covers T025 (P-0082).*

**Checkpoint**: US1 works alone: an Owner can trace by hand over a photo (the non-AI fallback).

---

## Phase 4: User Story 2 – Detect spaces and accept them all (Priority: P1) [PARK-115]

**Goal**: With an image on the level, the Owner runs detection. Row suggestions are drawn by our auto-fill geometry and shown in the AI style with the counts. "Accepter" turns them into coded spaces in one undo step, and "Ignorer" drops them. Unreviewed suggestions are protected by the warnings.

**Independent Test**: quickstart.md scenarios 6–8, 13–17; tests T030–T035 pass.

### Tests for User Story 2

- [x] T030 [P] [US2] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/RowExpansionTests.cs`, for data-model.md "Row":
  - a row of N at 90°, 60°, 45° and 0° gives N rectangles evenly along P1→P2, on the given `side`, with the `depth` as length;
  - rows outside the 1:1.5–1:3 ratio are dropped;
  - `count` 1 and 99;
  - P1 = P2 is dropped.
- [x] T031 [P] [US2] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/ClaudeAnswerParserTests.cs`:
  - on the T001 fixtures: rows parsed; `{ "rows": [] }` is none found; error wrapper → `DetectionUnavailableException`;
  - plus crafted cases: not JSON; text around the JSON; a missing field; NaN; end points outside the image; `count` 0 or 100; `angle` 30; `side` "up". Each → `DetectionUnavailableException`.
- [x] T032 [P] [US2] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/SuggestionFilterTests.cs` (FR-013, R5):
  - an overlap of 31 % of the space's area hides the suggestion; 31 % of the suggestion's own area hides it;
  - exactly 30 % of both shows it; touching edges show it; rotated shapes are handled;
  - suggestions under the 20-unit minimum are dropped and not counted;
  - the wording case: none found / none hidden / some hidden / all hidden;
  - `AlreadyDrawn` stays fixed while `Shown` goes down.
- [x] T033 [P] [US2] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/SuggestionAcceptanceTests.cs` (FR-011, R6), for data-model.md "Accepted suggestion → Space":
  - a centre inside zone A gives `ZoneId` A and the next free A code, skipping codes used on other levels;
  - a centre in no zone gives the next P code;
  - overlapping zones: the first in drawing order wins;
  - the space is Standard and in service.
- [x] T034 [P] [US2] Integration tests in `tests/Parkiny.Tests/Integration/ParkingBuilder/DetectionEndpointsTests.cs` (contracts/api.md "Detection", fake detector):
  - `GET /api/builder/detection` reflects the detector;
  - `POST image/detect` with a JPEG copy → `200` rectangles, and nothing is stored;
  - a PNG or over-2 MB copy → `validation`; a level without an image → `404`;
  - a second detection by the same Owner while one runs → `409 detection_running` (D4); a different Owner is not blocked;
  - another Owner → `404`; Driver → `403`; anonymous → `401`.
- [x] T035 [P] [US2] bUnit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/BuilderSuggestionTests.cs`:
  - the FR-023 notice is visible above "Détecter" without a click (FR and EN);
  - the result header wording in the 4 cases;
  - "Accepter" adds all the spaces, and one Undo removes them all; Redo restores them;
  - "Ignorer" adds nothing;
  - switching level with suggestions waiting opens `ConfirmDialog` with the real count: "Rester" keeps the suggestions, "Continuer" switches.

### Implementation for User Story 2

- [x] T036 [US2] Implement `ClaudeCliRowDetector` in `src/Parkiny.Api/Modules/ParkingBuilder/Detection/ClaudeCliRowDetector.cs` (contracts/detector.md "How `ClaudeCliRowDetector` runs", research.md R10):
  - temp folder with `image.jpg`;
  - `ProcessStartInfo.ArgumentList` with the flags of the chosen T001 variant, **notools-at** (contracts/detector.md step 2; P-0084), and no shell;
  - read stdout; kill the process tree on the token; delete the folder in `finally`.

  Register it when `Provider = ClaudeCli` in `ParkingBuilderModule.cs`. Add an opt-in test, skipped with a reason when `claude` isn't on PATH, in `tests/Parkiny.Tests/Integration/ParkingBuilder/ClaudeCliRowDetectorTests.cs` (depends on T001, T037, T038).
- [x] T037 [P] [US2] Implement `ClaudeAnswerParser` (CLI wrapper → rows, strict checks of contracts/detector.md "Reading the answer") in `src/Parkiny.Api/Modules/ParkingBuilder/Detection/ClaudeAnswerParser.cs`, with the fixed row instruction as a constant in `src/Parkiny.Api/Modules/ParkingBuilder/Detection/RowInstruction.cs`
- [x] T038 [P] [US2] Implement `RowExpansion` (rows → rotated rectangles with auto-fill's row geometry and ratio guard) in `src/Parkiny.Shared/ParkingBuilder/RowExpansion.cs`. Factor the row maths out of `AutoFill.cs`, keeping its tests green
- [x] T039 [P] [US2] Implement `DetectionGate` (one running detection per Owner, D4; a global cap of `MaxConcurrent`) in `src/Parkiny.Api/Modules/ParkingBuilder/Detection/DetectionGate.cs`
- [x] T040 [US2] Map `GET /api/builder/detection` and `POST …/image/detect` in `src/Parkiny.Api/Modules/ParkingBuilder/Detection/DetectionEndpoints.cs` (depends on T036, T039):
  - multipart `copy` + `width`/`height`, with a 3 MB limit; JPEG magic bytes, ≤ 2 MB;
  - the level must have an image;
  - 55 s linked to `RequestAborted`;
  - `DetectionUnavailableException` → `503 detection_unavailable`; timeout → `504 detection_timeout`; gate busy → `409 detection_running`;
  - rectangles outside the copy are dropped; nothing is stored.
- [x] T041 [P] [US2] Implement `SuggestionFilter` (Sutherland–Hodgman intersection and shoelace area in `ShapeGeometry.cs`, the 30 % rule, the 20-unit minimum, `Shown`/`AlreadyDrawn`, the wording case) in `src/Parkiny.Shared/ParkingBuilder/SuggestionFilter.cs`
- [x] T042 [P] [US2] Implement `SuggestionAcceptance` (zone by centre, next zone code or P code from the parking's used codes) in `src/Parkiny.Shared/ParkingBuilder/SuggestionAcceptance.cs`, reusing the code helpers of `AutoFill.cs`/`ZoneLetters.cs`
- [x] T043 [P] [US2] Add `makeDetectionCopy(imageUrl)` to `src/Parkiny.Client/wwwroot/js/builder-canvas.js`: `createImageBitmap` with EXIF orientation, a canvas whose long side is ≤ 1600 px, then a JPEG blob plus its width and height. Add `setLeaveGuard(on)` for the `beforeunload` prompt (FR-022)
- [x] T044 [US2] Add `GetDetectionInfoAsync` and `DetectAsync(copy, width, height, token)` to `BuilderApi.cs`, then extend `EditorState.cs` with suggestions (depends on T041, T042, T043):
  - run detection;
  - scale copy pixels to stored pixels;
  - map through `ImagePlacement`;
  - filter with `SuggestionFilter`;
  - hold `Shown`/`AlreadyDrawn`;
  - "accept all" as **one** undo entry, then the normal autosave;
  - "ignore all";
  - waiting suggestions follow the image placement;
  - drop them on a new detection or on an image replace or remove.
- [x] T045 [US2] Create `SuggestionLayer.razor` in `src/Parkiny.Client/Modules/ParkingBuilder/Canvas/` and render it in `LevelCanvas.razor`, as in mockup 5:
  - dashed `#7A5AF8` outline and `#F6F2FE` fill;
  - a header "Suggestion IA · <wording>" with "Accepter" (filled AI colour) and "Ignorer".
- [x] T046 [US2] Add "Détecter" and the FR-023 notice line (always visible, from `DetectionInfo.sendsImageOutside`) to `AssistantPanel.razor`
- [x] T047 [US2] Unreviewed-suggestion warnings (FR-021, FR-022, D5):
  - `ConfirmDialog` with the real count, "Rester"/"Continuer", before a level switch (`LevelTabs`), a new detection, and an image replace or remove;
  - `NavigationManager.RegisterLocationChangingHandler` for leaving the builder, in `Builder.razor`;
  - `setLeaveGuard` on only while suggestions wait.
- [x] T048 [P] [US2] Add `Builder_Ai_*` keys for US2 to `UiText.resx` and `UiText.en.resx`:
  - the notice text (contracts/api.md "FR-023 notice");
  - the 4 result wordings (contracts/api.md "Result wording");
  - Détecter, Accepter, Ignorer;
  - the warning "N suggestions non traitées seront perdues" / "N unreviewed suggestions will be lost", with Rester / Continuer.

*Done in P-0084, with these choices:*
- *T031 (updated in P-0085): `spike-rows.json` is Med's real spike output on the eval image (28 rows, 294 spaces), parsed and expanded by the tests; `rows.json`, `norows.json` and `error.json` are written by hand from the same wrapper shape (see the fixtures README). A ```` ```json ```` fence around the rows is tolerated, any other text is not.*
- *T035: in `tests/Parkiny.Tests/Components/ParkingBuilder/` with the other bUnit page tests; `EditorStateDetectionTests.cs` (unit) covers T044.*
- *T036: the opt-in test runs only with `PARKINY_CLAUDE_TESTS=1` and `claude` on PATH (on the eval image), so a normal `dotnet test` never starts Claude Code.*
- *T039: when the global cap (`MaxConcurrent`) is full, another Owner gets `503 detection_unavailable` (the detector can't be used right now); `409 detection_running` stays for the Owner's own second detection.*
- *T041: a suggestion not wholly on the board is dropped and not counted, like one under 20 units (it couldn't become a space). After the image is moved, "Accepter" adds only the suggestions on the board; any others stay waiting.*
- *T043: `makeDetectionCopy` and `setLeaveGuard` are in `builder-image.js` (the page's image module), not `builder-canvas.js`.*
- *T044: the running state, the 10 s line (calm wording, P-0084), "Annuler" and the 60 s stop are already wired here with the problem messages; US4 (T055–T058) adds its tests and the injected `TimeProvider`.*
- *T045: the header ("Suggestion IA · …", "Accepter", "Ignorer") is `SuggestionBar.razor` above the canvas; `SuggestionLayer.razor` draws the rectangles in the SVG. The wording uses the singular when a number is 1.*

**Checkpoint**: US1 + US2: the AI feature works end to end with "accept all".

---

## Phase 5: User Story 3 – Review suggestions one by one (Priority: P2) [PARK-116]

**Goal**: The Owner accepts or ignores a single suggestion, or adjusts one (move, resize, rotate) before accepting it. The count follows the suggestions still waiting.

**Independent Test**: quickstart.md scenario 12; tests T049–T050 pass.

### Tests for User Story 3

- [x] T049 [P] [US3] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/EditorStateSuggestionTests.cs`:
  - accepting one adds one space and gives one undo entry;
  - ignoring one adds nothing;
  - an adjusted suggestion is accepted with its adjusted geometry and keeps the AI style until then;
  - `Shown` goes down by one each time and `AlreadyDrawn` doesn't change;
  - the last one accepted or ignored clears the layer and its header.
- [x] T050 [P] [US3] bUnit test in `tests/Parkiny.Tests/Unit/ParkingBuilder/BuilderSuggestionTests.cs`: selecting a suggestion shows its own "Accepter"/"Ignorer" and the handles; drawing tools still work while suggestions wait

### Implementation for User Story 3

- [x] T051 [US3] Extend `EditorState.cs` with single-suggestion selection, accept one (one undo entry), ignore one, and move/resize/rotate of a suggestion through the existing drag code; mark it `Adjusted` (data-model.md `SpaceSuggestion.Adjusted`)
- [x] T052 [US3] Extend `SuggestionLayer.razor`: a click selects a suggestion; it shows the handles and a small accept/ignore bar next to it (AI colours); the header count updates
- [x] T053 [P] [US3] Add `Builder_Ai_*` keys for the single accept/ignore labels and tooltips to `UiText.resx` and `UiText.en.resx`

*Done in P-0085, with these choices:*
- *T050: in `tests/Parkiny.Tests/Components/ParkingBuilder/BuilderSuggestionTests.cs` with the US2 page tests.*
- *T051: a suggestion is selected on its own (selecting it clears the element selection and back). Move and resize use the same steps as a space (10 units; `Resized` is shared with the element drag); rotation is free like the image, Shift snaps to 15° (Med, P-0087), and an accepted suggestion keeps its exact angle and keep it on the board. The adjusted rectangle is stored back in image pixels, so it still follows the image. Adjusting is not an undo step (a suggestion isn't part of the layout); accepting is. A suggestion not wholly on the board can't be accepted alone ("Accepter" is disabled in its bar).*
- *T052: a press on a suggestion with the select tool selects it and starts moving it; with a drawing tool, or in "Ajuster l'image", the layer lets the pointer through. The small bar is drawn next to the suggestion's top-right corner at a fixed screen size. The last suggestion accepted or ignored clears the header.*

**Checkpoint**: The full review flow works.

---

## Phase 6: User Story 4 – When the AI can't help (Priority: P2) [PARK-117]

**Goal**: Unavailable, slow (a line at 10 s, a stop at 60 s), none found, or already running: each case gives a clear message, the layout is unchanged, detection can be cancelled or run again, and manual drawing keeps working.

**Independent Test**: quickstart.md scenarios 9–11; tests T054–T055 pass.

### Tests for User Story 4

- [x] T054 [P] [US4] Integration tests in `tests/Parkiny.Tests/Integration/ParkingBuilder/DetectionFallbackTests.cs` (fake detector):
  - nothing configured (`UnavailableSpaceDetector`) → `503 detection_unavailable` and `available: false`;
  - the detector throws → `503`;
  - the detector is slower than the limit (set to 2 s in the test) → `504 detection_timeout`;
  - the client aborts → the detector's token is cancelled and the gate is released;
  - none found → `200` with `spaces: []`.
- [x] T055 [P] [US4] bUnit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/BuilderDetectionFallbackTests.cs`, with a fake time provider:
  - the line « Analyse en cours, cela peut prendre jusqu'à une minute… » with "Annuler" appears at 10 s;
  - at 60 s it shows « La détection a pris trop de temps » and the request is cancelled;
  - "Annuler" stops it;
  - unavailable, none found and `detection_running` each show their message, with no suggestion layer;
  - drawing a space by hand works while detection runs;
  - the image stays.

### Implementation for User Story 4

- [x] T056 [US4] Add the detection timing to `EditorState.cs` with an injected `TimeProvider`: the 10 s "can take up to a minute" state (P-0084 wording), a 60 s cancel, "Annuler", and the outcome states (unavailable, timeout, none found, running) mapped from the problem codes; nothing in the layout changes
- [x] T057 [US4] Show the states in `AssistantPanel.razor`: progress, the 10 s line with "Annuler", and each message with "Réessayer" (run again); "Détecter" is disabled while detection runs in this tab
- [x] T058 [P] [US4] Add `Builder_Ai_*` keys for US4 to `UiText.resx` and `UiText.en.resx`: the 10 s line « Analyse en cours, cela peut prendre jusqu'à une minute… » / "Analysing, this can take up to a minute…" (added in P-0084 with US2), « La détection a pris trop de temps » / "Detection took too long", unavailable and draw by hand, « Aucune place détectée » / "No space detected", already running, Annuler, Réessayer

*Done in P-0085, with these choices:*
- *T054: the timeout test sets `Detection:TimeoutSeconds` to 2 on a copy of the test API (`WithWebHostBuilder`); the client-abort test checks the detector's token is cancelled and the Owner can detect again (not `409`).*
- *T055: in `tests/Parkiny.Tests/Components/ParkingBuilder/BuilderDetectionFallbackTests.cs`, with `ManualTimeProvider` (a test clock in `Unit/ParkingBuilder/`) given to the page through DI. `detection_running` is produced by a real second request of the same Owner.*
- *T056: `EditorState.RunDetectionAsync` owns the clock (10 s line, 60 s stop, "Annuler"); the page only makes the copy and calls the API. The problem codes are mapped to messages by the existing `Problem_*` keys; none found stays a result wording, not a message.*
- *T057: "Réessayer" follows every message (failure, none found, all already drawn) and runs "Détecter" again.*
- *T058: only `Builder_Ai_Retry`/`RetryHint` were new; the other US4 texts already existed (US2).*

**Checkpoint**: All four stories work; constitution IV fallback verified.

---

## Phase 7: Polish & Cross-Cutting Concerns [PARK-118]

- [x] T059 [P] Add the 7 new endpoints to `tests/Parkiny.Tests/Integration/Core/AuthorizationMatrixTests.cs` (anonymous, onboarding, each role, suspended; SC-005)
- [x] T060 [P] Extend `tests/Parkiny.Tests/Unit/Core/SecurityPassTests.cs`:
  - no `IsInRole` under `Images/` and `Detection/`;
  - every new endpoint has policy `ParkingOwner`;
  - `ClaudeCliRowDetector` uses `ArgumentList` and never a shell (`cmd`, `powershell`, `/bin/sh`);
  - no hard-coded text in the new razor files (keys checked by `UiTextTests`).
- [x] T061 [P] Performance test in `tests/Parkiny.Tests/Unit/ParkingBuilder/SuggestionFilterPerformanceTests.cs`: filter and acceptance for 300 spaces × 100 suggestions take under 50 ms (plan.md "Performance Goals")
- [x] T062 Run the evaluation of `specs/003-ai-space-detection/validation.md` part 1 and record the results there. No result is written before it is measured:
  - one test image, `eval/1-tunis-city-geant.jpg` (Med, P-0087: no other eval images; angled spaces, a full parking and an indoor plan are future work), hand count by Med;
  - C × 3 runs, plus B's prompt × 1, through `claude -p` (`tools/claude-eval.ps1`).
- [x] T063 Update `specs/design/design.md` with the builder's AI assistant: card states, notice line, image controls, suggestion layer and header, single-suggestion bar, and the warning dialog. Add 003 to the README Parking Builder section (`claude -p` prerequisite, test images only, FR-024 future work)
- [x] T064 Check the builder at 1536 × 730, 1024 and 768 px with the image and suggestions shown (no page scroll, panels fit), then run quickstart.md scenarios 1–18 in French and English. Record the results in `specs/003-ai-space-detection/validation.md` part 2

*Done in P-0087, with these choices:*
- *T059: the matrix sends a multipart form for the upload and the detection, and puts an image on the level for the endpoints that need one; it now covers 35 endpoints (20 builder).*
- *T060: the module-wide checks already covered `Images/` and `Detection/` (no `IsInRole`, policy `ParkingOwner` on all 20 builder endpoints, no hard-coded razor text); a new check reads `ClaudeCliRowDetector.cs`: `ArgumentList`, `UseShellExecute = false`, no `Arguments` string, no shell name.*
- *T061: best of 10 runs after a warm-up, in a test collection that runs alone (measured about 7 ms; under the whole parallel suite the timing said nothing).*
- *T062 (closed without the measured run, Med, P-0088): the evaluation is limited to one image (P-0087), and validation.md part 1 records Med's manual result from the US2 check (all double rows and both edge rows found, about 300 spaces, small offsets). The measured evaluation (hand count, precision/recall, 3 runs) is future work; `tools/claude-eval.ps1` (C × 3 and B × 1 with the detector's prompt and flags, kept in step by `EvaluationScriptTests`) stays for it.*
- *T063: design.md "AI assistant" paragraph under mockup 5; README Parking Builder section (prerequisite, test images only, future work).*
- *T064: checked by Med (P-0088): 1536 × 730, 1024 and 768 px, quickstart 1–18 in FR and EN, OK.*
- *Also in P-0087 (Med's US3 + US4 check): suggestions rotate freely, Shift = 15°, exact angle kept on accept; the upload help line for underground or covered levels (`Builder_Ai_UploadPlanHint`).*

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: none. T001 (spike) blocks T036 only.
- **Foundational (Phase 2)**: after Setup. It blocks all stories.
- **US1 (Phase 3)**: after Foundational.
- **US2 (Phase 4)**: after US1 (it needs the stored image, `ImagePlacement`, `AssistantPanel`, `ImageLayer`).
- **US3 (Phase 5)**: after US2 (suggestions in `EditorState`, `SuggestionLayer`).
- **US4 (Phase 6)**: after US2's detect endpoint (T040) and `AssistantPanel` "Détecter" (T046). It can run in parallel with US3.
- **Polish (Phase 7)**: after the stories you want to ship. T062 needs T036–T038 (it can start right after them, before the UI is done).

### Within Each User Story

- Tests first, and they must fail before implementation.
- Shared pure code → services → endpoints → client state → components → resource keys.

### Parallel Opportunities

- Setup: T002, T003 (and T001 by whoever has Claude Code signed in).
- Foundational: T004, T005, T008, T009, T011, T013, T014 together; T006 → T007 → T012; T010 after T008, T009.
- US1: tests T015–T018 together; T019, T020, T024, T028 together.
- US2: tests T030–T035 together; T037, T038, T039, T041, T042, T043, T048 together.
- After US2: US3 and US4 in parallel; T062 (evaluation) as soon as T036–T038 are done.

---

## Parallel Example: User Story 2

```text
Task: "T030 Unit tests for RowExpansion in tests/Parkiny.Tests/Unit/ParkingBuilder/RowExpansionTests.cs"
Task: "T031 Unit tests for ClaudeAnswerParser in tests/Parkiny.Tests/Unit/ParkingBuilder/ClaudeAnswerParserTests.cs"
Task: "T032 Unit tests for SuggestionFilter in tests/Parkiny.Tests/Unit/ParkingBuilder/SuggestionFilterTests.cs"
Task: "T033 Unit tests for SuggestionAcceptance in tests/Parkiny.Tests/Unit/ParkingBuilder/SuggestionAcceptanceTests.cs"
Task: "T038 RowExpansion in src/Parkiny.Shared/ParkingBuilder/RowExpansion.cs"
Task: "T041 SuggestionFilter in src/Parkiny.Shared/ParkingBuilder/SuggestionFilter.cs"
Task: "T042 SuggestionAcceptance in src/Parkiny.Shared/ParkingBuilder/SuggestionAcceptance.cs"
```

---

## Implementation Strategy

### MVP First (US1 + US2)

1. Phase 1 Setup (with the T001 spike) → Phase 2 Foundational
2. Phase 3 (US1): the image behind a level. This is already the manual fallback.
3. Phase 4 (US2): detect and accept all.
4. **Stop and validate**: quickstart.md scenarios 1–8, and the evaluation (T062).
5. Demo.

### Incremental Delivery

1. MVP (US1 + US2)
2. + US3, one by one → validate scenario 12
3. + US4, fallback and timing → validate scenarios 9–11
4. Polish

### Team of 4

1. Everyone: Setup + Foundational (T001 by the person with Claude Code signed in).
2. Then: A = US1 server (T015, T017–T018, T021–T023); B = US1 client (T016, T020, T024–T029); C = T030–T031, T036–T040; D = T032–T033, T041–T042.
3. Then: A = US4; B = US2 client (T043–T048); C = T062 evaluation; D = US3.
4. Merge each story when its tests pass (merge commits, no squash).
