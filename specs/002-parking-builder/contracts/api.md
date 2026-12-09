# API Contract: Parking Builder (M1)

Served by `Parkiny.Api` under `/api/builder`. DTOs and validators live in `Parkiny.Shared/ParkingBuilder`.
The common rules of [001 api.md](../../001-shared-core/contracts/api.md) apply:

- `X-CSRF: 1` header;
- RFC 7807 problems with a `type` code;
- `400 validation` with `errors` per field, including unreadable bodies;
- JSON in camelCase, enums as strings;
- `401` before `403` before `400`.

**Access**: every endpoint requires policy `ParkingOwner`: a signed-in, active user with the Parking
Owner role (research.md B15).
- Anyone else gets `401` (anonymous) or `403` (`forbidden`, or `account_suspended` for a suspended
  user).
- A parking that isn't the caller's, or that is archived, is `404 not_found`. The same applies to its
  levels.

## Parkings

| Method & path | Body | Success | Errors |
|---|---|---|---|
| `GET /api/builder/parkings` | – | `200` `ParkingSummary[]` (caller's, not archived, newest first) | |
| `POST /api/builder/parkings` | `SaveParkingRequest` + `firstLevelName` | `201` `ParkingDetails` (Draft, one level) | `validation` |
| `GET /api/builder/parkings/{id}` | – | `200` `ParkingDetails` | `not_found` |
| `PUT /api/builder/parkings/{id}` | `SaveParkingRequest` | `200` `ParkingDetails` (status unchanged, FR-003) | `validation`, `not_found` |
| `POST /api/builder/parkings/{id}/publish` | – | `200` `ParkingDetails` (Published) | `publish_incomplete` (409, `missing: [...]`), `not_found` |
| `POST /api/builder/parkings/{id}/unpublish` | – | `200` `ParkingDetails` (Draft) | `has_future_bookings` (409), `not_published` (409), `not_found` |
| `DELETE /api/builder/parkings/{id}` | – | `204` (deleted, or archived if it was ever published) | `parking_published` (409: unpublish first), `not_found` |

- **Publish**: publishing a parking that is already published returns `200` unchanged.
  `publish_incomplete` lists the codes `name`, `address`, `location`, `opening_hours`,
  `in_service_space` and `entrance` (research.md B14).
- **Unpublish**: `not_published` means the parking is a draft.

`SaveParkingRequest`
```json
{
  "name": "Parking Lac 2",
  "address": "Rue du Lac Léman, Les Berges du Lac, Tunis",
  "latitude": 36.8381, "longitude": 10.2386,
  "alwaysOpen": false,
  "periods": [ { "day": "Monday", "opens": "07:00", "closes": "22:00" },
               { "day": "Friday", "opens": "18:00", "closes": "02:00" } ]
}
```
- `latitude` and `longitude` may be null while the parking is a draft. They are required to publish.
- `periods`: at most one per day; `closes ≠ opens`; `closes < opens` crosses midnight (FR-025).
- Errors are keyed `name`, `address`, `location`, `periods`, and `firstLevelName` on create.

`ParkingSummary`:
```json
{ "id", "name", "status": "Draft|Published", "spaces": 20, "pmr": 2, "electric": 3 }
```

`ParkingDetails`: the `SaveParkingRequest` fields plus `id`, `status`, `everPublished`,
`levels: [{ "id", "name", "position", "spaces", "pmr", "electric" }]` in tab order, and the codes and
zone letters already used in the parking, `spaceCodes: ["A01", …]` and `zoneLetters: ["A", …]` (spaces
and levels that aren't removed). The builder uses them to give new spaces and zones a free code or
letter across levels (research.md B7, D2).

## Levels

| Method & path | Body | Success | Errors |
|---|---|---|---|
| `POST /api/builder/parkings/{id}/levels` | `{ "name": "Niveau -1" }` | `201` `LevelSummary` (added last) | `validation` (`name`: empty, too long, duplicate), `not_found` |
| `PUT /api/builder/parkings/{id}/levels/{levelId}` | `{ "name": "…" }` | `200` `LevelSummary` | `validation`, `not_found` |
| `PUT /api/builder/parkings/{id}/levels/order` | `{ "levelIds": ["…", "…"] }` (every level exactly once) | `200` `LevelSummary[]` | `validation`, `not_found` |
| `DELETE /api/builder/parkings/{id}/levels/{levelId}` | – | `204` | `spaces_booked` (409, `codes: [...]`), `not_found` |

Deleting the only level of a parking is allowed (the spec sets no minimum).

## Layout of a level

| Method & path | Body | Success | Errors |
|---|---|---|---|
| `GET /api/builder/parkings/{id}/levels/{levelId}/layout` | – | `200` `LevelLayout` | `not_found` |
| `PUT /api/builder/parkings/{id}/levels/{levelId}/layout` | `LevelLayout` (the whole level) | `200` `LevelLayout` (as stored) | `validation`, `duplicate_space_code` (409, `codes: [...]`), `spaces_booked` (409, `codes: [...]`), `not_found` |

`LevelLayout`
```json
{
  "zones":     [ { "id", "letter": "A", "x", "y", "width", "length", "rotation", "spaceCount": 10, "angle": 90 } ],
  "spaces":    [ { "id", "zoneId": "… | null", "code": "A01", "type": "Standard|Pmr|Electric",
                   "outOfService": false, "x", "y", "width", "length", "rotation" } ],
  "aisles":    [ { "id", "x", "y", "width", "length", "rotation", "direction": "TwoWay|OneWay" } ],
  "entrances": [ { "id", "x", "y", "kind": "Entrance|Exit|EntranceExit" } ]
}
```

- **Whole replace**: the server makes the level match the request in one transaction. Elements that
  are new are inserted, and elements that are missing are removed: deleted, or soft-deleted once the
  parking was ever published (B9). Last save wins (spec edge case).
- **Refused saves**: the whole save is refused and nothing changes when:
  - a code is duplicated in the parking (across levels);
  - a zone letter is already used on another level of the parking (`validation`, keyed
    `zones[2].letter`; B7);
  - a removed space has future bookings (asked of `IFutureBookings`, B8; regenerating a zone is such a
    save);
  - a shape is invalid (`errors` keyed `spaces[3].code`, etc.);
  - an id belongs to another level or parking.
- **Not checked by the server**: auto-fill's guards (B6) run on the client before the spaces exist.
  Generated spaces are then ordinary spaces (FR-013).

## Problem types added by M1

| Code | Status | When |
|---|---|---|
| `publish_incomplete` | 409 | Publish with missing items; `missing` lists them |
| `has_future_bookings` | 409 | Unpublish while M2 reports future bookings |
| `not_published` | 409 | Unpublish a draft |
| `parking_published` | 409 | Delete a published parking |
| `spaces_booked` | 409 | Layout save or level delete would remove booked spaces; `codes` lists them |
| `duplicate_space_code` | 409 | Layout save with codes already used in the parking; `codes` lists them |

The client shows each one through a `Problem_<code>` resource key (design.md "Language").
