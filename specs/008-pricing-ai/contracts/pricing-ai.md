# AI contract: how the suggestion is made and read

## Seam and run (reused from 007, nothing new)

M3 injects `IAssistant` (`Task<string> AskAsync(string prompt, CancellationToken)`, `IsAvailable`) of 007
([007 contracts/assistant.md](../../007-reservation-ai/contracts/assistant.md)). `ClaudeCliAssistant` runs it the same
way: an empty temp folder removed afterwards; `claude -p --tools "" --output-format json --max-turns 3
--strict-mcp-config --mcp-config {"mcpServers":{}} --setting-sources project --no-session-persistence` through
`ArgumentList` (no shell); the prompt on **stdin** (UTF-8); the process tree killed on the token; exit code ≠ 0 or no
CLI → `AssistantUnavailableException`. Tests register the existing `FakeAssistant` (`Answer`, `Delay`, `Fails`,
`LastPrompt`, `Calls`). The provider switch is `Assistant:Provider` (`None` default, `ClaudeCli`).

M3's own part (`Pricing:Ai`, decisions D1 and D2: `IAssistant` is consumed as is, the gate is M3's own): `TimeoutSeconds` (18; the endpoint links a token that cancels after it), `MaxConcurrent`
(2) and `PricingGate` (one AI run per Owner id, a global cap). The gate is taken **only just before the AI call**, after the
aggregates and after the insufficient-data and `ai_off` checks: a refused cap gives `ai_busy` (rules), a second AI run of
the same Owner gives `409 pricing_running`; requests that need no AI call never touch the gate.

## What is sent (`pricing-prompt.txt`, an embedded resource)

A fixed English instruction text, then one JSON block, then the answer format. Nothing else: no parking name or
address, no id, no booking, user, plate or e-mail. Example of the block:

```json
{
  "windowDays": 30, "bookings": 42, "cancelledPercent": 8, "expiredPercent": 4,
  "types": [
    { "type": "standard", "spaces": 40, "currentRateTnd": 2.000, "occupancyPercent": 86 },
    { "type": "pmr", "spaces": 4, "currentRateTnd": 2.000, "occupancyPercent": 22 }
  ],
  "occupancyByHourPercent": [5, 3, 2, 2, 3, 8, 30, 70, 90, 88, 60, 55, 58, 52, 50, 55, 62, 78, 85, 80, 60, 35, 18, 9],
  "occupancyByWeekdayPercent": { "monday": 70, "tuesday": 68, "wednesday": 66, "thursday": 71, "friday": 82, "saturday": 40, "sunday": 25 }
}
```

The instructions say: you suggest hourly rates for a car park in Tunisia (TND, 3 decimals); one result per type of the
block; change a rate by at most 30 %; reasons of at most 200 characters in French and in English, based only on the
numbers; confidence low, medium or high; answer with the JSON object only.

## What is read (`PricingAnswerParser`)

```json
{ "suggestions": [
  { "type": "standard", "rateTnd": 2.160, "reasonFr": "…", "reasonEn": "…", "confidence": "high" } ] }
```

- The text is trimmed; one surrounding ```` ```json ```` fence is tolerated; anything else around the object rejects it.
- The answer is **rejected as a whole** (→ rules, `aiNote = ai_failed`) when: not a JSON object, `suggestions`
  missing or not an array, a type of the block missing, repeated or not in the block, `rateTnd` not a JSON number, not
  positive, with more than 3 decimals, above 3× or below ⅓ of the current rate, `confidence` not `low|medium|high`
  (case-insensitive), a reason missing, empty after trimming or longer than 200 characters. Unknown extra fields are
  ignored.
- Otherwise each rate goes through `PriceLimits`.

## Limits (`PriceLimits`, in millimes)

1. `lower = round(old × 0.70)`, `upper = round(old × 1.30)` (half up).
2. `lower = max(lower, 100)`, `upper = min(upper, 100 000)` (005's range).
3. `suggested = clamp(rounded value, lower, upper)`. `Limited = Percent` if the ±30 % bound cut it, else `Range` if only
   the absolute range cut it, else `None`.

## Rules (`RuleBasedSuggester`)

Occupancy of the type: above 80 % (strictly) → `old × 1.10`; below 30 % (strictly) → `old × 0.90`; otherwise unchanged.
Integer millimes, half up, then `PriceLimits`. `ReasonCode` = `occupancy_high` / `occupancy_low` / `occupancy_stable`,
`OccupancyPercent` filled, no confidence, no stored reason text (the page renders the code in its language).

## Privacy

Nothing is logged about the request: the endpoint logs only the outcome (`ai_ok`, `ai_failed`, …) and a count, never the
numbers, the prompt or the answer; the unavailable-runner warning of 007 logs the exit code only.
