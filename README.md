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
dotnet test                            # unit + integration tests (without the Slow category)
```

### Slow tests

Three tests depend on the machine's load and are left out of the default run: the 10 MB level image
upload (`LevelImageSizeLimitTests`), the 300-element layout save time (`LayoutPerformanceTests`) and
the search time among 50 parkings (`SearchPerformanceTests`).
They carry `[Trait("Category", "Slow")]`. Run them alone, on a quiet machine:

```powershell
dotnet test --filter Category=Slow
```

Any `--filter` replaces the default one (`Category!=Slow`, set in `tests/Parkiny.Tests/Parkiny.Tests.csproj`).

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
    Modules/Bookings/     M2: Search, Flow (booking, Mes réservations, QR), Owner (check-in, day view,
                          Owner cancel), Contracts (FutureBookings for M1), Data (schema bookings)
    Modules/Payments/     M3: Pricing (rates, prices), Checkout (payments, refunds, sweep), Gateways (simulator,
                          ClicToPay), Receipts, Earnings, Admin (failed refunds), Data (schema payments)
    Modules/<Module>/     Placeholder for M4
  Parkiny.Client/         Blazor WebAssembly client
    Auth/ Layout/         Session state, layout, side menu / drawer, confirmation dialog
    Pages/                Shared core pages (welcome, home, profile, vehicles, admin users, ...)
    Resources/            UI text (UiText.resx French, UiText.en.resx English)
    Modules/ParkingBuilder/  M1: Mes parkings, details form, map pin, builder (SVG canvas, tools, levels)
    Modules/Bookings/     M2: search and map, booking page, Mes réservations, Scanner, Owner day view
    Modules/Payments/     M3: Tarifs, payment page and simulator, receipt, Mes paiements, Revenus, failed refunds
    Modules/<Module>/     Placeholder for M4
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

## Réservations (M2)

Drivers find and book a space; Owners check them in and follow their day
([spec](specs/004-reservations/spec.md), [quickstart](specs/004-reservations/quickstart.md)).

- **« Trouver une place »** (`/search`, Driver): a slot (up to 24 h, within 30 days, a booking may cross
  midnight), a place on the map or « Ma position », a radius of 2, 5 or 10 km; the nearest 20 published
  parkings open for the whole slot, « Complet » last.
- **Booking** (`/search/parkings/{id}`): the parking's read-only plan with free spaces; pick one or
  « Choisir pour moi »; a PMR space needs the permit box. Two Drivers can't get the same space (space
  locks), a vehicle can't be in two places at once, at most 3 active bookings per Driver.
- **« Mes réservations »** (`/bookings`): upcoming, current and past; the detail shows the QR code and the
  short code; an upcoming booking can be cancelled.
- **« Scanner »** (`/owner/scanner`, Owner): camera (`qr-scanner`, decoded in the browser) or typed code;
  check-in opens 15 minutes before the start and closes at the end; 10 lookups a minute.
- **« Réservations »** (`/owner/bookings`, Owner): the day's bookings of the Owner's parkings, by parking,
  with check-in and cancel (a reason the Driver sees).
- **For M1**: M2's `FutureBookings` replaces `NoFutureBookings`: a space with an upcoming or current
  booking can't be removed or turned « Hors service », a parking with one can't be unpublished.
- **API**: `/api/bookings/*` (policy `Driver`) and `/api/bookings/owner/*` (policy `ParkingOwner`)
  ([contracts/api.md](specs/004-reservations/contracts/api.md)). Data in schema `bookings`, own
  migrations (`BookingsDbContext`). Times are Tunisia local time. No prices: M3.

### Assistant de recherche (007)

On « Trouver une place », a box above the form reads one sentence in French or English (typed, or dictated
in Chrome / Edge) and fills the form; the Driver checks it and presses « Rechercher »
([spec](specs/007-reservation-ai/spec.md), [quickstart](specs/007-reservation-ai/quickstart.md)).

- **Setup**: off by default. To turn it on, sign in to the Claude Code CLI on the machine running the API
  (as for 003) and set `"Assistant": { "Provider": "ClaudeCli" }` in `appsettings.Development.json`
  (`ClaudePath`, `TimeoutSeconds` 18, `MaxConcurrent` 2). Off, the box is read-only and the form works as in 004.
- **What is sent**: only the sentence, with emails, phone numbers and plates replaced by « … », and today's
  date. The prompt goes to `claude -p` on stdin (never on the command line), with no tools, no MCP servers, no
  saved session, in an empty temp folder. One analysis at a time per Driver, 10 a minute.
- **What comes back**: only suggested fields. Days, times and 004's limits are worked out on the server; the
  place is matched against published parkings' names and addresses only (no geocoding). Fields it couldn't
  read stay empty with a hint. The assistant can't book anything.
- **Voice**: the browser's Web Speech API (fr-FR / en-US from the language toggle); the browser's speech
  service (Google or Microsoft) transcribes it, Parkiny's server gets only the text.
- **« Recommandé »**: one result, from the data only (nearest, or most free spaces without a place; with
  « Place PMR », one with a free PMR space). « Place PMR » and « Véhicule » are carried to the parking page.
- **Evaluation**: `pwsh -File tools/assistant-eval.ps1` runs the 16 sentences of
  `specs/007-reservation-ai/eval/sentences.json` with the app's prompt and flags; its outputs become the
  fixtures in `tests/Parkiny.Tests/Unit/Bookings/Fixtures/assistant/` (SC-001 test). The current fixtures
  are the real run of 2026-12-16 (`eval/runs/20261216-110545/`): 16/16 sentences read correctly.
- **Known limit**: a person's name typed in the sentence can't be told from a place name and is sent as typed.

## Paiement & Tarification (M3, 005)

Owners set hourly rates, Drivers pay to confirm a booking, and money moves back when a booking is cancelled
([spec](specs/005-payment-pricing/spec.md), [quickstart](specs/005-payment-pricing/quickstart.md),
[validation](specs/005-payment-pricing/validation.md)). Amounts are whole millimes (1 TND = 1,000), shown as TND with 3 decimals.

- **« Tarifs »** (`/mes-parkings/{id}/tarifs`, Owner): one hourly rate per space type present in the parking (100 to
  100,000 millimes). Without a rate for a type, its spaces can't be booked (« Tarifs non définis »).
- **Price and payment**: the price is the rate × the slot in 15-minute steps, fixed when the booking is made. A new booking
  is held `AwaitingPayment` for 15 minutes (`Payments:HoldMinutes`); « Payer » opens the gateway, and a paid booking becomes
  `Upcoming`. A booking not paid in time becomes `Expired` and frees its space; a payment that arrives late, or for a booking
  cancelled meanwhile, is refunded in full. A background sweep (`Payments:WorkerEnabled`) expires holds, settles payments the
  gateway answered late and retries refunds.
- **Receipt and « Mes paiements »** (Driver): the receipt prints on one page (no menu or buttons); the list shows each attempt
  (« En cours », « Réussi », « Refusé ») and its refund (« Remboursement en cours », « Remboursé »).
- **Refunds**: a Driver who cancels more than 2 hours before the start is refunded in full, at 2 hours or less not at all; an Owner's
  cancellation is always refunded in full; a no-show is never refunded. The cancel dialog says which applies. A refund the gateway
  keeps refusing stays « Remboursement en cours », is retried, and after 24 hours is listed for the Administrator in
  « Remboursements en échec » (`/admin/remboursements`).
- **« Revenus »** (`/revenus`, Owner): paid, refunded and net per day of a month or per month of a year, per parking, in
  Tunisia days; a refund counts on the day it is made.
- **API**: `/api/payments/*` (Driver), `/api/payments/owner/*` (policy `ParkingOwner`) and `/api/payments/admin/*` (`Administrator`)
  ([contracts/api.md](specs/005-payment-pricing/contracts/api.md)); the M2 changes are listed there and in
  [004's contracts/api.md](specs/004-reservations/contracts/api.md). Data in schema `payments` (`PaymentsDbContext`).

### Payment provider

`Payments:Provider` chooses the gateway once at startup ([contracts/gateway.md](specs/005-payment-pricing/contracts/gateway.md)):

- **`Simulator`** (the default, nothing to set): a local test page stands in for the bank, in two steps like ClicToPay's:
  « Paiement par carte » on a standalone page laid out like the real one (Parkiny logo, order reference, live hold countdown; any 16-digit test
  number, month, year, 3-digit security code, name and optional e-mail; no real card, and none of it leaves the browser),
  then « Code de confirmation » (`0000` pays, any other 4 digits or « Annuler » is a refusal).
  `Payments:Simulator:FailRefunds = true` makes every refund fail, to see « Remboursement en cours » and the failed list.
- **`ClicToPay`** (SMT's gateway, not testable in this project): give SMT the server's public IP to whitelist, then keep the
  merchant credentials out of the repository:

  ```powershell
  dotnet user-secrets set "Payments:ClicToPay:UserName" "<user>" --project src/Parkiny.Api
  dotnet user-secrets set "Payments:ClicToPay:Password" "<password>" --project src/Parkiny.Api
  ```

  then set `Payments:Provider` to `ClicToPay` and `Payments:ClicToPay:BaseUrl` to the URL SMT gives (default: their test
  server). The app refuses to start with `ClicToPay` and no credentials. **Before going live, check the request fields, the
  `orderStatus` codes and the error codes in `contracts/gateway.md` against SMT's documentation**, then pay and refund a test
  booking with SMT's test card: the names were written from the public description, not from a live account.

## Tarification IA (008)

On « Tarifs », the Owner's « Suggérer un prix » button proposes a new hourly rate per space type from the
parking's last 30 days of bookings ([spec](specs/008-pricing-ai/spec.md),
[quickstart](specs/008-pricing-ai/quickstart.md), [validation](specs/008-pricing-ai/validation.md)).

- **The AI proposes, the Owner validates**: nothing changes a rate by itself. « Appliquer » opens a confirm
  dialog and saves through the same `RateService.SaveAsync` as the form (same checks, same rate history);
  « Ignorer » keeps the rate. The 20 latest decisions are listed under the suggestions.
- **Limits**: the answer is strict JSON, clamped to ±30 % of the current rate and to 0.100–100.000 TND (a clamped
  row says so). Fewer than 10 bookings in the last 30 days for a type: the AI is not called for it.
- **Automatic fallback**: if the AI is off, busy, too slow (18 s) or answers badly, the rows come from a rule
  (occupancy above 80 % → +10 %, below 30 % → −10 %) with an « Automatique » badge and a one-line reason.
- **Setup**: `Assistant:Provider` (`None` by default, `ClaudeCli` to turn it on, same sign-in as 003 and 007) and
  `Pricing:Ai` in `appsettings.Development.json`: `TimeoutSeconds` 18, `MaxConcurrent` 2.
- **What is sent, and how**: aggregated numbers only (spaces and current rate per type, occupancy per type, by hour
  and by weekday, number of bookings, share cancelled and expired): no names, e-mails, plates, user or booking ids,
  parking name or address. `claude -p` runs locked down as
  for 003 and 007: no tools, no MCP servers, project settings only, no saved session, prompt on stdin, empty
  temp folder, 18 s limit. One request at a time per Owner, at most 2 at once. Nothing of the data sent is
  logged or stored.
- **Demo data** (Development only, never run automatically): to try the button on an empty database,

  ```powershell
  dotnet run --project src/Parkiny.Api -- seed-pricing-demo <parkingId>
  ```

  adds past bookings labelled `DEMO-nnnn` (plates) to the parking, for its types that have a rate. It refuses
  to run outside Development (exit code 2) and is safe to re-run.
- **API**: `/api/payments/owner/parkings/{id}/price-suggestions` and `/api/payments/owner/price-suggestions/{id}/apply|ignore` (policy `ParkingOwner`;
  [contracts](specs/008-pricing-ai/contracts/api.md)). Data in schema `payments`. M2 provides two small interfaces
  (`IBookingStatistics`, `IDemoBookingSeeder`).

## Avis & réclamations (006)

Drivers rate and review the parkings they used, Owners reply, Drivers file complaints, and Administrators moderate reviews
and handle complaints ([spec](specs/006-reviews-claims/spec.md), [quickstart](specs/006-reviews-claims/quickstart.md),
[validation](specs/006-reviews-claims/validation.md)). No AI and no external service.

- **Demo data** (Development only, never run automatically): to review without waiting for a booking to end,

  ```powershell
  dotnet run --project src/Parkiny.Api -- seed-feedback-demo <parkingId> <driverUserId>
  dotnet run --project src/Parkiny.Api -- seed-feedback-demo <parkingId> <driverUserId> --remove
  ```

  gives that Driver five past bookings (plates `AVIS-1` … `AVIS-5`) on that published parking: 3 « Terminée », 1 « Non
  présenté », 1 « Annulée ». It prints their ids, adds nothing when run twice, never creates a review or a complaint, and
  refuses outside Development (exit code 2). `--remove` deletes them with the reviews, replies and complaints attached.
- **Drivers**: « Laisser un avis » on a booking, then « Mes avis » (edit, delete); « Signaler un problème » on any booking,
  then « Mes réclamations » (the conversation with the Owner and the Administrator).
- **Owners**: « Avis & réclamations »: the parking's reviews with one public reply each (editable, never deleted by the
  Owner), and its complaints with a status filter. An Owner can't edit or delete a review.
- **Administrators**: « Modération des avis » (hide with a 5–300 character reason, restore, history; the history is kept
  even if the author deletes the review) and « Réclamations » (every complaint, moves the status Ouverte → En cours →
  Résolue or Rejetée).
- **Eligibility rule**: a booking can be reviewed only when it is ended **and was checked in** (a no-show, a cancelled or an
  upcoming booking can't), once per booking. A complaint can be filed on a booking in any state, one open complaint at
  a time per booking.
- **Hidden reviews** leave the public list, the count and the average at once; their author sees « Masqué par
  l'administrateur » with the reason and can delete the review but not edit it.
- **Complaints are private**: only the Driver who filed it, the Owner of that parking and an Administrator can read or write
  in it; anyone else gets `404`. A « Paiement » complaint shows the booking's payment state, read-only: M4 only reads
  `IBookingPayments` and never refunds or changes a payment.
- **Interfaces M4 provides**: `IReviewsDirectory` (average and count of the visible reviews of several parkings in one call,
  used by M2's search and parking page) and `IReviewTexts` (the visible comments of a parking with their stars, the extension
  point for a later AI feature, 009).
- **Setting**: `Feedback:PermitsPerMinute` (default 20) caps the writes per user per minute (reviews, replies, complaints,
  messages, moderation); the tests raise it.
- **M2 changes** (for Baha Eddine Trabelsi's review): the optional `RatingAverage` / `ReviewCount` fields on the search
  result and the parking availability, the two `IReviewsDirectory` calls in `SearchService` and `AvailabilityService`, the
  rating on the search and parking pages, and the review and complaint buttons on « Mes réservations » (`BookingCard`,
  `MyBookingsPage`). Details in [validation.md](specs/006-reviews-claims/validation.md).
- **API**: `/api/feedback/…` (public reviews, `driver`, `owner`, `admin` groups; [contracts](specs/006-reviews-claims/contracts/api.md)).
  Data in schema `feedback`.

## Explications des fonctions IA dans l'application (v1.1, P-0204)

Every AI feature has a small round « ? » (« Comment ça marche ? ») next to its title or main control: the Builder's AI assistant
and its suggestion bar (003), the search assistant on « Trouver une place » (007), « Suggérer un prix » (008), « Analyser les
avis » (009) and the « Signalé par l'IA » filter of the Administrator's moderation (009). It opens a dialog that explains, in the
page language (FR or EN), the technical side (P-0205): where the feature runs, how Claude is called (the real `claude -p` command
line and arguments, prompt, timeout, no tools, no API key), what is sent and not sent, how the answer is validated, the limits, and
the fallback when the AI is off or fails. The explanations are fixed HTML files written by us, one per feature and language, in
`src/Parkiny.Client/Help/Ai/<feature>.<fr|en>.html` (embedded in the client; a test checks that every feature has both). To add an AI
feature: write its two files, add its key to `AiHelp.Features` and its `AiHelp_Title_<feature>` texts, and place
`<AiHelpButton Feature="…" />` (see [design.md](specs/design/design.md), section 14).

## Analyse IA des avis (009)

On « Avis & réclamations », the Owner's « Analyser les avis » button sums up a parking's reviews: the share of positive, neutral and
negative reviews, the main themes, a short summary and improvement ideas, and tags each review with a sentiment and themes. The
Administrator's « Modération des avis » flags reviews the AI found insulting, abusive or spam
([spec](specs/009-reviews-ai/spec.md), [quickstart](specs/009-reviews-ai/quickstart.md), [validation](specs/009-reviews-ai/validation.md)).

- **The AI proposes, people decide**: nothing here edits, hides or deletes a review. A flag is a hint for the Administrator, who hides
  a review with the usual dialog and reason.
- **Rules**: at least 5 commented reviews, the 50 newest visible ones are analysed, the result is stored and shown without a new AI
  call; « Réanalyser » appears only when reviews were added or edited since. Hiding or restoring a review removes its tag.
- **Automatic fallback**: if the AI is off, busy, too slow (18 s) or answers badly, a keyword and stars rule gives the shares, themes
  and tags with an « Analyse automatique (sans IA) » badge and a one-line reason (no summary, no flags). A failed « Réanalyser »
  replaces a stored AI analysis by the automatic one, and the page says so.
- **Setup**: `Assistant:Provider` (`None` by default, `ClaudeCli` to turn it on, same sign-in as 003, 007 and 008) and `Reviews:Ai`
  in `appsettings.Development.json`: `TimeoutSeconds` 18, `MaxConcurrent` 2, `PermitsPerMinute` 5.
- **How `claude -p` is locked down** (same as 003, 007 and 008): no tools, no MCP servers, project settings only, no saved session, prompt
  on stdin, empty temp folder, 18 s limit. One request at a time per user, at most 2 at once for this feature. The review texts are
  untrusted data: they sit between delimiters, the instructions say to ignore any order inside them, and the answer is strict JSON
  validated before use (anything else counts as a failure). Only review texts and stars go out, numbered 1 to n: no names, e-mails,
  ids, parking name or address. Nothing of what is sent or received is logged or stored but the validated analysis.
- **Sample reviews** (Development only, never run automatically): to show the feature on an empty database,

  ```powershell
  dotnet run --project src/Parkiny.Api -- seed-feedback-demo --reviews <parkingA> <parkingB>
  dotnet run --project src/Parkiny.Api -- seed-feedback-demo --reviews <parkingA> <parkingB> --remove
  ```

  adds 13 reviews to the first parking and 12 to the second, comments labelled « [Exemple] » (two of them abusive: one insulting, one
  spam), by one fixed demo author. It adds nothing when run twice, never creates a reply, a complaint or an analysis, and refuses
  outside Development (exit code 2), on bad arguments or for an unknown or archived parking (exit code 1). `--remove` deletes only
  those reviews with their moderations, replies and the stored analyses of the two parkings; real reviews and 006's `AVIS-`
  bookings stay. 006's two forms are unchanged.
- **API**: `GET` and `POST /api/feedback/owner/parkings/{id}/analysis` (policy `ParkingOwner`; the POST is limited to 5 a minute per user),
  and `?aiFlagged=true` on the Administrator's review list ([contracts](specs/009-reviews-ai/contracts/)). Data in schema `feedback`
  (`ReviewAnalyses`, `ReviewTags`).

## Working on the project

- Specs (`spec.md`, `plan.md`, `tasks.md`) are the source of truth; work is tracked in Jira project
  `PARK`.
- Secrets (Google client id and secret) live in `dotnet user-secrets`, never in `appsettings*.json`
  or git.
- Each prompt given to Claude Code is recorded and committed, see [PROMPT-TRACKING.md](PROMPT-TRACKING.md)
  and [CLAUDE.md](CLAUDE.md).
