# Assistant contract: how the sentence is read

## Seam

```csharp
public interface IAssistant
{
    bool IsAvailable { get; }
    // The model's answer text (the CLI's "result"); throws AssistantUnavailableException; honours the token.
    Task<string> AskAsync(string prompt, CancellationToken cancellationToken);
}
```

Implementations: `UnavailableAssistant` (`Provider` `None`, the default), `ClaudeCliAssistant`
(`Provider` `ClaudeCli`), and the tests' `FakeAssistant` (never registered by the app).

Configuration section `Assistant`:

| Key | Default | Meaning |
|---|---|---|
| `Provider` | `None` | `None` or `ClaudeCli`. |
| `ClaudePath` | `claude` | The CLI (on PATH by default). |
| `TimeoutSeconds` | `18` | Server limit; the client stops at 20 s. |
| `MaxConcurrent` | `2` | Analyses at once, all Drivers together. |

## How `ClaudeCliAssistant` runs

1. Create an empty temp folder `parkiny-assist-<guid>` (deleted afterwards, always).
2. Start `ClaudePath` there with `UseShellExecute = false`, `ArgumentList` (never one string, never a shell):
   `-p --tools "" --output-format json --max-turns 3 --strict-mcp-config --mcp-config {"mcpServers":{}}
   --setting-sources project --no-session-persistence`.
3. Write the prompt to **stdin** (UTF-8) and close it. No user text is on the command line (research.md R2).
4. Wait for exit; on the token (18 s or the client leaving) kill the process tree. Exit code ≠ 0 or no
   CLI → `AssistantUnavailableException`.
5. Read the wrapper `{"type":"result","is_error":false,"subtype":"success","result":"…"}` (an array whose
   last `result` item counts is accepted); `is_error`, another subtype or no `result` text →
   `AssistantUnavailableException`. The `result` text is returned.

## Prompt

The text is `src/Parkiny.Api/Modules/Bookings/Assistant/assistant-prompt.txt` (an embedded resource, also read
by `tools/assistant-eval.ps1`), with `{weekday}` (English, e.g. `Monday`), `{today}` (`yyyy-MM-dd`, Tunisia)
and `{sentence}` (masked, control characters → spaces, filled last) replaced. Nothing else is sent: no name,
email, vehicle, plate, position or parking list.

## Reading the model's answer (`AssistantAnswerParser`)

- The text is trimmed; one surrounding ```` ```json ```` fence is tolerated. Not a JSON object → every field
  empty (→ `422 assist_not_understood`).
- Each field is read on its own (data-model.md `AssistantAnswer`); a wrong kind or range drops that field only.
  Unknown fields are ignored.

## From answer to suggestion (`AssistantService`)

1. `DayResolver` → the date (research.md R6), `AssistSlotBuilder` → start/end with rounding, next-day end,
   and 004's limits as hints.
2. `PlaceMatcher` against `IParkingDirectory.GetPublishedAsync()` (research.md R7); `myPosition` wins over a
   place phrase only when no parking matched.
3. Nothing usable → `422`. The service has no access to `BookingService` or the bookings tables.

## Test fake

`FakeAssistant`: `IsAvailable`, `Answer` (the text returned), `Delay` (honours the token), `Fails`
(throws `AssistantUnavailableException`), `LastPrompt`, `Calls`, `Reset()`.
