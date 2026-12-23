#!/usr/bin/env bash
# BethAgent's byte readers over the test cases of the Mutagen rebuild: small plugins cut out of installed mods, each with
# the tricky or damaged records that once showed a fault (C:\\Modding\\UnknownProfiler\\test-cases, its README.md). The
# column check and the walk check of each. For this PC, after a fix: no part of the release check, whose made records
# (made-records.py) hold the shapes that were BethAgent's own faults.
#
#   bash build/cases-check.sh [Game ...]          (BA_CASES: another folder of cases; BA_GATE as in against-mutagen.sh)
#
# Two kinds of plugin are no failure and are listed apart: one with no record of a type the checks read (its case is its
# groups), and one that Mutagen refuses, where the case is that it does. Those are known by name: the folders ending in
# .damaged, and what cases.tsv says is refused. Any other unread record fails, and so does a value that differs, whatever
# else the plugin holds (GAPS S282: an unread record beside wrong values passed as "refused").
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"; . "$ROOT/build/against-mutagen.sh"
CASES="${BA_CASES:-C:/Modding/UnknownProfiler/test-cases}"
[ -d "$CASES" ] || { echo "SKIP  no test cases at $CASES"; exit 0; }
[ $# -gt 0 ] || set -- $ALL_GAMES
REFUSED="$(awk -F'\t' 'tolower($9) ~ /refused/ && $13 != "" { print $13 }' "$CASES/cases.tsv" 2>/dev/null | tr '\\' '/')"
# may_refuse <Game> <folder> <plugin>: the case is, or may be, that Mutagen refuses it
may_refuse() { case "$2" in *.damaged) return 0 ;; esac; grep -qixF "$1/$2/$3" <<< "$REFUSED"; }
# differs <columns' output> <walk's output>: a value, a link or a field that isn't Mutagen's
differs() {
  grep -aq ' values, [1-9][^ ]* different in ' <<< "$1" \
    || grep -aqE '^BY VALUE: .*(walk-only|Mutagen-only) [1-9]|^BY FIELD: [1-9]|^  [^:]+: [1-9][0-9]* differences' <<< "$2"
}
for G in "$@"; do
  C="$ROOT/BethAgent.Query.Columns/bin/$G"; W="$ROOT/BethAgent.Records.LinkPositions/bin/$G"; ok=0; empty=0; refused=0; before=$fail
  build_check cases-check "$G" BethAgent.Query.Columns "$C" || continue
  build_check cases-check "$G" BethAgent.Records.LinkPositions "$W" || continue
  for F in "$CASES/$G"/*/*.es[pml]; do
    [ -f "$F" ] || continue
    P="$(basename "$F")"; D="$(cygpath -w "$(dirname "$F")")"; N="$(basename "$(dirname "$F")")"
    a="$(timeout 300 "$C/bethcolumns.exe" "$D" "$P" 2>&1 | tr -d '\0')"; b="$(timeout 300 "$W/bethlinkpos.exe" "$D" "$P" 100000000 2>&1 | tr -d '\0')"
    if grep -q '^PASS' <<< "$a" && grep -q '^PASS' <<< "$b"; then ok=$((ok+1))
    elif differs "$a" "$b"; then bad_line "$G $N: $(grep -a '^FAIL\|differ \| x ' <<< "$a
$b" | head -4 | cut -c1-300)"
    elif may_refuse "$G" "$N" "$P" && grep -aq ' refused: \|Mutagen couldn.t read' <<< "$a$b"; then refused=$((refused+1))
    elif grep -q ': 0 records; 0 columns' <<< "$a" && grep -q ': 0 records of 0 types' <<< "$b"; then empty=$((empty+1))
    else bad_line "$G $N: $(grep -a '^FAIL\|differ \| x ' <<< "$a
$b" | head -4 | cut -c1-300)"; fi
  done
  echo "$([ $fail = $before ] && echo PASS || echo FAIL)  $G: $ok case plugins agree, $empty hold no record the checks read, $refused refused by Mutagen as they should be"
done
finish
