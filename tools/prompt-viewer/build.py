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


TEAM = ["Mohamed Mansouri", "Baha Eddine Trabelsi", "Mohamed Chaouachi", "Alae Yakoubi"]
FEATURES = {
    # number: (name, description, responsible people)
    "000": ("Outillage & équipe", "Mise en place du travail : suivi des prompts, Jira, orchestrateur, équipe", TEAM),
    "001": ("Socle commun", "Connexion Google, rôles, profil, véhicules, administration, design", TEAM),
    "002": ("M1 · Parking Builder", "Dessin des parkings : niveaux, zones, places, publication", ["Mohamed Mansouri"]),
    "003": ("M1 · Détection IA", "L'IA détecte les places sur une photo ou un plan", ["Mohamed Mansouri"]),
    "004": ("M2 · Réservations", "Recherche, réservation, QR code, vue du propriétaire", ["Baha Eddine Trabelsi"]),
    "005": ("M3 · Paiement & tarification", "Paiement, reçus, remboursements, tarifs", ["Mohamed Chaouachi"]),
    "006": ("M4 · Avis & réclamations", "Avis, réclamations, analyse des sentiments", ["Alae Yakoubi"]),
    "007": ("M2 · Recherche IA", "Recherche par texte ou par voix, place recommandée", ["Baha Eddine Trabelsi"]),
    "008": ("M3 · Tarification IA", "L'IA propose un prix par créneau selon la demande, le propriétaire valide", ["Mohamed Chaouachi"]),
    "009": ("M4 · Analyse IA des avis", "L'IA classe les avis et réclamations par sentiment et par sujet", ["Alae Yakoubi"]),
}
# display order on the home page: each module followed by its AI feature
ORDER = ["000", "001", "002", "003", "004", "007", "005", "008", "006", "009"]
TOOLING = re.compile(r"\.mcp\.json|claude code commands|prompt saving|team attribution|git name|\"author\"|worker\.ps1|"
                     r"Read CLAUDE\.md and specs|Ask the worker which ticket|commit it on main|Switch to branch .* merge main", re.I)


def feature_of(r, raw):
    b = r.get("branch") or ""
    m = re.match(r"(\d{3})-", b)
    if TOOLING.search(raw):
        return "000"
    if m:
        return m.group(1)
    num = int(re.sub(r"\D", "", r.get("id", "0")) or 0)
    return "001" if num < 8 else "000"   # early prompts on main specified the shared core


STAGES = ["constitution", "specify", "clarify", "plan", "tasks", "implement", "bug", "check", "merge", "other"]


def stage_of(raw, reply_to):
    t = raw.strip()
    low = t.lower()
    if re.search(r"/speckit[.-]constitution", low): return "constitution"
    if re.search(r"/speckit[.-]specify", low) and not re.match(r"(q\d|question)", low): return "specify"
    if re.match(r"/speckit[.-]clarify", low): return "clarify"
    if re.match(r"/speckit[.-]plan", low): return "plan"
    if re.search(r"/speckit[.-](tasks|analyze)|/jira-(push|backfill)|apply fixes for all analysis|follow-up tickets|"
                 r"move them into two stories|add them to tasks\.md|rename them to", low): return "tasks"
    if re.match(r"(\ufeff)?\s*(\d{3} )?bug\b|.*\bbug (in|from)\b", low) or re.search(r"\b(403|404|500)\b.*(fix|bug)", low): return "bug"
    if re.match(r"(q\d+\s*[:=]|question \d|[a-d](\b|[.,:])|custom answer|points:|med's answers|yes\b|b,|a,|option \d)", low) and reply_to \
            and re.search(r"clarif|question|option|recommend", reply_to, re.I): return "clarify"
    if re.match(r"(d\d|decisions for|all recommended|\d\. technique)", low) or "speckit.plan" in low or "/speckit-plan" in low: return "plan"
    if re.search(r"merge (00\d|.*into main)|is validated|validated, merged", low): return "merge"
    if re.search(r"browser check|checked in the browser|checks done|quickstart", low): return "check"
    if re.search(r"/jira-next|implement|\brun [12]\b|\bus\d|do t0|go on with|lighter pace|rework|park-\d+|start feature|spike", low): return "implement"
    return "other"


NAME_ALIASES = {"Mohamed": "Mohamed Mansouri", "med": "Mohamed Mansouri", "Oumayma": "Mohamed Mansouri"}


def first_line(text):
    for line in text.splitlines():
        line = line.strip().lstrip("\ufeff#*-> ").strip()
        if line:
            return line[:140]
    return ""


def kind_of(text):
    t = text.strip()
    m = re.match(r"/(speckit[.-]\w+|jira-\w+)", t)
    return m.group(1).replace("speckit-", "speckit.") if m else ""


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="site")
    args = ap.parse_args()

    commits = commits_by_prompt()
    overrides_path = HERE / "stages.json"
    overrides = json.loads(overrides_path.read_text(encoding="utf-8")) if overrides_path.exists() else {}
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
        rid = r.get("id", f.stem)
        ov = overrides.get(rid) or [None, None]
        feat = r.get("feature") or ov[0] or feature_of(r, raw)
        stage = r.get("stage") if r.get("stage") in STAGES else (ov[1] or stage_of(raw, r.get("in_reply_to", "")))
        records.append({
            "feature": feat,
            "stage": stage,
            "title": first_line(raw),
            "operator": NAME_ALIASES.get(r.get("operator", ""), r.get("operator", "")),
            "id": r.get("id", f.stem),
            "timestamp": r.get("timestamp", ""),
            "completed": r.get("completed", ""),
            "branch": r.get("branch", ""),
            "author": NAME_ALIASES.get(r.get("author", ""), r.get("author", "")),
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
        "features": {k: {"name": FEATURES[k][0], "desc": FEATURES[k][1], "owners": FEATURES[k][2]} for k in ORDER},
        "stages": STAGES,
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
