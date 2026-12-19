# Holds the stored queries npc-template and unused of one game's pack against a second way of getting the answer.
#   python -I build/check-stored-walks.py <Game> <plugin for unused>
# npc-template: the query's rows for the whole load order (three parts) against a walk made here, in Python, over the
#   plain columns (each record's template flags and templates, each leveled list's entries).
# unused: the query's rows (all=1) for one plugin against the plugin file's own bytes: this script walks the file's
#   groups and records itself (compressed records unpacked) and looks for each own record's FormID in every other record.
#   - an own record whose FormID is in no other record must be listed (else the query made a link up);
#   - a listed record whose FormID is in another record is shown: four bytes that equal a FormID need not be a link.
# Exit code 0 when nothing differs, 1 otherwise. The game's pack must be built (out\packs\<game>).
import json, os, struct, subprocess, sys, zlib

S = 'C:/Program Files (x86)/Steam/steamapps/common/'
DATA = {'Skyrim': 'Skyrim Special Edition', 'Fallout4': 'Fallout 4', 'Fallout3': 'Fallout 3 goty', 'FalloutNV': 'Fallout New Vegas', 'Oblivion': 'Oblivion'}
game, plugin = sys.argv[1], sys.argv[2]
data = (S + DATA[game] + '/Data')
os.environ.setdefault('BETHAGENT_DATA_' + game.upper(), data.replace('/', '\\'))
os.environ.setdefault('BETHAGENT_HOME', 'C:\\mtg\\beth-home')
exe = 'C:/mtg/bethagent/out/packs/' + game.lower() + '/BethAgent.Pack.exe'
bad = 0

def ask(args):
    """Every row of an answer's tables, page after page."""
    tables, cursor = None, None
    while True:
        a = [exe] + args + ['--rows', '100000', '--json', '--allow-heavy'] + (['--cursor', cursor] if cursor else [])
        r = subprocess.run(a, capture_output=True, text=True, encoding='utf-8')
        d = json.loads(r.stdout)
        if d.get('exitCode'): raise SystemExit(f'{args[:3]}: exit {d["exitCode"]}: {r.stdout[:300]}')
        t = d['data'].get('tables') or [d['data']]
        if tables is None: tables = [{'columns': x['columns'], 'rows': []} for x in t]
        more = None
        for i, x in enumerate(t):
            tables[i]['rows'] += x['rows']
            if x.get('more'): more = x['more']['cursor']
        if not more: return tables, d.get('notes') or d['data'].get('notes') or []
        cursor = more

def sql(text, *scope): return ask(['query', text] + list(scope))[0][0]['rows']
low = lambda s: s.lower() if s else s

# ------------------------------------------------------------------ npc-template
TEMPLATES = {
    'Skyrim':   dict(parts=['Traits', 'Stats', 'Factions', 'SpellList', 'AIData', 'AIPackages', 'ModelAnimation', 'BaseData', 'Inventory', 'Script', 'DefPackList', 'AttackData', 'Keywords'],
                     actors=[('Npc', 'Configuration_TemplateFlagsRaw', None, 'Template')], lists=['LeveledNpc'], ask=['Factions', 'Inventory', 'Keywords']),
    'Fallout4': dict(parts=['Traits', 'Stats', 'Factions', 'SpellList', 'AiData', 'AiPackages', 'ModelOrAnimation', 'BaseData', 'Inventory', 'Script', 'DefPackList', 'AttackData', 'Keywords'],
                     actors=[('Npc', 'UseTemplateActorsRaw', ['TraitTemplate', 'StatsTemplate', 'FactionsTemplate', 'SpellListTemplate', 'AiDataTemplate', 'AiPackagesTemplate', 'ModelOrAnimationTemplate',
                                                            'BaseDataTemplate', 'InventoryTemplate', 'ScriptTemplate', 'DefPackListTemplate', 'AttackDataTemplate', 'KeywordsTemplate'], 'DefaultTemplate')],
                     lists=['LeveledNpc'], ask=['Factions', 'Inventory', 'Keywords']),
    'Fallout3': dict(parts=['Traits', 'Stats', 'Factions', 'ActorEffectList', 'AIData', 'AIPackages', 'ModelAnimation', 'BaseData', 'Inventory', 'Script'],
                     actors=[('Npc', 'Configuration_TemplateFlagsRaw', None, 'Template'), ('Creature', 'Configuration_TemplateFlagsRaw', None, 'Template')],
                     lists=['LeveledNpc', 'LeveledCreature'], ask=['Factions', 'Inventory', 'Traits']),
}
TEMPLATES['FalloutNV'] = TEMPLATES['Fallout3']

def template_check():
    global bad
    t = TEMPLATES[game]
    actors, edid = {}, {}
    def flag(v): return int(v) if v is not None else 0
    for table, flags, slots, default in t['actors']:
        cols = ', '.join(['FormKey', 'EditorID', flags] + ['TemplateActors_' + s for s in (slots or [])] + [default])
        for row in sql(f'SELECT {cols} FROM {table};', '--scope', 'winners'):
            actors[low(row[0])] = (flag(row[2]), [low(x) for x in row[3:-1]], low(row[-1]))
            edid[low(row[0])] = row[1]
    lists = {}
    for table in t['lists']:
        for fk, ed in sql(f'SELECT FormKey, EditorID FROM {table};', '--scope', 'winners'): edid[low(fk)] = ed
        for fk, ref in sql(f'SELECT FormKey, Data_Reference FROM {table}_Entries WHERE Data_Reference IS NOT NULL;', '--scope', 'winners'):
            lists.setdefault(low(fk), []).append(low(ref))
    for part in t['ask']:
        k = t['parts'].index(part); bit = 1 << k
        def uses(a): return a in actors and (actors[a][0] & bit) != 0
        def nxt(a):
            flags, slots, default = actors[a]
            return (slots[k] if slots else None) or default
        mine = set()
        for a in actors:
            if not uses(a): mine.add((a, a, '')); continue
            seen, stack = set(), [(nxt(a), None)]
            while stack:
                cur, via = stack.pop()
                if (cur, via) in seen: continue
                seen.add((cur, via))
                end = True
                if cur is not None and uses(cur): stack.append((nxt(cur), via)); end = False
                if cur is not None and cur in lists:
                    for ref in lists[cur]: stack.append((ref, via or cur))
                    end = False
                if end: mine.add((a, cur, (edid.get(via) or via) if via else ''))
        tables, _ = ask(['saved', 'run', 'npc-template', 'part=' + part])
        c = tables[0]['columns']; F, Sx, V, R = c.index('FormKey'), c.index('Source'), c.index('ViaList'), c.index('Remark')
        theirs = {(low(r[F]), low(r[Sx]), r[V] or '') for r in tables[0]['rows']}
        own = sum(1 for r in tables[0]['rows'] if r[R] == 'its own')
        remarks = {}
        for r in tables[0]['rows']:
            if r[R] not in ('', 'its own'): remarks[r[R]] = remarks.get(r[R], 0) + 1
        same = mine == theirs
        if not same: bad += 1
        print(f'npc-template {part}: {len(actors):,} records, {len(actors) - own:,} take it from a template, {len(theirs):,} record and source rows; '
              f'the walk made here gives {len(mine):,}: {"the same" if same else "DIFFERENT"}' + (f'; remarks {remarks}' if remarks else ''))
        if not same:
            for x in sorted(mine - theirs, key=str)[:5]: print('   only here:', x)
            for x in sorted(theirs - mine, key=str)[:5]: print('   only the query:', x)

# ------------------------------------------------------------------ unused
def records(buf, H):
    """Every record of a plugin file: (signature, FormID, body unpacked)."""
    out, stack = [], [(0, len(buf))]
    while stack:
        pos, end = stack.pop()
        while pos < end:
            sig = buf[pos:pos + 4]; size = struct.unpack_from('<I', buf, pos + 4)[0]
            if sig == b'GRUP':
                stack.append((pos + H, pos + size)); pos += size; continue
            flags, formid = struct.unpack_from('<II', buf, pos + 8)
            body = buf[pos + H:pos + H + size]
            if flags & 0x00040000 and size > 4:
                try: body = zlib.decompress(body[4:])
                except zlib.error: pass
            out.append((sig.decode('latin-1'), formid, body)); pos += H + size
    return out

def fields(body):
    """A record's subrecords (signature, content), without their 6-byte headers (XXXX gives the size of the one after it)."""
    p, big, out = 0, None, []
    while p + 6 <= len(body):
        s, n = body[p:p + 4], struct.unpack_from('<H', body, p + 4)[0]
        if s == b'XXXX': big = struct.unpack_from('<I', body, p + 6)[0]; p += 6 + n; continue
        if big is not None: n, big = big, None
        out.append((s.decode('latin-1'), body[p + 6:p + 6 + n])); p += 6 + n
    return out

def unused_check():
    global bad
    buf = open(data + '/' + plugin, 'rb').read()
    H = 20 if game == 'Oblivion' else 24
    recs = records(buf, H)
    # one MAST subrecord of the header per master
    masters, p, body = 0, 0, recs[0][2]
    while p + 6 <= len(body):
        s, n = body[p:p + 4], struct.unpack_from('<H', body, p + 4)[0]
        if s == b'MAST': masters += 1
        p += 6 + n
    # A FormID whose index is past the master list is the plugin's own, as the game reads it: all written here with the own index
    norm = lambda f: (masters << 24) | (f & 0xFFFFFF) if (f >> 24) >= masters else f
    head = recs[0][2]
    recs = [(s, norm(f), b) for s, f, b in recs]
    own = {f for s, f, b in recs[1:] if (f >> 24) == masters}
    top = bytes([masters])
    pointed = {}
    recs = [(s, f, fields(b)) for s, f, b in recs]
    for s, f, parts in recs[1:]:
        for sub, b in parts:
            i = b.find(top, 3)
            while i >= 0:
                v = struct.unpack_from('<I', b, i - 3)[0]
                if v in own and v != f: pointed.setdefault(v, []).append((s, f, sub, i - 3))
                i = b.find(top, i + 1)
    tables, notes = ask(['saved', 'run', 'unused', 'plugin=' + plugin, 'all=1'])
    c = tables[0]['columns']; F = c.index('FormKey'); G = c.index('Sig')
    listed = {(masters << 24) | int(r[F].split(':')[0], 16): r[G] for r in tables[0]['rows']}
    forms = {(masters << 24) | int(fk.split(':')[0], 16): sig for fk, sig, ov in sql('SELECT FormKey, Sig, IsOverride FROM Forms;', '--plugins', plugin) if ov == 0}
    silent = {f for f in own if f not in pointed}
    made_up = sorted(f for f in silent if f in forms and f not in listed)       # no bytes anywhere, yet the query has a link
    # ... unless the bytes are there with an index past the master list (a fault in the file; the game reads it as the plugin's own)
    past = set()
    for f in made_up:
        pat = struct.pack('<I', f)[:3]
        for s, g, parts in recs[1:]:
            for sub, b in parts:
                i = b.find(pat)
                while i >= 0 and g != f:
                    if i + 3 < len(b) and b[i + 3] > masters: past.add(f); break
                    i = b.find(pat, i + 1)
            if f in past: break
    made_up = [f for f in made_up if f not in past]
    with_bytes = sorted(f for f in listed if f in pointed)                      # listed, and its four bytes are in another record
    not_own = sorted(f for f in listed if f not in own)
    if made_up or not_own or set(forms) != own: bad += 1
    print(f'unused {plugin}: {len(recs) - 1:,} records in the file, {masters} master(s), {len(own):,} its own ({len(forms):,} by the Forms view); '
          f'{len(silent):,} have their FormID in no other record, the query lists {len(listed):,}')
    print(f'   own records with no bytes pointing at them that the query does not list: {len(made_up)}' + (' ' + ' '.join(f'{f & 0xFFFFFF:06X}' for f in made_up[:8]) if made_up else ''))
    print(f'   records the query rightly leaves out, pointed at by a FormID whose index is past the master list: {len(past)}' + (' ' + ' '.join(f'{f & 0xFFFFFF:06X}' for f in sorted(past)[:8]) if past else ''))
    print(f'   listed records that are not the file\'s own: {len(not_own)}')
    noise = ('LAND', 'NAVM', 'NAVI', 'PGRD')   # height maps and navmesh geometry: long runs of numbers
    real = [f for f in with_bytes if any(x[0] not in noise for x in pointed[f])]
    print(f'   listed records whose four bytes are in another record: {len(with_bytes)}, {len(real)} of them outside land and navmesh data')
    by = {}
    for f in real:
        for s, g, sub, at in [x for x in pointed[f] if x[0] not in noise][:1]: by[(listed[f], s, sub)] = by.get((listed[f], s, sub), []) + [(f, g, at)]
    for (a, s, sub), v in sorted(by.items(), key=lambda kv: -len(kv[1]))[:int(os.environ.get('SHOW', '12'))]:
        print(f'      {len(v):>5} {a} in a {s}, subrecord {sub}, e.g. {v[0][0] & 0xFFFFFF:06X} in {v[0][1]:08X} at byte {v[0][2]}')
    for n in notes[:3]: print('   note:', str(n)[:300])

if game in TEMPLATES: template_check()
else: print('npc-template: the game has no NPC templates, so there is no such query')
unused_check()
print('RESULT', 'ok' if bad == 0 else f'{bad} difference(s)')
sys.exit(0 if bad == 0 else 1)
