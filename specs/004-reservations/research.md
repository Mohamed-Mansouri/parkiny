# Research: M2 Réservations

Phase 0 of the plan for [spec.md](spec.md). Each item gives the options, a recommendation and why.
Med decided D1–D7 on 2026-12-15 (P-0098); each item says what was chosen.
Claims about outside libraries are tagged [verified in repo], [from memory, to check] or [unverified].

## R1. Preventing double bookings at the same moment — **decided: A (Med, P-0098)**

The spec needs three rules to hold even when requests arrive at the same moment: no overlap on a space
(FR-010), no overlap for a vehicle (FR-011), at most 3 upcoming or current bookings per Driver (FR-009a);
SC-003 tests 20 parallel requests.

SQL Server has **no range exclusion constraint** (PostgreSQL's `EXCLUDE USING gist` has no equivalent), so
"two time ranges must not overlap" can't be a plain unique index on the booking row.

| Option | How | For | Against |
|---|---|---|---|
| **A. Application locks** (recommended) | In one transaction: `sp_getapplock` (exclusive, transaction-owned) on `space:{id}`, then `vehicle:{id}`, then `driver:{id}` (fixed order); then check the overlaps and the count; insert; commit (locks released). | Covers all three rules the same way, including the count of 3, which no constraint can express. Only bookings touching the same space, vehicle or Driver wait for each other. Sorted order means no deadlock between bookings. Plain SQL in EF Core's transaction. | The guarantee lives in M2's booking code: every write path must take the locks (there is one: `BookingService.CreateAsync`). Needs a unit-level review and the SC-003 test. |
| B. Serializable isolation with `UPDLOCK, HOLDLOCK` on the overlap queries | The overlap `SELECT`s take key-range locks on indexes `(SpaceId, StartUtc)` etc. until commit. | Standard SQL Server pattern; no named locks. | Range locks cover more than the slot (neighbouring keys), so unrelated bookings wait or deadlock; deadlocks must be retried (error 1205). The count of 3 needs a third range lock. Harder to reason about and to test. |
| C. Slot rows with unique indexes | One row per 15-minute step per booking in `BookingSlots(SpaceId, SlotStart)` unique, and `(VehicleId, SlotStart)` unique. | The database itself refuses any overlap, even from a buggy path. | Up to 96 rows per booking (24 h), deleted on cancel; still needs a lock for the count of 3. More data and code for the same result. |

**Decision: A (Med, P-0098).** It is the only option that covers the count rule without extra machinery, it
blocks only the requests that really compete, and it can't deadlock between bookings because the lock
order is fixed. The guarantee is checked by an integration test that fires 20 parallel requests for one
space (exactly one `201`), 20 for one vehicle on 20 spaces (exactly one), and 4 for one Driver on 4
vehicles (exactly 3) (SC-003).

**M1's side of the same race (D7, closed now)**: M1 checks future bookings, then removes a space or
sets it out of service (002 `LayoutService`, `LevelService`), in two steps; a booking confirmed between
the two would slip through. Med asked to close it if small (P-0098), and it is: 4 files.
- The lock is a **shared-core helper**, `src/Parkiny.Api/Modules/Core/Locks/SpaceLocks.cs`:
  `AcquireAsync(DatabaseFacade db, IEnumerable<Guid> spaceIds)` takes `space:{id}` app locks
  (exclusive, owned by the current transaction), sorted by id, so M1 and M2 use the same names.
- **M2** `BookingService.CreateAsync` takes the space lock through it, then the vehicle and Driver locks.
- **M1** `LayoutService.SaveAsync` (spaces deleted, directly, by zone or by regeneration, and spaces set
  out of service) and `LevelService` (a level's spaces on delete) take the locks inside their existing
  transaction, then **re-check** `IFutureBookings` before writing; the early check stays for the
  normal case.
- Why it is safe: a booking holds `space:{id}` from its check to its commit, and M1 holds the same lock
  from its re-check to its commit, so one of them always sees the other's result. M1 locks only spaces,
  M2 takes one space lock first, so no cycle (no deadlock).
- Still a known limit: **unpublishing** races with a booking on any space of the parking (the parking
  check is not under a lock). It is a parking-wide lock for a rare case; left for later, recorded here.

## R2. QR code: library and content — **decided (Med, P-0098)**

Med: `qr-scanner` (MIT) for the camera scan, served from `wwwroot/lib` with its LICENSE; `QRCoder` (MIT)
on the server; the QR holds a random code `PARKINY:<code>` with a unique index; 10 lookups per minute.
**Licences confirmed (T001, checked on the web by the orchestrator, Med, P-0099): both MIT.**

| Library | Licence | Copyright | Source | Version |
|---|---|---|---|---|
| `qr-scanner` | MIT | "Copyright (c) 2017 Nimiq, danimoh" | https://github.com/nimiq/qr-scanner/blob/master/LICENSE | The repo has no GitHub releases: the files come from a **pinned npm package version**; the exact version and the SHA-256 of each vendored file are recorded below when T002 vendors them |
| `QRCoder` | MIT | "Copyright (c) 2013-2025 Raffael Herrmann" and "Copyright (c) 2024-2025 Shane Krueger" | https://github.com/Shane32/QRCoder (moved from codebude/QRCoder); https://www.nuget.org/packages/QRCoder | **1.9.0** (latest on NuGet) |

**`qr-scanner` vendored files** (T002, P-0100): version **1.4.2** (latest on npm), from
`npm pack qr-scanner@1.4.2` run by the orchestrator. The package matches the registry, checked again
when copying: `dist.shasum` (SHA-1) `bc4fb88022a8c9be95c49527a1c8fb8724b47dc4`, `dist.integrity`
`sha512-kV1yQUe2FENvn59tMZW6mOVfpq9mGxGf8l6+EGaXUOd4RBOLg7tRC83OrirM5AtDvZRpdjdlXURsHreAOSPOUw==`.
Files in `src/Parkiny.Client/wwwroot/lib/qr-scanner/`, unchanged from `package/`:

| File | Bytes | SHA-256 |
|---|---|---|
| `qr-scanner.umd.min.js` | 16 082 | `40AA3FE4E1083073D7898C0895E98D5AA4D469A5C1AAB6F357C0284EF75B413D` |
| `qr-scanner-worker.min.js` | 43 994 | `F4D8445F5A15C4E5F71A8C8C062C6443F09DB370B8D3FE1FBDC7FE7889630D14` |
| `LICENSE` | 1 071 | `F9E6B44D80D0EB44442C7E66AF8A756709A61E4D9ADF0A54B8951A92ECE734E2` |

The `.map` files are not vendored: the two scripts still end with `sourceMappingURL`, so browser dev
tools may log a missing source map; the app is not affected.

Two separate needs: **showing** a QR code to the Driver, and **reading** it with the Owner's camera.

### Reading (Owner's « Scanner » page) — Med: a small library served locally from `wwwroot/lib`, no CDN

| Library | Licence | Size (min) | Notes |
|---|---|---|---|
| **nimiq `qr-scanner` 1.4.x** (recommended) | MIT (confirmed, table above) | ≈ 16 kB + ≈ 45 kB worker [unverified] | Camera handling and decoding in a Web Worker; uses the browser's `BarcodeDetector` when present. Two files to vendor. |
| `jsQR` 1.4 | Apache-2.0 [from memory, to check] | ≈ 130 kB [unverified] | Decoder only: we write the camera loop (`getUserMedia`, canvas) ourselves. No release since 2021. |
| `@zxing/library` / `html5-qrcode` | Apache-2.0 [from memory, to check] | 300 kB+ [unverified] | Many formats we don't need; `html5-qrcode` brings its own UI, which would clash with design.md. |
| Browser `BarcodeDetector` only | none | 0 | Not available in Firefox or in desktop Chrome on Windows [unverified]: not enough on its own. |

**Recommendation: `qr-scanner`**, vendored in `src/Parkiny.Client/wwwroot/lib/qr-scanner/` with its
`LICENSE`, like Leaflet (002 B11). A small `js/qr-scan.js` module starts and stops the camera and passes
each decoded text to Blazor. If the camera is missing, refused or the code can't be read, the typed code
field is always on the page (FR-018).

### Showing (Driver's booking)

| Option | Licence | Notes |
|---|---|---|
| **`QRCoder` (NuGet) on the server** (recommended) | MIT [from memory, to check] | Pure C#, renders an SVG string; one endpoint returns it for the Driver's own booking. Unit-testable; no JS. |
| `qrcode-generator` (JS, Kazuhiko Arase), vendored | MIT [from memory, to check] | Draws in the browser; adds a second JS file and interop. |

**Recommendation: `QRCoder`** on the server (SVG inline in `GET /api/bookings/{id}`, `qrSvg`; first planned as `GET /api/bookings/{id}/qr.svg`, dropped in P-0101 because an `<img>` request can't send the CSRF header; Driver's own booking
only). It is a new package; it is justified in the plan's Complexity Tracking.

### What the QR code holds

- **Not the booking id.** A random **check-in code** per booking: 10 characters from Crockford Base32
  (no I, L, O, U; 50 bits), from `RandomNumberGenerator`, unique index, shown to people as `ABCDE-FGHJK`.
- The QR text is `PARKINY:` + the code, so the scanner ignores other QR codes; typing the code gives the
  same result.
- **Random rather than signed**: a signed token (HMAC of the booking id) needs a key to keep and rotate,
  and still needs a lookup; a random code is simply looked up. 50 bits can't be guessed in practice, and
  the lookup is limited anyway: only the Owner of **that booking's parking** gets an answer (`404`
  otherwise, the same as an unknown code), and the check-in endpoint is rate-limited per Owner
  (10 per minute).
- The code is stored as is (the Driver must see it again); it grants nothing on its own, because check-in
  also needs the parking's Owner signed in.

## R3. The future-bookings check for M1 (FR-022, FR-022a)

M1 already defines the port `IFutureBookings` and registers `NoFutureBookings` (002 contracts/services.md,
`src/Parkiny.Api/Modules/ParkingBuilder/Contracts/`) [verified in repo]. M1 calls it from `LayoutService`,
`LevelService` and `ParkingService`.

**Decision (recommended, not open unless Med objects):**
- M2 implements `IFutureBookings` in `Modules/Bookings/Contracts/FutureBookings.cs`, reading **M2's own**
  table, and `BookingsModule` **replaces** M1's registration (`services.Replace(...)`, so the order of
  module registration doesn't matter). M1's code is unchanged for FR-022.
- "Future" = not cancelled and `EndUtc > now` (spec FR-022), so current bookings count and no-shows stop
  counting once they end.
- **FR-022a needs one addition to the port**: the out-of-service refusal must list the bookings
  (« 2 réservations à venir… », with dates and times). New method
  `ListForSpacesAsync(spaceIds) → (SpaceId, StartUtc, EndUtc)` — no Driver data crosses to M1. M1's
  `LayoutService` calls it for spaces whose `OutOfService` goes from false to true and returns a new
  outcome `SpacesBookedOutOfService` with the list; the builder shows it in its error banner.
- **Race window (R1)**: the port's methods are read-only; closing the window fully means M1 calling a
  `LockSpacesAsync` before its own save. Proposed as a small follow-up, not required by the spec.
- M1 is never given M2's DbContext; M2 never reads M1's tables. M2 reads parkings and spaces only through
  `IParkingDirectory`.

### What M2 needs added to M1's `IParkingDirectory`

- **Owner of a parking**: check-in, the day view and Owner cancellation must know whether the signed-in
  Owner owns the booking's parking. `IParkingDirectory` has no owner today [verified in repo]. Addition:
  `OwnerId` on `ParkingReference`, and `GetOwnedAsync(ownerId)` (the Owner's non-archived parkings, for the
  day view's filter).
- **Space shapes for the booking page**: the driver view (002 US7) already draws a level read-only from
  the builder's layout endpoints, which are Owner-only. M2 needs the same drawing for Drivers of a
  published parking: `GetLevelsAsync(parkingId)` returning levels with their spaces, aisles and entrances
  (no images), reused by the read-only canvas component.

These are additions to M1's contract, owned by M1 (Med): listed in [contracts/services.md](contracts/services.md)
for Med's approval.

## R4. Tunisia local time — **decided (Med, P-0098), with one change: no implicit 24 h**

- **Stored**: `StartUtc` and `EndUtc` as `datetime2` in **UTC** (a `DateTime` with `Kind = Utc`). Event
  times (`CreatedAt`, `CancelledAt`, `CheckedInAt`) are `DateTimeOffset` like the rest of the app.
- **Zone**: `TimeZoneInfo.FindSystemTimeZoneById("Africa/Tunis")` (IANA ids work on Windows with ICU in
  .NET 6+ [from memory, to check]). Tunisia is UTC+1 with no daylight saving today; going through the
  zone keeps the code right if that changes.
- **At the edges**:
  - The API takes a slot as **local dates and times, both explicit**: `startDate`, `start`, `endDate`,
    `end` (`"2026-12-20"`, `"23:00"`, `"2026-12-21"`, `"01:30"`). The end must be after the start: **an
    end equal to the start is refused** (`validation`), like M1's opening hours (Med, P-0098). A 24-hour
    booking is entered with the next day as end date. The form sets the end date to the start date and
    moves it to the next day when the chosen end time is earlier than the start time, showing it. The
    server converts to UTC once (`TunisTime.ToUtc`).
  - Responses carry local wall times as strings (`"2026-12-20T23:00"`) plus the UTC instants; the client
    shows the strings and never converts with the browser's zone (a Driver abroad still sees Tunisia
    times).
  - Opening hours are local: the slot is checked with M1's `OpeningHours.IsOpen` on local times, every
    15 minutes from start to end (a slot is inside one opening period when every step is open and the
    end is at most the period's close) — `OpeningHours` already handles after-midnight periods [verified
    in repo].
  - Day view: "a day" is local midnight to midnight, converted to UTC for the query.
  - "Now" comes from `TimeProvider` (injected; tests use a fake clock, as 003 did) [verified in repo].
- **Rejected**: storing local times (comparisons break if an offset ever changes, and every query must
  know the zone); `datetimeoffset` with +01:00 for slots (works, but equality and indexes compare
  instants anyway, and the API still needs the local strings).

## R5. Search

- `IParkingDirectory.GetPublishedAsync()` returns every published parking [verified in repo]; at the
  project's scale (≈ 1 000 parkings) M2 filters in memory: straight-line distance (haversine) ≤ radius
  (2 / 5 / 10 km), open for the whole slot (R4), sort by distance, take 20, report `more: true` when
  more matched (FR-002).
- Free counts: one query on M2's table for active bookings overlapping the slot, grouped by parking,
  subtracted from the in-service space count of `GetSpacesAsync` (one call per listed parking, at most
  20). "Complet" parkings go last (FR-003).
- The map reuses M1's vendored Leaflet (`wwwroot/lib/leaflet`) with a new `js/search-map.js` (pins, the
  chosen place, the radius circle, "my position" through `navigator.geolocation`).

## R6. Choosing for the Driver (« Choisir pour moi »)

Free, in-service spaces for the slot, excluding PMR unless « Place PMR » is on (then PMR only), in level
order then code order (stable, testable). **One space lock at a time** (Med, P-0099): lock the first
candidate, check it inside the transaction; if it was taken meanwhile, release that lock and try the
next. So « Choisir pour moi » never holds more than one space lock, like a manual booking. No space →
`409 no_space_fits`.

## R7. Statuses

Stored: `Confirmed`, `CheckedIn`, `Cancelled` (+ `CancelledBy`: `Driver` / `Owner`, `CancelReason`).
Derived at read time from `now`: upcoming (`Confirmed`, start > now), current (`Confirmed`, start ≤ now <
end), checked in (`CheckedIn`, now < end: **checked in wins over current**, Med, P-0099), ended (end ≤
now, checked in: once the booking is over it is "ended"), no-show (end ≤ now, never checked in),
cancelled. No background job is needed.

## R8. Rate limits

ASP.NET Core's built-in rate limiter (in the framework, not a package): booking creation 10 per minute
per user, check-in lookups 10 per minute per Owner (R2). Refusals are `429` with code `too_many_requests`.

## R9. M2's AI feature

Not in this feature (spec Context). Constitution IV is met by the later feature; this feature's search
and booking are its non-AI fallback. Noted in the plan's Constitution Check.

**Tracked (Med, P-0099)**: it is its own feature after 004, like 003 for M1: branch
`007-reservation-ai`, owner Baha Eddine Trabelsi (007 is in the orchestrator's `team.json`). Until it is
specified, the backlog Story **PARK-128** under Epic PARK-119 holds it: « Recommandation IA (feature 007, après 004) »,
unassigned, label `owner-baha`.
