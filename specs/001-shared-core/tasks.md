---

description: "Task list for the Parkiny shared core (accounts, roles, layout)"
---

# Tasks: Shared Core – Accounts, Roles and App Layout

**Input**: Design documents from `/specs/001-shared-core/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/api.md](contracts/api.md),
[contracts/navigation.md](contracts/navigation.md), [quickstart.md](quickstart.md)

**Tests**: Included. Constitution principle V requires unit tests for business logic and an
integration test for every endpoint, including its authorization rules.

**Organization**: Tasks are grouped by user story so each story can be built and tested on its own.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies on unfinished tasks)
- **[Story]**: User story from spec.md (US1–US5)
- Paths follow plan.md: `src/Parkiny.Api`, `src/Parkiny.Client`, `src/Parkiny.Shared`, `tests/Parkiny.Tests`
- `R1`–`R11` refer to decisions in research.md

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Create the solution and projects described in plan.md

- [X] T001 [PARK-25] Create `Parkiny.sln` at repo root with projects `src/Parkiny.Api` (ASP.NET Core, net10.0), `src/Parkiny.Client` (Blazor WebAssembly standalone, net10.0), `src/Parkiny.Shared` (class library), `tests/Parkiny.Tests` (xUnit); references Api→Client, Api→Shared, Client→Shared, Tests→Api, Tests→Shared
- [X] T002 [PARK-26] Add packages to `src/Parkiny.Api/Parkiny.Api.csproj`: `Microsoft.AspNetCore.Authentication.OpenIdConnect`, `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.EntityFrameworkCore.Design`, `Microsoft.AspNetCore.Components.WebAssembly.Server`
- [X] T003 [PARK-27] [P] Add packages to `tests/Parkiny.Tests/Parkiny.Tests.csproj`: `Microsoft.AspNetCore.Mvc.Testing`, `Testcontainers.MsSql`
- [X] T004 [PARK-28] [P] Create module folders (with `.gitkeep`) `Core`, `ParkingBuilder`, `Reservations`, `Payments`, `Reviews` under `src/Parkiny.Api/Modules/` and `src/Parkiny.Client/Modules/`
- [X] T005 [PARK-29] [P] Add `Directory.Build.props` (net10.0, nullable enabled, implicit usings, warnings as errors for nullable) and `.editorconfig` at repo root
- [X] T006 [PARK-30] [P] Extend `.gitignore` at repo root with .NET entries (`bin/`, `obj/`, `*.user`, `.vs/`, `TestResults/`)
- [X] T007 [PARK-31] Make the API host the client in `src/Parkiny.Api/Program.cs`: `UseBlazorFrameworkFiles`, `UseStaticFiles`, `MapFallbackToFile("index.html")`, `AddProblemDetails`; check `dotnet run --project src/Parkiny.Api` serves the client

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Data, authentication pipeline and test infrastructure every story needs

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

### Shared contracts

- [X] T008 [PARK-32] [P] Create enums `Role`, `UserStatus`, `VehicleType` in `src/Parkiny.Shared/Core/Enums.cs` (values from data-model.md `UserRole.Role`, `User.Status`, `Vehicle.Type`), serialized as strings
- [X] T009 [PARK-33] [P] Create `SessionInfo` and `SessionState` in `src/Parkiny.Shared/Core/SessionInfo.cs` per contracts/api.md
- [X] T010 [PARK-34] [P] Create problem type constants (`validation`, `forbidden`, `not_found`, `account_suspended`, `already_onboarded`, `duplicate_plate`, `self_action_forbidden`, `last_admin`) in `src/Parkiny.Shared/Core/ProblemTypes.cs`

### Data (schema `core`, R7)

- [X] T011 [PARK-35] [P] Create `User` entity in `src/Parkiny.Api/Modules/Core/Data/User.cs` with data-model.md `User.Id`, `User.GoogleSubject`, `User.Email`, `User.DisplayName`, `User.Phone`, `User.Status`, `User.CreatedAt`, `User.UpdatedAt` and navigation to roles
- [X] T012 [PARK-36] [P] Create `UserRole` entity in `src/Parkiny.Api/Modules/Core/Data/UserRole.cs` with data-model.md `UserRole.UserId`, `UserRole.Role`, `UserRole.GrantedAt`
- [X] T013 [PARK-37] [P] Create `AccountAction` entity in `src/Parkiny.Api/Modules/Core/Data/AccountAction.cs` with data-model.md `AccountAction.Id`, `AccountAction.ActorUserId`, `AccountAction.TargetUserId`, `AccountAction.Action`, `AccountAction.Detail`, `AccountAction.At`
- [X] T014 [PARK-38] Create `CoreDbContext` in `src/Parkiny.Api/Modules/Core/Data/CoreDbContext.cs`: default schema `core`, column lengths and required flags from data-model.md (`User.GoogleSubject`, `User.Email`, `User.DisplayName`, `User.Phone`, `AccountAction.Detail`), enums stored as strings, unique index on `User.GoogleSubject`, indexes on `User.Email` and `User.DisplayName`, composite key (`UserRole.UserId`, `UserRole.Role`)
- [X] T015 [PARK-39] Add initial migration `InitialCore` in `src/Parkiny.Api/Modules/Core/Data/Migrations/` (depends on T014)

### Authentication and authorization pipeline (R1–R5)

- [X] T016 [PARK-40] Configure cookie + Google OpenID Connect in `src/Parkiny.Api/Modules/Core/Auth/AuthSetup.cs`: cookie `__Host-parkiny` (HttpOnly, Secure, SameSite=Lax, 8 h sliding), OIDC code flow + PKCE, `SaveTokens = false`, scopes `openid email profile`, settings from `Authentication:Google` (R1); API paths return 401/403 instead of redirecting
- [X] T017 [PARK-41] Create `CoreClaimsTransformation` in `src/Parkiny.Api/Modules/Core/Auth/CoreClaimsTransformation.cs`: read the Parkiny user id claim, load the user's `User.Status` and roles from `CoreDbContext` on every request, add role and status claims (R4)
- [X] T018 [PARK-42] Define policies `Driver`, `ParkingOwner`, `Administrator`, `Onboarding` (onboarding session only: Google identity, no Parkiny account) and a fallback policy (authenticated, onboarded, active) in `src/Parkiny.Api/Modules/Core/Auth/Policies.cs` (R5)
- [X] T019 [PARK-43] Create `SuspensionMiddleware` in `src/Parkiny.Api/Modules/Core/Auth/SuspensionMiddleware.cs`: suspended user → 403 problem `account_suspended`, except `GET /bff/user` and `POST /bff/logout` (R4, FR-011)
- [X] T020 [PARK-44] [P] Create `CsrfHeaderMiddleware` in `src/Parkiny.Api/Bff/CsrfHeaderMiddleware.cs`: `/api/*` and `POST /bff/logout` without `X-CSRF: 1` → 403 (R2)
- [X] T021 [PARK-45] [P] Create `ICurrentUser` and its implementation in `src/Parkiny.Api/Modules/Core/Auth/CurrentUser.cs` (user id, roles, onboarding state from claims)
- [X] T022 [PARK-46] [P] Create `ICoreUserService` with `GetAsync(userId)` in `src/Parkiny.Api/Modules/Core/Users/CoreUserService.cs` for other modules (contracts/api.md "Services for other modules")
- [X] T023 [PARK-47] Create `CoreModule.AddCore()` / `MapCoreEndpoints()` in `src/Parkiny.Api/Modules/Core/CoreModule.cs` and wire it in `src/Parkiny.Api/Program.cs`: `CoreDbContext` on `ConnectionStrings:Parkiny`, auth (T016–T018), middleware order (auth → CSRF → suspension → endpoints); add `public partial class Program` for tests

### Client plumbing

- [X] T024 [PARK-48] [P] Create `CsrfHeaderHandler` in `src/Parkiny.Client/Auth/CsrfHeaderHandler.cs` and register the `HttpClient` with it in `src/Parkiny.Client/Program.cs`
- [X] T025 [PARK-49] Create `BffAuthenticationStateProvider` in `src/Parkiny.Client/Auth/BffAuthenticationStateProvider.cs` and register it in `src/Parkiny.Client/Program.cs` (after T024): calls `GET /bff/user`, exposes `SessionInfo`, maps roles to claims; refetches `GET /bff/user` on every navigation (`NavigationManager.LocationChanged`) and whenever an API call returns 401/403 (signalled by T026); state `Suspended` → navigate to `/suspended`; roles changed → raise `NotifyAuthenticationStateChanged` so the menu is rebuilt; `RefreshAsync()` for explicit refresh (FR-010, FR-011)
- [X] T026 [PARK-50] Create `ApiErrorHandler` in `src/Parkiny.Client/Auth/ApiErrorHandler.cs` and register it in `src/Parkiny.Client/Program.cs` (after T025): on any 401/403 asks `BffAuthenticationStateProvider` to refetch the session; 401 → `/bff/login?returnUrl=…`, 403 `account_suspended` → `/suspended`, other problems → readable message

### Test infrastructure (R11)

- [X] T027 [PARK-51] Create `SqlServerFixture` in `tests/Parkiny.Tests/Integration/SqlServerFixture.cs`: `ConnectionStrings:ParkinyTests` from the test project's `appsettings.json`, or Testcontainers SQL Server when empty; applies migrations once
- [X] T028 [PARK-52] Create `ParkinyApiFactory` and `TestAuthHandler` in `tests/Parkiny.Tests/Integration/ParkinyApiFactory.cs` and `tests/Parkiny.Tests/Integration/TestAuthHandler.cs`: fake signed-in user or onboarding session from test headers, helpers to seed users with roles/status and to create clients that send `X-CSRF: 1`
- [X] T029 [PARK-53] Write pipeline tests in `tests/Parkiny.Tests/Integration/Core/PipelineTests.cs`: anonymous `/api/*` → 401, missing CSRF header → 403, suspended user → 403 `account_suspended`, role change in DB visible on next request

**Checkpoint**: Foundation ready – user stories can start in parallel

---

## Review fixes (after Foundational review)

**Purpose**: Fixes from the review of T001–T029 (P-0017). T073–T075 are done before Phase 3; T076 waits for T035 (US1).

- [X] T073 [PARK-97] Refuse to start without `Authentication:Google:ClientId`/`ClientSecret` outside the Development and Testing environments in `src/Parkiny.Api/Modules/Core/Auth/AuthSetup.cs` (clear startup error naming the settings); remove the unused `AuthSetup.IsGoogleConfigured`
- [X] T074 [PARK-98] Generic connection strings on the local SQL Server Express default instance (`.\SQLEXPRESS`): database `Parkiny` in `src/Parkiny.Api/appsettings.json`, `ParkinyTests` in `tests/Parkiny.Tests/appsettings.json`; `tests/Parkiny.Tests/Integration/SqlServerFixture.cs` just uses that connection string (no Testcontainers, no user-secrets); quickstart.md says to install SQL Server Express (default instance name SQLEXPRESS)
- [X] T075 [PARK-99] Unknown `/bff/*` routes return a 404 problem `not_found` in `src/Parkiny.Api/Program.cs` (like the `/api` fallback); `src/Parkiny.Client/Auth/BffAuthenticationStateProvider.cs` handles non-JSON or malformed `/bff/user` replies (keeps the last known session); integration test for `GET /bff/does-not-exist` → 404
- [X] T076 [PARK-100] Real-cookie tests in `tests/Parkiny.Tests/Integration/Core/CookieTests.cs` (without `TestAuthHandler`, after T035: signs in through the real BFF endpoints): anonymous `/api/*` → 401 with no redirect, challenged page → redirect to `/bff/login?returnUrl=…`, missing role → 403 with no redirect, cookie `__Host-parkiny` with `Secure`, `HttpOnly`, `SameSite=Lax`, `Path=/`, no `Domain`

**Checkpoint**: T073–T075 done – Phase 3 can start (T076 follows T035)

---

## Phase 3: User Story 1 – Sign in with Google and choose a role (Priority: P1) 🎯 MVP

**Goal**: Visitors sign in with Google; new users choose Driver, Parking Owner or both; returning users go straight to their home page; sign-out works.

**Independent Test**: quickstart.md scenarios 1–4 and 10; tests T030–T032 pass.

### Tests for User Story 1

- [X] T030 [PARK-54] [P] [US1] Integration tests in `tests/Parkiny.Tests/Integration/Core/BffEndpointsTests.cs` and `tests/Parkiny.Tests/Integration/Core/SignInHandlerTests.cs` (the sign-in cases call `ISignInHandler` from T034 directly with a fake Google identity, since the test auth handler bypasses Google): `GET /bff/user` for anonymous, onboarding, signed-in and suspended sessions; `/bff/login` challenges and rejects non-local `returnUrl`; `POST /bff/logout` → 204; Google sign-in cancelled or failed (`OnRemoteFailure`) → redirect to `/?error=signin` and no `User` row created; verified bootstrap admin email → new account created as Administrator, existing account without Administrator promoted, both logged as `RoleAdded` with System actor; unverified bootstrap admin email → not promoted (existing account signs in unchanged, unknown one goes to onboarding). Written before T034/T035 and skipped until then (`Skip = "Waits for T034 (PARK-58)"` / `"Waits for T035 (PARK-59)"`); `ISignInHandler` contract in contracts/api.md
- [X] T031 [PARK-55] [P] [US1] Integration tests in `tests/Parkiny.Tests/Integration/Core/OnboardingTests.cs`: Driver, ParkingOwner, both → 201 with roles saved and `AccountAction` rows; `Administrator` or empty list → 400; unreadable body (`{ "roles": [1] }`) → 400 `validation` with errors under `"roles"` (contracts/api.md common rules); onboarding session whose Google subject already has a `User` (double submit / second tab) → 409 `already_onboarded`; signed-in (already onboarded) session → 403 (policy `Onboarding`); anonymous → 401. Written before T036 and skipped until then (`Skip = "Waits for T036 (PARK-60)"`)
- [X] T032 [PARK-56] [P] [US1] Unit tests in `tests/Parkiny.Tests/Unit/Core/OnboardingRequestTests.cs` for the onboarding validator (contracts/api.md "Onboarding"), done after T033 so they test the real validator: Driver, ParkingOwner, both (any case) valid; missing or empty list, more than 2, duplicates, `Administrator`, unknown value such as `"Foo"` or a number → errors under `"roles"`

### Implementation for User Story 1

- [X] T033 [PARK-57] [P] [US1] Create `OnboardingRequest` and its validator in `src/Parkiny.Shared/Core/Onboarding.cs` per contracts/api.md "Onboarding": roles as strings, 1–2 distinct values of data-model.md `UserRole.Role`, narrowed to `Driver` and `ParkingOwner` (FR-003); an unknown value (e.g. `"Foo"`) is a validation error under `"roles"`, not a deserialization error. Done before T032.
- [X] T034 [PARK-58] [US1] Put the sign-in handling in its own service `ISignInHandler` / `SignInHandler` in `src/Parkiny.Api/Modules/Core/Auth/SignInHandler.cs`, taking a Google identity (sub, email, email_verified, name) or a failure and returning the session to issue, and call it from the Google OIDC events (`OnTicketReceived`, `OnRemoteFailure`) in `src/Parkiny.Api/Modules/Core/Auth/GoogleSignInEvents.cs` (R3): known `User.GoogleSubject` → add user id claim and refresh `User.Email`, and if the email is in `Parkiny:BootstrapAdmins`, verified (`email_verified` true) and the user lacks `Administrator`, add it and log `RoleAdded` with System actor (data-model.md `AccountAction.ActorUserId` = null); unknown with a verified email in `Parkiny:BootstrapAdmins` → create `User` with `Administrator` role, `User.DisplayName` from Google (data-model.md), log `RoleAdded` with System actor; unknown otherwise (including an unverified bootstrap email) → onboarding claims (sub, email, name); `OnRemoteFailure` → redirect to `/?error=signin`. Acceptance: remove the matching skips in T030 tests; they must pass.
- [X] T035 [PARK-59] [US1] Create BFF endpoints `GET /bff/login`, `POST /bff/logout`, `GET /bff/user` in `src/Parkiny.Api/Bff/BffEndpoints.cs` per contracts/api.md. Acceptance: remove the matching skips in T030 tests; they must pass.
- [X] T036 [PARK-60] [US1] Create `POST /api/core/onboarding` (policy `Onboarding`; 409 `already_onboarded` when a `User` with the session's `User.GoogleSubject` already exists) in `src/Parkiny.Api/Modules/Core/Users/OnboardingEndpoints.cs`: create `User` (data-model.md `User.GoogleSubject`, `User.Email`, `User.DisplayName`, `User.Status` = Active) with chosen roles, log `RoleAdded` actions with the user as actor, re-issue the cookie with the user id, return `SessionInfo`. Also, for every endpoint (first one with a body): a request body that can't be read (malformed JSON, wrong type, missing body) → 400 `validation` problem with `errors` keyed by the top-level property or `"body"` (contracts/api.md common rules), set up once in `src/Parkiny.Api/Program.cs` or a shared helper, not per endpoint. Acceptance: remove the matching skips in T031 tests; they must pass.
- [X] T037 [PARK-61] [P] [US1] Create landing page `src/Parkiny.Client/Modules/Core/Pages/Landing.razor` (`/`): "Sign in with Google" button, sign-in error message when `?error=signin`, signed-in users sent to `/home`
- [X] T038 [PARK-62] [P] [US1] Create role choice page `src/Parkiny.Client/Modules/Core/Pages/Welcome.razor` (`/welcome`): Driver / Parking Owner checkboxes, at least one required, no Administrator option, refreshes auth state then goes to `/home`
- [X] T039 [PARK-63] [P] [US1] Create home page `src/Parkiny.Client/Modules/Core/Pages/Home.razor` (`/home`) with shortcuts for the user's roles
- [X] T040 [PARK-64] [US1] Add all route guards in `src/Parkiny.Client/Routes.razor` and `src/Parkiny.Client/Auth/RedirectToLogin.razor` (contracts/navigation.md rules): protected route while anonymous → `/bff/login?returnUrl=…`; onboarding session → `/welcome`; suspended session → `/suspended`; route allowed to none of the user's roles → `/denied`; active signed-in user on `/welcome` or `/suspended` → `/home` (pages added by T045, T046)

**Checkpoint**: Sign-in, role choice and sign-out work end to end

---

## Phase 4: User Story 2 – Role-based app layout and navigation (Priority: P1)

**Goal**: Side menu on desktop, drawer on small screens; menu built from the user's roles; access-denied and suspended pages.

**Independent Test**: quickstart.md scenarios 5–6; test T041 passes; every role set shows the menu in contracts/navigation.md.

### Tests for User Story 2

- [X] T041 [PARK-65] [P] [US2] Unit tests in `tests/Parkiny.Tests/Unit/Core/NavigationTests.cs`: for each role set (Driver, ParkingOwner, both, Administrator, Administrator + Driver) the menu has the expected groups and entries, in order, each once

### Implementation for User Story 2

- [X] T042 [PARK-66] [P] [US2] Create `NavItem` list and `Navigation.BuildMenu(roles)` in `src/Parkiny.Shared/Core/Navigation.cs` per contracts/navigation.md (kept in Shared so it is unit-testable)
- [X] T043 [PARK-67] [US2] Create `src/Parkiny.Client/Layout/MainLayout.razor` and `MainLayout.razor.css`: permanent side menu at ≥ 1024 px; below, top bar with menu button and drawer; display name and "Sign out" (posts to `/bff/logout`)
- [X] T044 [PARK-68] [US2] Create `src/Parkiny.Client/Layout/NavMenu.razor` using `Navigation.BuildMenu`, closing the drawer when an entry is chosen
- [X] T045 [PARK-69] [US2] Create page `src/Parkiny.Client/Modules/Core/Pages/Denied.razor` (`/denied`); routing to it is done by T040
- [X] T046 [PARK-70] [US2] Create page `src/Parkiny.Client/Modules/Core/Pages/Suspended.razor` (`/suspended`) with sign-out; routing to it is done by T040 and T025
- [X] T047 [PARK-71] [P] [US2] Create Parking Owner placeholder `src/Parkiny.Client/Modules/Core/Pages/OwnerHome.razor` (`/owner`, ParkingOwner only)
- [X] T048 [PARK-72] [US2] Base responsive styles in `src/Parkiny.Client/wwwroot/css/app.css`: no horizontal scroll at 360 px, readable forms and tables on small screens

**Checkpoint**: US1 + US2 give a usable signed-in shell for every role

---

## Phase 5: User Story 3 – Manage my profile (Priority: P2)

**Goal**: Users edit name and phone, see email and roles, and can add the other non-admin role.

**Independent Test**: quickstart.md scenarios 7–8; tests T049–T050 pass.

### Tests for User Story 3

- [X] T049 [PARK-73] [P] [US3] Unit tests in `tests/Parkiny.Tests/Unit/Core/ProfileValidationTests.cs` for the rules of data-model.md `User.DisplayName` and `User.Phone`, including space removal in phone input
- [X] T050 [PARK-74] [P] [US3] Integration tests in `tests/Parkiny.Tests/Integration/Core/ProfileEndpointsTests.cs`: `GET`/`PUT /api/core/me` (valid, invalid → 400), `POST /api/core/me/roles` (add Driver/ParkingOwner → 200 + `AccountAction`; Administrator or already held → 400)

### Implementation for User Story 3

- [X] T051 [PARK-75] [P] [US3] Create `Profile`, `UpdateProfileRequest`, `AddRoleRequest` and validators in `src/Parkiny.Shared/Core/Profile.cs` (data-model.md `User.DisplayName`, `User.Phone`; `AddRoleRequest` narrowed to `Driver`/`ParkingOwner`)
- [X] T052 [PARK-76] [US3] Create profile service and endpoints `GET/PUT /api/core/me`, `POST /api/core/me/roles` in `src/Parkiny.Api/Modules/Core/Users/ProfileEndpoints.cs`: update `User.UpdatedAt`, log `RoleAdded` with the user as actor
- [X] T053 [PARK-77] [US3] Create `src/Parkiny.Client/Modules/Core/Pages/Profile.razor` (`/profile`): edit form with field errors, read-only email and roles, "Also become a Parking Owner/Driver" with confirmation, then refresh auth state so the menu updates

**Checkpoint**: Profile works for every role

---

## Phase 6: User Story 4 – Driver manages vehicles (Priority: P2)

**Goal**: Drivers add, edit and remove vehicles with normalised, per-driver-unique plates.

**Independent Test**: quickstart.md scenario 9; tests T054–T055 pass.

### Tests for User Story 4

- [X] T054 [PARK-78] [P] [US4] Unit tests in `tests/Parkiny.Tests/Unit/Core/PlateNormalizerTests.cs`: upper-casing, space/dash removal, length and character rules of data-model.md `Vehicle.Plate`
- [X] T055 [PARK-79] [P] [US4] Integration tests in `tests/Parkiny.Tests/Integration/Core/VehicleEndpointsTests.cs`: create/list/update/delete, duplicate plate → 409 `duplicate_plate`, same plate for two Drivers allowed, another user's vehicle → 404, user without Driver role → 403; vehicles kept when the Driver role is removed and listed again, unchanged, after it is given back

### Implementation for User Story 4

- [X] T056 [PARK-80] [P] [US4] Create `VehicleDto`, `SaveVehicleRequest`, `PlateNormalizer` and validator in `src/Parkiny.Shared/Core/Vehicles.cs` (data-model.md `Vehicle.Plate`, `Vehicle.Type`)
- [X] T057 [PARK-81] [P] [US4] Create `Vehicle` entity in `src/Parkiny.Api/Modules/Core/Data/Vehicle.cs` with data-model.md `Vehicle.Id`, `Vehicle.UserId`, `Vehicle.Plate`, `Vehicle.Type`, `Vehicle.CreatedAt`
- [X] T058 [PARK-82] [US4] Map `Vehicle` in `src/Parkiny.Api/Modules/Core/Data/CoreDbContext.cs` (length of `Vehicle.Plate`, enum as string, unique index (`Vehicle.UserId`, `Vehicle.Plate`)) and add migration `AddVehicles` in `src/Parkiny.Api/Modules/Core/Data/Migrations/`
- [X] T059 [PARK-83] [US4] Create `IVehicleService` + implementation and endpoints `GET/POST/PUT/DELETE /api/core/me/vehicles` in `src/Parkiny.Api/Modules/Core/Vehicles/VehicleService.cs` and `src/Parkiny.Api/Modules/Core/Vehicles/VehicleEndpoints.cs` (policy `Driver`; unique-index violation → `duplicate_plate`; `GetForDriverAsync` for other modules)
- [X] T060 [PARK-84] [US4] Create `src/Parkiny.Client/Modules/Core/Pages/Vehicles.razor` (`/vehicles`, Driver): list with empty state, add/edit form, remove with `ConfirmDialog` (specs/design/design.md "Confirmations"); add the menu entry (`Navigation.Items`, Driver › My vehicles) and the Driver home shortcut (`Shortcuts`), which are left out until the page exists (contracts/navigation.md)

**Checkpoint**: Drivers can manage vehicles; M2 can use `IVehicleService`

---

## Phase 7: User Story 5 – Administrator manages users (Priority: P3)

**Goal**: Administrators list and search users, change roles, suspend and reactivate, with self and last-admin protection and an action log.

**Independent Test**: quickstart.md scenarios 10–13; tests T061–T062 pass.

### Tests for User Story 5

- [X] T061 [PARK-85] [P] [US5] Unit tests in `tests/Parkiny.Tests/Unit/Core/AdminRulesTests.cs`: at least one role, no self-suspension, no self-removal of Administrator, an Administrator may add/remove their own Driver and ParkingOwner roles, last active Administrator protected
- [X] T062 [PARK-86] [P] [US5] Integration tests in `tests/Parkiny.Tests/Integration/Core/AdminEndpointsTests.cs`: list with search and paging; set roles; suspend/reactivate; `self_action_forbidden`; `last_admin` (including two admins demoting each other); non-admin → 403; `AccountAction` rows written; suspended user blocked on next request (SC-005) and `GET /bff/user` returns state `Suspended` (what the client reads on its next navigation, T025); after reactivation `GET /bff/user` returns `SignedIn`; new roles visible on next request and in `GET /bff/user`; an admin changing their own Driver/ParkingOwner roles → 200

### Implementation for User Story 5

- [X] T063 [PARK-87] [P] [US5] Create `UserSummary`, `Page<T>`, `SetRolesRequest` (≥ 1 value of data-model.md `UserRole.Role`) in `src/Parkiny.Shared/Core/Admin.cs`
- [X] T064 [PARK-88] [P] [US5] Create pure rule checks in `src/Parkiny.Api/Modules/Core/Users/AdminRules.cs` (R6)
- [X] T065 [PARK-89] [US5] Create `AdminUserService` in `src/Parkiny.Api/Modules/Core/Users/AdminUserService.cs`: search on `User.DisplayName`/`User.Email`, 25 per page; role and `User.Status` changes in a serializable transaction counting active Administrators (R6, data-model.md state transitions); writes `AccountAction.Action` and `AccountAction.Detail`
- [X] T066 [PARK-90] [US5] Create endpoints `GET /api/core/admin/users`, `PUT …/{id}/roles`, `POST …/{id}/suspend`, `POST …/{id}/reactivate` in `src/Parkiny.Api/Modules/Core/Users/AdminEndpoints.cs` (policy `Administrator`)
- [X] T067 [PARK-91] [US5] Create `src/Parkiny.Client/Modules/Core/Pages/Admin/Users.razor` (`/admin/users`): search, paging, role editor, suspend with `ConfirmDialog` (specs/design/design.md "Confirmations"), reactivate, error messages for refused actions; add the menu entry (`Navigation.Items`, Administration › Users) and the Administration home shortcut (`Shortcuts`), which are left out until the page exists (contracts/navigation.md)

**Checkpoint**: All five stories work independently

---

## Phase 8: Polish & Cross-Cutting Concerns

- [X] T068 [PARK-92] [P] Authorization matrix test in `tests/Parkiny.Tests/Integration/Core/AuthorizationMatrixTests.cs`: every endpoint of contracts/api.md × anonymous, onboarding, each role, suspended (SC-004)
- [X] T069 [PARK-93] [P] Write `README.md` at repo root: what Parkiny is, project layout, link to `specs/001-shared-core/quickstart.md`
- [X] T070 [PARK-94] Security pass on `src/Parkiny.Api/Modules/Core/Auth/AuthSetup.cs` and `src/Parkiny.Client/`: `SaveTokens = false`, cookie flags, no token or session data in browser storage, `returnUrl` local only, secrets only in user-secrets
- [ ] T071 [PARK-95] Check every page at 360, 768, 1024 and 1440 px, and resize the window across 1024 px while on a page (menu switches side menu ↔ drawer, current page and unsaved form input kept); fix `src/Parkiny.Client/wwwroot/css/app.css` (SC-006) — *CSS review done and admin table fix made (validation.md); browser check left for Med*
- [ ] T072 [PARK-96] Run quickstart.md scenarios 1–13 and record results in `specs/001-shared-core/validation.md`, including elapsed time for scenarios 1 (SC-001, < 1 min), 3 (SC-002, < 15 s), 9 (SC-003, < 30 s) and 11 (SC-007, < 30 s), and the server time of the API calls in those scenarios against the < 500 ms target of plan.md — *automated coverage and API server times recorded; browser runs and SC timings left for Med*

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: none
- **Foundational (Phase 2)**: after Setup – blocks all stories
- **Review fixes (T073–T076)**: after Foundational; T073–T075 before Phase 3, T076 after T035
  - T035 is blocked by T075 (`/bff/*` 404 fallback and client handling of `/bff/user` replies)
  - T076 is blocked by T035 (its cookie tests sign in through the real BFF endpoints), and relates to T030 (both test the BFF/cookie flow)
- **US1–US5 (Phases 3–7)**: after Foundational
- **Polish (Phase 8)**: after the stories you want to ship

### User Story Dependencies

- **US1 (P1)**: none besides Foundational
- **US2 (P1)**: none besides Foundational; the full UI flow needs US1's pages to sign in, and US1's route guards (T040) redirect to the pages US2 adds (T045, T046)
- **US3 (P2)**: none besides Foundational (tests seed users directly)
- **US4 (P2)**: none besides Foundational
- **US5 (P3)**: none besides Foundational
- Manual checks in quickstart.md need US1 (sign-in) and US2 (layout) first

### Within Each User Story

- Tests first, and they must fail before implementation
- Shared DTOs/validators and entities → services → endpoints → pages

### Parallel Opportunities

- Setup: T003–T006
- Foundational: T008–T013 together; T020–T022 together; T024 alongside them, then T025 → T026 (both register in client `Program.cs`)
- After Foundational, one team member per story: e.g. US1+US2, US3, US4, US5
- Inside each story, all tasks marked [P]

---

## Parallel Example: User Story 4

```text
Task: "T054 Unit tests for plate normalisation in tests/Parkiny.Tests/Unit/Core/PlateNormalizerTests.cs"
Task: "T055 Integration tests for vehicle endpoints in tests/Parkiny.Tests/Integration/Core/VehicleEndpointsTests.cs"
Task: "T056 Vehicle DTOs and PlateNormalizer in src/Parkiny.Shared/Core/Vehicles.cs"
Task: "T057 Vehicle entity in src/Parkiny.Api/Modules/Core/Data/Vehicle.cs"
```

---

## Implementation Strategy

### MVP First (US1 + US2)

1. Phase 1 Setup → Phase 2 Foundational
2. Phase 3 (US1) and Phase 4 (US2): sign in, choose roles, see the right menu
3. **Stop and validate**: quickstart.md scenarios 1–6
4. Demo

### Incremental Delivery

1. MVP (US1 + US2)
2. + US3 profile → validate scenarios 7–8
3. + US4 vehicles → validate scenario 9
4. + US5 administration → validate scenarios 10–13
5. Polish

### Team of 4

1. Everyone: Setup + Foundational (split T008–T029)
2. Then: A = US1, B = US2, C = US3 + US4, D = US5
3. Merge each story when its tests pass (merge commits, no squash – see PROMPT-TRACKING.md)

---

## Notes

- [P] = different files, no dependency on unfinished tasks
- Constraint details live in data-model.md; tasks cite `Entity.field` instead of copying them
- Commit after each task or logical group
- Stop at any checkpoint to validate a story on its own
