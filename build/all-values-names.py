# Two all-values.py folders whose field NAMES differ (a Mutagen with other names): are the VALUES the same?
# python -I build/all-values-names.py <folder a> <folder b> [examples]
# Per record, the values under paths that differ are compared as a bag, whatever the paths are called. A record whose
# two bags are equal differs by names only. For the rest, what is left over on each side is listed by path.
import sys,gzip,json,os,collections
A,B=sys.argv[1],sys.argv[2]; EX=int(sys.argv[3]) if len(sys.argv)>3 else 2
def sums(p): return {l.split('\t')[0]:l.rstrip('\n').split('\t')[1:] for l in open(p+'/sums.tsv',encoding='utf-8')}
def load(p,t):
    f=f'{p}/{t}.gz'
    if not os.path.exists(f): return {}
    d={}
    for l in gzip.open(f,'rt',encoding='utf-8'):
        k,_,v=l.rstrip('\n').partition('\t'); d[k]=v
    return d
def leaves(x,path,out):
    if isinstance(x,dict):
        for k,v in x.items():
            if k=='MutagenObjectType': continue
            leaves(v,path+'.'+k,out)
    elif isinstance(x,list):
        for v in x: leaves(v,path+'[]',out)
    else: out.append((path,json.dumps(x,sort_keys=True)))
sa,sb=sums(A),sums(B)
pair={}
for t in sa:
    if t in sb: pair[t]=t
onlya=sorted(set(sa)-set(sb)); onlyb=sorted(set(sb)-set(sa))
for x in onlya:           # a renamed type: paired by row count and order
    for y in onlyb:
        if sa[x][0]==sb[y][0] and y not in pair.values(): pair[x]=y; break
names=vals=same=0; left=collections.Counter(); ex={}
for t,u in sorted(pair.items()):
    if t==u and sa[t]==sb[u]: continue
    da,db=load(A,t),load(B,u); print(t,len(da),file=sys.stderr,flush=True)
    for k in sorted(set(da)|set(db)):
        if k.startswith('NOTE'): continue
        if da.get(k)==db.get(k): same+=1; continue
        if k not in da or k not in db: vals+=1; left[(t,'(record only on one side)','')]+=1; continue
        la,lb=[],[]
        leaves(json.loads(da[k]),'',la); leaves(json.loads(db[k]),'',lb)
        ca=collections.Counter(la); cb=collections.Counter(lb)
        ra=list((ca-cb).elements()); rb=list((cb-ca).elements())     # paths+values that are not on the other side as they are
        va=collections.Counter(v for _,v in ra); vb=collections.Counter(v for _,v in rb)
        if va==vb: names+=1; continue
        vals+=1
        oa=va-vb; ob=vb-va
        xa=[(p,v) for p,v in ra if oa[v]>0]; xb=[(p,v) for p,v in rb if ob[v]>0]
        key=(t,' | '.join(sorted(set(p for p,_ in xa)))[:150],' | '.join(sorted(set(p for p,_ in xb)))[:150])
        left[key]+=1
        if len(ex.setdefault(key,[]))<EX: ex[key].append(f'{k}: {[v[:40] for _,v in xa][:4]} -> {[v[:40] for _,v in xb][:4]}')
print(f'records that differ: {names+vals:,}; by names only (same values under other names): {names:,}; with values that differ: {vals:,}; identical records in differing types: {same:,}')
for (t,pa,pb),n in sorted(left.items(),key=lambda z:(-z[1],z[0])):
    print(f'{n:>7}  {t}: [{pa}] -> [{pb}]')
    for e in ex.get((t,pa,pb),[]): print('           '+e[:230])
