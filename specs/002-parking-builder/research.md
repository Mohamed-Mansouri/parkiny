# Research: Parking Builder (M1)

Decisions behind [plan.md](plan.md). Each item lists the decision, why it was chosen, and the
alternatives considered. Items marked **(confirmed by Med)** were open decisions D1–D8 of plan.md;
Med accepted every recommendation on 2026-12-09. He also confirmed the board size, zoom and snap (B5)
and `/parkings` replacing `/owner` (B12).

## B1. Module boundaries and storage

- **Decision**:
  - M1 gets its own `ParkingBuilderDbContext`, mapping schema `builder`, with its own migrations and
    its own migrations history table.
  - Code lives in `src/Parkiny.Api/Modules/ParkingBuilder`, `src/Parkiny.Client/Modules/ParkingBuilder`
    and `src/Parkiny.Shared/ParkingBuilder`.
  - `Parking.OwnerId` holds the shared core's user id, with **no database foreign key** into `core`.
    The owner is always the caller (`ICurrentUser.UserId`), so nothing else is needed.
- **Rationale**:
  - Constitution I: every table belongs to one module, and a module never writes another module's
    tables.
  - A separate context and schema keep M1's migrations independent of the core's.
- **Alternatives**:
  - Adding M1 tables to `CoreDbContext`: rejected, because it breaks module ownership.
  - A cross-schema foreign key: rejected, because it ties the two migration histories and the core
    would have to know about M1.

## B2. Layout storage as structured rows

- **Decision**: one table per element kind, with coordinates in canvas units: `Levels`, `Zones`,
  `Spaces`, `Aisles`, `Entrances`.
  - Shapes are rectangles: `X`, `Y` (centre), `Width`, `Length`, and `Rotation` in degrees.
  - Entrances/exits are points: `X`, `Y`.
  - See [data-model.md](data-model.md).
- **Rationale**:
  - Med's direction.
  - M2 can query spaces (code, type, out of service, level) with plain SQL through M1's services.
  - Uniqueness rules (space code per parking) are enforced by the database.
- **Alternatives**: one JSON layout per level, rejected by Med because M2 could not query spaces.

## B3. Saving: whole-level layout, saved automatically

- **Decision**:
  - The builder keeps the open level's layout in memory and sends it whole with
    `PUT …/levels/{levelId}/layout` about 1 s after the last change.
  - Elements carry client-generated GUIDs. The server compares the request with the stored rows in
    one transaction: it inserts, updates and removes rows, and refuses the whole save when a rule
    breaks (duplicate code, booked space removed, invalid shape).
  - The status line shows Saving / Saved / Not saved (with a retry).
  - Parking details, levels, publish, unpublish and delete are separate calls.
- **Rationale**:
  - FR-011 (saved as the Owner works) and SC-005 (nothing lost after "saved").
  - One endpoint covers every drawing action.
  - "Last save wins" when the same level is open in two tabs is accepted behaviour (confirmed by Med,
    spec edge case), so no merge or locking logic is needed.
  - A level of a few hundred elements is a few tens of KB.
- **Alternatives**:
  - One endpoint per element and action: about 15 endpoints, and many calls while dragging. Rejected.
  - Save on an explicit button: contradicts mockup 5 ("enregistré automatiquement"). Rejected.

## B4. Canvas: SVG in Blazor, plus a small JS module

- **Decision**:
  - The level is drawn as one `<svg>` with a `viewBox` in canvas units, rendered by Razor components:
    one component per element, re-rendered only when that element changes.
  - Tool choice, selection, snapping, drag, resize and rotate maths, auto-fill and validation are all
    C#.
  - A small JS module (`wwwroot/js/builder-canvas.js`, about 110 lines with panning) is **needed** for
    two things Blazor can't do:
    1. **Pointer capture** (`element.setPointerCapture(pointerId)`). Without it, a drag stops as soon as
       the pointer leaves the shape or the canvas, and touch drags on tablets are cut off by the
       browser.
    2. **Screen → canvas coordinates** (`svg.getScreenCTM().inverse()`). Blazor's `OffsetX`/`OffsetY`
       are relative to whichever child element was hit, and with zoom and the panel's scroll they
       can't be turned into canvas units reliably. The module converts `clientX/Y` with the SVG's own
       matrix.
  - Wheel events are handled in C# through Blazor's `@onwheel` (pan or zoom, B5). The module adds a
    **non-passive** `wheel` listener on the canvas panel that calls `preventDefault`, so the browser
    neither scrolls the panel itself nor zooms the page on Ctrl + wheel / pinch; Blazor's own listener
    can't, because wheel listeners at the document level are passive. It also cancels the middle
    button's `mousedown`, so a middle-button drag pans instead of starting the browser's autoscroll.
    Keyboard shortcuts (V, P, Z, A,
    E, Delete, Escape, Ctrl+Z, Ctrl+Y / Ctrl+Shift+Z) use `@onkeydown` on the focused canvas, and only
    work while it has focus (confirmed by Med).
  - The module also scrolls the panel while panning (B5) and tracks the Space key, because the pan
    must follow the pointer at its own speed and Space must not scroll the panel.
  - Editing details (built in US3, P-0066; **confirmed by Med** after the US3 review, P-0067):
    - the selected shape has a resize handle on its own bottom-right corner (top-left corner fixed) and
      a rotate handle above it (**15° steps**); moving or rotating a zone carries its spaces; a step that
      would leave the board is not taken; an aisle is drawn in its direction of traffic (its length and
      one-way arrow follow the drag);
    - **deleting**: a single space, aisle or entrance, or an empty zone, goes at once (Delete key or the
      panel's button) with no `ConfirmDialog`. A zone is deleted **with its spaces** (FR-017 "with its
      zone"); when it holds spaces, `ConfirmDialog` names it and its space count ("Supprimer la zone A et
      ses 10 places ?" / "Delete zone A and its 10 spaces?");
    - **Undo / Redo**, because the autosave makes every deletion immediate: Ctrl+Z, Ctrl+Y or
      Ctrl+Shift+Z on the canvas, and Undo / Redo buttons in the top bar. `EditorState` keeps the
      layout before each action (an action = one placement, drawing, side-panel change, deletion, a
      whole drag, or one auto-fill / regenerate of a zone, P-0069), up to the last **50** actions (Med asked for at least 20). A new action clears Redo.
      The restored layout is saved by the normal autosave. A save refused by the API (`400`/`409`) goes
      back to the stored layout and clears the history, whose steps lead through the refused layout;
    - the **accessible marker** is the international wheelchair symbol (inline SVG, Material
      "accessible" icon), the same in both languages; the type is "PMR" in French, "Accessible" in
      English.
- **Rationale**:
  - Med's direction ("JS only if pointer handling needs it"). It does, for the two reasons above;
    everything else stays in C# and is unit-testable.
  - SVG keeps shapes crisp at any zoom, gives each element its own hit area and CSS styles (e.g. the
    dashed AI outline later in 003), and is readable by tests.
- **Alternatives**:
  - HTML `<canvas>` through JS: everything would be drawn and hit-tested in JS and hard to test. Rejected.
  - A diagram library (e.g. Blazor.Diagrams): another framework that needs a written justification
    (constitution stack rule), and it is node/link oriented rather than floor-plan oriented. Rejected.

## B5. Canvas units, size and zoom

- **Decision**:
  - 1 canvas unit = 1 CSS px at 100 % zoom.
  - Each level is a fixed board of **2400 × 1400 units**, on the dotted background of mockup 5.
  - Zoom from 25 % to 200 % (− / + through the steps 25, 50, 75, 100, 125, 150, 200; the wheel and
    pinch continuously; footer shows "Zoom n %"). The board scrolls inside the centre panel
    (FR-019).
  - **Fit** (Med, P-0067): the builder opens at the largest whole percent that shows the whole board in
    the canvas panel, and "Ajuster" / "Fit" next to − / + comes back to it (`CanvasZoom.Fit`). At
    1536 × 730 the panel is about 980 × 580 px, so the board fits at **40 %**: the 25 % minimum is kept.
    On a tablet the panel is narrower (about 430 px at 768 px wide); the fit would be about 17 %, so it
    stays at 25 % and the board scrolls.
  - **Navigation, the map convention** (Med, P-0069; replaces the design-tool convention of P-0068,
    which itself replaced P-0067's; Med presents with a mouse, and the app's Leaflet map zooms on the
    wheel too):
    - a wheel event zooms **around the pointer**: a plain mouse wheel, a touchpad pinch (browsers report
      it as Ctrl + wheel) and Ctrl + wheel. The zoom changes smoothly, zoom × e^(−0.005 × delta) with
      one event's delta capped at 60 px (a mouse notch zooms by about a third, where Leaflet doubles:
      finer than the map on purpose, **confirmed by Med**, P-0070),
      and stays within 25–200 %. The board point under the pointer stays under it
      (`CanvasZoom.CanvasPoint` / `ScrollToKeep`, which take the board's centring in a wider panel into
      account);
    - **Shift + wheel** pans sideways, and so does a wheel event that only moves sideways (a touchpad's
      horizontal swipe, a tilting wheel). Deltas in lines (Firefox) count 16 px each
      (`CanvasZoom.WheelPan`);
    - browsers can't reliably tell a touchpad's two-finger scroll from a mouse wheel, so a **vertical
      two-finger scroll zooms**; touchpad users pan by dragging;
    - dragging the empty board with the select tool, Space + drag with any tool, or a **middle-button
      drag** pans;
    - the browser's own page zoom is prevented on the canvas (B4).
  - Positions snap to a 10-unit grid. There is no metre scale (clarification Q5).
- **Rationale**: simple, and matches the mockup. The fixed 50 % first chosen did not fit between the
  panels at 1536 × 730 (2400 × 50 % = 1200 px for about 980 px), hence Fit.
- **Alternatives**: an infinite board (more interaction code for no requirement), or a metre scale
  (refused in Q5).

## B6. Auto-fill (FR-012)

- **Decision**: a pure function `AutoFill.Generate(zone, count, angle, usedCodes)` in `Parkiny.Shared`,
  used by the client and covered by unit tests.
  - **Zone**: a rotatable rectangle. Spaces form **one row** along the zone's long side
    (mockup 5: "Zone A · 10 places · 90°"). Let L be the long side and D the short side.
  - **Count**: 1 to **99** (codes A01…A99, B7). The side panel starts at the zone's stored count and
    angle, or **10 spaces at 90°** (the mockup's example) for a zone never filled *(chosen while
    building US4, P-0069; default and maximum **confirmed by Med**, P-0070)*.
  - **Angles**: 90°, 60°, 45° and 0° (spec assumption).
    - At **90°**: each space is `L/N` wide and `D` long.
    - At **θ = 60° or 45°**: spaces are rectangles tilted by `90° − θ`, a pitch `p` apart along the row.
      Width `w = p·sin θ`, length `l = (D − w·cos θ) / sin θ`, so the tilted rectangle fills the zone's
      depth. With `p = L/N` the end spaces' corners stick out of the zone's ends, so the pitch is
      `p = (L − D·cot θ) / (N − 1 − cos 2θ)`, which puts the outer corners exactly on the ends
      *(refined while building US4, P-0069; `p = L/N` for one space at 45°, where the divisor is 0)*.
    - At **0°** (parallel): spaces are `L/N` long, along the row, and `D` wide.
  - **Ratio guard** (Q5): refuse when `w : l` is outside `1:1.5 … 1:3`. The result says whether the
    spaces are too narrow or too wide, plus the count range that would fit (1–99, checked one by one).
    Whether to suggest fewer or more spaces comes from that range compared with N, not from the
    problem: at 0° too narrow (too long) spaces need **more** spaces.
  - **Size guard** (Q5, kept; 20 units confirmed by Med as D8): refuse when the short side of a space is under **20 units** (20 px at
    100 % zoom), the smallest the canvas can show with a code and still select. The ratio guard does
    not cover this case, because a tiny zone can give well-shaped but unclickable spaces.
  - **Codes**: see B7.
- **Rationale**: Q5 (even split, no metre scale, both guards). A pure function gives the same result
  on the client and in tests.
- **Alternatives**: several rows per zone (not in the spec or the mockup), or parallelogram spaces
  (harder to edit and hit-test, and a tilted rectangle reads the same).

## B7. Space codes **(confirmed by Med)**

- **Decision**:
  - A code is 1–10 characters: upper-case letters, digits and `-`. It is upper-cased on save and
    **unique within the parking** (FR-009), enforced by a unique index on
    `(ParkingId, Code)` among spaces that aren't removed.
  - Zone letters are given **per parking**, not per level: A, B… on level -1, then C, D… on level 0;
    after Z comes AA. Auto-fill codes are `<letter><2 digits>`
    (A01…A99), skipping any code already used in the parking.
  - The builder gets the codes and letters used on other levels from `ParkingDetails.spaceCodes` and
    `zoneLetters` (contracts/api.md). The layout save checks both again: a duplicate code is
    `duplicate_space_code`, and a letter used on another level is a `validation` error.
  - A space placed by hand (US3) gets the first free code `<letter><2 digits>` of the zone it is placed
    in (and joins that zone), or `P01`, `P02`… outside any zone. A space dragged out of its zone leaves it
    (keeping its code). *(Chosen while building US3, P-0066; confirmed by Med, P-0067.)*
- **Rationale**: per-level letters would make "A01" exist on two levels, which FR-009 forbids.
- **Alternatives**:
  - Prefix the level ("-1A01"): unusual for drivers.
  - Refuse to generate when a code collides: annoying for the Owner.

## B8. Booked spaces and M2 (FR-017, FR-022)

- **Decision**:
  - M1 defines the port `IFutureBookings` (`Task<IReadOnlySet<Guid>> BookedSpacesAsync(IEnumerable<Guid>
    spaceIds)` and `Task<bool> HasAnyAsync(Guid parkingId)`).
  - Until M2 exists, a default `NoFutureBookings` returns "none". M2 will register its own
    implementation instead ([contracts/services.md](contracts/services.md)).
  - M1 calls it:
    - on a layout save that removes spaces;
    - on regenerate, since it is a layout save;
    - on level delete;
    - on unpublish.
- **Rationale**: Med's "M2 will tell M1 which ones", and constitution I (M1 never reads M2's tables).
  Tests replace the port with a fake to check the refusals now.
- **Alternatives**: M2 writing a flag into M1's tables. Rejected: a module must not write another
  module's tables.

## B9. Removed spaces of a parking that was ever published **(confirmed by Med)**

- **Decision**:
  - While a parking has **never been published**, removing a space, zone, aisle, entrance or level
    deletes its row.
  - Once it **has been published**, removed spaces and levels are **soft-deleted** instead: a
    `RemovedAt` timestamp is set, and they are hidden everywhere in M1 and from M2's lists.
  - Removed rows don't count for code uniqueness, so a code can be reused.
- **Rationale**: the same reason Med gave for archiving parkings (Q2). Past bookings and payments
  (M2/M3) point to spaces, so a deleted space would break that history. It adds no user-visible
  behaviour.
- **Alternatives**: always delete physically. That breaks M2/M3 history as soon as M2 exists.

## B10. Opening hours (FR-025)

- **Decision**:
  - `Parking.AlwaysOpen` (bool), plus a table `OpeningPeriods` (ParkingId, DayOfWeek 0–6 with Monday
    = 0, Opens, Closes as `time`). A day without a row is "closed".
  - Rules:
    - `Closes ≠ Opens`;
    - `Closes < Opens` means the period crosses midnight;
    - at most one row per day.
  - "Opening hours filled" (publishing condition) means `AlwaysOpen` or at least one period
    **(confirmed by Med)**: a parking closed on every day can't be published.
  - A shared `OpeningHours.IsOpen(at)` helper, unit-tested, applies "Friday 18:00–02:00 covers
    Saturday 00:00–02:00 whatever Saturday says". M2 will need it.
- **Rationale**: Q4 and Med's confirmation.
- **Alternatives**: a JSON column (not queryable by M2), or 7 fixed columns (awkward for "closed").

## B11. Map: Leaflet with OpenStreetMap **(confirmed by Med)**

- **Decision**:
  - **Leaflet** (JS, about 40 KB) with **OpenStreetMap** tiles, served from `wwwroot/lib/leaflet`
    (no CDN) and driven by a small interop module `wwwroot/js/map-picker.js`.
  - The Owner clicks or drags a pin, and the map starts centred on Tunisia.
  - The page shows the "© OpenStreetMap contributors" attribution, as the tile usage policy requires.
  - No geocoding: the address is free text and the pin is placed by hand, so no address search
    service is needed.
  - Stored as `Latitude` and `Longitude` (decimal(9,6)).
  - If the map fails to load, the details form still saves and the location stays empty (spec edge
    case).
- **Rationale**:
  - FR-001 asks for a location chosen on a map; MudBlazor has no map component.
  - Leaflet is free, needs no API key or billing, and M2 (map search) can reuse it.
  - Constitution stack rule: this is the written justification for a new client library.
- **Alternatives**:
  - Google Maps JS API: needs an API key and billing account, and the key would be visible in the
    browser.
  - Typing latitude and longitude: not "on a map".

## B12. Screen widths and pages

- **Decision**:
  - The builder edits from **768 px** wide (tablet) up. Below that, the same SVG components render
    read-only with the message (FR-018).
  - "Aperçu conducteur" opens that read-only view at the current size (FR-026).
  - Width is read with MudBlazor's breakpoint service (`IBrowserViewportService`, built on JS that is
    already in MudBlazor), and switching keeps the loaded layout (spec edge case).
  - The builder page uses its own **full-screen layout** without the side menu, as in mockup 5 (back
    button, top bar, three panels, 100vh) **(confirmed by Med)**.
  - "Mes parkings" and the details form use the normal app frame.
  - **One read-only view (P-0071)**: `/parkings/{id}/view` (`ParkingView`) renders the builder page
    itself in its read-only form (`Builder Preview="true"`), and the builder turns read-only by
    itself below 768 px. So the phone view and "Aperçu conducteur" are literally the same view: the
    level tabs (switch only, no rename, menu or "+"), the canvas with nothing to select, draw or
    move, no tools, details or Undo / Redo, and the status line says "lecture seule". "Aperçu
    conducteur" saves what waits, then opens the view on the same level (`?level=`) **(confirmed by
    Med, P-0072)**; its back button returns to the builder on that level. The phone message wording
    is confirmed by Med in French and English (P-0072).
  - **Pan and zoom in the read-only view (Med, P-0071)**: with a mouse, the builder's navigation
    (wheel, Ctrl + wheel, drag on the board); on a touch screen, one finger drags the board and two
    fingers pinch to zoom around their middle (`builder-canvas.js` tracks the touch pointers and calls
    the canvas back with the spread ratio).
- **Rationale**: mockup 5 and design.md "Target screen"; constitution III.
- **Alternatives**: the builder inside the normal frame. Too narrow at 1536 px once the side menu
  (272 px) and both panels are shown.

## B13. Validation rules (shared by client and API)

- **Decision**:
  - **Name**: trimmed, 2–100 characters.
  - **Address**: trimmed, 5–200 characters.
  - **Location**: latitude −90…90, longitude −180…180.
  - **Level name**: trimmed, 1–30 characters, unique within the parking (case-insensitive).
  - **Space type**: `Standard`, `Pmr`, `Electric`, shown as Standard / PMR / Électrique.
  - **Aisle direction**: `TwoWay` or `OneWay`. A one-way aisle's arrow points along its length,
    rotated with the aisle **(confirmed by Med)**.
  - **Entrance/exit kind**: `Entrance`, `Exit` or `EntranceExit`; any kind counts for publishing
    **(confirmed by Med)**.
  - **Shapes**: width and length > 0, and inside the board.
  - The rules live in `Parkiny.Shared/ParkingBuilder` (validators like 001's R9) and are checked again
    on the server.
- **Rationale**: same pattern as 001 R9: the same messages on both sides, with the server as the
  authority.

## B14. Publishing check (FR-015)

- **Decision**: a pure `PublishCheck.Missing(parking, layout)` returns the list of missing items as
  codes:
  - `name`
  - `address`
  - `location`
  - `opening_hours`
  - `in_service_space`
  - `entrance`

  The API returns them in a `409 publish_incomplete` problem (`missing: [...]`). The client shows one
  localized line per code. Republishing runs the same check.
  - Publishing an already published parking returns it unchanged (`200`). Once published, the
    builder's top bar shows a "Publié" pill in place of "Publier le parking", with "Dépublier" next to
    it (US8, T077; until US8 the pill alone, confirmed by Med in P-0072). "Dépublier" asks first
    (`ConfirmDialog` naming the parking, FR-024); a draft again shows "Publier le parking".
- **Rationale**: SC-007 asks for every missing item to be named. The API returns codes, never UI text
  (constitution III).

## B15. Access

- **Decision**:
  - Every `/api/builder/*` endpoint requires policy `ParkingOwner` (active user with the role, 001 R5;
    never `IsInRole`, per CLAUDE.md).
  - Services load the parking with `OwnerId == caller && Status != Archived`. Anything else is
    `404 not_found`, so another Owner's or an archived parking looks like it doesn't exist (FR-004,
    FR-023).
  - Suspended users are already blocked by the core's suspension middleware.
- **Rationale**: SC-002; reuses 001 as is.

## B16. Tests

- **Decision**:
  - **Unit tests**: `AutoFill` (each angle, both guards, suggested range, codes), `OpeningHours`
    (validation, midnight crossing, `IsOpen`), `PublishCheck`, the layout validator (codes, shapes),
    and the zone-letter allocator.
  - **Integration tests**: each endpoint × {owner, other owner, Driver, Administrator, anonymous,
    suspended}, plus archived parkings and booked spaces through a fake `IFutureBookings`.
  - `SqlServerFixture.ResetAsync` also clears the `builder` tables.
  - Canvas maths is in C# services that are tested directly, without bUnit.
  - **Component tests with bUnit** (added in P-0070, test project only): a bug in US5 (the "+" tab and
    a rename only showed after a reload) came from how Blazor re-renders a page after a child's
    callback, which no service test can see. `Components/ParkingBuilder/BuilderLevelTabsTests.cs`
    renders the real `Builder` page with bUnit, against the real API (`ParkinyApiFactory`), and checks
    that add, rename, move and delete show in the tabs at once and that "+" can't add twice. bUnit
    is used only where the bug is in rendering; logic stays in services with plain unit tests.
    P-0071 adds two: "Publier" lists the missing items then shows "Publié" (US6), and the preview has
    no editing controls (US7). The first one found a client bug: `ApiErrorHandler` read the problem
    body twice and the second read got an empty stream, so the refusal showed "Il manque :" with no
    items (also the booked space codes). It now reads the buffered body as text each time.
- **Rationale**: constitution V.
- **bUnit justification** (constitution "Technology Stack": new framework → written reason): it is a
  test-only package (MIT, the standard Blazor component-testing library, from the .NET Foundation);
  nothing ships to the browser or the server. It adds no new vulnerable package (the two NuGet
  advisories in the test project's graph were already there, from the API and the client).
  - Rejected: Playwright end-to-end tests (a browser to install and run, much slower, a bigger
    addition for one bug class); calling `StateHasChanged` without a test (the bug would come back
    unseen).
