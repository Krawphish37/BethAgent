#!/usr/bin/env python
"""Every column two installed versions of BethAgent both have, value by value, on one plugin: what a user's query would
answer otherwise after an update.

    python -I build/old-vs-new.py <old install> <new install> <Game> <plugin> [--only View,View] [--show 2]

A difference is a fix, a change on purpose (it belongs in the release notes) or a fault. For each column that differs:
how many of its values, and examples. Columns only one version has are counted (build/lost-names.py names them)."""
import json, os, re, sqlite3, subprocess, sys, time
old, new, game, plugin = sys.argv[1:5]
opt = lambda n, d=None: sys.argv[sys.argv.index(n) + 1] if n in sys.argv else d
show = int(opt('--show', '2')); only = opt('--only')

def run(home, sql):
    cmd = [os.path.join(home, 'bin', 'BethAgent.exe'), '--game', game, 'query', sql, '--rows', '100000', '--max-chars', '2000000000', '--json', '--allow-heavy', '--plugins', plugin]
    first, cursor = None, None
    while True:
        r = subprocess.run(cmd + (['--cursor', cursor] if cursor else []), capture_output=True, text=True, encoding='utf-8', env=dict(os.environ, BETHAGENT_HOME=home), stdin=subprocess.DEVNULL)
        try: d = json.loads(r.stdout)
        except Exception: return None, (r.stdout or r.stderr)[:300]
        if 'data' not in d: return None, json.dumps(d)[:300]
        if first is None: first = d
        else: first['data']['rows'].extend(d['data']['rows'])
        cursor = (d.get('more') or {}).get('cursor')
        if not cursor: return first['data'], None

def views(home):
    db = sqlite3.connect(f'file:{os.path.join(home, "packs", game.lower(), "schema.db")}?mode=ro', uri=True)
    types = {r[0] for r in db.execute('SELECT Type FROM RecordTypes')}
    rows = db.execute('SELECT Type, Path, RefObject FROM Fields').fetchall()
    clean = lambda p: re.sub(r'\{[^}]*\}', '', p)
    held = {(t, clean(p).replace('[*]', '')) for t, p, o in rows if o in types}
    out = set(types)
    for t, p, o in rows:
        p = clean(p)
        if t not in types or '#' in p or not p.endswith('[*]'): continue
        a = p[:-3].replace('[*]', ''); s = a.split('.')
        if (t, s[0]) in {('Cell', 'Persistent'), ('Cell', 'Temporary'), ('Cell', 'VisibleWhenDistant'), ('Worldspace', 'SubCells')}: continue
        if any((t, '.'.join(s[:i])) in held for i in range(1, len(s) + 1)): continue
        out.add(t + '_' + a.replace('.', '_'))
    return out

def same(a, b):
    if a == b: return True
    # (a plugin's name in other letters, 224FEC:starfield.esm: the same record)
    if isinstance(a, str) and isinstance(b, str) and a.lower() == b.lower(): return True
    if isinstance(a, (int, float)) and isinstance(b, (int, float)): return abs(a - b) <= 1e-6 * max(1.0, abs(b))
    return False

a, b = views(old), views(new)
todo = sorted(v for v in a & b if not only or v in only.split(','))
present, _ = run(new, 'SELECT DISTINCT Type FROM Records;')
if present: held = {r[0] for r in present['rows']}; todo = [v for v in todo if v.split('_')[0] in held]
# A list in a component is the same list on every type: read on the few types that hold most of them
seen, few = {}, []
for v in todo:
    i = v.find('_Components_')
    if i < 0: few.append(v); continue
    n = seen.get(v[i:], 0); seen[v[i:]] = n + 1
    few.append(v)
# Which hold rows, in either version (20 views a question)
def filled(home, vs):
    got = set()
    for i in range(0, len(vs), 20):
        part = vs[i:i + 20]
        d, _ = run(home, ' UNION ALL '.join(f"SELECT '{v}', count(*) FROM {v}" for v in part) + ';')
        got |= {v for v, n in d['rows'] if n} if d else set(part)
    return got
full = filled(new, few) | filled(old, few)
kept, comp = [], {}
for v in few:
    if v not in full: continue
    i = v.find('_Components_')
    if i >= 0:
        if comp.get(v[i:], 0) >= 2: continue
        comp[v[i:]] = comp.get(v[i:], 0) + 1
    kept.append(v)
print(f'{game} {plugin}: {len(todo)} views both have, of types the plugin holds; {len(full)} hold rows; {len(kept)} compared (a component\'s list on two types)', flush=True)
todo = kept
t0 = time.time(); columns = values = bad = 0; failed = []; onlyold = onlynew = 0
for v in todo:
    x, ex = run(old, f'SELECT * FROM {v};'); y, ey = run(new, f'SELECT * FROM {v};')
    if x is None or y is None:
        failed.append(f'{v}: old {ex or "ok"} | new {ey or "ok"}'); continue
    if not x['rows'] and not y['rows']: continue
    cx, cy = x['columns'], y['columns']
    keys = ['FormKey'] + [c for c in cy if re.fullmatch(r'Idx\d*', c)]
    if not all(k in cx for k in keys): failed.append(f'{v}: other places'); continue
    both = [c for c in cx if c in cy and c not in keys and c != 'Json']
    onlyold += len([c for c in cx if c not in cy]); onlynew += len([c for c in cy if c not in cx])
    index = lambda d, cs: {tuple(r[cs.index(k)] for k in keys): r for r in d['rows']}
    A, B = index(x, cx), index(y, cy)
    if set(A) != set(B):
        gone, more = [k for k in A if k not in B], [k for k in B if k not in A]
        print(f'  {v}: {len(A)} rows old, {len(B)} new; e.g. ' + '; '.join([f'only old {k}' for k in gone[:show]] + [f'only new {k}' for k in more[:show]]), flush=True); bad += 1
    for c in both:
        i, j = cx.index(c), cy.index(c); columns += 1; n = 0; eg = []
        for k, r in A.items():
            if k not in B: continue
            values += 1
            if not same(r[i], B[k][j]):
                n += 1
                if len(eg) < show: eg.append(f'{" ".join(map(str, k))}: {str(r[i])[:90]} -> {str(B[k][j])[:90]}')
        if n: bad += 1; print(f'  {v}.{c}: {n} of {len(A)} | ' + ' | '.join(eg), flush=True)
print(f'DONE {game} {plugin}: {columns:,} columns, {values:,} values compared; {bad} columns or row sets differ; {onlyold} columns only the old has, {onlynew} only the new; {len(failed)} views not compared; {time.time() - t0:.0f} s')
for f in failed: print('  not compared: ' + f[:400])
