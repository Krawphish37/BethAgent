"""Questions to an installed BethAgent over a made Skyrim and a made Mod Organizer 2 instance (the setting mo2, GAPS S313): which files count,
in what order, and that a change in MO2 is seen at the next question. No installed game and no MO2 is read or needed; that the merge is the one MO2
makes is held against MO2 itself by build/mo2-check.py.

    python -I build/made-answers-mo2.py <BethAgent folder>

Prints PASS or FAIL for each question; exit code 1 when one fails."""
import json, os, re, shutil, struct, subprocess, sys, tempfile
if len(sys.argv) < 2: print(__doc__); sys.exit(2)
home = os.path.abspath(sys.argv[1]); work = tempfile.mkdtemp(prefix='beth-mo2q-'); fails = 0
j = os.path.join
def put(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True); open(path, 'wb').write(data if isinstance(data, bytes) else data.encode('utf-8'))
s = lambda g, b: g.encode() + struct.pack('<H', len(b)) + b
z = lambda t: t.encode('utf-8') + b'\0'
u32 = lambda *n: struct.pack(f'<{len(n)}I', *n)
rec = lambda g, fid, *d, fl=0: g.encode() + u32(len(b''.join(d)), fl, fid, 0) + struct.pack('<HH', 44, 0) + b''.join(d)
top = lambda g, *r: b'GRUP' + u32(24 + len(b''.join(r))) + g.encode() + u32(0, 0, 0) + b''.join(r)
def plugin(masters, *groups, fl=0):
    return rec('TES4', 0, s('HEDR', struct.pack('<fII', 1.7, 9, 0x900)), s('CNAM', z('made')), *[x for m in masters for x in (s('MAST', z(m)), s('DATA', bytes(8)))], fl=fl) + b''.join(groups)
def misc(fid, name, value, *more): return rec('MISC', fid, s('EDID', z(name)), s('OBND', bytes(12)), *more, s('DATA', struct.pack('<If', value, 1.0)))
def strings(n, t): d = z(t); return u32(1, len(d), n, 0) + d

# The game, in a folder of its own ("Stock Game"), and an instance with two profiles
data = j(work, 'Stock Game', 'Data'); mo2 = j(work, 'My MO2'); mods, prof = j(mo2, 'mods'), j(mo2, 'profiles')
put(j(data, 'Skyrim.esm'), plugin([], top('MISC', misc(0x801, 'theItem', 1)), fl=1))
put(j(data, 'Lying.esp'), plugin(['Skyrim.esm'], top('MISC', misc(0x801, 'theItem', 5))))
for name, value in (('Low', 10), ('High', 20), ('Off', 30)): put(j(mods, name, name + '.esp'), plugin(['Skyrim.esm'], top('MISC', misc(0x801, 'theItem', value), misc(0x01000900, 'only' + name, 1))))
put(j(mods, 'Low', 'Twice.esp'), plugin(['Skyrim.esm'], top('MISC', misc(0x01000901, 'twiceOfLow', 1)))); put(j(mods, 'High', 'twice.ESP'), plugin(['Skyrim.esm'], top('MISC', misc(0x01000901, 'twiceOfHigh', 1))))
put(j(mods, 'High', 'Hidden.esp.mohidden'), plugin(['Skyrim.esm'], top('MISC', misc(0x01000902, 'hiddenItem', 1))))
# A localized plugin whose texts lie in another mod; its model in a third place, the overwrite folder
put(j(mods, 'Low', 'Told.esp'), plugin(['Skyrim.esm'], top('MISC', misc(0x01000903, 'toldItem', 1, s('FULL', u32(7)), s('MODL', z('made\\told.nif')))), fl=0x80))
put(j(mods, 'High', 'Strings', 'Told_English.strings'), strings(7, 'Name from another mod')); put(j(mods, 'Low', 'Strings', 'Told_English.strings'), strings(7, 'Name that is overwritten'))
for e in ('DLSTRINGS', 'ILSTRINGS'): put(j(mods, 'High', 'Strings', 'Told_English.' + e), u32(0, 0))
put(j(mo2, 'overwrite', 'meshes', 'made', 'told.nif'), b'made')
def ini(profile, **more): put(j(mo2, 'ModOrganizer.ini'), '[General]\r\ngameName=Skyrim Special Edition\r\nselected_profile=@ByteArray(%s)\r\ngamePath=@ByteArray(%s)\r\n\r\n[Settings]\r\n%s' % (profile, j(work, 'Stock Game').replace('\\', '\\\\'), ''.join(f'{k}={v}\r\n' for k, v in more.items())))
def profile(name, on, order):
    put(j(prof, name, 'modlist.txt'), '# made\r\n' + ''.join(l + '\r\n' for l in on)); put(j(prof, name, 'plugins.txt'), '# made\r\n' + ''.join('*' + p + '\r\n' for p in order))
profile('Default', ['+High', '+Low', '-Off', '-Things_separator', '*DLC: Made'], ['Low.esp', 'High.esp', 'Twice.esp', 'Told.esp']); profile('Größe 2', ['+Low', '+Off', '-High'], ['Off.esp', 'Low.esp'])
ini('Default')

env = {k: v for k, v in os.environ.items() if not k.upper().startswith('BETHAGENT_')}
box = j(work, 'home'); os.makedirs(box); env.update({'BETHAGENT_HOME': box, 'BETHAGENT_PACKS': j(home, 'packs'), 'BETHAGENT_DATA_SKYRIM': data, 'LOCALAPPDATA': j(work, 'AppData')})
os.makedirs(j(work, 'AppData', 'Skyrim Special Edition')); put(j(work, 'AppData', 'Skyrim Special Edition', 'plugins.txt'), '*Lying.esp\r\n')
def ask(what, args, has=(), hasnt=(), code=0, more={}, game='Skyrim'):
    global fails
    r = subprocess.run([j(home, 'bin', 'BethAgent.exe'), '--game', game, *args], capture_output=True, text=True, encoding='utf-8', env={**env, **more}, stdin=subprocess.DEVNULL, timeout=300)
    a = r.stdout + r.stderr; lost = [x for x in has if not re.search(x, a)]; there = [x for x in hasnt if re.search(x, a)]; good = not lost and not there and r.returncode == code
    fails += not good; print(f"{'PASS' if good else 'FAIL'}  {what}" + ('' if good else f": exit {r.returncode}{' without ' + repr(lost) if lost else ''}{' with ' + repr(there) if there else ''}\n    " + a.strip().replace('\n', '\n    ')[:1800]), flush=True)
value = lambda what, n, plug, **k: ask(what, ('record', '000801:Skyrim.esm', '--fields', 'Value'), [rf'= {n}\b', plug], **k)

# ---- Without the setting, then with it
value('before: the Data folder as it lies there', 5, r'Lying\.esp')
ask('nothing is used unasked', ('find', 'onlyHigh'), hasnt=[r'onlyHigh \('], code=0)
settings = j(box, 'bethagent.json'); before = open(settings, encoding='utf-8').read()
ask('SetMO2 names what it found', ('SetMO2', mo2), [r'read through Mod Organizer 2 from now on', r'profile Default', r'2 mods that are on', r'Stock Game\\Data'])
after = open(settings, encoding='utf-8').read()
keep = lambda t: re.sub(r'"mo2": \{[^{}]*\}', '"mo2"', t)
def check(what, good, say=''):
    global fails
    fails += not good; print(('PASS  ' if good else 'FAIL  ') + what + ('' if good else ': ' + say))
check('only that setting changed in bethagent.json, its comments stay', keep(before) == keep(after) and '"Skyrim": ' in after, after[-900:])
value('the winner is the one of the profile', 20, r'High\.esp')
ask('and the answer says which mod it comes from', ('record', '000801:Skyrim.esm'), [r'\[source\][^\n]*High\.esp[^\n]*MO2 mod High'])
ask('the load order says so too', ('loadorder',), [r'Read through Mod Organizer 2: [^\n]*My MO2, profile Default \(the one chosen in MO2\), 2 mods', r'\| Low\.esp \|', r'\| High\.esp \|'], [r'\| Off\.esp \|', r'Hidden\.esp'])
ask('of two mods with one plugin the higher counts', ('find', 'twiceOf*'), [r'twiceOfHigh'], [r'twiceOfLow'])
ask('a plugin that is off, and a hidden one', ('find', '*Item'), [r'toldItem'], [r'hiddenItem'])
ask('its texts, from another mod', ('record', 'toldItem', '--fields', 'Name'), [r'Name from another mod'], [r'overwritten'])
ask('the same in a query, the winner of each plugin', ('query', "SELECT EditorID, Name FROM MiscItem WHERE EditorID = 'toldItem';"), [r'Name from another mod'])
ask('its model, in the overwrite folder', ('assets', 'Told.esp'), [r'Found \| 1'], [r'Missing \| [1-9]'])
ask('a plugin named by its place in the mod', ('record', 'onlyLow', '--plugin', j(mods, 'Low', 'Low.esp')), [r'onlyLow \(000900:Low\.esp\)'], [r'read from [A-Z]:'])
ask('a file is never written into a mod', ('archive', 'Told.esp', '--extract', '*', '--to', j(mods, 'Low', 'out')), code=2)
# ---- What changes in MO2 is seen at the next question
profile('Default', ['+Low', '+High', '+Off'], ['High.esp', 'Low.esp', 'Off.esp', 'Twice.esp', 'Told.esp'])
value('another order in MO2', 30, r'Off\.esp'); ask('the mods in another order', ('find', 'twiceOf*'), [r'twiceOfLow'], [r'twiceOfHigh'])
ini('Gr\\xc3\\xb6\\xc3\\x9f\\x65 2')
ask('another profile chosen there, with letters outside English', ('loadorder',), [r'profile Größe 2'], [r'\| High\.esp \|']); value('and its order', 10, r'Low\.esp')
ask('a profile that is named stays', ('SetMO2', mo2, '--profile', 'Default'), [r'profile Default, 3 mods']); value('whatever is chosen in MO2', 30, r'Off\.esp')
os.rename(mods, j(work, 'elsewhere')); ini('Default', mod_directory='%BASE_DIR%/../elsewhere')
value('the mods in a folder of their own', 30, r'Off\.esp')
# ---- As a variable; what is wrong is said
value('the variable wins', 5, r'Lying\.esp', more={'BETHAGENT_MO2_SKYRIM': 'off'})
ask('the settings table', ('Service', 'config'), [r'\| mo2 \| [^|]*My MO2, profile Default \| set in bethagent\.json'])
ask('a profile that isn\'t there', ('SetMO2', mo2, '--profile', 'Nope'), [r'Error: [^\n]*no profile named Nope; its profiles: Default, Größe 2[^\n]*Fix: '], code=2)
ask('a folder that is no instance', ('SetMO2', data), [r'Error: [^\n]*holds neither ModOrganizer\.ini nor ModOrganizer\.exe[^\n]*Fix: '], code=2)
shutil.move(mo2, mo2 + ' gone'); ask('an instance that is gone', ('find', 'onlyLow'), [r'Error: the Mod Organizer 2 folder [^\n]*My MO2 isn\'t there[^\n]*Fix: '], code=2); shutil.move(mo2 + ' gone', mo2)
put(j(work, 'elsewhere', 'Low', 'With, comma.esp'), plugin(['Skyrim.esm'], top('MISC', misc(0x01000905, 'commaItem', 1))))
ask('a list of plugins, one with a comma in its name', ('query', 'SELECT EditorID FROM MiscItem ORDER BY 1;', '--plugins', 'With, comma.esp,Low.esp'), [r'commaItem', r'onlyLow'])
# ---- Through the service, which runs all the while
ask('the service starts', ('Service', 'start'), [r'tarted'])
try:
    value('the service reads through MO2 too', 30, r'Off\.esp')
    profile('Default', ['+High', '+Low', '-Off'], ['Low.esp', 'High.esp', 'Twice.esp', 'Told.esp']); value('and sees a change there at the next question', 20, r'High\.esp')
    put(j(work, 'elsewhere', 'High', 'High.esp'), plugin(['Skyrim.esm'], top('MISC', misc(0x801, 'theItem', 77), misc(0x01000900, 'onlyHigh', 1)))); value('a plugin of a mod replaced', 77, r'High\.esp')
    ask('off while it runs', ('SetMO2', 'off')); value('is seen as well', 5, r'Lying\.esp'); ask('on again', ('SetMO2', mo2, '--profile', 'Default')); value('and so is that', 77, r'High\.esp')
finally: ask('the service stops', ('Service', 'stop'), [r'topped'])
profile('Default', ['+Low', '+High', '+Off'], ['High.esp', 'Low.esp', 'Off.esp', 'Twice.esp', 'Told.esp'])
# ---- MO2's program folder stands for the instances in AppData
shutil.copytree(mo2, j(work, 'AppData', 'ModOrganizer', 'Made one')); program = j(work, 'MO2 program'); put(j(program, 'ModOrganizer.exe'), b'x')
t = open(j(work, 'AppData', 'ModOrganizer', 'Made one', 'ModOrganizer.ini'), encoding='utf-8').read(); put(j(work, 'AppData', 'ModOrganizer', 'Made one', 'ModOrganizer.ini'), t.replace('%BASE_DIR%/../elsewhere', j(work, 'elsewhere').replace('\\', '/')))
ask("MO2's program folder: the instance in AppData", ('SetMO2', program), [r'AppData\\ModOrganizer\\Made one, profile Default']); value('and it is read', 30, r'Off\.esp')
shutil.copytree(j(work, 'AppData', 'ModOrganizer', 'Made one'), j(work, 'AppData', 'ModOrganizer', 'Made two'))
ask('two of them: which one?', ('SetMO2', program), [r'Error: Mod Organizer 2 has 2 instances for [^\n]*Made one, [^\n]*Made two[^\n]*Fix: name the one you mean'], code=2)
ask('off again', ('SetMO2', 'off'), [r'as it is on disk again']); value('and Data is as it was', 5, r'Lying\.esp')
check('bethagent.json is as it was', open(settings, encoding='utf-8').read() == before, open(settings, encoding='utf-8').read()[-600:])
ask('an instance is offered in one line, and not used', ('loadorder',), [r'Mod Organizer 2 has 2 instances for [^\n]*SetMO2'], [r'\| High\.esp \|'])
# ---- What is offered (GAPS S320, S322): an instance with mods, never an empty one; a portable one too, which MO2 names in nxmhandler.ini
app = j(work, 'AppData', 'ModOrganizer'); shutil.rmtree(j(app, 'Made two'))
ask('one instance: offered with its number of mods', ('loadorder',), [r'Mod Organizer 2 has an instance for [^\n]*Made one, 3 mods on[^\n]*SetMO2 "[^"]*Made one"'], [r'Vortex'])
put(j(data, 'vortex.deployment.json'), '{}'); ask('Vortex has filled Data as well: said beside it', ('loadorder',), [r'Mod Organizer 2 has an instance[^\n]*Vortex has put mods into this Data folder too[^\n]*only if']); os.remove(j(data, 'vortex.deployment.json'))
kept = open(j(app, 'Made one', 'profiles', 'Default', 'modlist.txt'), encoding='utf-8').read(); put(j(app, 'Made one', 'profiles', 'Default', 'modlist.txt'), '# made\r\n-High\r\n*DLC: Made\r\n')
ask('an instance with no mods on is not offered', ('loadorder',), hasnt=[r'Mod Organizer 2 has'])
ask('set all the same: it says that no mods are on, and how to take it back', ('SetMO2', j(app, 'Made one')), [r'no mods that are on', r'If your mods come from Vortex[^\n]*SetMO2 off']); ask('taken back', ('SetMO2', 'off'))
shutil.move(j(app, 'Made one'), j(work, 'Portable MO2')); put(j(work, 'Portable MO2', 'ModOrganizer.exe'), b'x'); put(j(work, 'Portable MO2', 'profiles', 'Default', 'modlist.txt'), kept)
ask('a portable MO2 that nothing names', ('loadorder',), hasnt=[r'Mod Organizer 2 has'])
put(j(app, 'nxmhandler.ini'), '[handlers]\r\nsize=2\r\n1\\games="skyrimse,other"\r\n1\\executable=%s\r\n1\\arguments=\r\n2\\games=other\r\n2\\executable=C:\\\\Elsewhere\\\\Vortex.exe\r\n' % j(work, 'Portable MO2', 'ModOrganizer.exe').replace('\\', '\\\\'))
ask('a portable MO2 that handles the downloads is offered', ('loadorder',), [r'Mod Organizer 2 has an instance for [^\n]*Portable MO2, 3 mods on[^\n]*SetMO2 "[^"]*Portable MO2"'], [r'\| High\.esp \|'])
# ---- Starfield: its Starfield.ini lies in the game's folder, the player's own two in My Games. MO2 puts a profile's StarfieldCustom.ini and
# StarfieldPrefs.ini in the place of those two, and never touches the game's (GAPS S316, S317)
if os.path.exists(j(home, 'packs', 'starfield')):
    def ba2(path, name, content):
        head = b'BTDX' + u32(2) + b'GNRL' + u32(1) + struct.pack('<Q', 32 + 36 + len(content)) + u32(1, 0); stem, ext = os.path.splitext(os.path.basename(name))
        put(path, head + u32(1) + ext[1:].encode().ljust(4, b'\0') + u32(2, 0x100100) + struct.pack('<Q', 32 + 36) + u32(0, len(content), 0xBAADF00D) + content + struct.pack('<H', len(name)) + name.encode())
    sf = j(work, 'Starfield'); sfdata = j(sf, 'Data'); smo2 = j(work, 'Star MO2'); one, two = 'Starfield - Interface.ba2', 'Starfield - Misc.ba2'
    srec = lambda g, fid, *d, fl=0: g.encode() + u32(len(b''.join(d)), fl, fid, 0) + struct.pack('<HH', 581, 0) + b''.join(d)
    put(j(sfdata, 'Starfield.esm'), srec('TES4', 0, s('HEDR', struct.pack('<fII', 0.96, 2, 0x900)), s('CNAM', z('made')), fl=1) + top('GLOB', srec('GLOB', 0x801, s('EDID', z('madeGlobal')), s('FLTV', struct.pack('<f', 1.0)))))
    ba2(j(sfdata, one), 'made\\both.txt', b'from Interface'); ba2(j(sfdata, two), 'made\\both.txt', b'from Misc')
    lists = lambda *names: '[Archive]\r\nsResourceArchiveList=' + ', '.join(names) + '\r\n'
    put(j(sf, 'Starfield.ini'), lists(one, two))
    put(j(smo2, 'ModOrganizer.ini'), '[General]\r\ngameName=Starfield\r\nselected_profile=@ByteArray(Default)\r\ngamePath=@ByteArray(%s)\r\n\r\n[Settings]\r\nprofile_local_inis=true\r\n' % sf.replace('\\', '\\\\'))
    put(j(smo2, 'profiles', 'Default', 'modlist.txt'), '# made\r\n'); put(j(smo2, 'profiles', 'Default', 'plugins.txt'), '# made\r\n'); os.makedirs(j(smo2, 'mods'))
    star = dict(more={'BETHAGENT_GAME': 'Starfield', 'BETHAGENT_DATA_STARFIELD': sfdata, 'BETHAGENT_MO2_STARFIELD': smo2}, game='Starfield')
    def taken(what, by, *why):
        to = j(work, 'out ' + str(len(os.listdir(work)))); ask(what, ('archive', 'Starfield.esm', 'extract', '*', '--to', to), [r'both\.txt: taken from ' + re.escape(by), *why], **star)
        check(what + ': the file written is that one', os.path.exists(j(to, 'made', 'both.txt')) and open(j(to, 'made', 'both.txt')).read() == 'from ' + by.split(' - ')[1][:-4])
    taken("Starfield, a profile with no ini of the game: the list of the game's Starfield.ini", two, r"comes after [^\n]* in Starfield\.ini's list")
    put(j(smo2, 'profiles', 'Default', 'Starfield.ini'), lists(two, one))
    taken("a Starfield.ini in the profile: MO2 shows the game's own, so that counts", two, r"comes after [^\n]* in Starfield\.ini's list")
    put(j(smo2, 'profiles', 'Default', 'StarfieldCustom.ini'), lists(two, one))
    taken("the profile's StarfieldCustom.ini stands in My Games, and its list counts", one, r"comes after [^\n]* in StarfieldCustom\.ini's list")
    # Which ini files are asked for their lists: a run without MO2 (the player's real My Games can't be made here, so the places are held)
    put(j(work, 'AppData', 'Starfield', 'Plugins.txt'), '# made\r\n')
    out = j(work, 'places.txt'); ask('Starfield without MO2 is read', ('__datafiles', out), game='Starfield', more={**star['more'], 'BETHAGENT_MO2_STARFIELD': 'off'})
    places = [l.lower() for l in open(out + '.inis', encoding='utf-8').read().splitlines()] if os.path.exists(out + '.inis') else []
    check("Starfield's lists: StarfieldCustom.ini of My Games first, then the game's Starfield.ini", places[:1] and places[0].endswith('\\my games\\starfield\\starfieldcustom.ini') and places[1] == j(sf, 'Starfield.ini').lower() and not any(p.endswith('my games\\starfield\\starfield.ini') for p in places), repr(places))
# ---- Fallout 4 VR: as Starfield, its Fallout4.ini lies in the game's folder, the player's own two in My Games\\Fallout4VR (GAPS S323)
if os.path.exists(j(home, 'packs', 'fallout4')):
    def ba2of4(path, name, content):
        put(path, b'BTDX' + u32(1) + b'GNRL' + u32(1) + struct.pack('<Q', 24 + 36 + len(content)) + u32(1) + name.rsplit('.', 1)[1].encode().ljust(4, b'\0') + u32(2, 0x100100) + struct.pack('<Q', 24 + 36) + u32(0, len(content), 0xBAADF00D) + content + struct.pack('<H', len(name)) + name.encode())
    vr = j(work, 'Fallout 4 VR'); vdata = j(vr, 'Data'); vmo2 = j(work, 'VR MO2'); one, two = 'Fallout4 - Interface.ba2', 'Fallout4 - Misc.ba2'
    vrec = lambda g, fid, *d, fl=0: g.encode() + u32(len(b''.join(d)), fl, fid, 0) + struct.pack('<HH', 131, 0) + b''.join(d)
    put(j(vr, 'Fallout4VR.exe'), b'x'); put(j(vdata, 'Fallout4.esm'), vrec('TES4', 0, s('HEDR', struct.pack('<fII', 1.0, 2, 0x900)), s('CNAM', z('made')), fl=1) + top('GLOB', vrec('GLOB', 0x801, s('EDID', z('madeGlobal')), s('FNAM', b'f'), s('FLTV', struct.pack('<f', 1.0)))))
    ba2of4(j(vdata, one), 'made\\both.txt', b'from Interface'); ba2of4(j(vdata, two), 'made\\both.txt', b'from Misc'); vlist = lambda *n: '[Archive]\r\nsResourceArchiveList=' + ', '.join(n) + '\r\n'
    put(j(vr, 'Fallout4.ini'), vlist(one, two)); vp = j(vmo2, 'profiles', 'Default'); os.makedirs(j(vmo2, 'mods'))
    put(j(vmo2, 'ModOrganizer.ini'), '[General]\r\ngameName=Fallout 4 VR\r\nselected_profile=@ByteArray(Default)\r\ngamePath=@ByteArray(%s)\r\n\r\n[Settings]\r\nprofile_local_inis=true\r\n' % vr.replace('\\', '\\\\')); put(j(vp, 'modlist.txt'), '# made\r\n'); put(j(vp, 'plugins.txt'), '# made\r\n')
    inVr = dict(more={'BETHAGENT_DATA_FALLOUT4': vdata, 'BETHAGENT_MO2_FALLOUT4': vmo2}, game='Fallout4')
    put(j(vp, 'Fallout4.ini'), vlist(two, one)); ask("Fallout 4 VR, a Fallout4.ini in the profile: the game's own counts", ('archive', 'Fallout4.esm', 'extract', '*', '--to', j(work, 'out vr 1')), [r'both\.txt: taken from Fallout4 - Misc\.ba2'], **inVr)
    put(j(vp, 'Fallout4Custom.ini'), vlist(two, one)); ask("the profile's Fallout4Custom.ini stands in My Games, and its list counts", ('archive', 'Fallout4.esm', 'extract', '*', '--to', j(work, 'out vr 2')), [r"both\.txt: taken from Fallout4 - Interface\.ba2[^\n]* in Fallout4Custom\.ini's list"], **inVr)
    out = j(work, 'vr places.txt'); ask('Fallout 4 VR is written out', ('__datafiles', out), **inVr); places = [l.lower() for l in open(out + '.inis', encoding='utf-8').read().splitlines()] if os.path.exists(out + '.inis') else []
    check("Fallout 4 VR's lists: Fallout4Custom.ini of My Games\\Fallout4VR first, then the game's Fallout4.ini", places[:1] and places[0].endswith('\\my games\\fallout4vr\\fallout4custom.ini') and places[1] == j(vr, 'Fallout4.ini').lower(), repr(places[:3]))
# ---- Fallout 3 and New Vegas: Mutagen names their ini Fallout3.ini and FalloutNV.ini, the games' is Fallout.ini. A profile's own one stands in for
# that in My Games, before the game folder's Fallout_default.ini
def bsa(path, folder, name, content):
    def h(text, ext=''):
        b = text.lower().encode(); v = b[-1] | (b[-2] << 8 if len(b) > 2 else 0) | len(b) << 16 | b[0] << 24
        v |= {'.kf': 0x80, '.nif': 0x8000, '.dds': 0x8080, '.wav': 0x80000000}.get(ext, 0); x = 0
        for c in b[1:-2]: x = (x * 0x1003f + c) & 0xffffffff
        y = 0
        for c in ext.encode(): y = (y * 0x1003f + c) & 0xffffffff
        return v | ((x + y) & 0xffffffff) << 32
    stem, ext = os.path.splitext(name); f = folder.encode() + b'\0'; n = name.encode() + b'\0'; at = 36 + 16 + 1 + len(f) + 16 + len(n)
    put(path, b'BSA\0' + u32(104, 36, 3, 1, 1, len(f), len(n), 1) + struct.pack('<QII', h(folder), 1, 36 + 16 + len(n)) + bytes([len(f)]) + f + struct.pack('<QII', h(stem, ext), len(content), at) + n + content)
for pack, title, main, version in (('Fallout3', 'Fallout 3', 'Fallout3.esm', 0.94), ('FalloutNV', 'New Vegas', 'FalloutNV.esm', 1.34)):
    if not os.path.exists(j(home, 'packs', pack.lower())): continue
    root = j(work, pack); fdata = j(root, 'Data'); fmo2 = j(work, pack + ' MO2'); one, two = 'Fallout - Meshes.bsa', 'Fallout - Misc.bsa'
    frec = lambda g, fid, *d, fl=0: g.encode() + u32(len(b''.join(d)), fl, fid, 0) + struct.pack('<HH', 15, 0) + b''.join(d)
    put(j(fdata, main), frec('TES4', 0, s('HEDR', struct.pack('<fII', version, 2, 0x900)), s('CNAM', z('made')), fl=1) + top('GLOB', frec('GLOB', 0x801, s('EDID', z('madeGlobal')), s('FNAM', b'f'), s('FLTV', struct.pack('<f', 1.0)))))
    bsa(j(fdata, one), 'meshes\\made', 'both.nif', b'from Meshes'); bsa(j(fdata, two), 'meshes\\made', 'both.nif', b'from Misc')
    older = lambda *names: '[Archive]\r\nSArchiveList=' + ', '.join(names) + '\r\n'
    put(j(root, 'Fallout_default.ini'), older(one, two))
    put(j(fmo2, 'ModOrganizer.ini'), '[General]\r\ngameName=%s\r\nselected_profile=@ByteArray(Default)\r\ngamePath=@ByteArray(%s)\r\n\r\n[Settings]\r\nprofile_local_inis=true\r\n' % (title, root.replace('\\', '\\\\')))
    put(j(fmo2, 'profiles', 'Default', 'modlist.txt'), '# made\r\n'); put(j(fmo2, 'profiles', 'Default', 'plugins.txt'), '# made\r\n' + main + '\r\n'); os.makedirs(j(fmo2, 'mods'))
    put(j(fmo2, 'profiles', 'Default', 'fallout.ini'), older(two, one))
    old = dict(more={'BETHAGENT_DATA_' + pack.upper(): fdata, 'BETHAGENT_MO2_' + pack.upper(): fmo2}, game=pack); to = j(work, 'out ' + pack)
    ask(title + ": the list of the profile's own fallout.ini counts", ('archive', main, 'extract', '*', '--to', to), [r'both\.nif: taken from Fallout - Misc\.bsa, not from Fallout - Meshes\.bsa: [^\n]* in fallout\.ini\'s list'], **old)
    check(title + ': the file written is that one', os.path.exists(j(to, 'meshes', 'made', 'both.nif')) and open(j(to, 'meshes', 'made', 'both.nif')).read() == 'from Misc')
shutil.rmtree(work, ignore_errors=True); print('RESULT: PASS' if not fails else f'RESULT: FAIL ({fails})'); sys.exit(1 if fails else 0)
