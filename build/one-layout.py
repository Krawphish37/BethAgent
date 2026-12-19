# Lays out "one program for every game" from what is already built:
#   out\one\bin\            BethAgent.exe (engine, reader and agent server: "BethAgent.exe mcp"), and every library the
#                           games share, once. With SELF set: .NET itself too, so the PC needs no .NET installed.
#   out\one\packs\<game>\   what is built for that game only: BethAgent.Pack.dll and the record code, schema.db, queries
# python -I build/one-layout.py <Game> [<Game> ...]
# A shared library that differs between two games' builds stops the layout: one program can hold one copy.
import hashlib, json, os, shutil, sys
ROOT = 'C:/mtg/bethagent'
OUT = ROOT + '/out/one'
games = sys.argv[1:]
if not games: sys.exit('give the games')
OWN = ('BethAgent.Pack.', 'BethAgent.Index.', 'BethAgent.Records.', 'BethAgent.Query.', 'BethAgent.Compare.', 'BethAgent.Reports.', 'schemagen.')
def digest(p):
    h = hashlib.sha1()
    with open(p, 'rb') as f:
        for b in iter(lambda: f.read(1 << 20), b''): h.update(b)
    return h.hexdigest()
def files(top):
    for d, _, fs in os.walk(top):
        for f in fs:
            full = os.path.join(d, f)
            yield os.path.relpath(full, top).replace('\\', '/'), full
def skip(rel):
    low = rel.lower()
    if low.endswith('.pdb'): return True
    if low.startswith('runtimes/') and not low.startswith('runtimes/win-x64/'): return True
    if low.startswith('win-x64/'): return True                       # a second copy of the program some builds leave
    return False
new = OUT + '.new'
shutil.rmtree(new, ignore_errors=True)
os.makedirs(new + '/bin'); os.makedirs(new + '/packs')
# the engine (the agent server is a mode of it)
SELF = os.environ.get('SELF')
engine = ROOT + ('/BethAgent/bin/self' if SELF else '/BethAgent/bin/Release/net10.0')
if not os.path.exists(engine + '/BethAgent.exe'): sys.exit(f'the engine is not built: {engine}')
for rel, full in files(engine):
    if skip(rel): continue
    dst = new + '/bin/' + rel
    os.makedirs(os.path.dirname(dst), exist_ok=True); shutil.copy2(full, dst)
# .NET's own files (with SELF they lie in bin): a game's build may carry a newer copy of one as a package. The program
# runs on its own, so the game's copy is left out, not an error.
dotnet = set()
if SELF:
    deps = json.load(open(engine + '/BethAgent.deps.json', encoding='utf-8-sig'))
    for lib, body in deps['targets'][next(iter(deps['targets']))].items():
        if lib.startswith('runtimepack.'):
            dotnet.update(body.get('runtime', {})); dotnet.update(body.get('native', {}))
shared = {}      # rel -> (digest, game)
clash = []
sizes = {}
for g in games:
    src = f'{ROOT}/BethAgent.Pack/bin/{g}/Release/net10.0'
    if not os.path.exists(src + '/BethAgent.Pack.dll'): sys.exit(f'{g} is not built: {src}')
    dst = f'{new}/packs/{g.lower()}'
    os.makedirs(dst)
    own = 0
    for rel, full in files(src):
        if skip(rel): continue
        name = rel.split('/')[-1]
        if rel.startswith('queries/') or name == 'schema.db' or (name.startswith(OWN) and name.endswith('.dll')):
            os.makedirs(os.path.dirname(f'{dst}/{rel}'), exist_ok=True); shutil.copy2(full, f'{dst}/{rel}'); own += os.path.getsize(full)
            continue
        # the pack's own start files and the engine's library are not carried: BethAgent.exe is the program
        if name.startswith(OWN) or name.startswith('BethAgent.Host.') or name == 'pack.json': continue
        if rel in dotnet: continue
        d = digest(full)
        target = new + '/bin/' + rel
        if os.path.exists(target):
            had = shared.get(rel, (digest(target), 'the engine'))
            if had[0] != d: clash.append(f'{rel}: {g} differs from {had[1]}')
            continue
        os.makedirs(os.path.dirname(target), exist_ok=True); shutil.copy2(full, target); shared[rel] = (d, g)
    pack = json.load(open(src + '/pack.json', encoding='utf-8-sig'))
    pack['program'] = 'BethAgent.Pack.dll'
    json.dump(pack, open(dst + '/pack.json', 'w', encoding='utf-8'))
    sizes[g] = own
if clash:
    print('Shared libraries that differ between games (one program can hold one copy):'); print('\n'.join('  ' + c for c in clash)); sys.exit(1)
open(new + '/bethagent.home', 'w').write("BethAgent's home folder (laid out by build\\one-layout.py).\n")
open(new + '/beth.cmd', 'w', newline='').write('@echo off\r\n"%~dp0bin\\BethAgent.exe" %*\r\n')
# The old folder goes only when nothing runs from it: a service started from it holds its libraries, and a folder that is
# half removed is worse than the old one
if os.path.isdir(OUT):
    old = OUT + '.old'
    shutil.rmtree(old, ignore_errors=True)
    try: os.rename(OUT, old)
    except OSError:
        print(f'{OUT} is in use (a BethAgent service or agent server started from it is running). Stop it (BethAgent.exe service stop), then run this again. The new layout is in {new}.'); sys.exit(1)
    shutil.rmtree(old, ignore_errors=True)
os.rename(new, OUT)
total = sum(os.path.getsize(f) for _, f in files(OUT))
binsize = sum(os.path.getsize(f) for _, f in files(OUT + '/bin'))
print(f'one program{" with .NET inside" if SELF else ""}: {OUT} ({total / 1e6:.0f} MB: shared {binsize / 1e6:.0f} MB; ' + ', '.join(f'{g} {s / 1e6:.0f} MB' for g, s in sizes.items()) + ')')
