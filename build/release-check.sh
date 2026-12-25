#!/usr/bin/env bash
# The release check: makes the download from a clean copy of what is committed, installs it the way a downloader does
# and asks it questions. Run it before every release; a release goes out only when the last line says PASS.
#
#   bash build/release-check.sh <work folder>
#
# <work folder> is made new each time (it must be empty or missing, or hold an earlier run of this check).
# Nothing in this script names a PC: where things are on the PC that runs it comes from these, all optional:
#   BA_NUGET_SOURCES   package folders to restore from instead of nuget.org, separated by ';' (the repository's own
#                      packages\ is always used). Example: this PC's NuGet cache, so nothing is downloaded.
#   BA_CHAMPOLLION_ZIP a kept copy of Champollion's release zip (else build.ps1 downloads it)
#   BA_GATE            a command put before the build (a memory gate), e.g. "bash /path/heavy.sh name"
#   BA_PRIVATE         more words that must not be in the download, separated by ',' (an email address, a nickname)
#   BA_ZIP_WORDS       folders that no file of the download may name, separated by ',' (where the libraries were built)
#   BA_COMPARED        a commit whose comparisons with Mutagen, made statements and two-way questions (9 to 12 and 14 below) have passed:
#                      they aren't run again when only files differ from it that no reading of a plugin goes through (NOT_READING below:
#                      this check, the texts, the service and the agent server) and, in Directory.Build.props, BethAgent's version
#   BA_LAST_ZIP        the zip of the version that is out: the new one is then unpacked over it, as an update is
# What it checks:
#   1. the tree as committed builds in a new folder with an empty package cache, with 0 warnings (build.ps1 -Zip)
#   2. the zip: forward-slash names, one top folder, .NET inside
#   3. no file of the download holds this PC's user name, PC name, user folder or the build folder
#   4. unpacked by Windows' own tar into a folder with spaces, brackets and a letter outside English:
#      Setup.cmd /noregister (registers nothing), its settings file is valid UTF-8 JSON naming a program that is there
#   5. version, packs (all six games), and one count per game that is installed on this PC, each game found by itself
#      (no BETHAGENT_* variable is set); a game that is not installed must answer with the SetData line;
#      every game's stored queries pass 'saved check' (each names only fields that game's Mutagen build has)
#   6. the service: start, a question through it, status, stop
#   7. the agent server ("BethAgent.exe mcp --home <folder>"): the tool list and one call
#   8. nothing of an installed .NET is loaded by the running programs (the PC needs none); a PC that stays short of memory
#      is answered; an update over the version that is out keeps settings and saved queries (BA_LAST_ZIP)
#   9. the walk check (build/walk-check.sh of the same copy): in every game, the byte link walk gives the links Mutagen
#      gives. A game that fails, or that is not on this PC to be checked, fails the release: its pack is not proven
#  10. the column check (build/columns-check.sh of the same copy): in every game, each column query reads from the bytes,
#      alone and beside others, is Mutagen's value. As 9: a game that fails or is not here fails the release
#  11. the refs check (build/refs-check.sh of the same copy): in every game, the links refs and the world link index find
#      are Mutagen's. As 9
#  12. the installed program answers questions asked two ways alike, in every game (build/answers-check.py): filters,
#      refs, winners, pages, joins, languages. As 9
#  13. the installed program answers the made questions (build/made-answers*.py, about 430 over made plugins, no game needed):
#      plugins, archives and strings files in trouble; check, compare, assets, scripts; dialogue, sources and conditions in all six
#      games; the agent server, the service and the command line
#  14. statements made from parts with a fixed seed (build/made-statements.sh of the same copy; no game needed): in every
#      game, a query over what it reads first gives the rows SQLite gives over plain tables of everything. As 9
#   9 to 11 also fail when they compare less than build/gate-baseline.tsv says they did, and 12 and 13 when a group asks fewer
#   questions than build/question-counts.tsv says (QUESTIONS=write writes it again, after a change that is meant to ask fewer).
#   9 to 14 run side by side, each game in folders of its own: BA_MANY (6) at a time, in all about 20 GB of memory. Only the
#   questions to the service run alone: some of them look at which programs run on the PC.
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WORK="${1:?give a work folder}"
mkdir -p "$WORK" && WORK="$(cd "$WORK" && pwd)"
[ -z "$(ls -A "$WORK" | grep -v -x -E 'src|cache|install.*|logs|appdata')" ] || { echo "FAIL: $WORK holds other things: give a new folder"; exit 2; }
fail=0
ok()  { echo "PASS  $*"; }
# How long each part takes (what a gate costs decides whether it is run)
SECONDS=0; last=0
took() { echo "TIME  $1: $(((SECONDS-last)/60)) min $(((SECONDS-last)%60)) s"; last=$SECONDS; }
bad() { echo "FAIL  $*"; fail=$((fail+1)); }
W() { cygpath -w "$1"; }
unset BETHAGENT_HOME BETHAGENT_ENGINE_HOME BETHAGENT_PACKS BETHAGENT_GAME BETHAGENT_DATA
for g in STARFIELD SKYRIM FALLOUT4 FALLOUT3 FALLOUTNV OBLIVION; do unset BETHAGENT_DATA_$g BETHAGENT_PLUGINS_TXT_$g; done
unset WALK_CAP COLUMNS_CAP COLUMNS_LANG GATE_BASELINE      # what would make the checks compare less, or write their counts

# ---------------------------------------------------------------- 1. build from what is committed
SRC="$WORK/src"; CACHE="$WORK/cache"; LOGS="$WORK/logs"
# An install folder of an earlier run may have a service running from it
for old in "$WORK"/install*/BethAgent/bin/BethAgent.exe; do [ -f "$old" ] && "$old" service stop > /dev/null 2>&1 < /dev/null; done
rm -rf "$SRC" "$CACHE" "$LOGS" "$WORK"/install* "$WORK/appdata"
mkdir -p "$SRC" "$CACHE" "$LOGS"
[ -z "$(git -C "$ROOT" status --porcelain -- . ':!out' ':!dist')" ] || echo "NOTE  the tree has changes that are not committed: they are not in this check"
# (the commit itself, not the index: a change that is only staged would go out under the commit's name)
git -C "$ROOT" archive HEAD | tar -x -C "$SRC" || { echo "FAIL: couldn't copy the tree"; exit 2; }
rm -rf "$SRC/design"          # not part of a public tree, and the build must not need it
COMMIT="$(git -C "$ROOT" rev-parse --short HEAD)"
if [ -n "${BA_CHAMPOLLION_ZIP:-}" ]; then mkdir -p "$SRC/dist/cache" && cp "$BA_CHAMPOLLION_ZIP" "$SRC/dist/cache/"; fi
export NUGET_PACKAGES="$(W "$CACHE")\\"
if [ -n "${BA_NUGET_SOURCES:-}" ]; then export RestoreSources="$(W "$SRC/packages");$BA_NUGET_SOURCES"; fi
echo "== building $COMMIT in $SRC (log: $LOGS/build.log)"
( cd "$SRC" && ${BA_GATE:-} powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 -Zip ) > "$LOGS/build.log" 2>&1
code=$?
unset RestoreSources
grep '^\[build\]' "$LOGS/build.log" | tail -4 | cut -c1-240
ZIP="$(ls "$SRC"/dist/BethAgent-*-win-x64.zip 2>/dev/null | head -1)"
if [ $code -ne 0 ] || [ -z "$ZIP" ]; then bad "the build (exit $code): $(grep -v '^\[build\]' "$LOGS/build.log" | grep -v '^\s*$' | tail -6 | cut -c1-300)"; echo "RESULT: FAIL"; exit 1; fi
ok "built from a clean copy with an empty package cache, 0 warnings"; took "the build"

# ---------------------------------------------------------------- 2-8. the zip and the install
INSTALL="$WORK/install (1.0) ü test"
mkdir -p "$INSTALL" "$WORK/appdata"
python -I "$ROOT/build/release-check.py" "$(W "$ZIP")" "$(W "$INSTALL")" "$(W "$SRC")" "$(W "$WORK/appdata")" "$(W "$LOGS")" "$(W "$ROOT/build/mcp-ask.py")"
[ $? -eq 0 ] || fail=$((fail+1))
took "the zip, the install and the service"

# ---------------------------------------------------------------- 9 to 14: side by side
CODES="$WORK/logs/codes"; mkdir -p "$CODES"; MANY="${BA_MANY:-6}"
GAMES='Starfield Fallout4 Skyrim FalloutNV Fallout3 Oblivion'      # (the longest first)
COLUMNS='Starfield-main Starfield-partial Starfield-sample Fallout4-partial Skyrim-sample Fallout4-sample Fallout4-main Skyrim-main Skyrim-partial FalloutNV-sample FalloutNV-main Fallout3-sample Fallout3-main Oblivion-sample Oblivion-main'
# side <name> <command> [arguments]: runs it beside the others, its output in <name>.log, its exit code and seconds in codes
side() {
  while [ "$(jobs -rp | wc -l)" -ge "$MANY" ]; do wait -n; done
  local name="$1"; shift
  ( from=$SECONDS; "$@" > "$LOGS/$name.log" 2>&1 < /dev/null; echo "$? $((SECONDS-from))" > "$CODES/$name" ) &
}
code_of() { cut -d' ' -f1 "$CODES/$1" 2> /dev/null || echo none; }
# against <what it is> <what it shows> <its logs' names ...>: every game's run of it
against() {
  local what="$1" shows="$2" G log code wrong=0 left=0; shift 2
  [ $# -ge 6 ] || { bad "$what: $# runs, not one a game"; return; }
  for G in "$@"; do
    log="$LOGS/$G.log"; code="$(code_of "$G")"
    grep -E '^(PASS|FAIL|SKIP) ' "$log" 2> /dev/null | cut -c1-300
    if [ "$code" != 0 ]; then echo "      $G: exit $code ($log)"; wrong=$((wrong+1))
    elif grep -q '^SKIP ' "$log" || ! grep -q '^RESULT: PASS' "$log"; then echo "      $G: left out ($log)"; left=$((left+1)); fi
  done
  if [ $wrong -gt 0 ]; then bad "$what: a game fails it (or the check didn't run): that pack must not go out"
  elif [ $left -gt 0 ]; then bad "$what left a game out: its pack is not proven"
  else ok "$what: $shows"; fi
}
# asked <a group's name> <its logs' names ...>: every question answered right, and as many as there were
COUNTS_FILE="$ROOT/build/question-counts.tsv"
asked() {
  local group="$1" name n total=0 wrong=0 least; shift
  for name in "$@"; do
    grep '^FAIL \|^NOT RUN\|^SKIP' "$LOGS/$name.log" 2> /dev/null | cut -c1-300
    n=$(grep -c '^PASS ' "$LOGS/$name.log" 2> /dev/null); n=${n:-0}; total=$((total+n))
    if [ "$(code_of "$name")" != 0 ] || ! grep -q '^RESULT: PASS' "$LOGS/$name.log" || grep -q '^NOT RUN\|^SKIP' "$LOGS/$name.log"; then echo "      $name: exit $(code_of "$name") ($LOGS/$name.log)"; wrong=$((wrong+1)); fi
    if [ "${QUESTIONS:-}" = write ]; then printf '%s\t%s\n' "$name" "$n" >> "$COUNTS_FILE.new"; continue; fi
    least="$(tr -d '\r' < "$COUNTS_FILE" | awk -F'\t' -v n="$name" '$1 == n { print $2 }')"
    if [ -z "$least" ] || [ "$n" -lt "$least" ]; then echo "      $name: $n questions answered right, ${least:-an unknown number} the last time (build/question-counts.tsv)"; wrong=$((wrong+1)); fi
  done
  if [ $wrong -eq 0 ]; then ok "$group: $total questions are answered right"; else bad "$group: a wrong answer, or a question that didn't run"; fi
}
NOT_READING='build/release-check\.(sh|py)|README\.md|DEVELOPING\.md|AGENTS\.md|agent-docs/.*|Directory\.Build\.props|tests/BethAgent\.(ServiceTest|Harness)/.*|BethAgent/BethAgent\.csproj|BethAgent\.Host/(Service/.*|Packs\.cs)|BethAgent\.Mcp/.*|BethAgent\.Pack/Service/.*|BethAgent\.Pack/Engine/ServiceTools\.cs'
again=1
if [ -n "${BA_COMPARED:-}" ]; then
  differs="$(git -C "$ROOT" diff --name-only "$BA_COMPARED" HEAD -- 2> /dev/null)"; code=$?
  if [ $code -ne 0 ]; then echo "NOTE  BA_COMPARED: no commit $BA_COMPARED here: everything is compared"
  elif [ -n "$(echo "$differs" | grep -v -x -E "$NOT_READING|")" ]; then echo "NOTE  BA_COMPARED: more differs from $BA_COMPARED than what no reading goes through ($(echo "$differs" | grep -v -x -E "$NOT_READING|" | tr '\n' ' ')): everything is compared"
  elif git -C "$ROOT" diff -U0 "$BA_COMPARED" HEAD -- Directory.Build.props | grep '^[-+][^-+]' | grep -v -q 'BethAgentVersion>\|BethAgentLastRelease>'; then echo "NOTE  BA_COMPARED: more than BethAgent's version differs in Directory.Build.props: everything is compared"
  else again=0; ok "the comparisons with Mutagen, the made statements and the two-way questions passed on $BA_COMPARED, from which only this differs: $(echo $differs)"; fi
fi
rm -f "$COUNTS_FILE.new"; PROGRAM="$(W "$INSTALL/BethAgent")"
# The checks' own programs, all built from the same copy, one after the other; the questions run beside that, and a game's
# checks from the moment its programs are there (the file built-<Game>)
BUILT="$WORK/logs/built"; mkdir -p "$BUILT"
checks_build() {
  export BA_BUILD_ONLY=1 BA_LOGS="$LOGS" BA_NUGET_SOURCES="${BA_NUGET_SOURCES:-https://api.nuget.org/v3/index.json}"
  for G in $GAMES; do
    for check in walk-check refs-check columns-check; do bash "$SRC/build/$check.sh" "$G" || return 1; done      # (made-statements runs the column check's program)
    : > "$BUILT/$G"
  done
}
if [ $again -eq 1 ]; then
  "$INSTALL/BethAgent/bin/BethAgent.exe" service start > /dev/null 2>&1 < /dev/null      # (the two-way questions don't go through it: a home of their own)
  side checks-build checks_build
  for G in $GAMES; do side "answers-check-$G" python -I "$SRC/build/answers-check.py" "$PROGRAM" "$G"; done
fi
for G in $GAMES; do side "made-answers-said-$G" python -I "$SRC/build/made-answers-said.py" "$PROGRAM" "$G"; done
MADE='made-answers made-answers-check made-answers-query made-answers-serve made-answers-said made-answers-mo2'
for made in "$SRC"/build/made-answers*.py; do case " $MADE " in *" $(basename "$made" .py) "*) ;; *) bad "$(basename "$made"): a group of questions this check doesn't ask (add it to MADE and below)" ;; esac; done
for name in made-answers-check made-answers-query made-answers made-answers-mo2; do side "$name" python -I "$SRC/build/$name.py" "$PROGRAM"; done
if [ $again -eq 1 ]; then
  export BA_BUILT=1 BA_LOGS="$LOGS"
  for G in $GAMES; do
    until [ -f "$BUILT/$G" ] || [ -f "$CODES/checks-build" ]; do sleep 1; done
    [ -f "$BUILT/$G" ] || break      # (its build failed: what didn't run fails below, by its missing exit code)
    # (the column check of the three big games in its parts, the longest first; the partial forms' part has nothing for the others)
    for lane in $COLUMNS; do [ "${lane%-*}" != "$G" ] || side "columns-check-$lane" env COLUMNS_PART="${lane#*-}" bash "$SRC/build/columns-check.sh" "$G"; done
    for check in walk-check made-statements refs-check; do side "$check-$G" bash "$SRC/build/$check.sh" "$G"; done
  done
  until [ -f "$CODES/checks-build" ]; do sleep 1; done
  [ "$(code_of checks-build)" = 0 ] || { grep '^FAIL ' "$LOGS/checks-build.log" | cut -c1-300; bad "the checks' own programs didn't build ($LOGS/checks-build.log)"; }
fi
wait
[ $again -eq 1 ] && "$INSTALL/BethAgent/bin/BethAgent.exe" service stop > /dev/null 2>&1 < /dev/null
side made-answers-serve python -I "$SRC/build/made-answers-serve.py" "$PROGRAM"; wait
if [ $again -eq 1 ]; then
  each() { local G; for G in $2; do echo "$1-$G"; done; }
  against "the walk check" "every game's byte link walk gives the links Mutagen gives" $(each walk-check "$GAMES")
  against "the column check" "every column read from the bytes gives the value Mutagen gives, in every game" $(each columns-check "$COLUMNS")
  against "the refs check" "refs and the world link index find the links Mutagen lists, in every game" $(each refs-check "$GAMES")
  against "the made statements" "a query over what it reads first gives the rows SQLite gives over plain tables of everything, in every game" $(each made-statements "$GAMES")
  asked "the two-way questions" $(for G in $GAMES; do echo "answers-check-$G"; done)
fi
asked "the questions about made plugins" made-answers made-answers-check made-answers-query made-answers-mo2 made-answers-serve $(for G in $GAMES; do echo "made-answers-said-$G"; done)
[ "${QUESTIONS:-}" != write ] || { sort "$COUNTS_FILE.new" > "$COUNTS_FILE"; rm -f "$COUNTS_FILE.new"; echo "NOTE  build/question-counts.tsv is written again"; }
for name in $(ls "$CODES"); do echo "$(cut -d' ' -f2 "$CODES/$name") $name"; done | sort -rn | head -12 | while read -r s name; do echo "TIME    $name: $((s/60)) min $((s%60)) s, beside others"; done
took "the comparisons and the questions, side by side"
echo "zip: $(W "$ZIP")  $(stat -c %s "$ZIP") bytes  sha256 $(sha256sum "$ZIP" | cut -c1-64)"
if [ $fail -eq 0 ]; then echo "RESULT: PASS ($COMMIT)"; else echo "RESULT: FAIL ($fail)"; exit 1; fi
