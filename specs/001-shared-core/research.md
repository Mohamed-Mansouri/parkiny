# Research: Shared Core – Accounts, Roles and App Layout

**Feature**: [spec.md](spec.md) · **Plan**: [plan.md](plan.md) · **Date**: 2026-12-07

Each section: Decision · Rationale · Alternatives considered.

## R1. Google sign-in with the BFF pattern

- **Decision**: `Parkiny.Api` signs users in with ASP.NET Core's OpenID Connect handler against
  Google (authorization code flow + PKCE) and keeps the session in an ASP.NET Core authentication
  cookie (`__Host-parkiny`, `HttpOnly`, `Secure`, `SameSite=Lax`, 8 h sliding expiry).
  `SaveTokens = false`: Google tokens are used once to read the identity and then dropped. The
  Blazor client never sees a token; it calls `GET /bff/user` to learn who is signed in.
- **Rationale**: Meets constitution principle II and FR-008 (nothing readable by browser code).
  The client and API share an origin (API hosts the client), so the cookie is sent automatically.
  Parkiny only needs the user's identity, not access to Google APIs, so storing tokens is useless risk.
- **Alternatives considered**:
  - Blazor WASM `AddOidcAuthentication` (tokens in browser storage) – rejected by principle II.
  - Duende BFF library – does the same job but adds a commercial-licence dependency; the needed
    parts (login/logout/user endpoints + CSRF header) are small enough to write.
  - `SameSite=Strict` – breaks the session on the redirect back from Google; `Lax` plus the CSRF
    header (R2) gives the protection needed.

## R2. CSRF protection for API calls

- **Decision**: Every `/api/*` request and `POST /bff/logout` must carry the header
  `X-CSRF: 1`; requests without it are rejected with `403`. The client adds it through one
  `DelegatingHandler` on its `HttpClient`.
- **Rationale**: Cross-site pages cannot add custom headers to a request without a CORS
  preflight, and the API allows no cross-origin calls, so the header proves the call came from
  Parkiny's own client. Standard BFF practice.
- **Alternatives considered**: Antiforgery tokens – heavier, needs a token round-trip, no gain here.

## R3. First sign-in and account creation

- **Decision**: After Google returns, the server looks up the user by Google subject (`sub`).
  - Found → normal session. If the Google email is in `Parkiny:BootstrapAdmins`, Google marks it
    verified (`email_verified` true) and the account lacks `Administrator`, the role is added and
    logged as `RoleAdded` with System as actor (`AccountAction.ActorUserId` = null) (FR-031).
  - Not found → session marked "onboarding" (Google identity only, no Parkiny account yet). The
    only allowed calls are `GET /bff/user`, `POST /api/core/onboarding` and logout. The client
    shows the role choice page. The account row is created when the user submits their roles.
  - The Google email is in `Parkiny:BootstrapAdmins` (server configuration) and verified
    (`email_verified` true) → the account is created immediately with the Administrator role and no
    onboarding, logged as `RoleAdded` with System as actor (FR-031).
  - An unverified email gets neither rule: the user is handled like anyone else (found → normal
    session without promotion, not found → onboarding). The address alone is not proof of ownership.
  - Onboarding calls are protected by a dedicated `Onboarding` policy (R5). A second submit from an
    onboarding session whose Google account now has an account gets `409 already_onboarded`.
  - Google sign-in cancelled or failed → back to `/?error=signin`, nothing created.
- **Rationale**: Keeps FR-004 true (no account ever has zero roles) and gives the edge case
  "closes the browser on the role choice page → asked again" for free.
- **Alternatives considered**: Create the account at callback with no role – breaks FR-004 and
  needs a "half-created" state everywhere.

## R4. Roles and suspension take effect on the next request

- **Decision**: The cookie carries only the Parkiny user id. An `IClaimsTransformation` loads the
  user's status and roles from the database on each request and adds role claims. A small
  middleware returns `403` with problem type `account_suspended` for any suspended user, except on
  `GET /bff/user` and `POST /bff/logout`.
- **Rationale**: FR-010 and FR-011 (changes apply on the next action, no sign-out needed). One
  indexed query per request is cheap at Parkiny's scale (R8).
- **Alternatives considered**:
  - Roles in the cookie + cookie re-validation every N minutes – change not immediate (fails SC-005).
  - In-memory cache with invalidation – faster, but adds complexity the scale doesn't need; can be
    added later behind the same `IClaimsTransformation`.

## R5. Authorization

- **Decision**: Named policies `Driver`, `ParkingOwner`, `Administrator`, `Onboarding` (onboarding
  session only: Google identity, no Parkiny account yet); a fallback policy
  requires an authenticated, onboarded, active user for every endpoint unless marked anonymous.
  The client uses the same role names only to build the menu (`AuthorizeView`), never as security.
  The client re-reads `GET /bff/user` on every page change and after any `401`/`403`, so a role
  change or suspension shows in the UI on the user's next action (FR-010, FR-011).
- **Rationale**: FR-009 / principle II (server-side checks); SC-004 can be proven by integration tests
  that call each endpoint with each role.

## R6. Keeping at least one Administrator

- **Decision**: Role removal and suspension that touch an Administrator run in a serializable
  transaction that counts active Administrators before saving; if the result would be 0 the change
  is refused with problem type `last_admin`. Self-suspension and self-removal of Administrator are
  refused earlier with `self_action_forbidden`; an Administrator may change their own other roles.
- **Rationale**: FR-028/FR-029; serializable isolation prevents two Administrators demoting each
  other at the same moment.

## R7. Data ownership in SQL Server

- **Decision**: One database, one schema per area: `core` for this feature, later `m1`, `m2`, `m3`,
  `m4`. Each area has its own EF Core `DbContext` and migrations; `CoreDbContext` maps only `core`
  tables. Other modules read users and vehicles through `ICoreUserService` / `IVehicleService`
  interfaces, never through `CoreDbContext`.
- **Rationale**: Constitution principle I (each module owns its data) made visible in the database
  and enforced by code structure.
- **Alternatives considered**: One shared `DbContext` – easy to write cross-module queries by
  accident; separate databases – too heavy for a student project.

## R8. Scale and performance assumptions

- **Decision**: Plan for up to ~1,000 users and ~50 simultaneous sessions. Admin user list is
  paged (25 per page) with search on name and email.
- **Rationale**: University project; keeps the per-request role lookup (R4) cheap.

## R9. Validation rules

- **Decision**:
  - Display name: trimmed, 2–100 characters.
  - Phone: optional, international E.164 form `+` then 8–15 digits (spaces allowed on input, removed).
  - Licence plate: upper-cased, spaces and dashes removed, then 2–15 letters/digits; unique per Driver.
  - Vehicle type: `Car`, `Motorcycle`, `Van`.
  - Rules live in `Parkiny.Shared` (shared by client forms and API) and are re-checked on the server.
- **Rationale**: Same messages on both sides; server stays the authority.

## R10. Layout: side menu and drawer

- **Decision**: Plain Blazor components + CSS (no UI component library). A `MainLayout` with a
  side menu shown from 1024 px wide; below that the menu becomes a drawer opened by a menu button
  and closed when an entry is chosen. Menu entries come from one list (`NavItems`) tagged with the
  roles allowed to see them; entries are grouped by role and de-duplicated.
- **Rationale**: Constitution requires a justification for new frameworks; the layout needs are
  small. Satisfies FR-012–FR-016 and SC-006.
- **Alternatives considered**: MudBlazor – richer components, faster for later modules
  (M1 builder, M2 map); can be proposed in a later plan with its justification.

## R11. Testing

- **Decision**: `Parkiny.Tests` (xUnit) with folders `Unit/` and `Integration/`, each split by
  module. Integration tests use `WebApplicationFactory<Program>` with a test authentication handler
  (pretend user id + onboarding state) and a real SQL Server through Testcontainers
  (`Testcontainers.MsSql`); if Docker isn't available, the connection string can be overridden with
  the database in the test project's `appsettings.json` (`ConnectionStrings:ParkinyTests`).
- **Rationale**: Principle V needs integration tests per endpoint, including authorization;
  a real SQL Server avoids differences from in-memory providers (unique indexes, transactions).
- **Alternatives considered**: EF Core InMemory / SQLite – don't enforce the same constraints and
  isolation (R6).

## Open point carried from clarification

- Parking Owner approval before publishing (clarify question 2, unanswered) only affects publishing
  parkings, which belongs to M1. This plan does not add an approval state; it will be decided in the
  M1 spec.
