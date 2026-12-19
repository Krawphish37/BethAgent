#!/usr/bin/env bash
# The one check of a game's Mutagen: every plugin is read, written back, and the copy compared with the file.
#   bash build/check-mutagen.sh <Starfield|Skyrim|Fallout4|Fallout3|FalloutNV|Oblivion> [options]
#     --version <v>    the Mutagen version to try (default: the one the game's pack uses)
#     --source <dir>   one more folder of NuGet packages, for a version that is not in packages\
#     --modes "<m> .." default "overlay mutable"; also -plain and -defaults forms (tests\BethAgent.RoundTrip\Program.cs)
#     --data <dir>     the folder of the plugins and their masters (default: BETHAGENT_DATA_<GAME>, or Steam's folder)
#     --game-data <dir> the game's Data folder, for the texts (default: the same as --data's default)
#     --list <file>    only the plugins named in this file, one a line (build\check-sets\)
#     --repeat <n>     read and write each plugin n times: some Mutagen faults come and go (default 1)
#     --out <dir>      default C:\mtg\bethagent-logs\check-mutagen\<game>-<version>
#     --recheck        compare the copies that are already there, without writing them again
# Only reads the Data folder. Ends with one line per mode; the findings are in <out>\<mode>.tsv. Exit code 0 only when
# every plugin was written every time and nothing was found.
set -u
REPO="$(cd "$(dirname "$0")/.." && pwd)"; REPOW="$(cygpath -m "$REPO")"
G="${1:-}"; shift || true
case "$G" in Starfield) STEAM="Starfield"; VAR="${BETHAGENT_DATA_STARFIELD:-}";; Skyrim) STEAM="Skyrim Special Edition"; VAR="${BETHAGENT_DATA_SKYRIM:-}";; Fallout4) STEAM="Fallout 4"; VAR="${BETHAGENT_DATA_FALLOUT4:-}";;
  Fallout3) STEAM="Fallout 3 goty"; VAR="${BETHAGENT_DATA_FALLOUT3:-}";; FalloutNV) STEAM="Fallout New Vegas"; VAR="${BETHAGENT_DATA_FALLOUTNV:-}";; Oblivion) STEAM="Oblivion"; VAR="${BETHAGENT_DATA_OBLIVION:-}";;
  *) echo "usage: check-mutagen.sh <Starfield|Skyrim|Fallout4|Fallout3|FalloutNV|Oblivion> [options]"; exit 64;; esac
GD="${VAR:-C:/Program Files (x86)/Steam/steamapps/common/$STEAM/Data}"; D=""; V=""; SRC=""; MODES="overlay mutable"; LIST=""; N=1; OUT=""; RE=0
while [ $# -gt 0 ]; do case "$1" in
  --version) V="$2"; shift 2;; --source) SRC="$2"; shift 2;; --modes) MODES="$2"; shift 2;; --data) D="$2"; shift 2;; --game-data) GD="$2"; shift 2;;
  --list) LIST="$2"; shift 2;; --repeat) N="$2"; shift 2;; --out) OUT="$2"; shift 2;; --recheck) RE=1; shift;; *) echo "unknown option $1"; exit 64;; esac; done
GD="$(cygpath -m "$GD")"; D="$(cygpath -m "${D:-$GD}")"
[ -d "$D" ] || { echo "no such folder: $D"; exit 2; }
# The author's PC runs heavy work through a memory gate; anywhere else the command just runs
GATE=C:/mtg/cov/agent-kit/heavy.sh; run() { if [ -f "$GATE" ]; then bash "$GATE" bethagent "$@"; else "$@"; fi; }
build() { local log; log="$(dotnet build "$@" -c Release -v q -nodeReuse:false 2>&1)" || { echo "$log" | grep -E 'error' | sort -u | head -8; exit 2; }; }
SOURCES="$(cygpath -w "$REPO/packages")"; [ -n "$SRC" ] && SOURCES="$(cygpath -w "$SRC")%3B$SOURCES"
if [ -n "${BETH_OFFLINE_PACKAGES:-}" ]; then SOURCES="$BETH_OFFLINE_PACKAGES%3B$SOURCES"; else SOURCES="https://api.nuget.org/v3/index.json%3B$SOURCES"; fi
build "$REPOW/tests/BethAgent.CopyCheck" "-p:RestoreSources=$SOURCES"
build "$REPOW/tests/BethAgent.RoundTrip" "-p:Game=$G" ${V:+"-p:CheckVersion=$V"} "-p:RestoreSources=$SOURCES"
[ -n "$V" ] || V="$(dotnet msbuild "$REPOW/tests/BethAgent.RoundTrip" "-p:Game=$G" -getProperty:CheckVersion | tr -d '\r')"
X="$REPO/tests/BethAgent.RoundTrip/bin/$G-$V/Release/net10.0/bethroundtrip.exe"; C="$REPO/tests/BethAgent.CopyCheck/bin/Release/net10.0/bethcopycheck.exe"
[ -f "$X" ] && [ -f "$C" ] || { echo "the check's programs were not built"; exit 2; }
OUT="$(cygpath -m "${OUT:-C:/mtg/bethagent-logs/check-mutagen/$G-$V}")"; mkdir -p "$OUT"
# The texts: the games keep their strings files inside archives
export BETH_STRINGS="$OUT/strings"
[ $RE = 1 ] || { rm -f "$OUT/strings/"*trings; "$X" strings-all "$GD" "$OUT/strings" | sed 's/^/  /'; }
SIZES=(); [ "$G" = Starfield ] && SIZES=(--sizes "$D"); [ "$G" = Oblivion ] && SIZES=(--header 20)
if [ -n "$LIST" ]; then NAMES="$(tr -d '\r' < "$LIST" | grep -v -E '^#|^$')"; else NAMES="$(ls -S -r "$D" | grep -i -E '\.(esm|esl|esp)$')"; fi
worst=0; summary=""
for M in $MODES; do
  mkdir -p "$OUT/$M"; T="$OUT/$M.tsv"; L="$OUT/$M.txt"; rm -f "$T"; : > "$L"; same=0; found=0; failed=0; partly=0
  while IFS= read -r p; do
    good=0; bad=0; full=""; est=4
    [ -f "$D/$p" ] || { echo "$p: NOT IN $D" | tee -a "$L"; failed=$((failed+1)); continue; }
    sz=$(stat -c %s "$D/$p"); [ "$sz" -gt 100000000 ] && est=8; [ "$sz" -gt 400000000 ] && est=14
    if [ "$sz" -gt 1000000000 ]; then est=20; case "$M" in mutable*) full=1; est=45;; esac; fi
    if [ $RE = 0 ]; then
      rm -f "$OUT/$M/$p"
      for _ in $(seq "$N"); do
        r="$(HEAVY_FULL=$full HEAVY_EST_GB=$est run "$X" "$M" "$D/$p" "$D" "$OUT/$M/try/$p" < /dev/null 2>&1 | grep -E '^(OK|FAILED)|xception' | head -1 | cut -c1-500)"
        case "$r" in OK*) good=$((good+1)); mv -f "$OUT/$M/try/$p" "$OUT/$M/$p"; [ -d "$OUT/$M/try/Strings" ] && { mkdir -p "$OUT/$M/Strings"; mv -f "$OUT/$M/try/Strings/"* "$OUT/$M/Strings/" 2>/dev/null; };; *) bad=$((bad+1)); echo "  ${r:-FAILED $p $M: the program gave no answer}" >> "$L";; esac
      done
    elif [ -f "$OUT/$M/$p" ]; then good=1; else bad=1; fi
    if [ $good = 0 ]; then failed=$((failed+1)); echo "$p: NOT WRITTEN ($bad of $bad tries failed)" >> "$L"; continue; fi
    [ $bad -gt 0 ] && { partly=$((partly+1)); echo "$p: WRITTEN ONLY $good OF $((good+bad)) TIMES" >> "$L"; }
    "$C" "$D/$p" "$OUT/$M/$p" --tsv "$T" --strings-a "$OUT/strings" --strings-b "$OUT/$M/Strings" "${SIZES[@]}" < /dev/null >> "$L" 2>&1
    case $? in 0) same=$((same+1));; 1) found=$((found+1));; *) echo "$p: THE CHECK ITSELF FAILED" >> "$L"; failed=$((failed+1));; esac
  done <<< "$NAMES"
  rm -rf "${OUT:?}/${M:?}/try"
  line="$G $V $M: nothing to report on $same, findings on $found, not written $failed"; [ $partly -gt 0 ] && line="$line, written only some of the time $partly"
  echo "$line"; grep -E 'NOT WRITTEN|ONLY [0-9]+ OF|CHECK ITSELF' "$L" | sed 's/^/  /' | head -12
  [ -f "$T" ] && awk -F'\t' '$2=="finding" {n[$3" "$4" "$5]+=$6; if(!(($3" "$4" "$5) in e)) e[$3" "$4" "$5]=$1} END {for (k in n) printf "%12d  %s  (%s)\n", n[k], k, e[k]}' "$T" | sort -rn | head -12
  [ $((found+failed+partly)) -gt 0 ] && worst=1
done
echo "details: $OUT"
exit $worst
