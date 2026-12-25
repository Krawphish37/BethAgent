#!/usr/bin/env bash
# The refs check (GAPS S266): what refs, check and the world link index stand on, against Mutagen's own list of each
# record's links, in each game: the world reader's links, and the byte search with the subrecords the schema rules out
# (tests/BethAgent.RefsCheck, verb gate). Some seconds a game.
#
#   bash build/refs-check.sh [Game ...]        (no game named: all six)
#
# THE RULE: as the walk check's (build/walk-check.sh): a game's pack goes out only while this passes for that game.
# The samples, where the games are and the packages: as walk-check.sh; every record of the sample, and 150 records a
# type of the game's own main file.
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"; . "$ROOT/build/against-mutagen.sh"
[ $# -gt 0 ] || set -- $ALL_GAMES
for G in "$@"; do
  sample "$G" || continue
  OUT="$ROOT/tests/BethAgent.RefsCheck/bin/$G"
  build_check refs-check "$G" tests/BethAgent.RefsCheck "$OUT" || continue
  [ -z "${BA_BUILD_ONLY:-}" ] || continue
  for P in ${SAMPLE//,/ }; do
    one_run refs-check "$G" "$P" "$OUT/bethrefs-check.exe" --data "$(cygpath -w "$DATA")" --scratch "$(cygpath -w "$WORKDIR/refs")" gate "$P" 100000000
  done
  one_run refs-check "$G" "$MAIN" "$OUT/bethrefs-check.exe" --data "$(cygpath -w "$DATA")" --scratch "$(cygpath -w "$WORKDIR/refs")" gate "$MAIN" 150
done
finish
