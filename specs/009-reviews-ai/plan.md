# Implementation Plan: M4 AI analysis of reviews (Analyse IA des avis)

**Branch**: `009-reviews-ai` | **Date**: 2026-12-18 | **Spec**: [spec.md](spec.md)
**Owner**: Alae Yakoubi (M4) | **Other-module review points**: none planned (see Constitution Check)

## Summary

On « Avis & réclamations » (`/owner/avis`) the Owner presses « Analyser les avis » for a parking. The API reads the
parking's latest visible reviews **that have a comment** (at most 50) through an id-bearing reader inside M4 (same rule as
`IReviewTexts`), cuts each text to 500 characters and sends the AI **only the position number, the stars and the text**
between delimiters, through 007's runner (`IAssistant`, locked-down `claude -p`). The answer is read strictly against a fixed
JSON schema; the server then **computes every number itself** (shares, theme counts, theme sentiments, top themes) from the
validated per-review tags. With fewer than 5 commented reviews nothing is called or stored. When the AI is off, busy, slow,
failing or rejected, a rule-based analysis (stars → sentiment, FR/EN keyword list → themes) takes its place, labelled
« Analyse automatique (sans IA) », with no summary, no suggestions and no flags. The last analysis of each parking is stored
(source, date, reviews covered, per-review tags, flags) and shown at once on later visits; « Réanalyser » appears when the set
of analysed reviews changed. The review list shows sentiment and theme chips with filters. The Administrator's moderation
page shows « Signalé par l'IA » from the last stored **AI** analysis of each parking, or one calm line when there is none; it
never hides anything. The Development-only `seed-feedback-demo` command of 006 gets a second form that adds about 25 labelled
sample reviews across 2 parkings.

## Technical Context

**Language/Version**: C# 14 / .NET 10 (API, Blazor WebAssembly client, shared library)
**Primary Dependencies**: ASP.NET Core minimal APIs, MudBlazor, EF Core (SQL Server), the Claude Code CLI on the demo machine
(as 003, 007, 008). No new package.
**Storage**: two new tables in M4's schema `feedback` and `FeedbackDbContext`, one new migration `AddReviewAnalysis`
(data-model.md). Nothing of the prompt, the review texts sent or the raw answer is stored or logged (FR-003).
**Testing**: xUnit unit tests, integration tests on the real API (`ParkinyApiFactory`, SQL Server Express) with the existing
`FakeAssistant`, bUnit component tests, the authorization matrix (two rows added), key-parity tests.
**Target Platform**: the existing API + WASM client.
**Project Type**: web application (modular monolith): `Parkiny.Api` module Reviews (`Analysis/`), `Parkiny.Client` module
Reviews, `Parkiny.Shared/Feedback`.
**Performance Goals**: the server answers within 20 s in every case (the gate is taken just before the AI call; the AI call is
killed at 18 s, `Reviews:Ai:TimeoutSeconds`, then the rules answer); the page shows « Analyse… » and a calm line after 5 s.
**Constraints**: constitution IV (AI proposes, human decides, fallback), no personal data to the AI (FR-002), one AI run at a
time per user and at most 2 at once for this feature (FR-003), FR/EN resources, 360 px, M4 reads no other module's tables.
**Scale/Scope**: university demo; 2 new endpoints and 1 changed, 2 tables, 1 CLI form, 1 panel, 1 chips component.

## Constitution Check

*GATE: checked before research and again after design.*

| Principle | How this plan meets it | Status |
|---|---|---|
| I. Modular ownership | Both new tables live in schema `feedback` and `FeedbackDbContext`; no foreign key out (ids are plain columns, as 006). Reviews are read from M4's own tables. The runner is consumed as a service seam (`IAssistant`), exactly as 008 did; nothing in M1, M2, M3 or Core changes. Demo reviews are written only into M4's tables (reviews hold ids as plain columns), so no M2 seeder is touched. | Pass |
| II. Security by default | Owner group (policy `ParkingOwner`) and Administrator group (policy `Administrator`), never `IsInRole`; ownership by `IParkingDirectory` through `FeedbackAccess` (`404` otherwise); CSRF header on the POST; rate limit 5 per minute per user on the run. `claude` is started by the unchanged runner (`ArgumentList`, no shell, prompt on **stdin**, no tools, no MCP, no saved session, empty temp folder). The prompt holds no name, e-mail, plate, id, date or parking name. Nothing sent or received is logged. The demo form refuses outside Development. | Pass |
| III. FR/EN, accessible, responsive | All text in `UiText.resx` / `UiText.en.resx` (keys `ReviewAi_*`); the API returns codes; AI texts come in both languages. `aria-live` on the analysing line; panel, chips and filters stack at 360 px. | Pass |
| IV. AI suggests, human decides, fallback | **"Saved" and "shown to other users", read literally**: the analysis is stored only as a proposal, visible to the requesting Owner alone; the flags are proposals visible to the Administrator alone, who is the human who validates (the AI never hides anything). Nothing is applied, as with 003, 007 and 008 (008 stores its suggestions the same way). The analysis changes nothing: no review, reply, rating or moderation state is written by it. It is shown only to the parking's Owner (analysis, chips) and to Administrators (flags); never to Drivers or the public. The rule-based analysis is the mandatory fallback on the same screen. Flags never hide: the Administrator hides with 006's flow. | Pass |
| V. Tests | Unit: input privacy and limits, prompt, parser, validation and derived numbers, rules and keywords, change detection. Integration: both endpoints with authorization (matrix), timeout, invalid-output, busy and off paths with `FakeAssistant`, caching, the minimum, flags on the Admin list, the demo form. bUnit: panel, chips, filters, badges, Admin flag badge. | Pass |

Post-design re-check (after data-model.md and contracts/): no change, all Pass. Two small touches inside M4's own 006 code are
listed in research.md R8 (moderation drops a review's tag and flag; the Admin list DTO gets two trailing optional fields).
No complexity to justify.

## Project Structure

### Documentation (this feature)

```text
specs/009-reviews-ai/
├── spec.md, plan.md, research.md, data-model.md, quickstart.md, tasks.md (later)
├── contracts/api.md          # the 2 new calls and the changed Admin call, codes, access
├── contracts/review-ai.md    # the CLI run, prompt, answer schema, validation, derived numbers, rules and keywords
├── contracts/services.md     # reuse of IAssistant, the id-bearing reader, the demo form
└── checklists/requirements.md
```

### Source Code

```text
src/Parkiny.Api/Modules/Reviews/                        # M4 only (no change in M1, M2, M3, Core)
├── Analysis/
│   ├── ReviewAiOptions.cs            # section "Reviews:Ai": TimeoutSeconds 18, MaxConcurrent 2
│   ├── ReviewAnalysisGate.cs         # one AI run per user, cap 2, taken just before the AI call (own gate, like 008's)
│   ├── ReviewCorpus.cs               # id-bearing read of the commented visible reviews (same rule as IReviewTexts), newest 50
│   ├── ReviewPromptBuilder.cs, review-prompt.txt   # embedded prompt; sanitises and numbers the texts
│   ├── ReviewAnswerParser.cs         # strict JSON → validated answer or null
│   ├── ReviewNumbers.cs              # shares (largest remainder), theme counts and sentiments, top themes
│   ├── RuleBasedAnalyzer.cs, ReviewKeywords.cs     # stars → sentiment; FR/EN keywords → themes
│   ├── ReviewAnalysisService.cs      # get state, run, replace, change detection
│   └── ReviewAnalysisEndpoints.cs    # 2 Owner calls
├── Data/ReviewAnalysis.cs, ReviewTag.cs, FeedbackDbContext.cs (+ 2 DbSets), Migrations/…AddReviewAnalysis
├── Moderation/ModerationService.cs   # list adds the flag + filter; hide/restore drops the review's tag
├── Complaints, Reviews/…             # unchanged
├── Demo/FeedbackDemoCommand.cs       # second form: `--reviews <parkingA> <parkingB> [--remove]`
└── ReviewsModule.cs                  # registers options, gate, service, rate limit, endpoints

src/Parkiny.Shared/Feedback/ReviewAnalysisDtos.cs, ReviewAnalysisRules.cs   # DTOs, theme and sentiment sets, limits, codes
src/Parkiny.Client/Modules/Reviews/
├── Components/ReviewAnalysisPanel.razor   # button, notes, badge, summary, shares, themes, suggestions, « Réanalyser »
├── Components/ReviewChips.razor           # sentiment + theme chips of one review
├── Pages/OwnerFeedback.razor              # hosts the panel; chips and the two filters on the review list
├── Pages/AdminModeration.razor            # « Signalé par l'IA » badge, filter, calm line
└── ReviewsApi.cs                          # 2 calls + the flag filter
src/Parkiny.Client/wwwroot/css/app.css     # .badge-ai / .badge-auto made reusable (today scoped to .price-suggestions), chips
src/Parkiny.Client/Resources/UiText.resx, UiText.en.resx   # ReviewAi_* keys

tests/Parkiny.Tests/
├── Unit/Feedback/Analysis/*Tests.cs  (prompt, parser, numbers, rules, change detection, ui text)
├── Integration/Feedback/ReviewAnalysisEndpointsTests.cs, ReviewAnalysisAccessTests.cs, FeedbackDemoReviewsTests.cs
└── Components/Feedback/ReviewAnalysisPanelTests.cs, ReviewChipsTests.cs (+ AdminModerationTests additions)
README.md                             # « Analyse IA des avis (009) » incl. the claude -p lock-down and the demo form
```

**Structure Decision**: existing modular monolith; all new code is inside M4's `Reviews` folders (API, client, shared); the only
reuse of another module is the `IAssistant` seam of M2's `Assistant` folder, consumed unchanged as 008 does.

## FR/EN keys (`UiText.resx` / `UiText.en.resx`, same set in both; the key-parity tests check it)

`ReviewAi_Heading`, `ReviewAi_Intro` (nothing is changed until you decide), `ReviewAi_Analyse` (« Analyser les avis »),
`ReviewAi_Reanalyse` (« Réanalyser »), `ReviewAi_Analysing`, `ReviewAi_SlowLine`, `ReviewAi_BadgeAi` (« Proposé par l'IA »),
`ReviewAi_BadgeAuto` (« Analyse automatique (sans IA) »), `ReviewAi_NoteAiOff|AiBusy|AiFailed|AiTimeout`, `ReviewAi_NoteReplaced` (the automatic analysis replaced the previous AI one, D4),
`ReviewAi_NotEnough` (« Pas assez d'avis pour analyser »), `ReviewAi_NotEnoughCount` (« {0} avis avec commentaire, {1} minimum »),
`ReviewAi_BasedOn` (« Basé sur {0} avis »), `ReviewAi_NewReviews` (« {0} nouvel avis depuis l'analyse » / plural),
`ReviewAi_ChangedReviews`, `ReviewAi_Summary`, `ReviewAi_Shares`, `ReviewAi_Positive|Neutral|Negative`, `ReviewAi_Themes`,
`ReviewAi_ThemeLine` (theme · count · sentiment), `ReviewAi_Theme_Cleanliness|Safety|Price|Access|Lighting|Availability|Staff|Other`,
`ReviewAi_Suggestions`, `ReviewAi_NoSummaryAuto` (calm line for the automatic analysis), `ReviewAi_FilterTheme`,
`ReviewAi_FilterSentiment`, `ReviewAi_FilterAll`, `ReviewAi_Running`, `ReviewAi_LoadError`, `ReviewAi_AdminBadge`
(« Signalé par l'IA »), `ReviewAi_AdminFilter` (« Signalés par l'IA »), `ReviewAi_AdminNoAnalysis` (the calm line),
`ReviewAi_Flag_Abusive|Insulting|Spam`. The API returns codes (`analysis_running`, `not_enough_reviews`, the `aiNote` values,
theme and sentiment codes, flag codes); texts written by the AI come in both languages in the payload.

## Complexity Tracking

None.

## Keeping it small (deadline)

Five spec stories become **three task phases** after a short foundation: (A) Owner analysis, covering spec US1 + US2 + US3 because
they are one endpoint pair, one service, one panel (the fallback, the minimum and the cache are branches of the same call);
(B) Administrator flags (US4); (C) demo form and documentation (US5). Result: **23 tasks** (tasks.md): Foundation 4 (shared types,
entities and migration, options and gate, reader), Phase A 12 (rules, numbers, prompt, parser, service, endpoints, tests, client,
keys, bUnit), Phase B 3 (service and DTO change, tests, page), Phase C 2 (demo form, README), Polish 2 (validation.md, final run).
One ticket per phase on Jira, as for 006.

## Decisions (D1–D7 answered by Med in P-0189, all the recommended options)

Details in [research.md](research.md) "Decisions".

| # | Decision | Answer |
|---|---|---|
| D1 | The id-bearing read | A: internal `ReviewCorpus` in M4, tested against `IReviewTexts`; `IReviewTexts` unchanged |
| D2 | The counts | A: computed by the server from the validated per-review tags; the AI returns no counts |
| D3 | Storage | A: two tables, `ReviewAnalyses` (JSON for themes and suggestions) and `ReviewTags` (flags included) |
| D4 | Failed « Réanalyser » with an AI analysis stored | A: the automatic analysis replaces it, and the UI says so (`replacedAi`, key `ReviewAi_NoteReplaced`) |
| D5 | Hide and restore | A: `ModerationService` also deletes the review's tag |
| D6 | Summary strictness | A: exactly 3 or 4 sentences, at most 600 characters |
| D7 | Demo form | A: `seed-feedback-demo --reviews <parkingA> <parkingB> [--remove]`; 006's forms unchanged |

**What the decisions changed in the plan**: nothing structural (all are the recommended options already planned); D4 adds one
response field and one UI note, listed below.
