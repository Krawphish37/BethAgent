#!/usr/bin/env python
"""Holds what one run of a gate check compared against the kept counts (build/against-mutagen.sh).

    python -I build/gate-baseline.py <file> hold|write <check> <Game> <plugins> "COUNTS a=1 b=2"

hold: exit 1, with the counts that got worse, when a count is lower than the kept one ("left", what was left to
Mutagen, and "problems": higher), or when the run, or one of its counts, has none kept. write: keeps this run's counts."""
import os, sys
path, mode, check, game, plugins, line = sys.argv[1:7]
now = {k: int(v) for k, v in (x.split('=') for x in line.split()[1:])}
kept = {}
if os.path.exists(path):
    for l in open(path, encoding='utf-8'):
        if l.strip() and not l.startswith('#'):
            c, g, p, k, v = l.rstrip('\n').split('\t'); kept[c, g, p, k] = int(v)
mine = {k[3]: v for k, v in kept.items() if k[:3] == (check, game, plugins)}
if mode == 'write':
    kept = {k: v for k, v in kept.items() if k[:3] != (check, game, plugins)}
    kept.update({(check, game, plugins, k): v for k, v in now.items()})
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write('# What each run of the gate checks compared: check, game, plugins, what, count (build/against-mutagen.sh)\n')
        for k, v in sorted(kept.items()): f.write('\t'.join(k) + f'\t{v}\n')
    print('counts kept'); sys.exit(0)
if not mine:
    print('no kept counts for this run: look at them, then GATE_BASELINE=write'); sys.exit(1)
lower = ('left', 'problems', 'toobig')   # what is better when it is less
worse = [f'{k} {now.get(k, 0):,}, kept {v:,}' for k, v in mine.items() if (now.get(k, 0) > v if k in lower else now.get(k, 0) < v)]
new = [k for k in now if k not in mine]
if new:
    print('counts with nothing kept to hold them against: ' + ', '.join(new) + ': look at them, then GATE_BASELINE=write'); sys.exit(1)
if worse:
    print('compares less than it did: ' + '; '.join(worse)); sys.exit(1)
