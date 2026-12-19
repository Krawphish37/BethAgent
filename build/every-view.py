# Asks every record type and every list of a game's built pack for its number of rows: a list that can't be read shows here.
# It also lists the records a type's table leaves out because Mutagen could not read them (a note of the answer).
# python -I build/every-view.py <Game> <plugin>     (exit code 1 when any fails or any record is left out)
import os,re,sqlite3,subprocess,sys,json
S='C:/Program Files (x86)/Steam/steamapps/common/'
for n,d in (('SKYRIM','Skyrim Special Edition'),('STARFIELD','Starfield'),('FALLOUT4','Fallout 4'),('FALLOUT3','Fallout 3 goty'),('FALLOUTNV','Fallout New Vegas'),('OBLIVION','Oblivion')):
    os.environ.setdefault('BETHAGENT_DATA_'+n,(S+d+'/Data').replace('/','\\'))
g=sys.argv[1]; pk='C:/mtg/bethagent/out/packs/'+g.lower()
c=sqlite3.connect(f'file:{pk}/schema.db?mode=ro',uri=True)
types={r[0] for r in c.execute('SELECT Type FROM RecordTypes')}
rows=c.execute('SELECT Type,Path,RefObject FROM Fields').fetchall()
clean=lambda p: re.sub(r'\{[^}]*\}','',p)
held={(t,clean(p).replace('[*]','')) for t,p,o in rows if o in types}
views={}
for t in sorted(types): views[t]=t
for t,p,o in rows:
    p=clean(p)
    if t not in types or '#' in p or p.count('[*]')!=1: continue
    a=p.split('[*]')[0]; s=a.split('.')
    if (t,a) in {('Cell','Persistent'),('Cell','Temporary'),('Cell','VisibleWhenDistant'),('Worldspace','SubCells')}: continue   # records of their own, asked as such
    if any((t,'.'.join(s[:i])) in held for i in range(1,len(s)+1)): continue
    views[t+'_'+a.replace('.','_')]=t
def run(vs):
    sql=' UNION ALL '.join(f"SELECT '{v}', count(*) FROM {v}" for v in vs)+';'
    r=subprocess.run([pk+'/BethAgent.Pack.exe','query',sql,'--plugins',sys.argv[2],'--rows','400','--json','--allow-heavy'],capture_output=True,text=True,encoding='utf-8')
    try: d=json.loads(r.stdout)
    except Exception: d={'err':(r.stdout+r.stderr)[:400]}
    x=(d.get('data') or {}).get('rows')
    for n in d.get('notes') or []:
        if "couldn't be read" in str(n): unread.add(str(n)[:300])
    return x,str((d.get('error') or {}).get('message') or d.get('err') or d)[:260]
unread=set()
x,e=run(['Forms'])
if not x: sys.exit(f'{g}: the pack cannot read {sys.argv[2]}, so nothing was checked: {e}')
ok=bad=full=0; names=list(views)
def ask(vs):
    global ok,bad,full
    x,e=run(vs)
    if x: ok+=len(vs); full+=sum(1 for r in x if r[1]); return
    if len(vs)==1: bad+=1; print('  fails:',vs[0],'|',e,flush=True); return
    h=len(vs)//2; ask(vs[:h]); ask(vs[h:])
for i in range(0,len(names),12): ask(names[i:i+12])
for n in sorted(unread): print('  not read:',n,flush=True)
print(f'{g} done: {ok} record types and lists answer ({full} hold something), {bad} fail, {len(unread)} with records Mutagen could not read')
sys.exit(1 if bad or unread else 0)
