---

description: "Task list for the Parking Builder (M1)"
---

# Tasks: Parking Builder (M1)

**Input**: Design documents from `/specs/002-parking-builder/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/api.md](contracts/api.md),
[contracts/services.md](contracts/services.md), [contracts/navigation.md](contracts/navigation.md),
[quickstart.md](quickstart.md)

**Tests**: Included. Constitution principle V requires unit tests for business logic and an
integration test for every endpoint, including its authorization rules (research.md B16).

**Organization**: Tasks are grouped by user story so each story can be built and tested on its own.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies on unfinished tasks)
- **[Story]**: User story from spec.md (US1–US8)
- Paths follow plan.md: `src/Parkiny.Api`, `src/Parkiny.Client`, `src/Parkiny.Shared`, `tests/Parkiny.Tests`
- `B1`–`B16` refer to decisions in research.md; `D1`–`D8` to the decisions confirmed by Med in plan.md
- Jira: Epic PARK-101 "002 Parking Builder". It has one Story for Setup & Foundation (PARK-110), one per
  user story, and one for Polish (PARK-111). Each Story holds its tasks as a checklist, and its key is
  on the phase header.

---

## Phase 1: Setup (Shared Infrastructure) [PARK-110]

**Purpose**: Add the new client library and the M1 folders

- [X] T001 Vendor Leaflet 1.9 (`leaflet.js`, `leaflet.css`, `images/`) into `src/Parkiny.Client/wwwroot/lib/leaflet/` with its licence file, and reference the CSS and JS in `src/Parkiny.Client/wwwroot/index.html` (no CDN, B11). Leaflet 1.9.4 (dist, copied by Med); the pin is an SVG icon, so `images/` is shipped but not used by the map picker
- [X] T002 [P] Create folders `src/Parkiny.Shared/ParkingBuilder/`, `src/Parkiny.Api/Modules/ParkingBuilder/{Data,Parkings,Layouts,Contracts}/`, `src/Parkiny.Client/Modules/ParkingBuilder/{Pages,Layout,Canvas,Components}/`, `tests/Parkiny.Tests/Unit/ParkingBuilder/`, `tests/Parkiny.Tests/Integration/ParkingBuilder/` (replace the 001 `.gitkeep` files)

---

## Phase 2: Foundational (Blocking Prerequisites) [PARK-110]

**Purpose**: Shared contracts, schema `builder`, module wiring and test infrastructure every story needs

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

### Shared contracts

- [X] T003 [P] Create enums `ParkingStatus`, `SpaceType`, `AisleDirection`, `EntranceKind` in `src/Parkiny.Shared/ParkingBuilder/Enums.cs` (values of data-model.md `Parking.Status`, `Space.Type`, `Aisle.Direction`, `Entrance.Kind`), serialized as strings
- [X] T004 [P] Create problem type constants `publish_incomplete`, `has_future_bookings`, `not_published`, `parking_published`, `spaces_booked`, `duplicate_space_code` in `src/Parkiny.Shared/ParkingBuilder/BuilderProblemTypes.cs` (contracts/api.md "Problem types added by M1")
- [X] T005 [P] Create DTOs `SaveParkingRequest`, `CreateParkingRequest` (+ `firstLevelName`), `OpeningPeriodDto`, `ParkingSummary`, `ParkingDetails`, `LevelSummary`, `LevelNameRequest`, `LevelOrderRequest`, `LevelLayout` (`ZoneDto`, `SpaceDto`, `AisleDto`, `EntranceDto`) in `src/Parkiny.Shared/ParkingBuilder/Dtos.cs`, exactly as contracts/api.md
- [X] T006 [P] Create `Board` constants in `src/Parkiny.Shared/ParkingBuilder/Board.cs`: 2400 × 1400 units, snap 10, zoom 25–200 %, minimum selectable size 20 units (B5, B6, D8)

### Data (schema `builder`, B1, B2)

- [X] T007 [P] Create entities `Parking` and `OpeningPeriod` in `src/Parkiny.Api/Modules/ParkingBuilder/Data/Parking.cs` and `src/Parkiny.Api/Modules/ParkingBuilder/Data/OpeningPeriod.cs` with data-model.md `Parking.Id`, `Parking.OwnerId`, `Parking.Name`, `Parking.Address`, `Parking.Latitude`, `Parking.Longitude`, `Parking.AlwaysOpen`, `Parking.Status`, `Parking.EverPublished`, `Parking.CreatedAt`, `Parking.UpdatedAt`, `OpeningPeriod.ParkingId`, `OpeningPeriod.DayOfWeek`, `OpeningPeriod.Opens`, `OpeningPeriod.Closes`
- [X] T008 [P] Create entities `Level`, `Zone`, `Space`, `Aisle`, `Entrance` in `src/Parkiny.Api/Modules/ParkingBuilder/Data/` (one file each) with data-model.md `Level.Name`, `Level.Position`, `Level.RemovedAt`, `Zone.Letter`, `Zone.SpaceCount`, `Zone.Angle`, `Space.ZoneId`, `Space.Code`, `Space.Type`, `Space.OutOfService`, `Space.RemovedAt`, `Space.ParkingId` (denormalised), `Aisle.Direction`, `Entrance.Kind`, and the shape fields `X`, `Y`, `Width`, `Length`, `Rotation`
- [X] T009 Create `ParkingBuilderDbContext` in `src/Parkiny.Api/Modules/ParkingBuilder/Data/ParkingBuilderDbContext.cs`: default schema `builder`, own migrations history table `builder.__EFMigrationsHistory`; lengths of data-model.md `Parking.Name`, `Parking.Address`, `Level.Name`, `Zone.Letter`, `Space.Code`; `decimal(9,6)` for `Parking.Latitude`/`Parking.Longitude`; enums as strings; index (`Parking.OwnerId`, `Parking.Status`); key (`OpeningPeriod.ParkingId`, `OpeningPeriod.DayOfWeek`); unique index (`Space.ParkingId`, `Space.Code`) filtered `RemovedAt IS NULL`; `Space.ZoneId` and `Space.ParkingId` `NO ACTION` (the layout save nulls `ZoneId` before deleting a zone); cascades from Parking and Level (data-model.md "Relationships") (depends on T007, T008)
- [X] T010 Add migration `InitialBuilder` in `src/Parkiny.Api/Modules/ParkingBuilder/Data/Migrations/` (depends on T009)

### Module wiring

- [X] T011 [P] Create `IFutureBookings` and `NoFutureBookings` in `src/Parkiny.Api/Modules/ParkingBuilder/Contracts/IFutureBookings.cs` and `src/Parkiny.Api/Modules/ParkingBuilder/Contracts/NoFutureBookings.cs` (contracts/services.md, B8)
- [X] T012 [P] Create `ParkingAccess` in `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/ParkingAccess.cs`: loads a parking (and optionally a level that isn't removed) with `OwnerId == ICurrentUser.UserId && Status != Archived`, otherwise `404 not_found` (B15, FR-004, FR-023); no `IsInRole`
- [X] T013 Create `ParkingBuilderModule` (`AddParkingBuilder()`, `IModuleEndpoints` mapping group `/api/builder` with `RequireAuthorization(Policies.ParkingOwner)`) in `src/Parkiny.Api/Modules/ParkingBuilder/ParkingBuilderModule.cs`: `ParkingBuilderDbContext` on `ConnectionStrings:Parkiny`, `IFutureBookings` → `NoFutureBookings`; wire it in `src/Parkiny.Api/Program.cs` and migrate the new context in Development (depends on T009, T011)
- [X] T014 [P] Add the six M1 codes to `src/Parkiny.Client/Localization/ProblemMessages.cs` with `Problem_<code>` keys in `src/Parkiny.Client/Resources/UiText.resx` and `UiText.en.resx`; `publish_incomplete` lists one line per `missing` code (`PublishMissing_<code>` keys) and `spaces_booked` / `duplicate_space_code` name the `codes` (design.md "Language")
- [X] T015 [P] Create the typed client `BuilderApi` in `src/Parkiny.Client/Modules/ParkingBuilder/BuilderApi.cs` (uses the 001 `HttpClient` with CSRF and error handlers) and register it in `src/Parkiny.Client/Program.cs`; each story adds its calls

### Test infrastructure

- [X] T016 Extend `tests/Parkiny.Tests/Integration/SqlServerFixture.cs` to apply `ParkingBuilderDbContext` migrations and clear the `builder` tables in `ResetAsync` (B16)
- [X] T017 [P] Create `FakeFutureBookings` in `tests/Parkiny.Tests/Integration/ParkingBuilder/FakeFutureBookings.cs` (marks chosen space ids or parkings as booked) and let `ParkinyApiFactory` replace `IFutureBookings` with it in `tests/Parkiny.Tests/Integration/ParkinyApiFactory.cs`
- [X] T018 [P] Create `BuilderTestData` in `tests/Parkiny.Tests/Integration/ParkingBuilder/BuilderTestData.cs`: seed an Owner's parking (draft, published, ever published, archived) with levels and layout directly through `ParkingBuilderDbContext`, and a helper that runs one request as owner, other owner, Driver, Administrator, anonymous and suspended

**Checkpoint**: Foundation ready – user stories can start

---

## Phase 3: User Story 1 – Create a parking (Priority: P1) 🎯 MVP [PARK-102]

**Goal**: A Parking Owner creates a draft parking (name, address, map pin, opening hours) with one level and can change its details later.

**Independent Test**: quickstart.md scenarios 1–2; tests T019–T021 pass.

### Tests for User Story 1

- [X] T019 [P] [US1] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/OpeningHoursTests.cs`: one period per day, close = open refused, close < open crosses midnight, Friday 18:00–02:00 open at Saturday 01:00 whatever Saturday says, closed at Saturday 02:00, `AlwaysOpen`, day without a period closed (FR-025, B10)
- [X] T020 [P] [US1] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/ParkingValidationTests.cs`: trimming and lengths of data-model.md `Parking.Name`, `Parking.Address`, `Level.Name` (first level); ranges of `Parking.Latitude`, `Parking.Longitude`; location may be empty on save; errors keyed `name`, `address`, `location`, `periods`, `firstLevelName` (B13)
- [X] T021 [P] [US1] Integration tests in `tests/Parkiny.Tests/Integration/ParkingBuilder/ParkingEndpointsTests.cs`: `POST /api/builder/parkings` → `201` Draft with one level at position 0 owned by the caller; invalid body → `400 validation` per field; `GET`/`PUT /api/builder/parkings/{id}` (PUT keeps the status of a draft and of a published parking, replaces opening periods, keeps periods when `alwaysOpen` is set); other owner → `404`; Driver and Administrator → `403`; anonymous → `401`; suspended → `403 account_suspended`

### Implementation for User Story 1

- [X] T022 [P] [US1] Create `OpeningHours` in `src/Parkiny.Shared/ParkingBuilder/OpeningHours.cs`: `TryParse(periods)` / `IsValid(periods)` and `IsOpen(alwaysOpen, periods, at)` with the midnight rule (data-model.md `OpeningPeriod.DayOfWeek`, `OpeningPeriod.Closes`; B10)
- [X] T023 [P] [US1] Create `ParkingValidation` in `src/Parkiny.Shared/ParkingBuilder/ParkingValidation.cs` for `SaveParkingRequest` and `CreateParkingRequest` (data-model.md `Parking.Name`, `Parking.Address`, `Parking.Latitude`, `Parking.Longitude`, `Level.Name`), same pattern as 001 R9, using `OpeningHours.IsValid`
- [X] T024 [US1] Create `ParkingService` (create, get, update) in `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/ParkingService.cs`: create sets `Parking.Status` Draft and one level (FR-002); update keeps the status (FR-003) and replaces `OpeningPeriod` rows; `ParkingDetails` with levels in tab order, `spaceCodes` and `zoneLetters` used in the parking (contracts/api.md)
- [X] T025 [US1] Create endpoints `POST /api/builder/parkings`, `GET` and `PUT /api/builder/parkings/{id}` in `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/ParkingEndpoints.cs` (validation via T023, access via `ParkingAccess`)
- [X] T026 [P] [US1] Create `src/Parkiny.Client/wwwroot/js/map-picker.js`: Leaflet map with OpenStreetMap tiles and "© OpenStreetMap contributors", centred on Tunisia when there is no pin, click or drag to place the pin, reports the position to .NET; reports a load failure so the form still saves (B11, spec edge case); no geocoding (FR-001)
- [X] T027 [P] [US1] Create `src/Parkiny.Client/Modules/ParkingBuilder/Components/MapPicker.razor` (JS module import, two-way latitude/longitude, "map unavailable" message) and `src/Parkiny.Client/Modules/ParkingBuilder/Components/OpeningHoursEditor.razor` ("Ouvert 24h/24, 7j/7" switch; per day "Fermé" or open/close times; hint for a period that crosses midnight; error when close = open)
- [X] T028 [US1] Create `src/Parkiny.Client/Modules/ParkingBuilder/Pages/ParkingDetailsPage.razor` (named so it doesn't clash with the `ParkingDetails` DTO; `/parkings/new` and `/parkings/{id}/details`, Parking Owner policy, app frame): name, address (free text), `MapPicker`, `OpeningHoursEditor`, first level name on create; field errors from `ParkingValidation` and from the API; saving a new parking navigates to `/parkings/{id}/builder` (contracts/navigation.md)
- [X] T029 [US1] Add `Parkings_*` keys used by T027–T028 to `src/Parkiny.Client/Resources/UiText.resx` and `UiText.en.resx`

**Checkpoint**: Owners can create a parking and edit its details

---

## Phase 4: User Story 2 – List my parkings (Priority: P1) [PARK-103]

**Goal**: "Mes parkings" lists the Owner's non-archived parkings with status and counts, replaces the `/owner` placeholder and is the entry to M1.

**Independent Test**: quickstart.md scenarios 3–4; tests T030–T031 pass.

### Tests for User Story 2

- [X] T030 [P] [US2] Integration tests in `tests/Parkiny.Tests/Integration/ParkingBuilder/ParkingListTests.cs`: `GET /api/builder/parkings` returns only the caller's parkings, not archived, newest first, with counts of spaces that aren't removed (total, PMR, electric; out-of-service counted; data-model.md "Derived values"); two Owners see disjoint lists; access matrix as T021
- [X] T031 [P] [US2] Update `tests/Parkiny.Tests/Unit/Core/NavigationTests.cs` (`Nav_Parkings` and the Parking Owner shortcut point to `/parkings`, and the route exists) and `tests/Parkiny.Tests/Unit/Core/RouteGuardTests.cs` (`/parkings` instead of `/owner`)

### Implementation for User Story 2

- [X] T032 [US2] Add `ListAsync` to `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/ParkingService.cs` (filters data-model.md `Parking.OwnerId`, `Parking.Status` ≠ Archived; counts by `Space.Type` where `Space.RemovedAt` is null) and `GET /api/builder/parkings` in `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/ParkingEndpoints.cs`
- [X] T033 [US2] Create `src/Parkiny.Client/Modules/ParkingBuilder/Pages/MyParkings.razor` (`/parkings`, Parking Owner policy, app frame): one row/card per parking with name, status chip (Brouillon / Publié), counts; open in the builder; link to details; empty state with "Créer un parking"; usable at 360 px (FR-005)
- [X] T034 [US2] Point `Nav_Parkings` and the Parking Owner home shortcut to `/parkings` in `src/Parkiny.Shared/Core/Navigation.cs` (`Navigation.Items`) and `src/Parkiny.Client/Modules/Core/Shortcuts.cs`, and delete `src/Parkiny.Client/Modules/Core/Pages/OwnerHome.razor` (contracts/navigation.md "Menu and home")
- [X] T035 [US2] Add the `Parkings_*` keys used by T033 to `src/Parkiny.Client/Resources/UiText.resx` and `UiText.en.resx`

**Checkpoint**: US1 + US2 = MVP: Owners create and list their parkings

---

## Phase 5: User Story 3 – Draw a level (Priority: P1) [PARK-104]

**Goal**: On desktop and tablet, the Owner draws zones, spaces, aisles and entrances/exits on a level, edits a space's code, type and out-of-service flag, and every change is saved automatically.

**Independent Test**: quickstart.md scenarios 5–6; tests T036–T039 pass.

### Tests for User Story 3

- [X] T036 [P] [US3] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/LayoutValidationTests.cs`: code characters, length and upper-casing (data-model.md `Space.Code`); duplicate codes inside one layout; width/length > 0 and inside the board; values of `Space.Type`, `Aisle.Direction`, `Entrance.Kind`, `Zone.Angle`; `Zone.SpaceCount` > 0 when set; errors keyed `spaces[3].code` etc.
- [X] T037 [P] [US3] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/ZoneLettersTests.cs`: next free letter in the parking (A…Z, then AA, AB…), letters used on other levels skipped (B7, D2)
- [X] T038 [P] [US3] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/EditorStateTests.cs`: snap to 10 units, move/resize/rotate keep shapes inside the board, new elements get GUIDs, placed space gets a free code and type Standard, delete removes the selection, footer counts (spaces, PMR, electric), autosave state Saving → Saved / Not saved with retry, 1 s debounce (B3, B4, B5)
- [X] T039 [P] [US3] Integration tests in `tests/Parkiny.Tests/Integration/ParkingBuilder/LayoutEndpointsTests.cs`: `GET`/`PUT …/levels/{levelId}/layout` round-trip; whole replace inserts, updates and removes; code used on another level → `409 duplicate_space_code` with `codes` and nothing saved; zone letter used on another level → `400 validation` (`zones[i].letter`); element id of another level or parking → `400 validation`; removal in an ever-published parking sets `Space.RemovedAt` and keeps the row, zones/aisles/entrances deleted, `Space.ZoneId` set to null; last save wins on two consecutive PUTs; level of another owner or archived parking → `404`; access matrix as T021

### Implementation for User Story 3

- [X] T040 [P] [US3] Create `LayoutValidation` in `src/Parkiny.Shared/ParkingBuilder/LayoutValidation.cs` (data-model.md `Space.Code`, `Space.Type`, `Space.Width`, `Space.Length`, `Zone.Letter`, `Zone.SpaceCount`, `Zone.Angle`, `Aisle.Direction`, `Entrance.Kind`; board limits from `Board`, B13)
- [X] T041 [P] [US3] Create `ZoneLetters.Next(usedLetters)` in `src/Parkiny.Shared/ParkingBuilder/ZoneLetters.cs` (B7, D2)
- [X] T042 [US3] Create `LayoutService` in `src/Parkiny.Api/Modules/ParkingBuilder/Layouts/LayoutService.cs`: `GetAsync` (elements that aren't removed); `SaveAsync` diffs the request against stored rows in one transaction, upper-cases codes, refuses duplicate codes in the parking (`duplicate_space_code` with `codes`), zone letters used on another level and foreign ids (`validation`), asks `IFutureBookings.BookedSpacesAsync` for removed spaces (`spaces_booked` with `codes`), soft-deletes spaces when `Parking.EverPublished` (data-model.md `Space.RemovedAt`, B9), deletes zones (after setting `Space.ZoneId` to null for their spaces), aisles and entrances physically; last save wins (B3)
- [X] T043 [US3] Create endpoints `GET` and `PUT /api/builder/parkings/{id}/levels/{levelId:guid}/layout` in `src/Parkiny.Api/Modules/ParkingBuilder/Layouts/LayoutEndpoints.cs` (validation via T040, access via `ParkingAccess`)
- [X] T044 [P] [US3] Create `src/Parkiny.Client/wwwroot/js/builder-canvas.js` (~40 lines): `setPointerCapture`/`releasePointerCapture` and `toCanvas(svg, clientX, clientY)` through `getScreenCTM().inverse()` (B4)
- [X] T045 [P] [US3] Create `src/Parkiny.Client/Modules/ParkingBuilder/Layout/BuilderLayout.razor`: full-screen layout without the side menu, 100vh, no page scroll, panels scroll inside (mockup 5, FR-019, B12, D7)
- [X] T046 [US3] Create `EditorState` in `src/Parkiny.Client/Modules/ParkingBuilder/Canvas/EditorState.cs`: level layout in memory, tool, selection, snap, drag/resize/rotate maths, new element ids, free codes from `ParkingDetails.spaceCodes` and zone letters from `ZoneLetters` with `ParkingDetails.zoneLetters`, counts, autosave (PUT ~1 s after the last change, Saving / Saved / Not saved + retry; on `409`/`400` restore the last saved layout and show the problem) (B3, B4, B5)
- [X] T047 [US3] Create the SVG components in `src/Parkiny.Client/Modules/ParkingBuilder/Canvas/`: `LevelCanvas.razor` (board 2400 × 1400 with the dotted background, `viewBox`, zoom 25–200 % with wheel and buttons, keyboard V/P/Z/A/E/Delete, pointer events through `builder-canvas.js`, `ReadOnly` parameter), `SpaceShape.razor` (code, PMR and EV markers, out-of-service style), `ZoneShape.razor` (letter label), `AisleShape.razor` (one-way arrow along its length), `EntranceMarker.razor` (Entrée / Sortie / Entrée-sortie); each re-renders only when its element changes
- [X] T048 [US3] Create the panels in `src/Parkiny.Client/Modules/ParkingBuilder/Canvas/`: `ToolPanel.razor` (select, space, zone, aisle, entrance) and `PropertiesPanel.razor` (space: code, type Standard / PMR / Électrique, out of service; aisle: direction; entrance: kind; no rate field, FR-009)
- [X] T049 [US3] Create `src/Parkiny.Client/Modules/ParkingBuilder/Pages/Builder.razor` (`/parkings/{id}/builder`, `BuilderLayout`, Parking Owner policy): top bar with back to `/parkings`, parking name and status line ("Brouillon · enregistré automatiquement", Saving / Saved / Not saved), level tabs to switch level; centre `LevelCanvas`; right `PropertiesPanel`; footer with the level's counts and zoom (FR-010, FR-011, contracts/navigation.md "Builder top bar"); the "ASSISTANT" panel is not shown
- [X] T050 [US3] Add the `Builder_*` keys used by T047–T049 to `src/Parkiny.Client/Resources/UiText.resx` and `UiText.en.resx`

**Changes after Med's US3 review (spec "Builder decisions after the US3 review"; research.md B4, B5)**

- [X] T050a [US3] Tests: undo/redo history, at least 20 actions, a drag is one action, saved by the autosave, cleared by a refused save; a zone is deleted with its spaces and only a zone with spaces needs a confirmation (`EditorStateTests.cs`); fit zoom and zoom steps (`tests/Parkiny.Tests/Unit/ParkingBuilder/CanvasZoomTests.cs`)
- [X] T050b [US3] `EditorState`: Undo/Redo (`HistoryLimit` 50), zone deleted with its spaces, `DeletionToConfirm()`; `CanvasZoom` (fit, steps); `builder-canvas.js`: panel size, Space key, drag to pan; `LevelCanvas`: opens fitted, pan on the empty board (select tool) or with Space + drag, Ctrl+Z / Ctrl+Y / Ctrl+Shift+Z; `SpaceShape`: wheelchair symbol for PMR / accessible spaces
- [X] T050c [US3] `Builder.razor`: Undo / Redo in the top bar, "Ajuster" / "Fit" next to − / +, `ConfirmDialog` before deleting a zone with spaces ("Supprimer la zone A et ses 10 places ?"); the matching `Builder_*` keys in FR and EN (`Builder_PmrMarker` removed)
- [X] T050d [US3] Canvas navigation, the design-tool convention (Med, P-0068; research.md B4, B5): a wheel without Ctrl (two-finger scroll, mouse wheel) pans both ways, Shift + wheel sideways; pinch / Ctrl + wheel zooms around the pointer within 25–200 % (`CanvasZoom.WheelPixels`, `WheelPan`, `WheelZoom`, `CanvasPoint`, `ScrollToKeep`, tested in `CanvasZoomTests.cs`); non-passive wheel listener with `preventDefault` in `builder-canvas.js` (no page zoom); `Builder_NavigationHint` tooltip on the footer's zoom and `Builder_ToolHint_Select` updated in FR and EN
- [X] T050e [US3] Canvas navigation, the map convention (Med, P-0069, replaces T050d's; research.md B4, B5): the mouse wheel and pinch zoom around the pointer within 25–200 %; Shift + wheel or a sideways-only wheel pans sideways (`CanvasZoom.WheelPan`, tested in `CanvasZoomTests.cs`); middle-button drag pans like dragging the empty board or Space + drag (`LevelCanvas`; `builder-canvas.js` cancels the middle button's autoscroll); `Builder_NavigationHint` and `Builder_ToolHint_Select` updated in FR and EN

**Checkpoint**: A level can be drawn and is saved as the Owner works

---

## Phase 6: User Story 4 – Auto-fill a zone (Priority: P2) [PARK-105]

**Goal**: The Owner gives a zone a number of spaces and an angle and the spaces are generated, refused when the guards fail, and regenerated after confirmation.

**Independent Test**: quickstart.md scenarios 7–9; tests T051–T052 pass.

### Tests for User Story 4

- [X] T051 [P] [US4] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/AutoFillTests.cs`: N spaces in one row along the long side at 90°, 60°, 45° and 0°, all inside the zone (including a rotated zone); ratio outside 1:1.5–1:3 refused as too narrow (suggest fewer) or too wide (suggest more) with the count range that fits; short side under 20 units refused as too small; codes `<letter><2 digits>` skipping codes used in the parking (FR-012, B6, B7, D8)
- [X] T052 [P] [US4] Add to `tests/Parkiny.Tests/Unit/ParkingBuilder/EditorStateTests.cs`: regenerate replaces all the zone's spaces and stores `Zone.SpaceCount` and `Zone.Angle`; cancelling the confirmation changes nothing; a refused generation leaves the layout unchanged; generated spaces edit like hand-placed ones (FR-013, FR-014)

### Implementation for User Story 4

- [X] T053 [US4] Create `AutoFill.Generate(zone, count, angle, usedCodes)` in `src/Parkiny.Shared/ParkingBuilder/AutoFill.cs`: even split, the formulas and both guards of research.md B6, result = spaces or a refusal (`TooNarrow`, `TooWide` with the count range, `TooSmall`) (data-model.md `Zone.SpaceCount`, `Zone.Angle`)
- [X] T054 [US4] Add generate and regenerate to `src/Parkiny.Client/Modules/ParkingBuilder/Canvas/EditorState.cs` (replace the zone's spaces, keep `ZoneId`, then autosave)
- [X] T055 [US4] Add the zone section to `src/Parkiny.Client/Modules/ParkingBuilder/Canvas/PropertiesPanel.razor`: number of spaces, angle 90° / 60° / 45° / 0°, "Générer les places" / "Régénérer les places" with `ConfirmDialog` saying how many spaces will be replaced (design.md "Confirmations"), refusal messages; zone label "Zone A · 10 places · 90°" in `src/Parkiny.Client/Modules/ParkingBuilder/Canvas/ZoneShape.razor`
- [X] T056 [US4] Add the `Builder_AutoFill*` keys used by T055 to `src/Parkiny.Client/Resources/UiText.resx` and `UiText.en.resx`

**Checkpoint**: Zones fill themselves; generated spaces stay editable

---

## Phase 7: User Story 5 – Manage levels (Priority: P2) [PARK-106]

**Goal**: The Owner adds, renames, reorders and deletes levels; deleting asks for confirmation.

**Independent Test**: quickstart.md scenario 10; test T057 passes.

### Tests for User Story 5

- [X] T057 [P] [US5] Integration tests in `tests/Parkiny.Tests/Integration/ParkingBuilder/LevelEndpointsTests.cs`: add (`201`, last position), name empty / too long / duplicate case-insensitive → `400 validation`; rename; reorder with every level exactly once (otherwise `400`), positions 0-based with no gaps; delete → `204` and positions closed up, rows deleted in a never-published parking, `Level.RemovedAt` and `Space.RemovedAt` set in an ever-published one; deleting the only level allowed; other owner / archived → `404`; access matrix as T021

### Implementation for User Story 5

- [X] T058 [US5] Create `LevelService` in `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/LevelService.cs`: add, rename, reorder, delete (data-model.md `Level.Name`, `Level.Position`, `Level.RemovedAt`; booked spaces of the level → `spaces_booked` with `codes`, B8; soft delete when `Parking.EverPublished`, B9)
- [X] T059 [US5] Create endpoints `POST /api/builder/parkings/{id}/levels`, `PUT …/levels/{levelId:guid}`, `PUT …/levels/order`, `DELETE …/levels/{levelId:guid}` in `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/LevelEndpoints.cs`
- [X] T060 [US5] Create `src/Parkiny.Client/Modules/ParkingBuilder/Canvas/LevelTabs.razor` and use it in `Builder.razor`: "+" adds a level, double-click or menu to rename, move left/right, delete with `ConfirmDialog` naming the level and its space count (FR-007); unsaved layout changes are saved before switching level
- [X] T061 [US5] Add the `Builder_Level*` keys used by T060 to `src/Parkiny.Client/Resources/UiText.resx` and `UiText.en.resx`
- [X] T061a [US5] Fix (Med, P-0070): the "+" tab and a rename showed only after a reload, because `OnAdd` / `OnRename` are plain delegates and `Builder.razor` didn't re-render; it now calls `StateHasChanged`. `LevelTabs` locks "+", move and delete while one runs (no double add). bUnit component test `tests/Parkiny.Tests/Components/ParkingBuilder/BuilderLevelTabsTests.cs` (add, rename, move, delete without a reload; research.md B16)

**Checkpoint**: Multi-level parkings can be built

---

## Phase 8: User Story 6 – Publish a parking (Priority: P2) [PARK-107]

**Goal**: The Owner publishes a complete draft; only published parkings are offered to M2; booked spaces can't be deleted.

**Independent Test**: quickstart.md scenarios 11–12; tests T062–T065 pass.

### Tests for User Story 6

- [X] T062 [P] [US6] Unit tests in `tests/Parkiny.Tests/Unit/ParkingBuilder/PublishCheckTests.cs`: each missing code alone (`name`, `address`, `location`, `opening_hours`, `in_service_space`, `entrance`), all at once, `AlwaysOpen` without periods passes, every day closed → `opening_hours`, only out-of-service spaces → `in_service_space`, entrance on a removed level doesn't count, any `Entrance.Kind` counts (FR-015, B14, D4, D5)
- [X] T063 [P] [US6] Integration tests in `tests/Parkiny.Tests/Integration/ParkingBuilder/PublishTests.cs`: publish a complete draft → `200` Published, `Parking.EverPublished` set; already published → `200` unchanged; incomplete → `409 publish_incomplete` with every `missing` code and still a draft; editing a published parking keeps it published (FR-016); republish after unpublish checks again; access matrix as T021
- [X] T064 [P] [US6] Integration tests in `tests/Parkiny.Tests/Integration/ParkingBuilder/BookedSpacesTests.cs` with `FakeFutureBookings`: removing a booked space directly, with its zone, by regenerating its zone and by deleting its level → `409 spaces_booked` listing the codes, nothing changed (SC-003, FR-017)
- [X] T065 [P] [US6] Integration tests in `tests/Parkiny.Tests/Integration/ParkingBuilder/ParkingDirectoryTests.cs` (resolve `IParkingDirectory` from the factory): drafts and archived parkings never returned by `GetPublishedAsync`; `GetSpacesAsync` null for a draft and without removed spaces and levels; `FindAsync` / `FindSpaceAsync` return archived parkings and removed spaces (SC-004, contracts/services.md)

### Implementation for User Story 6

- [X] T066 [P] [US6] Create `PublishCheck.Missing(parking, levels)` in `src/Parkiny.Shared/ParkingBuilder/PublishCheck.cs` (data-model.md "Derived values", B14)
- [X] T067 [US6] Add `PublishAsync` to `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/ParkingService.cs` (data-model.md `Parking.Status`, `Parking.EverPublished`; "Parking status") and `POST /api/builder/parkings/{id}/publish` to `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/ParkingEndpoints.cs`
- [X] T068 [US6] Create `IParkingDirectory`, its records (`PublishedParking`, `PublishedSpace`, `ParkingReference`, `SpaceReference`) and `ParkingDirectory` in `src/Parkiny.Api/Modules/ParkingBuilder/Contracts/` and register it in `ParkingBuilderModule` (contracts/services.md)
- [X] T069 [US6] Add "Publier le parking" to the top bar of `src/Parkiny.Client/Modules/ParkingBuilder/Pages/Builder.razor`: on refusal list every missing item; once published show "Publié" and the status line "Publié · enregistré automatiquement"; `spaces_booked` refusals of the autosave name the booked codes (contracts/navigation.md)
- [X] T070 [US6] Add the `Builder_Publish*` keys used by T069 to `src/Parkiny.Client/Resources/UiText.resx` and `UiText.en.resx`
- [X] T070a [US6] Fix (P-0071, found by the bUnit publish test): `src/Parkiny.Client/Auth/ApiErrorHandler.cs` read the problem body twice and the second read was empty, so the refusal listed no missing items (nor booked codes); it now reads the buffered body as text each time

**Checkpoint**: Complete parkings can be published and are offered to M2

---

## Phase 9: User Story 7 – View a parking read-only (Priority: P3) [PARK-108]

**Goal**: On a phone the Owner sees a parking's levels read-only with a message; on desktop "Aperçu conducteur" opens the same view.

**Independent Test**: quickstart.md scenario 15; test T071 passes.

### Tests for User Story 7

- [X] T071 [P] [US7] Add to `tests/Parkiny.Tests/Unit/ParkingBuilder/EditorStateTests.cs`: in read-only mode every edit (place, move, delete, change, generate) is ignored and nothing is saved; switching read-only ↔ edit keeps the loaded layout (FR-018, spec edge case)

### Implementation for User Story 7

- [X] T072 [US7] Create `src/Parkiny.Client/Modules/ParkingBuilder/Pages/ParkingView.razor` (`/parkings/{id}/view`, `BuilderLayout`, Parking Owner policy): level tabs to switch level, `LevelCanvas` with `ReadOnly`, no tools or panels to edit, back to the builder (FR-026)
- [X] T073 [US7] In `src/Parkiny.Client/Modules/ParkingBuilder/Pages/Builder.razor`: below 768 px (MudBlazor `IBrowserViewportService`) render the read-only view with the message that editing needs a tablet or a computer, switching without reloading the layout (FR-018, B12); add "Aperçu conducteur" to the top bar, opening `/parkings/{id}/view`
- [X] T074 [US7] Add the `Builder_View*` keys used by T072–T073 to `src/Parkiny.Client/Resources/UiText.resx` and `UiText.en.resx`

**Checkpoint**: Layouts can be checked on a phone and previewed on desktop

---

## Phase 10: User Story 8 – Unpublish or delete a parking (Priority: P3) [PARK-109]

**Goal**: The Owner unpublishes a parking without future bookings and deletes drafts: never-published drafts are removed, ever-published ones archived.

**Independent Test**: quickstart.md scenarios 13–14; test T075 passes.

### Tests for User Story 8

- [ ] T075 [P] [US8] Integration tests in `tests/Parkiny.Tests/Integration/ParkingBuilder/UnpublishDeleteTests.cs`: unpublish → `200` Draft and no longer in `IParkingDirectory.GetPublishedAsync`; draft → `409 not_published`; future bookings (`FakeFutureBookings`) → `409 has_future_bookings`, still published (SC-009); delete a published parking → `409 parking_published`; delete a never-published draft → `204` and every row gone; delete an ever-published draft → `204`, `Parking.Status` Archived, rows kept, absent from the list, every endpoint on it → `404`, `IParkingDirectory.FindAsync` still finds it (SC-008); access matrix as T021

### Implementation for User Story 8

- [ ] T076 [US8] Add `UnpublishAsync` (`IFutureBookings.HasAnyAsync`, B8) and `DeleteAsync` (physical delete when not `Parking.EverPublished`, otherwise `Parking.Status` Archived; data-model.md "Parking status") to `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/ParkingService.cs`, and `POST …/{id}/unpublish` and `DELETE /api/builder/parkings/{id}` to `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/ParkingEndpoints.cs`
- [ ] T077 [US8] Add "Dépublier" (published only) and "Supprimer" (drafts only) with `ConfirmDialog` naming the parking (design.md "Confirmations", FR-024) to `src/Parkiny.Client/Modules/ParkingBuilder/Pages/ParkingDetailsPage.razor`, and "Dépublier" next to "Publié" in the top bar of `Builder.razor`; after deleting, go back to `/parkings`
- [ ] T078 [US8] Add the `Parkings_Unpublish*` / `Parkings_Delete*` keys used by T077 to `src/Parkiny.Client/Resources/UiText.resx` and `UiText.en.resx`

**Checkpoint**: All eight stories work

---

## Phase 11: Polish & Cross-Cutting Concerns [PARK-111]

- [ ] T079 [P] Add every endpoint of contracts/api.md to `tests/Parkiny.Tests/Integration/Core/AuthorizationMatrixTests.cs` (anonymous, onboarding, each role, suspended; SC-002)
- [ ] T080 [P] Extend `tests/Parkiny.Tests/Unit/Core/SecurityPassTests.cs`: no `IsInRole` under `src/Parkiny.Api/Modules/ParkingBuilder/`, every `/api/builder` endpoint has policy `ParkingOwner`, no hard-coded UI text in `src/Parkiny.Client/Modules/ParkingBuilder/` (all FR/EN keys present, checked by `UiTextTests`)
- [ ] T081 [P] Performance test in `tests/Parkiny.Tests/Integration/ParkingBuilder/LayoutPerformanceTests.cs`: saving a level of 300 elements takes < 500 ms server time (plan.md "Performance Goals")
- [ ] T082 Check the builder at 1536 × 730 (fits with no page scroll), 1024 and 768 px (editing), 360 px (read-only, no horizontal scroll), and "Mes parkings" and details at 360 px; resize across 768 px while drawing; fix `src/Parkiny.Client/wwwroot/css/app.css` (SC-006, FR-019)
- [ ] T083 Run quickstart.md scenarios 1–15 in French and English and record the results in `specs/002-parking-builder/validation.md`

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: none
- **Foundational (Phase 2)**: after Setup – blocks all stories
- **US1–US8 (Phases 3–10)**: after Foundational, in priority order or in parallel as below
- **Polish (Phase 11)**: after the stories you want to ship

### User Story Dependencies

- **US1 (P1)**: none besides Foundational. Saving a new parking navigates to the builder (US3); until US3 exists that route shows "not found"
- **US2 (P1)**: needs US1's `ParkingService` (T024) and details page (T028) for its links
- **US3 (P1)**: needs US1 (a parking to draw in; `ParkingDetails.spaceCodes` / `zoneLetters` from T024)
- **US4 (P2)**: needs US3 (`EditorState`, `PropertiesPanel`, `ZoneShape`, layout save)
- **US5 (P2)**: needs US3 for `LevelTabs` in `Builder.razor`; the API part (T057–T059) needs only US1
- **US6 (P2)**: needs US3 (spaces and entrances to publish; layout save for T064) and US5 (level delete for T064)
- **US7 (P3)**: needs US3 (`LevelCanvas`, `Builder.razor`)
- **US8 (P3)**: needs US6 (publish, `IParkingDirectory`)

### Within Each User Story

- Tests first, and they must fail before implementation
- Shared validators and pure functions → services → endpoints → client components → pages → resource keys

### Parallel Opportunities

- Setup: T001 and T002
- Foundational: T003–T008 together, then T009 → T010 → T013; T011, T012, T014, T015, T017, T018 alongside
- US1 tests T019–T021 together; T022, T023, T026, T027 together
- US3 tests T036–T039 together; T040, T041, T044, T045 together
- After US3: US4, US5 (client part) and US7 in parallel; US6 after US5's API, then US8
- Inside each story, all tasks marked [P]

---

## Parallel Example: User Story 3

```text
Task: "T036 Unit tests for layout validation in tests/Parkiny.Tests/Unit/ParkingBuilder/LayoutValidationTests.cs"
Task: "T037 Unit tests for zone letters in tests/Parkiny.Tests/Unit/ParkingBuilder/ZoneLettersTests.cs"
Task: "T038 Unit tests for EditorState in tests/Parkiny.Tests/Unit/ParkingBuilder/EditorStateTests.cs"
Task: "T039 Integration tests for layout endpoints in tests/Parkiny.Tests/Integration/ParkingBuilder/LayoutEndpointsTests.cs"
Task: "T044 builder-canvas.js in src/Parkiny.Client/wwwroot/js/builder-canvas.js"
Task: "T045 BuilderLayout in src/Parkiny.Client/Modules/ParkingBuilder/Layout/BuilderLayout.razor"
```

---

## Implementation Strategy

### MVP First (US1 + US2 + US3)

1. Phase 1 Setup → Phase 2 Foundational
2. Phase 3 (US1) and Phase 4 (US2): create and list parkings
3. Phase 5 (US3): draw a level
4. **Stop and validate**: quickstart.md scenarios 1–6
5. Demo

### Incremental Delivery

1. MVP (US1 + US2 + US3)
2. + US4 auto-fill → validate scenarios 7–9
3. + US5 levels → validate scenario 10
4. + US6 publish → validate scenarios 11–12 (M2 can start using `IParkingDirectory`)
5. + US7 read-only view → validate scenario 15
6. + US8 unpublish/delete → validate scenarios 13–14
7. Polish

### Team of 4

1. Everyone: Setup + Foundational (split T003–T018)
2. Then: A = US1 + US2, B = US3 (canvas), C = US5 API + US6 API and directory, D = US3 server side (T040–T043)
3. Then: A = US8, B = US4 + US7, C = US6 client, D = Polish tests
4. Merge each story when its tests pass (merge commits, no squash)
