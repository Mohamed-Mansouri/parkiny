# Prompt viewer

A single page that shows every prompt recorded in `prompts/records/`, with:
- the raw request and the prompt actually sent to Claude Code (when the orchestrator improved it),
- the question being answered, and the whole conversation thread (parent → replies),
- files and line ranges changed, linked to GitHub at the exact commit,
- commits and Jira tickets (PARK-xx) mentioned,
- search and filters (Spec Kit, Jira, enhanced, replies, changed code, branch).

## Build locally
    python tools/prompt-viewer/build.py
Then open `site/index.html` in a browser (no server needed).

## Online (always up to date)
`.github/workflows/prompt-viewer.yml` rebuilds and publishes the page on every push.
One-time setup: GitHub → repo Settings → Pages → Source: **GitHub Actions**.
The page is then at https://mohamed-mansouri.github.io/parkiny/

`site/` is generated: keep it out of git.
