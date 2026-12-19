#!/usr/bin/env bash
# Asks the same questions of two programs and says which answers differ. The [cost] line (time taken) is left out.
#   bash build/same-answers.sh <name a> "<program a>" "<home a or ->" <name b> "<program b>" "<home b or ->" [questions file]
# A home of "-" leaves BETHAGENT_HOME and SFSEARCH_HOME unset (the program finds its own). Answers go to C:\mtg\bethagent-logs\answers\<name>\.
# B_FIRST: words put before each question for program b only (B_FIRST="--game Skyrim" asks BethAgent's engine for that game).
NA="$1"; PA="$2"; HA="$3"; NB="$4"; PB="$5"; HB="$6"; Q="${7:-/c/mtg/bethagent/build/same-answers-starfield.txt}"
OUT=/c/mtg/bethagent-logs/answers
mkdir -p "$OUT/$NA" "$OUT/$NB"
cd /c/Windows/Temp || exit 2
ask() { # <program> <home> <out file> <question>
  if [ "$2" = "-" ]; then (unset SFSEARCH_HOME BETHAGENT_HOME; eval "\"$1\" $5 $4") > "$3" 2>&1
  else (export SFSEARCH_HOME="$2" BETHAGENT_HOME="$2"; eval "\"$1\" $5 $4") > "$3" 2>&1; fi
  echo "exit $?" >> "$3"
}
# SFSearch's names and BethAgent's are read as the same word, so an older SFSearch can be the first program
names() { sed -E 's/SFSearch|BethAgent/NAME/g; s/SFSEARCH_|BETHAGENT_/NAME_/g; s/sfsearch|bethagent/name/g; s/\b(sfs|beth)_/tool_/g; s/\b(sfs|beth)\.(cmd|ps1)/cmd/g'; }
n=0; same=0; diff=0
while IFS= read -r q || [ -n "$q" ]; do
  case "$q" in ''|'#'*) continue;; esac
  n=$((n+1))
  ask "$PA" "$HA" "$OUT/$NA/$n.txt" "$q" ""
  ask "$PB" "$HB" "$OUT/$NB/$n.txt" "$q" "${B_FIRST:-}"
  if cmp -s <(grep -v '^\[cost\]' "$OUT/$NA/$n.txt" | names) <(grep -v '^\[cost\]' "$OUT/$NB/$n.txt" | names); then same=$((same+1)); r=same
  else diff=$((diff+1)); r=DIFFERENT; fi
  printf '%-10s %2d  %6d lines  %s\n' "$r" "$n" "$(wc -l < "$OUT/$NA/$n.txt")" "$q"
done < "$Q"
echo "$same of $n answers the same; $diff different ($NA against $NB)"
