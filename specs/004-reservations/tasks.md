---

description: "Task list for M2 Réservations"
---

# Tasks: M2 Réservations

**Input**: Design documents from `/specs/004-reservations/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/api.md](contracts/api.md),
[contracts/services.md](contracts/services.md), [quickstart.md](quickstart.md)

**Tests**: Included. Constitution principle V requires unit tests for business logic and an
integration test for every endpoint, including its authorization rules.

**Organization**: Tasks are grouped by user story so each story can be built and tested on its own.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies on unfinished tasks)
- **[Story]**: User story from spec.md (US1–US6)
- Paths follow plan.md: `src/Parkiny.Api`, `src/Parkiny.Client`, `src/Parkiny.Shared`, `tests/Parkiny.Tests`
- `R1`–`R9` refer to research.md; `D1`–`D7` to the decisions confirmed by Med in plan.md (P-0098)
- Owner of this feature: Baha Eddine Trabelsi (M2). Tasks that change M1 or the shared core are marked
  **(M1)** or **(core)**; Med approved them (D5, D7)
- Jira: Epic PARK-119 "004 M2 Réservations". One Story for Setup & Foundation (PARK-120), one per user
  story (PARK-121 to PARK-126), and one for Polish (PARK-127). Each Story holds its tasks as a checklist,
  and its key is on the phase header. Baha Eddine Trabelsi is not an assignable Jira user yet, so the
  Stories are unassigned with the label `owner-baha` (P-0098). The AI recommendation is feature 007: backlog
  Story PARK-128 « Recommandation IA (feature 007, après 004) » under the same Epic (P-0099)

---

## Phase 1: Setup (Shared Infrastructure) [PARK-120]

**Purpose**: Confirm the two libraries, then add folders and packages

- [x] T001 Confirm the licences of `qr-scanner` (nimiq) and `QRCoder` before adding any file (Med, P-0098): read each project's LICENSE and package page, and record in `specs/004-reservations/research.md` R2 the licence name, the version chosen, its date and the source URLs. If either is not MIT, stop and ask Med. *Done (P-0099): both MIT, recorded in R2; QRCoder 1.9.0; qr-scanner version and hashes are recorded by T002*
- [x] T002 [P] Vendor `qr-scanner` (version from T001) in `src/Parkiny.Client/wwwroot/lib/qr-scanner/` with its `LICENSE` file, no CDN (D2); pin the npm version and record it with each file's SHA-256 in research.md R2. *Done (P-0100): 1.4.2, registry checksums and file SHA-256 in R2*
- [x] T003 [P] Add the `QRCoder` package (version from T001) to `src/Parkiny.Api/Parkiny.Api.csproj` (D3)
- [x] T004 [P] Create folders `src/Parkiny.Api/Modules/Bookings/{Data,Search,Flow,Owner,Qr,Contracts}/`, `src/Parkiny.Client/Modules/Bookings/{Pages,Components}/`, `src/Parkiny.Shared/Bookings/`, `tests/Parkiny.Tests/{Unit,Integration,Components}/Bookings/`. *Git keeps no empty folder: each one appears with its first file (P-0099: `Data`, `Flow`, client `Modules/Bookings`, `Shared/Bookings`, tests `Unit` and `Integration`)*

---

## Phase 2: Foundational (Blocking Prerequisites) [PARK-120]

**Purpose**: Table, shared rules, locks, M1/core additions and test infrastructure every story needs

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

- [x] T005 [P] Create `TunisTime` in `src/Parkiny.Shared/Bookings/TunisTime.cs`: local ↔ UTC with zone `Africa/Tunis`, local day bounds, `"yyyy-MM-ddTHH:mm"` formatting (research.md R4, D6)
- [x] T006 [P] Create `SlotRules` in `src/Parkiny.Shared/Bookings/SlotRules.cs`: explicit start and end dates and times; 15-minute steps; end after start (equal refused); ≤ 24 h; start in the future and ≤ 30 days ahead given "now"; the form helper that moves the end date to the next day when the end time is earlier (data-model.md `Booking.StartUtc`, `Booking.EndUtc`; FR-009, D6)
- [x] T007 [P] Create `CheckInCode` in `src/Parkiny.Shared/Bookings/CheckInCode.cs`: 10 Crockford Base32 characters from `RandomNumberGenerator`, display `ABCDE-FGHJK`, QR text `PARKINY:<code>`, parsing of scanned or typed input (prefix, case, spaces, dashes, `O`→`0`, `I`/`L`→`1`) (data-model.md `Booking.Code`; R2, D4)
- [x] T008 [P] Create `BookingProblemTypes` and DTOs in `src/Parkiny.Shared/Bookings/BookingProblemTypes.cs` and `BookingDtos.cs` (contracts/api.md: requests, `ParkingResult`, `ParkingAvailability`, `Booking`, `OwnerBooking`, problem codes)
- [x] T009 [P] Unit tests for T005–T007 in `tests/Parkiny.Tests/Unit/Bookings/{TunisTimeTests,SlotRulesTests,CheckInCodeTests}.cs`: midnight crossings, end = start refused, 24 h with explicit end date, 24 h 15 min refused, 30-day bound, 15-minute steps, code alphabet and parsing
- [x] T010 Create the `Booking` entity and `BookingsDbContext` (schema `bookings`, own migrations history table) in `src/Parkiny.Api/Modules/Bookings/Data/` with every field and index of data-model.md, in particular data-model.md `Booking.PmrCardConfirmed` (required true for PMR spaces), `Booking.CancelReason` (1–200 characters, required when cancelled by the Owner), `Booking.CancelledBy` (`Driver` / `Owner`), `Booking.Status` (`Confirmed` / `CheckedIn` / `Cancelled`), `Booking.SpaceType` (`Standard` / `Pmr` / `Electric`), `Booking.Plate` (15 characters), `Booking.LevelName` (30 characters); indexes `IX_Bookings_Code` unique, Space/Vehicle/Driver indexes filtered on active, Parking index unfiltered (the day view lists cancelled bookings too)
- [x] T011 Add the migration `InitialBookings` in `src/Parkiny.Api/Modules/Bookings/Data/Migrations/` and apply it at startup like the other modules
- [x] T012 (core) Create `SpaceLocks.AcquireAsync` in `src/Parkiny.Api/Modules/Core/Locks/SpaceLocks.cs`: `sp_getapplock` exclusive, transaction-owned, `space:{id}` sorted by id, throws without a transaction (contracts/services.md "Shared space locks", D1, D7)
- [x] T013 Create `BookingLocks` in `src/Parkiny.Api/Modules/Bookings/Flow/BookingLocks.cs`: `vehicle:{id}` then `driver:{id}` app locks, same options as T012 (D1)
- [x] T014 (core) Add `GetDisplayNamesAsync(ids)` to `ICoreUserService` in `src/Parkiny.Api/Modules/Core/Users/CoreUserService.cs` (display names only; D5)
- [x] T015 (M1) Add `OwnerId` to `ParkingReference`, and `GetOwnedAsync(ownerId)` and `GetLevelsAsync(parkingId)` (levels with spaces, aisles, entrances from 002's layout DTOs; null when not published; no image) to `IParkingDirectory` and `ParkingDirectory` in `src/Parkiny.Api/Modules/ParkingBuilder/Contracts/` (contracts/services.md, D5)
- [x] T016 (M1) Add `ListForSpacesAsync` and `FutureBookingSlot` to `IFutureBookings` in `src/Parkiny.Api/Modules/ParkingBuilder/Contracts/IFutureBookings.cs`; `NoFutureBookings` returns an empty list (D5)
- [x] T017 Create `BookingsModule` in `src/Parkiny.Api/Modules/Bookings/BookingsModule.cs`: DbContext, services, `TimeProvider` (system unless registered), the `/api/bookings` groups with policies `Driver` and `ParkingOwner`, rate limits (booking 10/min per user, check-in lookup 10/min per Owner, R8, D4); register it in `Program.cs`
- [x] T018 [P] Tests for T012–T016 in `tests/Parkiny.Tests/Integration/Bookings/FoundationTests.cs`: two sessions locking the same space wait for each other, different spaces don't; `SpaceLocks` without a transaction throws; `GetOwnedAsync` excludes archived; `GetLevelsAsync` null for drafts; `GetDisplayNamesAsync` returns only names
- [x] T019 Test infrastructure: `SqlServerFixture.ResetAsync` clears `bookings.Bookings`; a fake `TimeProvider` in the test host; `BookingTestData` (Owners, published / draft / archived parkings near Tunis, Drivers with vehicles, as quickstart.md "Data") in `tests/Parkiny.Tests/Integration/Bookings/`
- [x] T020 [P] Client: `BookingsApi` in `src/Parkiny.Client/Modules/Bookings/BookingsApi.cs`; `Problem_*` keys for every new code in `UiText.resx` and `UiText.en.resx` (FR-015, FR-024)

**Checkpoint**: Foundation ready; stories can start

---

## Phase 3: User Story 1 - Find a parking for a time slot (Priority: P1) 🎯 MVP [PARK-121]

**Goal**: A Driver finds open, published parkings near a place for a slot, on the map and in a list

**Independent Test**: spec.md US1 "Independent Test"; quickstart.md 1–4

### Tests for User Story 1

- [x] T021 [P] [US1] Unit tests in `tests/Parkiny.Tests/Unit/Bookings/SearchRulesTests.cs`: haversine distance, radius 2/5/10, nearest first, at most 20 with `more`, slot covered by one opening period (24/7, after midnight, closed day, back-to-back periods), « Complet » last (FR-002, FR-003, FR-013) *Done (P-0100)*
- [x] T022 [P] [US1] Integration tests in `tests/Parkiny.Tests/Integration/Bookings/SearchEndpointsTests.cs`: drafts and archived never returned; free counts subtract overlapping active bookings and out-of-service spaces; slot refusals (`slot_past`, `slot_too_far`, `slot_too_long`, `validation` for end = start); authorization rows (FR-001–FR-005) *Done (P-0100); authorization of the M2 endpoints in `BookingsAuthorizationTests.cs`*

### Implementation for User Story 1

- [x] T023 [US1] Create `SearchService` in `src/Parkiny.Api/Modules/Bookings/Search/SearchService.cs`: `IParkingDirectory.GetPublishedAsync`, opening-hours coverage in 15-minute steps with `OpeningHours.IsOpen` on local times (R4, R5), distance filter, free counts from one grouped query, price note `set_by_m3` *Done (P-0100)*
- [x] T024 [US1] Map `GET /api/bookings/search` in `src/Parkiny.Api/Modules/Bookings/Search/SearchEndpoints.cs` (contracts/api.md) *Done (P-0100)*
- [x] T025 [P] [US1] Create `search-map.js` in `src/Parkiny.Client/wwwroot/js/`: Leaflet from `lib/leaflet`, pins, chosen place, radius circle, "my position" via `navigator.geolocation`, pick a point (R5) *Done (P-0100)*
- [x] T026 [US1] Create `SlotPicker` and `ResultList` components and the `Search.razor` page (« Trouver une place ») in `src/Parkiny.Client/Modules/Bookings/`: start date/time, end date/time with the next-day helper, place, radius (default 5 km), map + list (same set), « Complet », "more" note, empty state, map-unavailable fallback (FR-001–FR-005, design.md) *Done (P-0100): one `Search.razor` page with a `SearchMap` component (slot form and list inline, no separate SlotPicker/ResultList); search kept in the URL*
- [x] T027 [US1] Add « Trouver une place » to the Driver menu group and home shortcuts (`Navigation.BuildMenu`, FR-026) *Done (P-0100)*
- [x] T028 [P] [US1] bUnit tests in `tests/Parkiny.Tests/Components/Bookings/SearchPageTests.cs`: end date moves to next day, end = start shows the error, results and « Complet » order, FR and EN keys *Done (P-0100): in `BookingPagesTests.cs`*

**Checkpoint**: US1 works on its own

---

## Phase 4: User Story 2 - Book a space (Priority: P1) 🎯 MVP [PARK-122]

**Goal**: A Driver books a chosen or picked space with one of their vehicles, safely under concurrency

**Independent Test**: spec.md US2; quickstart.md 5–9

### Tests for User Story 2

- [x] T029 [P] [US2] Unit tests in `tests/Parkiny.Tests/Unit/Bookings/BookingRulesTests.cs`: overlap (touching ends allowed), pick-for-me order (level then code), PMR excluded unless asked, PMR only when asked, no space fits (FR-008, R6) *Done (P-0100)*
- [x] T030 [P] [US2] Integration tests in `tests/Parkiny.Tests/Integration/Bookings/BookingEndpointsTests.cs`: each refusal of contracts/api.md (`outside_opening_hours`, `parking_unavailable`, `space_taken`, `space_unavailable`, `vehicle_busy`, `booking_limit`, `no_space_fits`, `pmr_card_required`, slot codes), electric open to all, another Driver's vehicle refused, 429 after 10/min, authorization rows (FR-006–FR-015, FR-009a) *Done (P-0100)*
- [x] T031 [P] [US2] Concurrency tests in `tests/Parkiny.Tests/Integration/Bookings/ConcurrentBookingTests.cs` (non-parallel collection): 20 parallel requests for one space → exactly one `201`; one vehicle on 20 spaces → exactly one; one Driver with 4 vehicles → exactly 3 (SC-003, D1) *Done (P-0100)*

### Implementation for User Story 2

- [x] T032 [US2] Create `AvailabilityService` and map `GET /api/bookings/parkings/{id}` in `src/Parkiny.Api/Modules/Bookings/Flow/`: `GetLevelsAsync` + space states `free` / `taken` / `unavailable` for the slot (FR-006) *Done (P-0100)*
- [x] T033 [US2] Create `BookingService.CreateAsync` in `src/Parkiny.Api/Modules/Bookings/Flow/BookingService.cs`: slot rules (T006), vehicle from `IVehicleService`, one transaction: `SpaceLocks` on the space; with « Choisir pour moi », lock one candidate at a time in pick order (R6), check it, and if it is taken release it and move to the next (never more than one space lock held); then `BookingLocks` vehicle then Driver, re-read the parking and space through `IParkingDirectory` (published, in service), opening hours, overlap on space and vehicle, limit of 3, PMR card (data-model.md `Booking.PmrCardConfirmed` must be true when data-model.md `Booking.SpaceType` is `Pmr`, else `pmr_card_required`), code (retry on the unique index), insert, commit (FR-007–FR-015, D1, D4, U2) *Done (P-0100)*
- [x] T034 [US2] Map `POST /api/bookings` and the QR code (QRCoder SVG of `PARKINY:<code>`, own booking, `Cache-Control: private, no-store`; P-0101: inline as `qrSvg` in `GET /api/bookings/{id}`, no `qr.svg` URL) in `src/Parkiny.Api/Modules/Bookings/Flow/BookingEndpoints.cs` and `Qr/QrImage.cs` (FR-014, D3) *Done (P-0100)*
- [x] T035 [US2] Create `ParkingBooking.razor` in `src/Parkiny.Client/Modules/Bookings/Pages/`: the 002 read-only canvas with free (green) / taken (grey) / chosen (primary) colours, vehicle choice, « Choisir pour moi » with the « Place PMR » toggle (wheelchair symbol), no-vehicle message with link, phone gestures (FR-006–FR-008, design.md) *Done (P-0100): route `/search/parkings/{id}?slot`; also an accessible list of free spaces*
- [x] T036 [US2] Create `BookingSummary` (PMR card box when PMR, price placeholder, confirm) and `QrView` (QR + `ABCDE-FGHJK`, readable on a phone) in `src/Parkiny.Client/Modules/Bookings/Components/` (FR-007a, FR-014) *Done (P-0100): summary inline in `ParkingBooking.razor`; QR on `BookingDetail.razor` (shared `BookingCard`)*
- [x] T037 [P] [US2] bUnit tests in `tests/Parkiny.Tests/Components/Bookings/BookingPageTests.cs`: PMR confirm disabled until ticked, « Place PMR » toggle, space-just-taken message, FR and EN *Done (P-0100): in `BookingPagesTests.cs`*

**Checkpoint**: US1 + US2 = MVP

---

## Phase 5: User Story 3 - "Mes réservations" and cancelling (Priority: P2) [PARK-123]

**Goal**: A Driver sees upcoming, current and past bookings and cancels an upcoming one

**Independent Test**: spec.md US3; quickstart.md 10

### Tests for User Story 3

- [x] T038 [P] [US3] Unit tests in `tests/Parkiny.Tests/Unit/Bookings/BookingStatusTests.cs`: upcoming, current, checked in, ended, no-show, cancelled from status and fake "now" (R7) *Done (P-0100)*
- [x] T039 [P] [US3] Integration tests in `tests/Parkiny.Tests/Integration/Bookings/MyBookingsEndpointsTests.cs`: groups and order, another Driver's booking `404`, cancel upcoming frees the space, cancel current/past `not_cancellable`, Owner-cancelled shows reason, a booking keeps its plate after the vehicle is deleted, authorization rows (FR-016, FR-017) *Done (P-0100)*

### Implementation for User Story 3

- [x] T040 [US3] Add `GET /api/bookings/mine`, `GET /api/bookings/{id}`, `POST /api/bookings/{id}/cancel` with status derivation in `src/Parkiny.Api/Modules/Bookings/Flow/` (FR-016, FR-017, R7) *Done (P-0100)*
- [x] T041 [US3] Create `MyBookings.razor` and `BookingDetail.razor` in `src/Parkiny.Client/Modules/Bookings/Pages/`: three groups, empty state with link to search, QR on the detail, cancel with `ConfirmDialog.ShowNamedAsync` (« Annuler la réservation de la place **A12** ? », red « Annuler la réservation », outlined « Retour »), « Annulée par le propriétaire » + reason *Done (P-0100): page class `MyBookingsPage.razor` (route `/bookings`), detail `/bookings/{id}`*
- [x] T042 [US3] Add « Mes réservations » to the Driver menu group and home shortcuts (FR-026) *Done (P-0100)*
- [x] T043 [P] [US3] bUnit tests in `tests/Parkiny.Tests/Components/Bookings/MyBookingsTests.cs`: groups, dialog text, no cancel on current/past, FR and EN *Done (P-0100): in `BookingPagesTests.cs`*

**Checkpoint**: US3 works on its own

---

## Phase 6: User Story 4 - QR check-in (Priority: P2) [PARK-124]

**Goal**: The parking's Owner scans or types the code and marks the arrival

**Independent Test**: spec.md US4; quickstart.md 11–13

### Tests for User Story 4

- [X] T044 [P] [US4] Integration tests in `tests/Parkiny.Tests/Integration/Bookings/CheckInEndpointsTests.cs`: lookup by scanned text and typed code; another Owner `404`; window 15 min before start to end (`too_early`, `ended`); already checked in; cancelled; no-show after end; a suspended Driver's booking is shown but can't be checked in; 429 after 10 lookups/min; authorization rows (FR-018–FR-020)

### Implementation for User Story 4

- [X] T045 [US4] Create `CheckInService` and map `GET`/`POST /api/bookings/owner/checkin/{code}` in `src/Parkiny.Api/Modules/Bookings/Owner/`: `CheckInCode` parsing, ownership via `ParkingReference.OwnerId`, window with `TimeProvider`, and refusal when the booking's Driver is suspended (spec edge case "Driver suspended"; status read through the shared core) (FR-018–FR-020)
- [X] T046 [P] [US4] Create `qr-scan.js` in `src/Parkiny.Client/wwwroot/js/`: start/stop `qr-scanner` from `lib/qr-scanner`, pass decoded text to Blazor, report camera missing or refused (D2)
- [X] T047 [US4] Create `Scanner.razor` and `CheckInCard` in `src/Parkiny.Client/Modules/Bookings/`: camera view, typed code field always shown, booking card (space, plate, times, state), « Marquer l'arrivée » (FR-018)
- [X] T048 [US4] Add « Scanner » to the Parking Owner menu group and home shortcuts (FR-026)
- [X] T049 [P] [US4] bUnit tests in `tests/Parkiny.Tests/Components/Bookings/ScannerTests.cs`: camera refused → typed code works, each check-in state message, FR and EN (P-0102: in `OwnerPagesTests.cs` with T054, one fixture for both Owner pages)

**Checkpoint**: US4 works on its own

---

## Phase 7: User Story 5 - Owner's bookings per day (Priority: P3) [PARK-125]

**Goal**: The Owner sees the day's bookings of their parkings and cancels an upcoming one with a reason

**Independent Test**: spec.md US5; quickstart.md 14

### Tests for User Story 5

- [X] T050 [P] [US5] Integration tests in `tests/Parkiny.Tests/Integration/Bookings/OwnerDayEndpointsTests.cs`: only own parkings, local-day bounds (23:00–01:30 on both days), filter by parking, driver names without email, Owner cancel with reason (required, ≤ 200), current/past refused, another Owner `404`, authorization rows (FR-021, FR-021a)

### Implementation for User Story 5

- [X] T051 [US5] Create `OwnerBookingService` and map `GET /api/bookings/owner/day` and `POST /api/bookings/owner/{id}/cancel` in `src/Parkiny.Api/Modules/Bookings/Owner/` (`GetOwnedAsync`, `GetDisplayNamesAsync`, local day via `TunisTime`; Owner cancel sets data-model.md `Booking.CancelledBy` to `Owner` and data-model.md `Booking.CancelReason`, trimmed, 1–200 characters, else `validation`)
- [X] T052 [US5] Create `OwnerDay.razor` in `src/Parkiny.Client/Modules/Bookings/Pages/`: day picker with previous/next, parking filter, grouped list with statuses, « Marquer l'arrivée », « Annuler » with `ConfirmDialog` and a required reason field, 360 px card layout (design.md "users page" pattern)
- [X] T053 [US5] Add « Réservations » to the Parking Owner menu group and home shortcuts (FR-026)
- [X] T054 [P] [US5] bUnit tests in `tests/Parkiny.Tests/Components/Bookings/OwnerDayTests.cs`: reason required, statuses, FR and EN (P-0102: in `OwnerPagesTests.cs`)

**Checkpoint**: US5 works on its own

---

## Phase 8: User Story 6 - Real "future bookings" check for M1 (Priority: P2) [PARK-126]

**Goal**: M1's unpublish, delete, space-removal and out-of-service rules use real bookings, race-free for spaces

**Independent Test**: spec.md US6; quickstart.md 15–16

### Tests for User Story 6

- [X] T055 [P] [US6] Integration tests in `tests/Parkiny.Tests/Integration/Bookings/FutureBookingsTests.cs` with M2's real `FutureBookings`: delete space / zone / level / regenerate / unpublish refused with a future booking, allowed after cancel or end; current counts, no-show after end doesn't; « Hors service » refused with `409 spaces_booked_out_of_service` and the list (FR-022, FR-022a, SC-006)
- [X] T056 [P] [US6] Race test in the same file: a booking and a layout save that sets the same space out of service, started together many times → never both succeed (D7)

### Implementation for User Story 6

- [X] T057 [US6] Create `FutureBookings` (M1's `IFutureBookings`, incl. `ListForSpacesAsync`) in `src/Parkiny.Api/Modules/Bookings/Contracts/FutureBookings.cs` and replace `NoFutureBookings` with `services.Replace` in `BookingsModule` (contracts/services.md)
- [X] T058 [US6] (M1) In `src/Parkiny.Api/Modules/ParkingBuilder/Layouts/LayoutService.cs`: refuse spaces turning out of service that have future bookings (`SpacesBookedOutOfService`, `409 spaces_booked_out_of_service` with the list, local times); inside the save transaction take `SpaceLocks` on spaces deleted or set out of service and re-check before writing (FR-022a, D7)
- [X] T059 [US6] (M1) In `src/Parkiny.Api/Modules/ParkingBuilder/Parkings/LevelService.cs`: take `SpaceLocks` on the level's spaces inside the delete transaction and re-check (D7)
- [X] T060 [US6] (M1) Builder client: show « N réservations à venir : annulez-les d'abord depuis la vue du jour » and the list in the error banner (`Problem_spaces_booked_out_of_service`, FR and EN) in `src/Parkiny.Client/Modules/ParkingBuilder/`

**Checkpoint**: M1 and M2 agree on future bookings

---

## Phase 9: Polish & Cross-Cutting Concerns [PARK-127]

- [X] T061 [P] Add every new endpoint to `tests/Parkiny.Tests/Integration/Core/AuthorizationMatrixTests.cs` (anonymous, Driver, Owner, Administrator, suspended) (SC-007) (P-0102: M2's rows live in `Integration/Bookings/BookingsAuthorizationTests.cs`, Driver and Owner matrices, with the CSRF rows)
- [X] T062 [P] Resource key parity and no hard-coded text in the new pages (existing tests cover both files; add the new pages to the scan if needed) (SC-008)
- [X] T063 [P] Performance test: search with 50 published parkings under 2 s in `tests/Parkiny.Tests/Integration/Bookings/SearchPerformanceTests.cs` (SC-002) (P-0102: category `Slow`, run with `dotnet test --filter Category=Slow`)
- [X] T064 Security pass: no booking id in QR content, QR `no-store`, rate limits on, no Driver email/phone to Owners, policies only (no `IsInRole`) — extend `tests/Parkiny.Tests/Unit/Core/SecurityPassTests.cs`
- [X] T065 Update `specs/design/design.md` (Bookings pages: search map + list, booking canvas colours, QR view, Scanner, day view; FR/EN wording) and the README's module section
- [X] T066 Browser checks of quickstart.md 1–17 at 1536 × 730, 1024 and 360 px in FR and EN, recorded in `specs/004-reservations/validation.md` (Med and Baha) (P-0105: Med's checks all OK, QR fix confirmed)

---

## Dependencies & Execution Order

- **Setup (T001–T004)**: T001 first (licences); T002–T004 after it.
- **Foundational (T005–T020)**: after Setup; blocks every story. T010 → T011; T012 before T013 and T033.
- **US1 (Phase 3)** and **US2 (Phase 4)**: after Foundational; US2 uses US1's slot form but can start
  with its own page. Together they are the MVP.
- **US3, US4, US5**: after US2 (they need bookings); independent of each other.
- **US6**: after Foundational (T012, T016); its tests need US2's `BookingService`.
- **Polish**: after the stories it covers.

## Parallel Example: Foundational

```text
T005 TunisTime · T006 SlotRules · T007 CheckInCode · T008 DTOs → then T009 tests
T012 SpaceLocks · T014 core names · T015/T016 M1 contracts (different files)
```

## Parallel Example: User Story 2

```text
T029 rules tests · T030 endpoint tests · T031 concurrency tests (write first, see them fail)
T035 page · T036 components (client) while T033 BookingService is built
```

## Implementation Strategy

1. Setup + Foundational.
2. US1 + US2 (MVP): search and book; stop and check quickstart 1–9.
3. US6 next (M1 safety), then US3, US4, US5.
4. Polish and the browser checks; then the feature is ready for Med to merge.
