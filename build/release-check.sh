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
#   8. nothing of an installed .NET is loaded by the running programs (the PC needs none)
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WORK="${1:?give a work folder}"
mkdir -p "$WORK" && WORK="$(cd "$WORK" && pwd)"
[ -z "$(ls -A "$WORK" | grep -v -x -E 'src|cache|install.*|logs|appdata')" ] || { echo "FAIL: $WORK holds other things: give a new folder"; exit 2; }
fail=0
ok()  { echo "PASS  $*"; }
bad() { echo "FAIL  $*"; fail=$((fail+1)); }
W() { cygpath -w "$1"; }
unset BETHAGENT_HOME BETHAGENT_ENGINE_HOME BETHAGENT_PACKS BETHAGENT_GAME BETHAGENT_DATA
for g in STARFIELD SKYRIM FALLOUT4 FALLOUT3 FALLOUTNV OBLIVION; do unset BETHAGENT_DATA_$g BETHAGENT_PLUGINS_TXT_$g; done

# ---------------------------------------------------------------- 1. build from what is committed
SRC="$WORK/src"; CACHE="$WORK/cache"; LOGS="$WORK/logs"
# An install folder of an earlier run may have a service running from it
for old in "$WORK"/install*/BethAgent/bin/BethAgent.exe; do [ -f "$old" ] && "$old" service stop > /dev/null 2>&1 < /dev/null; done
rm -rf "$SRC" "$CACHE" "$LOGS" "$WORK"/install* "$WORK/appdata"
mkdir -p "$SRC" "$CACHE" "$LOGS"
[ -z "$(git -C "$ROOT" status --porcelain -- . ':!out' ':!dist')" ] || echo "NOTE  the tree has changes that are not committed: they are not in this check"
git -C "$ROOT" checkout-index -a --prefix="$SRC/" || { echo "FAIL: couldn't copy the tree"; exit 2; }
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
ok "built from a clean copy with an empty package cache, 0 warnings"

# ---------------------------------------------------------------- 2-8. the zip and the install
INSTALL="$WORK/install (1.0) ü test"
mkdir -p "$INSTALL" "$WORK/appdata"
python -I "$ROOT/build/release-check.py" "$(W "$ZIP")" "$(W "$INSTALL")" "$(W "$SRC")" "$(W "$WORK/appdata")" "$(W "$LOGS")" "$(W "$ROOT/build/mcp-ask.py")"
[ $? -eq 0 ] || fail=$((fail+1))
echo "zip: $(W "$ZIP")  $(stat -c %s "$ZIP") bytes  sha256 $(sha256sum "$ZIP" | cut -c1-64)"
if [ $fail -eq 0 ]; then echo "RESULT: PASS ($COMMIT)"; else echo "RESULT: FAIL ($fail)"; exit 1; fi
