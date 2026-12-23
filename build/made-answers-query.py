#!/usr/bin/env python
"""Questions to an installed BethAgent over small made Skyrim Data folders: files in trouble around a healthy one (GAPS S279): a
plugin another program holds or that is no plugin, a broken archive or strings file, a text with no strings file, two records
under one FormID, a damaged working file, a home with a long path. No installed game is read, and no game is needed.

    python -I build/made-answers-query.py <BethAgent folder>      (its bin\\BethAgent.exe and packs\\skyrim are run)

Prints PASS or FAIL for each; exit code 1 when one fails."""
import ctypes, glob, os, re, shutil, struct, subprocess, sys, tempfile
home = os.path.abspath(sys.argv[1]); fails = 0
work = tempfile.mkdtemp(prefix='beth-made-q-')
s = lambda sig, b: sig.encode() + struct.pack('<H', len(b)) + b
z = lambda t: t.encode() + b'\0'
def rec(sig, fid, subs, flags=0): d = b''.join(subs); return sig.encode() + struct.pack('<IIIIHH', len(d), flags, fid, 0, 44, 0) + d
def grp(sig, *recs): b = b''.join(recs); return b'GRUP' + struct.pack('<I4sIII', 24 + len(b), sig.encode(), 0, 0, 0) + b
def plugin(path, masters, *groups, flags=0):
    head = rec('TES4', 0, [s('HEDR', struct.pack('<fII', 1.7, len(groups) * 2, 0x900)), s('CNAM', z('made')), *[x for m in masters for x in (s('MAST', z(m)), s('DATA', bytes(8)))]], flags)
    open(path, 'wb').write(head + b''.join(groups)); return path
glob_ = lambda fid, v, name='madeValue': rec('GLOB', fid, [s('EDID', z(name)), s('FNAM', b'f'), s('FLTV', struct.pack('<f', v))])
misc = lambda fid, name, full: rec('MISC', fid, [s('EDID', z(name)), s('FULL', struct.pack('<I', full) if isinstance(full, int) else z(full)), s('DATA', bytes(8))])
def strings(entries):
    data = b''; rows = b''
    for i, t in entries: rows += struct.pack('<II', i, len(data)); data += z(t)
    return struct.pack('<II', len(entries), len(data)) + rows + data

def folder(name, listed):
    """A Data folder of its own, its plugins.txt and an environment that names them."""
    data = os.path.join(work, name, 'Data'); os.makedirs(os.path.join(data, 'Strings'))
    plugin(os.path.join(data, 'Skyrim.esm'), [], grp('GLOB', glob_(0x800, 1.0), glob_(0x801, 7.0, 'other')), grp('MISC', misc(0x802, 'madeThing', 'Thing')), flags=1)
    plugin(os.path.join(data, 'ModA.esp'), ['Skyrim.esm'], grp('GLOB', glob_(0x800, 2.0)), grp('MISC', misc(0x01000800, 'MiscModA', 'Shiny Sword')))
    txt = os.path.join(work, name, 'plugins.txt'); open(txt, 'w').write(''.join(f'*{p}\n' for p in listed))
    e = {k: v for k, v in os.environ.items() if not k.upper().startswith('BETHAGENT_')}
    e.update(BETHAGENT_HOME=os.path.join(work, name, 'home'), BETHAGENT_PACKS=os.path.join(home, 'packs'), BETHAGENT_DATA_SKYRIM=data, BETHAGENT_PLUGINS_TXT_SKYRIM=txt)
    os.makedirs(e['BETHAGENT_HOME'])
    return data, e

def ask(what, env, args, has=(), hasnt=()):
    global fails
    r = subprocess.run([os.path.join(home, 'bin', 'BethAgent.exe'), '--game', 'Skyrim', *args], capture_output=True, text=True, encoding='utf-8', env=env, stdin=subprocess.DEVNULL, timeout=300)
    a = r.stdout + r.stderr; lost = [x for x in has if not re.search(x, a)]; there = [x for x in hasnt if re.search(x, a)]
    good = not lost and not there; fails += not good
    print(f"{'PASS' if good else 'FAIL'}  {what}" + ('' if good else f": {'without ' + repr(lost) if lost else ''}{' with ' + repr(there) if there else ''}\n    " + a.strip().replace('\n', '\n    ')[:1800]), flush=True)
    return a

VALUE = ('query', "SELECT EditorID, Data, Plugin FROM GlobalFloat WHERE EditorID = 'madeValue';")
# ---- a plugin another program holds with no sharing, and three that are no plugin
data, env = folder('held', ['ModA.esp', 'ModB.esp'])
b = plugin(os.path.join(data, 'ModB.esp'), ['Skyrim.esm'], grp('GLOB', glob_(0x800, 3.0)))
k32 = ctypes.WinDLL('kernel32', use_last_error=True); k32.CreateFileW.restype = ctypes.c_void_p
hold = k32.CreateFileW(b, 0x80000000, 0, None, 3, 0, None)
said = [r"ModB\.esp is enabled and can't be read"]
ask('a held plugin: query', env, VALUE, said)
ask('a held plugin: record', env, ('record', '000800:Skyrim.esm'), said)
ask('a held plugin: compare versions', env, ('compare', 'versions', '000800:Skyrim.esm'), said)
ask('a held plugin: loadorder', env, ('loadorder',), said + [r"ModB\.esp"], [r'not in Data'])
k32.CloseHandle(ctypes.c_void_p(hold))
ask('the same plugin once it is free', env, VALUE, [r'madeValue \| 3 \| ModB\.esp'], said)
for what, body in (('of 0 bytes', b''), ('that is a web page', b'<!DOCTYPE html><html>not here</html>' * 9), ('cut after its header', open(b, 'rb').read()[:-9])):
    open(b, 'wb').write(body); ask(f'a plugin {what}', env, VALUE, said)
# ---- a localized plugin whose archive or strings file is broken, beside a healthy one
NAME = ('query', "SELECT EditorID, Name FROM MiscItem WHERE EditorID = 'MiscModA';"); ALL = ('query', 'SELECT EditorID, Name FROM MiscItem ORDER BY 1;')
for what, files in (('archive of 0 bytes', {'ModL.bsa': b''}), ('archive that is none', {'ModL.bsa': b'no archive at all' * 20}),
                    ('strings file cut short', {'Strings\\ModL_English.STRINGS': strings([(5, 'Lost'), (6, 'Also lost')])[:18]}), ('strings file of 0 bytes', {'Strings\\ModL_English.STRINGS': b''})):
    data, env = folder(re.sub(r'\W', '', what), ['ModA.esp', 'ModL.esp'])
    plugin(os.path.join(data, 'ModL.esp'), ['Skyrim.esm'], grp('MISC', misc(0x01000800, 'MiscModL', 5)), flags=0x80)
    for f, body in files.items(): open(os.path.join(data, f), 'wb').write(body)
    ask(f'an {what}: the healthy plugin still answers'.replace('an str', 'a str'), env, NAME, [r'MiscModA \| Shiny Sword'], [r"didn't expect"])
    ask(f'  the same over every plugin, with a note that names the file', env, ALL, [r'MiscModA \| Shiny Sword', r'ModL\.(bsa|esp)|ModL_English'], [r"didn't expect"])
    ask(f'  find by name', env, ('find', 'Shiny Sword'), [r'MiscModA'], [r"didn't expect"])
    ask(f'  find --text', env, ('find', '--text', 'Shiny Sword'), [r'MiscModA'], [r"didn't expect"])
# ---- a localized plugin that wins a record, its strings file cut short: the record itself, whole records, names
data, env = folder('winner', ['ModA.esp', 'ModL.esp'])
plugin(os.path.join(data, 'ModL.esp'), ['Skyrim.esm'], grp('MISC', misc(0x802, 'madeThing', 6), misc(0x01000800, 'MiscModL', 5)), flags=0x80)
texts = os.path.join(data, 'Strings', 'ModL_English.STRINGS'); open(texts, 'wb').write(strings([(5, 'Lost'), (6, 'Also lost')])[:18])
broken = r"ModL_English\.STRINGS"
ask('a record whose strings file is broken', env, ('record', '000802:Skyrim.esm'), [r'Editor ID \(EDID\): madeThing', broken], [r'^Error'])
ask('its versions', env, ('compare', 'versions', '000802:Skyrim.esm'), [r'Winner: ModL\.esp'], [r'^Error'])
ask('name() of its records', env, ('query', 'SELECT EditorID, name(FormKey) AS N FROM MiscItem ORDER BY 1;'), [r'madeThing', r'MiscModA \| Shiny Sword', broken], [r"aren't in the table"])
ask('whole records', env, ('query', "SELECT EditorID, Json ->> '$.Value' AS V FROM MiscItem ORDER BY 1;"), [r'madeThing', r'MiscModL'], [r"aren't in the table"])
ask('a query that asks no text has no note of texts', env, ('query', 'SELECT EditorID FROM MiscItem ORDER BY 1;'), [r'MiscModL'], [broken])
ask('find of a name that only the broken file has', env, ('find', 'Lost thing'), [r"names of ModL\.esp weren't searched: .*" + broken])
# held by another program for a moment, sharing reads and writes: not kept as empty
open(texts, 'wb').write(strings([(5, 'Found'), (6, 'Also found')])); held = open(texts, 'r+b')
ask('a strings file another program writes', env, ALL, [r'MiscModL \|  \|', r'ModL_English\.STRINGS.*being used'])
held.close(); ask('the same once it is free', env, ALL, [r'MiscModL \| Found'], [r'gives no text'])
# ---- texts in one language that isn't the one asked, and in two
os.remove(texts); open(os.path.join(data, 'Strings', 'ModL_German.STRINGS'), 'wb').write(strings([(5, 'Schwert'), (6, 'Schild')]))
ask('a mod with German texts alone, asked in German', env, (*ALL, '--language', 'German'), [r'MiscModL \| Schwert'], [r'gives no text'])
ask('its record', env, ('record', 'MiscModL', '--language', 'German'), [r'Schwert'], [r"isn't localized"])
open(os.path.join(data, 'Strings', 'ModL_French.STRINGS'), 'wb').write(strings([(5, 'Epee'), (6, 'Bouclier')]))
ask('a mod with German and French, asked in English', env, ALL, [r'MiscModL \|  \|', r'no English strings files for it, only French, German'])
ask('then in German: no note left over', env, (*ALL, '--language', 'German'), [r'MiscModL \| Schwert'], [r'gives no text'])
# ---- what holds one place of Links holds no other
data, env = folder('links', ['ModA.esp', 'Lists.esp'])
flst = lambda fid, name, *to: rec('FLST', fid, [s('EDID', z(name)), *[s('LNAM', struct.pack('<I', t)) for t in to]])
plugin(os.path.join(data, 'Lists.esp'), ['Skyrim.esm'], grp('MISC', misc(0x01000802, 'mine', 'Mine')), grp('FLST', flst(0x01000800, 'listOne', 0x802, 0x01000801), flst(0x01000801, 'listTwo', 0x01000800, 0x01000802)))
W = ('--plugins', 'Lists.esp')
ask('links out of and into a type in one statement', env, ('query', "SELECT 'out' AS D, count(*) AS N FROM Links l JOIN MiscItem w ON w.FormKey = l.FromKey UNION ALL SELECT 'in', count(*) FROM Links l JOIN MiscItem w ON w.FormKey = l.ToKey ORDER BY 1;", *W), [r'\| in \| 1 \|', r'\| out \| 0 \|'])
ask('a target beside every link: each once', env, ('query', "SELECT 1 AS Q, count(*) AS N FROM Links WHERE ToKey = '000802:Lists.esp' UNION ALL SELECT 2, count(*) FROM Links ORDER BY 1;", *W), [r'\| 1 \| 1 \|', r'\| 2 \| 4 \|'])
ask('records with no partner in a LEFT JOIN', env, ('query', 'SELECT count(*) AS N FROM Records r LEFT JOIN MiscItem w ON w.FormKey = r.FormKey WHERE w.FormKey IS NULL;', *W), [r'\| 2 \|'])
# ---- a master that isn't there; one that is there and can't be read, though no list names it
data, env = folder('gone', ['ModA.esp', 'OfGone.esp'])
plugin(os.path.join(data, 'OfGone.esp'), ['Skyrim.esm', 'Gone.esp'], grp('GLOB', glob_(0x801, 7.0, 'other'), glob_(0x01000805, 1.0, 'gones')))
ask("compare with a master that isn't there", env, ('compare', 'plugin_vs_masters', 'OfGone.esp'), [r"master Gone\.esp isn't in Data, and what it holds isn't known", r"gones \(000805:Gone\.esp\).*Gone\.esp isn't there to look in"])
ask("check with a master that isn't there", env, ('check', 'OfGone.esp'), [r"may take back a change of that master's"])
data, env = folder('official', ['ModA.esp', 'OfDlc.esp'])
open(os.path.join(data, 'Dawnguard.esm'), 'wb').write(b'')
plugin(os.path.join(data, 'OfDlc.esp'), ['Skyrim.esm', 'Dawnguard.esm'], grp('GLOB', glob_(0x800, 5.0)))
ask('an official plugin that is empty is named', env, VALUE, [r"Dawnguard\.esm is enabled and can't be read", r"Dawnguard\.esm is in Data, but can't be read"], [r"Dawnguard\.esm isn't in Data"])
# ---- texts with an ID that no strings file holds
data, env = folder('nostrings', ['ModA.esp', 'ModL.esp'])
plugin(os.path.join(data, 'ModL.esp'), ['Skyrim.esm'], grp('MISC', misc(0x01000800, 'MiscModL', 5), misc(0x01000801, 'MiscNone', 0)), flags=0x80)
gone = [r"gives no text, so it reads as empty.*strings files"]
ask('a text with no strings file: query', env, ALL, gone); ask('a text with no strings file: record', env, ('record', 'MiscModL'), gone)
open(os.path.join(data, 'Strings', 'ModL_English.STRINGS'), 'wb').write(strings([(5, 'Found'), (6, 'Other')]))
ask('the same once the file is there', env, ALL, [r'MiscModL \| Found'], gone)
open(os.path.join(data, 'Strings', 'ModL_English.STRINGS'), 'wb').write(strings([(6, 'Other')]))
ask('a strings file without the ID', env, ALL, gone)
# ---- two records of one group under one FormID
data, env = folder('twice', ['ModA.esp', 'Dup.esp'])
plugin(os.path.join(data, 'Dup.esp'), ['Skyrim.esm'], grp('GLOB', glob_(0x800, 9.0), glob_(0x01000800, 1.0, 'DupOne'), glob_(0x01000800, 2.0, 'DupTwo')))
ask('a FormID held twice: the query names plugin, pair and reason', env, ('query', 'SELECT FormKey, EditorID, Data, Plugin FROM GlobalFloat ORDER BY 1;'), [r'Dup\.esp', r'000800:Dup\.esp|DupOne|DupTwo'])
ask('a FormID held twice: check goes on and names the pair', env, ('check', 'Dup.esp'), [r'No FormKey is used twice', r'DupOne|DupTwo|000800'], [r"^Error"])
# ---- a damaged working file; a home with a long path
data, env = folder('damaged', ['ModA.esp'])
ask('a question that writes a working file', env, NAME, [r'Shiny Sword'])
for f in glob.glob(os.path.join(env['BETHAGENT_HOME'], '**', 'query', '*.db'), recursive=True):
    whole = open(f, 'rb').read(); open(f, 'wb').write(b'damaged ' * 64 + whole[512:len(whole) // 2])
ask('the same with its working file damaged', env, NAME, [r'Shiny Sword'], [r'Error'])
for length in (100, 150):
    long = os.path.join(work, 'long'); long += '\\' + 'x' * (length - len(long) - 1); os.makedirs(long, exist_ok=True)
    ask(f'a home with a path of {length} characters', dict(env, BETHAGENT_HOME=long), ('query', 'ModA.esp', 'SELECT EditorID, Name FROM MiscItem;'), [r'MiscModA \| Shiny Sword'])
ask('a home folder that is not there', dict(env, BETHAGENT_HOME=os.path.join(work, 'nowhere')), NAME, [r'BETHAGENT_HOME names a folder that isn.t there: .*nowhere'], [r'MiscModA'])
long = os.path.join(work, 'long'); long += '\\' + 'x' * (199 - len(long)); os.makedirs(long, exist_ok=True)
ask('a home with a path no working file fits in', dict(env, BETHAGENT_HOME=long), ('query', 'ModA.esp', 'SELECT EditorID, Name FROM MiscItem;'), [r'too long a path|MiscModA \| Shiny Sword'], [r'check the SQL'])
shutil.rmtree(work, ignore_errors=True)
print('RESULT: PASS' if not fails else f'RESULT: FAIL ({fails})'); sys.exit(1 if fails else 0)
