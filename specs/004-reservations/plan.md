# Implementation Plan: M2 Réservations

**Branch**: `004-reservations` | **Date**: 2026-12-15 (P-0097) | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/004-reservations/spec.md`

**Owner**: Baha Eddine Trabelsi (M2)

## Summary

Drivers search published parkings for a Tunisia-time slot within 2, 5 or 10 km, open one, see its levels
read-only with free and taken spaces, and book a space (or let Parkiny choose) with one of their vehicles.
Each booking has a random check-in code shown as a QR code; the parking's Owner scans or types it on a
« Scanner » page. Drivers see and cancel their bookings; Owners see their bookings per day and can cancel
upcoming ones with a reason. M2 replaces M1's placeholder future-bookings check with the real one.

- **New module** `Modules/Bookings` with its own schema `bookings`, one table `Bookings`
  ([data-model.md](data-model.md)).
- **Double bookings**: one transaction per booking with SQL Server application locks on the space, then
  the vehicle, then the Driver, then the overlap checks and the limit of 3, then the insert (research.md
  R1, D1). M1's layout and level saves take the same space locks and re-check (D7).
- **QR**: `qr-scanner` (MIT) vendored in `wwwroot/lib` for the camera; `QRCoder` (MIT) on the server
  for the image; the QR holds a random 10-character code `PARKINY:<code>`, not the booking id (R2,
  D2–D4). Licences confirmed before the files are added (T001).
- **M1 link**: M2 implements M1's `IFutureBookings` and replaces `NoFutureBookings`; M1 gets one new
  port method and a refusal for « Hors service » (FR-022a); M2 asks M1 for the Owner and the levels of a
  parking through `IParkingDirectory` (R3, [contracts/services.md](contracts/services.md)).
- **Time**: UTC in the database, Tunisia local time at the API edges with explicit start and end dates,
  an end equal to the start refused, `TimeProvider` for "now" (R4, D6).

## Technical Context

**Language/Version**: C# 14 / .NET 10

**Primary Dependencies**:
- Existing: ASP.NET Core 10 minimal APIs, Blazor WebAssembly 10, EF Core 10 on SQL Server, MudBlazor,
  `UiText` FR/EN, `ConfirmDialog`, Leaflet 1.9 (vendored by 002), the 002 read-only canvas, bUnit.
- New (research.md R2): `qr-scanner` (JS, MIT, vendored in `wwwroot/lib/qr-scanner`); `QRCoder` (NuGet,
  MIT) in the API. Both justified in Complexity Tracking. ASP.NET Core's built-in rate limiter (R8, no
  package).

**Storage**: SQL Server, new schema `bookings`, new `BookingsDbContext` and migration.

**Testing**: xUnit, WebApplicationFactory with SQL Server Express, bUnit, as before. A fake
`TimeProvider` for every time rule. A parallel test for SC-003. The authorization matrix gets every new
endpoint.

**Target Platform**: browsers on desktop, tablet and phone (Driver pages and « Scanner » are used on
phones); camera scan needs HTTPS or localhost (browser rule).

**Project Type**: Web application (ASP.NET Core API hosting a Blazor WebAssembly client)

**Performance Goals**: search answer within 2 s with 50 published parkings (SC-002); booking confirmed in
under 1 s without contention; check-in within 10 s of showing the code (SC-005).

**Constraints**: constitution I (no access to other modules' tables), II (policies, ownership checks,
no token in the browser), III (FR/EN, 360 px, design.md), V (tests). No hard-coded UI text; the API
returns codes. Prices only as the M3 placeholder.

**Scale/Scope**: about 1 000 parkings, 10 000 spaces, a few thousand bookings a day at most; 11 new
endpoints (plus one new refusal on M1's layout save), 1 table, 6 pages or panels (search, parking/booking, booking detail with QR, Mes réservations,
Scanner, Owner day view).

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Check | Status |
|---|---|---|
| I. Modular Ownership | `bookings` schema and `BookingsDbContext` belong to M2. M2 reads M1 and core only through `IParkingDirectory`, `IVehicleService`, `ICoreUserService`; M1 reads M2 only through `IFutureBookings`. No cross-schema foreign key. The additions to M1's contract are M1's (Med) and listed for approval. | ✅ Pass |
| II. Secure Authentication | Policies `Driver` and `ParkingOwner`; own-booking and own-parking checks return `404`. QR content is a random code, useless without the Owner's session. QR image `no-store`. Rate limits on booking and check-in. | ✅ Pass |
| III. Desktop-First, Responsive | All pages from 360 px, right at 1536 × 730; design.md colours (free green, taken grey, chosen primary), `ConfirmDialog` for both cancellations; FR/EN keys; menu entries added with the pages. | ✅ Pass |
| IV. Human-Validated AI with Fallback | M2's AI feature (recommendation) is a separate later feature, `007-reservation-ai` (Med, P-0099; backlog Story under PARK-119); this feature is its non-AI fallback. No AI here. | ✅ Pass (AI deferred, by the spec) |
| V. Tests | Unit tests for slot rules, time conversion, overlap, status derivation, code format; integration tests for every endpoint and rule, the parallel test, M1's refusals with the real `FutureBookings`; bUnit for the pages' main states. | ✅ Pass |
| Stack | Two small libraries (`qr-scanner`, `QRCoder`), justified below; no new framework. | ✅ Pass (justified) |

**Post-design re-check**: data-model.md and the contracts keep every check above.

## Project Structure

### Documentation (this feature)

```text
specs/004-reservations/
├── OWNER.md
├── spec.md
├── plan.md              # This file
├── research.md          # R1–R9, decided by Med (P-0098)
├── data-model.md        # bookings.Bookings
├── quickstart.md        # run + 17 checks
├── contracts/
│   ├── api.md           # /api/bookings endpoints, problem codes, M1 refusal
│   └── services.md      # IFutureBookings (M2 implements), IParkingDirectory additions (M1)
├── checklists/requirements.md
└── tasks.md             # Phase 2 (/speckit-tasks), not yet
```

### Source Code (repository root)

```text
src/
├── Parkiny.Api/Modules/Bookings/
│   ├── BookingsModule.cs                 # DbContext, services, Replace(IFutureBookings), endpoints, rate limits
│   ├── Data/Booking.cs, BookingsDbContext.cs, Migrations/
│   ├── Search/SearchService.cs + endpoints
│   ├── Flow/BookingService.cs         # create (locks R1), pick for me (R6), cancel
│   ├── Flow/BookingLocks.cs           # vehicle and Driver locks (space lock: core SpaceLocks)
│   ├── Owner/OwnerBookingService.cs      # day view, check-in, Owner cancel
│   ├── Qr/QrImage.cs                     # QRCoder → SVG
│   └── Contracts/FutureBookings.cs       # M1's IFutureBookings
├── Parkiny.Api/Modules/Core/Locks/SpaceLocks.cs   # shared space:{id} app locks (D1, D7)
├── Parkiny.Api/Modules/Core/Users/CoreUserService.cs  # + GetDisplayNamesAsync(ids) (D5)
├── Parkiny.Api/Modules/ParkingBuilder/   # M1 additions (contracts/services.md, approved by Med, P-0098)
│   ├── Contracts/IParkingDirectory.cs, ParkingDirectory.cs   # OwnerId, GetOwnedAsync, GetLevelsAsync
│   ├── Contracts/IFutureBookings.cs, NoFutureBookings.cs      # ListForSpacesAsync
│   ├── Layouts/LayoutService.cs                               # FR-022a refusal; space locks + re-check (D7)
│   └── Parkings/LevelService.cs                               # space locks + re-check on level delete (D7)
├── Parkiny.Client/Modules/Bookings/
│   ├── Pages/Search.razor, ParkingBooking.razor, MyBookings.razor, BookingDetail.razor,
│   │   Scanner.razor, OwnerDay.razor
│   ├── Components/SlotPicker, ResultList, BookingSummary, QrView, CheckInCard
│   └── BookingsApi.cs
├── Parkiny.Client/wwwroot/js/search-map.js, qr-scan.js
├── Parkiny.Client/wwwroot/lib/qr-scanner/  # vendored, with LICENSE
├── Parkiny.Client/Resources/UiText(.en).resx   # Bookings_* and Problem_* keys
└── Parkiny.Shared/Bookings/BookingDtos.cs, SlotRules.cs, TunisTime.cs, CheckInCode.cs, BookingProblemTypes.cs
tests/Parkiny.Tests/
├── Unit/Bookings/                        # slot rules, time, overlap, status, code, pick-for-me order
├── Integration/Bookings/                 # endpoints, rules, ConcurrentBookingTests, M1 refusals
└── Components/Bookings/                  # bUnit: search, booking summary (PMR box), lists, scanner fallback
```

**Structure Decision**: one new module folder per layer, like `ParkingBuilder`. Outside M2:
`SqlServerFixture.ResetAsync` clears `bookings.Bookings`; `ProblemMessages`, `Navigation.BuildMenu` (« Trouver
une place », « Mes réservations », « Réservations », « Scanner ») and the authorization matrix get the new
entries; M1 gets the additions above.

## Decisions confirmed by Med (2026-12-15, P-0098)

| # | Decision | Chosen |
|---|---|---|
| D1 | Preventing double bookings (R1) | **A**: one transaction per booking; lock the space, then the vehicle, then the Driver (fixed order); check overlaps and the limit of 3; save |
| D2 | QR reader (R2) | **`qr-scanner` (MIT)**, served from `wwwroot/lib/qr-scanner` with its LICENSE; licence confirmed before adding (T001) |
| D3 | QR image (R2) | **`QRCoder` (MIT)** on the server, SVG; licence confirmed before adding (T001) |
| D4 | QR content (R2) | **Random code** `PARKINY:<code>`, unique index; 10 lookups per minute per Owner |
| D5 | M1 and core additions (R3) | **Approved**: `ListForSpacesAsync`, the `409 spaces_booked_out_of_service` refusal on layout save, `OwnerId` / `GetOwnedAsync` / `GetLevelsAsync` on `IParkingDirectory`, and a user display-name lookup by ids in the shared core |
| D6 | Time (R4) | **UTC in the database, local at the edges**, except: an end equal to the start is refused (validation), like M1's opening hours; a 24-hour booking is entered with an explicit end date |
| D7 | Race between M1's check and its save (R1) | **Closed now** (4 files: shared `SpaceLocks`, M2 booking, M1 `LayoutService` and `LevelService` take the space locks and re-check). Unpublish vs a new booking stays a documented known limit (R1) |

## Complexity Tracking

| Addition | Why Needed | Simpler Alternative Rejected Because |
|---|---|---|
| `qr-scanner` (JS, vendored) | FR-018: the Owner scans the QR code with a camera; Med asked for a small local library | The browser's `BarcodeDetector` is missing in several browsers; writing a decoder is out of scope |
| `QRCoder` (NuGet) | FR-014: the Driver's booking shows a QR code | Drawing QR codes by hand is out of scope; a JS generator adds a second vendored file and interop |
| SQL Server application locks | FR-009a, FR-010, FR-011 under concurrency (SC-003) | SQL Server has no range exclusion constraint; serializable range locks block more and deadlock (R1) |
