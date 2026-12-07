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


by_branch = defaultdict(list)
for r in recs:
    by_branch[r.get("branch") or "main"].append(r)

md = ["# Parkiny — Journal des prompts", "",
      f"{len(recs)} prompts · {sum(r['enhanced'] for r in recs)} améliorés par l'enhancer", "",
      "Chaque prompt correspond à un commit (`Prompt-Id`). Pour une ligne précise : `git blame <fichier>`.", ""]
for branch, items in by_branch.items():
    md += [f"## {branch}", ""]
    for r in items:
        md += [f"### {r['id']} — {r['timestamp'].replace('T', ' ')}"
               + (f" — {r['author']}" if r.get("author") else ""), "",
               f"Commit : `{commit_of(r['id'])}`", ""]
        if r["enhanced"]:
            md += ["**Prompt brut**", "", "```text", r["raw_prompt"], "```", "",
                   "**Prompt amélioré (envoyé)**", "", "```text", r["sent_prompt"], "```", ""]
        else:
            md += ["**Prompt**", "", "```text", r["sent_prompt"], "```", ""]
        if r["changes"]:
            md += ["| Fichier | Lignes ajoutées/modifiées | Lignes supprimées |", "|---|---|---|"]
            md += [f"| `{c['file']}` | {ranges(c['added'])} | {c['deleted_lines']} |" for c in r["changes"]]
        else:
            md += ["_Aucun fichier modifié._"]
        md += [""]

out = ROOT / "prompts" / "PROMPTS.md"
out.write_text("\n".join(md), encoding="utf-8")
print(f"written {out} ({len(recs)} prompts)")
