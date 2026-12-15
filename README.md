# Parkiny

Parkiny is a smart parking management web platform, built as a university project by a team of 4.
Drivers find and book parking spaces; Parking Owners describe and run their parkings; Administrators
manage user accounts.

The system is a **shared core** plus four modules, each owning its own data
([constitution](.specify/memory/constitution.md)):

| Part | Scope |
|---|---|
| Shared core (feature `001-shared-core`) | Google sign-in, roles (Driver, Parking Owner, Administrator), suspension, profile, Driver vehicles, user administration, app layout and menu |
| M1 Parking Builder (feature `002-parking-builder`) | Parkings, levels, zones, spaces, geometry: see [Parking Builder](#parking-builder-m1) |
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
    Modules/ParkingBuilder/  M1: Parkings (parkings, levels, publish), Layouts (level layout),
                          Contracts (IParkingDirectory, IFutureBookings for M2), Data (schema builder)
    Modules/<Module>/     Placeholders for M2–M4
  Parkiny.Client/         Blazor WebAssembly client
    Auth/ Layout/         Session state, layout, side menu / drawer, confirmation dialog
    Pages/                Shared core pages (welcome, home, profile, vehicles, admin users, ...)
    Resources/            UI text (UiText.resx French, UiText.en.resx English)
    Modules/ParkingBuilder/  M1: Mes parkings, details form, map pin, builder (SVG canvas, tools, levels)
    Modules/<Module>/     Placeholders for M2–M4
    wwwroot/              index.html, css/app.css, js/ (builder canvas, map, language)
  Parkiny.Shared/         DTOs and validation rules shared by the client and the API (Core/, ParkingBuilder/)
tests/
  Parkiny.Tests/          Unit/ (rules, menu, UI text), Integration/ (API against SQL Server Express),
                          Components/ (bUnit, builder page)
specs/
  001-shared-core/        Spec Kit feature: spec, plan, research, data model, contracts, tasks, quickstart
  002-parking-builder/    Same for M1, plus validation.md
  design/                 Design system and mockups
prompts/, tools/          Prompt tracking (see PROMPT-TRACKING.md)
```

## Parking Builder (M1)

Parking Owners describe their parkings and draw them level by level
([spec](specs/002-parking-builder/spec.md), [quickstart](specs/002-parking-builder/quickstart.md)).

- **Mes parkings** (`/parkings`): the Owner's parkings with status (Brouillon / Publié) and counts.
  **Details** (`/parkings/new`, `/parkings/{id}/details`): name, address, a pin placed by hand on the
  map, opening hours per day or 24/7 (a period may cross midnight), "Dépublier" and "Supprimer".
- **Builder** (`/parkings/{id}/builder`): full screen, edits from 768 px. Level tabs (add, rename,
  move, delete); tools to place spaces, draw zones with auto-fill (N spaces at 90°, 60°, 45° or 0°),
  aisles (one-way or two-way) and entrances/exits; space type Standard / PMR / Électrique and "Hors
  service"; Undo / Redo; wheel and pinch zoom, drag to pan. Every change is saved automatically.
- **Publish**: needs a name, an address, the map pin, opening hours, an in-service space and an
  entrance/exit; a refusal lists every missing item. A published parking stays editable.
- **Read-only view**: on a phone (below 768 px), and on desktop through "Aperçu conducteur"
  (`/parkings/{id}/view`).
- **Unpublish and delete**: unpublish only without future bookings; only drafts can be deleted. A
  draft never published is deleted for good; one published before is archived (hidden, kept for M2/M3).
- **For M2**: `IParkingDirectory` gives published parkings and their spaces; M2 implements
  `IFutureBookings` so spaces with future bookings can't be removed. Until then, nothing is booked
  ([contracts/services.md](specs/002-parking-builder/contracts/services.md)).
- **API**: `/api/builder/*`, policy `ParkingOwner`; another Owner's or an archived parking is `404`
  ([contracts/api.md](specs/002-parking-builder/contracts/api.md)). Data in schema `builder`, own
  migrations (`ParkingBuilderDbContext`), applied by `dotnet run` in Development.
- **No prices**: rates belong to M3.
- **Level image and AI detection** (feature 003, [spec](specs/003-ai-space-detection/spec.md),
  [quickstart](specs/003-ai-space-detection/quickstart.md)): the builder's "ASSISTANT" card puts a
  PNG/JPG (≤ 10 MB) behind a level (an aerial view, or a photo of an indoor level's evacuation plan), to
  line up and trace over. "Détecter" proposes the spaces it sees as AI suggestions; the Owner accepts
  them all, one by one (after moving, resizing or rotating one), or ignores them. Nothing joins the plan
  without the Owner, and the image is never shown to drivers.
  - **Prerequisite**: detection runs the developer's own signed-in Claude Code CLI (`claude -p`, no tools,
    only the image; [contracts/detector.md](specs/003-ai-space-detection/contracts/detector.md)). It is
    off by default (`Detection:Provider` `None`: the builder says it is unavailable and drawing by hand
    works). To turn it on:
    `dotnet user-secrets set "Detection:Provider" "ClaudeCli" --project src/Parkiny.Api`
    (`Detection:ClaudePath` if `claude` isn't on PATH).
  - **Test images only**: this is a university project; the image goes to an outside AI service, as the
    builder's notice says.
  - **Future work** (FR-024): a paid vision API or a trained detector instead of `claude -p`; evaluating
    angled spaces, a full parking and indoor plans (the evaluation used one aerial image).
  - The real `claude -p` test is opt-in: `PARKINY_CLAUDE_TESTS=1`. The measured evaluation is future
    work: `tools/claude-eval.ps1` runs it ([validation.md](specs/003-ai-space-detection/validation.md)
    records the manual result on one image).

## Working on the project

- Specs (`spec.md`, `plan.md`, `tasks.md`) are the source of truth; work is tracked in Jira project
  `PARK`.
- Secrets (Google client id and secret) live in `dotnet user-secrets`, never in `appsettings*.json`
  or git.
- Each prompt given to Claude Code is recorded and committed, see [PROMPT-TRACKING.md](PROMPT-TRACKING.md)
  and [CLAUDE.md](CLAUDE.md).
