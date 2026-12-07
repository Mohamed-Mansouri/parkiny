# Parkiny – instructions for Claude

## Prompt tracking (mandatory, every prompt)

Every user prompt in this repo gets one record and one commit, made by Claude itself (no hooks).

### 1. At the start of each prompt, before any other work
1. If `git status --porcelain` shows changes Claude did not make (outside `prompts/`), commit them first:
   `manual: changes made outside Claude` + blank line + `Prompt-Id: MANUAL`.
2. Pick the next id: highest `prompts/records/P-NNNN.json` + 1 (4 digits, starting at `P-0001`).
3. Write `prompts/records/P-NNNN.json`:
   ```json
   {
     "id": "P-NNNN",
     "timestamp": "<local ISO time, seconds>",
     "branch": "<git branch --show-current>",
     "author": "<git config user.name>",
     "raw_prompt": "<the prompt>",
     "sent_prompt": "<the prompt exactly as received>",
     "enhanced": false,
     "changes": []
   }
   ```
   - Copy the prompt **verbatim** (typos included). Pasted blocks are part of it.
   - If the prompt matches the `"enhanced"` text of a file in `prompts/pending/` (made by `tools/enhance.py`),
     set `raw_prompt` to that file's `"raw"`, set `"enhanced": true`, and delete the pending file.

### 2. At the end of the prompt (last step, even if nothing else changed)
1. `git add -A`
2. Fill `"changes"` from `git diff --cached -U0 -- . ":(exclude)prompts"`, one entry per file:
   `{"file": "<path>", "added": [[start, end], ...], "deleted_lines": <n>}`
   (`added` = new-side line ranges from each `@@` header; a deleted file is `"<path> (deleted)"`).
3. Add `"completed": "<local ISO time>"`, then `git add prompts`.
4. Commit with the user's configured git identity:
   ```
   P-NNNN: <short summary of what was done>

   Prompt-Id: P-NNNN
   ```
   **Never** add `Co-Authored-By` or any other attribution line to commit messages.

### Rules
- One commit per prompt; don't make extra commits during the prompt.
- Never rewrite history (no rebase, squash, amend) – it breaks the line → prompt link (`git blame`).
- Don't push unless the user asks.
- Never commit secrets (`.env`, credentials, `.claude/settings.local.json`).
- If the user interrupts a prompt, finish its record and commit at the start of the next prompt, before step 1.1.
