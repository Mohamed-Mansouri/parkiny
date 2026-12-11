# Implementation Plan: Parking Builder (M1)

**Branch**: `002-parking-builder` | **Date**: 2026-12-09 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/002-parking-builder/spec.md`

**Note**: This template is filled in by the `/speckit-plan` command; its definition describes the execution workflow.

## Summary

Parking Owners create parkings (name, address, map pin, weekly opening hours), draw each level in a
browser builder (zones, spaces, aisles, entrances/exits, with auto-fill of a zone), manage levels,
and publish. They can also unpublish, and delete: a parking that was ever published is archived
instead of deleted.

- **Module and storage**: M1 is its own module, with schema `builder` and `ParkingBuilderDbContext`.
  Layouts are stored as rows per element in canvas units, and saved automatically as a whole level.
- **Canvas**: SVG rendered by Blazor components, with the drawing logic in C#. A ~40-line JS module
  handles pointer capture and screen-to-canvas coordinates.
- **Map**: Leaflet with OpenStreetMap tiles.
- **Links to other modules**: M2 gets published parkings and spaces through `IParkingDirectory`, and
  tells M1 about future bookings through `IFutureBookings`. Prices belong to M3.

Decisions are in [research.md](research.md) (B1–B16).

## Technical Context

**Language/Version**: C# 14 / .NET 10

**Primary Dependencies**:
- Existing (001): ASP.NET Core 10 minimal APIs, Blazor WebAssembly 10, EF Core 10 on SQL Server,
  MudBlazor, `Microsoft.Extensions.Localization` (FR/EN `UiText` resources).
- New:
  - **Leaflet 1.9** (JS, vendored in `wwwroot/lib/leaflet`) for the map pin (B11).
  - Two small JS modules of our own: `builder-canvas.js` (B4) and `map-picker.js` (B11).

**Storage**: SQL Server, schema `builder` (`ParkingBuilderDbContext`, own migrations, B1). Tables:
- `Parkings`
- `OpeningPeriods`
- `Levels`
- `Zones`
- `Spaces`
- `Aisles`
- `Entrances`

**Testing**: xUnit, WebApplicationFactory and SQL Server Express (database `ParkinyTests`), as in 001.
The canvas and auto-fill maths are covered by unit tests on C# services. bUnit (test project only,
added in P-0070) renders the builder page where a bug is in rendering, e.g. the level tabs (B16).

**Target Platform**:
- Builder editing: desktop and tablet browsers at ≥ 768 px, with mouse or touch.
- Read-only view and the other pages: phones down to 360 px.

**Project Type**: Web application (ASP.NET Core API hosting a Blazor WebAssembly client)

**Performance Goals**:
- API: < 500 ms server time per request (as 001).
- Layout save: < 500 ms for a level of 300 elements.
- Dragging stays smooth with 300 elements on a level, because only the moved element's component
  re-renders.

**Constraints**:
- No price in M1 (FR-021).
- The builder fits 1536 × 730 with no page scroll (FR-019).
- No hard-coded UI text.
- The API returns problem codes, never UI text.
- No metre scale (Q5).
- Policies only, never `IsInRole`.

**Scale/Scope**:
- About 100 Owners, up to 10 parkings each, up to 10 levels, up to 300 elements per level.
- 4 pages on 5 routes, and 13 endpoints.
- 2 in-process services shared with M2.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Check | Status |
|---|---|---|
| I. Modular Ownership | M1 has its own schema `builder` and context. There is no FK into `core` (owner id only). M2 uses `IParkingDirectory`, and M1 asks M2 through `IFutureBookings` (B1, B8). Prices are left to M3 (FR-021). | ✅ Pass |
| II. Secure Authentication | Reuses the 001 BFF cookie and CSRF header. Every endpoint has policy `ParkingOwner`, and ownership is checked in the services (`404` otherwise, B15). | ✅ Pass |
| III. Desktop-First, Responsive | The builder edits from 768 px; below that, a read-only view with a message (FR-018, B12). It fits in 100vh at 1536 × 730. Other pages are usable at 360 px. It follows design.md and mockup 5 (the price field is dropped, as noted in design.md). All text is FR/EN from `UiText`. | ✅ Pass |
| IV. Human-Validated AI | M1's AI feature is feature 003 (photo detection), by Med's description. This feature has no AI output. The builder is the non-AI way to draw spaces, i.e. 003's fallback. | ✅ Pass (AI in 003) |
| V. Tests | Unit tests for auto-fill, opening hours, the publishing check, layout validation and zone letters. Integration tests for every endpoint × caller kind, archived parkings and booked spaces (B16). | ✅ Pass |
| Stack | .NET 10, Blazor WASM with MudBlazor, EF Core, SQL Server. **Leaflet** is a new client library, justified in B11. **bUnit** is a new test-only library, justified in B16 (P-0070). The two small JS modules are interop, not frameworks. | ✅ Pass (justified) |

**Post-design re-check (after Phase 1)**: the data model, contracts and quickstart keep every check
above. Leaflet is the only addition to the app, justified in B11 and listed in Complexity Tracking;
bUnit (tests only, P-0070) is justified in B16 and listed there too.

## Project Structure

### Documentation (this feature)

```text
specs/002-parking-builder/
├── plan.md              # This file
├── research.md          # Phase 0: decisions B1–B16
├── data-model.md        # Phase 1: Parking, OpeningPeriod, Level, Zone, Space, Aisle, Entrance
├── quickstart.md        # Phase 1: run + validation scenarios
├── contracts/
│   ├── api.md           # HTTP endpoints, DTOs, problem codes
│   ├── services.md      # IParkingDirectory (for M2), IFutureBookings (from M2)
│   └── navigation.md    # pages, routes, layouts, menu change
├── checklists/requirements.md
└── tasks.md             # Phase 2 (/speckit-tasks – not created here)
```

### Source Code (repository root)

```text
src/
├── Parkiny.Api/
│   ├── Program.cs                         # also migrates ParkingBuilderDbContext in Development
│   └── Modules/ParkingBuilder/
│       ├── ParkingBuilderModule.cs        # AddParkingBuilder(), IModuleEndpoints
│       ├── Data/                          # ParkingBuilderDbContext, entities, Migrations/
│       ├── Parkings/                      # parking + level endpoints and services, publish/unpublish/delete
│       ├── Layouts/                       # layout GET/PUT, diff + save, booked-space check
│       └── Contracts/                     # IParkingDirectory (+ impl), IFutureBookings, NoFutureBookings
├── Parkiny.Client/
│   ├── Modules/ParkingBuilder/
│   │   ├── Pages/                         # MyParkings, ParkingDetails (new/edit), Builder, ParkingView
│   │   ├── Layout/BuilderLayout.razor     # full-screen layout (mockup 5)
│   │   ├── Components/                    # MapPicker, OpeningHoursEditor (details form)
│   │   ├── Canvas/                        # LevelCanvas.razor (svg), SpaceShape, ZoneShape, AisleShape,
│   │   │                                  # EntranceMarker, ToolPanel, PropertiesPanel, LevelTabs,
│   │   │                                  # EditorState (C#: selection, drag, autosave)
│   │   └── BuilderApi.cs                  # typed client for /api/builder
│   ├── Resources/UiText(.en).resx         # new Builder_* / Parkings_* / Problem_* keys
│   └── wwwroot/
│       ├── js/builder-canvas.js           # pointer capture + screen→SVG coordinates (B4)
│       ├── js/map-picker.js               # Leaflet pin (B11)
│       └── lib/leaflet/                   # vendored Leaflet 1.9 (js, css, images)
└── Parkiny.Shared/ParkingBuilder/         # DTOs, validators, Board, AutoFill, OpeningHours, PublishCheck, ZoneLetters
tests/Parkiny.Tests/
├── Unit/ParkingBuilder/
└── Integration/ParkingBuilder/            # + SqlServerFixture.ResetAsync clears builder tables
```

**Structure Decision**: M1 fills the `ParkingBuilder` folders that 001 left empty in Api and Client.
It also adds a `ParkingBuilder` folder in Shared and in tests, and its own DbContext and schema. 001
code changes only in four small places:
- `Program.cs` migrates the new context in Development.
- The `Nav_Parkings` entry (`src/Parkiny.Shared/Core/Navigation.cs`) and the Owner shortcut
  (`Shortcuts.cs`) point to `/parkings`, and the `/owner` placeholder page is removed.
- `SqlServerFixture.ResetAsync` also clears the `builder` tables.
- `ProblemMessages` gets the new codes.

## Decisions confirmed by Med (2026-12-09)

Med accepted the recommended option in every row (D1–D8). Also confirmed:

- Board 2400 × 1400 canvas units, zoom 25–200 %, 10-unit snap (B5).
- `/parkings` replaces `/owner` (B12).
- Map: the Owner places the pin by hand on the Leaflet map; the address is free text with no
  automatic geocoding (FR-001, B11).
- Autosave: if the same level is open in two tabs, the last save wins. This is accepted behaviour,
  with no merge or locking (spec edge case, B3).

| # | Decision | Options | Chosen (confirmed by Med) |
|---|---|---|---|
| D1 | Map library (B11) | A. Leaflet + OpenStreetMap, vendored, no key · B. Google Maps JS (API key + billing, key visible in the browser) · C. No map: type latitude/longitude | **A**: free, no key, reusable by M2 |
| D2 | Space codes across levels (B7) | A. Zone letters unique per parking (A, B on -1; C, D on 0), so codes like A01 never repeat · B. Prefix the level ("-1A01") · C. Letters per level, so two levels can't both have zone A filled | **A**: short codes, FR-009 holds |
| D3 | Removed spaces/levels of a parking that was ever published (B9) | A. Soft-delete (kept, hidden) so M2/M3 history still resolves · B. Always delete physically | **A**: same reason as archiving parkings (Q2) |
| D4 | Does "opening hours filled" (publish condition) need at least one open day? (B10) | A. Yes: 24/7 or at least one period · B. No: a parking closed every day can be published | **A**: a never-open parking can't be booked |
| D5 | Entrance/exit kinds (B13) | A. Entrance, Exit, Entrance + exit; any counts for publishing · B. One kind "Entrée / sortie" only | **A**: the mockup shows "Entrée"; drivers need to know which is which |
| D6 | Aisle direction (B13) | A. Two-way, or one-way with an arrow along the aisle · B. No direction | **A**: mockup 5 shows "ALLÉE → SENS UNIQUE" |
| D7 | Builder layout (B12) | A. Full-screen builder without the side menu (mockup 5) · B. Inside the normal app frame | **A**: as the mockup; the frame leaves too little room at 1536 px |
| D8 | Minimum selectable space size for the auto-fill size guard (B6) | A. 20 canvas units (20 px at 100 %) · B. 30 units · C. Other | **A** |

## Complexity Tracking

> **Fill ONLY if Constitution Check has violations that must be justified**

| Addition | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| Leaflet (new client JS library) | FR-001: the location is chosen on a map; MudBlazor has no map | Google Maps needs a paid key that is visible in the browser; typed coordinates are not "on a map" |
| bUnit (test project only, P-0070) | A US5 bug lived in Blazor's re-rendering of the builder page (new tab unseen until a reload); only a rendered component shows it (B16) | Playwright: a browser to install and run, slower, a bigger addition; a fix without a test would let the bug come back unseen |
| `builder-canvas.js` (~110 lines of JS interop) | Pointer capture for drag, resize and rotate, screen→SVG coordinates under zoom, and panning by drag or Space + drag (B4, B5) | Blazor has no pointer-capture API, and `OffsetX/Y` are relative to the hit child element |
