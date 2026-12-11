# Validation: Parking Builder (M1)

Results of the [quickstart.md](quickstart.md) scenarios (tasks.md T083) and of the Polish checks
T079–T082, on branch `002-parking-builder`. Automated checks: 2026-12-11 (P-0072, again in P-0073). Browser:
Med checked US1–US7 story by story as each was built (the prompt reporting each check is named in the
table), then ran the browser checks and scenarios 1–15 in French and in English after the Polish
phase: all pass (recorded in P-0073).

**Status: validated.** Every server rule behind the 15 scenarios is covered by automated tests, and
they all pass. Med ran scenarios 1–15 and the responsive checks in a browser, in French and in
English: all pass.

## Scenarios 1–15

| # | Story | Automated coverage (passing) | Browser run by Med, FR and EN (story check; final run) |
|---|---|---|---|
| 1 | US1 create | `ParkingEndpointsTests` (create → `201` draft with one level), `ParkingValidationTests`, `OpeningHoursTests` (Fri 18:00–02:00 crosses midnight) | Pass (P-0066; P-0073) |
| 2 | US1 | `OpeningHoursTests`, `ParkingValidationTests` (close = open refused), `ParkingEndpointsTests` (`400 validation` keyed `periods`) | Pass (P-0066; P-0073) |
| 3 | US2 list | `ParkingListTests` (own parkings only, newest first, status and counts) | Pass (P-0066; P-0073) |
| 4 | US2 | `ParkingEndpointsTests`, `AuthorizationMatrixTests` (another Owner's parking → `404 not_found` on every builder endpoint) | Pass (P-0066; P-0073) |
| 5 | US3 draw | `LayoutEndpointsTests` (whole-level save and reload), `LayoutValidationTests`, `EditorStateTests` (autosave, save states) | Pass (P-0067; P-0073) |
| 6 | US3 | `LayoutEndpointsTests` (`409 duplicate_space_code` naming the codes across levels) | Pass (P-0067; P-0073) |
| 6b | US3 edit | `EditorStateTests` (undo / redo, zone deleted with its spaces after confirmation), `CanvasZoomTests` (fit, wheel and pinch zoom around the pointer, 25–200 %) | Pass (P-0067–P-0069; P-0073) |
| 7 | US4 auto-fill | `AutoFillTests` (10 spaces at 90°, codes A01–A10), `EditorStateTests` (fill a zone) | Pass (P-0070; P-0073) |
| 8 | US4 | `AutoFillTests` (too narrow / too wide, suggested count range) | Pass (P-0070; P-0073) |
| 9 | US4 | `AutoFillTests` (regenerate replaces the zone's spaces), `BookedSpacesTests` (booked spaces block it) | Pass (P-0070; P-0073) |
| 10 | US5 levels | `LevelEndpointsTests` (add, rename, order, delete; booked spaces refused), `BuilderLevelTabsTests` (tabs follow without a reload, "+" not doubled) | Pass (P-0071; P-0073) |
| 11 | US6 publish | `PublishCheckTests`, `PublishTests` (every missing item named, still a draft), `BuilderLevelTabsTests` (refusal lists the items) | Pass (P-0072; P-0073) |
| 12 | US6 | `PublishTests` (Published, `EverPublished`, "Publié" in the list), `ParkingDirectoryTests` (offered to M2 at once) | Pass (P-0072; P-0073) |
| 13 | US8 | `UnpublishDeleteTests` (unpublish → draft, no longer offered to M2; refused with future bookings; published can't be deleted; ever-published draft archived, rows kept, `404` everywhere, still found by `FindAsync`), `BuilderLevelTabsTests` ("Dépublier" asks first; cancel changes nothing) | Pass (P-0073) |
| 14 | US8 | `UnpublishDeleteTests` (never-published draft → `204`, every row gone) | Pass (P-0073) |
| 15 | US7 view | `EditorStateTests` (read-only ignores every edit), `BuilderLevelTabsTests` (preview: no tools, tabs only) | Pass (P-0072; P-0073, also at 360 px after T082) |

### Time-based success criterion (SC-001)

SC-001 (create a parking and draw a level of 20 spaces with auto-fill in under 5 minutes): Med checked
it by hand in the browser, without a stopwatch, while running scenarios 1 and 7, as decided for 001. No
manual timing is recorded. The server side is measured automatically: see "Layout save time".

## Layout save time (plan.md target < 500 ms for 300 elements)

`LayoutPerformanceTests` (T081) saves a level of 300 elements (270 spaces, 10 zones, 15 aisles, 5
entrances) in process (`WebApplicationFactory`, Release build, SQL Server Express on the dev machine,
after one warm-up save): **344 ms** for the new level, **210 ms** for the same 300 elements all moved.
The test fails above 500 ms. This is server time without the network.

## Automated checks (quickstart "Automated checks that must pass")

- **T079 authorization matrix**: `AuthorizationMatrixTests` now also calls the 13 builder endpoints of
  [api.md](contracts/api.md) (7 parkings, 4 levels, 2 layout; 28 endpoints with 001's) as anonymous,
  onboarding, Driver, Parking Owner, Administrator and a suspended user holding all three roles. Every
  signed-in caller owns the parking in the state the endpoint needs, so a refusal comes only from the
  rights. Expected result for each caller:
  - Parking Owner: the success status;
  - anonymous: `401`;
  - suspended: `403 account_suspended`;
  - anyone else: `403 forbidden`.

  A second theory calls every builder endpoint that works on one parking, as a Parking Owner, on
  another Owner's parking and on their own archived parking: `404 not_found` (SC-002, FR-004, FR-023).
  Without `X-CSRF` every builder endpoint returns `403`. All pass.
- **Unit tests**: auto-fill, opening hours, publishing check, layout validation, zone letters, canvas
  zoom and the editor state (including read-only). All pass.
- **Integration tests**: every endpoint as the owner, another owner, a Driver, an Administrator,
  anonymous and suspended (each story's tests and the matrix), archived parkings, and booked spaces
  through `FakeFutureBookings`: refused layout save, zone regeneration, level delete and unpublish
  (SC-002, SC-003, SC-009). `ParkingDirectoryTests`: drafts and archived parkings never offered to M2
  (SC-004). All pass.

## T080 security pass

Regression tests in `SecurityPassTests`:

| Check | Result |
|---|---|
| No `IsInRole` under `src/Parkiny.Api/Modules/ParkingBuilder/` (CLAUDE.md "Code rules") | OK |
| Every `/api/builder` endpoint (13, read from the real endpoint metadata) has exactly policy `ParkingOwner` and no `AllowAnonymous` | OK |
| No hard-coded text in `src/Parkiny.Client/Modules/ParkingBuilder/*.razor` (between tags, or in `title`, `aria-label`, `placeholder`, `Label`, `HelperText`, `ErrorText`, `Text`) | OK |
| Every key used exists in French and English with the same placeholders (`UiTextTests`) | OK |

Found earlier in this feature and fixed (P-0071): `ApiErrorHandler` read a problem body twice and lost
its `missing` / `codes` lists. No other findings.

## T082 responsive check

CSS review (P-0072):

- **Builder at 1536 × 730**: `BuilderLayout` is 100vh; the top bar, the three panels and the footer
  are flex/grid children with `min-height: 0`, and the panels scroll on their own, so the page never
  scrolls. The level tabs shrink and scroll sideways when the top bar is full; the parking name is cut
  with an ellipsis.
- **1024–1199 px**: the tools panel shows only the key letters (76 px), the details panel is 260 px.
- **768–1023 px (editing)**: **fixed**. With "Aperçu conducteur", "Publié" and the new "Dépublier",
  the top bar could get wider than the screen at 768 px. Between 768 and 1023 px the level tabs now
  go on their own row under the top bar's first row (`Builder.razor.css`).
- **360 px (read-only)**: the top bar wraps (back, name and status, then the tabs), the canvas takes
  the whole width and the footer wraps. **Fixed**: the status line ("Brouillon · lecture seule") could
  not wrap and could widen the page; it now wraps on phones.
- **Resizing across 768 px**: the read-only switch keeps the loaded layout (`EditorStateTests`); a
  drag under way ends first.
- **"Mes parkings" and the details page at 360 px**: cards and the heading row wrap; buttons take the
  full width below 480 px. "Dépublier" / "Supprimer" go under the title below 480 px.

**Browser check (Med, P-0073)**: pass in French and in English:

- 1536 × 730, published parking: the top bar holds back, name, Undo / Redo, the tabs, "Aperçu
  conducteur", "Publié" and "Dépublier" on one row, with no page scroll.
- 768 and 1024 px: the tabs row under the top bar, editing works.
- 360 px: builder read-only with no horizontal scroll; details page with "Dépublier" / "Supprimer"
  under the title.

## Dialog wording (P-0073, after the browser run)

At Med's request the US8 confirmations name the parking in bold, without quotes: "Dépublier le
parking **{nom}** ?" / "Unpublish parking **{name}**?", "Supprimer le parking **{nom}** ?" / "Delete
parking **{name}**?", and the sentences keep their meaning with the name in bold. Covered by
`BuilderLevelTabsTests` (bold name in the title and the sentence, no quotes).
