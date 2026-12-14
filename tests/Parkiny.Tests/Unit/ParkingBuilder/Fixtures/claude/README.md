# `claude -p` fixtures (003 T001)

Real outputs of the Claude Code CLI's JSON wrapper, for the `ClaudeCliRowDetector` parsing tests
(003 T031):

- `rows.json`: the row instruction on a test image, rows found;
- `norows.json`: the same instruction on a blank image, `{ "rows": [] }`;
- `error.json`: an error result.

They come from `tools/claude-spike.ps1`, run by Med on the demo machine (research.md R10). Until then
this folder holds only this note.
