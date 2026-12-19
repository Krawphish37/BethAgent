# Whole-number fields whose values are decimals, and decimal fields whose values are whole numbers, in a game's own files.
# A round trip can't see a value read at the wrong place: the bytes go back the same. This can.
# python -I build/number-search.py <Game> <plugins>     (the game's pack must be built, in out\packs\<game>)
# The last line says how many fields were asked. A field not asked was not checked: exit code 1 when there are any.
import os,sqlite3,subprocess,sys,json,re
S='C:/Program Files (x86)/Steam/steamapps/common/'
for n,d in (('SKYRIM','Skyrim Special Edition'),('STARFIELD','Starfield'),('FALLOUT4','Fallout 4'),('FALLOUT3','Fallout 3 goty'),('FALLOUTNV','Fallout New Vegas'),('OBLIVION','Oblivion')):
    os.environ.setdefault('BETHAGENT_DATA_'+n,(S+d+'/Data').replace('/','\\'))
g=sys.argv[1]; pk='C:/mtg/bethagent/out/packs/'+g.lower()
c=sqlite3.connect(f'file:{pk}/schema.db?mode=ro',uri=True)
cols=[r[1] for r in c.execute("pragma table_info(Fields)")]
rows=c.execute("SELECT Type,Path,Kind FROM Fields").fetchall()
types={r[0] for r in c.execute("SELECT Type FROM RecordTypes")}
# Records held in another (a cell's landscape): their fields are asked under their own type
held={(t,re.sub(r'\{[^}]*\}','',p)) for t,p,o in c.execute("SELECT Type,Path,RefObject FROM Fields WHERE RefObject IS NOT NULL") if o in types}
def inheld(t,p):
    s=re.sub(r'\[\*\]','',p).split('.')
    return any((t,h) in heldpaths for h in ('.'.join(s[:i]) for i in range(1,len(s))))
heldpaths={(t,re.sub(r'\[\*\]','',p)) for t,p in held}
want={}
for t,p,k in rows:
    if t not in types or k not in('Int32','UInt32','Float'): continue
    if '#' in p: continue
    p=re.sub(r'\{[^}]*\}','',p)
    if p.count('[*]')>1 or ('[*]' in p and '[*].' not in p): continue
    if (p,k) in want.get(t,[]): continue
    if inheld(t,p): continue
    want.setdefault(t,[]).append((p,k))
def run(sql):
    r=subprocess.run([pk+'/BethAgent.Pack.exe','query',sql,'--plugins',sys.argv[2],'--rows','400','--json','--allow-heavy'],capture_output=True,text=True,encoding='utf-8')
    try: return json.loads(r.stdout)
    except Exception: return {'err':(r.stdout+r.stderr)[:300]}
first=run('SELECT count(*) FROM Forms;')
if not (first.get('data') or {}).get('rows'): sys.exit(f'{g}: the pack cannot read {sys.argv[2]}, so nothing was checked: {str(first)[:400]}')
bad=asked=skipped=0
# A big game in parts, side by side: PART=2/6 takes every sixth record type, starting at the third
todo=sorted(want.items())
if os.environ.get('PART'):
    pi,pn=map(int,os.environ['PART'].split('/')); todo=[x for j,x in enumerate(todo) if j%pn==pi]
for t,fs in todo:
    groups={}
    for p,k in fs:
        n=p.count('[*]')
        if n>1 or p.endswith('[*]'): continue
        if n==0: groups.setdefault(t,[]).append((p.replace('.','_'),k,p))
        else:
            a,b=p.split('[*].',1); groups.setdefault(t+'_'+a.replace('.','_'),[]).append((b.replace('.','_'),k,p))
    for view,cs in groups.items():
        def ask(part):
            global bad,asked,skipped
            sel=[]
            for j,(col,k,p) in enumerate(part):
                if k=='Float': sel.append(f"sum((typeof(\"{col}\")<>'text' AND \"{col}\"<>0 AND abs(\"{col}\")<1e-30) OR \"{col}\" LIKE 'NaN:%')||'/'||sum(\"{col}\"<>0) AS c{j}")  # text is a link or a string of another kind of the same field: not a number to judge
                else: sel.append(f"sum((\"{col}\" BETWEEN 931135488 AND 1300234240) OR (\"{col}\" BETWEEN 3078619136 AND 3447717888) OR (\"{col}\" BETWEEN -1216348160 AND -847249408))||'/'||sum(\"{col}\"<>0) AS c{j}")
            d=run(f'SELECT {", ".join(sel)} FROM {view};')
            row=(d.get('data') or {}).get('rows') or []
            if not row:
                if len(part)>1:
                    for one in part: ask([one])
                else:
                    skipped+=1; print('  not asked:',t+'.'+part[0][2],'|',str((d.get('error') or {}).get('message') or d)[:160],flush=True)
                return
            asked+=len(part)
            for j,v in enumerate(row[0]):
                if not v: continue
                a,b=map(int,v.split('/'))
                if a>0 and a*5>=b: print(f'{t}.{part[j][2]}  {part[j][1]}  {a} of {b} look like the other kind',flush=True); bad+=1
        for i in range(0,len(cs),12): ask(cs[i:i+12])
print(f'{g} done: {bad} findings; {asked} fields asked, {skipped} not asked')
sys.exit(1 if skipped else 0)
