---
description: Implement the next Jira ticket from project PARK (one ticket = one prompt = one commit)
argument-hint: "[PARK-xx]"
---

Jira site: parkiny.atlassian.net, project key PARK, statuses To Do / In Progress / In Review / Done.

Ticket key given: $ARGUMENTS

Implement the next Jira ticket. Argument (optional): a ticket key, e.g. PARK-34.
1. If no key given, search: project = PARK AND status = "To Do" AND issuetype = Task ORDER BY rank. Take the first ticket whose blockers are all Done.
2. Read the ticket, its Story and Epic, and the matching section of spec.md, plan.md, tasks.md. If something is unclear, stop and ask; do not guess.
3. Move the ticket to "In Progress".
4. Implement only this ticket's scope. Run the build and the related tests.
5. If tests fail and you cannot fix them: comment the failure on the ticket, leave it In Progress, stop.
6. Tick the task in tasks.md. Commit per CLAUDE.md, with the key in the subject: "P-NNNN: PARK-34 <summary>".
7. Comment on the ticket: commit hash, files changed, tests run and result, anything left for the reviewer.
8. Move the ticket to "In Review". Never move a ticket to Done.
9. Find the ticket's phase Story (its "Relates" link). If every Task linked to that Story is now In Review or Done,
   add a comment on the Story saying it is ready for review.
