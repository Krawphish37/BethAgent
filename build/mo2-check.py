"""Holds BethAgent's merged Data folder (the setting mo2) against what a program sees that Mod Organizer 2 starts.

    python -I build/mo2-check.py <BethAgent folder> <Game> <MO2 instance folder> <profile, or -> <list made under MO2>

The list is what a script started from MO2 writes: a line for each file below Data, "path <tab> size <tab> hash" (SHA-256, 24 digits; of
a file over 128 KB, of its first and last 64 KB), or "path <tab> can't be opened"; beside it <list>.plugins and <list>.ini, the
load order and the game's ini as that program reads them. BethAgent runs outside MO2, with a home of its own. Paths are compared without
letter case: MO2 shows the spelling of the lowest mod that has the file, BethAgent the one of the file itself."""
import os, shutil, subprocess, sys, tempfile
if len(sys.argv) != 6: print(__doc__); sys.exit(2)
home, game, instance, profile, seen = sys.argv[1:]
work = tempfile.mkdtemp(prefix='beth-mo2-'); out = os.path.join(work, 'ours.txt')
env = {k: v for k, v in os.environ.items() if not k.upper().startswith('BETHAGENT_')}
env.update({'BETHAGENT_HOME': work, 'BETHAGENT_PACKS': os.path.join(home, 'packs'), 'BETHAGENT_MO2_' + game.upper(): instance + ('' if profile == '-' else '|' + profile)})
r = subprocess.run([os.path.join(home, 'bin', 'BethAgent.exe'), '--game', game, '__datafiles', out], capture_output=True, text=True, encoding='utf-8', env=env, stdin=subprocess.DEVNULL)
if not os.path.exists(out): print('FAIL  BethAgent wrote no list: ' + (r.stdout + r.stderr)[:600]); sys.exit(1)
def rows(path): return {l.split('\t')[0].lower(): l.split('\t')[1:3] for l in open(path, encoding='utf-8').read().splitlines()}
text = lambda p: open(p, 'rb').read().decode('utf-8', 'replace').replace('\r', '').strip() if os.path.exists(p) else None
mo2, ours, fails = rows(seen), rows(out), 0
def check(good, what):
    global fails
    fails += not good; print(('PASS  ' if good else 'FAIL  ') + what)
ghosts = [p for p, v in mo2.items() if v[0] == "can't be opened"]
lost, more = sorted(set(mo2) - set(ours) - set(ghosts)), sorted(set(ours) - set(mo2)); other = sorted(p for p in set(mo2) & set(ours) if mo2[p] != ours[p])
check(len(mo2) > 10 and not lost, f'every file MO2 shows is there: {len(mo2) - len(ghosts)}' + (f'; missing: {lost[:8]}' if lost else ''))
check(not more, 'no file more than MO2 shows' + (f': {more[:8]}' if more else ''))
check(not other, 'each file has the bytes MO2 shows' + (f'; others: {[(p, mo2[p][0], ours[p][0]) for p in other[:8]]}' if other else ''))
check(not [p for p in ghosts if p in ours], f'the {len(ghosts)} that MO2 lists and can\'t open aren\'t there')
def order(t): return [l.strip().lower() for l in (t or '').splitlines() if l.strip() and not l.startswith('#')]
check(order(text(seen + '.plugins')) == order(text(out + '.plugins')), f'the load order: {len(order(text(out + ".plugins")))} lines')
check(text(seen + '.ini') == text(out + '.ini'), "the game's ini")
from collections import Counter
print('      from: ' + ', '.join(f'{k or "the game"} {n}' for k, n in Counter(l.split('\t')[3] for l in open(out, encoding='utf-8').read().splitlines()).most_common()))
shutil.rmtree(work, ignore_errors=True); print('RESULT: PASS' if not fails else f'RESULT: FAIL ({fails})'); sys.exit(1 if fails else 0)
