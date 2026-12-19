# python -I build/fast-vs-mutagen.py     (the packs of Fallout 4, Fallout 3 and New Vegas must be built; add a go(...) line for another type)
# Plain number fields of old-version records: the fast reader's values against Mutagen's own (record --view json).
import os,sqlite3,subprocess,sys,json
S='C:/Program Files (x86)/Steam/steamapps/common/'
D={'Fallout4':'Fallout 4','Fallout3':'Fallout 3 goty','FalloutNV':'Fallout New Vegas'}
def go(g,t,plugin,below):
    os.environ['BETHAGENT_DATA_'+g.upper()]=(S+D[g]+'/Data').replace('/','\\')
    pk=f'C:/mtg/bethagent/out/packs/{g.lower()}'
    def run(*a): return json.loads(subprocess.run([pk+'/BethAgent.Pack.exe',*a],capture_output=True,text=True,encoding='utf-8').stdout)
    c=sqlite3.connect(f'file:{pk}/schema.db?mode=ro',uri=True)
    f=[r[0] for r in c.execute("SELECT Path FROM Fields WHERE Type=? AND Kind IN ('Float','Int32','UInt32','Int16','UInt16','Int8','UInt8') AND Path NOT LIKE '%[%' AND Path NOT LIKE '%{%' AND Path NOT LIKE '%#%' AND Path NOT LIKE '%.%'",(t,))]
    d=run('query','SELECT FormKey,FormVersion,'+','.join(f'"{x}"' for x in f)+f' FROM {t} WHERE FormVersion<{below};','--plugins',plugin,'--rows','400','--max-chars','3000000','--json','--allow-heavy')
    rows=d['data']['rows']; same=bad=0; seen=set()
    for r in rows:
        j=run('record',r[0],'--plugin',plugin,'--view','json','--json')
        txt=j.get('answer') or json.dumps(j.get('data'))
        i=txt.find('{'); o,_=json.JSONDecoder().raw_decode(txt[i:]); 
        if not seen: seen.update(o)
        for x,v in zip(f,r[2:]):
            if x not in o or isinstance(o[x],(dict,list,str)) : 
                if v in (0,None): continue
                if x not in o: bad+=1; print('  ',g,t,r[0],x,'fast',v,'Mutagen: left out'); 
                continue
            if abs(float(v or 0)-float(o[x]))<=1e-4*max(1,abs(float(o[x]))): same+=1
            else: bad+=1; print('  ',g,t,r[0],'v',r[1],x,'fast',v,'Mutagen',o[x])
    print(g,t,len(rows),'old records |',same,'values equal,',bad,'different')
go('Fallout4','EffectShader','Fallout4.esm',106); go('Fallout4','Explosion','Fallout4.esm',112)
go('Fallout3','ImageSpace','Fallout3.esm',99); go('FalloutNV','ImageSpace','FalloutNV.esm',99)
