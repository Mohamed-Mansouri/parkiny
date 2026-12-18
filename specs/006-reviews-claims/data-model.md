# Data model: M4 Reviews & Complaints (006)

Schema `feedback`, `FeedbackDbContext` (migration history table in the same schema), migration `InitialFeedback`.
Every id of another module (booking, parking, user) is a plain column with no foreign key (constitution I). Enums are
stored as `tinyint`. Dates are `datetimeoffset` for events and `datetime2` (UTC) for the booking slot snapshot, as in M2.

## Review (`feedback.Reviews`)

| Column | Type | Rule |
|---|---|---|
| `Id` | `uniqueidentifier` PK | |
| `BookingId` | `uniqueidentifier` | **unique index** (one review per booking, FR-002) |
| `ParkingId` | `uniqueidentifier` | from the booking at creation |
| `AuthorId` | `uniqueidentifier` | the Driver; kept here, never returned to others |
| `Stars` | `tinyint` | check 1–5 |
| `Comment` | `nvarchar(500)` null | trimmed; empty → null (FR-003) |
| `BookingStartUtc`, `BookingEndUtc` | `datetime2` | snapshot of the slot, to list the review without calling M2 |
| `CreatedAt` | `datetimeoffset` | the list order |
| `EditedAt` | `datetimeoffset` null | set by an edit; the review keeps its place |
| `IsHidden` | `bit` default 0 | current moderation state (the history is in `ReviewModerations`) |

Indexes: unique `(BookingId)`; `(ParkingId, IsHidden, CreatedAt DESC)` for the public list and the rating;
`(AuthorId, CreatedAt DESC)` for « Mes avis ».

## Review reply (`feedback.ReviewReplies`)

| Column | Type | Rule |
|---|---|---|
| `Id` | PK | |
| `ReviewId` | FK → `Reviews`, **unique**, cascade delete | one public reply per review; deleting the review deletes it |
| `OwnerId` | `uniqueidentifier` | the Owner who wrote it (name read live from Core) |
| `Text` | `nvarchar(500)` | 1–500 after trimming |
| `CreatedAt`, `EditedAt?` | `datetimeoffset` | |

A reply stays stored while its review is hidden (it is not shown) and comes back with a restore.

## Review moderation entry (`feedback.ReviewModerations`)

| Column | Type | Rule |
|---|---|---|
| `Id` | PK | |
| `ReviewId` | `uniqueidentifier`, index | no foreign key: the history is kept if the author deletes the review (decision D4, P-0171) |
| `Action` | `tinyint` | `Hidden = 0`, `Restored = 1` |
| `Reason` | `nvarchar(300)` null | 5–300 for a hide, null for a restore |
| `AdminId` | `uniqueidentifier` | name read live from Core |
| `At` | `datetimeoffset` | |

Hiding writes an entry and sets `Review.IsHidden = true` in one transaction; restoring does the opposite. The
author sees the reason of the latest `Hidden` entry while the review is hidden.

## Complaint (`feedback.Complaints`)

| Column | Type | Rule |
|---|---|---|
| `Id` | PK | |
| `BookingId` | `uniqueidentifier` | any booking of the Driver (clarify Q1) |
| `ParkingId` | `uniqueidentifier` | from the booking; the Owner is found through M1 |
| `DriverId` | `uniqueidentifier` | |
| `Category` | `tinyint` | `PlaceOccupied`, `WrongInfo`, `Safety`, `Payment`, `Other` |
| `Description` | `nvarchar(1000)` | 10–1000 after trimming |
| `Status` | `tinyint` | `Open = 0`, `InProgress = 1`, `Resolved = 2`, `Rejected = 3` |
| `BookingStartUtc`, `BookingEndUtc` | `datetime2` | slot snapshot |
| `CreatedAt` | `datetimeoffset` | |
| `StatusChangedAt`, `StatusChangedBy` | `datetimeoffset` null, `uniqueidentifier` null | last change |

Indexes: **filtered unique** `(BookingId) WHERE Status IN (0, 1)` (one non-closed complaint per booking, FR-010);
`(ParkingId, Status, CreatedAt DESC)` for the Owner; `(DriverId, CreatedAt DESC)`; `(Status, CreatedAt DESC)` for the Administrator.

## Complaint message (`feedback.ComplaintMessages`)

| Column | Type | Rule |
|---|---|---|
| `Id` | PK | |
| `ComplaintId` | FK → `Complaints`, cascade delete | |
| `AuthorId` | `uniqueidentifier` | name read live from Core |
| `AuthorRole` | `tinyint` | `Driver`, `Owner`, `Administrator` (the role used for this message, set by the endpoint group) |
| `Text` | `nvarchar(1000)` | 1–1000 after trimming |
| `CreatedAt` | `datetimeoffset` | the conversation order (oldest first); index `(ComplaintId, CreatedAt)` |

The Driver's description is the complaint's first message in the UI but is stored on the complaint.

## Not stored

- **Rating summary** (`RatingSummary`): computed from visible reviews on each call.
- **Last message date** of a complaint (`LastMessageAt` of the lists): the latest message's `CreatedAt`, or the complaint's
  `CreatedAt` when it has none; computed on read.
- **Payment line** of a `Payment` complaint: read from M3 on each view, never copied.
- **Author display name** of a public review: `ReviewerName(displayName)` computed at read time from Core's live name.

## State rules

- Review: visible ⇄ hidden (only the Administrator); edit only while visible; delete any time by the author.
- Complaint: `ComplaintRules.CanMove(from, to)`: `Open → InProgress | Rejected`, `InProgress → Resolved | Rejected`; final statuses accept no message and no move.

## Test infrastructure

`SqlServerFixture` gets `CreateFeedbackDbContext()` (with the 180 s command timeout), migrates it with the others and
`ResetAsync` deletes `feedback.*` first (messages, complaints, moderations, replies, reviews). `ParkinyApiFactory`
needs no change (the shared connection string already reaches the new context).
