# python -I build/layout-sweep.py <Game> <plugin> --home <existing folder> [--only T,T] [--skip T,T] [--layouts <file>]
#   (--layouts: another layout file, as Starfield's, which is Mutagen's own Layouts/HandReadLayouts.xml)
#
# Runs build/layout-check.py for every record type the game's hand-read layouts lay out (each <Record object=...> of
# BethAgent.SchemaGen/inputs/<game>/HandReadLayouts.xml) and each of its list views the layout names, on one plugin, and
# prints only what is left: a column that differs from Mutagen, or records that still went through Mutagen.
import os, re, subprocess, sys, xml.etree.ElementTree as ET
def arg(name, default=None):
    if name in sys.argv:
        i = sys.argv.index(name); v = sys.argv[i + 1]; del sys.argv[i:i + 2]; return v
    return default
home = arg('--home'); only = arg('--only'); skip = set((arg('--skip') or '').split(',')); layouts = arg('--layouts')
game, plugin = sys.argv[1], sys.argv[2]
tree = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
root = ET.parse(layouts or os.path.join(tree, 'BethAgent.SchemaGen', 'inputs', game.lower(), 'HandReadLayouts.xml')).getroot()
types = [r.get('object') for r in root.findall('Record') if r.get('object') and r.get('sig') != 'TES4']
types = list(dict.fromkeys(types))
if only: types = [t for t in types if t in only.split(',')]
tot = [0, 0, 0]
for t in types:
    if t in skip: continue
    views = [t]
    rec = [r for r in root.findall('Record') if r.get('object') == t]
    def lists(e, path, out, depth=0):
        for c in e:
            f = c.get('field')
            if c.tag == 'Use' and depth < 6:
                d = [x for x in root.findall('Define') if x.get('name') == c.get('name')]
                if d: lists(d[0], path, out, depth + 1)
            elif c.tag in ('Segments', 'SubRepeat', 'Repeat') and f and f != '.': out.append((path + [f]))
            elif c.tag in ('Sub', 'Object') and f and f != '.': lists(c, path + f.split('.'), out, depth)
            elif c.tag in ('Sub', 'Object', 'Switch', 'Case', 'Default', 'IfMore', 'AnyOrder', 'Versioning'): lists(c, path, out, depth)
    out = []
    for r in rec: lists(r, [], out)
    for l in out:
        v = t + '_' + '_'.join(l)
        if v not in views: views.append(v)
    for v in views:
        r = subprocess.run([sys.executable, '-I', os.path.join(tree, 'build', 'layout-check.py'), game, v, plugin, '--home', home], capture_output=True, text=True, encoding='utf-8')
        lines = [l for l in r.stdout.splitlines() if l.startswith('TOTAL')]
        if not lines:
            msg = (r.stdout + r.stderr).strip().splitlines()
            print(f'-- {v}: no result: {msg[-1][:160] if msg else ""}'); continue
        for l in lines:
            m = re.search(r'(\d+) records .*?(\d+) equal, (\d+) different, (\d+) through Mutagen', l)
            if not m: continue
            n, eq, diff, via = int(m.group(1)), int(m.group(2)), int(m.group(3)), int(m.group(4))
            tot[0] += n; tot[1] += diff; tot[2] += via
            if diff or via or 'NO' in l.split('bytes:')[-1]: print(l[6:200])
        sys.stdout.flush()
print(f'SWEEP {game} {plugin}: {tot[0]} values, {tot[1]} different, {tot[2]} through Mutagen')
