#!/usr/bin/env python3
"""Build the Parkiny prompt viewer.

Reads prompts/records/*.json and git history, writes a single self-contained page:
    site/index.html   (open it directly, or publish with GitHub Pages)

Usage:  python tools/prompt-viewer/build.py [--out site]
"""
import argparse, json, re, subprocess
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
JIRA = "https://parkiny.atlassian.net/browse/"
KEY = re.compile(r"\bPARK-\d+\b")


def git(*args):
    r = subprocess.run(["git", *args], cwd=ROOT, capture_output=True, text=True, encoding="utf-8")
    return r.stdout if r.returncode == 0 else ""


def repo_url():
    url = git("remote", "get-url", "origin").strip()
    m = re.search(r"github\.com[:/](.+?)(?:\.git)?$", url)
    return f"https://github.com/{m.group(1)}" if m else ""


def commits_by_prompt():
    """Prompt-Id -> list of commits (from the trailer in every branch)."""
    out = {}
    log = git("log", "--all", "--format=%H%x1f%h%x1f%an%x1f%aI%x1f%s%x1f%(trailers:key=Prompt-Id,valueonly,separator=%x2c)%x1e")
    for entry in log.split("\x1e"):
        parts = entry.strip("\n").split("\x1f")
        if len(parts) < 6:
            continue
        full, short, author, date, subject, ids = parts
        for pid in [i.strip() for i in ids.split(",") if i.strip()]:
            out.setdefault(pid, []).append(
                {"hash": full, "short": short, "author": author, "date": date, "subject": subject})
    return out


def kind_of(text):
    t = text.strip()
    m = re.match(r"/(speckit[.-]\w+|jira-\w+)", t)
    return m.group(1).replace("speckit-", "speckit.") if m else ""


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="site")
    args = ap.parse_args()

    commits = commits_by_prompt()
    records = []
    for f in sorted((ROOT / "prompts" / "records").glob("P-*.json")):
        try:
            r = json.loads(f.read_text(encoding="utf-8"))
        except Exception as e:  # a broken record must not break the page
            records.append({"id": f.stem, "broken": str(e)})
            continue
        raw = r.get("raw_prompt") or r.get("prompt") or ""
        sent = r.get("sent_prompt") or raw
        if not isinstance(sent, str):
            sent = json.dumps(sent, ensure_ascii=False)
        changes = r.get("changes") or []
        added = sum(b - a + 1 for c in changes for a, b in (c.get("added") or []))
        deleted = sum(c.get("deleted_lines") or 0 for c in changes)
        cs = commits.get(r.get("id", f.stem), [])
        keys = sorted(set(KEY.findall(raw + " " + sent + " " + " ".join(c["subject"] for c in cs))),
                      key=lambda k: int(k.split("-")[1]))
        records.append({
            "id": r.get("id", f.stem),
            "timestamp": r.get("timestamp", ""),
            "completed": r.get("completed", ""),
            "branch": r.get("branch", ""),
            "author": r.get("author", ""),
            "raw": raw,
            "sent": sent,
            "enhanced": bool(r.get("enhanced")) and sent.strip() != raw.strip(),
            "parent": r.get("parent", ""),
            "inReplyTo": r.get("in_reply_to", ""),
            "kind": kind_of(sent) or kind_of(raw),
            "changes": changes,
            "added": added,
            "deleted": deleted,
            "commits": cs,
            "jira": keys,
        })

    data = {
        "generated": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "repo": repo_url(),
        "jira": JIRA,
        "records": records,
    }
    html = (HERE / "template.html").read_text(encoding="utf-8")
    payload = json.dumps(data, ensure_ascii=False).replace("</", "<\\/")
    html = html.replace("/*__DATA__*/null", payload)
    out = ROOT / args.out
    out.mkdir(parents=True, exist_ok=True)
    (out / "index.html").write_text(html, encoding="utf-8")
    print(f"{len(records)} prompts -> {out / 'index.html'}")


if __name__ == "__main__":
    main()
