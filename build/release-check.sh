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
#   9 to 11 also fail when they compare less than build/gate-baseline.tsv says they did.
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

# ---------------------------------------------------------------- 9 to 11 and 14. what the bytes give against Mutagen, and made statements, every game
# against <script> <its log's name> <what it shows>
against() {
  echo "== $1 (logs: $LOGS/$2-*.log)"
  BA_LOGS="$LOGS" BA_NUGET_SOURCES="${BA_NUGET_SOURCES:-https://api.nuget.org/v3/index.json}" bash "$SRC/build/$2.sh" > "$LOGS/$2.log" 2>&1
  local code=$?
  grep -E '^(PASS|FAIL|SKIP) ' "$LOGS/$2.log" | cut -c1-300
  if [ $code -ne 0 ]; then bad "$1: a game fails it (or the check didn't run): that pack must not go out"
  elif grep -q '^SKIP ' "$LOGS/$2.log" || ! grep -q '^RESULT: PASS' "$LOGS/$2.log"; then bad "$1 left a game out: its pack is not proven"
  else ok "$1: $3"; fi
  took "$1"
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
if [ $again -eq 1 ]; then
against "the walk check" walk-check "every game's byte link walk gives the links Mutagen gives"
against "the column check" columns-check "every column read from the bytes gives the value Mutagen gives, in every game"
against "the refs check" refs-check "refs and the world link index find the links Mutagen lists, in every game"
against "the made statements" made-statements "a query over what it reads first gives the rows SQLite gives over plain tables of everything, in every game"
# ---------------------------------------------------------------- 12. the installed program, asked two ways
echo "== the two-way questions (log: $LOGS/answers-check.log)"
"$INSTALL/BethAgent/bin/BethAgent.exe" service start > /dev/null 2>&1 < /dev/null
python -I "$SRC/build/answers-check.py" "$(W "$INSTALL/BethAgent")" Skyrim Fallout4 Fallout3 FalloutNV Oblivion Starfield > "$LOGS/answers-check.log" 2>&1
code=$?
"$INSTALL/BethAgent/bin/BethAgent.exe" service stop > /dev/null 2>&1 < /dev/null
grep '^FAIL ' "$LOGS/answers-check.log" | cut -c1-300
if [ $code -eq 0 ] && grep -q '^RESULT: PASS' "$LOGS/answers-check.log"; then ok "$(grep -c '^PASS ' "$LOGS/answers-check.log") questions asked two ways have one answer each, in every game"
else bad "the two-way questions: answers that disagree (or the check didn't run)"; fi
took "the two-way questions"
fi
# ---------------------------------------------------------------- 13. made plugins
for made in "$SRC"/build/made-answers*.py; do
  name=$(basename "$made" .py)
  echo "== the made questions, $name (log: $LOGS/$name.log)"
  python -I "$made" "$(W "$INSTALL/BethAgent")" > "$LOGS/$name.log" 2>&1
  code=$?
  grep '^FAIL \|^NOT RUN\|^SKIP' "$LOGS/$name.log" | cut -c1-300
  if [ $code -eq 0 ] && grep -q '^RESULT: PASS' "$LOGS/$name.log" && ! grep -q '^NOT RUN\|^SKIP' "$LOGS/$name.log"; then ok "$name: $(grep -c '^PASS ' "$LOGS/$name.log") questions about made plugins are answered right"
  else bad "$name: a wrong answer, or a question that didn't run"; fi
done
took "the made questions"
echo "zip: $(W "$ZIP")  $(stat -c %s "$ZIP") bytes  sha256 $(sha256sum "$ZIP" | cut -c1-64)"
if [ $fail -eq 0 ]; then echo "RESULT: PASS ($COMMIT)"; else echo "RESULT: FAIL ($fail)"; exit 1; fi
