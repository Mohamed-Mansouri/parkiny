# Validation: Shared Core

Results of the [quickstart.md](quickstart.md) scenarios (tasks.md T072) and of the Polish checks
T068–T071. Date: 2026-12-09, branch `001-shared-core`.

**Status: partly validated.** Every server rule behind the 13 scenarios is covered by automated
tests, and they all pass. The scenarios themselves need a browser and a real Google sign-in, which
were not available in this run. They are listed below as **to do (Med)**, together with the timings
for SC-001, SC-002, SC-003 and SC-007.

## Scenarios 1–13

| # | Story | Automated coverage (passing) | Manual run in a browser |
|---|---|---|---|
| 1 | US1 sign-in | `SignInHandlerTests` (unknown Google account → onboarding, nothing created), `OnboardingTests` (Administrator refused, 1–2 roles), `GoogleSignInEventsTests`, `BffEndpointsTests` (`/bff/login` challenge) | To do (Med): real Google account, `/welcome` shows only Driver / Parking Owner. **Time: to measure (< 1 min, SC-001)** |
| 2 | US1 | `OnboardingTests` (both roles → `201` + session), `NavigationTests` (Driver + Parking Owner groups) | To do (Med) |
| 3 | US1 | `SignInHandlerTests` (known account → signed in, no role question), `BffAuthenticationStateProviderTests`, `RouteGuardTests` | To do (Med). **Time: to measure (< 15 s, SC-002)** |
| 4 | US1 | `RouteGuardTests` (login URL with `returnUrl`), `BffEndpointsTests` (local `returnUrl` kept, non-local refused), `CookieTests` (page → redirect to login) | To do (Med): back on `/vehicles` after Google |
| 5 | US2 layout | Static CSS review (below, T071) | To do (Med): 360 px, drawer, no horizontal scroll |
| 6 | US2 | `AuthorizationMatrixTests` (Driver on `GET /api/core/admin/users` → `403`), `RouteGuardTests`, `NavigationTests` | To do (Med): "Access denied" page |
| 7 | US3 profile | `ProfileEndpointsTests`, `ProfileValidationTests` (name 2–100, phone E.164) | To do (Med): reload keeps values, name in layout |
| 8 | US3 | `ProfileEndpointsTests` (add the other role), `NavigationTests` | To do (Med) |
| 9 | US4 vehicles | `VehicleEndpointsTests` (`AB123CD` duplicate, `123TU4567` Latin/Arabic duplicate, `تونس` alone → `400`), `PlateNormalizerTests` | To do (Med). **Time: to measure (< 30 s, SC-003)** |
| 10 | US5 admin | `SignInHandlerTests` (bootstrap admin email, verified → Administrator), `NavigationTests` (Administration › Users) | To do (Med): needs the bootstrap admin Google account |
| 11 | US5 | `AdminEndpointsTests` (suspend), `AuthorizationMatrixTests` and `PipelineTests` (suspended → `403 account_suspended` on the next call), `BffAuthenticationStateProviderTests` | To do (Med): two browsers. **Time: to measure (< 30 s, SC-007)** |
| 12 | US5 | `AdminEndpointsTests` (reactivate keeps roles; role change), `PipelineTests` (roles read from the database on each request, FR-010) | To do (Med): menu rebuilt on the next page change |
| 13 | US5 | `AdminEndpointsTests` and `AdminRulesTests` (`self_action_forbidden`, `last_admin`) | To do (Med): explanation shown in the page |

### Timings to record (Med)

| Scenario | Target | Measured |
|---|---|---|
| 1 – new user, landing page → home (SC-001) | < 1 min | – |
| 3 – returning user, "Sign in" → home (SC-002) | < 15 s | – |
| 9 – add a vehicle (SC-003) | < 30 s | – |
| 11 – find a user and suspend them (SC-007) | < 30 s | – |

## API server time (plan.md target < 500 ms)

Measured in-process (`WebApplicationFactory`, Release build, SQL Server Express on the dev machine,
after one warm-up call): 20 calls each to the endpoints used in scenarios 1, 3, 9 and 11. This is
server time without the network or Google. Take a browser measurement during the manual run too.

| Endpoint | Median | Max |
|---|---|---|
| `GET /bff/user` | 1.3 ms | 3.5 ms |
| `POST /api/core/onboarding` | 4.1 ms | 143.8 ms (first call of a new client) |
| `GET /api/core/me` | 2.2 ms | 3.7 ms |
| `POST /api/core/me/vehicles` | 2.4 ms | 29.6 ms |
| `GET /api/core/me/vehicles` | 2.2 ms | 3.7 ms |
| `GET /api/core/admin/users` | 6.2 ms | 9.8 ms |
| `POST /api/core/admin/users/{id}/suspend` | 4.2 ms | 63.6 ms |

All of them are under 500 ms.

## Automated checks (quickstart "Automated checks that must pass")

- **T068 authorization matrix**: `AuthorizationMatrixTests` calls each of the 15 endpoints of
  [api.md](contracts/api.md) as anonymous, onboarding, Driver, Parking Owner, Administrator and a
  suspended user holding all three roles. Expected result for each caller:
  - allowed: the success status;
  - anonymous: `401`;
  - suspended: `403 account_suspended`;
  - anyone else: `403 forbidden`.

  It also checks that the `/api` endpoints and the logout return `403` without `X-CSRF`. All pass
  (SC-004, SC-005).
- **Unit tests**: plate normalisation, phone and name validation, last-admin rule, and menu per role
  set. All pass.

## T070 security pass

Checked `AuthSetup.cs`, `BffEndpoints.cs`, `Program.cs` and `src/Parkiny.Client/`. The checks are now
regression tests in `SecurityPassTests`:

| Check | Result |
|---|---|
| `SaveTokens = false`, code flow + PKCE, scopes `openid email profile` | OK |
| Cookie `__Host-parkiny`: HttpOnly, Secure always, SameSite Lax, path `/`, no domain | OK (also `CookieTests` on the real response) |
| No token or session data in browser storage | OK: the only storage is `localStorage["parkiny.culture"]` (`fr`/`en`, not a secret) |
| `returnUrl` local only (`//x`, `/\x`, absolute URLs, control characters refused) | OK |
| Secrets only in user-secrets | OK: no Google id or secret in any `appsettings*.json`. The API has a `UserSecretsId` and refuses to start without the settings outside Development and Testing. **Fixed**: `.gitignore` now also ignores `.env`, `.env.*` and `secrets.json` |

No other findings.

## T071 responsive check

No browser was available, so this is a review of the CSS only, at 360 px and 1536 × 730:

- **Layout**: the switch between side menu and drawer at 1024 px is done in CSS only (no
  `matchMedia`, no conditional rendering). Resizing across 1024 px therefore keeps the page and any
  unsaved form input.
- **Drawer**: 272 px wide, capped at 85vw, so 306 px at 360 px. The desktop side menu is sticky at
  100vh with `overflow-y: auto`, so the whole menu stays reachable at 730 px high.
- **Admin users table**: **fixed**. Its wrapper clipped the content (`overflow: hidden`). From 768
  px to about 1300 px, the six columns and the action buttons (which don't wrap) are wider than the
  content area, so the action buttons were cut off. It now scrolls inside its box, like `.table-wrap`
  in app.css (`Users.razor.css`). Below 768 px the table becomes one card per user, with no
  horizontal scroll.
- **Other pages**: the vehicles list, profile, welcome and home use wrapping grids or flex with
  `min-width: 0`, and long emails and plates wrap.

**To do (Med)**:
- Check every page in a browser at 360, 768, 1024, 1440 and 1536 × 730.
- Resize across 1024 px while a form has unsaved input.
