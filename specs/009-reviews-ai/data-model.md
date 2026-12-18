# Data model: M4 AI analysis of reviews (009)

Schema `feedback`, `FeedbackDbContext` (006), new migration `AddReviewAnalysis`. No foreign key out of the schema. Enums are
stored as `tinyint`. Shape per **D3 = A** (decided, P-0189): two tables; themes and suggestions are JSON columns and the flags are columns of the tags.

## `feedback.ReviewAnalyses` (new, one row per parking, replaced on each run)

| Column | Type | Rule |
|---|---|---|
| `Id` | `uniqueidentifier` PK | |
| `ParkingId` | `uniqueidentifier` | **unique** (`IX_ReviewAnalyses_Parking`): the last analysis only |
| `RequestedBy` | `uniqueidentifier` | the Owner who ran it (plain id) |
| `Source` | `tinyint` | `0` Rules, `1` Ai |
| `AiNote` | `nvarchar(20)` null | why it is automatic: `ai_off`, `ai_busy`, `ai_failed`, `ai_timeout`; null for AI |
| `CreatedAt` | `datetimeoffset` | |
| `ReviewCount` | `int` | number of commented reviews covered (5–50) |
| `PositivePercent`, `NeutralPercent`, `NegativePercent` | `tinyint` | whole percentages, sum 100 |
| `SummaryFr`, `SummaryEn` | `nvarchar(600)` null | AI only |
| `SuggestionsJson` | `nvarchar(max)` null | AI only: `[{"fr":"…","en":"…"}]`, 2–3 items. `max`, because JSON escaping of accents can multiply the length (3 × 2 × 200 characters, each up to 6 when escaped); serialized with the relaxed encoder so accents stay readable |
| `ThemesJson` | `nvarchar(max)` | top themes: `[{"theme":"cleanliness","count":7,"sentiment":"positive"}]`, at most 5 (short, but kept `max` like its sibling) |

The prompt, the review texts sent and the raw answer are never stored (spec FR-003).

## `feedback.ReviewTags` (new, one row per analysed review)

| Column | Type | Rule |
|---|---|---|
| `ReviewId` | `uniqueidentifier` PK | the review's id (plain column, no foreign key: the row may outlive a deleted review) |
| `AnalysisId` | `uniqueidentifier` | FK to `ReviewAnalyses`, cascade delete (replacing the analysis replaces its tags) |
| `ParkingId` | `uniqueidentifier` | index `IX_ReviewTags_Parking` |
| `Sentiment` | `tinyint` | 0 negative, 1 neutral, 2 positive |
| `Themes` | `smallint` | bit set over the 8 theme codes (cleanliness = 1, safety = 2, price = 4, access = 8, lighting = 16, availability = 32, staff = 64, other = 128); 1–3 bits |
| `Stamp` | `datetime2` | the review's `EditedAt ?? CreatedAt` (UTC) when it was analysed: a different stamp now means « changed » |
| `FlagCode` | `tinyint` null | 0 abusive, 1 insulting, 2 spam; AI analyses only |
| `FlagReasonFr`, `FlagReasonEn` | `nvarchar(120)` null | with `FlagCode` |

Constraints: `CK_ReviewTags_Themes` (`Themes` between 1 and 255); flag columns all null or all set.

## Rules

- **Replace**: running an analysis deletes the parking's `ReviewAnalyses` row (cascading its tags) and inserts the new rows in one
  serializable transaction. A run that is refused (`422`, `409`, `404`) writes nothing.
- **Current tag**: a tag is shown only when its review is still in the corpus (visible, commented, within the newest 50) and its
  `Stamp` equals the review's current stamp.
- **Flags** are read only from `Source = Ai` analyses; hiding or restoring a review deletes its tag (**D5 = A**).
- **Deleted review**: its tag stays until the next analysis replaces the rows; it is never shown (the review is not in the corpus).
- **Demo data**: sample reviews are ordinary `Reviews` rows (author = the fixed demo id); removing them also deletes the analyses
  of the two parkings.

## Entities of the spec, mapped

| Spec entity | Table |
|---|---|
| Review input | not stored |
| Review analysis, Analysis theme | `ReviewAnalyses` (`ThemesJson`) |
| Review tag, Review flag | `ReviewTags` |
| Review | `Reviews` (006, unchanged) |
