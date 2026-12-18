# Validation: M4 Reviews & Complaints (006)

Run P-0181 (Polish, Claude). Tests run in Debug on branch `006-reviews-claims`; the Release run and the merge come later
and only when Med says the feature is validated.

## Automated (all in `dotnet test tests/Parkiny.Tests`, default filter `Category!=Slow`)

| Area | Tests | What they prove |
|---|---|---|
| Schema (M4) | `Integration/Feedback/FeedbackSchemaTests` | Tables, filtered unique index (one non-final complaint per booking), no foreign key from the moderation history to the review. |
| Rules | `Unit/Feedback/FeedbackRulesTests`, `ComplaintRulesTests` | Lengths (comment 500, description 10–1000, message 1000, reason 5–300, reply 500), reviewer name, average to one decimal half up, the complaint transitions. |
| Reviews: eligibility | `Integration/Feedback/ReviewEligibilityTests` | A theory over the eight booking states: only an ended, checked-in booking is reviewable (`not_reviewable` otherwise); another Driver's booking 404; one review per booking, also for simultaneous requests (`already_reviewed`). |
| Reviews: endpoints | `ReviewEndpointsTests` | Create, edit (« modifié »), delete (the booking can be reviewed again), the public list (20 a page, star filter, totals), only published parkings, `booking-states`. |
| Owner reply | `ReplyTests` | One reply per review (the second call edits), only the parking's Owner, no Owner call edits or deletes a review, none on a hidden review, the Owner's list holds active parkings only. |
| Directory and texts (M4 → others) | `ReviewsDirectoryTests`, `FeedbackAccessTests` | `IReviewsDirectory` averages visible reviews only (one call for several parkings), `IReviewTexts` returns visible comments only, access to M1, core and `IBookingPayments`. |
| Ratings in M2 | `Integration/Bookings/SearchRatingTests` | The search and the parking page carry the rating; if M4 fails they answer without it. |
| Complaints: filing | `ComplaintTests` | Accepted on a booking in each of the eight states, another Driver's booking 404, one non-final per booking (`complaint_open`, also for simultaneous requests), a new one after Résolue or Rejetée, field errors, the slot snapshot. |
| Complaints: access | `ComplaintAccessTests` | Driver sees only their own, the Owner only those of their parkings (by id even if the parking is archived), another Owner 404, the Administrator all; conversation order and roles; `complaint_closed`; suspended user 403. |
| Complaints: status | `ComplaintStatusTests` | Every accepted move and every refused one (`invalid_transition`), only the Administrator, who and when recorded (SC-005). |
| Complaints: payment line | `ComplaintPaymentTests` | Paid, RefundInProgress, Refunded, Unpaid, Unavailable when the port fails (the complaint still opens), no line for other categories, a spy proves no refund or payment call is made. |
| Moderation | `ModerationTests` | Reason 5–300; a hidden review leaves the public list, the count, the average and `IReviewTexts` (SC-003); its author sees it hidden with the reason, can delete it, can't edit it (`review_hidden`); no reply to it; restore brings it back with its reply; `already_hidden` / `review_not_hidden` add no history; the history survives the deletion of the review (D4). |
| UI | `Components/Feedback/*` (`ReviewFormTests`, `ReviewsSectionTests`, `MyReviewsTests`, `MyReviewsHiddenTests`, `OwnerFeedbackTests`, `ComplaintFormTests`, `ComplaintThreadTests`, `MyComplaintsTests`, `AdminModerationTests`, `BookingCardReviewButtonsTests`, `BookingCardComplaintButtonsTests`) | Forms and their errors, loading, empty and error states, the dialogs, the buttons for the eight booking states, French and English. |
| Access (matrix) | `Integration/Core/AuthorizationMatrixTests` | All 23 calls #1–#23: every caller gets exactly the access the contract gives; no CSRF header → 403. |
| Menu | `Unit/Core/NavigationTests` | `Nav_MyReviews`, `Nav_MyComplaints` (Driver), `Nav_OwnerFeedback` (Owner), `Nav_AdminComplaints`, `Nav_Moderation` (Administrator). |
| Texts (T044) | `Unit/Core/UiTextTests` (every literal key, FR = EN), `Unit/Feedback/FeedbackUiTextTests` (run-time keys: categories, statuses, roles, payment lines, moderation actions, error codes; `Reviews_*`, `Claims_*`, `Moderation_*`, `Owner_*`, `Feedback_*` in both files with the same placeholders) | No hard-coded text in the `Modules/Reviews` razor files. |

## Result of the runs (2026-12-18, Debug, P-0181)

Default filter (`Category!=Slow`): 2395 tests, 2391 passed, 3 failed, 1 skipped (the real-CLI test, skipped as before). The 3
failures are SQL timeouts under load, outside 006, in `Integration/Core/AdminEndpointsTests`
(`Admin_suspending_themselves_gets_self_action_forbidden` and two cases of
`Set_roles_with_no_role_or_unknown_or_repeated_role_is_400`, after 9 to 15 minutes of the run). The class re-run alone: 25 passed,
0 failed. Left for a separate "bug" prompt (the same load pattern as the 2 failures noted in 008's validation).
`SuggestionFilterPerformanceTests`, which failed once in P-0178 to P-0179, passed in this run.

`Category=Slow` (once): 3 passed, 0 failed.

The M1, M2, M3 (005, 008), 003 and 007 tests all pass apart from the load timeouts above (SC-008). The Release run and the merge
were not done.

## Waiting for Med

Browser check of [quickstart.md](quickstart.md), at 1536 × 730 and at 360 px, in French and in English, with each role:

1. **Driver**: scenarios 1 to 3 and 5 (review an ended booking, edit, delete, ratings in « Trouver une place » and on the parking
   page, « Signaler un problème » on bookings in several states, the payment line of a « Paiement » complaint, « Mes
   réclamations »). Check that no review button shows on an upcoming, cancelled or no-show booking, and that « Voir ma réclamation »
   replaces « Signaler un problème » while a complaint is open.
2. **Owner**: scenario 4 and the « Réclamations » tab of scenario 6 (reply, edit the reply, the status filter, the open count in the
   parking selector); the Owner can't edit or delete a review.
3. **Administrator**: scenario 6 (the status buttons, closed complaint) and scenario 7 (hide with a reason, restore, history; the
   review leaves and comes back in the public list and the average; the author's page shows « Masqué par l'administrateur »).
4. At **360 px**: cards stacked, buttons full width, no horizontal scroll, the stars on one line, the dialog fits.
5. Switch **FR / EN** on every page above and read the texts once (statuses, roles, errors).
6. A suspended user and a user of another role get the denied page, not a broken page.

## Hand-over to Baha Eddine Trabelsi (M2 owner)

006 changes M2 in small, additive ways (nothing in 004's endpoints, tables or rules changed). To review:

| File | What |
|---|---|
| `src/Parkiny.Shared/Bookings/BookingDtos.cs` | The optional fields `RatingAverage` and `ReviewCount` on `ParkingResult` and `ParkingAvailability` (default empty; old clients still work). |
| `src/Parkiny.Api/Modules/Bookings/Search/SearchService.cs` | One `IReviewsDirectory.GetRatingsAsync` call for the whole page of results; any failure leaves the ratings empty and the search answers. |
| `src/Parkiny.Api/Modules/Bookings/Flow/AvailabilityService.cs` | The second `IReviewsDirectory` call, for the one parking; same failure rule. |
| `src/Parkiny.Client/Modules/Bookings/Pages/Search.razor`, `ParkingBooking.razor`, `_Imports.razor` | The rating badge on a result and on the parking page, and the « Avis » section. |
| `src/Parkiny.Client/Modules/Bookings/Components/BookingCard.razor` | **T036**: « Laisser un avis » / « Modifier mon avis » (ended bookings) and « Signaler un problème » / « Voir ma réclamation » (every card), shown only once the states are known. |
| `src/Parkiny.Client/Modules/Bookings/Pages/MyBookingsPage.razor` | **T036**: one `booking-states` call for the bookings of the page (at most 50), the review and complaint forms under a card, the confirmation lines. |
| `tests/Parkiny.Tests/Integration/Bookings/SearchRatingTests.cs`, `Components/Feedback/BookingCardReviewButtonsTests.cs`, `BookingCardComplaintButtonsTests.cs` | Their tests. |

Not part of this hand-over: the Release run and the merge of 006 into `main`.

## Note for Mohamed Chaouachi (M3 owner)

M4 only **reads** M2's `IBookingPayments` (the payment state of a booking, for a « Paiement » complaint). It never calls the refund
hook or changes a payment, and nothing in M3's code or tables changed.

## Responsive (CSS review, to check by eye)

- **1536 × 730**: cards in one centered column (`page-narrow`), the review and complaint forms under their card, the moderation
  list and the complaint thread full width of the column.
- **360 px**: one column everywhere; the action buttons of a review or complaint card stack at full width (≤ 480 px); the stars
  row and the status chip stay on one line; the hide dialog uses the standard `ConfirmDialog` width. No fixed widths were
  added, so no horizontal scroll is expected.
