# Compares two all-values.py folders: which types differ, how many records, and the first differing paths.
# python -I build/all-values-diff.py <folder a> <folder b> [examples per type]
import sys,gzip,json,os,collections
A,B=sys.argv[1],sys.argv[2]; EX=int(sys.argv[3]) if len(sys.argv)>3 else 3
def sums(p): return {l.split('\t')[0]:l.rstrip('\n').split('\t')[1:] for l in open(p+'/sums.tsv',encoding='utf-8')}
def load(p,t):
    f=f'{p}/{t}.gz'
    if not os.path.exists(f): return {}
    d={}
    for l in gzip.open(f,'rt',encoding='utf-8'):
        k,_,v=l.rstrip('\n').partition('\t'); d[k if k!='NOTE' else 'NOTE '+v[:80]]=v
    return d
def walk(x,y,path,out):
    if type(x)!=type(y): out.append((path,x,y)); return
    if isinstance(x,dict):
        for k in sorted(set(x)|set(y)):
            if k not in x: out.append((path+'.'+k,'(absent)',y[k]))
            elif k not in y: out.append((path+'.'+k,x[k],'(absent)'))
            else: walk(x[k],y[k],path+'.'+k,out)
    elif isinstance(x,list):
        if len(x)!=len(y): out.append((path+'[count]',len(x),len(y))); return
        for i,(p,q) in enumerate(zip(x,y)): walk(p,q,path+'[]',out)
    elif x!=y: out.append((path,x,y))
sa,sb=sums(A),sums(B); same=0; kinds=collections.Counter(); ex={}
for t in sorted(set(sa)|set(sb)):
    if sa.get(t)==sb.get(t): same+=1; continue
    da,db=load(A,t),load(B,t); n=0
    for k in sorted(set(da)|set(db)):
        if da.get(k)==db.get(k): continue
        n+=1; out=[]
        if k not in da or k not in db or k.startswith('NOTE'): out=[('(record)', 'present' if k in da else 'absent', 'present' if k in db else 'absent')]
        else:
            try: walk(json.loads(da[k]),json.loads(db[k]),'',out)
            except Exception: out=[('(text)',da[k][:60],db[k][:60])]
        for p,x,y in out:
            kinds[(t,p)]+=1; ex.setdefault((t,p),[])
            if len(ex[(t,p)])<EX: ex[(t,p)].append(f'{k}: {str(x)[:70]} -> {str(y)[:70]}')
    print(f'{t}: {n} records differ ({sa.get(t,["-"])[0]} / {sb.get(t,["-"])[0]} rows)')
print(f'{same} types the same, {len(set(sa)|set(sb))-same} differ')
for (t,p),n in sorted(kinds.items(),key=lambda z:(-z[1],z[0])):
    print(f'{n:8d}  {t}{p}'); [print('            ',e) for e in ex[(t,p)]]
