# Writes every record of every type of one plugin, as the pack's Json column gives it, to a folder: one gzip file a
# type and sums.tsv (type, rows, sha1). Two packs' folders are then compared with all-values-diff.py.
# python -I build/all-values.py <Game> <plugin name or path> <out folder> [--pack <pack folder>] [--skip Type,Type]
import os,sys,json,gzip,hashlib,sqlite3,subprocess
S='C:/Program Files (x86)/Steam/steamapps/common/'
for n,d in (('SKYRIM','Skyrim Special Edition'),('STARFIELD','Starfield'),('FALLOUT4','Fallout 4'),('FALLOUT3','Fallout 3 goty'),('FALLOUTNV','Fallout New Vegas'),('OBLIVION','Oblivion')):
    os.environ.setdefault('BETHAGENT_DATA_'+n,(S+d+'/Data').replace('/','\\'))
a=sys.argv[1:]; g,plugin,out=a[0],a[1],a[2]
opt=lambda k,d: a[a.index(k)+1] if k in a else d
pk=opt('--pack','C:/mtg/bethagent/out/packs/'+g.lower()); skip=set(filter(None,opt('--skip','').split(',')))
os.makedirs(out,exist_ok=True)
c=sqlite3.connect(f'file:{pk}/schema.db?mode=ro',uri=True)
types=sorted(r[0] for r in c.execute('SELECT Type FROM RecordTypes'))
tot=0; bad=0
with open(out+'/sums.tsv','w',encoding='utf-8',newline='\n') as sums:
    for t in types:
        if t in skip: continue
        rows=[]; cur=None; d={}
        while True:
            r=subprocess.run([pk+'/BethAgent.Pack.exe','query',f'select FormKey, Json from {t} order by FormKey;','--plugins',plugin,'--rows','100000','--max-chars','2000000000','--json','--allow-heavy']+(['--cursor',cur] if cur else []),capture_output=True,text=True,encoding='utf-8')
            try: d=json.loads(r.stdout)
            except Exception: d={'error':{'message':(r.stdout+r.stderr)[:300]}}
            x=(d.get('data') or {}).get('rows')
            if x is None: rows=None; break
            rows+=x; cur=(d.get('more') or {}).get('cursor')
            if not cur: break
        if rows is None:
            bad+=1; sums.write(f"{t}\tERROR\t{str((d.get('error') or {}).get('message'))[:200]}\n"); print('  fails:',t,str(d.get('error'))[:200],flush=True); continue
        notes=[str(n) for n in d.get('notes') or [] if "couldn't be read" in str(n) or 'left out' in str(n)]
        body='\n'.join(f'{k}\t{v}' for k,v in rows)+'\n'+''.join('NOTE\t'+n+'\n' for n in notes)
        if rows or notes:
            with gzip.open(f'{out}/{t}.gz','wt',encoding='utf-8',newline='\n',compresslevel=5) as f: f.write(body)
        tot+=len(rows); sums.write(f"{t}\t{len(rows)}\t{hashlib.sha1(body.encode('utf-8')).hexdigest()}\n")
print(f'{g} {os.path.basename(plugin)}: {tot} records of {len(types)-len(skip)} types written to {out}; {bad} failed')
sys.exit(1 if bad else 0)
