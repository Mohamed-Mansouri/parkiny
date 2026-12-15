# Feature Specification: M2 Réservations (search, booking, QR check-in)

**Feature Branch**: `004-reservations`

**Created**: 2026-12-15

**Status**: Draft

**Owner**: Baha Eddine Trabelsi (M2, see [OWNER.md](OWNER.md))

**Input**: User description (Med, P-0092): "A Driver searches published parkings on the Leaflet map and in
a list: by place/position, date, start and end time. Results show free spaces for that slot, distance and
opening hours. The Driver opens a parking, sees its levels read-only (the M1 phone/driver view) with free
and taken spaces for the chosen slot, and books one specific space (choosing one of their vehicles), or
lets Parkiny pick one. Booking rules: inside opening hours (including after-midnight periods); no overlap
on the same space; a vehicle can't have two overlapping bookings; booking only on published, non-archived
parkings; start in the future. "Mes réservations": upcoming, current, past. The Driver cancels an upcoming
booking (ConfirmDialog). Check-in: each booking has a QR code; the Owner (or a scan page) marks arrival.
The Owner sees the bookings of their parkings per day. M2 provides M1 the real "future bookings" check
(unpublish/archive/delete, and spaces that can't be deleted). Prices and payment are M3, not in this spec:
show "price: set by M3" placeholders only. AI feature (a separate later feature, not in this spec):
recommend the best parking/slot from predicted availability."

## Context

- M2 owns search, booking and check-in (constitution I). It reads parkings, levels, spaces, opening hours
  and publication state **through M1's services**, and the Driver's vehicles **through the shared core**;
  it never writes to their data.
- The UI follows `specs/design/design.md` (colors, fonts, `ConfirmDialog`, layout, 1536 × 730 target,
  usable down to 360 px) and is in French (default) and English, with all text from the resource files;
  the API returns codes, never UI text (constitution III).
- Free spaces are green and taken spaces grey, as on the landing mockup (`1-Landing.png`); the space
  booked or chosen by the Driver uses the primary color ("réservé").
- M2's AI feature (constitution IV) is a **separate later feature**: recommending the best parking and
  slot from predicted availability. It is not in this spec; this spec's search and booking are its
  non-AI fallback. It will be feature 007 (`007-reservation-ai`, after 004; Med, P-0099).
- Prices and payment belong to M3. Wherever a price would appear (search results, parking page, booking
  summary, "Mes réservations"), M2 shows only a placeholder line: « Prix : fixé par M3 » / "Price: set by
  M3". A booking is confirmed without payment in this feature.

## Clarifications

### Session 2026-12-15

- Q: When can a booking be checked in, and what happens if the driver never arrives? (FR-020) → A: Option
  A (Med, P-0093): check-in from 15 minutes before the start until the end. With no check-in by the end,
  the booking shows « Non présenté » / "No-show". The space stays booked for the whole slot.
- Q: Are the spec's defaults right (Tunisia time with the server clock, 15-minute steps, no address
  search, straight-line distance, any vehicle on any space, free cancelling)? → A: Yes (Med, P-0093),
  except for accessible spaces: booking a PMR space asks the Driver to tick « J'ai une carte de
  stationnement PMR » / "I have an accessible parking permit", recorded on the booking; « Choisir pour moi »
  never picks a PMR space unless the Driver asked for one. Electric spaces stay open to all vehicles.
- Q: Who is allowed to mark a driver's arrival? (FR-018) → A: Option A (Med, P-0094): only the parking's
  Owner, signed in, from a « Scanner » page in their menu, by camera or typed code. The camera scan uses a
  small QR library served locally from the app (like Leaflet, no CDN); when the camera is unavailable or
  not allowed, the typed code always works.
- Q: How does the Driver ask « Choisir pour moi » for a PMR space? → A: A « Place PMR » toggle with the
  wheelchair symbol next to « Choisir pour moi » (Med, P-0094).
- Q: How far ahead can a Driver book, and how many bookings can they hold at the same time? → A: Option A
  (Med, P-0095): up to 30 days ahead, and at most 3 upcoming or current bookings per Driver. Also a
  booking lasts at most 24 hours; a longer stay needs several bookings, which count toward the limit of 3.
- Q: Can a parking's Owner cancel a Driver's upcoming booking? → A: Option B (Med, P-0096): yes, for
  upcoming bookings only, from the Owner's day view, after `ConfirmDialog` with a required short reason;
  the Driver sees « Annulée par le propriétaire » / "Cancelled by the owner" and the reason in « Mes
  réservations ». Also, in the M1 builder, marking a space « Hors service » while it has future bookings
  is refused, with a message listing them (« 2 réservations à venir : annulez-les d'abord depuis la vue du
  jour »), using the same future-bookings check M2 provides.
- Q: Which parkings does a search return? → A: Option A with a radius selector (Med, P-0097): parkings
  within the chosen radius (2, 5 or 10 km; default 5 km) of the chosen place, nearest first, at most 20.
  The map shows the same set, and the list says when there are more.

### Coverage summary (clarify done, Med, P-0097)

| Category | Status |
|---|---|
| Functional scope and behavior | Resolved (Q2 check-in actors, Q4 Owner cancel, Q5 search results) |
| Domain and data model | Resolved (Q1 no-show, Q4 cancel reason, PMR card box) |
| Interaction and UX flow | Resolved (« Place PMR » toggle, radius selector, refusal messages) |
| Non-functional: performance | Clear (SC-001, SC-002) |
| Non-functional: security and privacy | Resolved (Q2: Owner only, signed in; QR reader served locally) |
| Integration and dependencies | Clear (M1 `IParkingDirectory` / `IFutureBookings`, shared core vehicles) |
| Edge cases and failure handling | Resolved (Q1 no-show, Q3 limits, Q4 out of service) |
| Constraints and tradeoffs | Resolved (Q3: 30 days, 3 bookings, 24 h) |
| Terminology | Clear (upcoming / current / past, no-show, future booking) |
| Completion signals | Clear (SC-001–SC-008) |
| Misc / placeholders | Clear (no marker left) |

Deferred to the plan: how double bookings are prevented in the database, the QR library and token, how
M1 calls the future-bookings check, and how Tunisia time is stored. Decided by Med in the plan (P-0098,
plan.md D1–D7). One of them changes this spec: a slot has an explicit end date, and an end equal to the
start is refused (D6).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Find a parking for a time slot (Priority: P1)

A Driver chooses a date, a start time and an end time, and a place: their current position (if the
browser allows it) or a point they pick on the map. Parkiny shows the published parkings that are open for
the whole slot, both as pins on the map and as a list, each with its number of free spaces for that slot,
its distance from the chosen place and its opening hours. The list is sorted by distance.

**Why this priority**: Nothing can be booked before a parking is found; search is the entry point of M2.

**Independent Test**: With two published parkings (one open for the slot, one closed then), a draft and an
archived parking, search a slot near them: only the open published parking is listed and pinned, with the
right free-space count and distance.

**Acceptance Scenarios**:

1. **Given** a signed-in Driver, **When** they choose a date, start and end time, a place and a radius
   (2, 5 or 10 km, default 5) and search, **Then** they see the published, non-archived parkings within
   that radius that are open for the whole slot, at most 20, on the map and in a list sorted by distance, each with its free spaces for the slot, distance and opening hours, and the
   price placeholder.
2. **Given** a parking with 10 in-service spaces of which 3 are booked for an overlapping slot, **When**
   the Driver searches that slot, **Then** the parking shows 7 free spaces.
3. **Given** a parking open 18:00–02:00 on Fridays, **When** the Driver searches Friday 23:00 to Saturday
   01:30, **Then** the parking is listed; **When** they search Friday 01:00–03:00, **Then** it is not.
4. **Given** drafts and archived parkings, **When** the Driver searches, **Then** they never appear.
5. **Given** a parking open for the slot but with no free space, **When** the Driver searches, **Then**
   it is listed after the others as « Complet » / "Full", and can't be booked.
6. **Given** a slot whose start is in the past, or whose end is not after its start, **When** the Driver
   searches, **Then** the search is refused with a message naming the problem.
7. **Given** the Driver refuses the browser's position, **Then** they can still pick a place on the map
   and search.
8. **Given** the map can't load, **Then** the list still works with the last chosen place, or sorted by
   name when there is none.

---

### User Story 2 - Book a space (Priority: P1)

From a search result the Driver opens the parking. They see its levels read-only (the M1 driver view),
with each space shown free or taken for the chosen slot. They choose one of their vehicles and either
click a free space and book it, or press « Choisir pour moi » and let Parkiny pick a free space. A summary
(parking, level, space code, vehicle, date and times, price placeholder) asks for confirmation; once
confirmed the booking exists, gets its QR code and appears in "Mes réservations".

**Why this priority**: Booking is M2's core value; with US1 it is the MVP.

**Independent Test**: Book a free space for a slot; then a second Driver searching the same slot sees one
free space fewer and that space taken, and can't book it.

**Acceptance Scenarios**:

1. **Given** a Driver with at least one vehicle on a published parking's page for a slot, **When** they
   pick a free space and a vehicle and confirm, **Then** the booking is saved, the space shows as theirs,
   and a confirmation shows the booking with its QR code.
2. **Given** the same page, **When** the Driver uses « Choisir pour moi » and confirms, **Then** Parkiny
   books one free, in-service space for that slot and the summary names it before confirmation.
3. **Given** a space already booked for an overlapping slot, **Then** it is shown taken and can't be
   chosen; **When** two Drivers confirm the same free space at the same moment, **Then** only one booking
   is saved and the other Driver is told the space was just taken and can choose another.
4. **Given** a vehicle that already has a booking overlapping the slot (any parking), **When** the Driver
   tries to book with it, **Then** the booking is refused with a message saying so.
5. **Given** a slot not fully inside one opening period (or a closed day), **When** the Driver tries to
   book, **Then** it is refused.
6. **Given** a slot that starts in the past, **When** the Driver tries to book, **Then** it is refused.
7. **Given** a parking that became a draft or archived after the search, **When** the Driver tries to
   book, **Then** it is refused with a message that the parking is no longer available.
8. **Given** a Driver with no vehicle, **When** they open a parking to book, **Then** they are told to add
   a vehicle first, with a link to their vehicles page.
9. **Given** out-of-service spaces, **Then** they are shown as unavailable and are never booked, by hand or
   by « Choisir pour moi ».
10. **Given** a phone (below 768 px), **Then** the level view is the M1 read-only view (one finger drags,
    two fingers pinch) and spaces can be chosen with a tap.
11. **Given** a free PMR space, **When** the Driver chooses it, **Then** the summary shows the unticked box
    « J'ai une carte de stationnement PMR » and confirming is possible only once it is ticked; the booking
    records it. The server refuses a PMR booking without it.
12. **Given** free PMR and standard spaces, **When** the Driver uses « Choisir pour moi » without asking
    for a PMR space, **Then** a non-PMR space is picked; with only PMR spaces free, Parkiny says no space
    fits and offers to choose a PMR space with the card box. **When** they ask for a PMR space (the
    « Place PMR » toggle, with the wheelchair symbol, next to « Choisir pour moi »), **Then** a PMR space is picked and the card box is
    shown as in scenario 11.
13. **Given** a free electric space, **Then** any vehicle can book it, with no extra step.
14. **Given** a slot starting more than 30 days from now, or lasting more than 24 hours, **When** the
    Driver searches or books, **Then** it is refused with a message naming the limit.
15. **Given** a Driver with 3 upcoming or current bookings, **When** they try to book again, **Then** it is
    refused with a message that they already hold 3 bookings; once one ends or is cancelled they can book
    again. Cancelled, ended and no-show bookings don't count.

---

### User Story 3 - "Mes réservations" and cancelling (Priority: P2)

The Driver opens « Mes réservations » and sees their bookings in three groups: upcoming (not started),
current (started, not ended) and past (ended or cancelled). Each booking shows parking, address, level,
space code, vehicle plate, date and times, status and the price placeholder, and opens its QR code. The
Driver cancels an upcoming booking after a `ConfirmDialog`; the space is free again for that slot.

**Why this priority**: Drivers must see and manage what they booked, but booking itself comes first.

**Independent Test**: Create one upcoming, one current and one past booking; the page shows each in its
group; cancelling the upcoming one after confirming moves it to past as « Annulée » and frees the space.

**Acceptance Scenarios**:

1. **Given** a Driver with bookings, **When** they open « Mes réservations », **Then** upcoming bookings
   are listed soonest first, current ones next to them, and past ones most recent first.
2. **Given** an upcoming booking, **When** the Driver chooses « Annuler la réservation », **Then**
   `ConfirmDialog` asks « Annuler la réservation de la place **A12** ? » naming the parking and times, with
   a red « Annuler la réservation » button and an outlined « Retour »; confirming cancels it, the space is
   free again for that slot, and the booking shows in past as « Annulée ».
3. **Given** a current or past booking, **Then** it has no cancel action, and a cancel request is refused
   by the server.
4. **Given** a booking of another Driver, **Then** the Driver can neither see nor cancel it.
5. **Given** a Driver with no booking, **Then** the page says so with a link to search.

---

### User Story 4 - QR check-in (Priority: P2)

Each booking has a QR code that the Driver shows on arrival. The parking's Owner, signed in, opens the
« Scanner » page from their menu, scans the code with the device camera (or types the short code printed
under the QR), sees the booking (space, plate, times) and marks the arrival. Nobody else can check a
booking in: there is no driver self check-in and no scan page without an account. The booking then shows « Arrivé » / "Checked in" for the
Driver and the Owner.

**Why this priority**: Check-in closes the booking loop on site; it needs bookings to exist first.

**Independent Test**: Book a slot, then, as the parking's Owner, scan or type the booking's code during
the slot and mark arrival: the booking shows checked in on both sides; the same code scanned by another
Owner is refused.

**Acceptance Scenarios**:

1. **Given** a booking, **When** the Driver opens it, **Then** its QR code and its short code are shown,
   large enough to scan from a phone screen.
2. **Given** the Owner of the booking's parking on the scan page, **When** they scan the code within the
   check-in window, **Then** they see the booking's space, plate and times and can mark the arrival; the
   booking becomes checked in with the time of arrival.
3. **Given** an Owner of another parking, **When** they scan the code, **Then** it is refused and no
   booking detail is shown.
4. **Given** a cancelled booking, or one already checked in, **When** it is scanned, **Then** the page
   says so and nothing changes.
5. **Given** the camera is unavailable, refused, or the QR code can't be read, **Then** the Owner can
   always type the short code instead, with the same result.
6. **Given** a booking scanned more than 15 minutes before its start, or after its end, **Then** the page
   shows its times and says check-in is not open (too early) or closed (ended), and nothing changes.
7. **Given** a booking with no check-in when its end passes, **Then** it shows « Non présenté » /
   "No-show" for the Driver (in past) and the Owner; its space stayed booked for the whole slot.

---

### User Story 5 - Owner's bookings per day (Priority: P3)

A Parking Owner opens « Réservations » for a day and sees the bookings of their parkings for that day
(any booking overlapping the day), grouped by parking: times, level and space code, vehicle plate, Driver
name and status (upcoming, current, checked in, ended, no-show, cancelled). They can filter by parking and move to
the previous or next day, mark an arrival from there too, and cancel an upcoming booking with a short
reason (for example a broken barrier).

**Why this priority**: Useful for running a parking, but drivers can book without it.

**Independent Test**: With bookings on two of an Owner's parkings and one on another Owner's parking,
the day view lists only the first two, grouped by parking; the other Owner sees only theirs.

**Acceptance Scenarios**:

1. **Given** an Owner with bookings today, **When** they open the page, **Then** today's bookings of
   their non-archived parkings are listed by parking and start time.
2. **Given** a booking from 23:00 to 01:30, **Then** it is listed on both days.
3. **Given** another Owner's bookings, **Then** they are never shown.
4. **Given** a day without bookings, **Then** the page says so.
5. **Given** an upcoming booking in the day view, **When** the Owner chooses « Annuler », **Then**
   `ConfirmDialog` names the space and times and asks for a short reason (required); confirming cancels
   the booking and frees the space, and the Driver sees « Annulée par le propriétaire » / "Cancelled by
   the owner" with the reason in « Mes réservations ».
6. **Given** a current or past booking, **Then** the Owner has no cancel action and the server refuses it;
   an Owner can't cancel bookings of another Owner's parking.

---

### User Story 6 - Real "future bookings" check for M1 (Priority: P2)

M1 already asks M2, through a check that always answers "no future bookings" until M2 exists, before
unpublishing or deleting a parking and before deleting spaces (directly, with a zone or level, or by
regenerating a zone). M2 now answers for real, and M1 also uses the check before marking a space « Hors
service » (Med, P-0096).

**Why this priority**: Without it, an Owner could remove a parking or space that Drivers have booked.

**Independent Test**: Book a space, then as its Owner try to delete that space, its zone, its level,
regenerate its zone and unpublish the parking: each is refused; after the booking is cancelled (or has
ended) each is allowed.

**Acceptance Scenarios**:

1. **Given** a space with a future booking, **When** the Owner deletes it (directly, by zone, by level or
   by regenerating its zone), **Then** M1 refuses, naming the space(s).
2. **Given** a published parking with a future booking, **When** the Owner unpublishes it, **Then** M1
   refuses.
3. **Given** only cancelled or ended bookings, **Then** these actions are allowed again.
4. **Given** a current booking (started, not ended), **Then** it counts as a future booking.
5. **Given** a space with 2 future bookings, **When** the Owner marks it « Hors service » in the builder,
   **Then** it is refused with « 2 réservations à venir : annulez-les d'abord depuis la vue du jour »
   listing them (dates, times); once they are cancelled (FR-021a) or ended, it is allowed.

---

### Edge Cases

- **Slot across midnight**: allowed when one opening period covers it entirely (e.g. 18:00–02:00);
  "open 24/7" covers any slot.
- **Two opening periods back to back** (e.g. Monday until 24:00 and Tuesday from 00:00): a slot across
  them is allowed only if the periods join without a gap.
- **Owner changes opening hours** after bookings exist: existing bookings are kept; new bookings follow
  the new hours. The Owner's day view shows them, and the Owner can cancel them with a reason (FR-021a).
- **Owner sets a space out of service**: refused while the space has future bookings (FR-022a); the Owner
  first cancels them from the day view.
- **Parking unpublished or archived after a search**: booking is refused (FR-012); M1 already refuses
  unpublishing with future bookings, so existing bookings are never orphaned.
- **Vehicle deleted** by the Driver while it has an upcoming booking: the booking keeps the plate as it
  was when booked.
- **Driver suspended**: can't search, book, cancel or be checked in (shared core rules); their bookings stay
  visible to the Owner.
- **Booking ends while the page is open**: groups in "Mes réservations" update on reload; an action on a
  booking that changed state (e.g. cancel after it started) is refused by the server.
- **Concurrent bookings** of the same space or with the same vehicle: exactly one wins (FR-010, FR-011);
  a Driver sending a 4th booking at the same time as a 3rd gets at most 3 (FR-009a).
- **Stay longer than 24 hours** (e.g. a weekend): the Driver makes back-to-back bookings, each at most 24 h,
  within the limit of 3; nothing links them.
- **Search with many parkings**: only the 20 nearest within the radius are shown, on the map and in the
  list, and the list says there are more (choose a smaller radius or another place).
- **No parking in the radius**: the list says so and suggests a larger radius or another place.
- **Only PMR spaces left**: « Choisir pour moi » without « Place PMR » finds no space and says so; the
  Driver can still choose a PMR space by hand with the card box.
- **No-show**: a booking without check-in shows « Non présenté » once it ends; it still counted as taken
  for its whole slot and is no longer a future booking for M1.
- **Time zone**: all times are Tunisia local time; the Driver's device clock is not trusted for "start in
  the future".

## Requirements *(mandatory)*

### Functional Requirements

**Search (US1)**

- **FR-001**: Drivers MUST be able to search parkings by start date and time, end date and time (the
  end date follows the start date and moves to the next day when the end time is earlier; an end equal
  to the start is refused), a place (their
  current position, if the browser allows it, or a point picked on the map) and a radius of 2, 5 or
  10 km (default 5 km).
- **FR-002**: Search results MUST contain only published, non-archived parkings whose opening hours
  cover the whole slot (FR-013), within the radius of the place, nearest first and at most 20, shown both
  as map pins and as a list (the same set). When more parkings match, the list MUST say so.
- **FR-003**: Each result MUST show the parking's name, address, number of free spaces for the slot,
  distance from the place, opening hours and the M3 price placeholder. Parkings with no free space MUST
  be shown as « Complet » after the others and MUST NOT be bookable.
- **FR-004**: A space is **free for a slot** when it is in service and no active booking (not cancelled)
  on it overlaps the slot. Out-of-service spaces are never free.
- **FR-005**: Choosing a result on the map or in the list MUST open the parking's booking page for the
  same slot.

**Booking (US2)**

- **FR-006**: The booking page MUST show the parking's levels with the M1 read-only driver view, each
  space marked free, taken or unavailable for the slot, the Driver's own choice in the primary color.
- **FR-007**: Drivers MUST be able to book one free space for the slot with one of their own vehicles,
  either by choosing the space or with « Choisir pour moi », after a summary they confirm.
- **FR-007a**: Booking a PMR space MUST require the Driver to tick « J'ai une carte de stationnement PMR »
  / "I have an accessible parking permit" in the summary; the booking records it, and the server refuses a PMR
  booking without it. Electric spaces MUST be bookable by any vehicle with no extra step.
- **FR-008**: « Choisir pour moi » MUST pick a free, in-service space for the slot, and name it in the
  summary before confirmation. It MUST NOT pick a PMR space unless the Driver asked for one (the
  « Place PMR » toggle with the wheelchair symbol, next to « Choisir pour moi »); then it picks a PMR
  space and FR-007a applies.
- **FR-009**: A booking MUST start in the future (server time), at most 30 days from now, end after it
  starts (an end equal to the start is refused), and last at most 24 hours; a 24-hour booking is entered
  with an explicit end date (Med, P-0098). Search MUST apply the same limits to the slot.
- **FR-009a**: A Driver MUST NOT hold more than 3 upcoming or current bookings (not cancelled, not ended)
  at once, across all parkings and vehicles, even when requested at the same time. A stay longer than
  24 hours needs several bookings, each counting toward this limit.
- **FR-010**: Two active bookings MUST NOT overlap on the same space, even when requested at the same time.
- **FR-011**: A vehicle MUST NOT have two overlapping active bookings, in any parking.
- **FR-012**: Bookings MUST be accepted only on published, non-archived parkings.
- **FR-013**: A booking MUST lie entirely inside one opening period of the parking, including periods
  that end after midnight, or the parking MUST be open 24/7.
- **FR-014**: Each booking MUST get a unique, non-guessable code, shown as a QR code and as a short
  typed code.
- **FR-015**: A refused booking MUST say why (space taken, vehicle already booked, outside opening hours,
  start in the past, too far ahead, too long, 3 bookings already held, parking no longer available), using a code from the API and localized text.

**Mes réservations (US3)**

- **FR-016**: Drivers MUST see only their own bookings, grouped as upcoming, current and past (ended or
  cancelled), with parking, address, level, space code, plate, date, times, status and the price
  placeholder.
- **FR-017**: Drivers MUST be able to cancel their own upcoming bookings, after `ConfirmDialog`;
  cancelling a current or past booking MUST be refused. A cancelled booking frees its space immediately.
  A booking cancelled by the Owner MUST show « Annulée par le propriétaire » / "Cancelled by the owner"
  and the Owner's reason (FR-021a).

**Check-in (US4)**

- **FR-018**: Only the Owner of a booking's parking, signed in, MUST be able to find the booking on the
  « Scanner » page, by scanning its QR code with the camera or typing its short code, and mark the
  arrival. The typed code MUST always work, whether or not a camera is available or allowed. The QR
  reader MUST run in the browser from files served by Parkiny itself (no outside service).
- **FR-019**: A booking MUST be checked in at most once; cancelled bookings MUST NOT be checked in.
- **FR-020**: Check-in MUST be allowed only from 15 minutes before the booking's start until its end
  (server time). A booking not checked in by its end MUST show « Non présenté » / "No-show" to the Driver
  and the Owner; its space stays booked for the whole slot (it is not freed early).

**Owner day view (US5)**

- **FR-021**: Owners MUST see, for a chosen day, the bookings of their own parkings that overlap that day,
  grouped by parking, with times, level, space code, plate, Driver name and status, and filter by parking.
- **FR-021a**: Owners MUST be able to cancel an upcoming booking of their own parkings from the day view,
  after `ConfirmDialog` with a required short reason; the booking records who cancelled it and the
  reason, and frees its space. Current and past bookings MUST NOT be cancelled by the Owner.

**M1 check (US6)**

- **FR-022**: M2 MUST tell M1, for a parking or a set of spaces, which have **future bookings**: active
  (not cancelled) bookings whose end is after now. M1's unpublish, delete and space-deletion rules use
  this answer.
- **FR-022a**: In the M1 builder, marking a space « Hors service » MUST be refused while it has future
  bookings, with a message giving their number and listing them (« 2 réservations à venir : annulez-les
  d'abord depuis la vue du jour »), using the FR-022 check (Med, P-0096).

**Cross-cutting**

- **FR-023**: Every M2 action MUST be authorized on the server: search and booking for Drivers, check-in
  and day view for the parking's Owner, using authorization policies (so suspended users are refused).
- **FR-024**: All M2 UI text MUST come from the French and English resource files; the API returns codes.
- **FR-025**: All M2 pages MUST be usable from 360 px wide and look right at 1536 × 730.
- **FR-026**: The menu MUST get « Trouver une place » and « Mes réservations » in the Driver group and
  « Réservations » (day view) and « Scanner » in the Parking Owner group, with home shortcuts, once the
  pages exist (design.md, Layout).

### Key Entities

- **Booking** (owned by M2): the Driver, the vehicle (and its plate at booking time), the parking, level
  and space, start and end (Tunisia local time), status (confirmed, checked in, cancelled; "upcoming",
  "current", "ended" and "no-show" follow from the times and the check-in), the check-in code, whether the
  Driver ticked the PMR card box (PMR spaces), when it was created, cancelled or checked in, who
  checked it in, and who cancelled it (Driver or Owner) with the Owner's reason.
- **Parking, Level, Space, Opening hours** (owned by M1, read only through M1's services): publication
  state, location, opening periods, space codes, types and in-service state.
- **Vehicle, User** (shared core, read only): the Driver's vehicles and display name.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A Driver goes from opening « Trouver une place » to a confirmed booking in under 1 minute
  and at most 5 actions, with or without choosing the space themselves.
- **SC-002**: Search results for a slot appear within 2 seconds with 50 published parkings.
- **SC-003**: In a test of 20 simultaneous requests for the same space and slot, exactly one booking is
  saved; the same for one vehicle on different spaces.
- **SC-004**: 100% of booking attempts that break a rule (outside opening hours, past start, more than
  30 days ahead, longer than 24 hours, a 4th booking held, draft or archived parking, overlapping space,
  overlapping vehicle) are refused with the matching message.
- **SC-005**: The Owner checks a Driver in within 10 seconds of the QR code being shown.
- **SC-006**: 100% of M1 attempts to delete a booked space, mark it « Hors service », or unpublish a
  parking with future bookings are refused, and allowed again once those bookings are cancelled or ended.
  Known limit (Med, P-0099): an unpublish racing with a new booking on the same parking at the same
  moment is not locked and could let one through (research.md R1, plan.md D7).
- **SC-007**: No Driver or Owner can see or change another person's bookings (checked for every
  endpoint by the authorization tests).
- **SC-008**: Every M2 page has the same text keys in French and English, and works at 360 px with no
  horizontal scroll.

## Assumptions

- Times are in Tunisia local time; the server's clock decides "now".
- Slot times use 15-minute steps; a booking lasts at most 24 hours and starts at most 30 days ahead
  (Med, P-0095); there is no minimum duration beyond one 15-minute step.
- "Place" means the Driver's position or a point picked on the map; there is no address search
  (no geocoding), as in M1.
- Distance is the straight-line distance from the place.
- A Driver may hold several bookings at the same time with different vehicles, up to 3 upcoming or
  current bookings in all (Med, P-0095).
- Any vehicle type (Car, Motorcycle, Van) may book any in-service space; spaces have no size in M1.
  PMR spaces need the card box (FR-007a); electric spaces are open to all (Med, P-0093). The card itself
  is not checked by Parkiny.
- Cancelling is free in this feature; refunds and fees, like prices, are M3.
- Out of scope: payment and prices (M3), reviews and complaints (M4), the AI recommendation (later M2
  feature), changing a booking's times (cancel and book again), check-out, notifications by email or SMS,
  and booking for someone else.
- Depends on: M1's parking, level, space and opening-hours data and its existing "future bookings" hook;
  the shared core's users, roles, vehicles and `ConfirmDialog`; the Leaflet map already used by M1; a
  small QR reading library served locally with the app, like Leaflet (Med, P-0094).
