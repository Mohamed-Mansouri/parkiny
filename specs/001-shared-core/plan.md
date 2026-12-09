# Implementation Plan: Shared Core – Accounts, Roles and App Layout

**Branch**: `001-shared-core` | **Date**: 2026-12-07 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/001-shared-core/spec.md`

**Note**: This template is filled in by the `/speckit-plan` command; its definition describes the execution workflow.

## Summary

Build the base every Parkiny module plugs into: Google sign-in kept on the server (BFF cookie, no
tokens in the browser), first-sign-in role choice (Driver, Parking Owner or both), roles and
suspension stored in Parkiny's database and checked on every request, profile and Driver vehicles,
Administrator user management with an action log, and a responsive layout (side menu ≥ 1024 px,
drawer below) whose menu depends on the user's roles. Technical approach in [research.md](research.md).

## Technical Context

**Language/Version**: C# 14 / .NET 10

**Primary Dependencies**: ASP.NET Core 10 (minimal APIs, cookie + OpenID Connect authentication),
Blazor WebAssembly 10, `Microsoft.AspNetCore.Components.WebAssembly.Server` (hosting the client),
EF Core 10 with SQL Server provider, MudBlazor (UI components and theme, R10) and
`Microsoft.Extensions.Localization` (FR / EN UI text, R12)

**Storage**: SQL Server, schema `core` (`CoreDbContext`, own migrations)

**Testing**: xUnit, `Microsoft.AspNetCore.Mvc.Testing` (WebApplicationFactory), `Testcontainers.MsSql`
(or the SQL Server database in the test project's `appsettings.json`), bUnit not required for this feature

**Target Platform**: Web – API on Windows/Linux server; client in current desktop and mobile browsers

**Project Type**: Web application (ASP.NET Core API hosting a Blazor WebAssembly client)

**Performance Goals**: Pages and actions respond fast enough for SC-001–SC-003 and SC-007
(target < 500 ms server time per request at ~50 simultaneous sessions)

**Constraints**: No token readable by browser code; role/status change applies on next request;
usable at 360 px; UI in French (default) and English, all text from resource files; looks right at a
1536 × 730 viewport (specs/design/design.md)

**Scale/Scope**: ~1,000 users; 9 pages; 15 endpoints

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Check | Status |
|---|---|---|
| I. Modular Ownership | Feature is the shared core. Tables in schema `core`, mapped only by `CoreDbContext`; other modules use `ICoreUserService` / `IVehicleService` (R7). Folder per module in Api and Client. | ✅ Pass |
| II. Secure Authentication | Google only; OIDC + BFF cookie, `SaveTokens=false`, `HttpOnly`/`Secure`; roles in Parkiny DB; every endpoint authorized server-side; CSRF header (R1–R5). | ✅ Pass |
| III. Desktop-First, Responsive | Side menu ≥ 1024 px, drawer below, 360 px validated (R10, quickstart #5). Builder rule not relevant here. Pages follow `specs/design/design.md` and its mockups; FR (default) / EN UI from `UiText` resource files, toggle saved in the browser (R12). | ✅ Pass |
| IV. Human-Validated AI | The shared core is not one of M1–M4 and has no AI feature; no AI output to validate. | ✅ N/A |
| V. Tests | Unit tests for validation, plate normalisation, last-admin rule, menu building; integration test per endpoint incl. each role, suspended and onboarding sessions (R11). | ✅ Pass |
| Stack | .NET 10, Blazor WASM (with MudBlazor, constitution 1.1.0), EF Core, SQL Server. MudBlazor justified in R10 (design system of specs/design/design.md, needed by M1–M4); no Duende BFF (R1). Testcontainers is test-only tooling. | ✅ Pass |

**Post-design re-check (after Phase 1)**: data model, contracts and quickstart keep all checks above;
no violations, Complexity Tracking left empty.

## Project Structure

### Documentation (this feature)

```text
specs/001-shared-core/
├── plan.md              # This file
├── research.md          # Phase 0: decisions R1–R11
├── data-model.md        # Phase 1: User, UserRole, Vehicle, AccountAction
├── quickstart.md        # Phase 1: run + validation scenarios
├── contracts/
│   ├── api.md           # HTTP endpoints, DTOs, error codes
│   └── navigation.md    # pages, routes, menu rules
└── tasks.md             # Phase 2 (/speckit-tasks – not created here)
```

### Source Code (repository root)

```text
Parkiny.sln
src/
├── Parkiny.Api/                     # ASP.NET Core .NET 10, hosts the client
│   ├── Program.cs
│   ├── Bff/                         # /bff/login, /bff/logout, /bff/user, CSRF check
│   ├── Modules/
│   │   ├── Core/                    # this feature
│   │   │   ├── Data/                # CoreDbContext, entity configs, Migrations/
│   │   │   ├── Auth/                # OIDC events, claims transformation, suspension middleware, policies
│   │   │   ├── Users/               # onboarding, profile, roles, admin endpoints + services
│   │   │   └── Vehicles/            # vehicle endpoints + IVehicleService
│   │   ├── ParkingBuilder/          # M1 (later)
│   │   ├── Reservations/            # M2 (later)
│   │   ├── Payments/                # M3 (later)
│   │   └── Reviews/                 # M4 (later)
│   └── appsettings.json
├── Parkiny.Client/                  # Blazor WebAssembly
│   ├── Layout/                      # MainLayout, NavMenu (side menu / drawer)
│   ├── Auth/                        # BffAuthenticationStateProvider, CSRF DelegatingHandler
│   ├── Modules/
│   │   ├── Core/                    # Landing, Welcome, Home, Profile, Vehicles, Admin/Users, Suspended, Denied
│   │   ├── ParkingBuilder/          # M1 (later)
│   │   ├── Reservations/            # M2 (later)
│   │   ├── Payments/                # M3 (later)
│   │   └── Reviews/                 # M4 (later)
│   └── wwwroot/
└── Parkiny.Shared/                  # DTOs + validation rules shared by Api and Client
    └── Core/
tests/
└── Parkiny.Tests/                   # xUnit
    ├── Unit/Core/
    └── Integration/Core/            # WebApplicationFactory + SQL Server (Testcontainers)
```

**Structure Decision**: The four projects requested (Api, Client, Shared, Tests) in `src/` and
`tests/`, with one folder per module (`Core` + M1–M4) inside both `Parkiny.Api/Modules` and
`Parkiny.Client/Modules`. Only `Core` is filled by this feature; the M1–M4 folders are created
empty so each team member has their place. Later modules add their own `DbContext` and schema.

## Complexity Tracking

> **Fill ONLY if Constitution Check has violations that must be justified**

No violations.
