# Feature Specification: Shared Core – Accounts, Roles and App Layout

**Feature Branch**: `001-shared-core`

**Created**: 2026-12-07

**Status**: Draft

**Input**: User description: "Parkiny shared core. A visitor signs in with their Google account. On first sign-in they choose a role: Driver or Parking Owner (Administrator can only be granted by an admin). Users manage their profile; a Driver manages their vehicles (licence plate, type). An Administrator lists users, changes a role, and suspends/reactivates an account. A suspended account can no longer do anything. App layout: side menu on desktop, drawer menu on mobile, navigation based on role."

## Clarifications

### Session 2026-12-07

- Q: Can one person be both a Driver and a Parking Owner with the same Google account? → A: Yes. An
  account can hold Driver, Parking Owner or both; the user picks one or both at first sign-in, can
  add the other later, and the menu shows the sections of every role they hold.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Sign in with Google and choose a role (Priority: P1)

A visitor opens Parkiny and signs in with their Google account. The first time they sign in, Parkiny
asks them how they will use the platform: as a **Driver**, as a **Parking Owner**, or both. After
choosing, they land on their home page. On later visits they go straight to their home page. They
can sign out at any time.

**Why this priority**: Every other feature in Parkiny needs a known user with a role. Without this,
nothing else can be used.

**Independent Test**: Sign in with a new Google account, pick a role, check that the matching home
page and menu appear; sign out and sign in again and check that the role question is not asked again.

**Acceptance Scenarios**:

1. **Given** a visitor who has never used Parkiny, **When** they sign in with Google, **Then** they
   are asked to choose Driver, Parking Owner or both before reaching any other page.
2. **Given** a new user on the role choice page, **When** they choose Driver, **Then** their account
   is created with the Driver role and they see the Driver home page.
3. **Given** a new user on the role choice page, **When** they choose both Driver and Parking Owner,
   **Then** their account is created with both roles and their menu shows the sections of both.
4. **Given** a new user on the role choice page, **When** they choose nothing, **Then** they cannot
   continue until at least one role is selected.
5. **Given** a new user on the role choice page, **Then** Administrator is not offered as a choice.
6. **Given** a returning user, **When** they sign in, **Then** they go directly to their home page
   without being asked for a role.
7. **Given** a signed-in user, **When** they sign out, **Then** they return to the public landing
   page and protected pages are no longer reachable.
8. **Given** a visitor who is not signed in, **When** they open any protected page, **Then** they are
   asked to sign in first.
9. **Given** a visitor who cancels or fails the Google sign-in, **When** they return to Parkiny,
   **Then** they see a clear message and can try again; no account is created.

---

### User Story 2 - Role-based app layout and navigation (Priority: P1)

Once signed in, every user sees the same app frame: a side menu on desktop, and a drawer menu
(opened from a menu button) on small screens. The menu only lists the sections their roles can use.

**Why this priority**: The layout is the frame every module (M1–M4) plugs into; it must exist from
the first release.

**Independent Test**: Sign in once per role on a desktop-width and a 360 px-wide screen; check the
menu type and that each role sees only its own entries.

**Acceptance Scenarios**:

1. **Given** a signed-in user on a desktop-width screen, **Then** the navigation menu is shown as a
   permanent side menu.
2. **Given** a signed-in user on a 360 px-wide screen, **Then** the menu is hidden behind a menu
   button and opens as a drawer; choosing an entry closes the drawer.
3. **Given** a user who is only a Driver, **Then** the menu shows Driver entries (e.g. Profile, My
   vehicles) and no Parking Owner or Administrator entries.
4. **Given** a user who is only a Parking Owner, **Then** the menu shows Parking Owner entries and
   no Driver-only or Administrator entries.
5. **Given** a user who is both Driver and Parking Owner, **Then** the menu shows the entries of
   both roles, grouped by role, and each entry appears once.
6. **Given** an Administrator, **Then** the menu shows the Administrator entries (e.g. Users).
7. **Given** any user, **When** they open a page none of their roles may use (e.g. by typing its
   address), **Then** they see an "access denied" page and no data from that page is shown.
8. **Given** any signed-in user, **Then** the layout shows their name and a sign-out action.

---

### User Story 3 - Manage my profile (Priority: P2)

Any signed-in user can view and edit their profile: display name and phone number. Their email
address and roles are shown. A user who holds only one of Driver or Parking Owner can add the other
role from their profile.

**Why this priority**: Other modules (reservations, payments, complaints) need correct contact
details, but sign-in and navigation work without it.

**Independent Test**: Edit the display name and phone number, save, reload the page, and check the
new values are kept and shown in the layout.

**Acceptance Scenarios**:

1. **Given** a signed-in user, **When** they open their profile, **Then** they see their display
   name, email, phone number and roles.
2. **Given** a user editing their profile, **When** they save a valid display name and phone number,
   **Then** the changes are kept and a confirmation is shown.
3. **Given** a user editing their profile, **When** they leave the display name empty or enter an
   invalid phone number, **Then** the form shows which field is wrong and nothing is saved.
4. **Given** a user on their profile, **Then** email is read-only and roles can't be removed there.
5. **Given** a user who is only a Driver, **When** they choose "Also become a Parking Owner" and
   confirm, **Then** they keep the Driver role, gain the Parking Owner role, and the Parking Owner
   menu entries appear (and the same the other way round).

---

### User Story 4 - Driver manages vehicles (Priority: P2)

A Driver keeps a list of their vehicles. For each vehicle they enter a licence plate and a vehicle
type. They can add, edit and remove vehicles.

**Why this priority**: Reservations (M2) will need the driver's vehicle, but it is not required to
sign in or navigate.

**Independent Test**: As a Driver, add two vehicles, edit one, remove the other, and check the list
after reloading.

**Acceptance Scenarios**:

1. **Given** a Driver with no vehicles, **When** they open My vehicles, **Then** they see an empty
   list with an "Add vehicle" action.
2. **Given** a Driver adding a vehicle, **When** they enter a valid licence plate and choose a type,
   **Then** the vehicle appears in their list.
3. **Given** a Driver, **When** they try to add a licence plate that is already in their own list,
   **Then** they are told it already exists and no duplicate is created.
4. **Given** a Driver, **When** they edit a vehicle's plate or type and save, **Then** the list shows
   the new values.
5. **Given** a Driver, **When** they remove a vehicle and confirm, **Then** it no longer appears in
   their list.
6. **Given** a user without the Driver role, **Then** the My vehicles section is not available.

---

### User Story 5 - Administrator manages users (Priority: P3)

An Administrator sees the list of all users, can search it, change a user's roles, and suspend or
reactivate an account. A suspended user can no longer do anything in Parkiny until reactivated.

**Why this priority**: Needed to run the platform safely, but the first users can be served before
it exists (the first Administrator is set up at installation).

**Independent Test**: As an Administrator, find a user, change their roles, suspend them and check
that user can no longer use Parkiny; reactivate them and check access returns.

**Acceptance Scenarios**:

1. **Given** an Administrator, **When** they open Users, **Then** they see every user with name,
   email, roles, status (active/suspended) and sign-up date.
2. **Given** an Administrator, **When** they search by name or email, **Then** only matching users
   are listed.
3. **Given** an Administrator, **When** they add or remove any of a user's roles (Driver, Parking
   Owner, Administrator), **Then** the change applies from that user's next action, including their
   menu; a user must keep at least one role.
4. **Given** an Administrator, **When** they suspend an active user and confirm, **Then** that user's
   status becomes Suspended.
5. **Given** a suspended user who is signed in, **When** they try any action or page, **Then** they
   are blocked and shown a "your account is suspended" page with a sign-out option.
6. **Given** a suspended user, **When** they sign in again with Google, **Then** they see the
   "your account is suspended" page and nothing else.
7. **Given** a suspended user, **When** an Administrator reactivates them, **Then** they can use
   Parkiny again with their previous roles and data.
8. **Given** an Administrator, **Then** they cannot suspend themselves or remove their own
   Administrator role.
9. **Given** only one active Administrator exists, **Then** that account cannot be suspended or
   have its Administrator role removed.

### Edge Cases

- A user closes the browser on the role choice page: on next sign-in they are asked again; they
  cannot reach other pages until a role is chosen.
- A user's Google display name changes: Parkiny keeps the display name saved in the profile; the
  Google name is used only to pre-fill it at first sign-in.
- A user loses the Driver role: their vehicles are kept but hidden; they reappear if the Driver role
  is given back.
- A user is suspended while they have the app open: their next action or page change is blocked,
  without waiting for them to sign out.
- A user's roles change while they have the app open: their menu is updated on their next action
  or page change.
- Two Administrators edit the same user at the same time: the last saved change wins and the list
  shows the current state after saving.
- Licence plate entered with spaces, dashes or lower-case letters: it is stored in a normalised form
  (upper-case, no spaces or dashes) so the same plate typed differently counts as a duplicate. The
  Arabic word تونس in a Tunisian plate is stored as TU ("123 تونس 4567" = "123 TU 4567"). With the
  Arabic word the plate must be 1–3 digits, تونس, 1–4 digits; "تونس" alone, digits on one side only
  or too many digits are refused with the usual plate error.
- The screen is resized between desktop and small widths: the menu switches between side menu and
  drawer without losing the current page.

## Requirements *(mandatory)*

### Functional Requirements

**Sign-in and accounts**

- **FR-001**: System MUST let visitors sign in only with a Google account; no other sign-in method
  is offered.
- **FR-002**: System MUST create a Parkiny account the first time a Google account signs in,
  identified by that Google account, and pre-fill the display name and email from it.
- **FR-003**: System MUST require a new user to choose Driver, Parking Owner or both before using
  any other part of the app; Administrator MUST NOT be offered.
- **FR-004**: Each user MUST hold one or more roles among Driver, Parking Owner and Administrator,
  and never zero. A user's permissions and menu are the combination of all their roles.
- **FR-005**: Roles MUST be stored and managed by Parkiny, not taken from Google.
- **FR-006**: System MUST let a signed-in user sign out; after sign-out, protected pages and data
  MUST NOT be reachable.
- **FR-007**: System MUST redirect visitors who are not signed in to the sign-in page when they open
  a protected page.
- **FR-008**: Sign-in credentials or tokens MUST NOT be readable by the app's code running in the
  browser (per constitution principle II).

**Authorization and suspension**

- **FR-009**: System MUST check the user's roles and status on the server for every action and data
  request; hiding a menu entry alone is not enough.
- **FR-010**: Role and status changes MUST take effect on the affected user's next request, without
  requiring them to sign out.
- **FR-011**: A suspended user MUST be blocked from every action and page except the "account
  suspended" page and sign-out.

**Layout and navigation**

- **FR-012**: The signed-in app MUST show a permanent side menu on desktop widths and a drawer menu
  opened from a menu button on small widths.
- **FR-013**: The menu MUST list only the entries allowed for the user's roles, each entry once.
- **FR-014**: All pages of this feature MUST remain usable down to a 360 px screen width.
- **FR-015**: Opening a page that none of the user's roles allows MUST show an "access denied" page.
- **FR-016**: The layout MUST show the user's display name and a sign-out action.

**Profile**

- **FR-017**: Users MUST be able to view their display name, email, phone number and roles.
- **FR-018**: Users MUST be able to edit their display name (required, 2–100 characters) and phone
  number (optional, international format).
- **FR-019**: Email MUST be read-only on the profile page. A user holding only one of Driver or
  Parking Owner MUST be able to add the other one from their profile, after a confirmation. On the
  profile page, users MUST NOT be able to remove their own roles or give themselves Administrator;
  an Administrator's own roles are covered by FR-028.

**Vehicles (Driver only)**

- **FR-020**: Drivers MUST be able to add, edit and remove their vehicles.
- **FR-021**: Each vehicle MUST have a licence plate (required, 2–15 letters and digits after
  normalisation) and a type chosen from: Car, Motorcycle, Van. Most users are in Tunisia, so the
  Tunisian format MUST be accepted: "123 TU 4567" (digits, "TU", digits) is stored and shown as
  `123TU4567`, and so is the same plate written with the Arabic word for Tunisia, "123 تونس 4567"
  (تونس becomes TU), so both count as the same plate. A plate written with تونس MUST match 1–3
  digits, تونس, 1–4 digits (spaces, dashes and invisible direction marks around them are ignored);
  any other use of تونس, including the word alone, is refused with the usual plate error. Latin
  plates are not limited to that format (e.g. `AB-123-CD` → `AB123CD` is also accepted); no other
  Arabic text is accepted.
- **FR-022**: System MUST normalise licence plates (upper-case, spaces and dashes removed) and
  reject a plate already present in the same Driver's list.
- **FR-023**: Removing a vehicle MUST ask for confirmation.
- **FR-024**: Only users holding the Driver role MUST be able to see and manage vehicles, and only
  their own.

**Administration**

- **FR-025**: Administrators MUST be able to list all users with name, email, roles, status and
  sign-up date, and search by name or email.
- **FR-026**: Administrators MUST be able to add or remove any of a user's roles (Driver, Parking
  Owner, Administrator), as long as the user keeps at least one role.
- **FR-027**: Administrators MUST be able to suspend and reactivate accounts, with a confirmation
  step for suspension.
- **FR-028**: Administrators MUST NOT be able to suspend themselves or remove their own
  Administrator role. From the Users page they MAY change any of their own other roles (add or
  remove Driver and Parking Owner), as long as FR-004 holds.
- **FR-029**: System MUST always keep at least one active Administrator; an action that would leave
  none MUST be refused with an explanation.
- **FR-030**: System MUST record every role change (including a user adding a role to themselves
  and the installation-time promotion of FR-031), suspension and reactivation with who did it (a
  user, or "System"), to whom, and when.
- **FR-031**: The first Administrator MUST be set up at installation time, without using the app's
  user interface. An email listed in the installation settings MUST be given the Administrator role
  at its next sign-in, even if the account already exists, but only if the sign-in provider confirms
  the address belongs to the user (verified email). An unverified listed email gets no Administrator
  role and is handled like any other sign-in.

### Key Entities

- **User**: a person using Parkiny. Linked to one Google account. Has display name, email, optional
  phone number, one or more roles, a status (Active or Suspended) and a sign-up date.
- **Role**: Driver, Parking Owner or Administrator. A user can hold several; together they decide
  which menu entries and actions are allowed.
- **Vehicle**: belongs to one Driver. Has a normalised licence plate and a type (Car, Motorcycle,
  Van).
- **Account action log entry**: one row per role added/removed, suspension, reactivation: who did
  it (an Administrator, the user adding a role to themselves, or System for the installation-time
  promotion), the affected user, the role concerned (for role rows), and the date and time.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A new user can go from the landing page to their home page, including choosing their
  roles, in under 1 minute.
- **SC-002**: A returning user reaches their home page in under 15 seconds after choosing to sign in.
- **SC-003**: A Driver can add a vehicle in under 30 seconds.
- **SC-004**: 100% of pages and actions restricted to a role are refused to other roles when tested
  directly, not only through the menu.
- **SC-005**: A suspended user is blocked on their very next action after suspension, in 100% of
  test cases.
- **SC-006**: Every page of this feature is fully usable at 360 px width with no horizontal scrolling.
- **SC-007**: An Administrator can find a user by name or email and suspend them in under 30
  seconds.

The time-based criteria (SC-001, SC-002, SC-003, SC-007) are checked by hand in the browser while
running quickstart.md scenarios 1, 3, 9 and 11, without a stopwatch; no manual timing is recorded.
The server time of the API calls behind them is measured automatically (validation.md).

## Assumptions

- The first Administrator is configured at installation (e.g. by listing their Google email in the
  server settings; Google must report it as verified); later Administrators are promoted from the Users page.
- Vehicle types are limited to Car, Motorcycle and Van for now; the list can grow later.
- The same licence plate may appear for two different Drivers (e.g. a shared family car).
- Deleting one's own account, and data export, are out of scope for this feature.
- Effects of suspension or vehicle removal on reservations, payments and reviews are defined by
  modules M2–M4, which will rely on this feature's user status and vehicle list.
- The Parking Owner home page is a placeholder until M1 Parking Builder adds its sections.
- UI text is in French (default) and English with a language toggle, and pages follow
  `specs/design/design.md` and its mockups (constitution 1.1.0, principle III).
