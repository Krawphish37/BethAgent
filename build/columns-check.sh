#!/usr/bin/env bash
# The column check (GAPS S261): every column query reads from a record's own bytes, each ALONE, against Mutagen's record,
# for every record of each game's sample plugin (BethAgent.Query.Columns). About a minute a game.
#
#   bash build/columns-check.sh [Game ...]        (no game named: all six)
#
# THE RULE: as the walk check's (build/walk-check.sh): a game's pack goes out only while this passes for that game. A
# column that is wrong from the bytes answers wrong without a word. build/columns-vs-mutagen.py asks the finished program
# instead, whole views at a time; it can't see a column whose neighbor sends the statement to Mutagen.
#
# Beside the samples: small made plugins with cases no installed plugin has (build/made-records.py).
# The samples, where the games are, and the counts a run must reach: build/against-mutagen.sh.
# In the games with texts in several languages the sample is read once more in French (GAPS S266: English alone passed
# with a reader that gave English for every language).
#
# COLUMNS_PART: only that part of a game's check, for a caller that runs them side by side (release-check.sh): sample (the sample
# plugin whole, and the made records), main (150 records a type of the main file, in French too) or partial (the winning partial forms).
set -u
PART="${COLUMNS_PART:-}"; case "$PART" in ""|sample|main|partial) ;; *) echo "FAIL  COLUMNS_PART: no part $PART"; exit 1 ;; esac
part() { [ -z "$PART" ] || [ "$PART" = "$1" ]; }
ROOT="$(cd "$(dirname "$0")/.." && pwd)"; . "$ROOT/build/against-mutagen.sh"
[ $# -gt 0 ] || set -- $ALL_GAMES
python -I "$(cygpath -w "$ROOT/build/made-records.py")" "$(cygpath -w "$WORKDIR/made")" || bad_line "the made records weren't written"
for G in "$@"; do
  sample "$G" || continue
  OUT="$ROOT/BethAgent.Query.Columns/bin/$G"; D="$(cygpath -w "$DATA")"
  build_check columns-check "$G" BethAgent.Query.Columns "$OUT" || continue
  [ -z "${BA_BUILD_ONLY:-}" ] || continue
  part sample && one_run columns-check "$G" "$SAMPLE" "$OUT/bethcolumns.exe" "$D" "$SAMPLE"
  if part main; then
  export COLUMNS_CAP=150
  one_run columns-check "$G" "$MAIN" "$OUT/bethcolumns.exe" "$D" "$MAIN"
  case "$G" in Skyrim|Fallout4|Starfield) export COLUMNS_LANG=French; one_run columns-check-French "$G" "$MAIN" "$OUT/bethcolumns.exe" "$D" "$MAIN"; unset COLUMNS_LANG ;; esac
  unset COLUMNS_CAP
  fi
  # Every winning partial form of the load order here (GAPS S286), as the winners scope shows it, against Mutagen's MergeOnto. How many
  # there are is this PC's: no count is held against the baseline
  if part partial; then case "$G" in Skyrim|Fallout4|Starfield)
    log="$LOGS/columns-check-partial-$G.log"; HEAVY_EST_GB=12 ${BA_GATE:-} "$OUT/bethcolumns.exe" --partial "$D" - > "$log" 2>&1; code=$?
    line="$(grep -a -E '^(PASS|FAIL)  ' "$log" | tail -1 | tr -d '\r' | cut -c1-330)"
    if [ $code -eq 0 ] && [ "${line:0:4}" = PASS ]; then echo "$line"; else bad_line "$G, its winning partial forms: ${line:-no result line} ($log)"; fi ;;
  esac; fi
  # The made records of this game (build/made-records.py)
  part sample || continue
  if [ -f "$WORKDIR/made/$G/made.esm" ]; then one_run columns-check "$G" made.esm "$OUT/bethcolumns.exe" "$(cygpath -w "$WORKDIR/made/$G")" made.esm
  elif [ "$G" != Starfield ]; then bad_line "$G: no made records"; fi   # (Starfield has none yet)
done
finish
