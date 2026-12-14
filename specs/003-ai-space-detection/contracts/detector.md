# Contract: ISpaceDetector (M1, server side)

This is the only seam between the builder and the detection technique (research.md R2). The endpoints,
storage, geometry and UI depend only on this interface. **The chosen implementation is
`ClaudeCliRowDetector`**: option C, rows, run through `claude -p` (Med, P-0081; research.md R10). A
production detector (a paid service, FR-024 future work) would be another implementation.

```csharp
public interface ISpaceDetector
{
    /// True when this detector sends the image to a service outside Parkiny (FR-023 notice).
    bool SendsImageOutside { get; }

    /// False when nothing is configured: the endpoint answers detection_unavailable without calling it.
    bool IsAvailable { get; }

    /// Rotated rectangles in pixels of the given detection copy (EXIF orientation already applied by the
    /// browser). Throws DetectionUnavailableException when the detector can't be used or its answer
    /// can't be read; honours the token (the endpoint's 55 s limit and the client's cancel).
    Task<IReadOnlyList<PixelRect>> DetectAsync(DetectionImage image, CancellationToken cancellationToken);
}

public sealed record DetectionImage(ReadOnlyMemory<byte> Bytes, int PixelWidth, int PixelHeight);   // JPEG

public sealed record PixelRect(double X, double Y, double Width, double Length, double Rotation);
```

The signatures are indicative; the tasks set the exact code.

## Implementations

| Class | When | `SendsImageOutside` |
|---|---|---|
| `UnavailableSpaceDetector` | Default, when nothing is configured. `IsAvailable = false` | false |
| **`ClaudeCliRowDetector`** | `Detection:Provider = ClaudeCli`: runs `claude -p` for rows, then `RowExpansion` (shared, data-model.md "Row") | true |
| Test fake | Test host only: returns a scripted list, waits, throws, or honours cancellation. **Never registered by the app** | configurable |

Configuration (section `Detection`, in `appsettings.Development.json` or user secrets; there is no
key):
- `Provider`: `None` (the default) or `ClaudeCli`;
- `ClaudePath`: `claude` by default (on PATH);
- `TimeoutSeconds`: 55;
- `MaxConcurrent`: 2 (a global cap on running processes; one per Owner, D4).

## How `ClaudeCliRowDetector` runs (research.md R10)

1. Create a new empty temp folder and write the copy as `image.jpg`.
2. Start the `claude` process. The arguments go through `ArgumentList` (no shell) and the working
   directory is the temp folder:
   - **chosen variant: notools-at** (spike round 2, Med, P-0084; claude 2.1.340): print mode with the
     prompt `@image.jpg` + a new line + the **row instruction** below, and **no tools at all**:
     ```
     -p "@image.jpg\n<row instruction>" --tools "" --output-format json --max-turns 3
     --strict-mcp-config --mcp-config {"mcpServers":{}} --setting-sources project
     --no-session-persistence
     ```
   - no MCP servers (`--strict-mcp-config` with an empty config);
   - only project settings (`--setting-sources project`): the temp folder has none, so the user's own
     allow rules can't widen the lock-down;
   - no saved session (`--no-session-persistence`), and a small turn limit (`--max-turns 3`).

   Round 2 results: the model sees the image, the canary read and the Bash request both PASS. A rows
   answer took 24.8 s (no rows 2.3 s). **Fallback** (documented, not wired): `--tools Read
   --allowedTools "Read(./image.jpg)" --permission-mode dontAsk` with the instruction naming
   `image.jpg`, which also passed (rows 22.0 s). **Not `--allowedTools Read`**: it approves Read
   everywhere (round 1 read the canary outside the folder). The stdin variant is not used (its
   canary-read case hung for 120 s). The CLI also expands `@` references outside the folder; the prompt
   is a constant naming only `image.jpg`, so this does not matter here.
3. Read stdout to the end. Take the CLI's `result` text (`{"type":"result","is_error":false,
   "result":"…"}`; `is_error: true` is unavailable) and parse it as the rows JSON, strictly. A
   ```json fence around the rows JSON is tolerated.
4. Expand the rows with `RowExpansion`. Drop rows that fail the auto-fill guards (data-model.md "Row").
5. On the token (55 s, or the client's cancel), kill the process tree. In `finally`, delete the temp
   folder.

A missing CLI, a non-zero exit code, an error result, or JSON that can't be read all throw
`DetectionUnavailableException`. An empty `rows` list is a valid "none found".

## Row instruction and JSON shape (option C)

The instruction is fixed and kept in the code as a constant (no user text is added to it). It asks the
model to read `image.jpg` and answer with **JSON only**:

```json
{ "rows": [ { "x1": 0, "y1": 0, "x2": 0, "y2": 0, "depth": 0, "count": 0, "angle": 90, "side": "left" } ] }
```

It says:
- coordinates are pixels of `image.jpg`, with the origin at the top left;
- a row is a straight run of same-size parking spaces side by side;
- (x1, y1)–(x2, y2) is the row's front edge, along the aisle;
- `depth` is how far the spaces reach from that edge;
- `count` counts every space in the row, **including those under a car**;
- `angle` is one of 90, 60, 45 or 0, the spaces' angle to the edge, as in the builder's auto-fill;
- `side` is `left` or `right` of the direction x1→x2;
- only parking spaces count: no aisles, entrances or zones (FR-019); return `{ "rows": [] }` if there are
  none.

**Reading the answer**: numbers must be finite. The end points must be inside the image. `count` must be
1–99 and `depth` greater than 0. `angle` must be one of the four values and `side` one of the two. Any
violation throws `DetectionUnavailableException`, never a partial guess.

## Comparison prompt (option B, evaluation only)

validation.md runs the "every space" prompt once per image for comparison:
`{ "spaces": [ { "cx", "cy", "width", "length", "angle" } ] }`, with the same rules about cars and
FR-019. It is not wired into the app.
