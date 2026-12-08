---
description: One-time import into Jira PARK of work done before Jira was set up (dry run first)
---

Jira site: parkiny.atlassian.net, project key PARK, statuses To Do / In Progress / In Review / Done.

One-time import of work done before Jira was set up, into project PARK, using the Atlassian MCP tools.
Run it once per feature branch (start with 001-shared-core). Do not change any code.

A. Project setup (only if no Epic "000 Project setup" exists)
- Create Epic "000 Project setup".
- Under it, one Task per setup step found in git history before the first feature (Spec Kit init, prompt tracking, constitution v1.0.0, Jira/MCP setup…).
- Description: what was done, the prompt IDs (from prompts/records) and commit hashes. Set each to Done.

B. Spec phases of the current feature
- Create (or reuse) the feature Epic, as /jira-push does.
- Create a Story "Spec – <feature name>" under it (label phase-spec).
- One Task per Spec Kit phase already run: Constitution, Specify, Clarify, Plan, Tasks, Analyze, fixes after analyze.
  Each Task's parent is the feature Epic (Jira does not allow a Task under a Story), with a "Relates" link to the
  "Spec – <feature name>" Story and the label phase-spec.
  Find them in prompts/records/*.json (prompt starts with /speckit-*, plus follow-up answers via "parent").
- Description: date, prompt IDs, commit hashes, one-line outcome (e.g. Clarify: "Q1 multi-role accounts → B; …"), files produced. Set each to Done.

C. Implementation tasks
- Same as /jira-push for tasks.md (Task parent = Epic, "Relates" link to its phase Story, phase label), plus:
  - Task ticked [x]: find its commits (git log --grep "T0NN" or the Prompt-Id records that ticked it), put hashes + files in a comment, set Done.
  - Task not ticked: To Do.
- Write keys back into tasks.md ("T012 [PARK-34]").

Rules for every ticket created here
- Description starts with: "Backfilled on <today>. Work done on <real date from git>."
- Label "backfill".
- Never create duplicates: check for an existing ticket with the same summary first.
- Dry run first: print the full list of tickets you would create (summary, type, parent, status) and wait for my "ok" before creating anything.
- End with a table: key, summary, status, prompt IDs, commits.
