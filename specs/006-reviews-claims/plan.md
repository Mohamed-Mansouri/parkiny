# Implementation Plan: M4 Reviews & Complaints (Avis & Réclamations)

**Branch**: `006-reviews-claims` | **Date**: 2026-12-18 | **Spec**: [spec.md](spec.md)
**Owner**: Alae Yakoubi (M4) | **Review points**: Baha Eddine Trabelsi (M2) for the small M2 changes in
[contracts/services.md](contracts/services.md); Mohamed Chaouachi (M3) is told that M4 reads payment facts through
M2's existing `IBookingPayments` (no M3 change).

## Summary

M4 becomes a real module: schema `feedback`, its own `FeedbackDbContext` and migration, code in
`Parkiny.Api/Modules/Reviews` and `Parkiny.Client/Modules/Reviews` (the folders already reserved), DTOs in
`Parkiny.Shared/Feedback`. A Driver reviews a booking that is `Ended` (checked in, slot over), edits or deletes
the review, and files complaints on any booking and chats in them. The Owner of the parking replies once per
review and chats in the complaints of the parking. The Administrator hides and restores reviews (with a history)
and moves complaint statuses. M2 gets the rating of each parking through M4's `IReviewsDirectory` (average of
visible reviews, one call for the whole page). Feature 009 will read review texts through `IReviewTexts`, nothing
else is built for it. No AI, so no fallback is needed here (constitution IV applies to 009).

## Technical Context

**Language/Version**: C# 14 / .NET 10 (API, Blazor WebAssembly client, shared library)
**Primary Dependencies**: ASP.NET Core minimal APIs, MudBlazor, EF Core (SQL Server). No new package.
**Storage**: five new tables in schema `feedback` (`Reviews`, `ReviewReplies`, `ReviewModerations`, `Complaints`,
`ComplaintMessages`), migration `InitialFeedback`. No foreign key to another module; ids of bookings, parkings and
users are plain columns (constitution I).
**Testing**: xUnit unit tests (rules, name, rating math, transitions), integration tests on the real API
(`ParkinyApiFactory`, SQL Server Express, the test clock), bUnit component tests, the existing authorization
matrix and key-parity tests extended.
**Target Platform**: the existing API + WASM client.
**Project Type**: web application (modular monolith): new module `Reviews` (API and client) plus small M2 changes.
**Performance Goals**: list pages 20 items; rating lookup one grouped query per search page (at most 20 parkings).
**Constraints**: FR/EN resources, 360 px, M4 never touches other modules' tables, access by authorization
policies (never `IsInRole`), CSRF on writes, no e-mail/plate/user id in any response.
**Scale/Scope**: university demo; 23 endpoints, 5 tables, 2 M4 interfaces, 2 small M2 changes, 5 client pages
(plus the complaint detail route), 6 client components (stars, « Avis » section, review form, complaint form, thread, hide
dialog) and the entry buttons on « Mes réservations ».

## Constitution Check

*GATE: checked before research and again after design.*

| Principle | How this plan meets it | Status |
|---|---|---|
| I. Modular ownership | Own schema `feedback` and `FeedbackDbContext`; no foreign key out. Bookings through M2's `IBookingStates`, parkings and owners through M1's `IParkingDirectory`, names through Core's `ICoreUserService`, payment facts through M2's `IBookingPayments` (implemented by M3): all existing interfaces, unchanged (research R1, D1). M2 reads ratings only through `IReviewsDirectory`. | Pass |
| II. Secure Authentication | Four endpoint groups with policies `Driver`, `ParkingOwner`, `Administrator` and the fallback (signed-in, active) for the public list; a suspended user is refused by the policy; ownership checks return `404`; CSRF header on writes; rate limit on writes; responses never hold e-mail, plate, user id or booking id of others (research R6). | Pass |
| III. FR/EN, responsive | All text in `UiText.resx` / `UiText.en.resx` (`Reviews_*`, `Claims_*`, `Moderation_*`, `Nav_*`); the API returns codes; cards stack at 360 px; tables only on desktop. | Pass |
| IV. Human-validated AI | No AI in 006. 009 will use `IReviewTexts`; nothing is applied or shown there without a human. | Pass (n/a) |
| V. Tests | Unit for every rule, integration for every endpoint with its authorization (matrix + CSRF), bUnit for the pages. M1, M2, M3 suites must still pass (SC-008). | Pass |

Post-design re-check (after data-model.md and contracts/): no change, all Pass. The only cross-module changes are the
two small M2 edits listed below. No complexity to justify.

## Project Structure

### Documentation (this feature)

```text
specs/006-reviews-claims/
├── spec.md, plan.md, research.md, data-model.md, quickstart.md, tasks.md (later)
├── contracts/api.md        # the 23 endpoints, codes, access
├── contracts/services.md   # IReviewsDirectory, IReviewTexts, the existing interfaces M4 uses, the M2 changes
└── checklists/requirements.md
```

### Source Code

```text
src/Parkiny.Shared/Feedback/                      # DTOs, codes, rules (unit-testable, shared with the client)
├── FeedbackDtos.cs            # review, reply, rating, complaint, message DTOs and requests
├── FeedbackRules.cs           # limits (500, 1000, 300, 5-1000), ReviewerName(), page size, rounding
├── ComplaintRules.cs          # CanMove(from, to), IsClosed
└── FeedbackProblemTypes.cs    # not_reviewable, already_reviewed, review_hidden, review_not_hidden, complaint_closed, ...

src/Parkiny.Api/Modules/Reviews/                  # M4
├── Data/Review.cs, ReviewReply.cs, ReviewModeration.cs, Complaint.cs, ComplaintMessage.cs
├── Data/FeedbackDbContext.cs, Migrations/…InitialFeedback
├── Contracts/IReviewsDirectory.cs, ReviewsDirectory.cs     # ratings for M2 (one grouped query)
├── Contracts/IReviewTexts.cs, ReviewTexts.cs               # the 009 extension point
├── Reviews/ReviewService.cs, ReviewEndpoints.cs            # create, edit, delete, list, reply
├── Complaints/ComplaintService.cs, ComplaintEndpoints.cs   # file, conversation, messages, status
├── Moderation/ModerationService.cs, ModerationEndpoints.cs # hide, restore, history, admin lists
└── ReviewsModule.cs           # AddReviews: context, services, rate limit, groups (replaces nothing)
src/Parkiny.Api/Program.cs      # AddReviews after AddPayments; Migrate() for FeedbackDbContext

src/Parkiny.Api/Modules/Bookings/                 # M2: two small changes (Baha reviews)
├── Search/SearchService.cs     # one IReviewsDirectory call for the page; fills Rating on each ParkingResult
└── Flow/AvailabilityService.cs # same for ParkingAvailability (the parking page)
src/Parkiny.Shared/Bookings/BookingDtos.cs        # ParkingResult and ParkingAvailability get two optional fields

src/Parkiny.Client/Modules/Reviews/
├── ReviewsApi.cs                                  # the 23 calls
├── Pages/MyReviews.razor, MyComplaints.razor (list + detail), OwnerFeedback.razor, AdminModeration.razor, AdminComplaints.razor
├── Components/ReviewsSection.razor      # « Avis »: summary, star filter, list, « Pas encore d'avis » (hosted by M2's page)
├── Components/ReviewForm.razor, ComplaintForm.razor, ComplaintThread.razor, StarsView.razor, HideDialog.razor
src/Parkiny.Client/Modules/Bookings/             # M2 client: hosts the section and shows the rating and entry buttons
├── Pages/ParkingBooking.razor, Search.razor, Components/BookingCard.razor, MyBookingsPage.razor
src/Parkiny.Shared/Core/Navigation.cs            # 5 entries, each added with its page; tests/Parkiny.Tests/Unit/Core/NavigationTests.cs
                                                 # (RealMenus) and the nav key checks are updated in the same task
src/Parkiny.Client/wwwroot/css/app.css           # .stars, .review-card, .reply, .thread, .claim-status
src/Parkiny.Client/Resources/UiText.resx, UiText.en.resx   # the keys below

tests/Parkiny.Tests/
├── Unit/Feedback/*Tests.cs (rules, name, rating math, transitions, ui text)
├── Integration/Feedback/*EndpointsTests.cs, ReviewEligibilityTests, RatingTests, ComplaintTests, ModerationTests
├── Integration/Bookings/SearchRatingTests.cs (M2 shows the rating, survives a failing directory)
├── Integration/SqlServerFixture.cs, ParkinyApiFactory.cs   # FeedbackDbContext migrate + reset (test infra)
├── Integration/Core/AuthorizationMatrixTests.cs            # the 23 calls
└── Components/Feedback/*Tests.cs
README.md                                        # « Avis & réclamations (006) »
```

**Structure Decision**: existing modular monolith; M4 code lives only in `Modules/Reviews` (API and client); M2 changes
are the rating fields and the buttons/section on its pages.

## Endpoint groups and access (details in contracts/api.md)

| Group | Base path | Policy | Who |
|---|---|---|---|
| Public | `/api/feedback/parkings/{id}/reviews` | fallback: signed-in, active | every user (read the visible reviews) |
| Driver | `/api/feedback/driver/…` | `Driver` | the author / the complaint's Driver |
| Owner | `/api/feedback/owner/…` | `ParkingOwner` + parking ownership (`404` otherwise) | the Owner of the review's / complaint's parking |
| Admin | `/api/feedback/admin/…` | `Administrator` | moderation and complaint status |

A person who is Driver and Owner of the same parking is checked by each group's own rule (their Driver rights
are about their bookings, their Owner rights about their parking).

## Complaint statuses

`Open → InProgress | Rejected`, `InProgress → Resolved | Rejected`; `Resolved` and `Rejected` are final
(`ComplaintRules.CanMove`). Only the Administrator moves a status. Writing is allowed while the status is not final.
The database allows one non-final complaint per booking (filtered unique index), the service answers
`409 complaint_open` first.

## FR/EN keys (same set in both files; the parity tests check them)

- **Reviews**: `Reviews_Heading`, `Reviews_Summary` (« {0} sur 5 · {1} avis »), `Reviews_None` (« Pas encore d'avis »),
  `Reviews_FilterAll`, `Reviews_FilterStars` (« {0} étoiles »), `Reviews_Edited` (« modifié »), `Reviews_Leave`
  (« Laisser un avis »), `Reviews_EditMine` (« Modifier mon avis »), `Reviews_Stars`, `Reviews_Comment`,
  `Reviews_CommentHint`, `Reviews_Send`, `Reviews_Save`, `Reviews_Delete`, `Reviews_DeleteConfirm`, `Reviews_Mine`
  (« Mes avis »), `Reviews_MineEmpty`, `Reviews_HiddenNotice` (« Masqué par l'administrateur »), `Reviews_HiddenReason`,
  `Reviews_ReplyBy` (« Réponse de {0} »), `Reviews_Rating` (card badge), `Reviews_Load_More`.
- **Owner**: `Owner_Feedback_Heading` (« Avis & réclamations »), `Owner_Feedback_Parking`, `Owner_Tab_Reviews`,
  `Owner_Tab_Complaints`, `Owner_Reply`, `Owner_ReplySend`, `Owner_ReplySave`, `Owner_ReplyPlaceholder`,
  `Owner_NoReviews`, `Owner_NoComplaints`.
- **Complaints**: `Claims_Report` (« Signaler un problème »), `Claims_View` (« Voir ma réclamation »),
  `Claims_Mine` (« Mes réclamations »), `Claims_MineEmpty`, `Claims_Category`, `Claims_Cat_PlaceOccupied|WrongInfo|Safety|Payment|Other`,
  `Claims_Description`, `Claims_Send`, `Claims_Status`, `Claims_Status_Open|InProgress|Resolved|Rejected`
  (« Ouverte / En cours / Résolue / Rejetée »), `Claims_Messages`, `Claims_MessagePlaceholder`, `Claims_MessageSend`,
  `Claims_Role_Driver|Owner|Administrator`, `Claims_Closed`, `Claims_Payment` (« Paiement »),
  `Claims_Payment_Paid|RefundInProgress|Refunded|Unpaid|Unavailable`, `Claims_Booking` (booking line), `Claims_SetStatus`.
- **Moderation**: `Moderation_Heading`, `Moderation_Filter_Parking`, `Moderation_Filter_Hidden`, `Moderation_Hide`,
  `Moderation_Restore`, `Moderation_Reason`, `Moderation_HideTitle`, `Moderation_HideBody`, `Moderation_RestoreTitle`,
  `Moderation_History`, `Moderation_Action_Hidden|Restored`, `Moderation_Complaints` (admin list heading).
- **Menu**: `Nav_MyReviews`, `Nav_MyComplaints`, `Nav_OwnerFeedback`, `Nav_Moderation`, `Nav_AdminComplaints`.
- **Errors** (one per code the API returns): `Feedback_Error_not_reviewable|already_reviewed|review_hidden|review_not_hidden|already_hidden|complaint_closed|complaint_open|invalid_transition|invalid|not_found|rate_limited`
  and the field codes `stars_range|comment_too_long|description_length|message_length|reason_length`; `Reviews_Anonymous` for an empty name.
  Run-time-built keys (category, status, role, payment, error) get a key-parity test like 008's `PricingUiTextTests`.

## Complexity Tracking

None.

## Keeping the work small (deadline)

- **No new M2 or M3 interface**: reviews and complaints use M2's `IBookingStates` and `IBookingPayments`, M1's
  `IParkingDirectory` and Core's `ICoreUserService` as they are (research R1).
- **Five implementation phases** instead of the spec's six stories: Setup & Foundation (project, schema, rules,
  interfaces, fixture), **Story A** reviews and ratings (spec US1 + US2 + the entry on « Mes réservations »),
  **Story B** Owner reply and the Owner page (US3), **Story C** complaints and their pages (US4), **Story D**
  moderation (US5), then Polish. The spec's US6 (pages) is spread over A–D, each page with its story.
- One shared `ComplaintThread` component serves the Driver, the Owner and the Administrator; one `ReviewsApi` file.
- No notifications, no photos, no export (spec out of scope).

## Decisions (D1–D6 answered by Med in P-0171, all the recommended options)

Details and the options considered in [research.md](research.md) "Decisions".

| # | Decision | Answer |
|---|---|---|
| D1 | How M4 reads booking facts and payment status | A: reuse M2's `IBookingStates.GetForPaymentAsync` and `IBookingPayments.GetAsync` as they are; no new M2 or M3 interface |
| D2 | How the cards in « Mes réservations » learn their review and complaint state | A: the client asks M4 once for the page's booking ids |
| D3 | How M2's pages get the rating | A: server-side, `IReviewsDirectory` called by `SearchService` and `AvailabilityService` |
| D4 | The moderation history when the author deletes the review | A: the history is kept (no foreign key) |
| D5 | What `IReviewTexts` returns | A: visible comments with their stars, newest first, bounded |
| D6 | Where the Owner reaches « Avis & réclamations » | A: one Owner page `/owner/avis` with a parking selector, reached from the menu |

**Review note**: Baha Eddine Trabelsi (M2 owner) reviews the M2 changes before 006 is merged: the two optional rating
fields on `ParkingResult` and `ParkingAvailability`, the two `IReviewsDirectory` calls, and the M2 client pages
(rating on the results and the parking page, the « Avis » section, the entry buttons on « Mes réservations »). Mohamed
Chaouachi (M3) only needs to know that M4 reads `IBookingPayments.GetAsync`.

The decisions changed no design in the plan: they confirm it as written (nothing was open that the plan had not already assumed).
