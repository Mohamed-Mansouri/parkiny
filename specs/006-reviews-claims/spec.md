# Feature Specification: M4 Reviews & Complaints (Avis & Réclamations)

**Feature Branch**: `006-reviews-claims`

**Created**: 2026-12-18

**Status**: Draft

**Owner**: Alae Yakoubi (M4 Avis & Réclamations)

**Input**: User description (Med, P-0164): reviews and complaints, no AI (the AI analysis of reviews is feature 009,
later). A Driver reviews a booking once it has ended and was checked in (not no-shows, cancelled or expired):
1 to 5 stars and an optional comment of at most 500 characters, one review per booking, editable and deletable by
its author, shown as first name + initial of the last name (never e-mail or plate). The Owner of the parking
posts one public, editable reply per review and cannot edit or delete reviews. Each parking shows its average
rating and review count (exposed to M2 through an M4 interface, `IReviewsDirectory`) in M2's search results and
parking page, with an « Avis » section (newest first, filter by stars) and « Pas encore d'avis » when empty. A
Driver files a complaint on one of their bookings (category Place occupée, Informations erronées, Sécurité,
Paiement, Autre; description; status Ouverte → En cours → Résolue / Rejetée); the Owner of that parking sees it
and replies with a message; the Admin sees all complaints and changes the status; complaints are private. The
Admin hides a review that breaks the rules (reason required, ConfirmDialog); hidden reviews leave the public list
and the average and the author sees « Masqué par l'administrateur ». Pages: « Mes avis » and « Mes
réclamations » (Driver), « Avis & réclamations » (Owner, per parking), an Admin moderation page; entry points
« Laisser un avis » on an ended booking and « Signaler un problème » on every booking in « Mes réservations ». A complaint of
category Paiement shows the booking's payment status, read-only, through M3's service; no refund comes from
complaints. Own schema `feedback` and own DbContext; modules talk only through interfaces; an interface that
returns the review texts of a parking is the extension point for feature 009. FR/EN, desktop-first, responsive at
360 px, per design.md.

## Clarifications

### Session 2026-12-18

- Q: Which of a Driver's bookings can a complaint be filed on? → A: Option A (Med, P-0167, the recommended one):
  any booking of the Driver, in any state; « Signaler un problème » shows on every booking card in « Mes
  réservations » (the ended booking stays the main entry point but is not the only one); no
  `not_complainable` error.

- Q: When the Administrator has hidden a review, can they put it back, and can its author still edit it? → A:
  Option A (Med, P-0168, the recommended one): the Administrator can restore it, and the reason is kept in the
  history; the author can delete a hidden review but not edit it; restoring puts it back in the list and the
  average (with its Owner reply). The extra « Voir ma réclamation » on a booking with an open complaint
  (Q1) is accepted.
- Q: After a Driver files a complaint, can the Driver write more messages on it? → A: Option A (Med, P-0169, the
  recommended one): yes, 1–1000 characters while the complaint is not closed, like the Owner and the
  Administrator: one conversation per complaint, oldest first, closed when Résolue or Rejetée.

## Context

- This is M4's feature (the AI part of M4 is 009). It adds a module and changes nothing in M1, M2 or M3 except
  small, listed interfaces and the places where M2's pages show a rating (see Assumptions and Review points).
- **Data ownership** (constitution I): M4 owns the schema `feedback` (reviews, review replies, complaints,
  complaint messages) and its own DbContext. It never reads or writes the tables of M1, M2 or M3. It reads
  bookings (who, parking, end time, check-in), parkings (name, Owner) and payment status only through
  services of those modules, and it gives M2 the ratings through `IReviewsDirectory`.
- **Who sees what**: reviews and their replies are public to every signed-in user; complaints are private to
  their Driver, the Owner of that booking's parking, and the Administrator. Every endpoint enforces this on the
  server by authorization policies (constitution II), never `IsInRole`, with the CSRF header on writes.
- UI follows `specs/design/design.md`; text in FR (default) and EN from the resource files, the API returns
  codes (constitution III). Dates follow the existing conventions (Tunisia time).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A Driver reviews a finished booking (Priority: P1)

A Driver whose booking has ended after a check-in sees « Laisser un avis » on it in « Mes réservations »,
chooses 1 to 5 stars, optionally types a comment, and sends. The review appears in « Mes avis », where the
Driver can edit or delete it. Nobody else can change it.

**Why this priority**: reviews are the base of the feature; ratings, replies and moderation all need them.

**Independent Test**: seed bookings in each state; review the ended and checked-in one; try the others, a
second review, and another Driver's booking; edit and delete.

**Acceptance Scenarios**:

1. **Given** an Ended booking that was checked in, **When** its Driver sends 4 stars and « Très bien », **Then**
   the review is stored once, shown in « Mes avis », and « Laisser un avis » is replaced by « Modifier mon avis »
   on the booking.
2. **Given** a booking that is Upcoming, Current, CheckedIn, NoShow, Cancelled, AwaitingPayment or Expired,
   **When** a review is attempted, **Then** it is refused (`409 not_reviewable`) and nothing is stored.
3. **Given** a booking that already has a review, **When** a second one is sent, **Then** it is refused
   (`409 already_reviewed`).
4. **Given** a review, **When** its author edits the stars or comment, **Then** the new values replace the old
   (a comment may be emptied; stars stay 1–5); **When** the author deletes it (with a ConfirmDialog), **Then**
   it disappears, with its Owner reply, and the booking can be reviewed again.
5. **Given** a comment of 501 characters or stars outside 1–5, **Then** `400` with a field error code and
   nothing is stored.
6. **Given** another Driver, **When** they try to create, edit or delete a review of a booking that is not theirs,
   **Then** it looks as if the booking did not exist (`404`); a caller who is not a Driver (an Owner or an
   Administrator without the Driver role) is refused with `403` by the policy; a suspended Driver is refused with
   `403`; an anonymous caller gets `401`.
7. **Given** a public review, **Then** its author is shown as first name + initial of the last name (e.g.
   « Sami B. »), never the e-mail, the plate or the booking.

---

### User Story 2 - Ratings and the « Avis » section in the app (Priority: P1)

A Driver searching for a parking sees each result's average rating (stars, one decimal) and number of reviews;
on the parking page an « Avis » section lists the reviews newest first, with a filter by number of stars. A
parking with no review shows « Pas encore d'avis ».

**Why this priority**: it is what makes reviews useful to the people who book.

**Independent Test**: seed reviews (including a hidden one) for two parkings; check the averages, counts, order
and filter in the API, in `IReviewsDirectory`, and in M2's search results and parking page.

**Acceptance Scenarios**:

1. **Given** a parking with reviews of 5, 4 and 3 stars, **Then** its average is 4.0 and its count 3, shown in the
   search result and on the parking page; **Given** a hidden review among them, **Then** it is in neither the
   average nor the count nor the list.
2. **Given** a parking with no visible review, **Then** the page shows « Pas encore d'avis » and no average.
3. **Given** the « Avis » section, **Then** reviews are newest first (by creation date; an edited review keeps its
   place and shows « modifié »), each with stars, comment (if any), date, author as in US1.7 and the Owner's
   reply when there is one; choosing « 4 étoiles » shows only the 4-star reviews, and the count shown stays the
   parking's total.
4. **Given** M2's search results, **Then** each parking shows its rating from `IReviewsDirectory` in one call for
   all the parkings on the page (not one call per parking).
5. **Given** `IReviewsDirectory` is down or errors, **Then** M2's pages still work without the rating.

---

### User Story 3 - The Owner replies publicly (Priority: P2)

The Owner opens « Avis & réclamations » for a parking, reads its reviews, and posts one public reply to a
review. The reply is shown under the review to everyone, and the Owner can edit it. The Owner cannot edit or
delete reviews.

**Why this priority**: gives Owners a voice; small once US1 exists.

**Independent Test**: reply, edit the reply, and try to reply on another Owner's parking, to a hidden review, and
to edit the review itself.

**Acceptance Scenarios**:

1. **Given** a visible review of the Owner's parking, **When** the Owner posts « Merci ! » (1–500 characters),
   **Then** it is stored as the review's one reply and shown publicly with the Owner's name and date; **When** the
   Owner posts again, **Then** the reply is edited (still one) and marked « modifié ».
2. **Given** a review of a parking that is not the caller's (or an archived one), **Then** `404`; for a Driver or
   Administrator **Then** `403` on the reply endpoints; a suspended Owner `403`; anonymous `401`.
3. **Given** a hidden review, **Then** the Owner cannot reply to it (`409 review_hidden`), and its existing reply
   is hidden with it.
4. **Given** any Owner, **Then** there is no endpoint to edit or delete a review.

---

### User Story 4 - Complaints (réclamations) (Priority: P2)

A Driver presses « Signaler un problème » on one of their bookings, chooses a category (Place occupée,
Informations erronées, Sécurité, Paiement, Autre), describes the problem, and sends. The complaint is Ouverte. The
Owner of that parking sees it in « Avis & réclamations » and replies with a message; the Driver reads the
replies and can answer in « Mes réclamations » (one conversation per complaint, oldest first, until it is
closed). The Administrator sees every complaint, can write in it, and moves its status: En cours, then Résolue or
Rejetée. For a complaint of category Paiement, the booking's payment status (read-only) is shown.

**Why this priority**: the second half of M4; independent of reviews.

**Independent Test**: file complaints in each category on own and other bookings; reply as the Owner; change
status as the Admin, including forbidden transitions; check who can read each complaint; check the payment
status line.

**Acceptance Scenarios**:

1. **Given** a booking of the Driver, **When** the Driver sends category + description (10–1000 characters),
   **Then** a complaint is stored as Ouverte, linked to the booking and its parking, and shown in « Mes
   réclamations ».
2. **Given** a complaint, **Then** only its Driver, the Owner of its parking and the Administrator can read it;
   any other caller gets `404` and a list never includes complaints the caller may not read.
3. **Given** a complaint of the Owner's parking, **When** the Owner sends a message (1–1000 characters), **Then**
   it is added to the complaint and shown to the Driver and the Administrator; the Owner cannot change the
   status. A closed complaint (Résolue or Rejetée) accepts no new message from anyone (`409 complaint_closed`).
3a. **Given** a complaint that is not closed, **When** its Driver sends a message (1–1000 characters), **Then** it
   is added to the same conversation and shown to the Owner of the parking and the Administrator; **When** the
   Administrator sends one, **Then** the Driver and the Owner see it. The conversation lists the messages oldest
   first, each with the author's role (Conducteur, Propriétaire, Administrateur), display name and date. A Driver
   cannot write in another Driver's complaint, nor an Owner in another parking's (`404`).
4. **Given** the Administrator, **When** the status is changed, **Then** only these transitions are accepted:
   Ouverte → En cours or Rejetée; En cours → Résolue or Rejetée; anything else (including leaving Résolue or
   Rejetée, or staying on the same status) is refused (`409 invalid_transition`) and the status is unchanged.
5. **Given** a complaint of category Paiement, **Then** its page for the Driver, the Owner and the Administrator
   shows the booking's payment status (« Payé », « Remboursement en cours », « Remboursé » or « Non payé »), read from M3's
   service; if M3 cannot answer, the line says « Statut indisponible » and the complaint still works. No refund or
   payment change is possible from a complaint.
6. **Given** a Driver who already has an open (not closed) complaint on the same booking, **Then** a new one is
   refused (`409 complaint_open`), to avoid duplicates.
7. **Given** any booking of the Driver, in any state (Upcoming, Current, CheckedIn, Ended, NoShow, Cancelled,
   AwaitingPayment or Expired), **When** the Driver files a complaint, **Then** it is accepted; there is no
   state check. A booking that is not the Driver's looks as if it did not exist (`404`).

---

### User Story 5 - The Administrator moderates reviews (Priority: P3)

On the moderation page the Administrator sees all reviews (newest first, filter by parking and by hidden or
visible), and hides one that breaks the rules by giving a reason in a ConfirmDialog. The review leaves the
public list and the average. Its author sees « Masqué par l'administrateur » (with the reason) in « Mes avis ».

**Why this priority**: required safeguard, but only useful once reviews exist.

**Independent Test**: hide a review with and without a reason; check the public list, the average and the
author's page; try as a non-Admin.

**Acceptance Scenarios**:

1. **Given** a visible review, **When** the Administrator hides it with a reason of 5–300 characters and
   confirms, **Then** it is hidden, with the reason, date and the Administrator's id stored; it no longer
   counts in the average, the count or the public list.
2. **Given** no reason (or a too short one), **Then** `400` and the review stays visible.
2a. **Given** a review that is already hidden, **When** the Administrator hides it again, **Then** it is refused
   (`409 already_hidden`) and no history entry is added.
3. **Given** a hidden review, **Then** its author sees « Masqué par l'administrateur » and the reason in « Mes
   avis », and can delete it but not edit it (`409 review_hidden`).
3a. **Given** a hidden review, **When** the Administrator restores it (« Rétablir », with a ConfirmDialog),
   **Then** it is visible again, with its Owner reply, in the public list, the count and the average; the
   author's « Masqué » notice goes away. Restoring a visible review is refused (`409 review_not_hidden`).
3b. **Given** a review hidden and restored, **Then** the moderation page keeps its history: each hide (reason,
   date, Administrator) and each restore (date, Administrator), oldest first, visible to Administrators only.
   Hiding it again needs a new reason.
4. **Given** a non-Administrator, **Then** the moderation endpoints answer `403` (suspended Administrator `403`,
   anonymous `401`).

---

### User Story 6 - Pages and entry points (Priority: P2)

« Mes avis » and « Mes réclamations » (Driver menu), « Avis & réclamations » (Owner, per parking, reached from
the parking page), an Administrator page « Modération » (reviews) with the complaints list, and, in « Mes
réservations », « Laisser un avis » on an ended and checked-in booking and « Signaler un problème » on every
booking card.

**Why this priority**: the way users reach US1–US5; each page is small.

**Independent Test**: component tests for each page and entry point, including the loading, empty and error states; a
manual check at 1536 × 730 and 360 px in FR and EN.

**Acceptance Scenarios**:

1. **Given** an Ended and checked-in booking without review, **Then** « Mes réservations » shows « Laisser un
   avis » and « Signaler un problème »; with a review it shows « Modifier mon avis » (and still « Signaler un
   problème »); on every other state only « Signaler un problème » (US4.7), and on a booking with a non-closed
   complaint it shows « Voir ma réclamation » in its place.
2. **Given** every page, **Then** it uses `UiText` keys in FR and EN with the same keys, shows loading, empty and
   error states, and is usable at 360 px (cards stack, buttons full width, no horizontal scroll).

---

### Edge Cases

- The Driver's account is suspended: every call is refused with `403` (all the policies, and the public list, need an
  active user), so a suspended Driver can neither read nor write until reactivated.
- The booking's parking is archived or unpublished later: existing reviews and complaints stay readable by their
  Driver and the Administrator; the public « Avis » list of a parking that is not published is `404`, so M2's pages show
  none (an unpublished parking is not bookable anyway); the Owner page lists active parkings only, so it does not
  link to an archived parking's complaints (the Owner's calls by id still answer for a parking they own).
- The Driver deletes their review: its reply goes with it; deleting a review does not delete complaints.
- The Owner changes (parking ownership is fixed in M1): complaints belong to the parking, so the current Owner
  sees them.
- Two requests review the same booking at once: exactly one is stored, the other gets `409 already_reviewed`
  (a uniqueness rule on the booking).
- Comments and messages are shown as plain text (no markup, no links followed); empty or whitespace-only
  comments count as no comment; leading and trailing spaces are trimmed.
- Rating average is the mean of visible stars, rounded to one decimal (half up) for display; the count is the
  number of visible reviews.
- A booking that is `Ended` but never checked in is a no-show and cannot be reviewed; `IReviewsDirectory` and
  the booking lookup never expose plates, e-mails or user ids.
- Many reviews: the list is paged (20 per page, newest first).

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001** (reviewable): A review MUST be accepted only for a booking of the caller that has `Ended` after a
  check-in (the status « Terminée »); a no-show, cancelled, expired, awaiting-payment, upcoming, current or
  merely checked-in booking MUST be refused (`409 not_reviewable`). The booking is read through an M2 service
  (see FR-019), never M2's tables.
- **FR-002** (one per booking): There MUST be at most one review per booking, enforced by the database (unique on the
  booking) and by the service (`409 already_reviewed`).
- **FR-003** (content): A review has stars (integer 1–5, required) and an optional comment of at most 500
  characters after trimming; anything else is `400` with a code.
- **FR-004** (author edits): The author MUST be able to edit stars and comment and delete the review; no one else
  can (`404` for a booking or review that is not theirs). Editing is refused while the review is hidden
  (FR-015); deleting a review deletes its reply.
- **FR-005** (display name): A public review MUST show its author as first name + initial of the last name
  (derived from the display name; a single-word name is shown as is), and MUST NOT expose the e-mail, plate,
  booking id or user id in any response.
- **FR-006** (reply): The Owner of the review's parking MUST be able to post one public reply (1–500 characters)
  and edit it; the response shows it with the Owner's display name and the date. The Owner MUST NOT be able to
  edit or delete a review. No reply is possible on a hidden review (`409 review_hidden`).
- **FR-007** (ratings): The API MUST return, per parking, the average (mean of visible stars, one decimal) and the
  count of visible reviews; hidden reviews MUST NOT count (SC-003).
- **FR-008** (list): The « Avis » list of a parking MUST return visible reviews newest first, 20 per page, with an
  optional filter by stars (1–5), to any signed-in user; it MUST include each Owner reply. It is answered only for a
  published parking: an archived, unpublished (draft) or unknown parking is `404`.
- **FR-009** (`IReviewsDirectory`): M4 MUST expose to M2 an interface `IReviewsDirectory`, in M4's `Contracts`
  folder, returning for a set of parking ids their average and count in one call (no review text, no user data),
  and M2's search results and parking page MUST show the rating and, on the parking page, the « Avis » section.
  Without reviews the page shows « Pas encore d'avis ».
- **FR-010** (complaint): A Driver MUST be able to file a complaint on a booking of theirs with a category among
  Place occupée, Informations erronées, Sécurité, Paiement, Autre and a description of 10–1000 characters; the
  complaint starts as Ouverte, is linked to the booking and its parking, and at most one non-closed complaint
  exists per booking (`409 complaint_open`). A complaint MAY be filed on any booking of the caller, in any state
  (no state check, no `not_complainable` error); a booking that is not the caller's is `404`.
- **FR-011** (privacy): A complaint MUST be readable only by its Driver, the Owner of its parking and the
  Administrator; lists MUST be filtered by the policy and the caller's identity, and another caller gets `404`.
- **FR-012** (conversation): Each complaint has one conversation. Its Driver, the Owner of its parking and the
  Administrator MUST each be able to add a message (1–1000 characters) while the complaint is not closed
  (`409 complaint_closed` once Résolue or Rejetée); all three see every message, oldest first, with the author's
  role, display name and date. The Owner and the Driver MUST NOT change the status.
- **FR-013** (status): The Administrator MUST be able to change a complaint's status with the transitions Ouverte →
  En cours / Rejetée and En cours → Résolue / Rejetée only; others are `409 invalid_transition`. Résolue and
  Rejetée are final. Each change records who and when.
- **FR-014** (payment link): For a complaint of category Paiement, the response MUST include the booking's payment
  status, read through an M3 service (read-only); if M3 is unavailable it returns a code the page shows as
  « Statut indisponible ». M4 MUST NOT start a refund or change a payment.
- **FR-015** (moderation): The Administrator MUST be able to hide a review with a reason (5–300 characters, required);
  hiding records the reason, date and Administrator; hidden reviews are removed from the public list, the average
  and the count, and the author sees « Masqué par l'administrateur » with the reason. A hidden review MUST NOT
  be editable by its author (`409 review_hidden`); the author MAY still delete it.
- **FR-015a** (restore and history): The Administrator MUST be able to restore a hidden review (`409
  review_not_hidden` otherwise); it returns to the public list, the count and the average with its Owner reply.
  Every hide (reason, date, Administrator) and restore (date, Administrator) MUST be kept in a moderation
  history, shown to Administrators only on the moderation page.
- **FR-016** (access): Every endpoint MUST use authorization policies (Driver for the author actions, ParkingOwner
  for replies and the Owner's complaint views, Administrator for moderation and status), never
  `ICurrentUser.IsInRole`, so suspended users are refused; writes require the CSRF header; a resource that is
  not the caller's looks like `404`.
- **FR-017** (pages): The app MUST provide « Mes avis », « Mes réclamations » (Driver), « Avis & réclamations »
  (Owner, per parking: reviews with reply forms, complaints with message forms), an Administrator moderation
  page (reviews, with the hide dialog) and complaints page (all, with status change), and the entry points
  « Laisser un avis » (ended and checked-in booking) and « Signaler un problème » (every booking card) in « Mes
  réservations ».
- **FR-018** (texts): All text MUST be in FR and EN from the resource files with identical keys; the API returns
  codes; category, status and error labels come from keys.
- **FR-019** (module boundaries): M4 MUST own the schema `feedback` and its own DbContext with its own migrations
  and MUST NOT read or write another module's tables. It MUST read the booking (id, Driver, parking, status,
  checked in, end), the parking (name, Owner) and the payment status only through services of M2, M1 and M3.
  Any new interface added to M2 or M3 for this MUST be small, read-only, in that module's `Contracts` folder,
  and listed as a review point for its owner (see Review points).
- **FR-020** (extension point for 009): M4 MUST expose an interface (for example `IReviewTexts`) that returns the
  visible review comments of one parking (comment text and stars, newest first, a bounded number), with no
  author, booking or user data. Nothing else of feature 009 is built here.
- **FR-021** (no AI): This feature MUST NOT call any AI.

### Key Entities

- **Review** (M4): booking id (unique), parking id, author (user id, kept in M4's table, never returned), stars,
  comment, created, edited, hidden flag (the current state; the reason, date and Administrator of the current
  hide are in the latest history entry).
- **Review moderation entry** (M4): review, action (hidden or restored), reason (for a hide), Administrator id,
  date; kept for every hide and restore, never returned to the public or to the author except the reason of the
  current hide.
- **Review reply** (M4): review, Owner (user id and display name), text, created, edited.
- **Complaint** (M4): booking id, parking id, Driver, category, description, status, created, status changed at
  and by.
- **Complaint message** (M4): complaint, author role (Driver, Owner or Administrator), author id and display
  name, text, created.
- **Rating summary** (not stored): parking id, average, count, computed from visible reviews.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Only ended and checked-in bookings can be reviewed: tested for every booking state, with exactly
  one accepted state.
- **SC-002**: A booking has at most one review even under two simultaneous requests (tested).
- **SC-003**: The average and count ignore hidden reviews, and change again when a review is hidden, restored, deleted or
  edited (tested on boundary values: 0 reviews, 1, hidden only).
- **SC-004**: Ownership is enforced on every endpoint: who can edit and delete a review, reply, read a complaint,
  post a message and change a status (authorization matrix with every caller, 100 % of the new endpoints listed,
  CSRF checked).
- **SC-005**: Complaint transitions: every accepted transition and every refused one is tested.
- **SC-006**: No review or rating response contains an e-mail, a plate or a user id (tested on responses).
- **SC-007**: The pages are usable at 360 px and at 1536 × 730 in FR and EN; every new key exists in both
  languages.
- **SC-008**: The M1, M2 and M3 tests still pass.

## Assumptions

- Display names are one field (`DisplayName`, up to 100 characters) in the shared core; « first name + initial of
  the last name » is derived by splitting on the first space (first word, then the first letter of the last word
  followed by a period); a name with one word is shown as is.
- A booking is « Terminée après check-in » when M2's status is `Ended`; M2's `NoShow` is a separate status, so
  `Ended` implies the Driver checked in.
- M4 needs three small read-only lookups: M2's booking lookup (id, Driver, parking, status, end), M1's existing
  `IParkingDirectory` (name and Owner of a parking), and M3's payment status for a booking. M1's directory
  already exists; **new M2 and M3 interfaces are review points** for Baha Eddine Trabelsi (M2) and Mohamed
  Chaouachi (M3) before merge. M4 changes M2's search results and parking page only to show the rating and
  the « Avis » section, through `IReviewsDirectory`.
- Ratings are shown to signed-in users; the app's search and parking pages already require sign-in.
- No notifications (e-mail or in-app) are sent for replies, complaints or moderation; users see changes the next
  time they open the page.
- Reviews are not time-limited and may be edited at any time by their author.
- Out of scope: photos, likes, reporting a review by other users, Owner reports on abuse, refunds from
  complaints, the AI analysis of reviews (009), export, and Owner deletion of reviews.

## Review points

- **Baha Eddine Trabelsi (M2)**: the booking lookup M4 needs (read-only), and the use of `IReviewsDirectory` in
  search results and the parking page.
- **Mohamed Chaouachi (M3)**: the payment-status lookup by booking (read-only).
