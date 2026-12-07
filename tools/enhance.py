#!/usr/bin/env python3
"""Enhance a raw prompt with Claude (headless) and register the raw/enhanced pair.

Usage:
  python tools/enhance.py "ajoute l'auto-remplissage d'une zone dans le builder"
  echo "raw prompt" | python tools/enhance.py
Prints the enhanced prompt on stdout. Send THAT text to Claude Code (unchanged);
the hook links it back to the raw prompt automatically.
"""
import datetime, hashlib, json, os, subprocess, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
raw = " ".join(sys.argv[1:]) if len(sys.argv) > 1 else sys.stdin.read()
raw = raw.strip()
if not raw:
    sys.exit("empty prompt")

system = (ROOT / "tools" / "enhancer.md").read_text(encoding="utf-8")
env = {**os.environ, "PARKINY_NO_TRACK": "1"}  # the enhancer call itself is not tracked
r = subprocess.run(
    ["claude", "-p", raw, "--append-system-prompt", system,
     "--allowedTools", "Read,Grep,Glob", "--output-format", "text"],
    cwd=ROOT, env=env, capture_output=True, text=True, encoding="utf-8",
)
if r.returncode:
    sys.exit(r.stderr)
enhanced = r.stdout.strip()

h = hashlib.sha256(" ".join(enhanced.split()).encode()).hexdigest()[:16]
pend = ROOT / "prompts" / "pending"
pend.mkdir(parents=True, exist_ok=True)
(pend / f"{h}.json").write_text(json.dumps(
    {"raw": raw, "enhanced": enhanced, "created": datetime.datetime.now().isoformat(timespec="seconds")},
    ensure_ascii=False, indent=2), encoding="utf-8")
print(enhanced)
