# API Contract: Shared Core

Served by `Parkiny.Api` on the same origin as the client. DTOs live in `Parkiny.Shared/Core`.

**Common rules**
- All `/api/*` calls and `POST /bff/logout` require header `X-CSRF: 1` (else `403`).
- Unless marked *anonymous* or *onboarding*, an endpoint requires a signed-in, onboarded, **active**
  user. A suspended user gets `403` with problem type `account_suspended` (FR-011).
- Errors use RFC 7807 problem details; `type` is one of the codes listed per endpoint, plus
  `validation` (`400`, with `errors` per field), `forbidden` (`403`), `not_found` (`404`).
- JSON, camelCase. Enums as strings: roles `Driver`, `ParkingOwner`, `Administrator`;
  vehicle types `Car`, `Motorcycle`, `Van`; status `Active`, `Suspended`.

## BFF endpoints

| Method & path | Access | Behaviour |
|---|---|---|
| `GET /bff/login?returnUrl=/x` | anonymous | Redirects to Google; back to `returnUrl` (local paths only) |
| `POST /bff/logout` | any session | Ends the session; `204` |
| `GET /bff/user` | anonymous | Always `200` with `SessionInfo` |

`SessionInfo`
```json
{
  "state": "Anonymous | Onboarding | SignedIn | Suspended",
  "userId": "guid | null",
  "displayName": "string | null",
  "email": "string | null",
  "roles": ["Driver", "ParkingOwner"]
}
```

## Onboarding

| Method & path | Access | Body | Success | Errors |
|---|---|---|---|---|
| `POST /api/core/onboarding` | onboarding session only (policy `Onboarding`) | `{ "roles": ["Driver","ParkingOwner"] }` (1–2 items, no `Administrator`) | `201` + `SessionInfo` | `validation`, `already_onboarded` (409), `forbidden` (403), `401` |

- `409 already_onboarded`: an onboarding session whose Google account already has a Parkiny account
  (double submit, or the role choice completed in another tab).
- `403 forbidden`: a signed-in session (already onboarded).
- `401`: an anonymous session, like every other endpoint.

## My profile and roles (any role)

| Method & path | Body | Success | Errors |
|---|---|---|---|
| `GET /api/core/me` | – | `200` `Profile` | |
| `PUT /api/core/me` | `{ "displayName": "…", "phone": "+33…" \| null }` | `200` `Profile` | `validation` |
| `POST /api/core/me/roles` | `{ "role": "Driver" \| "ParkingOwner" }` | `200` `Profile` | `validation` (Administrator or role already held) |

`Profile`
```json
{ "id": "guid", "displayName": "…", "email": "…", "phone": "+33…", "roles": ["Driver"], "createdAt": "…" }
```

## My vehicles (policy `Driver`)

| Method & path | Body | Success | Errors |
|---|---|---|---|
| `GET /api/core/me/vehicles` | – | `200` `Vehicle[]` | |
| `POST /api/core/me/vehicles` | `{ "plate": "ab-123-cd", "type": "Car" }` | `201` `Vehicle` | `validation`, `duplicate_plate` (409) |
| `PUT /api/core/me/vehicles/{id}` | same as POST | `200` `Vehicle` | `validation`, `duplicate_plate` (409), `not_found` |
| `DELETE /api/core/me/vehicles/{id}` | – | `204` | `not_found` |

`Vehicle`: `{ "id": "guid", "plate": "AB123CD", "type": "Car" }`. A vehicle of another user is
reported as `not_found`.

## Administration (policy `Administrator`)

| Method & path | Body / query | Success | Errors |
|---|---|---|---|
| `GET /api/core/admin/users` | `?search=&page=1&pageSize=25` | `200` `Page<UserSummary>` | |
| `PUT /api/core/admin/users/{id}/roles` | `{ "roles": ["Driver","Administrator"] }` (≥1) | `200` `UserSummary` | `validation`, `self_action_forbidden` (only when removing one's own `Administrator`), `last_admin` (409), `not_found` |
| `POST /api/core/admin/users/{id}/suspend` | – | `200` `UserSummary` | `self_action_forbidden`, `last_admin` (409), `not_found` |
| `POST /api/core/admin/users/{id}/reactivate` | – | `200` `UserSummary` | `not_found` |

`UserSummary`: `{ "id", "displayName", "email", "roles": [], "status", "createdAt" }`
`Page<T>`: `{ "items": [T], "page", "pageSize", "total" }`

Every successful role change, suspension and reactivation writes an `AccountAction` row (FR-030).
An Administrator may add or remove their own `Driver` / `ParkingOwner` roles here (FR-028).

## Services for other modules (in-process, not HTTP)

| Interface | Used for |
|---|---|
| `ICoreUserService.GetAsync(userId)` | name, email, roles, status of a user |
| `IVehicleService.GetForDriverAsync(userId)` | a Driver's vehicles (e.g. M2 booking) |
| `ICurrentUser` | id and roles of the caller in the current request |
