# python -I build/columns-vs-mutagen.py <Game> <plugin> [--home <folder>] [--pack <pack folder>] [--only View,View] [--show N]
#        [--install <a BethAgent folder>]   (an installed build instead of a pack: its bin\BethAgent.exe --game <Game>, its home)
#
# Every column of every record type and list view that holds records in one plugin, read the fast way (from the
# records' own bytes where BethAgent can) against Mutagen's read of the same records. Made for GAPS S252: the
# byte link walk places the links these columns read, so a game's walk is only proven when its columns agree too.
#   - Mutagen's read: "SELECT <key>, <columns>, length(Json) FROM <view>;" (the Json column only comes from Mutagen's
#     record, so the whole read goes through Mutagen);
#   - the fast read: "SELECT <key>, <columns> FROM <view>;" with the query scratch emptied first, so nothing is reused;
#   - each value by key (FormKey, and Idx, Idx2, ... in a list view). A row one read has and the other hasn't is a
#     difference too. A view with no Json column (a list of plain values) is named, not compared.
# Prints each view that differs (with up to N examples) and one TOTAL line; exit 1 when any value differs.
# Pack: <tree>/BethAgent.Pack/bin/<Game>/Release/net10.0 (built by build/make.sh one or pack). Data: the Steam folder.
import json, os, re, sqlite3, subprocess, sys, glob, tempfile

def arg(name, default=None):
    if name in sys.argv:
        i = sys.argv.index(name); v = sys.argv[i + 1]; del sys.argv[i:i + 2]; return v
    return default

home = arg('--home'); pack_arg = arg('--pack'); install = arg('--install'); only = arg('--only'); show = int(arg('--show', '3'))
if len(sys.argv) < 3: print(open(__file__, encoding='utf-8').read().split('\nimport')[0]); sys.exit(2)
game, plugin = sys.argv[1], sys.argv[2]
S = 'C:/Program Files (x86)/Steam/steamapps/common/'
for n, d in (('SKYRIM', 'Skyrim Special Edition'), ('STARFIELD', 'Starfield'), ('FALLOUT4', 'Fallout 4'), ('FALLOUT3', 'Fallout 3 goty'), ('FALLOUTNV', 'Fallout New Vegas'), ('OBLIVION', 'Oblivion')):
    os.environ.setdefault('BETHAGENT_DATA_' + n, (S + d + '/Data').replace('/', '\\'))
tree = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
pack = pack_arg or os.path.join(tree, 'BethAgent.Pack', 'bin', game, 'Release', 'net10.0')
exe = os.path.join(pack, 'BethAgent.Pack.exe')
lead = [exe]
if install:
    lead = [os.path.join(install, 'bin', 'BethAgent.exe'), '--game', game]; home = install
    pack = os.path.dirname(glob.glob(os.path.join(install, 'packs', game.lower(), '**', 'schema.db'), recursive=True)[0])
home = home or os.path.join(tempfile.gettempdir(), 'columns-vs-mutagen-' + game.lower())
os.makedirs(home, exist_ok=True)
env = dict(os.environ, BETHAGENT_HOME=home)

def run(sql):
    """The whole answer, every page; None when the query fails."""
    cmd = [*lead, 'query', sql, '--rows', '100000', '--max-chars', '2000000000', '--json', '--allow-heavy', '--plugins', plugin]
    first, cursor = None, None
    while True:
        r = subprocess.run(cmd + (['--cursor', cursor] if cursor else []), capture_output=True, text=True, encoding='utf-8', env=env, stdin=subprocess.DEVNULL)
        try: d = json.loads(r.stdout)
        except Exception: return {'failed': (r.stdout or r.stderr)[:400]}
        if 'data' not in d: return {'failed': json.dumps(d)[:400]}
        if first is None: first = d
        else: first['data']['rows'].extend(d['data']['rows'])
        cursor = (d.get('more') or {}).get('cursor')
        if not cursor: return first

def fresh():
    for f in [x for pat in (('scratch', 'query'), ('scratch', '*', 'query'), ('games', game.lower(), 'scratch', 'query')) for x in glob.glob(os.path.join(home, *pat, '*.db*'))]:
        try: os.remove(f)
        except OSError: pass

def same(a, b):
    if a == b: return True
    if isinstance(a, (int, float)) and isinstance(b, (int, float)) and not isinstance(a, bool) and not isinstance(b, bool):
        return abs(a - b) <= 1e-6 * max(1.0, abs(b))
    return False

# The views: each record type, and each list of one (as build/every-view.py names them)
db = sqlite3.connect(f'file:{os.path.join(pack, "schema.db")}?mode=ro', uri=True)
types = {r[0] for r in db.execute('SELECT Type FROM RecordTypes')}
rows = db.execute('SELECT Type, Path, RefObject FROM Fields').fetchall()
clean = lambda p: re.sub(r'\{[^}]*\}', '', p)
held = {(t, clean(p).replace('[*]', '')) for t, p, o in rows if o in types}
views = sorted(types)
for t, p, o in rows:
    p = clean(p)
    # (a list inside a list too: Scene_Phases_StartConditions)
    if t not in types or '#' in p or not p.endswith('[*]'): continue
    a = p[:-3].replace('[*]', ''); s = a.split('.')
    if (t, a.split('.')[0]) in {('Cell', 'Persistent'), ('Cell', 'Temporary'), ('Cell', 'VisibleWhenDistant'), ('Worldspace', 'SubCells')}: continue
    if any((t, '.'.join(s[:i])) in held for i in range(1, len(s) + 1)): continue
    v = t + '_' + a.replace('.', '_')
    if v not in views: views.append(v)
if only: views = [v for v in views if v in only.split(',')]

# Which hold rows in this plugin (twelve views a query)
counts = {}
for i in range(0, len(views), 12):
    part = views[i:i + 12]
    d = run(' UNION ALL '.join(f"SELECT '{v}', count(*) FROM {v}" for v in part) + ';')
    if 'failed' in d:
        for v in part:
            x = run(f"SELECT '{v}', count(*) FROM {v};")
            counts[v] = x['data']['rows'][0][1] if 'data' in x else -1
    else:
        for v, n in d['data']['rows']: counts[v] = n
todo = [v for v in views if counts.get(v, 0) > 0]
# A view with no rows by that count may have some by the fast route (a combined count goes through Mutagen: GAPS S255, a
# scene phase's conditions given to the scene, which has none): each such view of a type that has records is counted alone
empty = [v for v in views if counts.get(v) == 0 and '_' in v and counts.get(v.split('_')[0], 0) > 0]
for v in empty:
    fresh(); x = run(f'SELECT count(*) FROM {v};')
    if 'data' in x and x['data']['rows'][0][0]: todo.append(v); print(f'  {v}: no rows by Mutagen, {x["data"]["rows"][0][0]} by its own count', flush=True)
failed = [v for v in views if counts.get(v) == -1]
print(f'{game} {plugin}: {len(todo)} of {len(views)} views hold rows' + (f'; {len(failed)} fail to count: {", ".join(failed)}' if failed else ''), flush=True)

tot = dict(views=0, values=0, equal=0, diff=0, rows_only=0, bytes_reads=0, plain=[], bad=[])
for v in todo:
    fresh()
    probe = run(f'SELECT * FROM {v} LIMIT 1;')
    if 'failed' in probe: tot['bad'].append(f'{v}: {probe["failed"][:200]}'); print(f'  {v}: the probe failed: {probe["failed"][:300]}', flush=True); continue
    cols = probe['data'].get('columns', [])
    if 'Json' not in cols: tot['plain'].append(v); continue
    # (over several plugins a record has a copy in each: the plugin is part of its name)
    keys = ['FormKey'] + (['Plugin'] if plugin.startswith('@') or ',' in plugin or '*' in plugin else []) + [c for c in cols if c == 'Idx' or (c.startswith('Idx') and c[3:].isdigit())]
    vals = [c for c in cols if c not in keys and c != 'Json']
    if not vals: continue
    q = lambda extra: f'SELECT {", ".join(chr(34) + c + chr(34) for c in keys + vals)}{extra} FROM {v};'
    fresh(); m = run(q(', length(Json)'))
    if 'failed' in m: tot['bad'].append(f'{v}: Mutagen read: {m["failed"][:200]}'); print(f'  {v}: Mutagen read failed: {m["failed"][:300]}', flush=True); continue
    if '--each' in sys.argv:
        # Each column alone: one that only Mutagen reads sends the whole statement there, and hides how the others read
        for col in vals:
            fresh(); one = run(f'SELECT {", ".join(chr(34) + c + chr(34) for c in keys + [col])} FROM {v};')
            if 'failed' in one: print(f'  {v}.{col}: {one["failed"][:200]}', flush=True); tot['diff'] += 1; continue
            k = len(keys); at = k + vals.index(col)
            a1 = {tuple(r[:k]): r[k] for r in one['data']['rows']}; b1 = {tuple(r[:k]): r[at] for r in m['data']['rows']}
            tot['values'] += len(b1); bad = [x for x in set(a1) | set(b1) if x not in a1 or x not in b1 or not same(a1[x], b1[x])]
            tot['equal'] += len(b1) - min(len(b1), len(bad)); tot['diff'] += len(bad)
            if bad: x = sorted(bad, key=str)[0]; print(f'  {v}.{col} alone: {len(bad)} different of {len(b1)}, e.g. {x}: fast {a1.get(x, "(no row)")!r}  Mutagen {b1.get(x, "(no row)")!r}', flush=True)
        tot['views'] += 1
        continue
    fresh(); f = run(q(''))
    if 'failed' in f: tot['bad'].append(f'{v}: fast read: {f["failed"][:200]}'); print(f'  {v}: fast read failed: {f["failed"][:300]}', flush=True); continue
    read = ' | '.join(f.get('cost', {}).get('read', []))
    if 'own bytes' in read: tot['bytes_reads'] += 1
    nk = len(keys)
    mut = {tuple(r[:nk]): r[nk:-1] for r in m['data']['rows']}
    fast = {tuple(r[:nk]): r[nk:] for r in f['data']['rows']}
    diffs = []; eq = 0; nd = 0
    for k, fv in fast.items():
        mv = mut.get(k)
        if mv is None: nd += 1; diffs.append(f'{k}: a row only the fast read has'); continue
        for c, a, b in zip(vals, fv, mv):
            if same(a, b): eq += 1
            else: nd += 1; diffs.append(f'{k} {c}: fast {a!r}  Mutagen {b!r}')
    for k in mut:
        if k not in fast: nd += 1; diffs.append(f'{k}: a row only Mutagen has')
    tot['views'] += 1; tot['values'] += eq + nd; tot['equal'] += eq; tot['diff'] += nd
    if nd:
        print(f'  {v}: {nd} different of {eq + nd} ({len(fast)} rows fast, {len(mut)} Mutagen; read: {read[:160]})', flush=True)
        for x in diffs[:show]: print('    ' + x[:300], flush=True)
print(f'TOTAL {game} {plugin}: {tot["views"]} views compared ({tot["bytes_reads"]} read from the bytes), {tot["values"]:,} values, '
      f'{tot["equal"]:,} equal, {tot["diff"]:,} different; not compared: {len(tot["plain"])} plain-value lists'
      + (f', {len(tot["bad"])} failed: ' + ' | '.join(tot['bad'])[:1500] if tot['bad'] else ''))
sys.exit(1 if tot['diff'] or tot['bad'] else 0)
