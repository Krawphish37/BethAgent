#!/usr/bin/env python
"""Holds BethAgent.SchemaGen/renamed-names.tsv (what an old name is called now) against the packs' schema databases.

    python -I build/check-renamed.py <packs folder> [--built 1.1] [--old <older packs folder>]

A line of a version up to --built must be true: the new name is there and the old one is gone. A line of a later version
(prepared before the library that brings it) must start from a name that is there now. With --old, every field and choice
the older packs had and these haven't, on an object or enum that is still there, is listed when no line names it: it was
renamed without a line, or it is gone (then it belongs in the release's list of lost names, not here)."""
import os, sqlite3, sys
here = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
GAMES = ['Starfield', 'Skyrim', 'Fallout4', 'FalloutNV', 'Fallout3', 'Oblivion']
opt = lambda n, d: sys.argv[sys.argv.index(n) + 1] if n in sys.argv else d
built = tuple(int(x) for x in opt('--built', '1.1').split('.'))

class Pack:
    def __init__(s, folder, game):
        c = sqlite3.connect(f"file:{os.path.join(folder, game.lower(), 'schema.db')}?mode=ro", uri=True)
        s.base = dict(c.execute('select Name, Base from Objects'))
        s.fields, s.members = {}, {}
        for o, n in c.execute("select Object, Name from ObjectFields where Kind not in ('Break', 'Marker', 'CustomLogic')"): s.fields.setdefault(o, set()).add(n)
        for e, m in c.execute('select Enum, Member from Enums'): s.members.setdefault(e, set()).add(m)
    def has(s, kind, on, name):
        if kind == 'member': return name in s.members.get(on, ())
        while on:
            if name in s.fields.get(on, ()): return True
            on = s.base.get(on)
        return False
    def known(s, kind, on): return on in (s.members if kind == 'member' else s.base)

packs = {g: Pack(sys.argv[1], g) for g in GAMES}
rows, bad = [], 0
for n, line in enumerate(open(os.path.join(here, 'BethAgent.SchemaGen', 'renamed-names.tsv'), encoding='utf-8'), 1):
    if line.startswith('#') or not line.strip(): continue
    since, games, on, kind, old, new, also = line.rstrip('\n').split('\t')
    rows.append((games.split(','), on.split(','), kind, old, new))
    for g in games.split(','):
        p = packs[g]
        for o in on.split(','):
            has_old, has_new = p.has(kind, o, old), p.has(kind, o, new)
            true = has_new and not has_old if tuple(int(x) for x in since.split('.')) <= built else has_old
            if not p.known(kind, o): why = f'{g} has no such {"enum" if kind == "member" else "object"}'
            elif not true: why = f'{g}: {old} {"is there" if has_old else "is not there"}, {new} {"is there" if has_new else "is not there"}'
            else: continue
            bad += 1; print(f'line {n}: {since} {o}.{old} -> {new}: {why}')
print(f'{len(rows)} lines, {bad} wrong')
if '--old' in sys.argv:
    for g in GAMES:
        was, now = Pack(opt('--old', ''), g), packs[g]
        for kind, table in (('field', was.fields), ('member', was.members)):
            for o in sorted(table):
                if not now.known(kind, o): continue
                for name in sorted(table[o]):
                    if not now.has(kind, o, name) and not any(g in r[0] and o in r[1] and r[2] == kind and r[3] == name for r in rows): print(f'no line: {g} {o}.{name}')
sys.exit(1 if bad else 0)
