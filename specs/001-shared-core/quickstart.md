# Quickstart: Validate the Shared Core

How to run Parkiny locally and prove each user story works. Contracts: [api.md](contracts/api.md),
[navigation.md](contracts/navigation.md). Data: [data-model.md](data-model.md).

## Prerequisites

- .NET 10 SDK; `dotnet-ef` comes from the repo's tool manifest (`dotnet tool restore`).
- SQL Server: LocalDB (the default) or your own SQL Server set with user-secrets (below).
- Docker, for the integration tests when no test database is configured (Testcontainers).
- A Google Cloud OAuth client (type "Web application") with redirect URI
  `https://localhost:7180/signin-oidc` (use the HTTPS port of `Parkiny.Api`'s launch profile).
- Two or three Google accounts for testing roles.

## Setup

```powershell
cd src/Parkiny.Api
dotnet user-secrets set "Authentication:Google:ClientId" "<client id>"
dotnet user-secrets set "Authentication:Google:ClientSecret" "<client secret>"
dotnet user-secrets set "Parkiny:BootstrapAdmins:0" "<your admin Google email>"
cd ../..
dotnet ef database update --project src/Parkiny.Api --context CoreDbContext
```

Secrets (Google client id/secret) stay in user-secrets, never in `appsettings.json` or git.

### Database

`src/Parkiny.Api/appsettings.json` defaults to LocalDB (`(localdb)\MSSQLLocalDB`, database `Parkiny`).
To use your own SQL Server (e.g. SQL Server Express), override it with user-secrets; never commit a
machine name:

```powershell
dotnet user-secrets set "ConnectionStrings:Parkiny" "Server=<your server>;Database=Parkiny;Trusted_Connection=True;TrustServerCertificate=True" --project src/Parkiny.Api
```

The integration tests read `ConnectionStrings:ParkinyTests` from user-secrets (or the environment
variable `ConnectionStrings__ParkinyTests`). If it is not set, or the server does not answer, they
start a SQL Server in Docker (Testcontainers):

```powershell
dotnet user-secrets set "ConnectionStrings:ParkinyTests" "Server=<your server>;Database=ParkinyTests;Trusted_Connection=True;TrustServerCertificate=True" --project tests/Parkiny.Tests
```

## Run

```powershell
dotnet run --project src/Parkiny.Api      # serves API + Blazor client on the same origin
dotnet test                               # unit + integration tests (your test database, or Docker)
```

## Validation scenarios

| # | Story | Steps | Expected |
|---|---|---|---|
| 1 | US1 sign-in | Open the site, "Sign in with Google" with a new account | `/welcome` asks Driver / Parking Owner / both; Administrator not offered |
| 2 | US1 | Choose both, continue | `/home`; menu has Driver and Parking Owner groups |
| 3 | US1 | Sign out, sign in again | Straight to `/home`, no role question |
| 4 | US1 | While signed out, open `/vehicles` | Sent to Google sign-in, then back to `/vehicles` |
| 5 | US2 layout | Resize to 360 px | Menu becomes a drawer; no horizontal scroll; choosing an entry closes it |
| 6 | US2 | As Driver-only, type `/admin/users` | "Access denied"; `GET /api/core/admin/users` returns `403` |
| 7 | US3 profile | Change name and phone, reload | New values kept, name shown in layout; invalid phone rejected |
| 8 | US3 | As Driver-only, "Also become a Parking Owner" | Parking Owner group appears in menu |
| 9 | US4 vehicles | Add `ab-123 cd` (Car), then `AB123CD` | First saved as `AB123CD`; second refused as duplicate |
| 10 | US5 admin | Sign in with the bootstrap admin email | No role question; Administration › Users visible |
| 11 | US5 | Suspend the test user while they are signed in elsewhere; in their tab, click another menu entry | Their next click (page change or action) shows "account suspended" |
| 12 | US5 | Reactivate them; in their tab, change page. Then remove their Driver role and change page again | Access back with the same roles and vehicles; after the role change the menu is rebuilt on the next page change, without reloading |
| 13 | US5 | Try to suspend yourself / remove your own Administrator role | Refused with an explanation |

Time scenarios 1, 3, 9 and 11 and record the results in `validation.md` (task T072, SC-001,
SC-002, SC-003, SC-007).

## Automated checks that must pass

- Integration tests: every endpoint in [api.md](contracts/api.md) called with each role, a
  suspended user and an onboarding session (SC-004, SC-005).
- Unit tests: plate normalisation, phone/name validation, last-admin rule, menu building per role set.
