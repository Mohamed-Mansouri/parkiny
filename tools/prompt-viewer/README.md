# Journal des prompts (prompt viewer)

A single page for the teacher, in French: for each module, the Spec Kit story step by step:
Spécification → Questions & réponses → Plan & décisions → Tâches & Jira → Implémentation → Bugs & corrections → Vérifications → Validation & fusion.
Every prompt links to its commit, its Jira tickets and the exact lines it changed on GitHub.

## Build locally
    python tools/prompt-viewer/build.py
Open `site/index.html` (no server needed). `site/` is generated: keep it out of git.

## Online
`.github/workflows/prompt-viewer.yml` rebuilds and publishes on every push:
https://mohamed-mansouri.github.io/parkiny/

## How prompts are sorted
For each record, in this order:
1. the record's own `feature` (e.g. "004") and `stage` fields (written by Claude Code, see CLAUDE.md);
2. `stages.json` here: hand labels for P-0001 to P-0101, recorded before records had those fields;
3. a guess from the branch name and the prompt text.

Stages: constitution, specify, clarify, plan, tasks, implement, bug, check, merge, other.
Module names and descriptions are in `FEATURES` in `build.py`.
