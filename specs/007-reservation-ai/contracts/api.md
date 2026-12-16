# API contract: M2 AI search assistant

Base path `/api/bookings` (004). Both new endpoints are in the Driver group: policy `Driver` (signed in,
onboarded, active, Driver role); anonymous `401`, suspended `403 account_suspended`, other roles
`403 forbidden`. Changes need the CSRF header `X-Parkiny-Csrf: 1` (`403` without). Problem replies are
`application/problem+json` with `type` = a code; the client shows `Problem_<code>` from `UiText`.

## GET /api/bookings/assist

Whether the assistant is on.

- `200` `{ "available": true }` — `false` when `Assistant:Provider` is `None` (or the provider says so).

## POST /api/bookings/assist

Reads one sentence and returns suggested search fields. **Stores nothing, books nothing** (FR-015).
Rate limit `bookings-assist`: 10 per minute per Driver (`429 too_many_requests`).

Request:

```json
{ "sentence": "près de Tunis City demain à 9h pour 2 heures, place PMR" }
```

`200` (today Monday 2026-12-14 in Tunis):

```json
{
  "place": { "kind": "parking", "parkingId": "…", "name": "Parking Tunis City", "lat": 36.8381, "lng": 10.2386 },
  "startDate": "2026-12-15", "start": "09:00", "endDate": "2026-12-15", "end": "11:00",
  "pmr": true, "vehicle": null,
  "hints": {}
}
```

Partial answer (« samedi soir à 20h »): `startDate` `2026-12-19`, `start` `20:00`, `end`/`endDate` null,
`hints: { "end": "end_missing" }`.

| Status | `type` | When |
|---|---|---|
| 400 | `validation` (field `sentence`) | Missing, empty or longer than 300 characters. |
| 409 | `assist_running` | This Driver already has an analysis running. |
| 422 | `assist_not_understood` | The answer gave nothing usable (not JSON, or every field empty/dropped). |
| 503 | `assist_unavailable` | Assistant off, CLI missing / failed / error answer, or the global cap reached. |
| 504 | `assist_timeout` | No answer within `Assistant:TimeoutSeconds` (18 s). |
| 429 | `too_many_requests` | More than 10 analyses in a minute. |

Hint codes (`hints` values): `place_unknown`, `day_missing`, `start_missing`, `end_missing`, `slot_past`,
`slot_too_far`, `slot_too_long`. Hint keys: `place`, `date`, `start`, `end`.

## GET /api/bookings/search (004, extended)

- New optional query parameter `pmr` (`true` | `1` | `false` | `0`; anything else `400 validation`).
- Each `ParkingResult` gains `freePmrSpaces` (int).
- `SearchResponse` gains `recommended`: `{ "parkingId": "…", "reason": "nearest" | "most_free", "pmrFree":
  true }` or `null` (rules: research.md R11).

Nothing else in 004's contract changes.
