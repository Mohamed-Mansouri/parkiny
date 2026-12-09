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
- A request body that can't be read (malformed JSON, a value of the wrong type such as a number where
  a string is expected, or a missing body where one is required) → `400` `validation`, never another
  status or a non-problem error, on every endpoint. `errors` is keyed by the top-level camelCase
  property where reading stopped (the JSON error's path: e.g. `"roles"` for `{ "roles": [1] }` and for
  the malformed `{ "roles": [`), or `"body"` when the error is at the root or there is no JSON to read
  (`not json`, missing body). Authentication and authorization still come first (`401` / `403` before
  `400`).

## BFF endpoints

| Method & path | Access | Behaviour |
|---|---|---|
| `GET /bff/login?returnUrl=/x` | anonymous | Redirects to Google (challenge on scheme `Google`); back to `returnUrl`. Local paths only: a non-local `returnUrl` (e.g. `https://evil.example/`, `//evil.example`) → `400` `validation`, no challenge. No `returnUrl` → `/`. Google not configured (Development without secrets) → `503` problem |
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

## Sign-in handling (in-process, `ISignInHandler`)

The Google OIDC events (`OnTicketReceived`, `OnRemoteFailure`) call this service, so the sign-in
rules (research.md R3) can be tested without Google. Types live in
`src/Parkiny.Api/Modules/Core/Auth/SignInHandler.cs` (T034).

```csharp
/// <summary>The identity Google returned (claims sub, email, email_verified, name).</summary>
/// <param name="EmailVerified">Google's <c>email_verified</c> claim; false when missing or not "true".
///   The bootstrap admin rules apply only when it is true.</param>
public sealed record GoogleIdentity(string Subject, string Email, bool EmailVerified, string Name);

public enum SignInOutcome
{
    /// <summary>A Parkiny account exists (or was just created for a bootstrap admin).</summary>
    SignedIn,

    /// <summary>No account yet: the user must choose roles (POST /api/core/onboarding).</summary>
    Onboarding,

    /// <summary>Google sign-in was cancelled or failed; nothing was created.</summary>
    Failed,
}

/// <summary>What to do after Google returns.</summary>
/// <param name="Principal">Session to issue in the cookie; null when Failed.
///   SignedIn: claim <c>parkiny:uid</c> only (roles and status come from the database, R4).
///   Onboarding: claims <c>parkiny:onboarding</c>, <c>parkiny:gsub</c>, <c>parkiny:email</c>, <c>parkiny:name</c>.</param>
/// <param name="UserId">The Parkiny user id when SignedIn, else null.</param>
/// <param name="RedirectPath">Where to send the browser when Failed (<c>/?error=signin</c>); null otherwise
///   (the OIDC handler goes back to the login's <c>returnUrl</c>).</param>
public sealed record SignInResult(SignInOutcome Outcome, ClaimsPrincipal? Principal, Guid? UserId, string? RedirectPath);

public interface ISignInHandler
{
    /// <summary>
    /// Google returned an identity. Known <c>User.GoogleSubject</c> → SignedIn (email refreshed;
    /// bootstrap admin without Administrator → role added, <c>RoleAdded</c> logged with System actor).
    /// Unknown subject with a <c>Parkiny:BootstrapAdmins</c> email (case-insensitive) → account created
    /// with Administrator, <c>RoleAdded</c> logged with System actor, SignedIn. Unknown otherwise → Onboarding,
    /// no row created. Both bootstrap admin rules need <c>EmailVerified</c> true; when it is false the user is
    /// handled like anyone else (known → SignedIn without promotion, unknown → Onboarding), nothing logged.
    /// </summary>
    Task<SignInResult> SignInAsync(GoogleIdentity identity, CancellationToken cancellationToken = default);

    /// <summary>Google sign-in was cancelled or failed → Failed, RedirectPath <c>/?error=signin</c>, nothing created.</summary>
    SignInResult Failed(string? reason);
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
- `400 validation`: any rule below broken, including an unknown role value such as `"Foo"` (never a
  JSON deserialization error); `errors` holds the messages under `"roles"`.

Request and validator (`src/Parkiny.Shared/Core/Onboarding.cs`, shared by the client form and the API, R9):

```csharp
/// <summary>Body of POST /api/core/onboarding. Roles are read as strings so an unknown value
/// becomes a validation error, not a deserialization error.</summary>
public sealed record OnboardingRequest(IReadOnlyList<string>? Roles);

public static class OnboardingValidator
{
    /// Empty = valid. Keys are camelCase field names ("roles"), ready for the problem's "errors".
    /// Rules (FR-003): roles present, 1–2 items, each a role name (case-insensitive; numbers are
    /// unknown), distinct, only Driver / ParkingOwner.
    public static IReadOnlyDictionary<string, string[]> Validate(OnboardingRequest request);

    /// The chosen roles of a request that passed Validate.
    public static IReadOnlyList<Role> Roles(OnboardingRequest request);
}
```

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

- List: `search` matches name or email (contains, any case; empty = everyone), sorted by name; `page`
  from 1, `pageSize` 25 by default, at most 100.
- `PUT …/roles` body: the full new role list, role names as strings (an unknown or repeated name is
  `400 validation` under `"roles"`).
- Statuses: `self_action_forbidden` → `403`; `last_admin` → `409`; `not_found` → `404`.
- Suspending a user who is already suspended, or reactivating an active one, returns `200` with the
  user unchanged and writes no `AccountAction`.

Every successful role change, suspension and reactivation writes an `AccountAction` row (FR-030).
An Administrator may add or remove their own `Driver` / `ParkingOwner` roles here (FR-028).

## Services for other modules (in-process, not HTTP)

| Interface | Used for |
|---|---|
| `ICoreUserService.GetAsync(userId)` | name, email, roles, status of a user |
| `IVehicleService.GetForDriverAsync(userId)` | a Driver's vehicles (e.g. M2 booking) |
| `ICurrentUser` | id and roles of the caller in the current request |
