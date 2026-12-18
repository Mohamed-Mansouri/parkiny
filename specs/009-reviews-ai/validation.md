# Validation: M4 AI analysis of reviews (009)

Run P-0194 (Setup & Foundation, Stories A, B and C, Polish; Claude). Tests run in Debug on branch `009-reviews-ai`. The Release run and
the merge come later and only when Med says the feature is validated.

**The full test suite was NOT run in this run** (T023 is not done): by Med's instruction, only targeted tests ran in Debug. The Slow tests
and the Release run were not run either. SC-009 (the M1, M2, M3, 003, 006 and 007 tests still pass) is therefore only covered by the
related 006, 008 and Core tests below, not by a full run.

## Automated (targeted, Debug)

| Area | Tests | What they prove |
|---|---|---|
| Rules and codes | `Unit/Feedback/Analysis/ReviewAnalysisRulesTests` | Limits (5, 50, 500, 600, 200, 120), theme bits, sentiment, flag and source codes, theme-set validity. |
| Gate | `ReviewAnalysisGateTests` | One run per Owner, at most 2 at once, released after a failure. |
| Automatic analysis | `RuleBasedAnalyzerTests` | Stars → sentiment, FR/EN keyword themes (accents, case), no theme → `other`, at most 3 themes. |
| Numbers (D2) | `ReviewNumbersTests` | Shares by the largest remainder add up to 100 (tie order), top themes and their sentiment, computed by the server. |
| Prompt | `ReviewPromptBuilderTests` | Fixed instructions, texts between delimiters as `[n] stars=s text`, delimiters and control characters neutralised, no id or name sent. |
| Answer | `ReviewAnswerParserTests` | Strict JSON: tag count, theme sets, summary ≤ 600, suggestions ≤ 200, flags ≤ 120 with a valid code; anything else is `null`. |
| Changes | `ReviewChangeDetectorTests` | New, edited and missing tags are counted; a restored review counts as changed. |
| Corpus | `Integration/Feedback/ReviewCorpusTests` | Newest 50, visible and commented only, stamp = edit date or creation date. |
| Endpoints | `ReviewAnalysisEndpointsTests` | State, run, cache, minimum (422), `ai_off`, `ai_busy`, `ai_failed`, `ai_timeout`, `analysis_running` (409), D4 `replacedAi`, nothing logged but outcome and counts. |
| Access | `ReviewAnalysisAccessTests`, `Integration/Core/AuthorizationMatrixTests` (2 rows, endpoint count) | Another Owner `404`, Driver and anonymous refused, CSRF, rate limit 5 a minute. |
| Flags (US4) | `ReviewFlagsTests` | A flag from an AI analysis shows with its code and both reasons; none from an automatic one; `?aiFlagged=true`; hide and restore delete the tag (D5). |
| Schema | `FeedbackSchemaTests` | Seven tables, the two check constraints, unique analysis per parking, accent round trip. |
| Sample reviews (US5) | `FeedbackDemoReviewsTests`, `FeedbackDemoCommandTests` (006, unchanged) | 25 labelled reviews, 2 abusive; re-run adds nothing; `--remove` only theirs; refusals (exit 2 and 1); 006's forms unchanged. |
| Panel (UI) | `Components/Feedback/ReviewAnalysisPanelTests` | AI and automatic badges, every note, minimum with the button disabled, « Analyse… », calm line, give-up, « Réanalyser » only when offered, `replacedAi` note, language switch without a new call, 404 and 409 as calm lines. |
| Chips and filters (UI) | `ReviewChipsAndOwnerFiltersTests` | Chips only on analysed reviews, theme and sentiment filters alone and together, no-match line. |
| Administrator (UI) | `AdminModerationAiTests` | Badge and reason in FR and EN, the filter, the calm line, no badge without a flag, the hide button unchanged. |
| Texts | `Unit/Core/UiTextTests`, `Unit/Feedback/FeedbackUiTextTests` | Every literal key in both files; 8 themes, 3 sentiments, 3 flag codes, 4 note codes and the 2 new problem codes exist in FR and EN; no hard-coded text in the razor files. |

Targeted run (2026-12-18, Debug, `--filter` on `Feedback`, `UiText`, `Navigation`, `NavMenu`, `PriceSuggestion`, `AuthorizationMatrix`,
`Moderation` and `DemoCommand`): **955 passed, 0 failed, 0 skipped** (6 min 26 s). Before it, the new component tests alone: 24 passed.
The Feedback tests of 006 and the 008 `PriceSuggestions` component tests (the shared badge CSS changed) are inside that run.

No bug outside 009's new code was found by these tests.

## Waiting for Med

Browser check of [quickstart.md](quickstart.md), at 1536 × 730 and at 360 px, in French and in English, as Owner and as Administrator
(and Driver and anonymous for scenario 6):

1. With `Assistant:Provider` = `None` (the default): load the sample reviews (command below), then scenarios 2 (automatic analysis, no
   summary, chips and filters), 3 (minimum), 4 (cache and « Réanalyser »), 6 and 7. The Administrator sees no flag (automatic analyses
   never flag) and the calm line.
2. With the real CLI (`Assistant:Provider` = `ClaudeCli`, signed in): scenarios 1 (AI analysis, summary and suggestions in both languages),
   4 (a failed re-run replaces the AI analysis and says so) and 5 (the two abusive samples flagged, the filter, the hide dialog).
3. `dotnet run --project src/Parkiny.Api -- seed-feedback-demo --reviews <parkingIdA> <parkingIdB>`, again (nothing duplicated), with
   `--remove`, and with `ASPNETCORE_ENVIRONMENT=Production` (it must refuse and change nothing).
4. Check that no review text shows in the API log during an analysis.

## Known limits

- **D4**: a failed « Réanalyser » replaces a stored AI analysis by the automatic one (and its flags go); the panel says so.
- **Hide and restore** delete the review's tag, so a restored review is counted as « changed », not as « new »: the count is approximate.
- The flag on the Administrator's list is the review's **current** AI tag only; an edited review has none until the next analysis.
- With the AI off no review is ever flagged (the rules do not judge tone).

## Responsive (CSS review, to check by eye)

- **1536 × 730**: the panel sits under the picker; the button and the badge fit in the first screen; the shares are three rows with a bar
  each; the filters sit on one line above the reviews.
- **360 px**: one column; the head and the chips wrap; the filters stack; « Analyser les avis » is full width; the admin filter checkbox
  wraps under the page filter. No fixed widths were added, so no horizontal scroll is expected.
