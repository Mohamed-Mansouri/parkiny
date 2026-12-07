#!/usr/bin/env bash
# Which prompt wrote this line?   tools/who-wrote.sh src/Parkiny.Api/Program.cs 42
set -e
file="$1"; line="$2"
sha=$(git blame -L "$line,$line" --porcelain -- "$file" | head -1 | cut -d' ' -f1)
pid=$(git log -1 --format=%B "$sha" | sed -n 's/^Prompt-Id: //p')
echo "$file:$line  ->  commit ${sha:0:7}  ->  ${pid:-unknown}"
[ -f "prompts/records/$pid.json" ] && python3 -c "import json,sys;r=json.load(open(sys.argv[1],encoding='utf-8'));print('\n'+r['raw_prompt'])" "prompts/records/$pid.json"
