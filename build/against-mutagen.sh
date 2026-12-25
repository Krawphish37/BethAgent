# Shared by walk-check.sh, columns-check.sh and refs-check.sh (sourced, not run): the samples, the build of a check for a
# game, one run of it, and the counts a run must reach.
#
# The samples are official plugins: Skyrim Dawnguard.esm, Fallout 4 DLCRobot.esm, Fallout 3 Anchorage.esm, New Vegas
# DeadMoney.esm, Oblivion Knights.esp, Starfield kgcdoom.esm and sfta01.esm; and beside them the game's own main file,
# 150 records a type: a sample lacks many types (Knights.esp 33 of Oblivion's: no race, potion or magic effect, GAPS S266).
# A game that is not installed is SKIPPED, and said so: its pack is then not proven on this PC.
# Where the games are: BETHAGENT_DATA_<GAME> (a Data folder), else Steam's default folder.
# Packages: BA_NUGET_SOURCES when set (as release-check.sh), else this PC's NuGet cache; and the repository's packages\.
#
# build/gate-baseline.tsv holds what each run compared (its COUNTS line) when it was last written: a run that compares
# fewer records, columns or links than that, or leaves more to Mutagen, FAILS, whatever it found equal. After a change
# that is meant to compare less, look at why, then write the file again: GATE_BASELINE=write bash build/<check>.sh [Game]
LOGS="${BA_LOGS:-$ROOT/../bethagent-logs}"; mkdir -p "$LOGS"
STEAM='C:/Program Files (x86)/Steam/steamapps/common'
SOURCES="${BA_NUGET_SOURCES:-$(cygpath -w "$USERPROFILE")\\.nuget\\packages;C:\\mtg\\o55\\nuget;C:\\mtg\\bethagent-stable-nuget}"
ALL_GAMES='Skyrim Fallout4 Fallout3 FalloutNV Oblivion Starfield'
BASELINE="$ROOT/build/gate-baseline.tsv"
fail=0; skipped=0
WORKDIR="$(mktemp -d)"; trap 'rm -rf "$WORKDIR"' EXIT
bad_line() { echo "FAIL  $*"; fail=$((fail+1)); }

# sample <Game>: SAMPLE, MAIN and DATA for it; false when the game can't be checked here
sample() {
  local F
  case "$1" in
    Skyrim)    F='Skyrim Special Edition'; SAMPLE=Dawnguard.esm; MAIN=Skyrim.esm ;;
    Fallout4)  F='Fallout 4';              SAMPLE=DLCRobot.esm;  MAIN=Fallout4.esm ;;
    Fallout3)  F='Fallout 3 goty';         SAMPLE=Anchorage.esm; MAIN=Fallout3.esm ;;
    FalloutNV) F='Fallout New Vegas';      SAMPLE=DeadMoney.esm; MAIN=FalloutNV.esm ;;
    Oblivion)  F='Oblivion';               SAMPLE=Knights.esp;   MAIN=Oblivion.esm ;;
    Starfield) F='Starfield';              SAMPLE=kgcdoom.esm,sfta01.esm; MAIN=Starfield.esm ;;
    *) bad_line "$1: not a game this check knows"; return 1 ;;
  esac
  local V="BETHAGENT_DATA_$(echo "$1" | tr a-z A-Z)" f missing=""; DATA="${!V:-$STEAM/$F/Data}"
  for f in ${SAMPLE//,/ } "$MAIN"; do [ -f "$DATA/$f" ] || missing="$missing $f"; done
  if [ -n "$missing" ]; then echo "SKIP  $1:$missing not in $DATA (the game is not installed here): NOT PROVEN on this PC"; skipped=$((skipped+1)); return 1; fi
}

# build_check <check> <Game> <project> <output folder>
# (BA_BUILT=1: the caller has built them all, one after the other, and runs the games side by side)
build_check() {
  if [ -n "${BA_BUILT:-}" ]; then [ -f "$4/schema.db" ] && return 0; bad_line "$2: the check isn't built ($4)"; return 1; fi
  ( cd "$ROOT" && ${BA_GATE:-} dotnet build "$3" -c Release -p:Game=$2 -o "$(cygpath -w "$4")" -v q -nologo -nodeReuse:false \
      "-p:RestoreSources=$(cygpath -w "$ROOT/packages")%3B${SOURCES//;/%3B}" ) > "$LOGS/$1-build-$2.log" 2>&1 \
    || { bad_line "$2: the check didn't build ($LOGS/$1-build-$2.log)"; return 1; }
}

# one_run <check> <Game> <plugins> <program> [arguments]: runs it, and holds its result and its counts
one_run() {
  local check="$1" G="$2" P="$3"; shift 3
  local log="$LOGS/$check-$G-${P%%,*}.log" code counts line less
  ${BA_GATE:-} "$@" 2>&1 | tr -d '\0' > "$log"; code=${PIPESTATUS[0]}
  counts="$(grep -a -m1 '^COUNTS ' "$log" | tr -d '\r')"
  line="$(grep -a -m1 -E '^(PASS|FAIL)[ :(]' "$log" | tr -d '\r' | cut -c1-330)"
  if [ "$code" -ne 0 ] || [ "${line:0:4}" != PASS ] || [ -z "$counts" ]; then bad_line "$G $P: ${line:-no result line} ($log)"; return; fi
  less="$(python -I "$(cygpath -w "$ROOT/build/gate-baseline.py")" "$(cygpath -w "$BASELINE")" "${GATE_BASELINE:-hold}" "$check" "$G" "$P" "$counts")" \
    || { bad_line "$G $P: $less"; return; }
  echo "PASS  $G $P: ${counts#COUNTS }${less:+ ($less)}"
}

# BA_BUILD_ONLY=1: a check builds itself for the games named, and runs nothing
finish() {
  [ $fail -eq 0 ] && echo "RESULT: PASS$([ $skipped -gt 0 ] && echo " ($skipped skipped: not proven)")" || echo "RESULT: FAIL ($fail)"
  exit $fail
}
