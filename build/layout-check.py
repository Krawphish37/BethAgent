# python -I build/layout-check.py <Game> <Type> <plugin>[,<plugin>...] [--columns A,B] [--home <folder>] [--data <Data folder>] [--show N]
#
# Holds a game's hand-read layouts (BethAgent.SchemaGen/inputs/<game>/HandReadLayouts.xml, built into schema.db) against
# Mutagen's own values. For one record type (a typed view: Armor, AIPackage, PlacedObject, ...) and each plugin named
# (a name in Data, or a plugin file's full path), and each column the type's Record layout names (or --columns):
#   - the fast read: "SELECT FormKey, <column> FROM <Type>;" alone, with the query scratch emptied first so nothing is
#     reused. Its [cost] line must say "from the records' own bytes", and "N records through Mutagen" counts the records
#     the bytes didn't settle (those aren't proven by the layout);
#   - Mutagen's read: "SELECT FormKey, <columns>, length(Json) FROM <Type>;" (the Json column can only come from
#     Mutagen's record, so the whole read goes through Mutagen; its [cost] line must not say "own bytes");
#   - every record's value of the fast read against Mutagen's, by FormKey.
# A column whose field is hand-read (schema.db Fields.Custom = 1) or shares its subrecord with one can't be read from the
# bytes by BethAgent's generic reader, so a byte read of it came through the layout. Run the same check on a build
# without the layout to see the control: the column then reads through Mutagen ("route Mutagen").
# Pack: <tree>/BethAgent.Pack/bin/<Game>/Release/net10.0/BethAgent.Pack.exe (this file's tree). Prints one line per
# plugin and column, and a total per column; exit 1 when any value differs or a route is wrong.
import json, os, sqlite3, subprocess, sys, glob, xml.etree.ElementTree as ET

def arg(name, default=None):
    if name in sys.argv:
        i = sys.argv.index(name); v = sys.argv[i + 1]; del sys.argv[i:i + 2]; return v
    return default

cols_arg = arg('--columns'); home = arg('--home'); data = arg('--data'); show = int(arg('--show', '5')); pack_arg = arg('--pack')
if len(sys.argv) < 4: print(__doc__ or open(__file__).read().split('\nimport')[0]); sys.exit(2)
game, vtype, plugins = sys.argv[1], sys.argv[2], [p for p in sys.argv[3].split(',') if p]
tree = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
pack = pack_arg or os.path.join(tree, 'BethAgent.Pack', 'bin', game, 'Release', 'net10.0')  # --pack <folder>: another build's pack
exe = os.path.join(pack, 'BethAgent.Pack.exe')
home = home or os.environ.get('BETHAGENT_HOME') or os.path.join(os.path.dirname(tree), 'home-' + game.lower())
env = dict(os.environ, BETHAGENT_HOME=home)
if data: env['BETHAGENT_DATA_' + game.upper()] = data
if not any(k.startswith('BETHAGENT_DATA_' + game.upper()) for k in env): print('set BETHAGENT_DATA_' + game.upper() + ' or --data'); sys.exit(2)

def header_check():
    """The plugin header (Type TES4): its record header's fields and each master's name and size, by the evidence view,
    which places them by the layouts (Header sig="TES4": "as Mutagen's layout of the TES4 record header ... places
    them"; Record TES4's Segments: "MasterReferences[i] is subrecords MAST DATA") and holds each against Mutagen's value
    ("the bytes read X, Mutagen's value")."""
    def rec(*a):
        r = subprocess.run([exe, 'record', *a, '--json', '--max-chars', '10000000'], capture_output=True, text=True, encoding='utf-8', env=env, stdin=subprocess.DEVNULL)
        return json.loads(r.stdout)
    tot = {}
    bad = False
    for plugin in plugins:
        name = os.path.basename(plugin)
        j = rec(plugin, '--view', 'json'); txt = j.get('answer', ''); o, _ = json.JSONDecoder().raw_decode(txt[txt.index('{'):])
        n = len(o.get('MasterReferences', []))
        want = ['Flags', 'FormID', 'Version'] + [f'MasterReferences[{i}].{f}' for i in range(n) for f in ('Master', 'FileSize')]
        ev = rec(plugin, '--view', 'evidence', '--fields', ','.join(want)).get('answer', '')
        blocks, cur = {}, None
        for line in ev.splitlines():
            head = line.split(' = ')[0]
            if not line.startswith(' ') and head in want: cur = head; blocks[cur] = []
            elif cur: blocks[cur].append(line)
        for w in want:
            b = '\n'.join(blocks.get(w, []))
            kind = w.split('.')[-1] if '[' in w else w
            t = tot.setdefault(kind, [0, 0, 0, 0])
            t[0] += 1
            same_ = "Mutagen's value" in b
            layout = ('HandReadLayouts.xml, Header sig="TES4"' in b) or (' is subrecords MAST' in b)
            t[1 if same_ else 2] += 1; t[3] += 1 if layout else 0
            if not (same_ and layout): bad = True; print(f'  {name} {w}: ' + ('equal' if same_ else 'DIFFERENT') + ('' if layout else ', not placed by a layout') + '\n    ' + b.replace('\n', '\n    ')[:800])
        print(f'  {name}: header fields and {n} master(s) checked')
    for k, (n, eq, diff, lay) in tot.items():
        print(f'TOTAL TES4.{k}: {n} values, {eq} equal, {diff} different; placed by the layout: {lay} of {n}')
    sys.exit(1 if bad else 0)

if vtype in ('TES4', game + 'ModHeader'): header_check()

db = sqlite3.connect(f'file:{os.path.join(pack, "schema.db")}?mode=ro', uri=True)
# A list view (DialogTopic_Quests): its type, and the list's path in it; each row is keyed by FormKey and every Idx column
base = vtype.split('_')[0]
listpath = vtype[len(base) + 1:].replace('_', '.') or None
sig = (db.execute('SELECT Sig FROM Fields WHERE Type=? AND Sig IS NOT NULL LIMIT 1', (base,)).fetchone() or [None])[0]
fields = {r[0]: r[1:] for r in db.execute('SELECT Path, Custom, Subrecord, Kind FROM Fields WHERE Type=?', (base,))}

def layout_paths(sig):
    """The paths a type's Record layout names: (the list it is in or None, its path in the list's item or the record).
    Sub/Object fields are joined with the values' fields; a list is a Segments, SubRepeat or Repeat with a field."""
    out = []
    defines = {r[0]: ET.fromstring(r[1]) for r in db.execute("SELECT Name, Xml FROM HandLayouts WHERE Kind='Define'")}
    def walk(e, path, lst):
        for c in e:
            n = c.tag; f = c.get('field')
            if n == 'Use': walk(defines[c.get('name')], path, lst); continue
            if n in ('Segments', 'SubRepeat', 'Repeat') and f:
                walk(c, [], '.'.join(([lst] if lst else []) + path + [f])); continue
            if n in ('Sub', 'Object', 'Segments', 'SubRepeat', 'Repeat'): walk(c, path + [f] if f else path, lst); continue
            if n in ('Switch', 'Case', 'Default', 'AnyOrder', 'IfMore', 'NotLast', 'TypeSwitch', 'Versioning'): walk(c, path, lst); continue
            if f: out.append((lst, '.'.join(path + ([] if f == '.' else [f]))))
    for (x,) in db.execute("SELECT Xml FROM HandLayouts WHERE Kind='Record' AND Sig=?", (sig,)):
        walk(ET.fromstring(x), [], None)
    return list(dict.fromkeys(out))

def run(sql):
    """The whole answer, every page (the first page's [cost] says how the read was done)."""
    cmd = [exe, 'query', sql, '--rows', '100000', '--max-chars', '2000000000', '--json', '--allow-heavy', '--plugins', plugin]
    first, cursor = None, None
    while True:
        r = subprocess.run(cmd + (['--cursor', cursor] if cursor else []), capture_output=True, text=True, encoding='utf-8', env=env, stdin=subprocess.DEVNULL)
        try: d = json.loads(r.stdout)
        except Exception: print('  query failed:', sql, (r.stdout or r.stderr)[:600]); return None
        if 'data' not in d: print('  query failed:', sql, json.dumps(d)[:600]); return None
        if first is None: first = d
        else: first['data']['rows'].extend(d['data']['rows'])
        cursor = (d.get('more') or {}).get('cursor')
        if not cursor: return first

def fresh():
    for f in glob.glob(os.path.join(home, 'scratch', 'query', '*.db*')):
        try: os.remove(f)
        except OSError: pass

def same(a, b):
    if a == b: return True
    if isinstance(a, (int, float)) and isinstance(b, (int, float)) and not isinstance(a, bool):
        return abs(a - b) <= 1e-6 * max(1.0, abs(b))
    return False

def column_of(rel):
    """A layout path's column: in a list view, the item's own value (a FormID field="FormKey") is Value."""
    return 'Value' if listpath and rel in ('', 'FormKey') else rel.replace('.', '_')
def field_of(c):
    return (listpath + '[*]' + ('' if c == 'Value' else '.' + c.replace('_', '.'))) if listpath else c.replace('_', '.')
if cols_arg: columns = cols_arg.split(',')
else:
    columns = []
    for lst, rel in layout_paths(sig):
        if lst != listpath: continue
        if field_of(column_of(rel)) in fields: columns.append(column_of(rel))
        else: print(f'  (layout names {rel}, which the view {vtype} has no column for)')
    columns = list(dict.fromkeys(columns))
key = 'FormKey, Idx' if listpath else 'FormKey'
nk = 2 if listpath else 1
viewcols = []
keyed = False   # a list inside a list has Idx2, Idx3 too: the key is every one of them (found from the first plugin)
print(f'{game} {vtype} ({sig}{", list " + listpath if listpath else ""}): columns {", ".join(columns)}')
if not columns: print(f'{game} {vtype}: the layout names no column of this view (fields of a class carry {{Class}} in the schema): name them with --columns'); sys.exit(2)
uncompared = 0
total = {c: [0, 0, 0, 0, True, 0] for c in columns}   # records, equal, different, through Mutagen, routes right, not empty
bad = False
for plugin in plugins:
    name = os.path.basename(plugin)
    fresh()
    if listpath and not keyed:
        probe = run(f'SELECT * FROM {vtype} LIMIT 1;')
        idx = [c for c in ((probe or {}).get('data') or {}).get('columns', []) if c == 'Idx' or (c.startswith('Idx') and c[3:].isdigit())]
        if idx: key = 'FormKey, ' + ', '.join(idx); nk = 1 + len(idx); keyed = True
        viewcols = ((probe or {}).get('data') or {}).get('columns', [])
        fresh()
    # (a list of objects that have a field named Value, a perk's effects, has a Json column: compared as any column)
    plain = bool(listpath) and columns == ['Value'] and 'Json' not in viewcols
    if plain:
        # A list of plain values has no Json column: its entries straight from the record's JSON, Mutagen's
        m = run(f"SELECT d.FormKey, j.key, j.value, 0 FROM {base} d, json_each(d.Json, '$.{listpath}') j;") if nk == 2 else None
        if nk != 2: print(f'  {name}: a list of plain values inside another list: not compared by this checker')
    else: m = run(f'SELECT {key}, {", ".join(chr(34) + c + chr(34) for c in columns)}, length(Json) FROM {vtype};')
    if m is None or 'data' not in m: bad = True; print(f'  {name}: Mutagen read failed: {json.dumps(m)[:400] if m else ""}'); continue
    mread = ' | '.join(m.get('cost', {}).get('read', []))
    if 'own bytes' in mread: bad = True; print(f'  {name}: the Mutagen read came from the bytes?! {mread}')
    if not m['data']['rows']: print(f'  {name}: no {vtype} records'); continue
    mut = {}
    for r in m['data']['rows']:
        k = tuple(r[:nk])
        if k in mut: mut[k] = None; uncompared += 1   # a key twice in one plugin: not compared, and said in the total
        else: mut[k] = r[nk:-1]
        # A dictionary's entry comes from the record's JSON as {"Key":..,"Value":..}: the view's Value is its Value
        if plain and mut[k] and isinstance(mut[k][0], str) and mut[k][0].startswith('{"Key"'):
            try: mut[k] = [json.loads(mut[k][0]).get('Value')]
            except ValueError: pass
    for i, c in enumerate(columns):
        fresh()
        f = run(f'SELECT {key}, "{c}" FROM {vtype};')
        if f is None or 'data' not in f: bad = True; print(f'  {name} {c}: fast read failed'); continue
        read = ' | '.join(f.get('cost', {}).get('read', []))
        own = 'own bytes' in read
        via = 0
        if 'through Mutagen' in read:
            t = read.split(' through Mutagen')[0].split(';')[-1].strip().split(' ')[0]
            via = int(t.replace(',', '')) if t.replace(',', '').isdigit() else -1
        rows = f['data']['rows']; eq = diff = 0; shown = 0
        held = sum(1 for r in rows if r[-1] not in (None, 0, False, '', 'None'))
        for r in rows:
            fk, v = tuple(r[:nk]), r[-1]
            mv = mut.get(fk)
            if mv is None: continue
            if same(v, mv[i]): eq += 1
            else:
                diff += 1
                if shown < show: shown += 1; print(f'    {name} {fk} {c}: layout {v!r}  Mutagen {mv[i]!r}')
        route = 'bytes' if own else 'Mutagen'
        # an entry Mutagen has that the fast read left out is a difference too (a list cut short without a word)
        got = {tuple(r[:nk]) for r in rows}
        missing = sum(1 for k, mv in mut.items() if mv is not None and k not in got)
        if missing: diff += missing; print(f'    {name} {c}: {missing} entries Mutagen reads are missing from the fast read')
        ok = own and via == 0 and diff == 0 and len(rows) == len(m['data']['rows'])
        if not ok: bad = True
        t = total[c]; t[5] += held; t[0] += len(rows); t[1] += eq; t[2] += diff; t[3] += max(via, 0); t[4] &= own and via == 0 and len(rows) > 0 and missing == 0
        cust = fields.get(field_of(c), (None,))[0]
        print(f'  {name} {c}: {len(rows)} records (Mutagen {len(m["data"]["rows"])}; {held} not empty or 0), {eq} equal, {diff} different; route {route}'
              + (f', {via} through Mutagen' if via else '') + (' (hand-read field)' if cust else ''))
for c, (n, eq, diff, via, ok, held) in total.items():
    print(f'TOTAL {vtype}.{c}: {n} records ({held} not empty or 0), {eq} equal, {diff} different, {via} through Mutagen; every read from the bytes: {"NOTHING READ" if n == 0 else "yes" if ok else "NO"}' + ('' if eq + diff >= n else f'; NOT COMPARED: {n - eq - diff} (a key that repeats)'))
sys.exit(1 if bad else 0)
