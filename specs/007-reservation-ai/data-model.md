# Data model: M2 AI search assistant

Nothing is stored: no table, no migration. The shapes below are request/response values
(`src/Parkiny.Shared/Bookings/AssistDtos.cs`) and the server's in-memory answer.

## AssistRequest (POST body)

| Field | Type | Rules |
|---|---|---|
| `sentence` | string | Required; 1–300 characters after trimming; else `400 validation` on `sentence`. Control characters become spaces before use. |

## AssistantAnswer (server only, what the model said)

Read strictly from the model's JSON; a field of the wrong kind or out of range is **dropped** (null/false),
never guessed (FR-004).

| Field | Type | Kept when |
|---|---|---|
| `Place` | string? | A JSON string, 1–100 characters after trimming. |
| `MyPosition` | bool | JSON `true`. |
| `Day` | string? | `today`, `tomorrow`, `after_tomorrow`, `monday`…`sunday`, or a valid `yyyy-MM-dd`. |
| `Start`, `End` | TimeOnly? | `H:mm` or `HH:mm`, 00:00–23:59 (`24:00` read as 00:00). |
| `DurationMinutes` | int? | A whole JSON number 1–10080. |
| `Pmr` | bool | JSON `true`. |
| `Vehicle` | VehicleType? | `car`, `motorcycle` or `van`. |

## AssistSuggestion (POST reply)

| Field | Type | Meaning |
|---|---|---|
| `place` | AssistPlace? | `{ kind: "parking", parkingId, name, lat, lng }` or `{ kind: "myPosition" }`; null when no place was said or matched. |
| `startDate`, `endDate` | string? | `yyyy-MM-dd` (Tunisia). |
| `start`, `end` | string? | `HH:mm`, on 15-minute steps. |
| `pmr` | bool | The Driver asked for a PMR space. |
| `vehicle` | VehicleType? | `Car` / `Motorcycle` / `Van`. |
| `hints` | map field → code | Fields left empty and why: `place` → `place_unknown`; `date` → `day_missing` / `slot_too_far`; `start` → `start_missing` / `slot_past`; `end` → `end_missing` / `slot_too_long`. |

A reply with no place, no date, no start, no end, `pmr` false and no vehicle is not sent: the endpoint answers
`422 assist_not_understood` instead.

## AssistInfo (GET reply)

| Field | Type | Meaning |
|---|---|---|
| `available` | bool | False when `Assistant:Provider` is `None` (the box is read-only). |

## Search changes (004 shapes, extended)

- `ParkingResult.FreePmrSpaces` (int, new, last): free PMR spaces of that parking for the slot (same rule as
  `FreeSpaces`: not out of service, no overlapping active booking).
- `SearchResponse.Recommended` (Recommendation?, new, last): `{ parkingId, reason, pmrFree }`; `reason` is
  `nearest` (a place was given) or `most_free`; `pmrFree` is true when « Place PMR » was asked and the
  recommended parking has a free PMR space. Null when fewer than two listed parkings have free spaces.
- Query parameter `pmr` (`true`/`1`, optional) on `GET /api/bookings/search`: used only for the
  recommendation.

## Client URL state (Search page)

`/search?startDate&start&endDate&end&radiusKm[&lat&lng][&pmr=1][&vehicleId=<guid>]`; the parking page
`/search/parkings/{id}?<slot>[&pmr=1][&vehicleId=<guid>]` opens with « Place PMR » on and that vehicle chosen
(when it is one of the Driver's).
