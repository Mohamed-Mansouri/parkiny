---

description: "Task list for M4 Reviews & Complaints (Avis & Réclamations)"
---

# Tasks: M4 Reviews & Complaints (Avis & Réclamations)

**Input**: Design documents from `/specs/006-reviews-claims/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md),
[contracts/api.md](contracts/api.md), [contracts/services.md](contracts/services.md), [quickstart.md](quickstart.md)

**Tests**: Included (constitution V, and Med's list: only ended and checked-in bookings can be reviewed, one review per
booking, ownership checks (who can edit, reply, see complaints), the average ignores hidden reviews, complaint status
transitions, and that the M1, M2 and M3 tests still pass).

**Organization**: grouped by the plan's phases: Setup & Foundation, Story A (spec US1 + US2: reviews and ratings),
Story B (US3: Owner reply), Story C (US4: complaints), Story D (US5: moderation), Polish. The spec's US6 (pages and
entry points) is spread over A–D, each page with its story.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on unfinished tasks)
- Paths follow plan.md; `R1`–`R8` refer to research.md, `D1`–`D6` to the decisions of P-0171, `FR-nnn` / `SC-nnn` to spec.md,
  `#n` to the call numbers of contracts/api.md
- Owner: Alae Yakoubi (M4). The only code outside `Modules/Reviews` is the M2 change of plan.md "Source Code"
  (the tasks tagged [M2]: T012, T013, T014, T020, T036): **Baha Eddine Trabelsi reviews it before 006 is merged** (the two optional rating
  fields, the two `IReviewsDirectory` calls, the M2 client pages). No M1 or M3 file changes (D1, D6); Mohamed Chaouachi only
  needs to know that M4 reads `IBookingPayments.GetAsync`
- Each phase ends with its tests in Debug; the M1, M2 and M3 suites must stay green at every checkpoint
- Jira: Epic PARK-152 "006 M4 Avis & Réclamations", one Story per phase (PARK-153 to PARK-158, key on each phase header),
  unassigned, labels `m4-reviews-claims`, `owner-alae-yakoubi` and the phase label. Each Story holds its tasks as a checklist,
  ticked when done; a Story whose tasks are all done moves to In Review (never Done). The Story A and Story C Stories note that
  Baha Eddine Trabelsi reviews the [M2] tasks (T012, T013, T014, T020 and T036)

---

## Phase 1: Setup & Foundation [PARK-153]

**Purpose**: shared types and rules, the `feedback` schema and context, the module wiring, the two M4 interfaces and the
shared access helper. Nothing is visible to users yet: no endpoint is mapped before Phase 2.

- [x] T001 [P] Shared types in `src/Parkiny.Shared/Feedback/`: `FeedbackDtos.cs` (every DTO and request of contracts/api.md,
  the enums `ComplaintCategory`, `ComplaintStatus`, `AuthorRole`, `ModerationAction`, `ComplaintPaymentState` (`Paid|RefundInProgress|Refunded|Unpaid|Unavailable`) and
  `ComplaintPaymentDto`), `FeedbackRules.cs`
  (limits: comment 500, reply 500, description 10–1000, message 1000, reason 5–300, stars 1–5, page size 20;
  `ReviewerName(displayName)` = « Sami B. » (R4); `RoundAverage` half up to one decimal), `ComplaintRules.cs`
  (`CanMove(from, to)`, `IsClosed`) and `FeedbackProblemTypes.cs` (the codes of plan.md "FR/EN keys")
- [x] T002 [P] Unit tests `tests/Parkiny.Tests/Unit/Feedback/FeedbackRulesTests.cs` and `ComplaintRulesTests.cs`
  (reviewer name with accents, double spaces, one word, empty; limits at both ends after trimming; average rounding half up;
  **every pair of statuses** for `CanMove`: exactly Open → InProgress | Rejected and InProgress → Resolved | Rejected are
  accepted, same status and anything from a final status refused (SC-005))
- [x] T003 Entities in `src/Parkiny.Api/Modules/Reviews/Data/` (`Review`, `ReviewReply`, `ReviewModeration`, `Complaint`,
  `ComplaintMessage`), `FeedbackDbContext` (schema `feedback`, data-model.md: stars check 1–5, unique `BookingId`, unique
  reply per review with cascade, **no foreign key on `ReviewModerations.ReviewId`** (D4), filtered unique index on
  non-final complaints, message cascade, the listed indexes) and the migration `InitialFeedback`
- [x] T004 `ReviewsModule.cs` (`AddReviews`: the context with its history table in `feedback`, the `feedback-write`
  rate limiter 20 per minute per user with the setting `Feedback:PermitsPerMinute` for tests (R7), the four endpoint groups
  `/api/feedback`, `/driver`, `/owner`, `/admin` with policies `Driver`, `ParkingOwner`, `Administrator` and the fallback,
  an `IModuleEndpoints`); `Program.cs`: `AddReviews` after `AddPayments` and `Migrate()` for `FeedbackDbContext`;
  `SqlServerFixture`: `CreateFeedbackDbContext()` (180 s command timeout), migrate it with the others and clear `feedback.*`
  first in `ResetAsync`
- [x] T005 [P] `Contracts/IReviewsDirectory.cs` and `ReviewsDirectory.cs`: one grouped query over visible reviews, average to one
  decimal half up, parkings without visible review absent (services.md); registered in `AddReviews`
- [x] T006 [P] `Contracts/IReviewTexts.cs` and `ReviewTexts.cs`: **the 009 extension point**, `(Stars, Comment)` of visible,
  non-empty comments, newest first, default 50, cap 200, nothing else (D5); registered in `AddReviews`
- [x] T007 `FeedbackAccess.cs` (internal helper of the module): the booking of a Driver through `IBookingStates.GetForPaymentAsync`
  and its display status through `BookingRules.StatusAt` with the clock (D1), the parking and its Owner through
  `IParkingDirectory.FindAsync`, names through `ICoreUserService.GetDisplayNamesAsync`, the payment state (`ComplaintPaymentDto`) through
  `IBookingPayments.GetAsync` with a try/catch giving `Unavailable`; every "not yours" answer is one `NotFound` outcome
- [x] T008 [P] Tests `tests/Parkiny.Tests/Integration/Feedback/FeedbackSchemaTests.cs` and `ReviewsDirectoryTests.cs`: the
  unique index refuses a second review of a booking, the filtered index refuses a second non-final complaint but allows one after
  a final one; **the average ignores hidden reviews** (set `IsHidden` in the database) and changes back when restored,
  boundaries 0 reviews (absent), 1, only hidden (absent), rounding 3.25 → 3.3 (SC-003); one call answers several parkings;
  `IReviewTexts` leaves out hidden and empty comments, is newest first, honours the default and the cap, and its record type
  has no property besides stars and comment
- [x] T009 [P] Test data `tests/Parkiny.Tests/Integration/Feedback/FeedbackTestData.cs`: seed a booking in each of the eight
  `BookingStatus` states for a Driver and a parking with the test clock (existing `BookingTestData`), seed a review, a
  complaint and users (Driver, Owner of the parking, another Owner, Administrator, suspended Driver)

**Checkpoint**: the solution builds, the migration applies, T002 and T008 pass; M1, M2 and M3 tests unchanged.

---

## Phase 2: Story A - Reviews and ratings (spec US1, US2, part of US6) [PARK-154]

**Goal**: a Driver reviews an ended booking, edits or deletes the review; every user sees the ratings and the « Avis »
section; M2's search and parking page show the rating. **Independent test**: seed the eight booking states, review the
ended one, check the public list, the rating and the M2 pages.

- [x] T010 `Reviews/ReviewService.cs` (Driver part and public list): create (booking through `FeedbackAccess`, status must be
  `Ended` else `not_reviewable`, trim, unique violation → `already_reviewed`, snapshot of the slot), edit (refused while hidden,
  sets `EditedAt`), delete, `MyReviews`, the public page (visible only, newest first, star filter, page of 20, summary with
  `PerStar` that ignores the filter, reviewer name, reply), `BookingStates(ids)` (reviews and open complaints of the caller's
  bookings only, max 50 ids); **the public list answers `404` unless the parking is published** (archived, draft or unknown: FR-008)
- [x] T011 `Reviews/ReviewEndpoints.cs`: public #1, Driver #2–#6 with the `feedback-write` limiter on writes and the CSRF
  header; problem codes of contracts/api.md; mapped from `ReviewsModule`
- [x] T012 [M2] `src/Parkiny.Shared/Bookings/BookingDtos.cs`: two optional trailing fields `double? RatingAverage = null,
  int ReviewCount = 0` on `ParkingResult` and `ParkingAvailability` (D3); existing callers compile unchanged
- [x] T013 [M2] `Search/SearchService.cs` and `Flow/AvailabilityService.cs`: **one** `IReviewsDirectory.GetRatingsAsync` call per
  page (the page's parking ids) and one for the parking page, inside a try/catch that leaves the fields empty on any error
- [x] T014 [P] [M2] Tests `tests/Parkiny.Tests/Integration/Bookings/SearchRatingTests.cs`; first add to `ParkinyApiFactory` an
  override hook for `IReviewsDirectory` (a replacement service registered like the existing `Gateway` pattern) so a throwing
  directory can be injected: results and the booking page carry the
  rating and count, a parking without review has none, a hidden review is not counted, and **a directory that throws leaves
  search and booking page working without rating** (US2.5); the existing search tests are untouched
- [x] T015 Integration tests `Integration/Feedback/ReviewEligibilityTests.cs`: **a theory over the eight booking states: only
  `Ended` (checked in, slot over) is accepted**, the others get `409 not_reviewable` and nothing is stored (SC-001); another
  Driver's booking `404`; the second review `409 already_reviewed`; **two simultaneous requests store exactly one** (SC-002);
  field errors (`stars_range`, `comment_too_long`); empty comment stored as none
- [x] T016 Integration tests `Integration/Feedback/ReviewEndpointsTests.cs` (ownership and shape): only the author edits or
  deletes (another Driver `404`, an Owner or Administrator `403`), edit sets « modifié » and keeps the order, delete frees the
  booking, the public list (newest first, star filter, totals unchanged by the filter, 20 per page, `HasMore`), the reviewer is
  shown as first name + initial and **no response contains the e-mail, plate, user id or booking id** (SC-006: serialize the
  responses and search for the seeded values), `booking-states` only answers for the caller's bookings, a suspended Driver `403` on every Driver call, an Owner or
  Administrator without the Driver role `403` on the Driver routes, the public list of an archived, draft or unknown parking `404`
- [x] T017 [P] Client API and resources: `src/Parkiny.Client/Modules/Reviews/ReviewsApi.cs` (calls #1–#6), keys `Reviews_*`
  and `Feedback_Error_*` (plan.md) in `UiText.resx` and `UiText.en.resx` (the nav entry comes with its page in T019), styles in `app.css` (`.stars`, `.review-card`, `.reply`, 360 px stacking)
- [x] T018 [P] Components `Modules/Reviews/Components/StarsView.razor` (read-only and input), `ReviewsSection.razor` (summary
  « 4,3 sur 5 · 12 avis », star filter, list, « Pas encore d'avis », « Voir plus ») and `ReviewForm.razor` (stars, comment with
  counter, send/save, the Delete ConfirmDialog)
- [x] T019 Page `Modules/Reviews/Pages/MyReviews.razor` (« Mes avis »: cards with the parking, the slot, stars, comment, reply,
  edit and delete; empty state) and its entry `Nav_MyReviews` in `Navigation.Items` (`/mes-avis`, Driver); update `RealMenus` in
  `Unit/Core/NavigationTests.cs` and the nav key checks (`UiTextTests`, "every menu entry points to an existing page"), as 005 did
- [x] T020 [M2] Client pages `Search.razor` (result card: stars and count), `ParkingBooking.razor` (stars and count under the
  title, hosts `ReviewsSection`), `MyBookingsPage.razor` and `BookingCard.razor` (one `booking-states` call per page; « Laisser
  un avis » on an `Ended` card without review, « Modifier mon avis » with one; the complaint buttons come in Story C)
- [x] T021 [P] bUnit tests `tests/Parkiny.Tests/Components/Feedback/ReviewsSectionTests.cs`, `ReviewFormTests.cs`,
  `MyReviewsTests.cs`, `BookingCardReviewButtonsTests.cs` (« Pas encore d'avis », summary and filter, order, form validation and
  states, edit/delete dialog, the button shown for each of the eight states, loading and error states of the section and of the page, FR and EN)
- [x] T022 [P] Matrix rows: `Integration/Core/AuthorizationMatrixTests.cs` lists calls #1–#6 (every caller gets exactly the
  access of contracts/api.md) and the CSRF theory covers the Driver writes; the count assertion is raised accordingly (running total **6**)

**Checkpoint**: T015, T016, T021, T022 and the M2 search tests pass in Debug.

---

## Phase 3: Story B - The Owner replies (spec US3) [PARK-155]

**Goal**: the Owner of the parking posts and edits one public reply per review and reaches it from the menu.
**Independent test**: reply, edit, and try the forbidden cases.

- [x] T023 `ReviewService` (reply part) and `ReviewEndpoints.cs` Owner calls #11 (`GET /owner/parkings`) and #12
  (`PUT /owner/reviews/{id}/reply`): the Owner of the review's parking through `IParkingDirectory`, `404` otherwise, `409
  review_hidden`, create or edit (sets `EditedAt`), 1–500 after trimming
- [x] T024 Integration tests `Integration/Feedback/ReplyTests.cs`: one reply per review and the second call edits it; **only
  the parking's Owner** (another Owner `404`, a Driver or an Administrator `403`, a suspended Owner `403`); no Owner call edits or
  deletes a review (the Owner is refused on the Driver routes and no Owner route exists); the reply shows on the public list with
  the Owner's name; it goes when the review is deleted; reply to a hidden review `409`; field errors
- [x] T025 [P] Client: `ReviewsApi` calls #11–#12, keys `Owner_*`, page
  `Pages/OwnerFeedback.razor` (selector of **active** parkings, tabs « Avis » and « Réclamations » (the second filled in Story C), reviews with
  an inline reply form) and its entry `Nav_OwnerFeedback` (`/owner/avis`, Parking Owner); update `RealMenus` in
  `NavigationTests` and the nav key checks
- [x] T026 [P] bUnit tests `Components/Feedback/OwnerFeedbackTests.cs` (selector, reply form, edit, empty text) and matrix rows
  for #11–#12 (running total **8**), with loading and error states

**Checkpoint**: T024, T026 pass in Debug.

---

## Phase 4: Story C - Complaints (spec US4, rest of US6) [PARK-156]

**Goal**: a Driver files a complaint on any booking; Driver, Owner and Administrator talk in one conversation; the
Administrator moves the status; a Paiement complaint shows the payment line. **Independent test**: file in each category,
write from the three roles, change the statuses, check who can read what.

- [x] T027 `Complaints/ComplaintService.cs`: file (any state of a booking of the Driver, one non-final per booking →
  `complaint_open`, slot snapshot), Driver and Owner and Administrator lists and detail (the Owner through the parking's Owner
  id; calls by id answer for an archived parking the Owner owns, while the `/owner/avis` page lists active parkings only), messages (the role comes from the endpoint group, refused when final), the Administrator's
  `SetStatus` with `ComplaintRules.CanMove` and who/when, and the payment line of `Payment` complaints through `FeedbackAccess`
  (read-only: `OnCancelledAsync` is never called)
- [x] T028 `Complaints/ComplaintEndpoints.cs`: Driver #7–#10, Owner #13–#15, Administrator #20–#23 with the limiter and CSRF
- [x] T029 Integration tests `Integration/Feedback/ComplaintTests.cs`: **a theory over the eight booking states: a complaint is
  accepted on every one** (clarify Q1), another Driver's booking `404`, one non-final per booking (`complaint_open`) and a new one
  after Résolue or Rejetée, field errors, the first message is the description
- [x] T030 Integration tests `Integration/Feedback/ComplaintAccessTests.cs` (**who can see complaints**): the Driver sees only
  their own, the Owner only complaints of their parkings (read by id, an archived parking included), another Owner `404`, the Administrator
  all; the lists never contain a complaint the caller may not read; messages from the three roles carry the right
  `AuthorRole` and name, oldest first; a final complaint refuses messages (`complaint_closed`); a suspended user `403`
- [x] T031 Integration tests `Integration/Feedback/ComplaintStatusTests.cs` (SC-005): every accepted transition, every refused
  one through the endpoint (`invalid_transition`: same status, back from a final status, Open → Resolved), only the
  Administrator moves a status (the Driver and the Owner `403`), who and when are recorded
- [x] T032 Integration tests `Integration/Feedback/ComplaintPaymentTests.cs` (spec US4.5): the payment state (Payé, Remboursement en cours, Remboursé, Non payé) for a paid, a refund-in-progress, a refunded
  and an unpaid booking, `Unavailable` when the port throws (the complaint still opens), no line for other categories, and a spy
  port proves **no refund or payment change is ever called**
- [x] T033 [P] Client: `ReviewsApi` calls #7–#10, #13–#15, #20–#23, keys `Claims_*` (the two nav entries come with their pages in T035), styles (`.thread`, `.claim-status`)
- [x] T034 [P] Components `ComplaintForm.razor` (category, description with counter), `ComplaintThread.razor` (conversation oldest
  first with role, name, date; message box; payment line; the Administrator's status buttons)
- [x] T035 Pages `MyComplaints.razor` (list and `/mes-reclamations/{id}`), `AdminComplaints.razor`, and the « Réclamations » tab
  of `OwnerFeedback.razor` (status filter, open count), and the entries `Nav_MyComplaints` (`/mes-reclamations`, Driver) and
  `Nav_AdminComplaints` (`/admin/reclamations`, Administrator) in `Navigation.Items`; update `RealMenus` in `NavigationTests`
  and the nav key checks
- [x] T036 [M2] `BookingCard.razor` / `MyBookingsPage.razor`: « Signaler un problème » on every card, « Voir ma réclamation » in its
  place when the booking has a non-final complaint (from the same `booking-states` call)
- [x] T037 [P] bUnit tests `Components/Feedback/ComplaintFormTests.cs`, `ComplaintThreadTests.cs`, `MyComplaintsTests.cs`,
  `BookingCardComplaintButtonsTests.cs` (form validation, thread order and roles, closed state, status buttons only for the
  Administrator, the payment line, the two buttons for the eight states) loading and error states of the list and the thread, and matrix rows for #7–#10, #13–#15, #20–#23 (running total **19**)

**Checkpoint**: T029–T032 and T037 pass in Debug.

---

## Phase 5: Story D - Moderation (spec US5) [PARK-157]

**Goal**: the Administrator hides and restores reviews with a history; hidden reviews leave the list and the average.
**Independent test**: hide, check the public list, the rating and the author's page, restore.

- [x] T038 `Moderation/ModerationService.cs` and `ModerationEndpoints.cs`: Administrator #16–#19 (list with filters, hide with a
  5–300 reason and `already_hidden`, restore with `review_not_hidden`, history); hide and restore write a `ReviewModerations`
  entry and flip `IsHidden` in one transaction; `MyReviews` and `MyReviewDto` carry `Hidden` and the latest reason
- [x] T039 Integration tests `Integration/Feedback/ModerationTests.cs`: reason required (4 and 301 characters refused, 5 and 300
  accepted); **a hidden review leaves the public list, the count, the average (SC-003) and `IReviewTexts`**; the author sees
  « hidden » with the reason, **cannot edit it (`409 review_hidden`) but can delete it**; the Owner cannot reply to it; restoring
  brings it back with its reply; restoring a visible review is `409 review_not_hidden`, hiding a hidden one is `409 already_hidden` and adds no history entry; the history lists hide and restore
  oldest first; **the history survives the deletion of the review** (D4); non-Administrators `403`, a suspended Administrator `403`
- [x] T040 [P] Client: calls #16–#19, keys `Moderation_*`, page
  `AdminModeration.razor` (filters, list, history), `HideDialog.razor` (reason, ConfirmDialog), the « Masqué par
  l'administrateur » notice and reason on `MyReviews.razor`, and the entry `Nav_Moderation` (`/admin/moderation`, Administrator);
  update `RealMenus` in `NavigationTests` and the nav key checks
- [x] T041 [P] bUnit tests `Components/Feedback/AdminModerationTests.cs` and `MyReviewsHiddenTests.cs` (dialog needs the reason,
  restore, history list, hidden notice, the edit button absent and the delete button present) loading and error states, and matrix rows for #16–#19 (running total **23**, every call #1–#23)

**Checkpoint**: T039 and T041 pass in Debug.

---

## Phase 6: Polish & cross-cutting [PARK-158]

- [ ] T042 [P] README section « Avis & réclamations (006) »: what Drivers, Owners and Administrators can do, the eligibility rule
  (ended and checked in), the privacy of complaints, the interfaces `IReviewsDirectory` and `IReviewTexts` (the 009 extension
  point), the config key `Feedback:PermitsPerMinute`, and the M2 changes Baha reviews
- [ ] T043 [P] `specs/design/design.md`: a section for the stars, the « Avis » section, the review card with the Owner's reply, the
  complaint thread, the status chips, the moderation list and dialogs, and 360 px (no mockup, as for 005 and 008)
- [ ] T044 [P] Key-parity test `tests/Parkiny.Tests/Unit/Feedback/FeedbackUiTextTests.cs` for every key built at run time
  (categories, statuses, roles, payment lines, error codes, moderation actions) in FR and EN, plus the search for hard-coded
  text in the new components; every `Reviews_*`, `Claims_*`, `Moderation_*`, `Owner_*` and `Nav_*` key exists in both files
- [ ] T045 [P] `specs/006-reviews-claims/validation.md` (template: 008's): the automated tests table, Med's browser checks (the
  quickstart scenarios at 1536 × 730 and 360 px, FR and EN, each role), and the **hand-over to Baha Eddine Trabelsi** listing the M2
  changes (`BookingDtos.cs` fields, `SearchService`, `AvailabilityService`, the client pages and their tests)
- [ ] T046 Full Debug run (default filter `Category!=Slow`) and the Slow tests once: the M1, M2, M3 (005, 008), 003 and 007 tests
  and the new ones all pass (SC-008); note the counts in validation.md. The Release run and the merge are not part of this list

---

## Dependencies & Execution Order

- Phase 1 first (T003 → T004 → T005/T006/T007; T001 before everything that uses the DTOs). Stories A–D need Phase 1.
- **A first**: B, C and D need its service and its client API file. B (Owner page) before C (its « Réclamations » tab);
  D needs A's `MyReviews` and C is independent of D. Polish last.
- Within a story: service → endpoints → tests → client → bUnit tests; the M2 tasks (T012–T014, T020, T036) can run in
  parallel with the Owner-side work once T010 exists.

## Parallel examples

- Phase 1: T001, then T002 and T005, T006 together (different files).
- Story A: T012 with T010; T017 and T018 with T015 and T016.
- Story C: T033 and T034 with T029–T032.

## Implementation strategy

MVP is Phase 1 + Story A (reviews and ratings visible in the app). Each story ends with its tests in Debug and one commit
(one Jira ticket = one prompt = one commit). Fixes found while testing are their own "bug" prompts.
