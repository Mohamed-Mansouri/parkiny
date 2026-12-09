# Parkiny Constitution

Parkiny is a smart parking management web platform built as a university project by a team of 4.

## Core Principles

### I. Modular Ownership

The system is a shared core plus four modules, each owning its own data:

- **M1 Parking Builder**: parkings, levels, zones, spaces, geometry.
- **M2 Reservations**: search, map, booking, QR check-in.
- **M3 Payment & Pricing**.
- **M4 Reviews & Complaints**.

Rules:

- Every table belongs to exactly one module or to the shared core.
- A module MUST NOT write to another module's tables. It MAY read or change another module's data
  only through that module's services or API.
- Cross-cutting concerns (users, roles, authentication, common UI) live in the shared core.

Rationale: clear ownership lets four people work in parallel without breaking each other's data.

### II. Secure Authentication (Google + BFF)

- Google is the only sign-in provider.
- Authentication follows the BFF (Backend-for-Frontend) pattern: the server keeps the session in a
  secure, HttpOnly, SameSite server-side cookie. No access or refresh token is ever stored in the
  browser (no localStorage, sessionStorage or JavaScript-readable cookie).
- Roles (Driver, Parking Owner, Administrator) are stored and managed in Parkiny's own database,
  not in Google.
- Every API endpoint MUST enforce authorization by role on the server; hiding UI elements is not
  access control.

Rationale: tokens in the browser are exposed to XSS; a same-origin cookie avoids that.

### III. Desktop-First, Responsive UI

- The desktop layout is the primary design target.
- Every page MUST remain usable down to a 360 px viewport width.
- The Parking Builder (M1) is supported on desktop and tablet only; on smaller screens it MUST show
  a clear message instead of a broken editor.
- There is no native mobile app.
- The UI follows `specs/design/design.md` and its mockups (colors, fonts, layout, components). A change
  of style is made there first.
- The UI is in French (default) and English, with a language toggle. All UI text comes from the
  resource files; no hard-coded strings in pages. The API returns codes, never UI text. Code, comments,
  specs and prompts stay in English.

### IV. Human-Validated AI with Fallback

- Each module (M1–M4) provides at least one AI feature.
- AI only suggests: no AI output is applied, saved or shown to other users until a human has
  reviewed and accepted it.
- Every AI feature MUST have a non-AI fallback, so the related task can still be completed when the
  AI service is unavailable, slow or disabled.

Rationale: AI output can be wrong; the person responsible must stay in control.

### V. Tested Business Logic and Endpoints

- Business logic MUST be covered by unit tests.
- Every API endpoint MUST have at least one integration test, including its authorization rules.
- A feature is not done until its tests pass.

## Technology Stack & Constraints

- **Client**: Blazor WebAssembly with MudBlazor (components and theme, per `specs/design/design.md`).
- **Server**: ASP.NET Core on .NET 10. The API hosts the Blazor client, so client and API share
  the same origin.
- **Data**: Entity Framework Core with SQL Server.
- New frameworks or infrastructure beyond this stack require a written justification in the
  feature's plan.

## Development Workflow

- Work is spec-driven with Spec Kit: specify → plan → tasks → implement. Each feature has its own
  branch and spec folder.
- Every plan MUST include a Constitution Check against the principles above; any exception is
  recorded with its reason.
- Prompts given to AI coding assistants are recorded and linked to their commits as described in
  `PROMPT-TRACKING.md`.

## Governance

- This constitution overrides other project practices. In case of conflict, it wins.
- Amendments are proposed as a change to this file, agreed by the team, and recorded with a new
  version number and date.
- Versioning follows semantic versioning: MAJOR for removing or redefining a principle, MINOR for
  adding a principle or section or materially expanding guidance, PATCH for clarifications.
- Every review checks compliance with these principles.

**Version**: 1.1.0 | **Ratified**: 2026-12-07 | **Last Amended**: 2026-12-09

Amendments:
- 1.1.0 (2026-12-09): principle III — the UI follows `specs/design/design.md` and its mockups; the UI is
  in French (default) and English with all text from resource files (replaces "All UI text is in
  English"). Stack: MudBlazor added to the client.
