# UI Contract: Pages and Navigation

All pages are in `Parkiny.Client`. Menu entries are shown only to the roles listed; the API enforces
the same rules (see [api.md](api.md)).

| Route | Page | Who can open it | In menu |
|---|---|---|---|
| `/` | Landing page with "Sign in with Google" | anonymous (signed-in users are sent to `/home`) | – |
| `/welcome` | Role choice (Driver, Parking Owner, or both) | onboarding session only | – |
| `/home` | Home: short welcome + shortcuts for the user's roles | any signed-in user | Home |
| `/profile` | My profile, "Also become …" action | any signed-in user | Profile |
| `/vehicles` | My vehicles (list, add, edit, remove) | Driver | Driver › My vehicles |
| `/owner` | Parking Owner placeholder until M1 adds pages | ParkingOwner | Parking Owner › My parkings |
| `/admin/users` | Users list, search, roles, suspend/reactivate | Administrator | Administration › Users |
| `/suspended` | "Your account is suspended" + sign out | suspended session | – |
| `/denied` | "Access denied" | anyone | – |

Rules
- Not signed in → any protected route redirects to `/bff/login?returnUrl=<route>`.
- Onboarding session → any route other than `/welcome` redirects to `/welcome`.
- Suspended → any route shows `/suspended`; any `403 account_suspended` from the API does the same.
- Route allowed to none of the user's roles → `/denied`.
- Signed-in (active) user on `/welcome` (roles already chosen) or `/suspended` (account active again,
  e.g. reactivated then the page reloaded) → `/home`.
- Only signed-in users get the app frame (side menu / drawer). Landing, welcome and suspended pages
  have their own simple header (mockups 1 and 2 in `specs/design/`).
- Width ≥ 1024 px: permanent side menu. Below: top bar with menu button opening a drawer; choosing
  an entry closes it. Everything usable at 360 px with no horizontal scroll.
- The menu and the home shortcuts list only pages that exist (no dead links). The "In menu" column is
  the full menu once every user story is done; each entry is added by the task that builds its page
  (`/vehicles` added with US4 T060, `/admin/users` with US5 T067; later modules add theirs). A test
  checks every entry against the client's routes.
- Destructive actions (suspend a user, delete a vehicle or a parking) ask for confirmation in the
  `ConfirmDialog` component (specs/design/design.md "Confirmations").
- Menu groups: common entries first (group General: Home, My profile), then one group per role held, in
  the order Driver, Parking Owner, Administration. An entry appears once even if several roles allow it.
  Titles are resource keys shown in French or English (specs/design/design.md "Language").
- The layout shows the user's display name and a "Sign out" action.
- Look of the layout, menu and pages: specs/design/design.md and its mockups.
