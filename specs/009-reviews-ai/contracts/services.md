# Service contracts: M4 AI analysis of reviews (009)

009 adds **no interface to another module** and changes none.

## Used, unchanged

| Interface (owner) | Call | Used for |
|---|---|---|
| `IAssistant` (M2's `Assistant` folder, 007) | `IsAvailable`, `AskAsync(prompt, ct)` | the `claude -p` runner, consumed as 008 does; its registration follows `Assistant:Provider`; tests replace it with `FakeAssistant` |
| `IParkingDirectory` (M1) through M4's `FeedbackAccess` | `FindAsync(parkingId)` | ownership of the parking (`OwnerId`, not archived) for the Owner calls |
| `ICoreUserService` (Core) | `GetDisplayNamesAsync` | unchanged use by 006's lists; the demo author id has no user row (shown as « Anonyme ») |

## Inside M4

- **`ReviewCorpus`** (internal, `Analysis/`): `GetAsync(parkingId, ct)` returns at most 50 `(Id, Stars, Comment, Stamp)` rows, visible
  and commented, newest first (D1 = A). `IReviewTexts` (006, `(Stars, Comment)` only) is unchanged and stays the public seam for
  other modules; a test asserts that both return the same reviews in the same order.
- **`ReviewAnalysisService`**: `GetStateAsync(parkingId)`, `RunAsync(parkingId)`; uses `ReviewCorpus`, `ReviewPromptBuilder`,
  `ReviewAnswerParser`, `RuleBasedAnalyzer`, `ReviewNumbers`, `ReviewAnalysisGate`, `IAssistant`, `FeedbackAccess`, `FeedbackDbContext`.
- **`ModerationService`** (006, M4): `ListAsync` adds the flag and the `aiFlagged` filter; `FlipAsync` (hide and restore) also deletes the
  review's `ReviewTags` row in its transaction (D5 = A).
- Registered in `ReviewsModule.AddReviews`: `ReviewAiOptions` (`Reviews:Ai`), `ReviewAnalysisGate` (singleton), `ReviewAnalysisService`,
  the rate-limit policy `feedback-analyze`, the endpoints.

## The demo form (`FeedbackDemoCommand`, D7 = A)

```powershell
dotnet run --project src/Parkiny.Api -- seed-feedback-demo --reviews <parkingIdA> <parkingIdB>
dotnet run --project src/Parkiny.Api -- seed-feedback-demo --reviews <parkingIdA> <parkingIdB> --remove
```

- The first argument stays `seed-feedback-demo`; 006's forms (`<parkingId> <driverUserId> [--remove]`) are unchanged, the new one starts
  with `--reviews`. Same refusals as 006: outside Development exit code 2 and nothing changed; usage error, unknown parking or archived
  parking exit code 1.
- Creates about 25 sample reviews (13 on parking A, 12 on B) with the fixed demo author id, deterministic booking ids (a re-run adds
  nothing), 1–5 stars and French comments covering propreté, prix, sécurité, éclairage (and a few disponibilité and personnel), plus 2
  abusive ones (one insulting, one spam); prints the counts per parking. It never creates a reply, a complaint or an analysis: the
  analysis is run from the screen.
- `--remove` deletes the sample reviews of both parkings with their replies and moderations, and the stored analyses of those two
  parkings; real reviews and the `AVIS-` demo bookings of 006 are never touched.
- It writes only M4's own tables, so no M2 or M3 interface is involved. Never run at start-up or by tests unless called.
