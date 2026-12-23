#!/usr/bin/env python
"""Names one BethAgent version loses against an older one, from the two versions' schema databases.

    python -I build/lost-names.py <old packs folder> <new packs folder | tree> <out.md> --old 1.0.7 --new 1.1

A packs folder is an install's packs\\ (packs\\<game>\\schema.db); "tree" is this tree's own build
(BethAgent.SchemaGen\\bin\\<Game>\\Release\\net10.0). The list is for the release notes: a query that names a lost field
stops with an error that gives the nearest real names; a field of the same name with another kind of value, and a choice
moved to another number, give another answer without an error."""
import collections, os, re, sqlite3, sys
GAMES = ['Starfield', 'Skyrim', 'Fallout4', 'FalloutNV', 'Fallout3', 'Oblivion']
SHOWN = {'FalloutNV': 'New Vegas', 'Fallout3': 'Fallout 3', 'Fallout4': 'Fallout 4'}
KIND = {'ByteArray': 'raw bytes'}
old, new, dest = sys.argv[1:4]
opt = lambda n, d: sys.argv[sys.argv.index(n) + 1] if n in sys.argv else d
was, now = opt('--old', 'before'), opt('--new', 'now')
root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

def db(folder, g):
    p = os.path.join(root, 'BethAgent.SchemaGen', 'bin', g, 'Release', 'net10.0', 'schema.db') if folder == 'tree' else os.path.join(folder, g.lower(), 'schema.db')
    return sqlite3.connect(f'file:{p}?mode=ro', uri=True)
def version(c):
    try: return dict(c.execute('select Key, Value from Meta')).get('MutagenVersion', '?')
    except sqlite3.Error: return '?'

def view_column(record, path):
    """How a query names a field: its view and column (LeveledItem_Entries.Data_ChanceNone)."""
    path = re.sub(r'\{[^}]*\}', '', path); i = path.rfind('[*]')
    view, column = (record + '_' + path[:i].replace('[*]', '').replace('.', '_'), path[i + 3:].lstrip('.') or 'Value') if i >= 0 else (record, path)
    return view + '.' + column.replace('.', '_')

body, versions = [], set()
for g in GAMES:
    a, b = db(old, g), db(new, g)
    versions.add((version(a), version(b)))
    fields = lambda c: {(r[0], r[1]): r[2:] for r in c.execute('select Object, Path, Kind, Subrecord, coalesce(Offset, LayoutOffset), Multiplier, Divisor, IntegerType from ObjectFields where Source is null')}
    A, B = fields(a), fields(b)
    steps = {(o, p) for o, p in a.execute("select Object, Path from ObjectFields where Kind in ('CustomLogic', 'Break', 'Marker')")}
    use = collections.defaultdict(set)
    asked, by_enum = collections.defaultdict(set), collections.defaultdict(set)
    for t, o, name, path, enum in a.execute('select Type, Object, Name, Path, Enum from Fields'):
        use[o].add(t)
        if '#' in path: continue
        q = view_column(t, path); asked[o, name].add(q)
        if enum: by_enum[enum].add(q)
    def few(names, most=3):
        # (one of a kind first: the shortest names, a component's lists last)
        n = sorted(names, key=lambda x: ('_Components_' in x, len(x), x))
        return ', '.join(f'`{x}`' for x in n[:most]) + (f' and {len(n) - most} more' if len(n) > most else '') if n else '-'
    q = lambda o, p: few(asked.get((o, p.split('.')[-1]), ()))
    ta, tb = ({r[0] for r in c.execute('select Type from RecordTypes')} for c in (a, b))
    objects = {k[0] for k in B}
    place = collections.defaultdict(list)
    for (o, p), (k, s, at, *_) in B.items():
        if (o, p) not in A and s is not None and not p.endswith('[*]'): place[o, s, str(at)].append(p)
    def users(o):
        u = sorted(use.get(o, ())) or ([o] if o in ta else [])
        return (', '.join(u[:6]) + (f' and {len(u) - 6} more' if len(u) > 6 else '')) or '-'
    renamed, gone, other, scales = [], collections.OrderedDict(), [], []
    for t in sorted(ta - tb): gone[t, t] = ['(the whole record type)']
    for (o, p), (kind, s, at, *scale) in sorted(A.items(), key=lambda x: x[0]):
        if o in ta - tb or p.endswith('[*]') or (o, p) in steps: continue
        n = B.get((o, p))
        if n is None:
            m = place.get((o, s, str(at)), []) if s and o in objects else []
            if len(m) == 1: renamed.append((q(o, p), o, p, m[0], '' if B[o, m[0]][0] == kind else f'{KIND.get(kind, kind)} is now {KIND.get(B[o, m[0]][0], B[o, m[0]][0])}'))
            else: gone.setdefault((users(o), o), []).append(p)
        elif 'Percent' in (n[0], kind) and n[0] != kind:
            # (a percent is given as a part of 1, made from the stored number as its own IntegerType says)
            say = lambda k, part: {'Byte': 'a part of 1: the stored byte over 255', 'ByteHundred': 'a part of 1: the stored number over 100'}.get(part, 'a part of 1') if k == 'Percent' else 'the stored number'
            scales.append((q(o, p), o, p, say(kind, scale[2]), say(n[0], n[5])))
        elif n[0] != kind: other.append((q(o, p), o, p, KIND.get(kind, kind), KIND.get(n[0], n[0])))
        elif scale[:2] != list(n[3:5]):
            say = lambda m, d: 'as stored' if not m and not d else 'in degrees (stored in radians)' if m == '57.2958' else f'the stored number' + (f' times {m}' if m else '') + (f' over {d}' if d else '')
            scales.append((q(o, p), o, p, 'in radians, as stored' if n[3] == '57.2958' and not scale[0] else say(*scale[:2]), say(*n[3:5])))
        else:
            # (a list whose entries are of another kind)
            i, j = A.get((o, p + '[*]')), B.get((o, p + '[*]'))
            if i and j and i[0] != j[0]: other.append((q(o, p), o, p, 'list of ' + KIND.get(i[0], i[0]), 'list of ' + KIND.get(j[0], j[0])))
    lists = []
    enums = lambda c: (lambda d: [d[e].__setitem__(m, v) for e, m, v in c.execute('select Enum, Member, Value from Enums')] and d)(collections.defaultdict(dict))
    EA, EB = enums(a), enums(b)
    used = {r[0] for r in a.execute('select distinct Enum from ObjectFields where Enum is not null')}
    for e in sorted(EA):
        if e not in EB:
            lists.append((few(by_enum.get(e, ())), e, ('' if e in used else '(no field used it) ') + 'the whole list: ' + ', '.join(EA[e]), '')); continue
        by = {v: m for m, v in EB[e].items()}
        lost = [m + (f' (now {by[v]})' if v in by and by[v] not in EA[e] else '') for m, v in EA[e].items() if m not in EB[e]]
        moved = [f'{m}: {v} -> {EB[e][m]}' for m, v in EA[e].items() if m in EB[e] and EB[e][m] != v]
        if lost or moved: lists.append((few(by_enum.get(e, ())), e, ', '.join(lost), ', '.join(moved)))
    body += [f'## {SHOWN.get(g, g)}', '']
    if renamed: body += ['### Renamed', '', f'| As a query names it | In | {was} | {now} | Kind of value, where it changed |', '|---|---|---|---|---|'] + [f'| {" | ".join(r)} |' for r in renamed] + ['']
    if gone: body += ['### Gone', '', f'| Record types | In | {was} |', '|---|---|---|'] + [f'| {t} | {o} | {", ".join(p)} |' for (t, o), p in gone.items()] + ['']
    if other: body += ['### Same name, another kind of value', '', f'| As a query names it | In | Field | {was} | {now} |', '|---|---|---|---|---|'] + [f'| {" | ".join(r)} |' for r in other] + ['']
    if scales: body += ['### Same name, the number on another scale', '', f'| As a query names it | In | Field | {was} | {now} |', '|---|---|---|---|---|'] + [f'| {" | ".join(r)} |' for r in scales] + ['']
    if lists: body += ['### Choices and flags', '', '| As a query names it | List | Names gone (shown as a number, or under the new name) | Names moved to another number |', '|---|---|---|---|'] + [f'| {" | ".join(r)} |' for r in lists] + ['']
    if not (renamed or gone or other or scales or lists): body += ['None.', '']
    print(g, 'renamed', len(renamed), 'gone', sum(len(p) for p in gone.values()), 'other kind', len(other), 'scales', len(scales), 'lists', len(lists))
made = ', '.join(sorted(f'{x} and {y}' for x, y in versions))
head = [f'# Names {now} loses against {was}', '',
        f"Made by build/lost-names.py from the two versions' schema databases (Mutagen {made}). A query that names a lost field",
        'stops with an error; the names it offers are the nearest by spelling, often not the new one, so look here. A field of the same name',
        'with another kind of value or scale, and a choice with another name or number, change an answer without an error.', '',
        'Kinds of value: Enum is one name of a list, Flags a list of names, FormLink a link to a record, UInt8 to Int64 a whole number,',
        'Float a number with decimals, P2Float and P3Float two or three of them, Bool yes or no (1 or 0), Percent a part of 1.', '',
        'Some rows under "Gone" are parts whose object got another name, with the values still there under it (ArmorModel is now Model,',
        "AdaptiveTriggerEffect is AdaptiveTriggerWfirWaimEntry, the navmesh info map's island data has new names).", '']
open(dest, 'w', encoding='utf-8', newline='\n').write('\n'.join(head + body))
