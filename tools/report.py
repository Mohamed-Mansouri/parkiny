#!/usr/bin/env python3
"""Build prompts/PROMPTS.md (the file for the teacher) from prompts/records/*.json.

Usage: python tools/report.py
"""
import json, subprocess
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
recs = sorted((json.loads(p.read_text(encoding="utf-8")) for p in (ROOT / "prompts" / "records").glob("P-*.json")),
              key=lambda r: r["id"])


def commit_of(pid):
    out = subprocess.run(["git", "log", "--all", "--format=%h", "--grep", f"Prompt-Id: {pid}$"],
                         cwd=ROOT, capture_output=True, text=True).stdout.split()
    return out[0] if out else "—"


def ranges(rs):
    return ", ".join(f"L{a}" if a == b else f"L{a}-{b}" for a, b in rs) or "—"


def entry(r, level):
    """Markdown for one record; replies (records with "parent") use a deeper heading."""
    out = [f"{'#' * level} {r['id']} — {r['timestamp'].replace('T', ' ')}"
           + (f" — {r['author']}" if r.get("author") else ""), "",
           f"Commit : `{commit_of(r['id'])}`", ""]
    if r.get("in_reply_to"):
        out += [f"**En réponse à la question** : {r['in_reply_to']}", ""]
    if r["enhanced"]:
        out += ["**Prompt brut**", "", "```text", r["raw_prompt"], "```", "",
                "**Prompt amélioré (envoyé)**", "", "```text", r["sent_prompt"], "```", ""]
    else:
        out += ["**Réponse**" if r.get("parent") else "**Prompt**", "", "```text", r["sent_prompt"], "```", ""]
    if r["changes"]:
        out += ["| Fichier | Lignes ajoutées/modifiées | Lignes supprimées |", "|---|---|---|"]
        out += [f"| `{c['file']}` | {ranges(c['added'])} | {c['deleted_lines']} |" for c in r["changes"]]
    else:
        out += ["_Aucun fichier modifié._"]
    return out + [""]


ids = {r["id"] for r in recs}
replies = defaultdict(list)          # root id -> its follow-up answers
by_branch = defaultdict(list)        # only root prompts (and replies whose parent is missing)
for r in recs:
    if r.get("parent") in ids:
        replies[r["parent"]].append(r)
    else:
        by_branch[r.get("branch") or "main"].append(r)

md = ["# Parkiny — Journal des prompts", "",
      f"{len(recs)} prompts ({sum(len(v) for v in replies.values())} réponses à des questions) · "
      f"{sum(r['enhanced'] for r in recs)} améliorés par l'enhancer", "",
      "Chaque prompt correspond à un commit (`Prompt-Id`). Pour une ligne précise : `git blame <fichier>`.",
      "Les réponses à une question de Claude (ex. `B` pour `/speckit-clarify`) sont rangées sous le prompt qui l'a posée.",
      ""]
for branch, items in by_branch.items():
    md += [f"## {branch}", ""]
    for r in items:
        md += entry(r, 3)
        for reply in replies.get(r["id"], []):
            md += entry(reply, 4)

out = ROOT / "prompts" / "PROMPTS.md"
out.write_text("\n".join(md), encoding="utf-8")
print(f"written {out} ({len(recs)} prompts)")
