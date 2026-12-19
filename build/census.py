# A census of a game's own files against the record definitions: what the files hold that the definitions don't say.
#   python -I build/census.py <Game> <plugin,plugin,...> [links] [enums] [unknown]      (default: all three)
# links    every link field: the record types its links really point at, against the type the definition declares.
# enums    every choice field: stored values that have no name; every flags field: set bits that have no name.
# unknown  every field the definition marks unknown: how many rows hold it, how many are not zero, its commonest values.
# One line per finding. The last line says how many fields were asked: a field not asked was not checked (exit code 1).
# The game's pack must be built (out\packs\<game>). A finding is a lead: look at the record's bytes before changing anything.
import json, os, re, sqlite3, subprocess, sys

S = 'C:/Program Files (x86)/Steam/steamapps/common/'
for n, d in (('SKYRIM', 'Skyrim Special Edition'), ('STARFIELD', 'Starfield'), ('FALLOUT4', 'Fallout 4'), ('FALLOUT3', 'Fallout 3 goty'),
             ('FALLOUTNV', 'Fallout New Vegas'), ('OBLIVION', 'Oblivion')):
    os.environ.setdefault('BETHAGENT_DATA_' + n, (S + d + '/Data').replace('/', '\\'))
os.environ.setdefault('BETHAGENT_HOME', 'C:\\mtg\\beth-home')
g, plugins = sys.argv[1], sys.argv[2]
parts = set(sys.argv[3:]) or {'links', 'enums', 'unknown'}
pk = 'C:/mtg/bethagent/out/packs/' + g.lower()
c = sqlite3.connect(f'file:{pk}/schema.db?mode=ro', uri=True)
types = {r[0] for r in c.execute("SELECT Type FROM RecordTypes")}
strip = lambda p: re.sub(r'\{[^}]*\}', '', p)

def run(sql, rows=400):
    r = subprocess.run([pk + '/BethAgent.Pack.exe', 'query', sql, '--plugins', plugins, '--rows', str(rows), '--json', '--allow-heavy', '--max-chars', '4000000'],
                       capture_output=True, text=True, encoding='utf-8')
    try: return json.loads(r.stdout)
    except Exception: return {'err': (r.stdout + r.stderr)[:300]}
def rows_of(d): return (d.get('data') or {}).get('rows')
def why(d): return str((d.get('error') or {}).get('message') or d)[:170]

first = run('SELECT count(*) FROM Forms;')
if not rows_of(first): sys.exit(f'{g}: the pack cannot read {plugins}, so nothing was checked: {str(first)[:400]}')
print(f'{g}: {rows_of(first)[0][0]:,} records in {plugins}', flush=True)
found = asked = skipped = 0

# ---------------------------------------------------------------- links
if 'links' in parts:
    iface = {}
    for i, t in c.execute("SELECT Interface, Type FROM LinkInterfaces"): iface.setdefault(i, set()).add(t)
    declared = {}
    field_of = lambda p: re.sub(r'\[\*\]$', '', strip(p))     # Links.Field leaves the last list position out
    for t, p, to in c.execute("SELECT Type, Path, LinkTo FROM Fields WHERE LinkTo IS NOT NULL"):
        declared.setdefault((t, field_of(p)), set()).add(to)
    below = {}                                   # a class -> the record types made from it (Global -> GlobalShort, ...)
    for o, a in c.execute("SELECT Object, Ancestor FROM ObjectAncestors"):
        if o in types: below.setdefault(a, set()).add(o)
    def allowed(names):
        out = set()
        for nm in names:
            for one in re.split(r'[,|; ]+', nm):
                if not one: continue
                if one.endswith('MajorRecord') or one in ('IMajorRecord', 'MajorRecord'): return None      # any record
                out |= iface.get(one, set()) | iface.get('I' + one, set()) | ({one} if one in types else set())
                out |= iface.get(one + 'Getter', set()) | iface.get(one.removesuffix('Getter'), set()) | below.get(one, set())
        return out
    d = run("SELECT type(FromKey) AS t, Field, coalesce(type(ToKey), '(no record)') AS target, count(*) AS n, min(FromKey) AS one, min(ToKey) AS oneTo "
            "FROM Links GROUP BY 1, 2, 3;", 100000)
    got = rows_of(d)
    if got is None:
        skipped += 1; print('  links not asked:', why(d), flush=True)
    else:
        seen = set()
        for t, field, target, n, one, one_to in got:
            key = (t, field_of(field or '')); seen.add(key)
            names = declared.get(key)
            if names is None:
                print(f'LINK {t}.{field}: {n:,} links to {target} from a field the definitions give no link type (e.g. {one} -> {one_to})'); found += 1; continue
            ok = allowed(names)
            if ok is None or target == '(no record)' or target in ok: continue
            if not ok: print(f'LINK {t}.{field}: declared {"/".join(sorted(names))}, which names no record type of this game; points at {target} ({n:,}, e.g. {one} -> {one_to})')
            else: print(f'LINK {t}.{field}: declared {"/".join(sorted(names))}; {n:,} links point at {target} (e.g. {one} -> {one_to})')
            found += 1
        asked += len(seen)
        for note in (d.get('notes') or (d.get('data') or {}).get('notes') or [])[:2]: print('  note:', str(note)[:260])
    sys.stdout.flush()

# ---------------------------------------------------------------- the fields asked column by column
held = {(t, re.sub(r'\[\*\]', '', strip(p))) for t, p, o in c.execute("SELECT Type, Path, RefObject FROM Fields WHERE RefObject IS NOT NULL") if o in types}
def inheld(t, p):
    s = re.sub(r'\[\*\]', '', p).split('.')
    return any((t, h) in held for h in ('.'.join(s[:i]) for i in range(1, len(s))))
flags, members = {}, {}
for e, m, v, f in c.execute("SELECT Enum, Member, Value, IsFlags FROM Enums"):
    flags[e] = bool(f); members.setdefault(e, {})[m] = v
want = {}                                   # view -> [(column, what, path, extra)]
def add(t, p, what, extra):
    p = strip(p)
    if '#' in p or p.count('[*]') > 1 or inheld(t, p): return
    if p.endswith('[*]'): view, col = t + '_' + p[:-3].replace('.', '_'), 'Value'
    elif '[*].' in p:
        a, b = p.split('[*].', 1); view, col = t + '_' + a.replace('.', '_'), b.replace('.', '_')
    else: view, col = t, p.replace('.', '_')
    if any(x[0] == col and x[1] == what for x in want.get(view, [])): return
    want.setdefault(view, []).append((col, what, t + '.' + p, extra))
NUMBER = ('Int8', 'UInt8', 'Int16', 'UInt16', 'Int32', 'UInt32', 'Int64', 'UInt64', 'Float', 'Bool', 'ByteArray', 'Percent', 'Enum', 'FormLink', 'FormKey', 'Color', 'String')
for t, p, k, e, u in c.execute("SELECT Type, Path, Kind, Enum, Unknown FROM Fields ORDER BY Type, Ord"):
    if t not in types: continue
    if 'enums' in parts and k == 'Enum' and e in members and not p.endswith('MajorRecordFlags'): add(t, p, 'flags' if flags[e] else 'enum', e)
    if 'unknown' in parts and u and k in NUMBER: add(t, p, 'unknown', k)

def expr(col, what, extra, j):
    q = '"' + col.replace('"', '""') + '"'
    if what == 'enum':      # a stored value with no name is shown as its number
        return f"substr(group_concat(DISTINCT CASE WHEN {q} IS NOT NULL AND CAST({q} AS TEXT) GLOB '[0-9-]*' AND CAST({q} AS TEXT) NOT GLOB '*[^0-9-]*' THEN {q} END), 1, 400) AS c{j}"
    if what == 'flags':
        mask = 0
        for v in members[extra].values(): mask |= int(v)
        raw = '"' + (col + 'Raw').replace('"', '""') + '"'
        return f"substr(group_concat(DISTINCT nullif({raw} & ~{mask}, 0)), 1, 400) AS c{j}"
    return f"count({q}) || '/' || count(CASE WHEN CAST({q} AS TEXT) GLOB '*[1-9A-Fa-f]*' THEN 1 END) || '/' || count(DISTINCT {q}) AS c{j}"

def tokens(v):          # a list cut at 400 characters may end in half a number: that one is left out
    v = str(v); out = [x for x in v.split(',') if x]
    return out[:-1] if len(v) >= 400 else out
norow = 0
def report(view, col, what, path, extra, v):
    global found, norow
    if v is None or v == '': return
    if what == 'enum':
        vals = tokens(v)
        known = {int(x) for x in members[extra].values()}
        vals = [x for x in vals if int(x) not in known]
        if vals: print(f'ENUM {path} ({extra}): stored values with no name: {", ".join(vals[:24])}'); found += 1
    elif what == 'flags':
        bits = 0
        for x in tokens(v): bits |= int(x)
        if not bits: return
        names = [f'0x{1 << b:X}' for b in range(64) if bits >> b & 1]
        print(f'FLAGS {path} ({extra}): set bits with no name: {", ".join(names)}'); found += 1
    else:
        n, nz, dist = map(int, str(v).split('/'))
        if n == 0: norow += 1; return
        top = ''
        if nz:
            q = '"' + col.replace('"', '""') + '"'
            d = run(f'SELECT {q} AS v, count(*) AS n FROM {view} WHERE {q} IS NOT NULL GROUP BY 1 ORDER BY 2 DESC LIMIT 8;')
            top = '; commonest: ' + ', '.join(f'{str(r[0])[:40]} x{r[1]:,}' for r in (rows_of(d) or []))
        print(f'UNKNOWN {path} ({extra}): {n:,} rows, {nz:,} not zero, {dist:,} different values{top}'); found += 1

for view, cs in sorted(want.items()):
    def ask(part):
        global asked, skipped
        d = run('SELECT ' + ', '.join(expr(col, what, extra, j) for j, (col, what, path, extra) in enumerate(part)) + f' FROM {view};')
        row = rows_of(d)
        if not row:
            if len(part) > 1:
                for one in part: ask([one])
            else:
                skipped += 1; print(f'  not asked: {part[0][1]} {part[0][2]} | {why(d)}', flush=True)
            return
        asked += len(part)
        for (col, what, path, extra), v in zip(part, row[0]): report(view, col, what, path, extra, v)
        sys.stdout.flush()
    for i in range(0, len(cs), 10): ask(cs[i:i + 10])
if 'unknown' in parts: print(f'{norow} unknown fields are in no row of these files')
print(f'{g} done: {found} findings; {asked} fields asked, {skipped} not asked')
sys.exit(1 if skipped else 0)
