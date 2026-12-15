# Data Model: M2 Réservations

M2 owns one table in its own schema **`bookings`**, in a new `BookingsDbContext` with its own migrations
history table (`bookings.__EFMigrationsHistory`), like `core` and `builder` (constitution I). It holds no
foreign key to other schemas: ids of users, vehicles, parkings, levels and spaces are plain columns, read
through the owners' services (research.md R3).

## Booking (`bookings.Bookings`)

| Field | Type | Rules |
|---|---|---|
| Id | `uniqueidentifier` | Key |
| Code | `char(10)` | Check-in code: 10 Crockford Base32 characters, random (research.md R2). Unique index. Shown as `ABCDE-FGHJK`; QR text `PARKINY:<Code>` |
| DriverId | `uniqueidentifier` | The booking's Driver (core `User.Id`) |
| VehicleId | `uniqueidentifier` | One of the Driver's vehicles at booking time (core `Vehicle.Id`) |
| Plate | `nvarchar(15)` | The vehicle's normalised plate at booking time (spec edge case "vehicle deleted") |
| ParkingId | `uniqueidentifier` | M1 parking, published and not archived at booking time (FR-012) |
| LevelId | `uniqueidentifier` | M1 level of the space |
| SpaceId | `uniqueidentifier` | M1 space, in service at booking time (FR-004) |
| SpaceCode, LevelName | `nvarchar(10)`, `nvarchar(30)` (M1's lengths) | Copies at booking time, for history and lists without calling M1 per row |
| SpaceType | `nvarchar(10)` | `Standard`, `Pmr`, `Electric` at booking time |
| PmrCardConfirmed | `bit` | True when the Driver ticked « J'ai une carte de stationnement PMR »; required true when `SpaceType = Pmr` (FR-007a) |
| StartUtc, EndUtc | `datetime2` (UTC) | Start in the future, at most 30 days ahead; End > Start (an end equal to the start is refused); End − Start ≤ 24 h; both on 15-minute steps in Tunisia time; entered as explicit local start and end dates and times (FR-009, research.md R4, D6) |
| Status | `nvarchar(10)` | `Confirmed`, `CheckedIn`, `Cancelled` (research.md R7) |
| CreatedAt | `datetimeoffset` | |
| CheckedInAt, CheckedInBy | `datetimeoffset?`, `uniqueidentifier?` | Set once, by the parking's Owner, from 15 min before start until end (FR-019, FR-020) |
| CancelledAt | `datetimeoffset?` | Set when cancelled; only while upcoming (FR-017, FR-021a) |
| CancelledBy | `nvarchar(10)?` | `Driver` or `Owner` |
| CancelReason | `nvarchar(200)?` | Required when `CancelledBy = Owner` (1–200 characters, trimmed) |

### Indexes

- `IX_Bookings_Code` unique.
- `IX_Bookings_Space_Time` on `(SpaceId, StartUtc, EndUtc)` filtered `Status <> 'Cancelled'`: overlap checks
  and free counts.
- `IX_Bookings_Vehicle_Time` on `(VehicleId, StartUtc, EndUtc)` filtered the same way (FR-011).
- `IX_Bookings_Driver_End` on `(DriverId, EndUtc)` filtered the same way: "Mes réservations" and the
  limit of 3 (FR-009a).
- `IX_Bookings_Parking_Time` on `(ParkingId, StartUtc)`: day view, `HasAnyAsync`.

### Rules enforced by the service (in one transaction with the locks of research.md R1)

- Overlap: two active bookings overlap when `a.StartUtc < b.EndUtc && b.StartUtc < a.EndUtc` (touching
  ends don't overlap: 10:00–11:00 and 11:00–12:00 are both allowed).
- Active = `Status <> 'Cancelled'`.
- The count of 3 = active bookings of the Driver with `EndUtc > now`.

### State

```text
Confirmed ──(Owner scans, 15 min before start … end)──► CheckedIn
Confirmed ──(Driver or Owner cancels, before start)───► Cancelled
```

Derived for display (research.md R7): upcoming, current, checked in (wins over current), ended, no-show
(Confirmed and `EndUtc ≤ now`).

## Read through other modules (no table in M2)

- **Parking, Level, Space, opening hours, Owner** — M1 `IParkingDirectory` (with the additions in
  [contracts/services.md](contracts/services.md)).
- **Vehicle** — core `IVehicleService.GetForDriverAsync`.
- **Driver name** for the day view — core `ICoreUserService` (display name only, no email or phone).

## Shared code (`Parkiny.Shared/Bookings`)

- `BookingDtos.cs`: requests and responses of [contracts/api.md](contracts/api.md).
- `SlotRules.cs`: local slot (start date and time, end date and time) → validation (15-minute steps,
  end after start, 24 h, 30 days), used by the search form and the server; plus the form's helper that
  moves the end date to the next day when the end time is earlier than the start time.
- `TunisTime.cs`: local ↔ UTC with the `Africa/Tunis` zone (research.md R4). The client uses only its
  formatting; conversions happen on the server.
- `CheckInCode.cs`: format `ABCDE-FGHJK`, parsing of typed codes (case, spaces and dashes ignored, `0`/`O`
  and `1`/`I`/`L` read as Crockford does).
