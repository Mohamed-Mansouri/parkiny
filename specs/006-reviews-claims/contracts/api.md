# API contract: reviews and complaints (M4, 006)

Base `/api/feedback`. Errors are problem details with a `type` code; the UI text comes from the resource files
(`Feedback_Error_<code>`). Writes need the CSRF header. Money is not involved. Dates are UTC (`DateTime`), shown by
the client in Tunisia time (`TunisTime`). A resource that is not the caller's, or an id that does not exist, is `404 not_found`. A caller without the role of a
group is `403` by the policy (an Owner or an Administrator on a Driver route), a suspended user is `403` on every call
(the public ones included), anonymous `401`. Lists are 20 per page (`page` from 1).

Common codes: `400 invalid` (with `errors`: field → code, e.g. `stars_range`, `comment_too_long`, `description_length`,
`message_length`, `reason_length`), `404 not_found`, `429` (writes: 20 per minute per user).

## Public (any signed-in, active user)

| # | Call | Success | Errors |
|---|---|---|---|
| 1 | `GET /parkings/{parkingId}/reviews?stars=1..5&page=1` | `200` `ReviewPage`: `Summary` (`Average` 1 decimal or null, `Count`, `PerStar[5]`: always the parking's totals, not the filter) and `Items` (`ReviewDto`: `Id`, `Stars`, `Comment`, `AuthorName` « Sami B. », `CreatedAt`, `Edited`, `Reply?`), `HasMore`. Visible reviews only, newest first. | `404` unknown parking, or one that is not published (archived or draft) |

`ReviewDto.Reply`: `OwnerName`, `Text`, `At`, `Edited`. No e-mail, plate, user id or booking id anywhere.

## Driver (`/driver`, policy `Driver`)

| # | Call | Body | Success | Errors |
|---|---|---|---|---|
| 2 | `GET /reviews` | | `200` `MyReviewDto[]` newest first: review fields + `ParkingName`, booking `StartUtc`/`EndUtc`, `Hidden`, `HiddenReason?`, `Reply?` | |
| 3 | `POST /bookings/{bookingId}/review` | `{stars, comment?}` | `201` `MyReviewDto` | `404` (not this Driver's booking), `409 not_reviewable` (status is not `Ended`), `409 already_reviewed`, `400` |
| 4 | `PUT /reviews/{id}` | `{stars, comment?}` | `200` `MyReviewDto` (`Edited` set) | `404`, `409 review_hidden`, `400` |
| 5 | `DELETE /reviews/{id}` | | `204` (reply and nothing else go with it) | `404` |
| 6 | `GET /booking-states?ids=a,b,…` (max 50) | | `200` `BookingFeedbackState[]`: `BookingId`, `ReviewId?`, `OpenComplaintId?` for the caller's bookings only | `400` |
| 7 | `GET /complaints` | | `200` `ComplaintSummaryDto[]` newest first: `Id`, `BookingId`, `ParkingName`, `Category`, `Status`, `CreatedAt`, `LastMessageAt` (the date of the latest message, or `CreatedAt` when there is none; computed, not stored) | |
| 8 | `POST /bookings/{bookingId}/complaints` | `{category, description}` | `201` `ComplaintDto` (status `Open`) | `404`, `409 complaint_open`, `400` |
| 9 | `GET /complaints/{id}` | | `200` `ComplaintDto` | `404` |
| 10 | `POST /complaints/{id}/messages` | `{text}` | `201` `ComplaintMessageDto` | `404`, `409 complaint_closed`, `400` |

`ComplaintDto`: `Id`, `BookingId`, `ParkingId`, `ParkingName`, `DriverName`, `Category`
(`PlaceOccupied|WrongInfo|Safety|Payment|Other`), `Description`, `Status` (`Open|InProgress|Resolved|Rejected`), `CreatedAt`,
`BookingStartUtc`, `BookingEndUtc`, `Messages[]` (`Id`, `AuthorRole` `Driver|Owner|Administrator`, `AuthorName`, `Text`,
`At`; oldest first), and, only for category `Payment`, `Payment` (`ComplaintPaymentDto`: `State` of type `ComplaintPaymentState` = `Paid|RefundInProgress|Refunded|Unpaid|Unavailable`,
`AmountMillimes?`). `Unavailable` when M3 does not answer; the call still succeeds.

## Owner (`/owner`, policy `ParkingOwner`; the parking must be the caller's, `404` otherwise)

| # | Call | Body | Success | Errors |
|---|---|---|---|---|
| 11 | `GET /parkings` | | `200` `{Id, Name, OpenComplaints}[]` the Owner's parkings (not archived) | |
| 12 | `PUT /reviews/{id}/reply` | `{text}` | `200` `ReplyDto` (creates, or edits and sets `Edited`) | `404` (review of another parking), `409 review_hidden`, `400` |
| 13 | `GET /parkings/{parkingId}/complaints?status=&page=` | | `200` `ComplaintSummaryDto[]` (+ `DriverName`) | `404` |
| 14 | `GET /complaints/{id}` | | `200` `ComplaintDto` | `404` |
| 15 | `POST /complaints/{id}/messages` | `{text}` | `201` | `404`, `409 complaint_closed`, `400` |

The Owner's page lists active parkings only (#11), so no page links to an archived parking; the calls by id (#13, #14, #15)
still answer for an archived parking the Owner owns. They never see another parking's. No call edits or
deletes a review.

## Administrator (`/admin`, policy `Administrator`)

| # | Call | Body | Success | Errors |
|---|---|---|---|---|
| 16 | `GET /reviews?parkingId=&hidden=true\|false&page=` | | `200` `AdminReviewDto[]` (review + `ParkingName`, `AuthorName`, `Hidden`, `Reply?`) newest first | |
| 17 | `POST /reviews/{id}/hide` | `{reason}` (5–300) | `200` `AdminReviewDto` | `404`, `409 already_hidden`, `400 reason_length` |
| 18 | `POST /reviews/{id}/restore` | | `200` `AdminReviewDto` | `404`, `409 review_not_hidden` |
| 19 | `GET /reviews/{id}/history` | | `200` `ModerationEntryDto[]` oldest first: `Action` (`Hidden|Restored`), `Reason?`, `AdminName`, `At` | `404` |
| 20 | `GET /complaints?status=&parkingId=&page=` | | `200` `ComplaintSummaryDto[]` | |
| 21 | `GET /complaints/{id}` | | `200` `ComplaintDto` | `404` |
| 22 | `POST /complaints/{id}/messages` | `{text}` | `201` | `404`, `409 complaint_closed`, `400` |
| 23 | `POST /complaints/{id}/status` | `{status}` | `200` `ComplaintDto` | `404`, `409 invalid_transition` (also for the same status or a final one) |

## Rules checked by the service

- **Review eligibility** (calls 3): `IBookingStates.GetForPaymentAsync(driverId, bookingId)` returns the booking only
  if it is the caller's; `BookingRules.StatusAt(state, start, end, now)` must be `Ended` (checked in, slot over).
- **One review per booking**: unique index on `BookingId`; a lost race maps to `409 already_reviewed`.
- **Visible**: `Review.IsHidden = false`. Hidden reviews leave call 1, the rating and `IReviewTexts`.
- **Complaint on any booking of the Driver**, in any state (clarify Q1); a booking that is not theirs is `404`.
- **Status**: `Open → InProgress | Rejected`, `InProgress → Resolved | Rejected`, nothing else; each change records who and when.
- **Messages**: allowed to the complaint's Driver, the Owner of its parking and any Administrator while the status is not final.
