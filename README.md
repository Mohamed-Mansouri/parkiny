# Parkiny

Parkiny is a smart parking management web platform, built as a university project by a team of 4.
Drivers find and book parking spaces; Parking Owners describe and run their parkings; Administrators
manage user accounts.

The system is a **shared core** plus four modules, each owning its own data
([constitution](.specify/memory/constitution.md)):

| Part | Scope |
|---|---|
| Shared core (feature `001-shared-core`) | Google sign-in, roles (Driver, Parking Owner, Administrator), suspension, profile, Driver vehicles, user administration, app layout and menu |
| M1 Parking Builder | Parkings, levels, zones, spaces, geometry |
| M2 Reservations | Search, map, booking, QR check-in |
| M3 Payment & Pricing | Prices and payments |
| M4 Reviews & Complaints | Reviews and complaints |

Stack: .NET 10, ASP.NET Core minimal APIs (BFF: Google sign-in stays on the server, the browser only
holds an HttpOnly cookie), Blazor WebAssembly with MudBlazor, EF Core on SQL Server Express, xUnit.

## Getting started

See [specs/001-shared-core/quickstart.md](specs/001-shared-core/quickstart.md): prerequisites,
Google client and user-secrets setup, database, how to run the app and the tests, and the validation
scenarios.

```powershell
dotnet run --project src/Parkiny.Api   # API + Blazor client on the same origin
dotnet test                            # unit + integration tests
```

## Project layout

```text
src/
  Parkiny.Api/            ASP.NET Core host: serves the API and the Blazor client
    Bff/                  /bff/login, /bff/logout, /bff/user, CSRF header check
    Http/                 Problem details, request body errors
    Modules/Core/         Shared core: Auth (Google, cookie, policies, suspension), Data (EF Core,
                          migrations), Users (onboarding, profile, administration), Vehicles
    Modules/<Module>/     Placeholders for M1–M4
  Parkiny.Client/         Blazor WebAssembly client
    Auth/ Layout/         Session state, layout, side menu / drawer, confirmation dialog
    Pages/                Shared core pages (welcome, home, profile, vehicles, admin users, ...)
    Resources/            UI text (UiText.resx French, UiText.en.resx English)
    Modules/<Module>/     Placeholders for M1–M4
    wwwroot/              index.html, css/app.css
  Parkiny.Shared/Core/    DTOs and validation rules shared by the client and the API
tests/
  Parkiny.Tests/          Unit/ (rules, menu, UI text) and Integration/ (API against SQL Server Express)
specs/
  001-shared-core/        Spec Kit feature: spec, plan, research, data model, contracts, tasks, quickstart
  design/                 Design system and mockups
prompts/, tools/          Prompt tracking (see PROMPT-TRACKING.md)
```

## Working on the project

- Specs (`spec.md`, `plan.md`, `tasks.md`) are the source of truth; work is tracked in Jira project
  `PARK`.
- Secrets (Google client id and secret) live in `dotnet user-secrets`, never in `appsettings*.json`
  or git.
- Each prompt given to Claude Code is recorded and committed, see [PROMPT-TRACKING.md](PROMPT-TRACKING.md)
  and [CLAUDE.md](CLAUDE.md).
