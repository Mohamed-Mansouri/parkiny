# API contract: M4 AI analysis of reviews (009)

Base path `/api/feedback`. Errors are RFC 7807 problems whose `type` is a code (`not_found`, `analysis_running`,
`not_enough_reviews`, …); the API never returns UI text. Writes need the CSRF header. Sessions and roles as in 006.

## Owner group (`/api/feedback/owner`, policy `ParkingOwner`)

### 24. `GET /parkings/{parkingId}/analysis`: the page's state (no AI call)

`200`:

```json
{
  "aiAvailable": true,
  "commentedCount": 12,
  "minimum": 5,
  "analysis": {
    "source": "ai",                  // "ai" | "rules"
    "aiNote": null,                  // null | "ai_off" | "ai_busy" | "ai_failed" | "ai_timeout"
    "createdAt": "2026-12-18T14:03:00+01:00",
    "reviewCount": 12,
    "shares": { "positive": 58, "neutral": 17, "negative": 25 },
    "themes": [ { "theme": "cleanliness", "count": 7, "sentiment": "positive" } ],
    "summaryFr": "…", "summaryEn": "…",        // null when source is "rules"
    "suggestions": [ { "fr": "…", "en": "…" } ], // empty when source is "rules"
    "tags": [ { "reviewId": "…", "sentiment": "positive", "themes": ["cleanliness","price"] } ]
  },
  "newReviews": 1,                   // commented reviews with no current tag
  "changedReviews": 0,               // tagged reviews edited, hidden, deleted or pushed out of the newest 50
  "canReanalyse": true,
  "replacedAi": false                // POST only: true when this run fell back and replaced a stored AI analysis (D4)
}
```

- `analysis` is `null` before the first run. `tags` holds only the **current** tags (R7); a review newer than the analysis has none.
- `canReanalyse` is true when an analysis exists, `commentedCount >= minimum`, and (`newReviews + changedReviews > 0`, or the
  analysis is automatic because the AI was unavailable and `aiAvailable` is now true).
- `404 not_found` for a parking that is not the caller's, archived or unknown. `403` Driver or suspended Owner, `401` anonymous.

### 25. `POST /parkings/{parkingId}/analysis`: run an analysis (rate limited, 5 per minute per user)

No body. `200` with the same shape as call #24 (`aiNote` says why it is automatic, if it is). The run:

1. `404` when the parking is not the caller's; `422 not_enough_reviews` when fewer than 5 commented reviews (no AI call, nothing stored);
2. AI off → rules, `aiNote = ai_off`;
3. gate: the same user already running → `409 analysis_running`; the cap of 2 reached → rules, `aiNote = ai_busy`;
4. AI call (18 s limit) → valid → AI analysis; timeout → rules `ai_timeout`; unavailable or invalid answer → rules `ai_failed`;
5. the result replaces the parking's stored analysis (D4 = A, decided) and is returned; when a run fell back (`aiNote` set) while the stored
   analysis was an AI one, the answer has `replacedAi = true` and the panel says so with the usual note. `GET` always has `replacedAi = false`.

`429` when the rate limit is exceeded. Nothing of the prompt or the answer is logged or returned.

## Administrator group (`/api/feedback/admin`, policy `Administrator`)

### 16 (changed). `GET /reviews?parkingId&hidden&aiFlagged&page`

Same call as 006 #16 with one optional query parameter `aiFlagged=true` (only reviews whose current tag carries a flag from an AI
analysis). Each `AdminReviewDto` gets two trailing optional fields (existing callers unchanged):

```json
{ "...": "…", "aiFlag": { "code": "insulting", "reasonFr": "…", "reasonEn": "…" }, "parkingAiAnalysed": true }
```

`aiFlag` is null unless flagged; `parkingAiAnalysed` is true when the parking's stored analysis is an AI one (the page shows the
calm line when it is false for a listed review's parking). The Administrator has no call that starts an analysis (Q1).

## Access matrix (added to the authorization matrix: 25 calls)

| Call | Anonymous | Driver | Owner of the parking | Other Owner | Suspended Owner | Administrator |
|---|---|---|---|---|---|---|
| 24 GET analysis | 401 | 403 | 200 | 404 | 403 | 403 |
| 25 POST analysis | 401 | 403 | 200 / 409 / 422 | 404 | 403 | 403 |
| 16 GET admin reviews (flags) | 401 | 403 | 403 | 403 | 403 | 200 |

Without the CSRF header the POST is refused like every write.
