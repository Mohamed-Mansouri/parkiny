# Feature Specification: Parking Builder (M1)

**Feature Branch**: `002-parking-builder`

**Created**: 2026-12-09

**Status**: Draft

**Input**: User description: "Module M1 Parking Builder. UI reference: specs/design/5-Builder.png and
specs/design/design.md.
- An Owner creates a parking: name, address, location on a map, opening hours.
- In the builder (desktop/tablet only; on mobile, view only) the Owner draws per level: zones, spaces,
  aisles, entrances/exits on a canvas.
- Spaces have a code, a type (Standard / PMR / Électrique), an hourly rate, and can be marked out of
  service.
- Auto-fill: draw a zone, give a number of spaces and an angle; the spaces are generated and stay
  editable.
- Levels can be added, renamed, reordered, deleted (deletion with confirmation, per the ConfirmDialog
  rule in design.md).
- A parking is a draft until the Owner publishes it; only published parkings will be visible to drivers
  (M2). Editing a published parking is allowed; spaces with future bookings can't be deleted (M2 will
  tell M1 which ones).
- The Owner sees only their own parkings; the "Mes parkings" page lists them with status and space
  counts.
- Out of scope: AI detection of spaces from a photo is a separate later feature (003), not in this
  spec."

The "hourly rate" in this description was removed by clarification Q1: rates belong to M3.

## Clarifications

### Session 2026-12-09

- Q: What must a parking have before its Owner can publish it? → A: Name, address, map location,
  opening hours, at least one in-service space, and at least one entrance/exit on some level. Prices
  are not part of M1: rates are owned by M3 (Paiement & Tarification), per the constitution's data
  ownership, so spaces have no hourly rate and the builder has no rate field. M3 will set base rates
  per parking and space type; a published parking can't be booked until M3 has its rates.
- Q: Can an Owner delete a parking, or take a published parking offline again? → A: Option B, plus
  archiving. A published parking with no future bookings can be unpublished (back to draft); until
  M2 exists "no future bookings" is always true, and M2 will provide the real check. Only drafts can
  be deleted. A draft that was never published is physically deleted; a parking that was ever
  published is never physically deleted: "delete" archives it (hidden from Mes parkings, from drivers
  and from search, but kept so past bookings and payments in M2/M3 still point to it). Delete and
  unpublish both use `ConfirmDialog` (design.md). Confirmed afterwards: unpublishing keeps its
  `ConfirmDialog` because it hides the parking from all drivers, so it deserves a confirmation; restoring
  an archived parking is out of scope for this feature.
- Q: When the Owner regenerates a zone's spaces after editing some of them, what happens to those
  edits? → A: Option A. Regenerating replaces all of the zone's spaces (edits are lost), after a
  `ConfirmDialog` that says how many spaces will be replaced.
- Q: How should an Owner enter a parking's opening hours? → A: Option A: one period per day of the
  week (open and close time) or "closed", plus an "open 24/7" option. A period may cross midnight
  (18:00–02:00 on a day means open from 18:00 until 02:00 the next day); a close time equal to the open
  time is invalid.
- Q: What does the mockup's "Aperçu conducteur" button do? → A: It opens the same read-only view as the
  phone view (user story 7), shown at desktop size, so the Owner sees what drivers will see. No separate
  design. Confirmed afterwards (Med, P-0072): it opens on the level being edited, and the phone
  message wording is right in French and English.
- Q: How big are the spaces that auto-fill creates in a zone? → A: Option B: the N spaces share the zone
  evenly at the chosen angle; there is no metre scale. Guard: auto-fill is refused when the resulting
  spaces would look wrong, i.e. a width:length ratio outside 1:1.5 to 1:3 (a normal space is about
  1:2), with a message suggesting fewer or more spaces. The "too small to show and select" refusal is
  kept as well: the ratio guard only checks shape, so a tiny zone can still give well-shaped spaces too
  small to click.
- Confirmed (Med, 2026-12-09): Friday 18:00–02:00 keeps the parking open until 02:00 Saturday, whatever
  Saturday's hours say; holiday closures and several periods per day are out of this feature.

### Plan decisions confirmed by Med (2026-12-09)

- Plan decisions D1–D8 (plan.md) are all accepted as recommended. Those that change what users see:
  - publishing needs at least one open day or "open 24/7" (D4);
  - an entrance/exit marker is an Entrance, an Exit, or both (D5);
  - an aisle is two-way, or one-way with an arrow (D6);
  - zone letters are unique in the whole parking, so generated codes never repeat across levels (D2);
  - the builder is full screen, without the side menu (D7).
- Map: the Owner places the pin by hand on the map; the address is free text, with no automatic
  geocoding.
- Autosave: if the same level is open in two tabs, the last save wins. This is accepted behaviour.

### Builder decisions after the US3 review (Med, 2026-12-09)

- Deleting a single space, aisle or entrance (or an empty zone) has no confirmation. Because the
  autosave makes it immediate, the builder has **Undo / Redo** (Ctrl+Z; Ctrl+Y or Ctrl+Shift+Z; buttons
  in the top bar) over at least the last 20 actions; their result is saved by the normal autosave.
- Deleting a zone deletes its spaces with it (as FR-017 already says, "with its zone"). When the zone
  holds spaces, a `ConfirmDialog` names the zone and its space count ("Supprimer la zone A et ses
  10 places ?").
- A space placed outside a zone gets a code P01, P02…; a space dragged out of its zone leaves it.
- The builder opens fitted to the screen (the whole board visible between the panels), with an
  "Ajuster" / "Fit" button next to − / +; zoom stays 25–200 %.
- Canvas navigation follows the map convention (Med, 2026-12-10, P-0069, replacing the design-tool
  convention of P-0068; Med presents with a mouse): the mouse wheel zooms around the pointer, like the
  app's map, within 25–200 %; a touchpad pinch (or Ctrl + wheel) zooms too, and the page itself never
  zooms. Dragging the empty board with the select tool, holding Space and dragging with any tool, or
  dragging with the middle button pans; Shift + wheel pans sideways. Browsers can't tell a touchpad's
  two-finger scroll from a mouse wheel, so a vertical two-finger scroll zooms and a sideways swipe pans
  sideways. Keyboard shortcuts work while the canvas has focus.
- The rotate handle turns in 15° steps.
- Accessible spaces are marked with the international wheelchair symbol in both languages; the type is
  called "PMR" in French and "Accessible" in English.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Create a parking (Priority: P1)

A Parking Owner creates a new parking by giving its name, its address, its location (a point chosen on
a map) and its opening hours (for each day of the week, one open–close period or "closed", or "open
24/7"). The parking is created as a draft and opens in the builder. The Owner can change these details
later.

**Why this priority**: Nothing else in M1 (and nothing in M2) exists without a parking.

**Independent Test**: As a Parking Owner, create a parking with all four details; it is saved as a
draft, belongs to that Owner and its details can be reopened and changed.

**Acceptance Scenarios**:

1. **Given** a signed-in Parking Owner, **When** they enter a name, an address, a point on the map
   and opening hours and confirm, **Then** the parking is saved as a draft owned by them and the
   builder opens on its first level.
2. **Given** the creation form, **When** a required detail is missing or invalid, **Then** the parking
   is not created and the faulty field is shown with an explanation.
3. **Given** an existing parking of theirs, **When** the Owner changes its details, **Then** the new
   values are saved and the parking keeps its status (draft or published).
4. **Given** a signed-in user without the Parking Owner role, **When** they try to create a parking,
   **Then** they are refused.
5. **Given** the opening hours, **When** the Owner sets a day to 18:00–02:00, **Then** it is accepted
   and means open from 18:00 until 02:00 the next day.
6. **Given** the opening hours, **When** the Owner sets a day's close time equal to its open time,
   **Then** that day is refused as invalid with an explanation.

---

### User Story 2 - List my parkings (Priority: P1)

The "Mes parkings" page lists the Owner's parkings, each with its name, its status (draft or
published) and its space counts. From the list the Owner opens a parking in the builder or creates a
new one.

**Why this priority**: It is the Owner's entry point to M1 and the place where they see what is
published.

**Independent Test**: With two Owners each holding parkings, each Owner's list shows only their own
parkings with the right status and counts.

**Acceptance Scenarios**:

1. **Given** an Owner with parkings, **When** they open "Mes parkings", **Then** they see each of
   their parkings with its name, status and space counts, and nothing belonging to another Owner or
   archived.
2. **Given** an Owner with no parking, **When** they open "Mes parkings", **Then** they see a message
   saying so and an action to create one.
3. **Given** a parking of another Owner, **When** an Owner tries to open, change or publish it
   directly (e.g. by its link), **Then** they are refused as if it did not exist.

---

### User Story 3 - Draw a level (Priority: P1)

On desktop and tablet, the Owner draws each level of the parking on a canvas: zones, spaces, aisles
and entrances/exits. They select an element to see and change its details. A space has a code, a type
(Standard, PMR, Électrique) and an out-of-service flag. Changes are saved as the Owner
works.

**Why this priority**: The drawn spaces are what drivers will book in M2.

**Independent Test**: On a draft parking, draw a zone, a few spaces, an aisle and an entrance; set a
space's code, type and out-of-service flag; reopen the parking: everything is as left.

**Acceptance Scenarios**:

1. **Given** a level open in the builder, **When** the Owner places a space, **Then** it appears on
   the canvas with a code and the type Standard, and its details can be edited in the side panel.
2. **Given** a selected space, **When** the Owner changes its code, type or out-of-service flag, **Then** the change is saved and shown on the canvas (wheelchair symbol for PMR / accessible, EV marker).
3. **Given** a level, **When** the Owner draws an aisle or places an entrance/exit, **Then** it is
   saved on that level.
4. **Given** a selected element, **When** the Owner moves or deletes it, **Then** the change is saved.
5. **Given** a code already used by another space of the same parking, **When** the Owner gives it to
   a space, **Then** the change is refused with an explanation.
6. **Given** the builder, **Then** the footer shows the level's counts (spaces, PMR, electric).
7. **Given** a change made in the builder (e.g. a deleted space), **When** the Owner undoes it
   (Ctrl+Z or "Annuler"), **Then** the level is back as before and saved; Redo (Ctrl+Y or "Rétablir")
   makes the change again.
8. **Given** a zone holding spaces, **When** the Owner deletes it, **Then** a confirmation names the
   zone and its space count, and confirming deletes the zone with its spaces; a single space, aisle,
   entrance or an empty zone is deleted without a confirmation.
9. **Given** the builder opens at 1536 × 730, **Then** the whole board is visible between the panels
   ("Ajuster" brings it back). The Owner zooms around the pointer with the mouse wheel (or by
   pinching), without the page itself zooming, and pans by dragging the empty board, with Space + drag,
   with a middle-button drag, or sideways with Shift + wheel.

---

### User Story 4 - Auto-fill a zone (Priority: P2)

The Owner draws a zone, gives a number of spaces and an angle, and the spaces are generated inside the
zone with codes. Each generated space stays editable like any other space. The Owner can change the
number or the angle and regenerate the spaces; regenerating replaces all of the zone's spaces, so edits
made to them are lost, and it asks for confirmation first.

**Why this priority**: It makes drawing a real parking fast; drawing every space by hand is possible
but slow.

**Independent Test**: Draw a zone, ask for 10 spaces at 90°: 10 spaces appear inside it with codes;
change one space's type; the change is kept.

**Acceptance Scenarios**:

1. **Given** a level, **When** the Owner draws a zone and asks for N spaces at an angle, **Then** N
   spaces are generated inside the zone at that angle, with codes, and the zone shows its count and
   angle.
2. **Given** generated spaces, **When** the Owner edits one of them, **Then** it behaves like a space
   placed by hand.
3. **Given** a zone with spaces (some edited by hand), **When** the Owner changes the number or the
   angle and chooses "Régénérer les places", **Then** a confirmation says how many spaces will be
   replaced, and only on confirmation are all the zone's spaces replaced by new ones with the new
   settings (edits are lost).
4. **Given** that confirmation, **When** the Owner cancels it, **Then** the zone and its spaces are
   unchanged.
5. **Given** a zone and a number of spaces whose even split at the chosen angle would give spaces with
   a width:length ratio outside 1:1.5 to 1:3, **When** the Owner asks for them, **Then** nothing is
   generated and the message suggests fewer spaces (spaces too narrow) or more spaces (spaces too
   wide).
6. **Given** a zone so small that the spaces would be too small to show and select on the canvas,
   **When** the Owner asks for them, **Then** nothing is generated and the Owner is told why.

---

### User Story 5 - Manage levels (Priority: P2)

The Owner adds levels, renames them, changes their order and deletes them. Deleting a level asks for
confirmation first.

**Why this priority**: Multi-level parkings are common, but a single-level parking is already useful.

**Independent Test**: Add a level, rename it, move it before another, delete it after confirming:
each change is saved; cancelling the confirmation keeps the level.

**Acceptance Scenarios**:

1. **Given** a parking, **When** the Owner adds a level, **Then** a new empty level appears in the
   level tabs.
2. **Given** a level, **When** the Owner renames it or changes its position, **Then** the tabs show
   the new name and order.
3. **Given** a level, **When** the Owner deletes it, **Then** a confirmation names the level and what
   it contains; only on confirmation are the level and its contents removed.
4. **Given** the confirmation, **When** the Owner cancels it, **Then** nothing is removed.

---

### User Story 6 - Publish a parking (Priority: P2)

The Owner publishes a draft parking once it is complete: name, address, map location, opening hours,
at least one in-service space and at least one entrance/exit on some level. Only published parkings
will be visible to drivers (M2). A published parking can still be edited, but a space with future
bookings can't be deleted.

**Why this priority**: Publishing is what makes the Owner's work usable by drivers.

**Independent Test**: Publish a draft: its status becomes published in "Mes parkings" and it is
offered to M2; a draft is not.

**Acceptance Scenarios**:

1. **Given** a complete draft parking, **When** the Owner publishes it, **Then** its status becomes
   published and it becomes available to M2.
2. **Given** a draft parking missing any publishing condition (e.g. no in-service space, or no
   entrance/exit on any level), **When** the Owner publishes it, **Then** publishing is refused, the
   parking stays a draft and the Owner is told every missing item.
3. **Given** a draft parking, **Then** it is never offered to M2.
4. **Given** a published parking, **When** the Owner edits it, **Then** the changes are saved and the
   parking stays published.
5. **Given** a space that M2 reports as having future bookings, **When** the Owner tries to delete it
   (alone, with its zone, by regenerating its zone or with its level), **Then** the deletion is
   refused and the Owner is told which spaces are booked.

---

### User Story 7 - View a parking read-only (Priority: P3)

On a phone, the Owner can open their parking and see its levels and layout, but not change them. A
message says that editing needs a tablet or a computer. On desktop, the builder's "Aperçu conducteur"
button opens the same read-only view at desktop size, so the Owner sees what drivers will see.

**Why this priority**: Owners may check a layout on the go; editing on a phone is not supported
(constitution III).

**Independent Test**: Open a parking on a 360 px screen: the layout is visible, no editing tool is
offered and the message is shown. On desktop, "Aperçu conducteur" shows the same view.

**Acceptance Scenarios**:

1. **Given** a phone-sized screen, **When** the Owner opens one of their parkings, **Then** they see
   its levels and layout read-only, with a message that editing needs a tablet or a computer.
2. **Given** a phone-sized screen, **Then** "Mes parkings" and the parking details are still usable.
3. **Given** the builder on desktop or tablet, **When** the Owner chooses "Aperçu conducteur", **Then**
   the same read-only view opens at that size, with no editing tool, and the Owner can go back to the
   builder.

---

### User Story 8 - Unpublish or delete a parking (Priority: P3)

The Owner takes a published parking offline (back to draft) when it has no future bookings, and
deletes drafts. A draft that was never published is removed for good; a parking that was ever
published is archived instead: it disappears from "Mes parkings", from drivers and from search, but is
kept so past bookings and payments still refer to it. Both actions ask for confirmation first.

**Why this priority**: Owners need a way to stop offering a parking that closes or to discard a
mistake, but the main flow (create, draw, publish) comes first.

**Independent Test**: Delete a never-published draft: it is gone. Publish a parking, unpublish it,
delete it: it no longer appears anywhere for the Owner or drivers, but still exists for M2/M3.

**Acceptance Scenarios**:

1. **Given** a published parking with no future bookings, **When** the Owner unpublishes it and
   confirms, **Then** it becomes a draft and is no longer offered to M2.
2. **Given** a published parking with future bookings, **When** the Owner tries to unpublish it,
   **Then** it is refused and the parking stays published.
3. **Given** a published parking, **Then** no delete action is offered; it must be unpublished first.
4. **Given** a draft that was never published, **When** the Owner deletes it and confirms, **Then** it
   and its levels, zones, spaces, aisles and entrances/exits are removed for good.
5. **Given** a draft that was published before, **When** the Owner deletes it and confirms, **Then** it
   is archived: hidden from "Mes parkings", from drivers and from search, and still kept for M2/M3.
6. **Given** the confirmation for unpublishing or deleting, **When** the Owner cancels it, **Then**
   nothing changes.
7. **Given** an archived parking, **When** its Owner tries to open or change it directly, **Then** they
   are refused as if it did not exist.

---

### Edge Cases

- The same level is open in two tabs: the last save wins (accepted behaviour, confirmed by Med) and
  the other tab shows the saved state after reload.
- The Owner loses the Parking Owner role or is suspended: their parkings stay as they are, but they
  can no longer open or change them (per the shared core rules); published parkings stay published.
- A level is deleted while it holds spaces with future bookings: refused, like deleting those spaces.
- Regenerating a zone whose spaces include booked ones: refused.
- An unpublished parking is published again: the publishing conditions (FR-015) are checked again.
- An archived parking has past bookings or payments in M2/M3: they still refer to it and keep working,
  because archiving keeps the parking and its spaces.
- A day's period crosses midnight (e.g. Friday 18:00–02:00): the parking is open until 02:00 on
  Saturday, whatever Saturday's hours say (confirmed by Med).
- The map is unavailable: the Owner can still save the other details; the location stays required
  before publishing.
- The builder is opened at a width between phone and tablet, or the window is resized: the builder
  switches between edit and view-only without losing saved work.

## Requirements *(mandatory)*

### Functional Requirements

**Parkings**

- **FR-001**: Parking Owners MUST be able to create a parking with a name, an address (free text), a
  location placed by hand as a pin on a map (no automatic geocoding of the address), and opening
  hours.
- **FR-025**: Opening hours MUST be either "open 24/7" or, for each day of the week, one period (open
  time and close time) or "closed". A period whose close time is earlier than its open time crosses
  midnight (18:00–02:00 means open from 18:00 until 02:00 the next day). A period whose close time
  equals its open time MUST be refused as invalid.
- **FR-002**: A new parking MUST be a draft and MUST start with one level.
- **FR-003**: Owners MUST be able to change a parking's name, address, location and opening hours at
  any time, draft or published.
- **FR-004**: An Owner MUST see and act only on their own parkings; another Owner's parking MUST be
  refused as not found. Access MUST be checked on the server for every action.
- **FR-005**: The "Mes parkings" page MUST list the Owner's parkings that are not archived, with name,
  status (draft or published) and space counts (total, PMR, electric), and let the Owner open one or
  create a new one.

**Levels**

- **FR-006**: Owners MUST be able to add, rename and reorder levels.
- **FR-007**: Deleting a level MUST ask for confirmation with the `ConfirmDialog` component (design.md
  "Confirmations"), naming the level and how many spaces it holds.

**Drawing**

- **FR-008**: On each level, Owners MUST be able to draw zones, spaces, aisles and entrances/exits on
  a canvas, select an element, move it and delete it. Deleting a zone MUST delete its spaces and, when
  it holds spaces, MUST first ask for confirmation with the `ConfirmDialog` component naming the zone
  and its space count; a single space, aisle, entrance or an empty zone is deleted without one. The
  builder MUST offer Undo and Redo (keyboard and top-bar buttons) over at least the last 20 actions.
- **FR-009**: Each space MUST have a code (unique within the parking), a type (Standard, PMR or
  Électrique; "Accessible" in English, marked with the international wheelchair symbol) and an
  out-of-service flag. Spaces have no price: rates are owned by M3 (see FR-021),
  and the builder's side panel has no rate field.
- **FR-010**: The builder MUST show the selected space's details in a side panel and the level's
  counts (spaces, PMR, electric) in its footer, as in mockup 5.
- **FR-011**: Changes in the builder MUST be saved as the Owner works, and the status line MUST show
  the parking's status and that changes are saved ("Brouillon · enregistré automatiquement").

**Auto-fill**

- **FR-012**: When the Owner draws a zone and gives a number of spaces and an angle, the system MUST
  generate that many spaces sharing the zone evenly at that angle, with codes (there is no metre
  scale). It MUST refuse, generating nothing, when (a) the spaces would have a width:length ratio
  outside 1:1.5 to 1:3, with a message suggesting fewer or more spaces, or (b) the spaces would be too
  small to show and select on the canvas, with an explanation.
- **FR-013**: Generated spaces MUST be editable like spaces placed by hand.
- **FR-014**: Owners MUST be able to change a zone's number of spaces or angle and regenerate its
  spaces. Regenerating MUST replace all of the zone's spaces with new ones (edits made to them are
  lost) and MUST first ask for confirmation with the `ConfirmDialog` component (design.md
  "Confirmations"), saying how many spaces will be replaced.

**Publishing**

- **FR-015**: A parking MUST stay a draft until its Owner publishes it; only published parkings MUST be
  made available to M2 (drivers). Publishing MUST be refused, listing every missing item, unless the
  parking has a name, an address, a map location, opening hours with at least one open day or "open
  24/7", at least one in-service space and at least one entrance/exit (of any kind) on some level.
- **FR-016**: A published parking MUST remain editable and stay published.
- **FR-017**: A space with future bookings MUST NOT be deleted, whether directly, with its zone or
  level, or by regenerating its zone. M1 MUST ask M2 which spaces have future bookings; until M2
  exists, no space has any.

**Unpublishing and deleting**

- **FR-022**: Owners MUST be able to unpublish a published parking (it becomes a draft and is no longer
  offered to M2) only when it has no future bookings. M1 MUST ask M2; until M2 exists, a parking never
  has future bookings.
- **FR-023**: Only drafts MUST be deletable. Deleting a draft that was never published MUST remove it
  and all its contents for good. Deleting a draft that was ever published MUST archive it instead:
  it is kept with its levels and spaces, but hidden from "Mes parkings", from drivers and from search,
  and can no longer be opened or changed.
- **FR-024**: Unpublishing and deleting MUST each ask for confirmation with the `ConfirmDialog`
  component (design.md "Confirmations"), naming the parking. Unpublishing is confirmed this way because
  it hides the parking from all drivers.

**Prices**

- **FR-021**: M1 MUST NOT store or edit prices. M3 will set base rates per parking and space type; a
  published parking can't be booked until M3 has its rates.

**Screens**

- **FR-018**: The builder MUST allow editing on desktop and tablet widths only; on smaller screens it
  MUST show the parking read-only with a message that editing needs a tablet or a computer.
- **FR-026**: The builder's "Aperçu conducteur" button MUST open that same read-only view at the
  current (desktop or tablet) size, so the Owner sees what drivers will see; it has no design of its
  own.
- **FR-019**: The builder MUST fit the screen height without page scrolling; its panels scroll inside
  if needed (design.md "Target screen").
- **FR-020**: The builder and "Mes parkings" MUST follow design.md and mockup 5, in French and English,
  with all text from the resource files.

### Key Entities

- **Parking**: owned by one Parking Owner; name, address, location (map point), opening hours ("open
  24/7", or per day of the week one open–close period or "closed"; a period may cross midnight), status
  (draft, published or archived), and whether it was ever published. Draft ↔ published (publish,
  unpublish); draft → archived (delete, if ever published) or removed (delete, if never published).
  Archived is final in this feature.
- **Level**: belongs to a parking; name and position in the parking's order.
- **Zone**: an area drawn on a level; may hold auto-fill settings (number of spaces, angle).
- **Space**: on a level, optionally in a zone; code (unique in the parking), type (Standard, PMR,
  Électrique), out-of-service flag, position and shape on the canvas. No price (owned by M3).
- **Aisle**: a lane drawn on a level; two-way, or one-way with an arrow along it.
- **Entrance/exit**: a marker placed on a level; an Entrance, an Exit, or both.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: An Owner can create a parking and draw a level of 20 spaces with auto-fill in under 5
  minutes.
- **SC-002**: 100% of attempts to see or change another Owner's parking are refused, when tested
  directly, not only through the pages.
- **SC-003**: 100% of attempts to delete a space with future bookings (directly, by zone, by level or
  by regeneration) are refused.
- **SC-004**: Drafts are never offered to M2; a published parking is offered to M2 as soon as it is
  published.
- **SC-005**: No change made in the builder is lost when the Owner reloads the page after the save
  indicator shows it saved.
- **SC-006**: At 1536 × 730 the builder fits the screen with no page scroll; at 360 px the parking is
  viewable with no horizontal scroll.
- **SC-007**: 100% of attempts to publish a draft that misses a publishing condition are refused, and
  the refusal names every missing item.
- **SC-008**: A parking that was ever published is never removed from the records: 100% of deletions
  of such parkings archive them, and an archived parking never appears in "Mes parkings" or to M2.
- **SC-009**: 100% of attempts to unpublish a parking with future bookings are refused.

## Assumptions

- Users and roles come from the shared core (001): only users with the Parking Owner role use M1; the
  "Mes parkings" entry replaces the current owner placeholder page. Administrators get no access to
  parkings in this feature.
- Opening hours follow clarification Q4 (FR-025); exceptional closures on given dates (e.g. holidays)
  and several periods per day are not in this feature (confirmed by Med).
- Codes of generated spaces follow the mockup: zone letter then a two-digit number (A01, A02…); the
  Owner can change them. Zone letters are unique in the whole parking (A, B on one level, C, D on the
  next), so generated codes don't repeat across levels (plan D2, confirmed by Med).
- Angles offered for auto-fill: 90°, 60°, 45° and 0° (parallel).
- Rates are not part of M1 (clarification Q1): M3 (Paiement & Tarification) owns them and will set base
  rates per parking and space type. Mockup 5's "Tarif horaire" field is dropped (design.md).
- Out-of-service spaces stay on the layout and in the counts; M2 will not offer them for booking.
  Added by M2 (004-reservations, FR-022a, Med, P-0096): marking a space out of service is refused while
  it has future bookings, with a message listing them; the Owner cancels them first from M2's day view.
- "Tablet" means a width of at least 768 px; below that the builder is view-only.
- Until M2 exists, no space has future bookings, so every space can be deleted.
- Not in this feature: AI detection of spaces from a photo (feature 003; mockup 5's "ASSISTANT" panel
  and AI suggestion belong to it). Constitution IV's AI feature for M1 is delivered by 003.
- Not in this feature (confirmed by Med, 2026-12-09): restoring an archived parking.
