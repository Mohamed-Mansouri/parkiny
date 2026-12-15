# `claude -p` fixtures (003 T001, T031)

Outputs of the Claude Code CLI's JSON wrapper (`--output-format json`), for the `ClaudeAnswerParser`
tests (003 T031):

- `spike-rows.json`: **a real output**, copied unchanged (P-0085). Med's T001 spike round 2
  (`tools/claude-spike.ps1`, claude 2.1.340, variant notools-at, run 20261214-134505), "rows" check on
  `specs/003-ai-space-detection/eval/1-tunis-city-geant.jpg` (955 × 575 pixels). Exit code 0, nothing
  on stderr. 28 rows (14 double rows), 294 spaces. The answer is plain JSON, with no fence.
- `rows.json`: written by hand (P-0084): a small answer fenced with ```` ```json ````, which the parser
  tolerates; the real answer has no fence, so this one keeps the fence case tested.
- `norows.json`: written by hand: the same instruction on a blank image, `{ "rows": [] }`.
- `error.json`: written by hand: an error result (`is_error: true`).

The hand-written files follow the shape of the real one (`type`, `subtype`, `is_error`, `result`, plus
fields the parser ignores). If a real output of another case is captured, replace the file with it and
keep the test.
