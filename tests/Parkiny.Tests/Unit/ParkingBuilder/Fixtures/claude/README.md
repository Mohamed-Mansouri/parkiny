# `claude -p` fixtures (003 T001, T031)

Outputs of the Claude Code CLI's JSON wrapper (`--output-format json`), for the `ClaudeAnswerParser`
tests (003 T031):

- `rows.json`: the row instruction on a test image, rows found;
- `norows.json`: the same instruction on a blank image, `{ "rows": [] }`;
- `error.json`: an error result (`is_error: true`).

**Written by hand (P-0084), not copied from a run.** Med ran `tools/claude-spike.ps1` (round 2, claude
2.1.340, variant notools-at chosen), but its `.out` files stayed on the demo machine and could not be
opened from the build session. These files follow the wrapper shape the parser relies on
(`type`, `subtype`, `is_error`, `result`, plus a few other fields it ignores); the `rows.json` answer
fences its JSON with ```` ```json ````, which the parser tolerates. If a real output differs, replace
the file with it and keep the test.
