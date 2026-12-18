# Quickstart: 009 AI analysis of reviews

Prerequisites: SQL Server Express and the API as in [006 quickstart](../006-reviews-claims/quickstart.md). The AI is optional: with
`Assistant:Provider` = `None` (the default) every analysis is the automatic one. To try the AI, sign in to the Claude Code CLI on the
machine and set `Assistant:Provider` to `ClaudeCli` (as for 003, 007 and 008). Start the API in Development: it applies the
`AddReviewAnalysis` migration with the others.

## Run

1. Two published parkings (an Owner with a parking and an Administrator, as in 006). Add sample reviews:

   ```powershell
   dotnet run --project src/Parkiny.Api -- seed-feedback-demo --reviews <parkingIdA> <parkingIdB>
   dotnet run --project src/Parkiny.Api -- seed-feedback-demo --reviews <parkingIdA> <parkingIdB> --remove
   ```

   About 25 labelled sample reviews (2 abusive). Run twice: nothing is duplicated. `--remove` deletes them and the analyses of those
   parkings, never real reviews or the `AVIS-` demo bookings of 006.

## Scenarios

1. **Analysis**: the Owner opens « Avis & réclamations » → the parking → « Analyser les avis ». « Analyse… » shows, then the panel with
   « Proposé par l'IA » (or « Analyse automatique (sans IA) »), the summary, the shares, the top themes, 2–3 suggestions, « Basé sur N
   avis ». Each review in the list shows a sentiment chip and theme chips. Filter by theme « Prix » and sentiment « Négatif ».
2. **Fallback**: with `Assistant:Provider` = `None` (or the CLI missing, or the call killed at 18 s) the same screen shows the automatic
   analysis: no summary, no suggestions, a calm line, the chips and filters still work.
3. **Minimum**: on a parking with 4 commented reviews the page says « 4 avis avec commentaire, 5 minimum » and the button is disabled.
4. **Cache**: reload the page: the stored analysis shows at once, no AI call. Add a review (or edit one): « 1 nouvel avis depuis l'analyse »
   and « Réanalyser » appear; pressing it replaces the analysis. If that run falls back (AI off, busy, slow or invalid) while an AI
   analysis was stored, the automatic one replaces it and the panel says « L'analyse automatique a remplacé l'analyse IA précédente »;
   its flags are gone until the next AI analysis.
5. **Flags**: sign in as the Administrator → « Modération des avis »: after an AI analysis the 2 abusive sample reviews show « Signalé par
   l'IA » with a reason, and the filter « Signalés par l'IA » keeps them; a parking nobody analysed gets one calm line. Hide one with the
   usual dialog (reason, confirmation): the flag never hides anything by itself.
6. **Privacy**: a Driver, another Owner and the public pages show no chip, summary or flag; the Owner of another parking gets `404`.
7. **Language and size**: switch FR/EN; check the panel, chips, filters and the moderation page at 1536 × 730 and at 360 px.

## Tests

`dotnet test tests/Parkiny.Tests -c Debug` (default filter; no real `claude` is started: `FakeAssistant`).
Look at: `Unit/Feedback/Analysis/*` (input privacy, truncation and the 50 limit, prompt delimiters, parser and injection, derived numbers,
rules and keywords, change detection), `Integration/Feedback/ReviewAnalysis*` (both calls with authorization, timeout, invalid output,
busy, off, caching and « Réanalyser », the minimum, flags on the Admin list, the demo form), `Components/Feedback/*` (panel, chips,
filters, badges, Admin flag) and the authorization matrix (25 calls). The M1, M2, M3 (005, 008), 003, 006 and 007 tests must still pass.
