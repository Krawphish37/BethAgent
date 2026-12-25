#!/usr/bin/env bash
# The walk check (GAPS S252): holds the byte link walk (BethAgent.Records LinkByteWalker) against Mutagen
# in each game, on that game's sample plugin, by place, by value and by field (BethAgent.Records.LinkPositions).
#
#   bash build/walk-check.sh [Game ...]        (no game named: all six)
#
# THE RULE: a game's pack goes out only while this check passes for that game. The walk gives the links that query's
# byte-read columns and list views, check's own-links line, profile and evidence answer from; where it misses or
# misplaces a link those answers are wrong without a word. A game that fails here is fixed before a release (its
# layouts in BethAgent.SchemaGen/inputs/<game>/HandReadLayouts.xml, or the walk), not shipped with a note.
# After a change to the walk, the layouts, the schema generator or Mutagen: run this, and build/columns-vs-mutagen.py
# on the same samples (every byte-read column and list view against Mutagen's read).
#
# Beside the samples: small made plugins with cases no installed plugin has (build/made-records.py).
# The samples, where the games are, the packages, and the counts a run must reach: build/against-mutagen.sh.
# (Starfield.esm as a whole is in bethrecord-tests link-positions.) WALK_CAP=100000000 checks every record of the
# samples instead of 150 a type.
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"; . "$ROOT/build/against-mutagen.sh"
[ $# -gt 0 ] || set -- $ALL_GAMES
python -I "$(cygpath -w "$ROOT/build/made-records.py")" "$(cygpath -w "$WORKDIR/made")" || bad_line "the made records weren't written"
for G in "$@"; do
  sample "$G" || continue
  OUT="$ROOT/BethAgent.Records.LinkPositions/bin/$G"; D="$(cygpath -w "$DATA")"
  build_check walk-check "$G" BethAgent.Records.LinkPositions "$OUT" || continue
  [ -z "${BA_BUILD_ONLY:-}" ] || continue
  one_run walk-check "$G" "$SAMPLE" "$OUT/bethlinkpos.exe" "$D" "$SAMPLE" "${WALK_CAP:-150}"
  one_run walk-check "$G" "$MAIN" "$OUT/bethlinkpos.exe" "$D" "$MAIN" 150
  if [ -f "$WORKDIR/made/$G/made.esm" ]; then one_run walk-check "$G" made.esm "$OUT/bethlinkpos.exe" "$(cygpath -w "$WORKDIR/made/$G")" made.esm
  elif [ "$G" != Starfield ]; then bad_line "$G: no made records"; fi   # (Starfield has none yet)
done
finish
