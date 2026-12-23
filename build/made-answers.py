#!/usr/bin/env python
"""Questions to an installed BethAgent over a small made Skyrim Data folder: what goes wrong around a plugin that can't be
loaded, can't be read, isn't in Data or deletes a record (GAPS S278). No installed game is read, and no game is needed.

    python -I build/made-answers.py <BethAgent folder>      (its bin\\BethAgent.exe and packs\\skyrim are run)

Prints PASS or FAIL for each; exit code 1 when one fails."""
import json, os, re, shutil, struct, subprocess, sys, tempfile
home = os.path.abspath(sys.argv[1]); fails = 0
work = tempfile.mkdtemp(prefix='beth-made-'); data = os.path.join(work, 'game', 'Data'); out = os.path.join(work, 'outside'); os.makedirs(data); os.makedirs(out)
s = lambda sig, b: sig.encode() + struct.pack('<H', len(b)) + b
z = lambda t: t.encode() + b'\0'
def rec(sig, fid, subs, flags=0): d = b''.join(subs); return sig.encode() + struct.pack('<IIIIHH', len(d), flags, fid, 0, 44, 0) + d
def grp(sig, *recs): b = b''.join(recs); return b'GRUP' + struct.pack('<I4sIII', 24 + len(b), sig.encode(), 0, 0, 0) + b
def plugin(path, masters, *groups, flags=0, author='made'):
    head = rec('TES4', 0, [s('HEDR', struct.pack('<fII', 1.7, len(groups) * 2, 0x900)), s('CNAM', z(author)), *[x for m in masters for x in (s('MAST', z(m)), s('DATA', bytes(8)))]], flags)
    open(path, 'wb').write(head + b''.join(groups)); return path
glob = lambda fid, v: rec('GLOB', fid, [s('EDID', z('madeValue')), s('FNAM', b'f'), s('FLTV', struct.pack('<f', v))])
key = lambda fid, name, flags=0: rec('KYWD', fid, [s('EDID', z(name))] if not flags & 0x20 else [], flags)
flst = lambda fid, name, *to: rec('FLST', fid, [s('EDID', z(name)), *[s('LNAM', struct.pack('<I', t)) for t in to]])
d = lambda n: os.path.join(data, n)
plugin(d('Skyrim.esm'), [], grp('GLOB', glob(0x800, 1.0)), grp('KYWD', key(0x801, 'madeKey'), key(0x802, 'madeOther')), flags=1)
plugin(d('Good.esp'), ['Skyrim.esm'], grp('GLOB', glob(0x800, 2.0)))
plugin(d('Broken.esp'), ['Skyrim.esm', 'NotInstalled.esm'], grp('GLOB', glob(0x800, 3.0)))
cut = plugin(d('Cut.esp'), ['Skyrim.esm'], grp('FLST', flst(0x01000800, 'cutList', 0x801), flst(0x01000801, 'cutList2', 0x801)))
b = open(cut, 'rb').read(); open(cut, 'wb').write(b[:-20])
plugin(d('Deletes.esp'), ['Skyrim.esm'], grp('KYWD', key(0x801, '', 0x20)))
plugin(d('Links.esp'), ['Skyrim.esm', 'Deletes.esp'], grp('FLST', flst(0x02000800, 'linksToDeleted', 0x801, 0x802)))
plugin(d('Asleep.esp'), ['Skyrim.esm'], grp('KYWD', key(0x01000800, 'asleepKey')))
# A sound named .wav that is there as .xwm, one that isn't there; and a plugin whose name starts as another's, each with an archive
sndr = lambda fid, name, path: rec('SNDR', fid, [s('EDID', z(name)), s('CNAM', struct.pack('<I', 0x1EEF540A)), s('ANAM', z(path)), s('BNAM', bytes(6))])
plugin(d('House.esp'), ['Skyrim.esm'], grp('SNDR', sndr(0x01000800, 'madeShot', 'Data\\Sound\\FX\\made\\shot.wav'), sndr(0x01000801, 'madeGone', 'Sound\\FX\\made\\gone.wav')))
plugin(d('House - Patch.esp'), ['Skyrim.esm'], grp('KYWD', key(0x01000800, 'patchKey')))
os.makedirs(os.path.join(data, 'Sound', 'FX', 'made')); open(os.path.join(data, 'Sound', 'FX', 'made', 'shot.xwm'), 'wb').write(b'RIFF')
def bsa(name, folder, file, body=b'made'):
    fo, fi = folder.encode() + b'\0', file.encode() + b'\0'; first = 36 + 24
    names_at = first + 1 + len(fo) + 16; at = names_at + len(fi)
    open(d(name), 'wb').write(b'BSA\0' + struct.pack('<IIIIIIII', 105, 36, 3, 1, 1, len(fo), len(fi), 0) + struct.pack('<QIIQ', 1, 1, 0, first + len(fi)) + bytes([len(fo)]) + fo + struct.pack('<QII', 1, len(body), at) + fi + body)
bsa('House.bsa', 'meshes\\made', 'house.nif'); bsa('House - Patch.bsa', 'meshes\\made', 'patch.nif'); bsa('House - Textures.bsa', 'textures\\made', 'wall.dds')
mine = plugin(os.path.join(out, 'MyMod.esp'), ['Skyrim.esm', 'Asleep.esp'], grp('KYWD', key(0x02000800, 'myKey')), grp('FLST', flst(0x02000801, 'myList', 0x02000800)))
light = plugin(os.path.join(out, 'Good.esp'), ['Skyrim.esm', 'Deletes.esp'], grp('GLOB', glob(0x800, 2.0)), flags=0x201)
txt = os.path.join(work, 'plugins.txt')
open(txt, 'w').write(''.join(f'*{p}\n' for p in ('Good.esp', 'Cut.esp', 'Deletes.esp', 'Links.esp', 'Broken.esp')))
env = {k: v for k, v in os.environ.items() if not k.upper().startswith('BETHAGENT_')}
env.update(BETHAGENT_HOME=os.path.join(work, 'home'), BETHAGENT_PACKS=os.path.join(home, 'packs'), BETHAGENT_DATA_SKYRIM=data, BETHAGENT_PLUGINS_TXT_SKYRIM=txt)
os.makedirs(env['BETHAGENT_HOME'])
def beth(*args):
    r = subprocess.run([os.path.join(home, 'bin', 'BethAgent.exe'), '--game', 'Skyrim', *args], capture_output=True, text=True, encoding='utf-8', env=env, stdin=subprocess.DEVNULL, timeout=300)
    return r.stdout + r.stderr
def ask(what, args, has=(), hasnt=()):
    global fails
    a = beth(*args); lost = [x for x in has if not re.search(x, a)]; there = [x for x in hasnt if re.search(x, a)]
    good = not lost and not there; fails += not good
    print(f"{'PASS' if good else 'FAIL'}  {what}" + ('' if good else f": {'without ' + repr(lost) if lost else ''}{' with ' + repr(there) if there else ''}\n    " + a.strip().replace('\n', '\n    ')[:1600]), flush=True)
ask('an enabled patch with a missing master wins nothing: record', ('record', '000800:Skyrim.esm'), [r'Read from Good\.esp', r'\b2\b'], [r'Read from Broken'])
ask('the same in a query over the winners', ('query', "SELECT EditorID, Data, Plugin FROM GlobalFloat;"), [r'madeValue \| 2 \| Good\.esp'], [r'\| 3 \|'])
ask('the same in compare versions', ('compare', 'versions', '000800:Skyrim.esm'), [r'Winner: Good\.esp|Good\.esp \([^)]*WINNER'], [r'Winner: Broken|Broken\.esp \([^)]*WINNER'])
ask("a plugin that can't be read, in refs", ('refs', '000802:Skyrim.esm'), [r'Cut\.esp'], [])
ask('refs on a record of a file outside Data', ('refs', '000800:MyMod.esp', '--plugin', mine), [r'1 record points at', r'myList'], [r'Nothing points'])
ask('check of a plugin outside Data: its load order is not judged', ('check', mine), [r'NOT RUN \| Masters load before', r'Asleep\.esp is in Data and not loaded'], [r'PASS \| Masters load before'])
ask('compare of two versions: the headers', ('compare', 'plugins', d('Good.esp'), light), [r'headers differ', r'only in b: Deletes\.esp', r'0x201'], [r'headers say the same'])
ask('refs from a record to one a plugin deletes', ('refs', '000800:Links.esp', '--direction', 'out'), [r'000801:Skyrim\.esm\) \[deleted by Deletes\.esp\]'])
ask('find of a record a plugin deletes', ('find', '000801:Skyrim.esm'), [r'Deletes\.esp \(deletes it\)'])
ask('the load order in a source line', ('compare', 'versions', '000800:Skyrim.esm'), [r'load order of \d{4}-\d\d-\d\d \d\d:\d\d \(\d+ plugins loaded'], [r'no plugins\.txt'])
ask('a sound named .wav and kept as .xwm is there; one that is nowhere is missing', ('assets', 'House.esp'), [r'gone\.wav: MISSING', r'the plugin\'s own 1\b'], [r'shot\.wav: MISSING'])
ask("a plugin's archives, beside one whose name starts the same", ('archive', 'House.esp', 'list'), [r'house\.nif', r'wall\.dds'], [r'patch\.nif'])
ask('the archive of the longer name', ('archive', 'House - Patch.esp', 'list'), [r'patch\.nif'], [r'house\.nif', r'wall\.dds'])
ask('a text search looks at model and sound paths', ('find', '--text', 'gone', '--plain', '--in', 'House.esp'), [r'gone\.wav'])
# A damaged part of the kept index (its name right, its bytes not): made again, not the end of its plugin
parts = [os.path.join(r, f) for r, _, fs in os.walk(env['BETHAGENT_HOME']) for f in fs if 'index' in r.lower() and os.path.getsize(os.path.join(r, f)) > 100 and f.lower().endswith(('.seg', '.links', '.lnk', '.idx', '.bin'))]
for f in parts: open(f, 'r+b').write(b'\0' * 100)
ask(f'{len(parts)} kept index files damaged: every plugin still answers', ('record', '000800:Skyrim.esm'), [r'Read from Good\.esp'] if parts else ['(no kept file found)'], [r"couldn't be opened"])
ask('the same, what points at a record', ('refs', '000802:Skyrim.esm'), [r'linksToDeleted'])
# A typing error in the settings file: every answer says that it isn't used
settings = os.path.join(env['BETHAGENT_HOME'], 'bethagent.json')
open(settings, 'w').write('{ "pluginsTxt": "D:\\MO2\\profiles\\plugins.txt" }')
ask("a settings file that can't be read", ('find', '000801:Skyrim.esm'), [r"settings file .*bethagent\.json couldn't be read", r'pluginsTxt'])
os.remove(settings)
shutil.rmtree(work, ignore_errors=True)
print('RESULT: PASS' if not fails else f'RESULT: FAIL ({fails})'); sys.exit(1 if fails else 0)
