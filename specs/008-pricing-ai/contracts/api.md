# API contract: price suggestions (M3, 008)

Base `/api/payments/owner` (the Owner group of 005: policy `ParkingOwner`, never `IsInRole`; CSRF header on POST;
errors are problem details with a `type` code, the UI text comes from the resource files). A parking that is not the
caller's, is archived or unknown is `404 not_found`, as on « Tarifs ». Money is in millimes.

| Call | Body | Success | Errors |
|---|---|---|---|
| `GET /parkings/{parkingId}/price-suggestions` | — | `200` `PriceSuggestionsDto` | `404` |
| `POST /parkings/{parkingId}/price-suggestions` | — | `200` `PriceSuggestionRunDto` | `404`, `409 pricing_running`, `422 no_rate`, `429` |
| `POST /price-suggestions/{id}/apply` | — | `200` `PriceSuggestionDto` (decision `Applied`) | `404`, `409 already_decided`, `409 rate_changed`, `422 unchanged` |
| `POST /price-suggestions/{id}/ignore` | — | `200` `PriceSuggestionDto` (decision `Ignored`) | `404`, `409 already_decided` |

## DTOs (`Parkiny.Shared/Payments/PriceSuggestionDtos.cs`)

```text
PriceSuggestionDto { id, spaceType, oldMillimes, suggestedMillimes, source: "Ai" | "Rules",
                     confidence: "Low" | "Medium" | "High" | null, limited: "None" | "Percent" | "Range",
                     reasonCode: string | null, occupancyPercent: int | null,
                     reasonFr: string | null, reasonEn: string | null,
                     insufficientData: bool, aiNote: string | null,
                     createdAt, decision: "None" | "Applied" | "Ignored", decidedAt: datetime | null }

PriceSuggestionsDto { parkingName, aiAvailable: bool, canSuggest: bool,   // canSuggest: at least one type has a rate
                      pending: [PriceSuggestionDto],                       // undecided rows of the last request
                      history: [PriceSuggestionDto] }                      // decided rows, newest first, at most 20

PriceSuggestionRunDto { aiNote: string | null,                            // why the rows are automatic, or null for an AI answer
                        insufficientData: bool, suggestions: [PriceSuggestionDto],
                        withoutRate: [spaceType] }                         // types left out: « Définissez d'abord un tarif »
```

`aiNote`: `insufficient_data` (fewer than 10 bookings; the AI was not called), `ai_off` (`Assistant:Provider` is `None`),
`ai_busy` (the server cap is reached), `ai_timeout`, `ai_failed` (process error or an answer rejected by the strict
reading). With an AI answer `aiNote` is null and every row has `source = "Ai"`. The rows are never mixed.

## Behaviour

- **POST (run)**, in this order: ownership (`404`), `422 no_rate` when no type has a rate, the aggregates (`503
  stats_unavailable` if M2's contract fails, nothing stored), then the rules at once when there are fewer than 10
  bookings (`insufficient_data`; an unpublished parking has none) or the AI is off (`ai_off`), **no gate taken**; only
  then the gate, taken **just before the AI call**: the Owner already has an AI run → `409 pricing_running`, the
  global cap of 2 is reached → the rules with `ai_busy`; then the AI. The answer is always `200`
  with rows, within `Pricing:Ai:TimeoutSeconds` (18) plus the rules. The previous undecided rows of the parking are
  replaced in one serializable transaction (delete the undecided rows, insert the new ones), so two runs never leave two
  sets. `pricing_running` therefore covers only AI runs.
- **apply**: undecided (`already_decided`), the type's current rate equals `oldMillimes` (`rate_changed`; also when the
  rate was removed), `suggestedMillimes` differs from the current one (`unchanged`), then `RateService.SaveAsync` for that
  one type and the decision, in one transaction (D6: no change to `RateService`; the millisecond race with a simultaneous
  hand edit is documented in research.md). Existing bookings keep their price (005 FR-006).
- **ignore**: records the decision; nothing else changes.
- Rate limit `pricing-suggest`: 5 POST runs per minute per Owner; the 6th inside the minute is `429` (tested). The
  other calls are not limited.
- Nothing in these calls logs the prompt, the numbers or the raw answer.

## Authorization matrix additions

All four calls: anonymous `401`, Driver `403`, suspended Owner `403`, other Owner or archived parking `404`, owner of the parking OK;
CSRF header missing on a POST `403`.
