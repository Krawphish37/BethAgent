# python -I dict-check.py <pack exe> <home> <plugin> <View> <Type> <json path> [value column or "-"]
# A dictionary list view from the bytes against the same list read from the record's JSON (Mutagen): for each key and
# place, the number of entries and a sum of the values weighted by the record's FormKey. A number column only (Value,
# or a named number field of the entry); "-" compares keys and places alone. The home's scratch tables are removed first.
import json, os, subprocess, sys
exe, home, plugin, view, typ, path = sys.argv[1:7]
col = sys.argv[7] if len(sys.argv) > 7 else 'Value'
env = dict(os.environ, BETHAGENT_HOME=home)
def q(sql):
    r = subprocess.run([exe, 'query', sql, '--plugins', plugin, '--format', 'json', '--rows', '100000', '--max-chars', '20000000'], capture_output=True, text=True, encoding='utf-8', env=env, stdin=subprocess.DEVNULL)
    d = json.loads(r.stdout)
    return d, (d.get('cost') or {}).get('read')
import glob
for f in glob.glob(os.path.join(home, 'scratch', 'query', '*.db*')): os.remove(f)
W = "(unicode(substr({fk},6,1)) + unicode(substr({fk},5,1))*7 + unicode(substr({fk},4,1))*31 + unicode(substr({fk},3,1))*131 + unicode(substr({fk},2,1))*521)"
va = '1' if col == '-' else f"coalesce({col}, -7)"
vb = '1' if col == '-' else ("coalesce(json_extract(e.value, '$.Value'), -7)" if col == 'Value' else f"coalesce(json_extract(e.value, '$.Value.{col}'), -7)")
a, ca = q(f"select Key, Idx, count(*) n, sum(({va}) * {W.format(fk='FormKey')}) s from {view} group by Key, Idx order by Idx, Key;")
b, cb = q(f"select json_extract(e.value, '$.Key') Key, e.key Idx, count(*) n, sum(({vb}) * {W.format(fk='t.FormKey')}) s from {typ} t, json_each(t.Json, '$.{path}') e group by 1, 2 order by 2, 1;")
def rows(d):
    if d.get('data') and 'rows' in d['data']: return d['data']['rows']
    raise SystemExit('no rows: ' + str(d.get('error') or d.get('answer'))[:400])
ra, rb = rows(a), rows(b)
norm = lambda r: tuple(str(x) for x in (r.values() if isinstance(r, dict) else r))
sa, sb = [norm(r) for r in ra], [norm(r) for r in rb]
print(f'{view}.{col}: bytes {sum(int(r[2]) for r in ra)} entries in {len(sa)} keys, Mutagen {sum(int(r[2]) for r in rb)} in {len(sb)}, equal per key and place (count, weighted sum): {sa == sb}')
if sa != sb:
    da = set(sa) - set(sb); db = set(sb) - set(sa)
    print('  only bytes:', list(da)[:3]); print('  only Mutagen:', list(db)[:3])
print('  ', str(ca)[:230])
