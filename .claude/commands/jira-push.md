---
description: Push the current feature's tasks.md to Jira project PARK (Epic, Stories, Tasks)
---

Jira site: parkiny.atlassian.net, project key PARK, statuses To Do / In Progress / In Review / Done.

Push the current feature's tasks to Jira project PARK using the Atlassian MCP tools.
1. Read specs/<current branch>/spec.md and tasks.md.
2. Create (or reuse if it exists) one Epic named "<feature number> <feature name>", description = spec summary + link to spec.md path.
3. For each phase header in tasks.md: one Story under the Epic (parent = Epic), with the phase label below.
4. For each task T### without a [PARK-xx] tag: one Task whose parent is the Epic (Jira does not allow a Task under a Story),
   plus a "Relates" link to its phase Story.
   Summary = "T### <task title>". Description = task text, files involved, acceptance criteria from the spec, dependencies (blocked by other T###).
   Labels = module (core, m1-builder, m2-reservations, m3-payment, m4-reviews) + phase label
   (phase-setup, phase-foundational, phase-us1, phase-us2, …, phase-polish).
5. Write the created key back into tasks.md next to the task: "T012 [PARK-34]".
6. Never create duplicates: skip tasks already tagged.
7. Report a table: T###, key, summary.
