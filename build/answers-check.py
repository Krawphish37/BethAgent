#!/usr/bin/env python
"""Questions to an installed BethAgent that can be asked two ways, whose answers must agree (GAPS S266: filters, refs,
winners, paging and joins stand after the reading of a record, and nothing compared them with anything).

    python -I build/answers-check.py <BethAgent folder> <Game> [<Game> ...] [--only <part of a question>]...
                                                                              (its bin\\BethAgent.exe is run)

Prints PASS or FAIL for each question; exit code 1 when one fails. A game that isn't installed is a FAIL: it isn't proven.
"""
import json, os, re, shutil, sqlite3, struct, subprocess, sys, tempfile, time
home = os.path.abspath(sys.argv[1]); fails = 0
only = [sys.argv[i + 1] for i, a in enumerate(sys.argv) if a == '--only']
del sys.argv[2 + next((i for i, a in enumerate(sys.argv[2:]) if a == '--only'), len(sys.argv)):]
GAMES = {'Starfield': ('Starfield.esm', 'sfta01.esm'), 'Skyrim': ('Skyrim.esm', 'Dawnguard.esm'), 'Fallout4': ('Fallout4.esm', 'DLCRobot.esm'),
         'Fallout3': ('Fallout3.esm', 'Anchorage.esm'), 'FalloutNV': ('FalloutNV.esm', 'DeadMoney.esm'), 'Oblivion': ('Oblivion.esm', 'Knights.esp')}
# (a home of its own, empty: a table an earlier question left would answer for the reading this is to test)
work = tempfile.mkdtemp(prefix='beth-answers-')
env = {k: v for k, v in os.environ.items() if not k.upper().startswith('BETHAGENT_')}
env['BETHAGENT_HOME'] = work; env['BETHAGENT_PACKS'] = os.path.join(home, 'packs')

class Failed(Exception): pass

def beth(game, *args):
    r = subprocess.run([os.path.join(home, 'bin', 'BethAgent.exe'), '--game', game, *args, '--json'], capture_output=True, text=True, encoding='utf-8', env=env, stdin=subprocess.DEVNULL, timeout=1500)
    try: d = json.loads(r.stdout)
    except ValueError: raise Failed(f'{" ".join(args)[:150]}: {(r.stdout or r.stderr).strip()[:250]}')
    if d.get('exitCode'): raise Failed(f'{" ".join(args)[:150]}: {str(d.get("answer") or d.get("error"))[:250]}')
    return d

def sql(game, text, plugins=None, *more):
    d = beth(game, 'query', text, *(['--plugins', plugins] if plugins else []), '--rows', '100000', '--max-chars', '200000000', '--allow-heavy', *more)
    if 'data' not in d: raise Failed(f'{text[:150]}: no rows: {json.dumps(d)[:250]}')
    return d['data']['rows']

def one(*a, **k): return sql(*a, **k)[0][0]

def ask(game, what, f):
    """f gives (what was asked, one way's answer, the other way's): equal, and not nothing."""
    global fails
    if only and not any(o in what for o in only): return
    t = time.time()
    try:
        a, b = f(); good = a == b and bool(a)
        text = f'{what}: {str(a)[:70]}' + ('' if a == b else f' against {str(b)[:120]}') + ('' if a else ' (nothing to compare)')
    except (Failed, IndexError, subprocess.TimeoutExpired) as e: good, text = False, f'{what}: {type(e).__name__}: {str(e)[:350]}'
    fails += not good
    print(f"{'PASS' if good else 'FAIL'}  {game}: {text} ({time.time() - t:.0f} s)", flush=True)

def points(game, target, kind, plugin, *more):
    """How many records of a kind refs says point at a record."""
    a = beth(game, 'refs', target, '--types', kind, '--in', plugin, '--limit', '1', *more)['answer']
    m = re.search(r'([\d,]+) records? points? at ', a)
    return int(m.group(1).replace(',', '')) if m else 0

def orphan():
    """A Starfield plugin outside Data whose master isn't installed: its record's bytes are shown, the master is named and
    nothing else of it is told (GAPS S275)."""
    sub = lambda s, b: s + struct.pack('<H', len(b)) + b
    rec = lambda s, i, d, flags=0: s + struct.pack('<IIIIHH', len(d), flags, i, 0, 581, 0) + d
    misc = rec(b'MISC', 0x01000800, sub(b'EDID', b'orphanRecord\0') + sub(b'DATA', bytes(range(8))))
    body = rec(b'TES4', 0, sub(b'HEDR', struct.pack('<fII', 0.96, 1, 0x801)) + sub(b'MAST', b'NotInstalled_S275.esm\0') + sub(b'DATA', bytes(8)), 1) + b'GRUP' + struct.pack('<I4siII', 24 + len(misc), b'MISC', 0, 0, 0) + misc
    path = os.path.join(work, 'orphan_s275.esm'); open(path, 'wb').write(body)
    says = []
    for asked in ('01000800', '000800', 'orphanRecord'):
        r = subprocess.run([os.path.join(home, 'bin', 'BethAgent.exe'), '--game', 'Starfield', 'record', asked, '--plugin', path, '--view', 'raw'], capture_output=True, text=True, encoding='utf-8', env=env, stdin=subprocess.DEVNULL, timeout=300)
        says.append(all(x in r.stdout for x in ('NotInstalled_S275.esm', 'stored as 01000800', '00 01 02 03 04 05 06 07', 'orphanRecord')) and r.returncode == 0 or r.stdout[:200] + r.stderr[:100])
    return says, [True] * 3

if len(sys.argv) < 3: print(__doc__); sys.exit(2)
for game in sys.argv[2:]:
    main, small = GAMES[game]
    db = sqlite3.connect(f'file:{os.path.join(home, "packs", game.lower(), "schema.db")}?mode=ro', uri=True)
    types = sorted((t, s) for t, s in db.execute('SELECT Type, Sig FROM RecordTypes') if s)
    top = lambda kind, col, plugin: sql(game, f'SELECT {col}, count(*) FROM {kind} WHERE {col} IS NOT NULL GROUP BY 1 ORDER BY 2 DESC, 1 LIMIT 1;', plugin)[0]

    # Lists: rows of the view against the lists' lengths in the JSON. Asked before anything has read those records
    def lists():
        a, b = {}, {}
        # (the main file's NPCs: an item list that starts far into a long record, which a small plugin may not have)
        for t, plugin in (('Npc', main), ('Race', small), ('Weapon', small), ('Quest', small), ('Cell', small)):
            ls = sorted({p[:-3] for p, in db.execute("SELECT Path FROM Fields WHERE Type = ? AND Path LIKE '%[*]' AND coalesce(RefObject, '') NOT IN (SELECT Type FROM RecordTypes)", (t,)) if '[' not in p[:-3] and '{' not in p and '#' not in p and '.' not in p}
                        - {'Persistent', 'Temporary', 'VisibleWhenDistant', 'NavigationMeshes'})
            # (not a list of whole records, a quest's scenes: those are record types with their own tables)
            if not ls: continue
            # (the lists first, each alone, by the records found to hold their subrecords; after the JSON they would come from it)
            for l in ls: a[f'{t}_{l}'] = one(game, f'SELECT count(*) FROM {t}_{l};', plugin)
            row = sql(game, 'SELECT ' + ', '.join(f"sum(coalesce(json_array_length(Json, '$.{l}'), 0))" for l in ls) + f' FROM {t};', plugin)[0]
            for l, n in zip(ls, row): b[f'{t}_{l}'] = n or 0
        if not sum(a.values()): raise Failed('no list has an entry')
        d = {k for k in a if a[k] != b[k]}
        return ('all the same', 'all the same') if not d else ({k: a[k] for k in d}, {k: b[k] for k in d})
    ask(game, 'lists, their rows and their lengths in the JSON', lists)
    # A filter on a link while the records are read, in any case: the small plugin's placed objects of a base, filtered
    # first (after a whole read of the column the filter would be SQLite's), then counted with the rest
    def filter_first():
        often = [k for k, _ in sql(game, 'SELECT Base, count(*) FROM PlacedObject WHERE Base IS NOT NULL GROUP BY 1 ORDER BY 2 DESC, 1 LIMIT 40;', main)]
        for k in often:
            n = one(game, f"SELECT count(*) FROM PlacedObject WHERE Base = '{k.lower()}';", small)
            if n: return n, dict(sql(game, 'SELECT Base, count(*) FROM PlacedObject GROUP BY 1;', small)).get(k, 0)
        raise Failed(f'{small} places none of the 40 things {main} places most')
    ask(game, 'placed objects of one base, filtered while read and counted', filter_first)
    # A filter on a link, in any case, and refs into world data, against a plain count
    base = {}
    def filtered():
        k, n = top('PlacedObject', 'Base', main); base['k'] = k, n
        return n, one(game, f"SELECT count(*) FROM PlacedObject WHERE Base = '{k.lower()}';", main)
    ask(game, 'placed objects by their base, counted and filtered', filtered)
    ask(game, 'the same by refs into world data', lambda: (base['k'][1], points(game, base['k'][0], 'PlacedObject', main, '--world')))
    # A filter whose records the subrecord search picks, refs, and the Links view, outside world data
    race = {}
    def by_race():
        k, n = top('Npc', 'Race', main); race['k'] = k, n
        return n, one(game, f"SELECT count(*) FROM Npc WHERE Race = '{k}';", main)
    ask(game, 'NPCs by race, counted and filtered', by_race)
    def race_refs():
        n = one(game, f"SELECT count(*) FROM Npc WHERE Race = '{race['k'][0]}' OR instr(Json, '{race['k'][0]}') > 0;", main)
        return n, points(game, race['k'][0], 'Npc', main)
    ask(game, 'NPCs that name the race anywhere, by their JSON and by refs', race_refs)

    # Every type's view holds the records of its signature (types that share one, together)
    def views():
        by = dict(sql(game, "SELECT Sig, count(*) FROM Forms GROUP BY 1;", small)); got = {}
        kinds = {}
        for t, s in types:
            if s in by: kinds.setdefault(s, []).append(t)
        want = sorted(kinds.items())
        # (types that share a signature: the table of one may hold the records of all, ObjectModification's does, so each record once)
        for i in range(0, len(want), 12):
            for s, n in sql(game, ' UNION ALL '.join(f"SELECT '{s}', count(DISTINCT FormKey) FROM ({' UNION ALL '.join(f'SELECT FormKey FROM {t}' for t in ts)})" for s, ts in want[i:i + 12]) + ';', small):
                got[s] = n
        if not got: raise Failed('no signature of its records has a type to count') # (0 types and 0 types are equal: GAPS S282)
        want_n = {s: n for s, n in by.items() if s in got}
        odd = {s for s in got if got[s] != want_n[s]}      # (only what differs is told, or the count of what doesn't)
        return ({s: want_n[s] for s in odd}, {s: got[s] for s in odd}) if odd else (f'{len(got)} types', f'{len(got)} types')
    ask(game, f"each type's rows and the records of its signature in {small}", views)
    # The winners scope against the versions scope's own word
    # (which plugin wins, not how many do: there is one winner a record whichever plugin it is)
    def winners(kind, sig):
        def f():
            held = sql(game, f"SELECT FormKey, Plugin, LoadOrder, IsWinner FROM Forms WHERE Sig = '{sig}';", None, '--scope', 'versions')
            last = {}
            for k, p, order, _ in held:
                if k not in last or order > last[k][0]: last[k] = (order, p)
            truth = {(k, p) for k, (_, p) in last.items()}
            said = {(k, p) for k, p, _, w in held if w}
            scope = {(k, p) for k, p in sql(game, f"SELECT FormKey, Plugin FROM {kind};", None, '--scope', 'winners')}
            changed = sum(1 for k, p in truth if not k.lower().endswith(':' + p.lower()))
            if not changed: raise Failed('no override wins, so nothing is shown')
            if said != truth: return f'{len(truth)} winners, {changed} of them overrides', f'{len(said - truth)} others by IsWinner, e.g. {sorted(said - truth)[:2]}'
            if scope != truth: return f'{len(truth)} winners, {changed} of them overrides', f'{len(scope ^ truth)} differ by the scope, e.g. {sorted(scope ^ truth)[:2]}'
            return f'{len(truth)} winners, {changed} of them overrides', f'{len(truth)} winners, {changed} of them overrides'
        return f
    ask(game, 'which plugin wins each weapon: the last to hold it, IsWinner, the winners scope', winners('Weapon', 'WEAP'))
    ask(game, 'which plugin wins each cell: the same', winners('Cell', 'CELL'))
    # Pages
    def pages():
        q = 'SELECT FormKey, EditorID FROM Weapon ORDER BY FormKey LIMIT 300;'; rows, cursor = [], None
        while True:
            d = beth(game, 'query', q, '--plugins', main, '--rows', '37', *(['--cursor', cursor] if cursor else []))
            rows += d['data']['rows']; cursor = (d.get('more') or {}).get('cursor')
            if len(d['data']['rows']) > 37: raise Failed(f"a page of {len(d['data']['rows'])} rows where 37 were asked for")
            if not cursor or len(rows) > 400: break
        whole = sql(game, q, main)
        if len(whole) < 100: raise Failed(f'{len(whole)} weapons: too few to page')
        return (f'{len(whole)} rows', f'{len(rows)} rows') if rows == whole or len(rows) != len(whole) else ('the same rows', 'other rows')
    ask(game, 'a list of weapons, in pages and whole', pages)
    # A join by FormKey against IN
    # (the plugin's own things that it places: a plugin of Starfield's may place no static of its own)
    def joined():
        for kind in ('Static', 'Activator', 'MoveableStatic', 'Container', 'Door', 'PackIn'):
            n = one(game, f'SELECT count(*) FROM PlacedObject p JOIN {kind} s ON s.FormKey = p.Base AND s.Plugin = p.Plugin;', small)
            if n: return f'{n} {kind}', f"{one(game, f'SELECT count(*) FROM PlacedObject WHERE Base IN (SELECT FormKey FROM {kind});', small)} {kind}"
        raise Failed(f'{small} places nothing of its own of these kinds')
    ask(game, "a plugin's own things that it places, by a join and by IN", joined)
    # find by name against the view
    def named():
        k, e = sql(game, 'SELECT FormKey, EditorID FROM Weapon WHERE EditorID IS NOT NULL ORDER BY FormKey LIMIT 1;', main)[0]
        return True, k in beth(game, 'find', e)['answer']
    ask(game, "find by a weapon's name gives its FormKey", named)
    if game == 'Starfield': ask(game, "the bytes of a record whose plugin's master isn't installed", orphan)
    if game in ('Skyrim', 'Fallout4', 'Starfield'):
        def french():
            by_word = dict(sql(game, "SELECT FormKey, text(Name, 'fr') FROM Weapon WHERE Name IS NOT NULL;", main)); fr = dict(sql(game, 'SELECT FormKey, Name FROM Weapon WHERE Name IS NOT NULL;', main, '--language', 'French'))
            en = dict(sql(game, 'SELECT FormKey, Name FROM Weapon WHERE Name IS NOT NULL;', main))
            if len(en) < 100: raise Failed(f'{len(en)} names')
            if sum(fr.get(k) != v for k, v in en.items()) < len(en) / 3: raise Failed('most French names are the English ones')
            return ('the same names', 'the same names') if by_word == fr else ('the same names', f'{sum(by_word.get(k) != v for k, v in fr.items())} differ')
        ask(game, 'French names of weapons, by --language and by text()', french)
shutil.rmtree(work, ignore_errors=True)
print('RESULT: ' + ('PASS' if fails == 0 else f'FAIL ({fails})'))
sys.exit(1 if fails else 0)
