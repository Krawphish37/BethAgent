#!/bin/bash
# Does release-check.sh judge its side-by-side part (9 to 14) right? That part is run over stand-ins for the checks and the
# questions, which fail, skip a game, die, give no result or ask fewer than before: each must fail the release. Half a minute;
# no game and no build needed. Run it after a change to that part.
#   bash build/release-check-selftest.sh
rc="$(cd "$(dirname "$0")" && pwd)/release-check.sh"; T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT; wrong=0
part() { tr -d '\r' < $rc | sed -n "/^# -* 9 to 14: side by side/,/^echo \"zip: /p" | sed '$d'; }
part > "$T/part.sh"; [ -s "$T/part.sh" ] || { echo "FAIL: the part to test was not found in $rc"; exit 2; }
run() { # <case> <what must come out: PASS or a text of the FAIL>
  local c="$1" want="$2"; local W="$T/$c"; mkdir -p "$W/src/build" "$W/install/BethAgent/bin" "$W/root/build" "$W/logs"
  printf '#!/bin/bash\nexit 0\n' > "$W/install/BethAgent/bin/BethAgent.exe"; chmod +x "$W/install/BethAgent/bin/BethAgent.exe"
  for s in walk-check columns-check refs-check made-statements; do cat > "$W/src/build/$s.sh" <<X
[ -n "\${BA_BUILD_ONLY:-}" ] && { [ "$c" = build-fails ] && [ $s = refs-check ] && { echo "FAIL  Skyrim: the check didn't build"; exit 1; }; echo 'RESULT: PASS'; exit 0; }
[ "\${BA_BUILT:-}" = 1 ] || exit 9
case "$c-$s-\$1" in game-fails-columns-check-Oblivion) echo "FAIL  Oblivion: 3 differ"; echo 'RESULT: FAIL (1)'; exit 1;; game-skips-walk-check-Skyrim) echo 'SKIP  Skyrim: not here'; echo 'RESULT: PASS (1 skipped: not proven)'; exit 0;;
 game-dies-refs-check-Fallout4) exit 139;; no-result-made-statements-Starfield) echo 'PASS  x'; exit 0;; esac
echo "PASS  \$1"; echo 'RESULT: PASS'
X
  done
  for q in answers-check made-answers made-answers-check made-answers-query made-answers-serve made-answers-said made-answers-mo2; do cat > "$W/src/build/$q.py" <<X
import sys
c, q, g = "$c", "$q", (sys.argv[2:] + [''])[0]
if (c, q, g) == ('question-fails', 'made-answers-said', 'Starfield'): print('PASS  a\nFAIL  b\nRESULT: FAIL (1)'); sys.exit(1)
if (c, q) == ('question-not-run', 'made-answers-check'): print('PASS  a\nPASS  b\nNOT RUN  c\nRESULT: PASS'); sys.exit(0)
if (c, q, g) == ('fewer-asked', 'answers-check', 'Oblivion'): print('PASS  a\nRESULT: PASS'); sys.exit(0)
if (c, q) == ('serve-dies', 'made-answers-serve'): print('PASS  a\nPASS  b'); sys.exit(3)
print('PASS  a\nPASS  b\nRESULT: PASS')
X
  done
  [ "$c" = new-group ] && cp "$W/src/build/made-answers.py" "$W/src/build/made-answers-more.py"
  { for n in made-answers made-answers-check made-answers-query made-answers-serve made-answers-mo2; do printf '%s\t2\n' $n; done; for g in Starfield Fallout4 Skyrim FalloutNV Fallout3 Oblivion; do printf 'answers-check-%s\t2\nmade-answers-said-%s\t2\n' $g $g; done; } > "$W/root/build/question-counts.tsv"
  [ "$c" = no-count ] && sed -i '/^made-answers-query/d' "$W/root/build/question-counts.tsv"
  out="$( set -u; SRC="$W/src"; LOGS="$W/logs"; WORK="$W"; ROOT="$W/root"; INSTALL="$W/install"; fail=0; again=1; SECONDS=0; last=0
    unset BA_COMPARED BA_BUILT BA_BUILD_ONLY; [ "$c" = compared-before ] && again=0
    ok() { echo "PASS  $*"; }; bad() { echo "FAIL  $*"; fail=$((fail+1)); }; took() { :; }; W() { cygpath -w "$1"; }
    sed -e "s/^again=1\$/again=$again/" "$T/part.sh" > "$W/part.sh"; . "$W/part.sh"; echo "fail=$fail" )"
  echo "$out" > "$W/out.txt"; n=$(echo "$out" | sed -n 's/^fail=//p')
  if [ "$want" = PASS ]; then [ "$n" = 0 ] && echo "right  $c: passes" || { wrong=1; echo "WRONG  $c: fail=$n"; echo "$out" | grep -v TIME | head -20; }
  elif [ "${n:-0}" -ge 1 ] && echo "$out" | grep -q "^FAIL  .*$want"; then echo "right  $c: $(echo "$out" | grep "^FAIL  .*$want" | head -1 | cut -c1-120)"
  else wrong=1; echo "WRONG  $c: fail=${n:-none}"; echo "$out" | grep -v TIME | head -30; fi
}
run all-good PASS; run compared-before PASS; run game-fails 'the column check: a game fails'; run game-skips 'the walk check left a game out'; run game-dies 'the refs check: a game fails'
run no-result 'the made statements left a game out'; run build-fails "didn't build"; run question-fails 'the questions about made plugins'; run question-not-run 'the questions about made plugins'
run fewer-asked 'the two-way questions'; run serve-dies 'the questions about made plugins'; run new-group "doesn't ask"; run no-count 'the questions about made plugins'
[ $wrong -eq 0 ] && echo "RESULT: PASS" || { echo "RESULT: FAIL"; exit 1; }
