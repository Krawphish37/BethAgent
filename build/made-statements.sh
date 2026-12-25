#!/usr/bin/env bash
# The check of made statements (GAPS S283): what a query reads before it runs is only what its statement can need, and a
# statement whose need is judged wrong loses rows without a word. So the program makes statements from parts, with a fixed
# seed, over a small made Data folder of each game, and asks each one narrowed (as the first question of a fresh engine, and as
# the second one) and with every record of every type read. Any difference is a fault: BethAgent.Query.Columns/Narrowing.cs.
#
#   bash build/made-statements.sh [Game ...]        (no game named: all six; no game needs to be installed)
#
# MADE_SEED (1) and MADE_COUNT (1000): other statements, or more of them. A fault is printed with its number; that one alone:
#   <BethAgent.Query.Columns/bin/<Game>>/bethcolumns.exe --narrowing <Data> <plugins.txt> <seed> <count> <number>
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"; . "$ROOT/build/against-mutagen.sh"
[ $# -gt 0 ] || set -- $ALL_GAMES
SEED="${MADE_SEED:-1}"; COUNT="${MADE_COUNT:-1000}"
python -I "$(cygpath -w "$ROOT/build/made-answers-said.py")" --folders "$(cygpath -w "$WORKDIR/made")" "$@" || bad_line "the made folders weren't written"
built=()
for G in "$@"; do build_check made-statements "$G" BethAgent.Query.Columns "$ROOT/BethAgent.Query.Columns/bin/$G" && built+=("$G"); done
[ -z "${BA_BUILD_ONLY:-}" ] || finish
one() {
  local folder; folder="$(cygpath -m "$WORKDIR/made/$1")"
  ${BA_GATE:-} "$ROOT/BethAgent.Query.Columns/bin/$1/bethcolumns.exe" --narrowing "$folder/game/Data" "$folder/plugins.txt" "$SEED" "$COUNT" > "$LOGS/made-statements-$1.log" 2>&1
  echo $? > "$WORKDIR/code-$1"
  # Its made partial forms (GAPS S286), as the winners scope shows them, against Mutagen's MergeOnto
  case "$1" in Skyrim|Fallout4|Starfield)
    ${BA_GATE:-} "$ROOT/BethAgent.Query.Columns/bin/$1/bethcolumns.exe" --partial "$folder/game/Data" "$folder/plugins.txt" > "$LOGS/made-partial-$1.log" 2>&1
    echo $? > "$WORKDIR/partial-$1" ;;
  esac
}
# Three games at a time
for ((i = 0; i < ${#built[@]}; i += 3)); do for G in "${built[@]:i:3}"; do one "$G" & done; wait; done
for G in ${built[@]+"${built[@]}"}; do
  log="$LOGS/made-statements-$G.log"; line="$(grep -a -E '^(PASS|FAIL)  ' "$log" | tail -1 | tr -d '\r' | cut -c1-330)"
  if [ "$(cat "$WORKDIR/code-$G" 2>/dev/null)" = 0 ] && [ "${line:0:4}" = PASS ]; then echo "$line"; else bad_line "$G: ${line:-no result line} ($log)"; fi
  [ -f "$WORKDIR/partial-$G" ] || continue
  log="$LOGS/made-partial-$G.log"; line="$(grep -a -E '^(PASS|FAIL)  ' "$log" | tail -1 | tr -d '\r' | cut -c1-330)"
  if [ "$(cat "$WORKDIR/partial-$G")" = 0 ] && [ "${line:0:4}" = PASS ] && ! [[ "$line" == *": 0 winning"* ]]; then echo "$line"; else bad_line "$G, its made partial forms: ${line:-no result line} ($log)"; fi
done
finish
