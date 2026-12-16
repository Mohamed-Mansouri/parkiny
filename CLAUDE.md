# Parkiny – instructions for Claude

## Prompt tracking (mandatory, every prompt)

Every user prompt in this repo gets one record and one commit, made by Claude itself (no hooks).

### 1. At the start of each prompt, before any other work
1. If `git status --porcelain` shows changes Claude did not make (outside `prompts/`), commit them first:
   `manual: changes made outside Claude` + blank line + `Prompt-Id: MANUAL`.
2. Pick the next id: the highest `prompts/records/P-NNNN.json` across **all branches, local and remote**
   (`git fetch`, then look in every `refs/heads` and `refs/remotes` tree), plus one (4 digits, starting at
   `P-0001`), so ids stay unique when branches are merged.
3. Write `prompts/records/P-NNNN.json`:
   ```json
   {
     "id": "P-NNNN",
     "timestamp": "<local ISO time, seconds>",
     "branch": "<git branch --show-current>",
     "author": "<$env:GIT_AUTHOR_NAME if set, otherwise git config user.name>",
     "feature": "<3-digit feature number, e.g. 004>",
     "stage": "<constitution | specify | clarify | plan | tasks | implement | bug | check | merge | other>",
     "raw_prompt": "<the prompt>",
     "sent_prompt": "<the prompt exactly as received>",
     "enhanced": false,
     "changes": []
   }
   ```
   - When `author` differs from `git config user.name` (i.e. on a module branch), also add
     `"operator": "Mohamed Mansouri"` right after `author`.
   - `"feature"`: the feature the prompt works on, as 3 digits (`"004"` for `004-reservations`);
     `"000"` for tooling or team setup.
   - `"stage"`: one of `constitution`, `specify`, `clarify`, `plan`, `tasks`, `implement`, `bug`, `check`,
     `merge`, `other` (the Spec Kit step the prompt belongs to; `bug` for a fix, `check` for a review or
     browser check, `other` when none fits).
   - Records contain **names only, never email addresses** (not from `GIT_AUTHOR_EMAIL`, git config or the prompt).
   - Copy the prompt **verbatim** (typos included). Pasted blocks are part of it.
   - If the prompt matches the `"enhanced"` text of a file in `prompts/pending/` (made by `tools/enhance.py`),
     set `raw_prompt` to that file's `"raw"`, set `"enhanced": true`, and delete the pending file.
4. **Follow-up answers**: if the prompt answers a question Claude asked in the previous reply
   (e.g. a `/speckit-clarify` option like `B`, a "yes", a choice between options), it still gets its
   own record, plus two extra fields so it stays linked to the prompt that started the exchange:
   ```json
   "parent": "P-MMMM",
   "in_reply_to": "<the question Claude asked, in one line, with the options if any>"
   ```
   - `parent` is the **root** prompt (e.g. the `/speckit-clarify` command), not the previous answer:
     the 2nd, 3rd… answers of the same exchange all point to the same root.
   - Commit subject: `P-NNNN (reply to P-MMMM): <short summary>`.
   - A prompt that starts something new (a new command or request) has no `parent`, even if it
     interrupts an open exchange.

### 2. At the end of the prompt (last step, even if nothing else changed)
1. `git add -A`
2. Fill `"changes"` from `git diff --cached -U0 -- . ":(exclude)prompts"`, one entry per file:
   `{"file": "<path>", "added": [[start, end], ...], "deleted_lines": <n>}`
   (`added` = new-side line ranges from each `@@` header; a deleted file is `"<path> (deleted)"`).
3. Add `"completed": "<local ISO time>"`, then `git add prompts`.
4. Commit with a plain `git commit` (author and committer as described under "Team attribution"):
   ```
   P-NNNN: <short summary of what was done>

   Prompt-Id: P-NNNN
   ```
   **Never** add `Co-Authored-By` or any other attribution line to commit messages.

### Rules
- One commit per prompt; don't make extra commits during the prompt.
- Never rewrite history (no rebase, squash, amend) – it breaks the line → prompt link (`git blame`).
- Push only as described under "Branches": feature branches after each completed run, `main` only after a
  validated merge whose tests pass. Never `--force`.
- Never commit secrets (`.env`, credentials, `.claude/settings.local.json`).
- If the user interrupts a prompt, finish its record and commit at the start of the next prompt, before step 1.1.

## Team attribution

Modules M2–M4 have their own owners. The worker sets the module owner as **both author and committer**
(`GIT_AUTHOR_NAME` / `GIT_AUTHOR_EMAIL` and `GIT_COMMITTER_NAME` / `GIT_COMMITTER_EMAIL`) from the branch's
feature number:

| Branch starts with | Module | Owner (author) |
|---|---|---|
| `004` | M2 Réservations | Baha Eddine Trabelsi |
| `005` | M3 Paiement & Tarification | Mohamed Chaouachi |
| `006` | M4 Avis & Réclamations | Alae Yakoubi |

On any other branch all four variables are removed, so git config (Mohamed Mansouri) is author and
committer. The committer follows the same rule as the author.

- Commits keep the author from the environment: **never pass `--author`**, never pass `-c user.name` /
  `-c user.email`, and **never change git config**.

## Branches

- **Never create or switch the default branch.**
- Feature work happens only on its feature branch.
- Claude may push feature branches (`00X-…`, `000-tooling`) after each completed run (normal push, never
  `--force`).
- Claude merges a feature into `main` **only when Med explicitly says it is validated**:
  1. `git merge --no-ff <branch>` on `main` (a merge commit; never squash or rebase);
  2. run the full test suite on `main`, in Debug and in Release;
  3. push `main` only if the tests pass.
  If the merge has conflicts or a test fails, stop and report (don't push).

## Jira workflow

Jira site `parkiny.atlassian.net`, project `PARK` (statuses To Do / In Progress / In Review / Done),
reached through the Atlassian MCP server in `.mcp.json`.

- The spec files (`spec.md`, `plan.md`, `tasks.md`) are the source of truth; Jira tracks execution.
  Scope changes go into the spec files first, then `/jira-push`.
- During implementation use `/jira-next` (one ticket = one prompt = one commit) instead of `/speckit-implement`.
- Never move a ticket to Done: a human does that after review.
- When a ticket's tests need code from a later ticket: if that code is small and self-contained, swap the
  ticket order and test the real code; if it is large or cross-cutting, write the contract first and skip
  the tests with `Waits for Txxx (PARK-yy)`. Decide yourself and say which in the summary; only ask the user
  if the contract itself is unclear.

## Spec rules

- When a rule changes, update every spec file that mentions it (`spec.md`, `data-model.md`, `research.md`,
  `contracts/`, `tasks.md`) in the same prompt, without asking file by file: search the feature's `specs/`
  folder for the rule and fix each mention, then list the files touched in the summary.

## Code rules

- Access checks use authorization policies, never `ICurrentUser.IsInRole` (it ignores suspension).
