# python -I build/ab-tables.py <pack exe A> <pack exe B> <home A> <home B> <plugin> [--types A,B] [--show N]
#
# Before and after a reader change: for every record type the plugin holds, reads every column but Json with two builds
# of a game's pack and compares the rows and the route. Json is left out on purpose: that column can only come from
# Mutagen's record (UnknownSubrecords and its Source likewise), so a read that asks for it goes through Mutagen whole and says nothing about the byte readers
# ("select *" compares Mutagen with Mutagen). The query scratch of each home is emptied before every read, so nothing
# is reused. Of a type's columns, those build B reads from the bytes are compared (found by halving the set); the
# others are counted. The homes must exist and differ. Set BETHAGENT_DATA_<GAME> when the game's Data isn't found by itself.
# Prints one line per type that differs (rows, or the read line of [cost] apart from its times), then totals: types the
# same, and of those how many came from the records' own bytes with no record through Mutagen.
import glob, hashlib, json, os, re, subprocess, sys

def arg(name, default=None):
    if name in sys.argv:
        i = sys.argv.index(name); v = sys.argv[i + 1]; del sys.argv[i:i + 2]; return v
    return default

only = arg('--types'); show = int(arg('--show', '3'))
if len(sys.argv) < 6: print(open(__file__).read().split('\nimport')[0]); sys.exit(2)
A, B, HA, HB, plugin = sys.argv[1:6]
for h in (HA, HB):
    if not os.path.isdir(h): print('no such home:', h); sys.exit(2)

def run(exe, home, sql, fmt_json=False, rows='100000'):
    for f in glob.glob(os.path.join(home, 'scratch', 'query', '*.db*')):
        try: os.remove(f)
        except OSError: pass
    e = dict(os.environ); e['BETHAGENT_HOME'] = home
    a = [exe, 'query', sql, '--plugins', plugin, '--rows', rows, '--max-chars', '900000000'] + (['--format', 'json'] if fmt_json else [])
    return subprocess.run(a, capture_output=True, text=True, encoding='utf-8', errors='replace', env=e, stdin=subprocess.DEVNULL).stdout

def route(text):
    cost = next((l for l in text.split('\n') if l.startswith('[cost]')), '')
    read = cost.split(';', 1)[1] if ';' in cost else cost
    read = re.sub(r' in [\d.,]+ (ms|s)\b', '', read)          # times
    return re.sub(r'\s+', ' ', read).strip()

d = json.loads(run(B, HB, 'select Type, count(*) n from Records group by 1 order by 1;', True, '5000'))
types = [r[0] for r in d['data']['rows'] if r[1]]
if only: types = only.split(',')   # any view, a list view too
same = bytes_all = via_some = not_bytes = 0; differ = []; left_out = asked = 0
for t in types:
    try: cols = json.loads(run(B, HB, f'select * from "{t}" limit 1;', True, '1'))['data']['columns']
    except Exception: print(f'{t}: no column list'); differ.append(t); continue
    cols = [c for c in cols if c not in ('Json', 'UnknownSubrecords', 'UnknownSubrecordsSource')]   # only Mutagen's record has these
    # The columns the byte readers take (build B's): one column the bytes can't say sends the whole read through
    # Mutagen, so the set is halved until each part reads from the bytes; the rest are counted and left out
    def sel(cs): return 'select ' + ', '.join('"' + c + '"' for c in dict.fromkeys(['FormKey'] + cs)) + f' from "{t}";'
    def taken(cs):
        if not cs: return []
        if 'own bytes' in route(run(B, HB, sel(cs), rows='1')): return cs
        if len(cs) == 1: return []
        return taken(cs[:len(cs) // 2]) + taken(cs[len(cs) // 2:])
    fixed = ('FormKey', 'EditorID', 'Plugin', 'IsOverride')
    allc = len(cols); cols = [c for c in fixed if c in cols] + taken([c for c in cols if c not in fixed])
    left_out += allc - len(cols); asked += len(cols)
    sql = sel(cols)
    ra, rb = run(A, HA, sql), run(B, HB, sql)
    ba = [l for l in ra.split('\n') if l.startswith('|')]; bb = [l for l in rb.split('\n') if l.startswith('|')]
    ea = next((l for l in ra.split('\n') if l.startswith('Error')), ''); eb = next((l for l in rb.split('\n') if l.startswith('Error')), '')
    ka, kb = route(ra), route(rb)
    if ba == bb and ka == kb and not ea and not eb and len(bb) > 2:
        same += 1
        if 'own bytes' not in kb: not_bytes += 1
        elif 'through Mutagen' in kb: via_some += 1
        else: bytes_all += 1
        continue
    differ.append(t)
    if len(bb) <= 2: print('    B said: ' + ' / '.join(l[:200] for l in rb.split('\n') if l and not l.startswith('|'))[:700])
    print(f'{t}: rows {"same" if ba == bb else "DIFFERENT"} ({len(ba) - 2} / {len(bb) - 2}) {ea[:150]} {eb[:150]}')
    if ka != kb: print(f'    A: {ka[:300]}\n    B: {kb[:300]}')
    if ba != bb:
        n = 0
        for x, y in zip(ba, bb):
            if x != y and n < show:
                n += 1; cx, cy = x.split(' | '), y.split(' | ')
                where = [(cols[i] if i < len(cols) else '?', cx[i][:60], cy[i][:60]) for i in range(min(len(cx), len(cy))) if cx[i] != cy[i]][:4]
                print(f'    {cx[0][:40]}: {where}')
    sys.stdout.flush()
print(f'{plugin}: {same} of {len(types)} types the same ({bytes_all} wholly from the bytes, {via_some} from the bytes with some records through Mutagen, {not_bytes} not from the bytes); {len(differ)} differ: {", ".join(differ)}; columns compared {asked}, left out as only Mutagen can read them {left_out}')
