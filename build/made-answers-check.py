#!/usr/bin/env python
"""Questions to an installed BethAgent over small made Data folders (Skyrim, New Vegas for its sound records and Update.bsa,
Fallout 4 for a holotape's movie): what check, compare, archive, assets, materials, scripts, sources, refs and changes say
(GAPS S279, S282). No game is needed, and no plugin or archive of an installed one is read (its ini in My Games, where there is
one, is: the archive order asked for here is the one every copy of it has).

    python -I build/made-answers-check.py <BethAgent folder>      (its bin\\BethAgent.exe, packs\\skyrim, falloutnv and fallout4 are run)

Prints PASS or FAIL for each; exit code 1 when one fails. A case whose program isn't there (Champollion, a pack) says NOT RUN
and doesn't fail."""
import _winapi, ctypes, os, re, shutil, struct, subprocess, sys, tempfile
sys.stdout.reconfigure(encoding='utf-8', errors='replace')
home = os.path.abspath(sys.argv[1]); fails = 0
work = tempfile.mkdtemp(prefix='beth-made-check-'); data = os.path.join(work, 'game', 'Data'); os.makedirs(data)
s = lambda sig, b: sig.encode() + struct.pack('<H', len(b)) + b
z = lambda t: t.encode() + b'\0'
def rec(sig, fid, subs, flags=0): d = b''.join(subs); return sig.encode() + struct.pack('<IIIIHH', len(d), flags, fid, 0, 44, 0) + d
def group(kind, label, *parts, unknown=0):
    b = b''.join(parts); label = label.encode() if isinstance(label, str) else struct.pack('<I', label)
    return b'GRUP' + struct.pack('<I4siII', 24 + len(b), label, kind, 0, unknown) + b
grp = lambda sig, *recs: group(0, sig, *recs)
def plugin(path, masters, *groups, flags=0, version=1.7):
    head = rec('TES4', 0, [s('HEDR', struct.pack('<fII', version, len(groups) * 2, 0x900)), s('CNAM', z('made')), *[x for m in masters for x in (s('MAST', z(m)), s('DATA', bytes(8)))]], flags)
    open(path, 'wb').write(head + b''.join(groups)); return path
d = lambda n: os.path.join(data, n)
key = lambda fid, name: rec('KYWD', fid, [s('EDID', z(name))])
glob = lambda fid, name, v: rec('GLOB', fid, [s('EDID', z(name)), s('FNAM', b'f'), s('FLTV', struct.pack('<f', v))])
flst = lambda fid, name, *to: rec('FLST', fid, [s('EDID', z(name)), *[s('LNAM', struct.pack('<I', t)) for t in to]])
stat = lambda fid, name, model: rec('STAT', fid, [s('EDID', z(name)), s('OBND', bytes(12)), s('MODL', z(model))])
topic = lambda fid, name: rec('DIAL', fid, [s('EDID', z(name)), s('PNAM', struct.pack('<f', 50.0)), s('DATA', bytes(4)), s('SNAM', b'CUST'), s('TIFC', struct.pack('<I', 1))])
line = lambda fid, name: rec('INFO', fid, [s('EDID', z(name)), s('ENAM', bytes(4))])
cell = lambda fid, name: rec('CELL', fid, [s('EDID', z(name)), s('DATA', struct.pack('<H', 1)), s('LTMP', bytes(4))])
placed = lambda fid, name, base: rec('REFR', fid, [s('EDID', z(name)), s('NAME', struct.pack('<I', base)), s('DATA', bytes(24))])
def cells(*pairs): return grp('CELL', group(2, 0, group(3, 0, *[x for p in pairs for x in p])))
def inside(fid, *refs, unknown=0): return group(6, fid, *([group(9, fid, *refs, unknown=unknown)] if refs else []), unknown=unknown)
wide = lambda t: struct.pack('<H', len(t)) + t.encode()
misc = lambda fid, name: rec('MISC', fid, [s('EDID', z(name)), s('OBND', bytes(12)), s('DATA', struct.pack('<If', 1, 1.0))])
# An activator whose one script holds a link in the property theItem
acti = lambda fid, name, script, to: rec('ACTI', fid, [s('EDID', z(name)), s('VMAD', struct.pack('<HHH', 5, 2, 1) + wide(script) + b'\0' + struct.pack('<H', 1) + wide('theItem') + b'\1\1' + struct.pack('<HhI', 0, -1, to)), s('OBND', bytes(12))])
def archive(folder, name, *files, version=105):
    """A BSA of Skyrim Special Edition (version 104: New Vegas): (folder, file, bytes) each, with a fourth value True for one
    that is marked as compressed (its bytes are written as they are given). Gives where each file's bytes start."""
    size = 24 if version == 105 else 16
    folders = []
    for f in files:
        if f[0] not in folders: folders.append(f[0])
    names = b''.join(z(f[1]) for fo in folders for f in files if f[0] == fo)
    tables = 36 + size * len(folders) + sum(1 + len(fo) + 1 for fo in folders) + 16 * len(files); at = tables + len(names)
    head = b'BSA\0' + struct.pack('<IIIIIIII', version, 36, 3, len(folders), len(files), sum(len(fo) + 1 for fo in folders), len(names), 0)
    records, blocks, body, starts, k = b'', b'', b'', [], 36 + size * len(folders)
    for i, fo in enumerate(folders):
        mine = [f for f in files if f[0] == fo]; block = bytes([len(fo) + 1]) + z(fo)
        for j, f in enumerate(mine): block += struct.pack('<QII', i * 1000 + j + 1, len(f[2]) | (1 << 30 if len(f) > 3 and f[3] else 0), at + len(body)); starts.append(at + len(body)); body += f[2]
        records += struct.pack('<QIIQ', i + 1, len(mine), 0, k + len(names)) if version == 105 else struct.pack('<QII', i + 1, len(mine), k + len(names)); k += len(block); blocks += block
    open(os.path.join(folder, name), 'wb').write(head + records + blocks + names + body); return starts

# ---- Skyrim's made Data folder
A, B = 'meshes\\made', 'scripts'
plugin(d('Skyrim.esm'), [],
    grp('KYWD', *[key(0x900 + i, f'madeKey{i}') for i in range(60)], key(0x801, 'madeKey')), grp('STAT', stat(0x805, 'madeRock', 'made\\rock.nif')),
    grp('DIAL', topic(0x810, 'madeTopicA'), group(7, 0x810, line(0x812, 'madeLine')), topic(0x811, 'madeTopicB'), group(7, 0x811, line(0x813, 'madeOtherLine'))),
    cells((cell(0x820, 'madeCellA'), inside(0x820, placed(0x821, 'madeRef', 0x805), unknown=1)), (cell(0x822, 'madeCellB'), inside(0x822, placed(0x823, 'madeOtherRef', 0x805), unknown=1))), flags=1)
# The same line under the other topic, the same object in the other cell; the topics and cells themselves unchanged
plugin(d('Moves.esp'), ['Skyrim.esm'], grp('DIAL', topic(0x811, 'madeTopicB'), group(7, 0x811, line(0x812, 'madeLine'))),
    cells((cell(0x822, 'madeCellB'), inside(0x822, placed(0x821, 'madeRef', 0x805), unknown=1))))
# The master's cell again, only its group headers' Unknown differs
plugin(d('Stamp.esp'), ['Skyrim.esm'], cells((cell(0x820, 'madeCellA'), inside(0x820, placed(0x821, 'madeRef', 0x805), unknown=0x12DF14))))
plugin(d('Light.esp'), ['Skyrim.esm'], grp('KYWD', key(0x01000800, 'lightKey')), flags=0x200)
plugin(d('OnLight.esp'), ['Skyrim.esm', 'Light.esp'], grp('KYWD', key(0x02000801, 'ownKey')), grp('FLST', flst(0x02000800, 'ownList', 0x01000800, 0x02000801)))
plugin(d('NoMaster.esp'), ['Skyrim.esm', 'NotInstalled.esm'], grp('KYWD', key(0x02000801, 'ownKey2')), grp('FLST', flst(0x02000800, 'ownList2', 0x02000801, 0x01000ABC)))
plugin(d('Past.esp'), ['Skyrim.esm'], grp('KYWD', key(0x01000801, 'pastKey')), grp('FLST', flst(0x01000800, 'pastList', 0x05000801)), cells((cell(0x05000831, 'pastCell'),)))
plugin(d('PastLink.esp'), ['Skyrim.esm'], grp('KYWD', key(0x01000801, 'linkKey')), grp('FLST', flst(0x01000800, 'linkList', 0x05000801)))
plugin(d('Deletes.esp'), ['Skyrim.esm'], grp('KYWD', rec('KYWD', 0x801, [], 0x20)))
plugin(d('Links.esp'), ['Skyrim.esm', 'Deletes.esp'], grp('FLST', flst(0x02000800, 'linksToDeleted', 0x801)))
plugin(d('Big.esp'), ['Skyrim.esm'], grp('KYWD', *[key(0x900 + i, f'madeKey{i}renamed') for i in range(60)]))
plugin(d('Cut.esp'), ['Skyrim.esm'], grp('STAT', *[stat(0x01000800 + i, f'cutStat{i}', f'made\\m{i}.nif') for i in range(5)]))
starts = archive(data, 'Cut.bsa', *[(A, f'm{i}.nif', b'madetext' + bytes(2040)) for i in range(5)])
whole = open(d('Cut.bsa'), 'rb').read(); open(d('Cut.bsa'), 'wb').write(whole[:starts[2]])        # none of m2's bytes
for n in ('First', 'Second'): plugin(d(n + '.esp'), ['Skyrim.esm'], grp('KYWD', key(0x01000800, n + 'Key')))
archive(data, 'First.bsa', (A, 'both.nif', b'from the first'), (A, 'one.nif', b'one'))
archive(data, 'Second.bsa', (A, 'both.nif', b'from the second'))
pex = lambda: (lambda names, body: struct.pack('>IBBHQ', 0xFA57C0DE, 3, 2, 1, 0) + b''.join(struct.pack('>H', len(t)) + t for t in (b'madescript.psc', b'made', b'made'))
    + struct.pack('>H', len(names)) + b''.join(struct.pack('>H', len(t)) + t for t in names) + b'\0' + struct.pack('>HHHI', 0, 1, 1, 4 + len(body)) + body)(
    [b'', b'madeScript', b'Form'], struct.pack('>HHIHHHHHH', 2, 0, 0, 0, 0, 0, 1, 0, 0))
plugin(d('Scripted.esp'), ['Skyrim.esm'], grp('KYWD', key(0x01000800, 'scriptedKey')))
archive(data, 'Scripted.bsa', (B, 'madescript.pex', pex()))
# The game's own archives: a patch archive that sorts between two others, and three that only the ini's lists put in order
archive(data, 'Skyrim - Meshes0.bsa', (A, 'patched.nif', b'old'), (A, 'listed.nif', b'from Meshes0'))
archive(data, 'Skyrim - Textures0.bsa', (A, 'patched.nif', b'old too'))
archive(data, 'Skyrim - Patch.bsa', (A, 'patched.nif', b'patched'))
for n in ('Interface', 'Misc'): archive(data, f'Skyrim - {n}.bsa', (A, 'listed.nif', b'from ' + n.encode()))
open(os.path.join(work, 'game', 'Skyrim_Default.ini'), 'w').write('[Archive]\nsResourceArchiveList=Skyrim - Misc.bsa, Skyrim - Shaders.bsa, Skyrim - Interface.bsa, Skyrim - Animations.bsa, Skyrim - Meshes0.bsa\nsResourceArchiveList2=Skyrim - Textures0.bsa, Skyrim - Patch.bsa\n')
# One path in three archives, the last of no plugin; one in two archives of one mod
for n in ('Moves', 'Stamp', 'Zebra'): archive(data, n + '.bsa', (A, 'three.nif', b'from ' + n.encode()))
for n in ('Big', 'Big - Textures'): archive(data, n + '.bsa', (A, 'own.nif', b'from ' + n.encode()))
# A plugin that Mutagen refuses (one FormID twice) and the game loads, and one that isn't enabled, each with an archive
plugin(d('Refused.esp'), ['Skyrim.esm'], grp('KYWD', key(0x01000800, 'twiceKey'), key(0x01000800, 'twiceKeyToo')))
archive(data, 'Refused.bsa', (A, 'refused.nif', b'made')); archive(data, 'NoMaster.bsa', (A, 'off.nif', b'made'))
plugin(d('Uses.esp'), ['Skyrim.esm'], grp('STAT', stat(0x01000800, 'usesRefused', 'made\\refused.nif'), stat(0x01000801, 'usesOff', 'made\\off.nif')))
# Two compiled scripts that can't be read: one whose compressed bytes are none, one the archive ends in
plugin(d('Broken.esp'), ['Skyrim.esm'], grp('MISC', misc(0x01000800, 'madeItem')), grp('ACTI', acti(0x01000801, 'madeHolder', 'madebroken', 0x01000800), acti(0x01000802, 'madeCutHolder', 'madecut', 0x01000800)))
starts = archive(data, 'Broken.bsa', (B, 'madebroken.pex', struct.pack('<I', 5000) + b'no compressed script' * 4, True), (B, 'madecut.pex', struct.pack('<I', 5000) + bytes(80), True))
whole = open(d('Broken.bsa'), 'rb').read(); open(d('Broken.bsa'), 'wb').write(whole[:starts[1] + 2])
txt = os.path.join(work, 'plugins.txt')
order = ('Moves.esp', 'Stamp.esp', 'Light.esp', 'OnLight.esp', 'Past.esp', 'PastLink.esp', 'Deletes.esp', 'Links.esp', 'Big.esp', 'Cut.esp', 'First.esp', 'Second.esp', 'Scripted.esp', 'Refused.esp', 'Uses.esp', 'Broken.esp')
open(txt, 'w').write(''.join(f'*{p}\n' for p in order))
env = {k: v for k, v in os.environ.items() if not k.upper().startswith('BETHAGENT_')}
env.update(BETHAGENT_HOME=os.path.join(work, 'home'), BETHAGENT_PACKS=os.path.join(home, 'packs'), BETHAGENT_DATA_SKYRIM=data, BETHAGENT_PLUGINS_TXT_SKYRIM=txt)
os.makedirs(env['BETHAGENT_HOME'])
def beth(*args, game='Skyrim', **more):
    r = subprocess.run([os.path.join(home, 'bin', 'BethAgent.exe'), '--game', game, *args], capture_output=True, text=True, encoding='utf-8', env={**env, **more}, stdin=subprocess.DEVNULL, timeout=300)
    return r.stdout + r.stderr
def judge(what, good, a, why=''):
    global fails
    fails += not good
    print(f"{'PASS' if good else 'FAIL'}  {what}" + ('' if good else f': {why}\n    ' + a.strip().replace('\n', '\n    ')[:2400]), flush=True)
    return a
def said(what, a, has=(), hasnt=(), also=True, why=''):
    lost = [x for x in has if not re.search(x, a)]; there = [x for x in hasnt if re.search(x, a)]
    return judge(what, not lost and not there and also, a, (f'without {lost!r} ' if lost else '') + (f'with {there!r} ' if there else '') + ('' if also else why))
def ask(what, args, has=(), hasnt=(), **more): return said(what, beth(*args, **more), has, hasnt)
read = lambda *p: open(os.path.join(*p), 'rb').read() if os.path.exists(os.path.join(*p)) else None

# ---- check: the numbers of FormIDs
FORMIDS = r'\| FormIDs name the plugin or one of its masters \| '
ask('check of a plugin with a light master: its own number counts every master', ('check', 'OnLight.esp'), [r'PASS ' + FORMIDS + r'0 \|', r'PASS \| Links point at records that exist'], [r'names no master of the plugin'])
ask('check with a missing master: only the master is an error', ('check', 'NoMaster.esp'),
    [r'ERROR \| Masters present', r'PASS ' + FORMIDS + r'0 \|', r'PASS \| Links point at records that exist', r"1 link names a record of NotInstalled\.esm, which isn't there", r'1 check with errors'], [r'names no master of the plugin', r"own numbers can't be told"])
ask('check judges the record headers of world records too, and counts the links', ('check', 'Past.esp'), [r'ERROR ' + FORMIDS + r'1 \(and 1 link\)', r'pastCell.*05000831.*names no master of the plugin', r'Every record header was judged'])
ask('links with a number past the plugin are a named count, not hidden behind a PASS', ('check', 'PastLink.esp'), [r'WARN ' + FORMIDS + r'0 \(and 1 link\)', r'linkList.*LNAM 05000801'], [r'ERROR ' + FORMIDS])
ask('check says nothing of links to records marked deleted', ('check', 'Links.esp'), [r'PASS \| Links point at records that exist'], [r'marked deleted'])

# ---- compare: what a change is
a = ask('a line in another topic, an object in another cell: changed, and said', ('compare', 'plugin_vs_masters', 'Moves.esp'),
    [r'madeLine \(000812:Skyrim\.esm\) INFO, against Skyrim\.esm: moved to another topic', r'madeRef \(000821:Skyrim\.esm\) REFR, against Skyrim\.esm: moved to another cell', r'2 change something, 2 change nothing'])
itms = a.split('Overrides that change something')[0]
judge('a record whose only change is the move is not called an ITM', 'madeTopicB' in itms and 'madeCellB' in itms and 'madeLine' not in itms and 'madeRef' not in itms, a, 'it is among the overrides that change nothing')
ask('the same in check', ('check', 'Moves.esp', '--what', 'itm', '--world'), [r'madeTopicB', r'madeCellB'], [r'madeLine', r'madeRef\b'])
ask('the same as xEdit counts ITMs', ('compare', 'plugin_vs_masters', 'Moves.esp', '--like-xedit'), [r'madeLine .*moved to another topic', r'madeRef .*moved to another cell'])
ask('compare versions names both topics', ('compare', 'versions', '000812:Skyrim.esm'), [r'moved to another topic .*madeTopicA \(000810:Skyrim\.esm\) → madeTopicB \(000811:Skyrim\.esm\)'], [r'Moves\.esp[^\n]*changes nothing'])
ask("a cell whose group header alone differs hasn't changed", ('compare', 'versions', '000820:Skyrim.esm'), [r'Stamp\.esp[^\n]*changes nothing against Skyrim\.esm'], [r'Unknown Group Data'])
ask('the same in plugin_vs_masters', ('compare', 'plugin_vs_masters', 'Stamp.esp'), [r'0 change something, 2 change nothing'], [r'UnknownGroupData'])
# The pages of a long answer
cursor, last, pages = None, '', 0
while pages < 200:
    last = beth('compare', 'plugin_vs_masters', 'Big.esp', '--max-chars', '1000', *(['--cursor', cursor] if cursor else [])); pages += 1
    m = re.search(r'Next: cursor "([^"]+)"', last)
    if not m: break
    cursor = m.group(1)
m = re.search(r'\[more\] records (\d+) to (\d+) of (\d+) shown\. That is the end', last)
judge(f'the last of {pages} pages of a comparison counts right', bool(m) and pages > 1 and int(m[1]) <= int(m[2]) == int(m[3]) == 60, last, 'its count line is ' + (m[0] if m else 'missing'))

# ---- archives
out = os.path.join(work, 'out'); os.makedirs(os.path.join(out, A)); open(os.path.join(out, A, 'one.nif'), 'wb').write(b'the user\'s own')
a = beth('archive', 'First.esp', 'extract', '*', '--to', out)
said('extract leaves a file that is already there, and lists it', a, [r'Extracted 1 file', r'ALREADY THERE meshes\\made\\one\.nif', r'--overwrite'], also=read(out, A, 'one.nif') == b"the user's own" and read(out, A, 'both.nif') == b'from the first', why='the files in the folder are not what they should be')
a = beth('archive', 'First.esp', 'extract', '*', '--to', out, '--overwrite')
said('extract replaces it when asked to', a, [r'REPLACED meshes\\made\\one\.nif'], [r'ALREADY THERE'], also=read(out, A, 'one.nif') == b'one', why='the file was not replaced')
out2 = os.path.join(work, 'out2')
a = beth('archive', 'all', 'extract', 'meshes\\made\\both.nif', '--to', out2)
said('a path in two archives: the one of the plugin that loads later, said', a, [r'IN SEVERAL ARCHIVES meshes\\made\\both\.nif: taken from Second\.bsa, not from First\.bsa: Second\.esp loads after First\.esp'], also=read(out2, A, 'both.nif') == b'from the second', why='the other file was taken')
ask('show gives the same one, and names the other', ('archive', 'all', 'show', 'meshes\\made\\both.nif'), [r'from the second', r'is in 1 other archive too\. Shown from Second\.bsa, not from First\.bsa: Second\.esp loads after First\.esp'], [r'from the first'])
to = os.path.join(work, 'out-three')
a = beth('archive', 'all', 'extract', 'meshes\\made\\three.nif', '--to', to)
said('a path in three archives: a reason for each that it is not taken from', a, [r'taken from Stamp\.bsa, not from Moves\.bsa \(Stamp\.esp loads after Moves\.esp[^)]*\), nor from Zebra\.bsa \(Zebra\.bsa belongs to no loaded plugin\)'], also=read(to, A, 'three.nif') == b'from Stamp', why='the other file was taken')
ask('two archives of one mod: not known, and the one taken is named', ('archive', 'Big.esp', 'extract', '*', '--to', os.path.join(work, 'out-big')), [r"own\.nif: taken from Big - Textures\.bsa, not from Big\.bsa: which of the two the game uses isn't known, so Big - Textures\.bsa was chosen"])
to = os.path.join(work, 'out-game')
a = beth('archive', 'Skyrim.esm', 'extract', '*', '--to', to)
said("the game's own archives: its patch archive wins, whatever its name sorts after", a, [r"patched\.nif: taken from Skyrim - Patch\.bsa, not from Skyrim - Meshes0\.bsa \(Skyrim - Patch\.bsa is the game's own patch archive[^)]*\), nor from Skyrim - Textures0\.bsa"], also=read(to, A, 'patched.nif') == b'patched', why='the outdated file was taken')
said('else the one later in the lists of the ini', a, [r'listed\.nif: taken from Skyrim - Meshes0\.bsa, not from Skyrim - Interface\.bsa \(Skyrim - Meshes0\.bsa comes after Skyrim - Interface\.bsa in Skyrim\w*\.ini', r'nor from Skyrim - Misc\.bsa \(Skyrim - Meshes0\.bsa comes after'], also=read(to, A, 'listed.nif') == b'from Meshes0', why='another file was taken')
ask('Mutagen refuses the plugin', ('loadorder', 'problems', 'Refused.esp'), [r'[Rr]efuse'])
ask("its archive is loaded by the game all the same; that of a plugin that isn't enabled is not", ('assets', 'Uses.esp'), [r'other loaded archives 1', r'off\.nif: NOT LOADED: only in NoMaster\.bsa'], [r'refused\.nif: NOT LOADED'])
out3 = os.path.join(work, 'out3')
a = beth('archive', 'Cut.esp', 'extract', '*', '--to', out3)
got = sorted(f for _, _, fs in os.walk(out3) for f in fs)
said('extract from an archive cut short writes the whole files alone and names the others', a, [r'Extracted 2 files', r'Cut\.bsa is cut short', r'NOT WHOLE meshes\\made\\m2\.nif \(Cut\.bsa\)', r'NOT WHOLE meshes\\made\\m4\.nif'], [r'Exception'], also=got == ['m0.nif', 'm1.nif'], why=f'the folder holds {got}')
ask('archive list marks the files that are not whole', ('archive', 'Cut.esp', 'list'), [r'm0\.nif \| 2 KB \|', r'm2\.nif \| 2 KB, NOT WHOLE', r'3 files aren\'t whole'])
ask('assets calls them damaged, not found', ('assets', 'Cut.esp'), [r'DAMAGED[^\n]*\| 3 \|', r'm2\.nif: DAMAGED: Cut\.bsa is cut short', r'Found \| 2:'], [r'm1\.nif: DAMAGED'])
ask('grep searches the whole ones and says so', ('archive', 'Cut.esp', 'grep', 'madetext'), [r'm0\.nif', r'm1\.nif', r'3 files of the scope weren\'t searched'], [r'm2\.nif[^\n]*«'])

# ---- materials outside Starfield
ask('materials says why there is nothing to check', ('materials', 'Cut.esp'), [r"Error: materials reads Starfield's \.mat files", r'Skyrim Special Edition has no material files'], [r'0 missing'])
ask('the same as a part of check', ('check', 'Cut.esp', '--what', 'materials'), [r"Error: materials reads Starfield's"])
ask('among other parts it is left out, and said', ('check', 'Cut.esp', '--what', 'records,materials'), [r'The part materials was left out', r'Check of Cut\.esp'], [r'^Error'])

# ---- scripts: a decompiler that makes nothing, then a folder whose name Champollion can't take
nothing = os.path.join(os.environ.get('SystemRoot', 'C:\\Windows'), 'System32', 'whoami.exe')
ask('a script the decompiler makes nothing of: listed as that, with why', ('scripts', 'Scripted.esp'), [r'madescript \| not decompiled', r"couldn't be decompiled: Champollion made no source", r'Nothing was kept'], [r'Scripts of Scripted\.esp: 0 scripts'], BETHAGENT_CHAMPOLLION=nothing)
ask('find then has no lines to look in, and says why', ('scripts', 'Scripted.esp', '--find', 'extends'), [r'Error: none of the 1 compiled script'], BETHAGENT_CHAMPOLLION=nothing)
champollion = next((p for p in (os.environ.get('BETHAGENT_CHAMPOLLION', ''), os.path.join(home, 'tools', 'champollion', 'Champollion.exe')) if p and os.path.exists(p)), None)
if champollion:
    ask('a failed run is not kept: the next one decompiles', ('scripts', 'Scripted.esp', '--find', 'scriptname'), [r'1 in 1 script \(1 script,'], BETHAGENT_CHAMPOLLION=champollion)
    odd = os.path.join(work, '[é x] ŁИ'); os.makedirs(odd)
    ask('scripts in a folder with a bracket and letters outside the code page', ('scripts', 'Scripted.esp', '--find', 'scriptname'), [r'1 in 1 script \(1 script,'], BETHAGENT_CHAMPOLLION=champollion, BETHAGENT_HOME=odd)
else: print('NOT RUN  scripts with the real decompiler: no Champollion.exe in tools\\champollion of that folder, nor in BETHAGENT_CHAMPOLLION')

# ---- compiled scripts that can't be read: the answer stands, and names them
UNREAD = [r"scripts\\madebroken\.pex \(Broken\.bsa\) couldn't be read", r"scripts\\madecut\.pex \(Broken\.bsa\) couldn't be read[^\n]*cut short"]
ask('refs keeps the words of the script properties', ('refs', '000800:Broken.esp'), [r'madeHolder', r'script madebroken, property theItem', r'script madecut, property theItem', *UNREAD])
ask('sources answers for the item', ('sources', 'Broken.esp', '--types', 'MISC'), [r'madeItem', r'madeHolder', *UNREAD], [r'^Error', r'Exception'])

# ---- changes: a plugin another program holds, and one that is really broken
def held(path, work_):
    k = ctypes.WinDLL('kernel32', use_last_error=True); k.CreateFileW.restype = ctypes.c_void_p
    h = k.CreateFileW(ctypes.c_wchar_p(path), 0x80000000, 0, None, 3, 0, None)
    assert h not in (None, ctypes.c_void_p(-1).value), 'the file could not be held'
    try: return work_()
    finally: k.CloseHandle(ctypes.c_void_p(h))
beth('changes')
a = held(d('Light.esp'), lambda: beth('changes'))
said('changes with a plugin another program holds: a note, no entry', a, [r"Light\.esp couldn't be opened", r'No plugin was added, removed or changed'], [r'→ 0 records', r'\| (now|\d{4}[^|]*) \| (Light|OnLight)\.esp'])
ask('afterwards nothing of it is in the history', ('changes',), [r'No plugin was added, removed or changed'], [r"couldn't be opened", r'\| Light\.esp \|'])
kept = open(d('Light.esp'), 'rb').read(); open(d('Light.esp'), 'wb').write(b'')
ask("a file that is really empty: an entry that says it can't be read", ('changes',), [r"\| now \| Light\.esp \| its file couldn't be read \(0 bytes\)[^\n]*The copy before it had 1 record"], [r'→ 0 records', r'masters now: none'])
open(d('Light.esp'), 'wb').write(kept)
ask('put right again', ('changes',), [r'\| now \| Light\.esp \| can be read again: [^\n]*1 record'])

# ---- a mod in the folder BethAgent's own folder lies in: Downloads\\mod.esp and Downloads\\BethAgent (GAPS S284)
downloads = os.path.join(work, 'downloads'); beside = os.path.join(downloads, 'BethAgent'); os.makedirs(beside)
plugin(os.path.join(downloads, 'Loose.esp'), ['Skyrim.esm'], grp('GLOB', glob(0x01000801, 'madeLoose', 1.0)))
loose = os.path.join(downloads, 'Loose.esp')
ask("a mod beside BethAgent's own folder: record", ('record', 'madeLoose', '--plugin', loose), [r'madeLoose'], [r'scratch folder'], BETHAGENT_HOME=beside)
ask('the same: query', ('query', 'SELECT EditorID FROM Global;', '--plugins', loose), [r'madeLoose'], [r'scratch folder'], BETHAGENT_HOME=beside)
ask('the same: check', ('check', loose), [r'PASS '], [r'scratch folder'], BETHAGENT_HOME=beside)
# and the rule it broke holds: nothing is written into a game's Data folder, wherever that is and however it is reached
other = os.path.join(work, 'elsewhere', 'My Game Files'); os.makedirs(other)
plugin(os.path.join(other, 'Skyrim.esm'), [], grp('GLOB', glob(0x801, 'madeElsewhere', 1.0)), flags=1); plugin(os.path.join(other, 'Named.esp'), ['Skyrim.esm'], grp('GLOB', glob(0x01000801, 'madeNamed', 1.0)))
inside = os.path.join(other, 'BethAgent'); os.makedirs(inside); link = os.path.join(work, 'link'); _winapi.CreateJunction(other, link)
def refused(what, args, **more):
    a = said(what, beth(*args, **more), [r'scratch folder [^\n]*is inside a folder that holds plugins'], [r'madeNamed|madeElsewhere|PASS '])
    # (what BethAgent's own folder holds is its own: its settings file is written there whatever is asked)
    left = sorted(set(os.listdir(other)) - {'Skyrim.esm', 'Named.esp', 'BethAgent'})
    judge(what + ': the Data folder holds what it did', not left, str(left), 'something was written there')
query = lambda p: ('query', 'SELECT EditorID FROM Global;', '--plugins', p)
refused("BethAgent unpacked into a Data folder somewhere else", query('Skyrim.esm'), BETHAGENT_HOME=inside, BETHAGENT_DATA_SKYRIM=other)
refused('the same Data folder set by its junction', query('Skyrim.esm'), BETHAGENT_HOME=inside, BETHAGENT_DATA_SKYRIM=link)
refused("BethAgent's folder reached by a junction into Data", query('Skyrim.esm'), BETHAGENT_HOME=os.path.join(link, 'BethAgent'), BETHAGENT_DATA_SKYRIM=other)
refused('a plugin named by its path in a Data folder that is not the one set', query(os.path.join(other, 'Named.esp')), BETHAGENT_HOME=inside)
refused('the same: record', ('record', 'madeNamed', '--plugin', os.path.join(other, 'Named.esp')), BETHAGENT_HOME=inside)
ask('with BethAgent elsewhere that plugin is read', query(os.path.join(other, 'Named.esp')), [r'madeNamed'], [r'scratch folder'])
os.rmdir(link)

# ---- New Vegas: sound records name files and folders
if os.path.exists(os.path.join(home, 'packs', 'falloutnv')):
    nv = os.path.join(work, 'nv', 'Data'); os.makedirs(os.path.join(nv, 'sound', 'fx', 'made', 'hive')); os.makedirs(os.path.join(nv, 'meshes', 'made'))
    open(os.path.join(nv, 'sound', 'fx', 'made', 'there.ogg'), 'wb').write(b'OggS'); open(os.path.join(nv, 'sound', 'fx', 'made', 'hive', 'buzz.wav'), 'wb').write(b'RIFF'); open(os.path.join(nv, 'meshes', 'made', 'wave.kf'), 'wb').write(b'made')
    soun = lambda fid, name, path: rec('SOUN', fid, [s('EDID', z(name)), s('OBND', bytes(12)), s('FNAM', z(path))])
    idle = lambda fid, name, path: rec('IDLE', fid, [s('EDID', z(name)), s('MODL', z(path))])
    plugin(os.path.join(nv, 'FalloutNV.esm'), [], grp('GLOB', glob(0x801, 'madeValue', 1.0)), grp('SOUN', soun(0x802, 'madeUpdated', 'fx\\made\\updated.wav')), flags=1, version=1.34)
    plugin(os.path.join(nv, 'DeadMoney.esm'), ['FalloutNV.esm'], grp('GLOB', glob(0x01000801, 'madeMoney', 1.0)), flags=1, version=1.34)
    archive(nv, 'Fallout - Meshes.bsa', (A, 'novac.nif', b'old'), (A, 'listed.nif', b'from Meshes'), version=104)
    archive(nv, 'Fallout - Textures.bsa', (A, 'listed.nif', b'from Textures'), version=104)
    archive(nv, 'Update.bsa', (A, 'novac.nif', b'updated'), (A, 'dlc.nif', b'updated'), ('sound\\fx\\made', 'updated.wav', b'RIFF'), version=104)
    archive(nv, 'DeadMoney - Main.bsa', (A, 'dlc.nif', b'from the DLC'), version=104)
    open(os.path.join(work, 'nv', 'Fallout_default.ini'), 'w').write('[Archive]\nSArchiveList=Fallout - Textures.bsa, Fallout - Textures2.bsa, Fallout - Meshes.bsa, Fallout - Voices1.bsa, Fallout - Sound.bsa, Fallout - Misc.bsa\n')
    plugin(os.path.join(nv, 'Sounds.esp'), ['FalloutNV.esm'], grp('SOUN', soun(0x01000800, 'madeThere', 'fx\\made\\there.wav'), soun(0x01000801, 'madeHive', 'fx\\made\\hive\\'),
        soun(0x01000802, 'madeGone', 'fx\\made\\gone.wav'), soun(0x01000803, 'madeNoFolder', 'fx\\made\\nowhere\\')), grp('IDLE', idle(0x01000804, 'madeWave', 'made\\wave.kf'), idle(0x01000805, 'madeStill', 'made\\still.kf')), version=1.34)
    # An archive goes with a plugin whatever follows its name; one with "Fallo" in the name stands behind the game's own (GAPS S283)
    plugin(os.path.join(nv, 'MyMod.esp'), ['FalloutNV.esm'], grp('GLOB', glob(0x01000801, 'madeMine', 1.0)), version=1.34); archive(nv, 'MyModExtra.bsa', (A, 'novac.nif', b'from the mod'), version=104)
    plugin(os.path.join(nv, 'FalloutThings.esp'), ['FalloutNV.esm'], grp('GLOB', glob(0x01000801, 'madeThing', 1.0)), version=1.34); archive(nv, 'FalloutThings.bsa', (A, 'listed.nif', b'from the things'), version=104)
    nvtxt = os.path.join(work, 'nvplugins.txt'); open(nvtxt, 'w').write('FalloutNV.esm\nDeadMoney.esm\nSounds.esp\nMyMod.esp\nFalloutThings.esp\n')
    inNv = dict(game='FalloutNV', BETHAGENT_DATA_FALLOUTNV=nv, BETHAGENT_PLUGINS_TXT_FALLOUTNV=nvtxt)
    a = ask("assets over New Vegas' sounds, sound folders and animations", ('assets', 'Sounds.esp'), [r'gone\.wav: MISSING', r'nowhere\\: MISSING \(a folder', r'still\.kf: MISSING', r'Found \| 3:'], [r'there\.wav: MISSING', r'hive\\: MISSING', r'wave\.kf: MISSING'],
        **inNv)
    # Update.bsa, which the game loads by its name: the game's own archive, before every "Fallout - ..." one
    ask('Update.bsa is among the archives of FalloutNV.esm', ('archive', 'FalloutNV.esm'), [r'\| Update\.bsa \| 3 \|', r'\| Fallout - Meshes\.bsa \|'], **inNv)
    ask('a sound that only Update.bsa holds is there', ('assets', 'FalloutNV.esm'), [r'Found \| 1:', r"the plugin's archives 1,"], [r'NOT LOADED: only in'], **inNv)
    to = os.path.join(work, 'out-nv')
    a = beth('archive', 'FalloutNV.esm', 'extract', '*', '--to', to, **inNv)
    said("Update.bsa's file is taken", a, [r"novac\.nif: taken from Update\.bsa, not from Fallout - Meshes\.bsa: the game takes Update\.bsa's files before"], also=read(to, A, 'novac.nif') == b'updated', why='the outdated file was taken')
    said('of the other two, the first in SArchiveList', a, [r'listed\.nif: taken from Fallout - Textures\.bsa, not from Fallout - Meshes\.bsa: Fallout - Textures\.bsa comes before Fallout - Meshes\.bsa in Fallout\w*\.ini'], also=read(to, A, 'listed.nif') == b'from Textures', why='the other file was taken')
    ask("Update.bsa beside a DLC's archive: not known, and said", ('archive', 'all', 'extract', 'meshes\\made\\dlc.nif', '--to', os.path.join(work, 'out-nv-dlc')), [r"dlc\.nif: taken from DeadMoney - Main\.bsa, not from Update\.bsa: which of the two the game uses isn't known, so DeadMoney - Main\.bsa was chosen"], **inNv)
    ask("an archive whose name goes on after the plugin's is that plugin's", ('archive', 'MyMod.esp'), [r'\| MyModExtra\.bsa \| 1 \|'], **inNv)
    a = beth('archive', 'all', 'extract', '*', '--to', os.path.join(work, 'out-nv-all'), **inNv); to = os.path.join(work, 'out-nv-all')
    said("a mod's file wins over the game's, by that name too", a, [r'novac\.nif: taken from MyModExtra\.bsa, not from [^\n]*MyMod\.esp loads after FalloutNV\.esm'], also=read(to, A, 'novac.nif') == b'from the mod', why='the other file was taken')
    said('but not from an archive with "Fallo" in its name', a, [r'listed\.nif: taken from Fallout - Textures\.bsa, not from [^\n]*New Vegas puts an archive with "Fallo" in its name behind'], also=read(to, A, 'listed.nif') == b'from Textures', why='the other file was taken')
    a = beth('archive', 'all', 'extract', '*', '--to', to, **inNv)
    said('a file that was already there is not called taken', a, [r'novac\.nif: not written; it would be taken from MyModExtra\.bsa'], [r'nif: taken from', r'copy of each was taken'])
else: print("NOT RUN  New Vegas' sounds and Update.bsa: no packs\\falloutnv in that folder")

# ---- Fallout 3 opens its own archives before any plugin's and takes the first that holds a file, but asks the one it used last
# before that: not known, and the game's own copy is taken (GAPS S283)
if os.path.exists(os.path.join(home, 'packs', 'fallout3')):
    f3 = os.path.join(work, 'f3', 'Data'); os.makedirs(f3)
    plugin(os.path.join(f3, 'Fallout3.esm'), [], grp('GLOB', glob(0x801, 'madeValue', 1.0)), flags=1, version=0.94)
    plugin(os.path.join(f3, 'BrokenSteel.esm'), ['Fallout3.esm'], grp('GLOB', glob(0x01000801, 'madeSteel', 1.0)), flags=1, version=0.94)
    archive(f3, 'Fallout - Meshes.bsa', (A, 'steel.nif', b"the game's"), version=104)
    archive(f3, 'BrokenSteel - Main.bsa', (A, 'steel.nif', b'from the DLC'), (A, 'update.nif', b'from the DLC'), version=104)
    archive(f3, 'Update.bsa', (A, 'update.nif', b'updated'), version=104)
    open(os.path.join(work, 'f3', 'Fallout_default.ini'), 'w').write('[Archive]\nSArchiveList=Fallout - Textures.bsa, Fallout - Meshes.bsa, Fallout - Voices.bsa, Fallout - Sound.bsa, Fallout - MenuVoices.bsa, Fallout - Misc.bsa\n')
    f3txt = os.path.join(work, 'f3plugins.txt'); open(f3txt, 'w').write('Fallout3.esm\nBrokenSteel.esm\n'); to = os.path.join(work, 'out-f3')
    a = beth('archive', 'all', 'extract', '*', '--to', to, game='Fallout3', BETHAGENT_DATA_FALLOUT3=f3, BETHAGENT_PLUGINS_TXT_FALLOUT3=f3txt)
    said("Fallout 3: the game's own file beside a DLC's: not known, and the reason", a, [r"steel\.nif: taken from Fallout - Meshes\.bsa, not from BrokenSteel - Main\.bsa: which of the two the game uses isn't known, so Fallout - Meshes\.bsa was chosen: Fallout 3 takes the first archive it opened"], [r'loads after'], also=read(to, A, 'steel.nif') == b"the game's", why='the other file was taken')
    said("Fallout 3 doesn't know Update.bsa", a, [r'update\.nif: taken from BrokenSteel - Main\.bsa, not from Update\.bsa: Update\.bsa belongs to no loaded plugin'])
else: print("NOT RUN  Fallout 3's archives: no packs\\fallout3 in that folder")

# ---- Fallout 4: a holotape names its game's movie, which is in Programs
if os.path.exists(os.path.join(home, 'packs', 'fallout4')):
    f4 = os.path.join(work, 'f4', 'Data'); os.makedirs(os.path.join(f4, 'Programs', 'Made')); open(os.path.join(f4, 'Programs', 'Made', 'there.swf'), 'wb').write(b'FWS')
    note = lambda fid, name, path: rec('NOTE', fid, [s('EDID', z(name)), s('OBND', bytes(12)), s('DNAM', b'\2'), s('DATA', struct.pack('<If', 1, 1.0)), s('PNAM', z(path))])
    plugin(os.path.join(f4, 'Fallout4.esm'), [], grp('GLOB', glob(0x801, 'madeValue', 1.0)), flags=1, version=1.0)
    plugin(os.path.join(f4, 'Holotapes.esp'), ['Fallout4.esm'], grp('NOTE', note(0x01000800, 'madeGame', 'Made\\there.swf'), note(0x01000801, 'madeLost', 'Made\\gone.swf')), version=1.0)
    f4txt = os.path.join(work, 'f4plugins.txt'); open(f4txt, 'w').write('*Holotapes.esp\n')
    ask("assets sees the movies of Fallout 4's holotapes, and looks in Programs", ('assets', 'Holotapes.esp'), [r'2 file paths on 2 of 2 records', r'Found \| 1: loose 1', r'madeLost[^\n]*Data\.File = Made\\gone\.swf: MISSING'], [r'there\.swf: MISSING'],
        game='Fallout4', BETHAGENT_DATA_FALLOUT4=f4, BETHAGENT_PLUGINS_TXT_FALLOUT4=f4txt)
else: print('NOT RUN  the movies of holotapes: no packs\\fallout4 in that folder')
shutil.rmtree(work, ignore_errors=True)
print('RESULT: PASS' if not fails else f'RESULT: FAIL ({fails})'); sys.exit(1 if fails else 0)
