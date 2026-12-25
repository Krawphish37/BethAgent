#!/usr/bin/env python
"""Questions about dialogue, conditions, where an item comes from and partial forms, to an installed BethAgent over small
made Data folders, one for each game (GAPS S279, S282, S286). No installed game is read, and no game is needed.

    python -I build/made-answers-said.py <BethAgent folder> [<game> ...]      (its bin\\BethAgent.exe and packs are run)
    python -I build/made-answers-said.py --folders <folder> [<game> ...]      (asks nothing: writes the made folders there, each
                                                                               with one plugin more, for build/made-statements.sh)

    ... --part broken                                          (only that group of questions, while working on it)

Without a game named, each of the six whose pack is in the folder. Prints PASS or FAIL for each question; exit code 1 when
one fails."""
import json, os, re, shutil, struct, subprocess, sys, tempfile, zlib
folders = os.path.abspath(sys.argv.pop(2)) if sys.argv[1] == '--folders' else None
part = sys.argv.pop(sys.argv.index('--part') + 1) if '--part' in sys.argv else None; sys.argv = [a for a in sys.argv if a != '--part']
home = os.path.abspath(sys.argv[1]); only = [g.lower() for g in sys.argv[2:]]; fails = asked = 0
work = folders or tempfile.mkdtemp(prefix='beth-said-')
s = lambda sig, b=b'': sig.encode() + struct.pack('<H', len(b)) + b
z = lambda t: t.encode() + b'\0'
u32 = lambda *x: struct.pack('<%dI' % len(x), *x)
f32 = lambda *x: struct.pack('<%df' % len(x), *x)

made = {}
class Game:
    """A game's made Data folder: its records' and groups' headers (Oblivion's are 20 bytes long, the others' 24)."""
    def __init__(self, name, main, hedr, fv, place=None):
        if not place: made[name] = self
        place = place or name
        self.name, self.main, self.hedr, self.fv, self.head = name, main, hedr, fv, 20 if name == 'Oblivion' else 24
        self.dir = os.path.join(work, place, 'game', 'Data'); os.makedirs(self.dir)
        self.txt = os.path.join(work, place, 'plugins.txt'); self.listed = []
        open(self.txt, 'w').close()
        self.env = {k: v for k, v in os.environ.items() if not k.upper().startswith('BETHAGENT_')}
        self.env.update({'BETHAGENT_HOME': os.path.join(work, place, 'home'), 'BETHAGENT_PACKS': os.path.join(home, 'packs'),
                         'BETHAGENT_DATA_' + name.upper(): self.dir, 'BETHAGENT_PLUGINS_TXT_' + name.upper(): self.txt})
        os.makedirs(self.env['BETHAGENT_HOME'])
    def rec(self, sig, fid, *subs, flags=0):
        d = b''.join(subs)
        return sig.encode() + u32(len(d), flags, fid, 0) + (struct.pack('<HH', self.fv, 0) if self.head == 24 else b'') + d
    def group(self, label, kind, *parts):
        b = b''.join(parts)
        return b'GRUP' + u32(self.head + len(b)) + (label.encode() if isinstance(label, str) else u32(label)) + u32(kind, 0) + (u32(0) if self.head == 24 else b'') + b
    def top(self, sig, *records): return self.group(sig, 0, *records)
    def cell(self, fid, name, persistent=(), temporary=()):
        """One interior cell with its placed records, as the block a CELL group holds."""
        c = self.rec('CELL', fid, s('EDID', z(name)), s('DATA', b'\1' if self.name in ('Oblivion', 'Fallout3', 'FalloutNV') else u32(1) if self.name == 'Starfield' else b'\1\0'))
        return c + self.group(fid, 6, self.group(fid, 8, *persistent), self.group(fid, 9, *temporary))
    def cells(self, *cells): return self.top('CELL', self.group(0, 2, self.group(0, 3, *cells)))
    def placed(self, sig, fid, base, *subs): return self.rec(sig, fid, s('NAME', u32(base)), *subs, s('DATA', bytes(24)))
    def plugin(self, name, masters, *groups, flags=0):
        head = self.rec('TES4', 0, s('HEDR', struct.pack('<fII', self.hedr, 50, 0x900)), s('CNAM', z('made')), *[x for m in masters for x in (s('MAST', z(m)), s('DATA', bytes(8)))], flags=1 if name == self.main else flags)
        open(os.path.join(self.dir, name), 'wb').write(head + b''.join(groups))
        if name != self.main:
            self.listed.append(name)
            open(self.txt, 'w').write(''.join(('*' if self.name in ('Skyrim', 'Fallout4', 'Starfield') else '') + p + '\n' for p in self.listed))
    def ask(self, what, args, has=(), hasnt=()):
        global fails, asked
        if folders: return
        r = subprocess.run([os.path.join(home, 'bin', 'BethAgent.exe'), '--game', self.name, *args], capture_output=True, text=True, encoding='utf-8', env=self.env, stdin=subprocess.DEVNULL, timeout=300)
        a = r.stdout + r.stderr; lost = [x for x in has if not re.search(x, a)]; there = [x for x in hasnt if re.search(x, a)]
        good = not lost and not there; fails += not good; asked += 1
        print(f"{'PASS' if good else 'FAIL'}  {self.name}: {what}" + ('' if good else f": {'without ' + repr(lost) if lost else ''}{' with ' + repr(there) if there else ''}\n    " + a.strip().replace('\n', '\n    ')[:2600]), flush=True)
    def pages(self, what, args, items, total):
        """The structured form, page after page by its cursor: every item once, as many as there are."""
        global fails, asked
        if folders: return
        got, cursor, n, a = [], None, 0, ''
        while n < 60:
            r = subprocess.run([os.path.join(home, 'bin', 'BethAgent.exe'), '--game', self.name, *args, '--json', *(['--cursor', cursor] if cursor else [])], capture_output=True, text=True, encoding='utf-8', env=self.env, stdin=subprocess.DEVNULL, timeout=300)
            a = r.stdout + r.stderr; n += 1
            try: o = json.loads(r.stdout); got += items(o['data']); more = o.get('more')
            except Exception as e: a = f'{type(e).__name__}: {e}: {a}'; got = []; break
            cursor = more and more.get('cursor')
            if not cursor: break
        good = len(got) == total == len(set(map(str, got))) and n > 1; fails += not good; asked += 1
        print(f"{'PASS' if good else 'FAIL'}  {self.name}: {what}" + (f' ({n} pages)' if good else f': {len(got)} of {total} items, {len(set(map(str, got)))} different, in {n} pages\n    ' + a[:900].replace('\n', '\n    ')), flush=True)
    def source(self, what, item, has, hasnt=()):
        self.ask(what, ('sources', self.main, '--types', 'MISC', '--item', item, '--only'), has, hasnt)

EQ, NE, GT, GE = 0, 0x20, 0x40, 0x60; OR, FLAG2 = 1, 2
# A condition: Skyrim, Fallout 4 and Starfield 32 bytes, the last four of which say which alias or link it runs on (-1: none);
# Fallout 3 and New Vegas 28; Oblivion 24, with no Run On
def ctda(g, function, first=0, second=0, op=EQ, value=1.0, on=0, which=-1):
    b = bytes([op, 0, 0, 0]) + f32(value)
    if g.name == 'Oblivion': return s('CTDA', b + struct.pack('<Iiii', function, first, second, 0))
    if g.name in ('Fallout3', 'FalloutNV'): return s('CTDA', b + struct.pack('<IiiII', function, first, second, on, 0))
    return s('CTDA', b + struct.pack('<HHiiIIi', function, 0, first, second, on, 0, which))
SEX, PCSEX, ID, GLOBAL, LEVEL, DONE, SNEAKING = 70, 131, 72, 74, 80, 59, 286
YES, NO, UNCLEAR = r'the player can get it: yes', r'the player can get it: no\b', r'the player can get it: unclear'
bounds = s('OBND', bytes(12))

def skyrim():
    g = Game('Skyrim', 'Skyrim.esm', 1.7, 44); r = g.rec
    actor = lambda fid, name, *items, flags=0, template=0, faction=0: r('NPC_', fid, s('EDID', z(name)), bounds, s('ACBS', bytes(18) + struct.pack('<H', flags) + bytes(4)), *([s('SNAM', u32(faction) + bytes(4))] if faction else []),
        *([s('TPLT', u32(template))] if template else []), *([s('COCT', u32(len(items)))] + [s('CNTO', u32(i, 1)) for i in items] if items else []))
    shop = lambda fid, name, its_chest: r('FACT', fid, s('EDID', z(name)), s('DATA', u32(0x4000)), s('VENC', u32(its_chest)))
    said = lambda t: [s('TRDT', bytes(24)), s('NAM1', z(t)), s('NAM2', z('')), s('NAM3', z(''))]
    line = lambda fid, *subs: r('INFO', fid, s('ENAM', bytes(4)), *subs)
    topic = lambda fid, name, quest, n: r('DIAL', fid, s('EDID', z(name)), s('PNAM', f32(50)), s('QNAM', u32(quest)), s('DATA', bytes(4)), s('SNAM', b'CUST'), s('TIFC', u32(n)))
    quest = lambda fid, name: r('QUST', fid, s('EDID', z(name)), s('DNAM', bytes(12)), s('NEXT'), s('ANAM', u32(0)))
    misc = lambda fid, name: r('MISC', fid, s('EDID', z(name)), bounds, s('DATA', struct.pack('<If', 5, 1.0)))
    named = lambda sig, fid, name, *subs: r(sig, fid, s('EDID', z(name)), *subs)
    chest = lambda fid, name, item: r('CONT', fid, s('EDID', z(name)), bounds, s('COCT', u32(1)), s('CNTO', u32(item, 1)), s('DATA', bytes(5)))
    recipe = lambda fid, name, makes, bench, *conds: r('COBJ', fid, s('EDID', z(name)), *conds, s('CNAM', u32(makes)), s('BNAM', u32(bench)), s('NAM1', struct.pack('<H', 1)))
    lines = [
        line(0x830, *said('Anyone but her'), ctda(g, ID, 0x805, op=EQ, value=0), ctda(g, PCSEX, 0)),
        line(0x831, s('DNAM', u32(0x830)), ctda(g, 426, 0x807, op=EQ | OR), ctda(g, 426, 0x808), ctda(g, GLOBAL, 0x804, op=GE)),
        line(0x832, *said('Mixed'), ctda(g, PCSEX, 1), ctda(g, DONE, 0x810, 0, op=EQ | OR), ctda(g, GLOBAL, 0x804), ctda(g, SNEAKING)),
        line(0x833, *said('To her'), ctda(g, ID, 0x805, on=1)),
        line(0x834, *said('By her'), ctda(g, 426, 0x807), ctda(g, ID, 0x805, op=GE))]
    g.plugin('Skyrim.esm', [],
        g.top('KYWD', named('KYWD', 0x801, 'CraftingSmithingArmorTable'), named('KYWD', 0x802, 'CraftingSmithingForge')),
        g.top('GLOB', r('GLOB', 0x804, s('EDID', z('madeGlobal')), s('FNAM', b'f'), s('FLTV', f32(1)))),
        g.top('FACT', shop(0x809, 'madeShopFaction', 0x872), shop(0x8A0, 'madeFarShop', 0x8B0), shop(0x8A1, 'madeTestShop', 0x8B1)),
        g.top('NPC_', actor(0x805, 'madeSorine', 0x852), actor(0x806, 'madeNobody', 0x853), actor(0x890, 'madeDressed'), actor(0x891, 'madeWearer', 0x880, flags=0x100, template=0x890),
            actor(0x892, 'madeFlagOnly', 0x881, flags=0x100), actor(0x893, 'madeFarSeller', faction=0x8A0)),
        g.top('VTYP', named('VTYP', 0x807, 'madeVoiceOne', s('DNAM', b'\0')), named('VTYP', 0x808, 'madeVoiceTwo', s('DNAM', b'\0'))),
        g.top('PERK', r('PERK', 0x803, s('EDID', z('madePerk')), s('DESC', z('')), s('DATA', bytes([0, 0, 1, 1, 0])))),
        g.top('MISC', *[misc(0x850 + i, n) for i, n in enumerate(('madeTempered', 'madeForged', 'madeCarried', 'madeHeldByNobody', 'madeInTestChest', 'madeInChest', 'madeSold', 'madeInVendorBox'))],
            *[misc(0x880 + i, n) for i, n in enumerate(('madeOnPaper', 'madeOnFlagOnly', 'madeSoldFromTest', 'madeSoldByNobody', 'madeByAlias'))]),
        g.top('CONT', chest(0x865, 'madeTestQAChest', 0x854), chest(0x866, 'madeChest', 0x855), chest(0x867, 'madeShopStock', 0x856), chest(0x868, 'madeVendorBox', 0x857), chest(0x8A8, 'madeFarStock', 0x882), chest(0x8A9, 'madeTestStock', 0x883)),
        g.top('COBJ', recipe(0x840, 'madeTemper', 0x850, 0x801), recipe(0x842, 'madeAliasRecipe', 0x884, 0x802, ctda(g, SNEAKING, on=5, which=7)),
            recipe(0x841, 'madeForge', 0x851, 0x802, ctda(g, 448, 0x803, op=EQ | OR), ctda(g, LEVEL, op=GE, value=10), ctda(g, LEVEL, op=GE, value=5), ctda(g, GLOBAL, 0x804))),
        g.top('QUST', quest(0x810, 'madeQuest'), quest(0x811, 'madeOtherQuest')),
        g.top('DIAL', topic(0x820, 'madeTopic', 0x810, len(lines)), g.group(0x820, 7, *lines), topic(0x821, 'madeMovedTopic', 0x810, 0)),
        g.cells(g.cell(0x860, 'TestEnchanted', persistent=[g.placed('REFR', 0x8B0, 0x8A8), g.placed('REFR', 0x8B1, 0x8A9)], temporary=[g.placed('REFR', 0x870, 0x865)]),
                g.cell(0x861, 'madeHall', persistent=[g.placed('ACHR', 0x873, 0x805), g.placed('REFR', 0x872, 0x867), g.placed('ACHR', 0x8B8, 0x891), g.placed('ACHR', 0x8B9, 0x892), g.placed('ACHR', 0x8BA, 0x893)], temporary=[g.placed('REFR', 0x871, 0x866)])))
    g.plugin('Mod.esp', ['Skyrim.esm'],
        g.top('DIAL', topic(0x821, 'madeMovedTopic', 0x811, 0), topic(0x01000820, 'modTopic', 0x810, 1), g.group(0x01000820, 7, line(0x01000830, *said('From the mod')))))
    quest_of = ('dialogue', 'madeQuest')
    g.ask("a quest's topics, by their own quest link, another plugin's too", quest_of, [r'2 topics, 6 lines', r'madeTopic', r'modTopic', r'"From the mod"'], [r'madeMovedTopic', r'No dialogue topic'])
    g.ask('the topic a later plugin gave to another quest', ('dialogue', 'madeOtherQuest'), [r'1 topic\b', r'madeMovedTopic'], [r'madeTopic'])
    g.ask("a line's text", quest_of, [r'"Anyone but her"'], [r'\(no text\)'])
    g.ask('a line that shares another one has its text', ('dialogue', 'madeTopic', '--json'), [r'"sharesLinesOf":\s*"[^"]*000830:Skyrim\.esm', r'"textsAreTheSharedLines":\s*true'])
    g.ask('the one who never says a line is no speaker', quest_of, [r'- "Anyone but her"; if GetIsID\(madeSorine \(000805:Skyrim\.esm\)\) = 0 AND GetPCIsSex\(Male\) = 1'], [r'madeSorine \(000805:Skyrim\.esm\): "Anyone but her"'])
    g.ask('voice types joined with OR are all named, and the rest shown', quest_of, [r'- madeVoiceOne \(000807:Skyrim\.esm\) or madeVoiceTwo \(000808:Skyrim\.esm\): "Anyone but her"; shares the lines of [^;]*; if GetGlobalValue\(madeGlobal \([^)]*\)\) ≥ 1 '])
    g.ask('OR beside AND stands in brackets; a 0 is shown where the function takes one', quest_of,
        [r'"Mixed"; if GetPCIsSex\(Female\) = 1 AND \(GetStageDone\(madeQuest \([^)]*\), 0\) = 1 OR GetGlobalValue\(madeGlobal \([^)]*\)\) = 1\) AND IsSneaking = 1'], [r'IsSneaking\('])
    g.ask('a condition on the target names no speaker', quest_of, [r'- "To her"; if GetIsID\(madeSorine \([^)]*\)\) on Target = 1'])
    g.ask('≥ 1 is as good as = 1, and an actor says more than a voice', quest_of, [r'- madeSorine \(000805:Skyrim\.esm\): "By her"; if GetIsVoiceType\(madeVoiceOne'])
    g.source('a tempering recipe makes nothing', 'madeTempered', [NO, r'improved by recipe madeTemper', r'can get 0,'], [r'Craftable'])
    g.source("a recipe's OR, with the level kept in its run and left out where it stands alone", 'madeForged',
        [YES, r'Craftable \(gated\) \| \(HasPerk\(madePerk \([^)]*\)\) = 1 OR GetLevel ≥ 10\) AND GetGlobalValue\(madeGlobal \([^)]*\)\) = 1 \|', r'conditions: \(HasPerk\([^|]*OR GetLevel ≥ 10\) AND GetLevel ≥ 5 AND GetGlobalValue'])
    g.source('carried by an NPC that is placed', 'madeCarried', [YES, r'carried by NPC madeSorine \([^)]*\), placed in madeHall', r'On NPCs'])
    g.source('carried by an NPC that is placed nowhere', 'madeHeldByNobody', [UNCLEAR, r'carried by NPC madeNobody \([^)]*\), not placed'], [YES])
    g.source('in a chest of a test cell only', 'madeInTestChest', [UNCLEAR, r'placed in TestEnchanted \([^)]*\) \[a test cell'], [YES])
    g.source('in a chest that is placed', 'madeInChest', [YES, r'in container madeChest \([^)]*\), placed in madeHall'])
    g.source("the stock of a faction's chest", 'madeSold', [YES, r'Vendor: madeShopFaction', r"found by the faction's merchant container", r'VENC'])
    g.source('in a box that is only named Vendor, and placed nowhere', 'madeInVendorBox', [UNCLEAR, r'found by its EditorID only'], [YES])
    # ---- GAPS S282
    g.source('in the own list of an NPC that takes its inventory from a template', 'madeOnPaper',
        [NO, r"in the own inventory of NPC madeWearer \([^)]*\), which isn't used: it takes its inventory from its template madeDressed \("], [YES, r'On NPCs', r'NPC skin'])
    g.source('in the list of an NPC with the flag and no template', 'madeOnFlagOnly', [YES, r'carried by NPC madeFlagOnly \([^)]*\), placed in madeHall'], [r"isn't used"])
    g.source("a faction's chest in a test cell, with its seller in the world", 'madeSoldFromTest',
        [YES, r'Vendor: madeFarShop \([^)]*\) \(madeFarSeller \([^)]*\)\) via chest .*? in TestEnchanted \([^)]*\) \[a test cell'], [r'neither a seller'])
    g.source("a faction's chest in a test cell, with no seller anywhere", 'madeSoldByNobody',
        [UNCLEAR, r'Vendor: madeTestShop \([^)]*\) \(no NPC of the faction found\) via chest .*? in TestEnchanted \([^)]*\) \[a test cell', r'neither a seller nor a chest was found outside a test cell'], [YES])
    g.source('a condition on a quest alias says which one', 'madeByAlias', [YES, r'conditions: IsSneaking on QuestAlias 7 = 1'])

def fallout4():
    g = Game('Fallout4', 'Fallout4.esm', 1.0, 131); r = g.rec
    said = lambda t: [s('TRDA', b'\xff' * 4 + bytes([1]) + bytes(5) + struct.pack('<h', 0) + b'\xff' * 8), s('NAM1', z(t)), s('NAM2', z('')), s('NAM3', z('')), s('NAM4', z(''))]
    line = lambda fid, *subs: r('INFO', fid, s('ENAM', bytes(4)), *subs, s('INAM', u32(1)))
    def npc(fid, name, *items, flags=0, **templates):
        """An NPC with a template of its own for each part named (TPTA: base data the eighth, inventory the ninth)."""
        parts = [templates.get({7: 'base', 8: 'inventory'}.get(i), 0) for i in range(13)]
        return r('NPC_', fid, s('EDID', z(name)), bounds, s('ACBS', bytes(14) + struct.pack('<H', flags) + bytes(4)), *([s('TPTA', u32(*parts))] if templates else []),
                 *([s('COCT', u32(len(items)))] + [s('CNTO', u32(i, 1)) for i in items] if items else []))
    topic = lambda fid, name, n: r('DIAL', fid, s('EDID', z(name)), s('PNAM', f32(50)), s('QNAM', u32(0x810)), s('DATA', bytes([0, 1, 5, 0])), s('SNAM', b'CUST'), s('TIFC', u32(n)))
    misc = lambda fid, name: r('MISC', fid, s('EDID', z(name)), bounds, s('DATA', struct.pack('<If', 5, 1.0)))
    key = lambda fid, name: r('KYWD', fid, s('EDID', z(name)))
    recipe = lambda fid, name, makes, category, bench=None: r('COBJ', fid, s('EDID', z(name)), s('FVPA', u32(0x857, 1)), s('CNAM', u32(makes)), *([s('BNAM', u32(bench))] if bench else []), s('FNAM', u32(category)))
    lines = [line(0x830, *said('Stay safe'), ctda(g, SEX, 0), ctda(g, ID, 0x805, value=0), s('TIQS', struct.pack('<hh', -1, 500))),
             line(0x831, s('DNAM', u32(0x830)), ctda(g, ID, 0x805), ctda(g, SNEAKING)),
             line(0x832, *said('On an alias'), ctda(g, SNEAKING, on=5, which=12), ctda(g, SNEAKING, on=4, which=0x804))]
    g.plugin('Fallout4.esm', [],
        g.top('KYWD', key(0x801, 'ModRecipeFilterScrap'), key(0x802, 'madeFilterScrapThings'), key(0x803, 'madeFilterSwords'), key(0x804, 'madeBench')),
        g.top('NPC_', r('NPC_', 0x805, s('EDID', z('madeAda'))), npc(0x870, 'madeRoot', 0x860), npc(0x871, 'madeMiddle', flags=0x100, inventory=0x870),
              npc(0x872, 'madeLast', 0x861, flags=0x180, base=0x870, inventory=0x871)),
        g.top('MISC', *[misc(0x850 + i, n) for i, n in enumerate(('madeScrapped', 'madeScrappedByMod', 'madeBuilt', 'madeAtNoBench'))], misc(0x857, 'madePart'), misc(0x860, 'madeOnRoot'), misc(0x861, 'madeOnLast')),
        g.top('COBJ', recipe(0x840, 'madeRecipeOne', 0x850, 0x801), recipe(0x841, 'madeRecipeTwo', 0x851, 0x802), recipe(0x842, 'madeScrapNamedRecipe', 0x852, 0x803, 0x804), recipe(0x843, 'madeRecipeFour', 0x853, 0x803)),
        g.top('QUST', r('QUST', 0x810, s('EDID', z('madeQuest')), s('DNAM', bytes(12)), s('NEXT'), s('ANAM', u32(0))), g.group(0x810, 10, topic(0x820, 'madeTopic', len(lines)), g.group(0x820, 7, *lines))),
        g.cells(g.cell(0x875, 'madeHaven', persistent=[g.placed('ACHR', 0x876, 0x872)])))
    g.ask("a line's text, and that of a line that shares it", ('dialogue', 'madeQuest'), [r'- "Stay safe"', r'madeAda \(000805:Fallout4\.esm\): "Stay safe"; shares the lines of'], [r'\(no text\)'])
    g.ask('the 0 of a male, and the one who is excluded', ('dialogue', 'madeQuest'), [r'- "Stay safe"; if GetIsSex\(0\) = 1 AND GetIsID\(madeAda \([^)]*\)\) = 0', r'IsSneaking = 1'], [r'IsSneaking\('])
    g.ask('no quest stage is -1', ('dialogue', 'madeQuest'), [r'sets quest stage 500'], [r'stage -1', r'when it begins'])
    g.source("the game's scrap category", 'madeScrapped', [NO, r'taken apart by scrap recipe madeRecipeOne'], [r'Craftable'])
    g.source("a mod's own scrap category", 'madeScrappedByMod', [NO, r'taken apart by scrap recipe madeRecipeTwo'], [r'Craftable'])
    g.source('a recipe that is only named after scrap', 'madeBuilt', [YES, r'Craftable', r'made by madeScrapNamedRecipe \([^)]*\) at madeBench'])
    g.source('a recipe at no bench', 'madeAtNoBench', [UNCLEAR, r'at no bench'], [YES])
    # ---- GAPS S282: madeLast takes its base data from madeRoot and its inventory from madeMiddle, which has madeRoot's
    g.source('an actor reached by the wrong template first, and by the right one after', 'madeOnRoot',
        [YES, r'carried by NPC madeRoot \([^)]*\), placed through madeMiddle \([^)]*\) → madeLast \([^)]*\) in madeHaven'])
    g.source('in the own list of an NPC with a template for its inventory alone', 'madeOnLast', [NO, r"in the own inventory of NPC madeLast \([^)]*\), which isn't used: it takes its inventory from its template madeMiddle \("], [YES])
    g.ask('a condition on a quest alias or a linked reference says which one', ('dialogue', 'madeQuest'),
        [r'"On an alias"; if IsSneaking on QuestAlias 12 = 1 AND IsSneaking on LinkedReference by keyword madeBench \(000804:Fallout4\.esm\) = 1'])
    g.plugin('Mod.esp', ['Fallout4.esm'], g.top('QUST', r('QUST', 0x810, s('EDID', z('madeQuest')), flags=0x4000), g.group(0x810, 10, r('DIAL', 0x820, s('EDID', z('madeTopic')), flags=0x4000))))
    g.ask('a partial form that wins is said to be one, with the version under it', ('dialogue', 'madeTopic'),
        [r"Mod\.esp's partial form over Fallout4\.esm's version", r'\[notes\] 1 topic is shown laid together', r'"Stay safe"'])
    g.ask('the version under it, asked for by its plugin', ('dialogue', 'madeTopic', '--in', 'Fallout4.esm'), [r'"Stay safe"'], [r'partial form'])

def older(name):
    """Oblivion, Fallout 3 and New Vegas: scripts in the records, merchants placed with their chest, creatures."""
    oblivion, vegas = name == 'Oblivion', name == 'FalloutNV'
    g = Game(name, name + '.esm', 1.0 if oblivion else 1.34 if vegas else 0.94, 0 if oblivion else 15); r = g.rec; esm = re.escape(g.main)
    obnd = b'' if oblivion else bounds
    said = lambda t: [s('TRDT', bytes(16 if oblivion else 24)), s('NAM1', z(t)), s('NAM2', z(''))]
    line = lambda fid, quest, *subs: r('INFO', fid, s('DATA', bytes(3 if oblivion else 4)), s('QSTI', u32(quest)), *subs)
    script = lambda text, *refs: [s('SCHR', struct.pack('<IIIII', 0, len(refs), 0, 0, 1 if oblivion else 0x10001)), s('SCTX', text.encode()), *[s('SCRO', u32(x)) for x in refs]]
    misc = lambda fid, n: r('MISC', fid, s('EDID', z(n)), obnd, s('DATA', struct.pack('<if', 5, 1.0)))
    acbs = lambda template=0: s('ACBS', bytes(16) if oblivion else bytes(22) + struct.pack('<H', template))
    actor = lambda sig, fid, n, *subs: r(sig, fid, s('EDID', z(n)), obnd, *subs)
    has_item = lambda item: s('CNTO', u32(item, 1))
    chest = lambda fid, n, item: r('CONT', fid, s('EDID', z(n)), obnd, has_item(item), s('DATA', bytes(5)))
    voice = [] if oblivion else [ctda(g, 427, 0x807, value=0)]
    lines = [line(0x830, 0x810, *said('Anyone but him'), ctda(g, ID, 0x805, value=0), ctda(g, ID, 0x805, value=0, op=FLAG2 if oblivion else 0, on=1), ctda(g, PCSEX, 0), *voice),
             line(0x831, 0x810, *said('Him'), ctda(g, ID, 0x805), ctda(g, SNEAKING), ctda(g, 14, 0, op=GE, value=20)),
             line(0x832, 0x811, *said('Of another quest'))]
    names = ['madeSold', 'madeOnCreature', 'madeOnUnplacedCreature', 'madeReward', 'madeTaken', 'madeOutput', 'madeInput', 'madeMelee', 'madeOnTemplate',
             'madeInTestcell', 'madeInTestimonyHall', 'madeInDlcTest', 'madeSoldInTest', 'madeOnOwnList', 'madeOnGhost', 'madeOnOwnDeath']
    more = ['madeOnRat', 'madeOnTraits', 'madeInFarChest']
    taking = lambda fid, n, flags, template, *subs: actor('CREA', fid, n, acbs(flags), *subs[:1], s('TPLT', u32(template)), *subs[1:])
    leveled = lambda sig, fid, n, ref: r(sig, fid, s('EDID', z(n)), obnd, s('LVLD', b'\0'), s('LVLF', b'\0'), s('LVLO', struct.pack('<hhIhh', 1, 0, ref, 1, 0)))
    death = lambda fid: s('INAM', u32(fid))
    dial = [s('EDID', z('madeTopic')), s('QSTI', u32(0x810)), s('QSTI', u32(0x811)), s('FULL', z('Topic')), s('DATA', bytes(1 if oblivion else 2))]
    stage = lambda n, text, item: [s('INDX', struct.pack('<H', n)), s('QSDT', b'\0'), s('CNAM', z('')), *script(text, 0x14, item)]
    g.plugin(g.main, [], *([] if oblivion else [g.top('VTYP', r('VTYP', 0x807, s('EDID', z('madeVoice')), s('DNAM', b'\0')))]),
        g.top('NPC_', actor('NPC_', 0x805, 'madeGlarthir', acbs()), actor('NPC_', 0x806, 'madeTrainer', acbs()), actor('NPC_', 0x809, 'madeTestVendor', acbs())),
        g.top('CREA', actor('CREA', 0x845, 'madeSkeleton', *([has_item(0x851), acbs()] if oblivion else [acbs(), has_item(0x851)])),
              actor('CREA', 0x846, 'madeUnplaced', *([has_item(0x852), acbs()] if oblivion else [acbs(), has_item(0x852), s('LNAM', u32(0x849))])),
              *([] if oblivion else [actor('CREA', 0x847, 'madeTemplate', acbs(), has_item(0x858)), actor('CREA', 0x848, 'madeFromTemplate', acbs(0x100), s('TPLT', u32(0x847)), has_item(0x85D)),
                                        actor('CREA', 0x84A, 'madeRat', acbs(), has_item(0x8D0)), taking(0x84B, 'madeRatChild', 0x100, 0x84A),
                                        actor('CREA', 0x84C, 'madeBeast', acbs(), death(0x8C0)), taking(0x84D, 'madeGhost', 0x100, 0x84C),
                                        actor('CREA', 0x84E, 'madeDraugr', acbs(), death(0x8C1)), taking(0x84F, 'madeDraugrChild', 1, 0x84E, death(0x8C2))])),
        g.top('LVLI', leveled('LVLI', 0x8C0, 'madeGhostList', 0x85E), leveled('LVLI', 0x8C1, 'madeTraitsList', 0x8D1), leveled('LVLI', 0x8C2, 'madeOwnDeathList', 0x85F)),
        *([g.top('LVLC', leveled('LVLC', 0x8E0, 'madeCreatures', 0x845))] if oblivion else []),
        g.top('MISC', *[misc(0x850 + i, n) for i, n in enumerate(names)], *[misc(0x8D0 + i, n) for i, n in enumerate(more)]),
        *([] if oblivion else [g.top('FLST', r('FLST', 0x849, s('EDID', z('madeMeleeList')), s('LNAM', u32(0x857))))]),
        *([g.top('RCCT', r('RCCT', 0x841, s('EDID', z('madeCampfire')), s('FULL', z('Campfire')), s('DATA', b'\0'))),
           g.top('RCPE', r('RCPE', 0x840, s('EDID', z('madeRecipe')), s('FULL', z('Recipe')), s('DATA', struct.pack('<iIII', 40, 25, 0x841, 0)), s('RCIL', u32(0x856)), s('RCQY', u32(1)), s('RCOD', u32(0x855)), s('RCQY', u32(1))))] if vegas else []),
        g.top('CONT', chest(0x865, 'madeStealthChest', 0x850), chest(0x867, 'madeTestChest', 0x85C), chest(0x868, 'madeFarChest', 0x8D2)),
        g.top('QUST', r('QUST', 0x810, s('EDID', z('madeQuest')), s('DATA', bytes(2 if oblivion else 8)), *stage(40, 'player.additem madeReward 1\r\n', 0x853), *stage(50, '; player.additem madeTaken 1\r\nplayer.removeitem madeTaken 1\r\n', 0x854)),
              r('QUST', 0x811, s('EDID', z('madeOtherQuest')), s('DATA', bytes(2 if oblivion else 8)))),
        g.top('DIAL', r('DIAL', 0x820, *dial), g.group(0x820, 7, *lines)),
        g.cells(g.cell(0x861, 'madeHaven', persistent=[g.placed('REFR', 0x872, 0x865), g.placed('ACHR', 0x873, 0x806, s('XMRC', u32(0x872))), g.placed('ACRE', 0x874, 0x845), g.placed('ACRE', 0x875, 0x845),
                                                      g.placed('REFR', 0x87F, 0x868), *([g.placed('REFR', 0x8E1, 0x8E0)] if oblivion else [g.placed('ACRE', 0x876, 0x848), g.placed('ACRE', 0x8E2, 0x84B), g.placed('ACRE', 0x8E3, 0x84D), g.placed('ACRE', 0x8E4, 0x84F)])]),
                g.cell(0x862, 'testcell', persistent=[] if oblivion else [g.placed('ACRE', 0x8E5, 0x84A)], temporary=[g.placed('REFR', 0x87A, 0x859)]),
                g.cell(0x863, 'TestimonyHall', temporary=[g.placed('REFR', 0x87B, 0x85A)]), g.cell(0x864, 'DLC02TestWeap', temporary=[g.placed('REFR', 0x87C, 0x85B)]),
                g.cell(0x866, 'TestVendorInterior', persistent=[g.placed('REFR', 0x87D, 0x867), g.placed('ACHR', 0x87E, 0x809, s('XMRC', u32(0x87D))), g.placed('ACHR', 0x880, 0x809, s('XMRC', u32(0x87F)))])))
    quest = ('dialogue', 'madeQuest')
    him = rf'madeGlarthir \(000805:{esm}\)'
    g.ask('the one who is excluded is no speaker, and both conditions are shown', quest,
        [rf'- "Anyone but him"; if GetIsID\({him}\) = 0 AND GetIsID\({him}\) on Target = 0 AND GetPCIsSex\(0\) = 1'] + ([] if oblivion else [r'GetIsVoiceType\(madeVoice \([^)]*\)\) = 0']), [rf'{him}: "Anyone but him"'])
    g.ask('the speaker, and a 0 shown only where the function takes a number', quest, [rf'- {him}: "Him"; if IsSneaking = 1 AND GetActorValue\(0\) ≥ 20'], [r'Of another quest'])
    g.source('the chest a placed merchant names as its own', 'madeSold', [YES, r'Vendor: madeTrainer \([^)]*\) \(placed as .*?\) via chest .*?in madeHaven', r"found by the placed merchant's own container", r'XMRC'],
        [r'Papyrus', r'--calls', r'VENC', r'World loot'])
    g.source('carried by a creature that is placed twice', 'madeOnCreature', [YES, r'On creatures', r'carried by creature madeSkeleton \([^)]*\), placed in madeHaven \([^)]*\) ×2'], [r'Used by other records'])
    g.source('carried by a creature that is placed nowhere', 'madeOnUnplacedCreature', [UNCLEAR, r'On creatures', r'not placed'], [YES])
    g.source("a quest's script that gives it to the player", 'madeReward', [YES, r'madeQuest \([^)]*\) gives it at stage 40: player\.additem madeReward 1'])
    g.source("a quest's script that takes it away", 'madeTaken', [UNCLEAR, r'madeQuest \([^)]*\) names it in a script at stage 50'], [YES])
    # ---- GAPS S282
    g.source('in a cell named testcell only', 'madeInTestcell', [UNCLEAR, r'placed in cell testcell \([^)]*\) \[a test cell'], [YES])
    g.source('in a test cell with a prefix', 'madeInDlcTest', [UNCLEAR, r'placed in cell DLC02TestWeap \([^)]*\) \[a test cell'], [YES])
    g.source('in a cell whose name only starts like a test', 'madeInTestimonyHall', [YES, r'placed in cell TestimonyHall'], [r'\[a test cell'])
    g.source('sold by a merchant that stands in a test cell, as its chest does', 'madeSoldInTest',
        [UNCLEAR, r'Vendor: madeTestVendor \([^)]*\) \(placed as .*?\) via chest .*? in TestVendorInterior \([^)]*\) \[a test cell', r'neither a seller nor a chest was found outside a test cell'], [YES])
    g.source('in a chest in the world whose merchant stands in a test cell', 'madeInFarChest', [YES, r'in container madeFarChest \([^)]*\), placed in madeHaven'], [r'Vendor: madeTestVendor'])
    if oblivion:
        m = 0x01000000
        g.plugin('Mod.esp', [g.main], g.top('CREA', actor('CREA', m | 0x901, 'modSkeleton', has_item(m | 0x902), acbs())), g.top('LVLC', leveled('LVLC', 0x8E0, 'madeCreatures', m | 0x901)), g.top('MISC', misc(m | 0x902, 'modItem')))
        g.ask("carried by a creature a mod adds to a master's list, which the master placed", ('sources', 'Mod.esp', '--types', 'MISC', '--item', 'modItem'),
            [YES, r'carried by creature modSkeleton \([^)]*\), placed through madeCreatures \([^)]*\) in madeHaven'])
    if not oblivion:
        g.source('in the own list of a creature that takes its inventory from a template', 'madeOnOwnList', [NO, r"in the own inventory of creature madeFromTemplate \([^)]*\), which isn't used: it takes its inventory from its template madeTemplate \("], [YES, r'On creatures'])
        g.source('each way to a placed creature with its own cells', 'madeOnRat',
            [YES, r'carried by creature madeRat \([^)]*\), placed through madeRatChild \([^)]*\) in madeHaven \([^)]*\); itself in testcell \([^)]*\) \[a test cell'])
        g.source('a death item goes with the traits', 'madeOnTraits', [YES, r'death item of creature madeDraugr \([^)]*\), placed through madeDraugrChild \([^)]*\) in madeHaven'])
        g.source('and not with the inventory', 'madeOnGhost', [UNCLEAR, r'death item of creature madeBeast \([^)]*\), not placed'], [YES, r'madeGhost \('])
        g.source('the own death item of a creature that takes its traits from a template', 'madeOnOwnDeath', [NO, r"in the own death item of creature madeDraugrChild \([^)]*\), which isn't used: it takes its traits, and the death item with them, from its template madeDraugr \("], [YES])
        g.source('in the list of weapons a creature fights with', 'madeMelee', [NO, r'in the list of weapons creature madeUnplaced'], [r'On creatures'])
        g.source('carried by a template, whose inventory a placed creature has', 'madeOnTemplate', [YES, r'carried by creature madeTemplate \([^)]*\), placed through madeFromTemplate \([^)]*\) in madeHaven'])
    if vegas:
        g.source('what a recipe makes', 'madeOutput', [YES, r'Craftable', r'made by madeRecipe \([^)]*\) in recipe category madeCampfire \([^)]*\), needs \w+ 25'], [r'Used by other records'])
        g.source('what a recipe uses up', 'madeInput', [NO, r'consumed by recipe madeRecipe'], [r'Craftable'])

def starfield():
    g = Game('Starfield', 'Starfield.esm', 0.96, 576); r = g.rec
    said = lambda t: [s('TRDA', b'\xff' * 4 + u32(0) + f32(0)), s('NAM1', z(t)), s('NAM2', z('')), s('NAM3', z('')), s('NAM4', z(''))]
    line = r('INFO', 0x830, s('ENAM', bytes(4)), *said('A stage of 500'), ctda(g, SEX, 0), ctda(g, DONE, 0x810, 0, op=EQ | OR), ctda(g, SNEAKING), s('TIQS', struct.pack('<HH', 65535, 500)), s('NAM0', z('')), s('INAM', u32(1)))
    alias = r('INFO', 0x831, s('ENAM', bytes(4)), *said('On an alias'), ctda(g, SNEAKING, on=5, which=23), ctda(g, SNEAKING, on=4, which=0x801), ctda(g, SNEAKING, on=5), ctda(g, SNEAKING, on=5, which=0), s('NAM0', z('')), s('INAM', u32(1)))
    # A weapon's yes or no fields (WFLG): the first is NonPlayable, the fifth CannotDrop
    weapon = lambda fid, name, yes=None: r('WEAP', fid, s('EDID', z(name)), s('WFLG', bytes(int(i == yes) for i in range(12))))
    dead = lambda fid, name, its=0, template=0, flags=0: r('NPC_', fid, s('EDID', z(name)), s('ACBS', bytes(14) + struct.pack('<H', flags)), *([s('INAM', u32(its))] if its else []), *([s('TPLT', u32(template))] if template else []))
    drops = lambda fid, name, item: r('LVLI', fid, s('EDID', z(name)), s('LLCT', b'\1'), s('LVLO', struct.pack('<hhIhh', 1, 0, item, 1, 0)))
    g.plugin('Starfield.esm', [],
        g.top('KYWD', r('KYWD', 0x801, s('EDID', z('madeLink')))),
        g.top('WEAP', weapon(0x840, 'madeEnemiesOnly', 0), weapon(0x841, 'madeStuck', 4), weapon(0x842, 'madeGun'), weapon(0x843, 'madeDropped'), weapon(0x844, 'madeNotDropped')),
        g.top('NPC_', r('NPC_', 0x850, s('EDID', z('madeEnemy')), s('ACBS', bytes(16)), s('COCT', u32(3)), *[s('CNTO', u32(i, 1)) for i in (0x840, 0x841, 0x842)]),
              dead(0x870, 'madeBoss', 0x880), dead(0x871, 'madeBossChild', template=0x870, flags=0x100), dead(0x872, 'madeLook', 0x881), dead(0x873, 'madeLookChild', template=0x872, flags=1)),
        g.top('LVLI', drops(0x880, 'madeBossList', 0x843), drops(0x881, 'madeLookList', 0x844)),
        g.cells(g.cell(0x860, 'madeHaven', persistent=[g.placed('ACHR', 0x861, 0x850), g.placed('ACHR', 0x862, 0x871), g.placed('ACHR', 0x863, 0x873)])),
        g.top('QUST', r('QUST', 0x810, s('EDID', z('madeQuest')), s('DNAM', bytes(12)), s('NEXT'), s('ANAM', u32(0))),
              g.group(0x810, 10, r('DIAL', 0x820, s('EDID', z('madeTopic')), s('PNAM', f32(50)), s('QNAM', u32(0x810)), s('DATA', bytes(4)), s('SNAM', b'CUST'), s('TIFC', u32(2)), s('TIFL', u32(0x830, 0x831))), g.group(0x820, 7, line, alias))))
    g.ask('no quest stage is 65535', ('dialogue', 'madeQuest'), [r'"A stage of 500"', r'sets quest stage 500'], [r'65535', r'when it begins'])
    g.ask('OR in brackets, and a 0 only where the function takes one', ('dialogue', 'madeQuest'), [r'if GetIsSex\(Male\) = 1 AND \(GetStageDone\(madeQuest \([^)]*\), 0\) = 1 OR IsSneaking = 1\)'], [r'IsSneaking\('])
    # ---- GAPS S282
    g.ask('a condition on a quest alias or a linked reference says which one, where it names one', ('dialogue', 'madeQuest'),
        [r'"On an alias"; if IsSneaking on QuestAlias 23 = 1 AND IsSneaking on LinkedReference by keyword madeLink \(000801:Starfield\.esm\) = 1 AND IsSneaking on QuestAlias = 1 AND IsSneaking on QuestAlias 0 = 1'])
    g.ask('the same in the JSON', ('dialogue', 'madeQuest', '--json'), [r'"runOnIndex":\s*23\b', r'"runOnIndex":\s*0\b', r'"runOnKeyword":\s*"madeLink'], [r'"runOnIndex":\s*-1'])
    carried = lambda what, item, has, hasnt=(): g.ask(what, ('sources', 'Starfield.esm', '--item', item, '--only'), has, hasnt)
    carried('a weapon with the yes or no field NonPlayable', 'madeEnemiesOnly', [UNCLEAR, r'WEAP · NonPlayable', r'carried by NPC madeEnemy \([^)]*\), placed in madeHaven \([^)]*\); the item is marked not playable'], [YES])
    carried('a weapon with the yes or no field CannotDrop', 'madeStuck', [UNCLEAR, r'WEAP · CantDrop', r"marked as one that can't be dropped"], [YES])
    carried('a weapon with neither', 'madeGun', [YES, r'carried by NPC madeEnemy'], [r'NonPlayable', r'CantDrop'])
    # ---- GAPS S283: Starfield's death item goes with the Inventory flag, not with Traits as in the games before
    carried('a death item goes with the inventory', 'madeDropped', [YES, r'death item of NPC madeBoss \([^)]*\), placed through madeBossChild \([^)]*\) in madeHaven'])
    carried('and not with the traits', 'madeNotDropped', [UNCLEAR, r'death item of NPC madeLook \([^)]*\), not placed'], [YES, r'madeLookChild \('])

PARTIAL, DELETED, PERSISTENT = 0x4000, 0x20, 0x400
def partial_cells(g):
    """The cells Base.esp has and Mid.esp's partial forms over them (which three games' cells can be), as the two CELL groups: one that
    holds a name and a child of its own; one that holds nothing (in Skyrim not even an EditorID, as DynDOLOD's), and is persistent there."""
    r, b, own = g.rec, 0x01000000, 0x02000000; ed = lambda n: s('EDID', z(n)); data = lambda n: s('DATA', u32(n) if g.name == 'Starfield' else struct.pack('<H', n))
    cell = lambda fid, flags, subs, *placed: r('CELL', fid, *subs, flags=flags) + (g.group(fid, 6, g.group(fid, 9, *placed)) if placed else b'')
    return (g.cells(cell(b | 0x950, 0, [ed('partCell'), s('FULL', z('Under Cell')), data(1), s('XLCN', u32(b | 0x940))], g.placed('REFR', b | 0x952, 0x842)),
                    cell(b | 0x953, PERSISTENT if g.name == 'Skyrim' else 0, [ed('partBare'), s('FULL', z('Bare Cell')), data(5), s('LTMP', u32(b | 0x9F0)), s('XCLW', f32(12.5)), s('XLCN', u32(b | 0x940))])),
            g.cells(cell(b | 0x950, PARTIAL, [ed('partCell'), s('FULL', z('Over Cell'))], g.placed('REFR', own | 0x951, 0x842)),
                    cell(b | 0x953, PARTIAL | PERSISTENT, []) if g.name == 'Skyrim' else cell(b | 0x953, PARTIAL, [ed('partBare')])))
def cell_plugins(g):
    """Skyrim, where only cells can be partial forms: Base.esp and Mid.esp with those."""
    under, over = partial_cells(g)
    g.plugin('Base.esp', [g.main], g.top('LCTN', g.rec('LCTN', 0x01000940, s('EDID', z('partPlace')))), under)
    g.plugin('Mid.esp', [g.main, 'Base.esp'], over)
def partial_plugins(g):
    """Partial forms (GAPS S286): Base.esp's quest, topic, locations and cell; Mid.esp's partial forms over them, and Top.esp's over
    Mid.esp's quest, which it doesn't name as a master."""
    r, b, own = g.rec, 0x01000000, 0x02000000; two = [g.main, 'Base.esp']
    ed = lambda n: s('EDID', z(n))
    text = lambda t: [s('TRDA', b'\xff' * 4 + (bytes([1]) + bytes(5) + struct.pack('<h', 0) + b'\xff' * 8 if g.name == 'Fallout4' else u32(0) + f32(0))), s('NAM1', z(t)), s('NAM2', z('')), s('NAM3', z('')), s('NAM4', z(''))]
    line = lambda fid, t: r('INFO', fid, s('ENAM', bytes(4)), *text(t), *([s('NAM0', z(''))] if g.name == 'Starfield' else []), s('INAM', u32(1)))
    stage = lambda n, entry, *subs: [s('INDX', struct.pack('<HBB', n, 0, 0)), s('QSDT', b'\0'), *subs, s('CNAM', z(entry))]
    data = s('DNAM', struct.pack('<HBBfI', 0, 30, 0, 0, 0) if g.name == 'Fallout4' else struct.pack('<IB3xI', 0, 30, 0))
    topic = lambda fid, flags, *subs: r('DIAL', fid, *subs, flags=flags)
    words = lambda *k: [s('KSIZ', u32(len(k))), s('KWDA', u32(*k))]
    under, over = partial_cells(g)
    # Fallout 4's worldspaces: one partial form holds the map's offset and the bounds and no flags (DATA), the other a name only
    worlds = lambda *w: [g.top('WRLD', *w)] if g.name == 'Fallout4' else []
    place = lambda n: [s('ONAM', f32(n, n + 1, n + 2, n + 3))]; edge = lambda n: [s('NAM0', f32(-4096 * n, -4096 * n)), s('NAM9', f32(4096 * n, 4096 * n))]
    world = lambda fid, n: r('WRLD', b | fid, ed(n), s('FULL', z('Under World')), s('DNAM', f32(-2048, -4096)), *place(1), s('DATA', b'\x01'), *edge(8))
    g.plugin('Base.esp', [g.main],
        g.top('KYWD', r('KYWD', b | 0x960, ed('partWord')), r('KYWD', b | 0x961, ed('partOtherWord'))),
        g.top('LCTN', r('LCTN', b | 0x940, ed('partPlace'), s('FULL', z('Under Place')), *words(b | 0x960), s('PNAM', u32(b | 0x941))), r('LCTN', b | 0x941, ed('partParent'), s('FULL', z('Under Parent')), *words(b | 0x960, b | 0x961))),
        g.top('MISC', r('MISC', b | 0x970, ed('partItem'), *([bounds] if g.name == 'Fallout4' else []), s('DATA', struct.pack('<If', 5, 1.0)))),
        under, *worlds(world(0x954, 'partWorld'), world(0x955, 'partNamedWorld')),
        g.top('QUST', r('QUST', b | 0x910, ed('partQuest'), s('FULL', z('Under Quest')), data, s('NEXT'), *stage(10, 'First entry', ctda(g, SNEAKING)), *stage(20, 'Second entry'), s('ANAM', u32(2)),
                             s('ALST', u32(1)), s('ALID', z('Given')), s('FNAM', u32(0)), s('ALCO', u32(b | 0x970)), s('ALCA', struct.pack('<hH', 0, 0)), s('ALCL', u32(0)), s('ALED')),
              g.group(b | 0x910, 10, topic(b | 0x920, 0, ed('partTopic'), s('FULL', z('Under Topic')), s('PNAM', f32(60)), s('QNAM', u32(b | 0x910)), s('DATA', bytes([0, 1, 5, 0])), s('SNAM', b'CUST'), s('TIFC', u32(1)),
                                                       *([s('TIFL', u32(b | 0x930))] if g.name == 'Starfield' else [])), g.group(b | 0x920, 7, line(b | 0x930, 'A line under')))))
    g.plugin('Mid.esp', two,
        # a list; a name; a field set to its default (a topic's priority of 50); children of its own
        # (one location with a list of its own, one without: it has the list under it, and the EditorID)
        g.top('LCTN', r('LCTN', b | 0x940, ed('partPlace'), *words(b | 0x961, b | 0x960), flags=PARTIAL), r('LCTN', b | 0x941, s('FULL', z('Over Parent')), flags=PARTIAL)),
        over, *worlds(r('WRLD', b | 0x954, ed('partWorld'), *place(5), *edge(9), flags=PARTIAL), r('WRLD', b | 0x955, ed('partNamedWorld'), s('FULL', z('Over World')), flags=PARTIAL)),
        g.top('QUST', r('QUST', b | 0x910, ed('partQuest'), s('FULL', z('Over Quest')), flags=PARTIAL),
              g.group(b | 0x910, 10, topic(b | 0x920, PARTIAL, ed('partTopic'), s('PNAM', f32(50))), g.group(b | 0x920, 7, line(own | 0x930, 'A line from Mid')))))
    g.plugin('Top.esp', two,
        g.top('QUST', r('QUST', b | 0x910, ed('partQuest'), s('NEXT'), *stage(30, 'Third entry', ctda(g, DONE, b | 0x910, 30)), flags=PARTIAL)))

def partial_cell_questions(g):
    sql = lambda what, q, has, hasnt=(), scope='winners': g.ask(what, ('query', q, '--scope', scope), has, hasnt)
    OVER = r"Mid\.esp's partial form over Base\.esp's version"
    # (Skyrim: every field a partial cell holds is shown over the version under it; Fallout 4 and Starfield take nothing of the cell itself, by their code: GAPS S291)
    called = 'Over Cell' if g.name == 'Skyrim' else 'Under Cell'
    sql('a cell: its own children, its name and the location under it', "SELECT Name, Location, Json LIKE '%000951:Mid.esp%' AS mine, Json LIKE '%000952:Base.esp%' AS under FROM Cell WHERE EditorID = 'partCell';", [rf'\| {called} \| 000940:Base\.esp \| 1 \| 0 \|', OVER] + ([] if g.name == 'Skyrim' else [r'takes nothing of a partial cell itself']))
    sql('what stands in it stays, whichever plugin placed it', "SELECT count(*) FROM PlacedObject WHERE FormKey IN ('000951:Mid.esp', '000952:Base.esp');", [r'\| 2 \|'])
    bare = "SELECT EditorID, Name, Flags, LightingTemplate, WaterHeight, Location FROM Cell WHERE "
    whole = r'\| partBare \| Bare Cell \| [^|]*\b[A-Z]\w+[^|]* \| 0009F0:Base\.esp \| 12\.5 \| 000940:Base\.esp \|'
    sql('a cell whose partial form holds nothing: everything is the version under it', bare + "FormKey = '000953:Base.esp';", [whole, OVER])
    sql('the same by its EditorID', bare + "EditorID = 'partBare';", [whole])
    sql('the same among all cells', "SELECT count(*), count(DISTINCT FormKey) FROM Cell WHERE LightingTemplate = '0009F0:Base.esp' AND WaterHeight > 12;", [r'\| 1 \| 1 \|'])
    sql('as each plugin wrote it', "SELECT Plugin, Name, WaterHeight FROM Cell WHERE FormKey = '000953:Base.esp' ORDER BY LoadOrder;", [r'\| Base\.esp \| Bare Cell \| 12\.5 \|\s*\n\| Mid\.esp \| +\| +\|'], [r'laid over'], 'versions')
    g.ask('the same in record', ('record', '000953:Base.esp'), [r'partBare \(000953:Base\.esp\)', r'Bare Cell', r'0009F0:Base\.esp', r'12\.5', r'Shown laid together: ' + OVER])
    g.ask('find and refs give the EditorID of the version under it', ('find', '000953:Base.esp'), [r'partBare \(000953:Base\.esp\)'], [r'\[no EditorID\]'])
    g.ask('the same in refs', ('refs', '000953:Base.esp'), [r'partBare \(000953:Base\.esp\)'], [r'\[no EditorID\]'])
    g.ask('refs: its lighting is still a link of it', ('refs', '000940:Base.esp'), [r"partBare[^\n]*\| Base\.esp \| yes, under Mid\.esp's partial form \|"])
    g.ask("compare: a partial form that holds nothing changes nothing, and the rule is said", ('compare', 'plugin_vs_masters', 'Mid.esp', '000953:Base.esp'), [r'1 changes nothing \(ITM\)', r"the version before it among its plugin's own masters"], [r'\(not there\)'])

def partial_skyrim():
    g = Game('Skyrim', 'Skyrim.esm', 1.7, 44, 'Skyrim-partial')
    g.plugin(g.main, [], g.top('STAT', g.rec('STAT', 0x842, s('EDID', z('madeStatic')))))
    cell_plugins(g); partial_cell_questions(g)

def partial_texts_and_long_ids(g, sql):
    """Whose text it is, where it comes from the version under a partial form; and a partial form that names a light plugin's record by
    an ID above its size (GAPS S219): the game and the header index read the same record, Mutagen another FormKey, and merges nothing."""
    r, b, own, m = g.rec, 0x01000000, 0x02000000, g.main; ed = lambda n: s('EDID', z(n)); words = [s('KSIZ', u32(1)), s('KWDA', u32(0x801))]
    place = lambda fid, n, *subs, flags=0: r('LCTN', fid, *([ed(n)] if n else []), *subs, flags=flags)
    # Loc.esp is localized and has no strings files; Tag.esp isn't, and ships German strings for the ID in its text's tag
    g.plugin('Loc.esp', [m], g.top('LCTN', place(b | 0xC10, 'locPlace', s('FULL', u32(0x77)))), flags=0x80)
    g.plugin('OverLoc.esp', [m, 'Loc.esp'], g.top('LCTN', place(b | 0xC10, 'locPlace', *words, flags=PARTIAL)))
    g.plugin('Tag.esp', [m], g.top('LCTN', place(b | 0xC20, 'tagPlace', s('FULL', z('<ID=00000007>Stored name'))), place(b | 0xC21, 'tagWhole', s('FULL', z('<ID=00000007>Stored name')))),
        g.top('QUST', r('QUST', b | 0xC22, ed('tagQuest'), s('FULL', z('<ID=00000007>Stored name')), s('NEXT'), s('ANAM', u32(0)))))
    g.plugin('OverTag.esp', [m, 'Tag.esp'], g.top('LCTN', place(b | 0xC20, 'tagPlace', *words, flags=PARTIAL)))
    os.makedirs(os.path.join(g.dir, 'Strings'), exist_ok=True); de = z('Deutscher Name')
    open(os.path.join(g.dir, 'Strings', 'Tag_de.strings'), 'wb').write(u32(1, len(de), 7, 0) + de)
    said = [s('TRDA', b'\xff' * 4 + bytes([1]) + bytes(5) + struct.pack('<h', 0) + b'\xff' * 8), s('NAM1', z('A long line')), s('NAM2', z('')), s('NAM3', z('')), s('NAM4', z(''))]
    g.plugin('Light.esl', [m], g.top('LCTN', place(b | 0xD10, 'longPlace', s('FULL', z('Long Under Name')), s('PNAM', u32(b | 0xD11))), place(b | 0xD11, 'longParent')),
        g.top('QUST', r('QUST', b | 0xD12, ed('longQuest'), s('NEXT'), s('ANAM', u32(0))), g.group(b | 0xD12, 10,
            r('DIAL', b | 0xD13, ed('longTopic'), s('PNAM', f32(60)), s('QNAM', u32(b | 0xD12)), s('DATA', bytes([0, 1, 5, 0])), s('SNAM', b'CUST'), s('TIFC', u32(1))), g.group(b | 0xD13, 7, r('INFO', b | 0xD14, s('ENAM', bytes(4)), *said, s('INAM', u32(1)))))), flags=0x200)
    g.plugin('Long.esp', [m, 'Light.esl'], g.top('LCTN', place(b | 0x4D10, 'longPlace', *words, flags=PARTIAL)),
        g.top('QUST', g.group(b | 0xD12, 10, r('DIAL', b | 0x4D13, ed('longTopic'), s('PNAM', f32(70)), flags=PARTIAL))))
    sql("a text left to a localized plugin without its strings: that plugin is named, once", "SELECT EditorID, Name FROM Location WHERE FormKey = '000C10:Loc.esp';", [r'\| locPlace \| +\|', r'Loc\.esp: 1 of the records read names a text by an ID that gives no text'], [r'OverLoc\.esp: 1 of the records'])
    g.ask('the same in record', ('record', 'locPlace'), [r'1 text here has only an ID \(00000077\) that gives no text[^\n]*for Loc\.esp|1 text here has only an ID \(00000077\) that gives no text[^\n]*Strings folder'], [r'OverLoc\.esp\'s strings files'])
    german = ('--scope', 'winners', '--language', 'German')
    sql("a tagged text in German, of a whole record", "SELECT Name FROM Location WHERE EditorID = 'tagWhole';", [r'\| Deutscher Name \|'], (), *german)
    sql("a tagged text in the JSON of a record that can hold others", "SELECT Json ->> '$.Name.Tables.German' FROM Quest WHERE EditorID = 'tagQuest';", [r'\| Deutscher Name \|'], (), *german)
    sql("a tagged text left to the version under it, in German", "SELECT Name FROM Location WHERE EditorID = 'tagPlace';", [r'\| Deutscher Name \|'], (), *german)
    g.ask('the same in record', ('record', 'tagPlace', '--fields', 'Name', '--language', 'German'), [r'Deutscher Name', r"[^r]Tag\.esp isn't localized, but ships strings tables"], [r"OverTag\.esp isn't localized"])
    REFUSED = r"Long\.esp's partial form, as written: [^\n]*Light\.esl's version"
    sql("an ID above a light plugin's size: as written, and why", "SELECT EditorID, Name, ParentLocation FROM Location WHERE FormKey = '000D10:Light.esl';", [r'\| longPlace \| +\| +\|', REFUSED], [r'Long Under Name', r'longPlace \([^)]*\): Long\.esp\'s partial form over'])
    sql('the same by name()', "SELECT 'name: ' || ifnull(name('000D10:Light.esl'), 'none');", [r'\| name: none \|'])
    g.ask('the same in record', ('record', 'longPlace'), [r'longPlace \(000D10:Light\.esl\)', REFUSED.replace(', as written: [^\\n]*', "[^\\n]*can't be laid over anything here: [^\\n]*").replace("Long\\.esp's partial form", "Long\\.esp's version is a partial form")], [r'Long Under Name', r'Shown laid together'])
    g.ask('the same in refs out of it', ('refs', 'longPlace', '--direction', 'out'), [r'madeWord', REFUSED], [r'longParent'])
    g.ask('and into what only the version under it names', ('refs', '000D11:Light.esl'), [r'longPlace[^\n]*\| Light\.esl \| no: Long\.esp wins \|', REFUSED])
    g.ask('the same in find --text', ('find', '--text', 'Long Under Name'), [r"the game uses Long\.esp's version", REFUSED])
    g.ask('the same in dialogue', ('dialogue', 'longTopic'), [r'longTopic', r'priority 70', r'"A long line"', r'partial form'], [r'(?i)laid together:'])

def partial(name):
    """Questions about partial forms: the record the game has where the version that wins is asked for, else as written (GAPS S286)."""
    g = Game('Starfield', 'Starfield.esm', 0.96, 576, 'Starfield-partial') if name == 'Starfield' else Game('Fallout4', 'Fallout4.esm', 1.0, 131, 'Fallout4-partial')
    r, b = g.rec, 0x01000000; two = [g.main, 'Base.esp']; ed = lambda n: s('EDID', z(n)); own = 0x02000000
    g.plugin(g.main, [], g.top('KYWD', r('KYWD', 0x801, ed('madeWord'))), g.top('STAT', r('STAT', 0x842, ed('madeStatic'))))
    partial_plugins(g)
    quest = lambda fid, n, *subs, flags=0: r('QUST', fid, ed(n), *subs, s('NEXT'), *([] if flags else [s('ANAM', u32(0))]), flags=flags)
    low = s('DNAM', struct.pack('<HBBfI', 0, 7, 0, 0, 0) if name == 'Fallout4' else struct.pack('<IB3xI', 0, 7, 0))
    g.plugin('Odds.esp', [g.main], g.top('QUST', quest(b | 0xA71, 'oddGone', s('FULL', z('Gone'))), quest(b | 0xA73, 'oddTwice', s('FULL', z('Read name')), low), quest(b | 0xA74, 'oddDeleted', s('FULL', z('Deleted name')), low)), g.top('LCTN', r('LCTN', b | 0xA72, ed('oddPlace'), s('FULL', z('A place')))))
    odds = [g.main, 'Odds.esp']
    g.plugin('Gone.esp', odds, g.top('QUST', quest(b | 0xA71, 'oddGone', s('FULL', z('Gone')), flags=DELETED)))
    g.plugin('Twice.esp', odds, g.top('KYWD', r('KYWD', own | 0x801, ed('twiceOne')), r('KYWD', own | 0x801, ed('twiceTwo'))), g.top('QUST', quest(b | 0xA73, 'oddTwice', s('FULL', z('Later name')), low)))
    g.plugin('Last.esp', odds, g.top('QUST', quest(own | 0xA70, 'oddNothing', low, flags=PARTIAL), quest(b | 0xA71, 'oddGone', low, flags=PARTIAL), quest(b | 0xA72, 'oddPlace', low, flags=PARTIAL),
        r('QUST', b | 0xA73, ed('oddTwice'), s('NEXT'), flags=PARTIAL), r('QUST', b | 0xA74, ed('oddDeleted'), flags=PARTIAL | DELETED)))
    sql = lambda what, q, has, hasnt=(), *more: g.ask(what, ('query', q, *(more or ('--scope', 'winners'))), has, hasnt)
    LAID = r"Top\.esp's partial form over Mid\.esp's partial form over Base\.esp's version"
    # What the game takes of a partial form, by its code (GAPS S291): nothing of a quest, topic or cell itself, a location's fields, a worldspace's wider bounds
    sql('two partial quests on top of each other: the whole one under them, and why', "SELECT Name, Data_Priority, Plugin FROM Quest WHERE EditorID = 'partQuest';", [r'\| Under Quest \| 30 \| Top\.esp \|', LAID, r'takes nothing of a partial quest itself'], [r'Over Quest'])
    sql('the same by FormKey', "SELECT Name, Data_Priority FROM Quest WHERE FormKey = '000910:Base.esp';", [r'\| Under Quest \| 30 \|'])
    sql('its list is the one of the whole version', "SELECT q.\"Index\", 'entry' FROM Quest_Stages q WHERE q.EditorID = 'partQuest';", [r'\| 10 \| entry \|', r'\| 20 \| entry \|'], [r'\| 30 \| entry'])
    sql('its Json', "SELECT Json ->> '$.Data.Priority' AS p, json_array_length(Json, '$.Stages') AS n FROM Quest WHERE EditorID = 'partQuest';", [r'\| 30 \| 2 \|'])
    sql('Records', "SELECT Name, Type FROM Records WHERE EditorID = 'partQuest';", [r'\| Under Quest \| Quest \|', LAID])
    sql('Conditions: those of its list', "SELECT FunctionName, Field FROM Conditions WHERE EditorID = 'partQuest';", [r'\| IsSneaking \| Stages\[\*\]'], [r'GetStageDone'])
    sql('Links out of it: a list of its own, and the parent of the version under it', "SELECT ToKey, Field FROM Links WHERE FromKey = '000940:Base.esp' ORDER BY 1;", [r'\| 000941:Base\.esp \|', r'\| 000960:Base\.esp \|', r'\| 000961:Base\.esp \|'])
    sql('Links into a record that only the version under it names', "SELECT FromKey, Plugin FROM Links WHERE ToKey = '000941:Base.esp';", [r'\| 000940:Base\.esp \| Mid\.esp \|', r"partPlace \(000940:Base\.esp\): Mid\.esp's partial form over Base\.esp's version"])
    sql('a list view of it', "SELECT Idx, Value FROM Location_Keywords WHERE EditorID = 'partPlace' ORDER BY 1;", [r'\| 0 \| 000961:Base\.esp \|', r'\| 1 \| 000960:Base\.esp \|'])
    sql('a list only the version under it holds', "SELECT Idx, Value FROM Location_Keywords WHERE EditorID = 'partParent' ORDER BY 1;", [r'\| 0 \| 000960:Base\.esp \|', r'\| 1 \| 000961:Base\.esp \|'])
    sql('an EditorID only the version under it holds, with a field and without one', "SELECT (SELECT Name FROM Location WHERE EditorID = 'partParent'), (SELECT count(*) FROM Location WHERE EditorID = 'partParent'), edid('000941:Base.esp');", [r'\| Over Parent \| 1 \| partParent \|'])
    sql("a partial topic's priority isn't taken", "SELECT Priority, Name, Quest FROM DialogTopic WHERE EditorID = 'partTopic';", [r'\| 60(\.0)? \| Under Topic \| 000910:Base\.esp \|', r"Mid\.esp's partial form over Base\.esp's version"])
    sql('each record once', "SELECT count(*), count(DISTINCT FormKey) FROM Quest;", [r'\| 6 \| 6 \|'])
    sql('its name by name()', "SELECT name('000910:Base.esp');", [r'\| Under Quest \|'])
    sql('scope versions: every version as written', "SELECT Plugin, Name, IsWinner FROM Quest WHERE EditorID = 'partQuest' ORDER BY LoadOrder;", [r'\| Base\.esp \| Under Quest \| 0 \|\s*\n\| Mid\.esp \| Over Quest \| 0 \|\s*\n\| Top\.esp \| +\| 1 \|'], [r'laid over'], '--scope', 'versions')
    sql('a plugin named: as it wrote it', "SELECT Name, Plugin FROM Quest WHERE EditorID = 'partQuest';", [r'\| +\| Top\.esp \|'], [r'Over Quest'], '--plugins', 'Top.esp')
    g.ask('record', ('record', 'partQuest'), [r'Under Quest', r'Priority \(DNAM\): 30', r'Shown laid together: ' + LAID, r"takes nothing of a partial quest itself, only the records inside it \(read in the game's code"], [r'Over Quest'])
    g.ask('record: named fields, and the JSON', ('record', 'partQuest', '--fields', 'Name,Data.Priority'), [r'Under Quest', r'30'])
    g.ask('record: a partial location gives its fields', ('record', 'partPlace'), [r'Under Place', r"takes every field a partial location holds"])
    g.ask('record with a plugin named: as written', ('record', 'partQuest', '--plugin', 'Mid.esp'), [r'Over Quest', r'as written'], [r'Priority \(DNAM\): 30'])
    g.ask('the bytes: as written', ('record', 'partQuest', '--view', 'raw'), [r'flags 00004000', r'INDX'], [r'FULL', r'(?i)laid together:'])
    g.ask('verify: as written', ('record', 'partQuest', '--view', 'verify'), [r'(?i)equal|identical|same'], [r'Shown laid together'])
    g.ask('dialogue', ('dialogue', 'partTopic'), [r'"A line under"', r'"A line from Mid"', r"Mid\.esp's partial form over Base\.esp's version", r'priority 60', r'takes nothing of a partial topic itself'], [r'defaults'])
    g.ask('dialogue in one plugin: as written', ('dialogue', 'partTopic', '--in', 'Mid.esp'), [r'"A line from Mid"', r'partial form'], [r'"A line under"', r'(?i)laid together:'])
    g.ask('refs: a link the partial form leaves to the version under it counts', ('refs', '000941:Base.esp'), [r"partPlace[^\n]*\| Base\.esp \| yes, under Mid\.esp's partial form \|"])
    g.ask("refs: a link that stands in a partial quest alone isn't in the game", ('refs', '000910:Base.esp', '--types', 'QUST'), [r'\| Top\.esp \| no: the game takes nothing of a partial quest itself \|'])
    g.ask('refs out of it', ('refs', 'partPlace', '--direction', 'out'), [r'partParent', r'partWord', r'partOtherWord'])
    g.ask('sources: what the quest under the partial forms gives', ('sources', 'Base.esp', '--types', 'MISC', '--item', 'partItem'), [r'partQuest \(000910:Base\.esp\) alias creates it', YES])
    sql('the aliases are the ones under it', "SELECT Name, CreateReferenceToObject_Object FROM Quest_Aliases WHERE EditorID = 'partQuest';", [r'\| Given \| 000970:Base\.esp \|'])
    g.ask('find gives its name', ('find', 'partQuest'), [r'Under Quest'])
    g.ask('find by the name of the version under it', ('find', '000920:Base.esp'), [r'Under Topic'])
    g.ask('find --text: a text the game keeps', ('find', '--text', 'Under Topic'), [r"the game keeps it under Mid\.esp's partial form"])
    g.ask('find --text: a text under two partial quests', ('find', '--text', 'Under Quest'), [r"the game keeps it under Top\.esp's partial form"])
    g.ask('find --text: a text of a partial quest', ('find', '--text', 'Over Quest'), [r'\(the game takes nothing of a partial quest itself\)'])
    g.ask('find --text: a text of a partial location', ('find', '--text', 'Under Parent'), [r"\(Mid\.esp's partial form over it has another\)"])
    partial_cell_questions(g)
    if name == 'Fallout4':
        sql("a partial worldspace: its wider bounds, and every other field of the version under it",
            "SELECT Name, Flags, WorldMapOffsetScale, WorldMapCellOffset, ObjectBoundsMin, ObjectBoundsMax, LandDefaults_DefaultWaterHeight FROM Worldspace WHERE EditorID = 'partWorld';", [r'\| Under World \| \["SmallWorld"\] \| 1(\.0)? \| 2, 3, 4 \| -9, -9 \| 9, 9 \| -4096(\.0)? \|', r'takes only wider bounds of a partial worldspace', r"Mid\.esp's partial form over Base\.esp's version"])
        sql('one with a name only: nothing of it',
            "SELECT Name, Flags, WorldMapOffsetScale, WorldMapCellOffset, ObjectBoundsMin, ObjectBoundsMax, LandDefaults_DefaultWaterHeight FROM Worldspace WHERE FormKey = '000955:Base.esp';", [r'\| Under World \| \["SmallWorld"\] \| 1(\.0)? \| 2, 3, 4 \| -8, -8 \| 8, 8 \| -4096(\.0)? \|'])
        g.ask('the same in record', ('record', 'partWorld'), [r'Under World', r'SmallWorld', r"Shown laid together: Mid\.esp's partial form over Base\.esp's version"])
    g.ask('profile says that it counts them as written', ('profile', 'Location.Name'), [r'(?i)partial form[^\n]*as its plugin wrote it'])
    # ---- what can't be laid over anything is shown as written, and why
    sql('nothing under it', "SELECT Data_Priority FROM Quest WHERE EditorID = 'oddNothing';", [r'\| 7 \|', r'oddNothing[^;]*as written: no version under it'])
    sql('a deleted version under it, and one of another type', "SELECT Name, Data_Priority, EditorID FROM Quest WHERE EditorID IN ('oddGone', 'oddPlace');", [r'\| +\| 7 \| oddGone \|', r'\| +\| 7 \| oddPlace \|', r"Gone\.esp's, is deleted", r"Odds\.esp's, is of another type \(LCTN\)"])
    g.ask('and nothing under it in record', ('record', 'oddNothing'), [r"can't be laid over anything here: no version under it"])
    sql('one that deletes the record: as written, and said', "SELECT Name, Data_Priority, EditorID FROM Quest WHERE FormKey = '000A74:Odds.esp';", [r'\| oddDeleted \|', r"oddDeleted[^;]*as written: it deletes the record"], [r'Deleted name', r'\| 7 \|', r"oddDeleted \([^)]*\): Last\.esp's partial form over"])
    g.ask('the same in record', ('record', '000A74:Odds.esp'), [r'it deletes the record', r"Last\.esp's version is a partial form"], [r'Deleted name', r'Priority \(DNAM\): 7', r'Shown laid together'])
    if name == 'Fallout4': partial_texts_and_long_ids(g, sql)
    # (Twice.esp holds one FormKey twice: the games load it and take the later record, so its other records count as any plugin's)
    sql('a version of a plugin that holds a FormKey twice counts', "SELECT Name, Data_Priority FROM Quest WHERE EditorID = 'oddTwice';", [r'\| Later name \| 7 \|'], [r'Read name', r'left out'])
    g.ask('the same in record', ('record', 'oddTwice'), [r'Later name', r"Last\.esp's partial form over Twice\.esp's version"], [r'refuses'])

def changes(g):
    """One plugin more, which changes records of the main one and has some of its own: records with several versions."""
    r, m = g.rec, 0x01000000   # (one master: its own records are of the second place)
    o = [] if g.name in ('Oblivion', 'Starfield') else [bounds]
    misc = lambda fid, name, *subs: r('MISC', fid, s('EDID', z(name)), *o, *subs, s('DATA', struct.pack('<If', 7, 2.0)))
    g.plugin('Changes.esp', [g.main],
        # (0x805 is an actor in the main plugin: an override of another type, as in a patch built for an older master)
        g.top('MISC', misc(0x805, 'changesNotAnActor'), misc(0x850, 'madeFirstChanged'), misc(m | 0x901, 'changesOwn'), misc(m | 0x902, 'changesOther')),
        g.top('CONT', r('CONT', m | 0x903, s('EDID', z('changesChest')), *o, *([] if g.name in ('Oblivion', 'Fallout3', 'FalloutNV') else [s('COCT', u32(2))]), s('CNTO', u32(0x850, 3)), s('CNTO', u32(m | 0x901, 1)), s('DATA', bytes(5)))),
        g.cells(g.cell(m | 0x904, 'changesCell', persistent=[g.placed('REFR', m | 0x905, m | 0x903)], temporary=[g.placed('REFR', m | 0x906, 0x850), g.placed('REFR', m | 0x907, 0x850)])))

def broken(name):
    """Questions about plugins that can't be used whole: a master that isn't there, one FormID on two records (GAPS S297)."""
    g = Game('Starfield', 'Starfield.esm', 0.96, 576, 'Starfield-broken') if name == 'Starfield' else Game('Fallout4', 'Fallout4.esm', 1.0, 131, 'Fallout4-broken')
    r, b, own, ed = g.rec, 0x01000000, 0x02000000, lambda n: s('EDID', z(n)); word = lambda fid, n, *subs: r('KYWD', fid, ed(n), *subs)
    g.plugin(g.main, [], g.top('KYWD', word(0x801, 'madeWord')))
    head = r('TES4', 0, s('HEDR', struct.pack('<fII', g.hedr, 77, 0x9AB)), s('CNAM', z('made by hand')), s('SNAM', z('what it is for')),
             *[x for m in (g.main, 'Gone.esm') for x in (s('MAST', z(m)), s('DATA', bytes(8)))], s('ONAM', u32(0x801, b | 0x801)), s('TNAM', u32(78, 0x801)), flags=1)
    open(os.path.join(g.dir, 'NoMaster.esm'), 'wb').write(head + g.top('KYWD', word(own | 0x801, 'lostWord')))
    twins = (word(b | 0x801, 'twinOne'), word(b | 0x801, 'twinTwo'), word(b | 0x802, 'twinWord'), word(b | 0x803, 'twinSame', s('FULL', z('First'))), word(b | 0x803, 'twinSame', s('FULL', z('Second'))))
    g.plugin('Twins.esm', [g.main], g.top('KYWD', *twins), g.top('FLST', r('FLST', b | 0x802, ed('twinList')))); file = open(os.path.join(g.dir, 'Twins.esm'), 'rb').read()
    at = lambda what, n=0: [m.start() for m in re.finditer(re.escape(what), file)][n]; place = lambda x, n=0: '0x%X' % at(x, n)
    both = lambda n, *places: [rf'fits 2 records of Twins\.esm', *[rf'\| [^\n]*{n}[^\n]*\b{p}\b' for p in places], r'(?i)by its place']
    # A master that isn't there: the header's plain parts and its bytes
    g.ask("a plugin's header without its master", ('record', 'NoMaster.esm'), [r'isn.t in Data: Gone\.esm', r'made by hand', r'what it is for', r'Master', r'\b77\b', r'(?i)9AB\b|\b2475\b', r'(?i)overridden[^\n]*\b2\b'], [r'Error'])
    g.ask('the same, its bytes', ('record', 'NoMaster.esm', '--view', 'raw'), [r'HEDR +12 ', r'MAST +9 ', r'ONAM +8  01 08 00 00 01 08 00 01'], [r'Error'])
    g.ask('and its record, its bytes', ('record', 'lostWord', '--plugin', 'NoMaster.esm', '--view', 'raw'), [r'lostWord', r'EDID +9 '], [r'Error'])
    if name == 'Starfield': g.ask('the same as JSON: what to ask instead', ('record', 'NoMaster.esm', '--view', 'json'), [r'Error: [^\n]*Gone\.esm', r'Fix: [^\n]*card[^\n]*raw'])
    else: g.ask('the same as JSON', ('record', 'NoMaster.esm', '--view', 'json'), [r'"Author": "made by hand"'], [r'Error'])
    # One FormID on two records: both, each with its place, and each can be named by it
    g.ask('two records of one FormID', ('record', '000801:Twins.esm'), both('twin(One|Two)', place(twins[0]), place(twins[1])), [r'Error'])
    g.ask('the same, its bytes asked for', ('record', '000801:Twins.esm', '--view', 'raw'), both('twin(One|Two)', place(twins[0]), place(twins[1])), [r'Error'])
    g.ask('two of different types', ('record', '000802', '--plugin', 'Twins.esm'), both('twin(Word|List)', place(twins[2])), [r'Error'])
    g.ask('two of one name too: the first by its place', ('record', place(twins[3]), '--plugin', 'Twins.esm'), [r'twinSame', place(twins[3]) + r'\b', r'First'], [r'Second'])
    g.ask('and the second', ('record', place(twins[4]).lower(), '--plugin', 'Twins.esm'), [r'twinSame', place(twins[4]) + r'\b', r'Second'], [r'First'])
    g.ask('the second, its bytes', ('record', place(twins[4]), '--plugin', 'Twins.esm', '--view', 'raw'), [r'53 65 63 6F 6E 64 00'], [r'46 69 72 73 74 00'])
    g.ask('a place where no record starts', ('record', '0x5', '--plugin', 'Twins.esm'), [r'Error: [^\n]*no record[^\n]*0x5\b'])
    # A compressed record whose check value is wrong, as LAND 150FC0:FalloutNV.esm: read all the same, by every question (GAPS S293)
    plain = ed('packedWord') + s('FULL', z('Packed name')); packed = zlib.compress(plain); packed = packed[:-4] + bytes(4)
    g.plugin('Packed.esp', [g.main], g.top('KYWD', r('KYWD', b | 0x820, u32(len(plain)), packed, flags=0x40000), word(b | 0x821, 'plainWord', s('FULL', z('Plain name')))))
    g.ask('a record whose check value is wrong: found by name and read', ('record', 'packedWord'), [r'Name \(FULL\): Packed name'], [r'Error'])
    g.ask('the same in the search for a subrecord', ('profile', '--subrecords', 'FULL', '--in', 'Packed.esp'), [r'\| FULL \| KYWD \| 2 \| 2 \|'], [r"couldn't be read|not counted|n't counted"])
    g.ask('and in the lengths of it', ('profile', '--subrecords', 'FULL', '--lengths', '--detail', '--in', 'Packed.esp'), [r'11 bytes x1 [^\n]*12 bytes x1 '], [r"n't counted"])
    # The strings files of a localized plugin (GAPS S294): a number no file has, a list of numbers out of order
    os.makedirs(os.path.join(g.dir, 'Strings'), exist_ok=True)
    def strings(file, *texts):
        body, places = b'', []
        for i, t in texts: places.append((i, len(body))); body += (u32(len(z(t))) if 'lstrings' in file else b'') + z(t)
        open(os.path.join(g.dir, 'Strings', file), 'wb').write(u32(len(texts), len(body)) + b''.join(u32(*x) for x in places) + body)
    named = lambda n, *at: g.plugin(n, [g.main], g.top('KYWD', *[word(b | 0x810 + i, f'said{i}', s('FULL', u32(a))) for i, a in enumerate(at)]), flags=0x80)
    named('Wrong.esp', 1, 0x55, 2); named('Right.esp', 1, 2); named('NoFiles.esp', 1)
    for n, order in (('Wrong', (1, 2, 9, 4, 5, 6, 7, 8)), ('Right', (1, 2, 4, 5, 6, 7, 8, 9))):
        strings(f'{n}_en.strings', (2, 'Two'), (1, 'One')); strings(f'{n}_de.strings', (1, 'Eins'), (2, 'Zwei'))
        strings(f'{n}_en.dlstrings', *[(i, f'Text {i}') for i in order]); strings(f'{n}_en.ilstrings', (3, 'Three'))
    g.ask('strings files with a number out of order and a text that is nowhere', ('check', 'Wrong.esp'), [r'ERROR \| The numbers in its strings files rise \| 1 \|', r'(?i)Wrong_en\.dlstrings: 1 number of 8[^\n]*00000004 after 00000009; [^\n]*misses 1 text', r'ERROR \| Its texts are in its strings files \| 1 \|', r'said1 [^\n]*Name: [^\n]*00000055'], [r'Wrong_en\.strings:', r'said[02] [^\n]*no strings file'])
    g.ask('strings files as they should be', ('check', 'Right.esp'), [r'PASS \| The numbers in its strings files rise \| 0 \|[^\n]*4 strings files', r'PASS \| Its texts are in its strings files \| 0 \|'])
    g.ask('a localized plugin without any', ('check', 'NoFiles.esp'), [r'NOT RUN \| The numbers in its strings files rise', r'ERROR \| Its texts are in its strings files', r'has no strings files: none named NoFiles_'])
    g.ask("a plugin that isn't localized", ('check', 'Twins.esm'), [r'No FormKey is used twice'], [r'strings files rise'])
    # Every record whose subrecord has a length (GAPS S299), and what a header lists, one row each (S295)
    g.ask('the records with a subrecord of one length', ('profile', '--subrecords', 'FULL', '--lengths', '--length', '12', '--in', 'Packed.esp'), [r'\| packedWord \(000820:Packed\.esp\) \| KYWD \| Packed\.esp \| FULL \| 12 \|'], [r'plainWord'])
    g.ask('of a range of lengths', ('profile', '--subrecords', 'FULL', '--length', '0-11', '--in', 'Packed.esp'), [r'\| plainWord [^\n]*\| FULL \| 11 \|'], [r'\| packedWord'])
    g.ask('of none that is there', ('profile', '--subrecords', 'FULL', '--length', '>12', '--in', 'Packed.esp'), [r'0 rows', r'None: the lengths they do have'], [r'\| packedWord'])
    g.ask('of something that is no length', ('profile', '--subrecords', 'FULL', '--length', 'long', '--in', 'Packed.esp'), [r'Error: [^\n]*--length', r'Fix: [^\n]*8-16'])
    stored = '01000801' if name == 'Starfield' else '000801:Gone\\.esm'
    g.ask('the records headers list as overridden', ('query', 'SELECT p.Plugin, j.value FROM Plugins p, json_each(p.OverriddenForms) j;'), [rf'\| NoMaster\.esm \| 000801:{g.main[:-4]}\.esm \|', rf'\| NoMaster\.esm \| {stored} \|'], [r'\| Twins'])
    g.ask('and those of a type the game keeps', ('query', "SELECT p.Plugin, j.value ->> 'FormType' AS T, j.value ->> 'Form' AS F FROM Plugins p, json_each(p.TransientForms) j;"), [rf'\| NoMaster\.esm \| 78 \| 000801:{g.main[:-4]}\.esm \|'])
    now, g.fv = g.fv, 44; old = word(b | 0x830, 'oldWord'); g.fv = now
    g.plugin('Old.esp', [g.main], g.top('KYWD', old, word(b | 0x831, 'newWord'), word(b | 0x832, 'newerWord')))
    g.ask('the form versions of every type', ('profile', '--versions', '--in', 'Old.esp,Twins.esm'), [rf'\| KYWD \| 8 \| 2 \| {now}: 7; 44: 1 \| 44: oldWord ', rf'\| FLST \| 1 \| 1 \| {now}: 1 \|'])
    # One number of a point (GAPS S304)
    g.ask('the numbers of a point', ('query', "SELECT part('6, 0, -126', 3) AS z, part('1.5, 2', 1) AS x, part('1, 2', 3) AS third, part(NULL, 1) AS empty, typeof(part('6, 0', 1)) AS kind;"), [r'\| -126 \| 1\.5 \|  \|  \| integer \|'])
    # A master's table of cell places (GAPS S295): made for this file, and after the cells moved
    unit = 100.0 if name == 'Starfield' else 4096.0
    def world(file, moved):
        cell = lambda fid, n, x, more=b'': r('CELL', fid, ed(n), s('DATA', u32(0) if name == 'Starfield' else bytes(2)), s('XCLC', struct.pack('<iiI', x, 0, 0)), more)
        def whole(table, more=b''):
            w = r('WRLD', b | 0x840, ed('madeWorld'), *([s('NAM9', bytes(4))] if name == 'Starfield' else []), s('NAM0', f32(0, 0)), s('NAM9', f32(2 * unit, 0)), s('OFST', u32(*table)))
            cells = g.group(0, 4, g.group(0, 5, cell(b | 0x841, 'cellOne', 0, more), cell(b | 0x842, 'cellTwo', 1)))
            return g.top('WRLD', w, g.group(b | 0x840, 1, r('CELL', b | 0x843, ed('cellKept'), s('DATA', u32(0) if name == 'Starfield' else bytes(2)), flags=0x400), cells))
        blob = whole((0, 0, 0)); start = blob.index(b'WRLD', 24); near = lambda t: blob.rindex(b'CELL', 0, blob.index(t)) - start
        g.plugin(file, [g.main], whole((near(b'cellOne'), near(b'cellTwo'), 0), s('FULL', z('A longer name')) if moved else b''), flags=1)
    world('World.esm', False); world('Stale.esm', True)
    g.ask("a master's table of cell places", ('check', 'World.esm'), [r'PASS \| Its tables of cell places are right \| 0 \|[^\n]*1 table looked at, 2 places set'])
    g.ask('the same after its cells moved', ('check', 'Stale.esm'), [r'ERROR \| Its tables of cell places are right \| 1 \|', r"madeWorld [^\n]*1 of the 2 places its table gives isn't that cell's, and 1 of its 2 outdoor cells isn't in the table[^\n]*first at 1, 0"])
    # Names an earlier BethAgent had (renamed-names.tsv)
    if name == 'Starfield':
        g.ask('a column by the name it had in 1.0.7', ('query', 'SELECT EditorID, FootstepExplosion FROM Impact;'), [r'Error: Impact has no column "FootstepExplosion": FootstepExplosion is called NAM3 since BethAgent 1\.1', r'Fix: write NAM3'])
        g.ask('the same in describe', ('describe', 'Race.MorphRace'), [r'MorphRace is called NAM8 since BethAgent 1\.1'])
        g.ask('and alone', ('describe', 'MorphRace'), [r'"MorphRace" now[^\n]*MorphRace is called NAM8 since BethAgent 1\.1', r'Fix: the nearest real names: NAM8\.'])
        g.ask('and in profile', ('profile', 'Race.MorphRace'), [r'Fix: the nearest real names: NAM8 \(MorphRace is called NAM8 since BethAgent 1\.1\)'])
    # Two files byte by byte (GAPS S290): what a comparison by field doesn't show, and a master that isn't there
    out = os.path.join(work, name + '-copies'); os.makedirs(out); mine = open(os.path.join(g.dir, 'NoMaster.esm'), 'rb').read()
    def copy(n, *swaps):
        c = mine
        for x, y in swaps: assert c.count(x) == 1 and len(x) == len(y); c = c.replace(x, y)
        open(os.path.join(out, n), 'wb').write(c); return os.path.join(out, n)
    g.ask('the same file twice, a master of it gone', ('compare', 'plugins', 'NoMaster.esm', copy('NoMaster.esm'), '--bytes'), [r'1 record is the same to the last byte, 0 differ', r'headers \(TES4\) are the same'], [r'Error', r'\| Record \|'])
    g.ask('one letter and one header number changed', ('compare', 'plugins', 'NoMaster.esm', copy('Changed.esm', (z('lostWord'), z('lostWorm')), (z('made by hand'), z('made by hard'))), '--bytes'),
          [r'0 records are the same to the last byte, 1 differ', r'\| the plugin header \| TES4 \| CNAM \| 10 \| 6E 64 00 \| 72 64 00 \|', r'\| lostWord [^\n]*\| KYWD \| EDID \| 7 \| 64 00 \| 6D 00 \|'], [r'Error'])
    raw = r('KYWD', b | 0x820, plain); z1 = zlib.compress(plain, 1); z9 = zlib.compress(plain, 9)
    g.plugin('PackedA.esp', [g.main], g.top('KYWD', r('KYWD', b | 0x820, u32(len(plain)), z1, flags=0x40000), raw.replace(u32(b | 0x820), u32(b | 0x821)), word(b | 0x822, 'onlyHere')))
    g.plugin('PackedB.esp', [g.main], g.top('KYWD', raw.replace(u32(b | 0x820), u32(b | 0x821)), r('KYWD', b | 0x820, u32(len(plain)), z9 + bytes(3), flags=0x40000), word(b | 0x823, 'onlyThere')))
    g.ask('packed another way, in another order, only in one', ('compare', 'plugins', 'PackedA.esp', 'PackedB.esp', '--bytes'),
          [r'1 record is the same to the last byte, 1 differ \(1 of them only in how their data is compressed\), only in a: 1, only in b: 1; 1 come in another order', r'packedWord[^\n]*how the data is stored', r'onlyHere[^\n]*isn.t there', r'onlyThere[^\n]*isn.t there'], [r'Error'])
    # The structured form of a long list comes in pages (GAPS S300)
    g.plugin('Many.esp', [g.main], g.cells(*[g.cell(b | 0x900 + i, f'manyCell{i:05}', persistent=[g.placed('REFR', b | 0x4000 + i, 0x801)]) for i in range(1500)]))
    g.pages('every group of a plugin, structured', ('profile', '--groups', '--list', '--in', 'Many.esp'), lambda o: [x['offset'] for x in o['groups']], 4503)
    g.pages('every value of a subrecord, structured', ('profile', '--subrecords', 'EDID', '--values', '--detail', '--in', 'Many.esp'), lambda o: [v['value'] for p in o['places'] for v in p['values']], 1500)
    g.pages('every record of a length, structured', ('profile', '--subrecords', 'EDID', '--length', '14', '--in', 'Many.esp'), lambda o: [x['formKey'] for x in o['rows']], 1500)
    g.ask('a place without a plugin', ('record', place(twins[3])), [r'Error: [^\n]*', r'Fix: [^\n]*plugin'])
    # One of the plugins that hold a record can't be read (GAPS S309): the others are compared all the same, and its row says why
    g.plugin('Orphan.esp', [g.main, 'Gone.esm'], g.top('KYWD', word(0x801, 'madeWord', s('FULL', z('Orphan name')))))
    g.ask('versions of a record that a plugin without its master holds too', ('compare', 'versions', '000801:' + g.main), [r'- ' + g.main.replace('.', r'\.') + r' \([^\n]*the first version', r'- Orphan\.esp \(not loaded'] + ([r"Orphan\.esp[^\n]*Gone\.esm isn't in Data"] if name == 'Starfield' else []), [r'Error'])

def added(name):
    """Questions about records the game doesn't take whole from the last plugin: lists that add up, settings found by name (GAPS S292)."""
    sf = name == 'Starfield'; g = Game(name, name + '.esm', *((0.96, 576) if sf else (1.0, 131)), name + '-added')
    r, b, own, ed = g.rec, 0x01000000, 0x02000000, lambda n: s('EDID', z(n)); CODE = r"read in the game's code"; HELLO = 125 if sf else 88   # (82: RechargeExit, as on 0048EB:Fallout4.esm)
    special = lambda *e: b''.join(u32(t, ref, 0x850) + bytes(8 if sf else 4) for t, ref in e); npc = lambda *e: b''.join(u32(n, ref, 0x850) for n, ref in e)
    place = lambda *subs: r('LCTN', 0x850, ed('madePlace'), *subs, s('FULL', z('Made place')))
    setting = lambda fid, n, v: r('GMST', fid, ed(n), s('DATA', struct.pack('<f', v)))
    topic = lambda number, *lines: r('DIAL', 0x860, ed('madeTopic'), s('PNAM', struct.pack('<f', 50.0)), s('QNAM', u32(0x870)), s('DATA', struct.pack('<BBH', 0, 7, number)), s('SNAM', b'HELO'), s('TIFC', u32(len(lines))), *([s('TIFL', u32(*lines))] if sf else []))
    line = lambda fid: r('INFO', fid, s('ENAM', bytes(4)))
    many = lambda n: r('LVLI', 0x880, ed('madeMany'), s('LVLD', bytes(4 if sf else 1)), s('LVLF', bytes(2 if sf else 1)), s('LLCT', bytes([n % 256])), *[s('LVLO', struct.pack('<HHIHH', 1, 0, 0x801, 1, 0))] * n)
    quest = lambda dial, *lines: g.top('QUST', r('QUST', 0x870, ed('madeQuest'), s('DNAM', bytes(12)), s('NEXT'), s('ANAM', u32(0))), g.group(0x870, 10, dial, *([g.group(0x860, 7, *lines)] if lines else [])))
    g.plugin(g.main, [], g.top('KYWD', r('KYWD', 0x801, ed('madeWord'))), g.top('GMST', setting(0x810, 'fMadeSetting', 1.5), setting(0x811, 'fMadeOther', 7.0)),
             g.top('LCTN', place(s('LCSR', special((0x901, 0x911), (0x901, 0x912))), s('LCUN', npc((0x921, 0x931))))), g.top('LVLI', many(3)),
             quest(topic(HELLO, 0x861, 0x862), line(0x861), line(0x862)))
    # The second takes one reference out and adds one; the last names one the first has, again, and one of its own
    g.plugin('Second.esp', [g.main], g.top('GMST', setting(b | 0x810, 'fMadeSetting', 2.5)), g.top('LCTN', place(s('RCSR', u32(0x912)), s('ACSR', special((0x902, 0x913))), s('ACUN', npc((0x922, 0x932))))),
             quest(topic(HELLO, 0x861, 0x862, b | 0x863), line(b | 0x863)))
    g.plugin('Last.esp', [g.main], g.top('GMST', setting(0x811, 'fMadeOther', 8.0)), g.top('LCTN', place(s('LCSR', special((0x901, 0x911), (0x901, 0x914))))), g.top('LVLI', many(300)), quest(topic(HELLO - 6, 0x862, 0x861)))
    # A location: 0911 and 0914 of the last, 0913 of the second; both NPCs
    g.ask("a location's lists add up", ('record', 'madePlace'), [r'Read from Last\.esp', CODE, r'3 special references, 2 unique NPCs from 3 plugins', r"Last\.esp's version, the last, has 2 special references"])
    g.ask('the same added up', ('record', 'madePlace', '--view', 'game'), [r'3 special references, 2 unique NPCs', r'\| special reference \|[^\n]*000911[^\n]*\| Last\.esp \|', r'000913[^\n]*\| Second\.esp \|', r'000914[^\n]*\| Last\.esp \|', r'\| unique NPC \|[^\n]*000921', r'000922'], [r'\|[^\n]*000912'])
    g.ask('and one plugin named: as it wrote it', ('record', 'madePlace', '--plugin', 'Second.esp'), [r'Made place'], [CODE])
    lists = 'MasterSpecialReferences' if sf else 'LocationRefTypeReferencesStatic'
    g.ask('the same in a query', ('query', f'SELECT count(*) FROM Location_{lists};'), [r'\| 2 \|', CODE, r'view "game"'])
    # A setting: two records of one name, the later plugin's counts; one that is overridden as any record says nothing
    g.ask('a setting two records set', ('record', '000810:' + g.main), [CODE, r'2 records are called fMadeSetting', r'000810:Second\.esp in Second\.esp, 2\.5'])
    g.ask('the one that counts', ('record', '000810:Second.esp'), [r'the one loaded last counts, this one'])
    g.ask('both, with their values', ('record', '000810:Second.esp', '--view', 'game'), [rf'\| fMadeSetting \(000810:{g.main[:-4]}\.esm\) \| {g.main[:-4]}\.esm \| 1\.5 \| no \|', r'\| Second\.esp \| 2\.5 \| yes \|'])
    g.ask('the setting by its name', ('record', 'fMadeSetting'), [r'None was picked', CODE, r'000810:Second\.esp in Second\.esp'])
    g.ask('and what the game has of it', ('record', 'fMadeSetting', '--view', 'game'), [r'\| Second\.esp \| 2\.5 \| yes \|'], [r'None was picked'])
    g.ask('a setting one record sets', ('record', 'fMadeOther'), [r'Read from Last\.esp'], [CODE])
    g.ask('settings in a query', ('query', 'SELECT EditorID, Data FROM GameSettingFloat;'), [CODE, r'1 name is on several winning records', r'fMadeSetting: '])
    # A topic: the letters say Hello, the number of the last says otherwise; in Starfield its list of lines lacks one
    g.ask('a topic whose number is out of date', ('record', 'madeTopic'), [r'its four letters \(HELO: Hello, Misc\)', CODE], [])
    g.ask('one whose number is right', ('record', 'madeTopic', '--plugin', 'Second.esp'), [r'madeTopic'], [CODE])
    if sf:
        g.ask("a topic's lines", ('record', 'madeTopic'), [r"1 of its 3 lines isn't in the list of Last\.esp"])
        g.ask('and their order', ('record', 'madeTopic', '--view', 'game'), [r'\| 1 \| [^\n]*000862[^\n]*\| yes \|', r'\| 2 \| [^\n]*000861[^\n]*\| yes \|', r'\| 3 \| [^\n]*000863:Second\.esp[^\n]*\| no'])
    g.ask('a leveled list with more entries than the game counts', ('record', 'madeMany'), [r'300 entries', r'only the last 44 are left', CODE])
    g.ask('one with few', ('record', 'madeMany', '--plugin', g.main), [r'madeMany'], [CODE])
    g.ask('the view of a type without such a rule', ('record', 'madeWord', '--view', 'game'), [r'Error: nothing is known[^\n]*', r'Fix: [^\n]*card'])

def old_forms(name):
    """Records of an older form, which Mutagen reads into today's fields (its rebuild.9): what they hold no byte for, and numbers that
    stand for records (GAPS S312)."""
    if name == 'Skyrim':
        g = Game('Skyrim', 'Skyrim.esm', 1.7, 44, 'Skyrim-old'); r, ed = g.rec, lambda n: s('EDID', z(n))
        g.fv = 31; short = r('LGTM', 0x801, ed('shortLight'), s('DATA', bytes(72))); g.fv = 44
        g.plugin(g.main, [], g.top('LGTM', short, r('LGTM', 0x802, ed('fullLight'), s('DATA', bytes(92)), s('DALC', bytes(32)))))
        g.ask('a light template of 72 bytes: what it holds nothing for', ('record', 'shortLight', '--fields', 'AmbientColors.Scale'), [r'AmbientColors\.Scale[^\n]*not held by this record[^\n]*72 bytes of DATA'], [r'the default'])
        g.fv = 28; old = r('EXPL', 0x811, ed('oldBang'), s('DATA', struct.pack('<fff', 240, 0, 1024) + u32(0, 0, 0x145) + struct.pack('<f', 1024) + u32(0, 0, 0, 5))); g.fv = 44
        g.plugin('Old.esp', [g.main], g.top('EXPL', old))
        g.ask("an old explosion's light and sound level, at their default: their own bytes", ('record', 'oldBang', '--fields', 'Light,SoundLevel', '--view', 'evidence'),
              [r'Light = Null[^\n]*\n[^\n]*DATA, offset 12, 4 bytes: 00 00 00 00', r'SoundLevel = Loud[^\n]*\n[^\n]*DATA, offset 36, 4 bytes: 00 00 00 00'], [r'offset 0, 4 bytes', r'ends before this field'])
        zero = struct.pack('<f', -0.0)
        g.plugin('Zero.esp', [g.main], g.top('MISC', r('MISC', 0x01000820, ed('minusZero'), s('OBND', bytes(12)), s('DATA', u32(5) + zero)), r('MISC', 0x01000821, ed('topBit'), s('OBND', bytes(12)), s('DATA', u32(0x80000000) + zero))))
        g.ask('a decimal that is minus zero, which Mutagen writes as zero', ('record', 'minusZero', '--view', 'verify'), [r'equal \([^\n]*1 decimal is -0\.0 in the file, which Mutagen writes as 0\.0'], [r'NOT equal'])
        g.ask('beside a whole number that begins the same', ('record', 'topBit', '--view', 'verify'), [r'equal \([^\n]*1 decimal is -0\.0'], [r'NOT equal'])
        g.ask('one of today', ('record', 'fullLight', '--fields', 'AmbientColors.Scale'), [r'AmbientColors\.Scale = 0'], [r'not held'])
        return
    g = Game('Fallout4', 'Fallout4.esm', 1.0, 60, 'Fallout4-old'); r, ed = g.rec, lambda n: s('EDID', z(n))
    leg = lambda fid, n: r('COBJ', fid, ed(n), ctda(g, 14, 0xB4))
    g.plugin(g.main, [], g.top('AVIF', r('AVIF', 0x370, ed('madeLeg')), r('AVIF', 0x36F, ed('madeHand'))), g.top('EQUP', r('EQUP', 0x810, ed('madeSlot'), s('DATA', u32(0)), s('ANAM', u32(0xB3)))), g.top('COBJ', leg(0x820, 'oldLeg')))
    g.fv = 131
    g.plugin('Today.esp', [g.main], g.top('COBJ', r('COBJ', 0x01000821, ed('newLeg'), ctda(g, 14, 0x370)), leg(0x01000822, 'notALeg')))
    g.ask('an old condition names an actor value by its number', ('record', 'oldLeg', '--fields', 'Conditions'), [r'madeLeg \(000370:Fallout4\.esm\)'], [r'0000B4'])
    g.ask('who points at that actor value', ('refs', 'madeLeg'), [r'oldLeg \(000820:Fallout4\.esm\)', r'newLeg \(000821:Today\.esp\)'], [r'notALeg'])
    g.ask('the same in a query', ('query', "SELECT FromKey FROM Links WHERE ToKey = '000370:Fallout4.esm' ORDER BY 1;"), [r'000820:Fallout4\.esm', r'000821:Today\.esp'], [r'000822'])
    g.ask('an old equip slot', ('refs', 'madeHand'), [r'madeSlot \(000810:Fallout4\.esm\)'])

def rules(name):
    """What a record says and the game doesn't do: each rule of check broken once, with a record beside it that keeps it."""
    v = {'Starfield': (0.96, 576), 'Fallout4': (1.0, 131), 'Fallout3': (0.94, 15), 'FalloutNV': (1.34, 15)}[name]; f4, sf, old = name == 'Fallout4', name == 'Starfield', name.startswith('Fallout') and name != 'Fallout4'
    g = Game(name, name + '.esm', *v, name + '-rules'); r, b, ed = g.rec, 0x01000000, lambda n: s('EDID', z(n)); CODE = r"read in the game's code"
    where = lambda *a: s('DATA', bytes(24)); at = 32 if f4 or sf else 36; shot = lambda flags, boom: s('PROD' if sf else 'DNAM' if f4 else 'DATA', struct.pack('<I', flags) + bytes(at - 4) + u32(boom) + bytes(89 if sf else 57 if f4 else 44))
    pkcu = lambda template, version: s('PKCU', u32(0, template, version)); ref = lambda fid, n, x: r('REFR', fid, ed(n), s('NAME', u32(0x801)), s('DATA', f32(x, 0, 0, 0, 0, 0)))
    info = lambda fid, *more: r('INFO', fid, s('DATA', bytes(4)), s('QSTI', u32(0x870)), *more)
    dial = [] if not old else [g.top('QUST', r('QUST', 0x870, ed('madeQuest'), s('DATA', bytes(8)))), g.top('DIAL', r('DIAL', 0x860, ed('madeTopic'), s('QSTI', u32(0x870)), s('DATA', bytes(2))), g.group(0x860, 7, info(0x861), info(0x862), info(0x863)))]
    g.plugin(g.main, [], g.top('KYWD', r('KYWD', 0x801, ed('madeWord'))), g.top('EXPL', r('EXPL', 0x802, ed('madeBoom'))), *([g.top('PACK', r('PACK', 0x871, ed('madeUser'), pkcu(0x872, 2)), r('PACK', 0x872, ed('madeTemplate'), pkcu(0, 2)))] if not old else []),
             *dial, g.cells(g.cell(0x880, 'madeCell', temporary=[ref(0x881, 'madeMoved', 1.0), ref(0x882, 'madeListed', 1.0)])))
    # A master that changes two placed objects and lists one (the older games' and Starfield's rule too)
    def master(n, listed, *groups):
        g.plugin(n, [g.main], *groups, flags=1); p = os.path.join(g.dir, n); c = open(p, 'rb').read(); size = struct.unpack_from('<I', c, 4)[0]; onam = s('ONAM', u32(*listed))
        open(p, 'wb').write(c[:4] + u32(size + len(onam)) + c[8:24 + size] + onam + c[24 + size:])
    master('Lists.esm', (0x882,), g.cells(g.cell(0x880, 'madeCell', temporary=[ref(0x881, 'madeMoved', 2.0), ref(0x882, 'madeListed', 2.0)])))
    g.ask('a placed object a master changes and does not list', ('check', 'Lists.esm', '--what', 'rules'), [r'1 record in 1 plugin breaks one', r"ERROR A master's header lists[^\n]*the change has no effect", r'\| Lists\.esm \|[^\n]*madeMoved[^\n]*REFR', CODE], [r'\|[^\n]*madeListed'])
    broken, kept = [], []   # (each: its rows' words)
    two = [g.top('PROJ', r('PROJ', b | 0x901, ed('noFlag'), shot(0, 0x802)), r('PROJ', b | 0x902, ed('withFlag'), shot(2, 0x802)))]; broken += [r'noFlag[^\n]*it names madeBoom[^\n]*hasn.t the flag']; kept += ['withFlag']
    if old:
        entry = lambda n: s('PRKE', bytes([2, 0, 0])) + s('DATA', bytes([n, 2, 1])) + s('EPFT', b'\1') + s('EPFD', f32(1.0)) + s('PRKF')
        two += [g.top('PERK', r('PERK', b | 0x903, ed('neverAsked'), entry(5)), r('PERK', b | 0x904, ed('askedFor'), entry(0))), g.top('DIAL', r('DIAL', 0x860, ed('madeTopic'), s('QSTI', u32(0x870)), s('DATA', bytes(2))), g.group(0x860, 7, info(0x861), info(0x862, s('PNAM', u32(0x861))), info(0x863)))]
        broken += [r'neverAsked[^\n]*entry point 5', r'000861:[^\n]*2 more lines of the same quest']; kept += ['askedFor', r'00086[23]:[^\n]*PNAM']
    else:
        value = lambda fid, n, x, flags: r('AVIF', fid, ed(n), s('NAM0', f32(x)), s('AVFL', u32(flags))); lvlo = lambda chance: s('LVLO', struct.pack('<HHIHBB', 1, 0, 0x801, 1, chance, 0))
        two += [g.top('AVIF', value(b | 0x905, 'noDefault', 5.0, 0), value(b | 0x906, 'withDefault', 5.0, 0x2000)), g.top('LVLI', r('LVLI', b | 0x907, ed('tooLong'), *[lvlo(0)] * 300), r('LVLI', b | 0x908, ed('justRight'), *[lvlo(0)] * 255)), g.top('PACK', r('PACK', 0x872, ed('madeTemplate'), pkcu(0, 4)))]
        broken += [r'noDefault[^\n]*a default of 5', r'tooLong[^\n]*300 entries: only the last 44', r'madeTemplate[^\n]*from 2 to 4, and 1 package that uses it stays lower: madeUser']; kept += ['withDefault', 'justRight']
    if f4:
        prop = lambda kind, function, number: bytes([kind, 0, 0, 0, function, 0, 0, 0]) + struct.pack('<HHIIf', number, 0, 0x801, 0, 0.0)
        omod = lambda fid, n, *props: r('OMOD', fid, ed(n), s('DATA', u32(0, len(props)) + bytes(2) + b'WEAP' + bytes(2) + u32(0, 0, 0) + b''.join(props)))
        perk = lambda tabs: s('PRKE', bytes([2, 0, 0])) + s('DATA', bytes([35, 3, tabs])) + s('PRKF'); obts = lambda parent: s('OBTE', u32(1)) + s('OBTS', u32(0, 0) + bytes(4) + struct.pack('<h', parent) + bytes(4)) + s('STOP')
        asked = lambda op: s('CTDA', bytes([op, 0, 0, 0]) + f32(1.0) + struct.pack('<HH', 72, 0) + u32(0x801, 0, 0, 0, 0)); node = lambda fid, n, number, model: r('ADDN', fid, ed(n), s('MODL', z(model)), s('DATA', u32(number)))
        price = lambda fid, n, v: r('MISC', fid, ed(n), s('CVPA', u32(b | 0x930, 2)), s('DATA', struct.pack('<If', v, 1.0)), flags=0x800)
        two += [g.top('MISC', r('MISC', b | 0x910, ed('noList'), s('KSIZ', u32(1)), s('MODL', z('a.nif')), s('DATA', bytes(8))), r('MISC', b | 0x911, ed('hasList'), s('KSIZ', u32(1)), s('KWDA', u32(0x801)), s('MODL', z('a.nif')), s('DATA', bytes(8))), price(b | 0x912, 'wrongPrice', 75), price(b | 0x913, 'rightPrice', 20)),
                g.top('PERK', r('PERK', b | 0x914, ed('twoTabs'), perk(2)), r('PERK', b | 0x915, ed('threeTabs'), perk(3))), g.top('OMOD', omod(b | 0x916, 'threeWrong', prop(0, 1, 12), prop(4, 2, 77), prop(1, 1, 52)), omod(b | 0x917, 'threeRight', prop(1, 1, 12), prop(6, 2, 77), prop(4, 0, 52))),
                g.top('ENCH', r('ENCH', b | 0x918, ed('madeConstant'), s('ENIT', u32(0, 0, 0, 0, 0, 6, 0, 0, 0)))), g.top('WEAP', r('WEAP', b | 0x919, ed('wrongMagic'), s('EITM', u32(b | 0x918))), r('WEAP', b | 0x91A, ed('orphanTemplate'), obts(5)), r('WEAP', b | 0x91B, ed('lonelyTemplate'), obts(-1))),
                g.top('ARMO', r('ARMO', b | 0x91C, ed('rightMagic'), s('EITM', u32(b | 0x918)))), g.top('PACK', r('PACK', b | 0x91D, ed('neverMonth'), s('PSDT', b'\xff\xff\0\xff\xff' + bytes(7))), r('PACK', b | 0x91E, ed('anyMonth'), s('PSDT', b'\0\xff\0\xff\xff' + bytes(7)))),
                g.top('COBJ', r('COBJ', b | 0x91F, ed('asksData'), asked(0x08)), r('COBJ', b | 0x920, ed('asksWho'), asked(0))), g.top('ADDN', node(b | 0x921, 'sharedNode', 380, 'mine.nif'), node(b | 0x922, 'sameNode', 381, 'same.nif')),
                g.top('LVLN', r('LVLN', b | 0x923, ed('neverDrawn'), lvlo(99), lvlo(98))), g.top('NPC_', r('NPC_', b | 0x924, ed('halfFace'), s('MSDK', u32(1, 2, 3)), s('MSDV', f32(1, 2))), r('NPC_', b | 0x925, ed('wholeFace'), s('MSDK', u32(1)), s('MSDV', f32(1)))),
                g.top('ALCH', r('ALCH', b | 0x926, ed('noMagic'), s('EFID', u32(0)), s('EFIT', bytes(12)), asked(0))), g.top('CMPO', r('CMPO', b | 0x930, ed('madePart'), s('DATA', u32(10))))]
        broken += [r'noList[^\n]*counts 1 keyword and no list[^\n]*MODL', r'wrongPrice[^\n]*stores 75[^\n]*worth 20', r'twoTabs[^\n]*2 condition tabs, where the game wants 3', r'threeWrong[^\n]*property 12 is multiplied by a whole number', r'threeWrong[^\n]*a damage type stored as a plain link', r'threeWrong[^\n]*the attack sound',
                   r'wrongMagic[^\n]*madeConstant[^\n]*a constant effect on self', r'orphanTemplate[^\n]*its parent is number 5 of a list of 1', r'neverMonth[^\n]*month is -1', r'asksData[^\n]*GetIsID asks about madeWord', r'sharedNode[^\n]*number 380 is otherNode', r'neverDrawn[^\n]*1 of its 2 entries', r'halfFace[^\n]*3 settings and 2 values', r'noMagic[^\n]*names no magic effect; its 1 condition goes']
        kept += ['hasList', 'rightPrice', 'threeTabs', 'threeRight', 'rightMagic', 'lonelyTemplate', 'anyMonth', 'asksWho', 'sameNode', 'wholeFace']
        g.plugin('Other.esp', [g.main], g.top('ADDN', node(b | 0x921, 'otherNode', 380, 'theirs.nif'), node(b | 0x922, 'sameNodeToo', 381, 'SAME.nif')))
        # A partial cell read with another list of masters; an outdoor cell of a master without its place, its object listed
        g.plugin('Base.esp', [g.main], g.top('LCTN', r('LCTN', b | 0x940, ed('madePlace'))), g.top('CELL', g.group(0, 2, g.group(0, 3, r('CELL', b | 0x941, ed('madeHome'), s('DATA', b'\1\0'), s('XLCN', u32(b | 0x940)))))))
        g.plugin('Late.esp', [g.main, 'Other.esp', 'Base.esp'], g.top('CELL', g.group(0, 2, g.group(0, 3, r('CELL', 0x02000941, ed('madeHome'), flags=0x4000)))))
        g.ask('a partial record of a plugin with another list of masters', ('check', 'Late.esp', '--what', 'rules'), [r'madeHome[^\n]*XLCN: 01000940 is madePlace[^\n]*in Base\.esp.s version, and 000940:Other\.esp by this plugin.s list, which isn.t there'])
        world = g.top('WRLD', r('WRLD', b | 0x950, ed('madeWorld')), g.group(b | 0x950, 1, g.group(0, 4, g.group(0, 5, r('CELL', b | 0x951, ed('lostCell'), flags=0x4000), g.group(b | 0x951, 6, g.group(b | 0x951, 9, ref(0x882, 'madeListed', 3.0))), r('CELL', b | 0x952, ed('foundCell'), s('XCLC', u32(1, 0, 0)), flags=0x4000)))))
        master('Lost.esm', (0x882,), world)
        g.ask("a master's outdoor cell without its place", ('check', 'Lost.esm', '--what', 'rules'), [r'lostCell[^\n]*XCLC: it has none, and holds 1 object; 1 of them is in the header.s list[^\n]*it is gone'], [r'\|[^\n]*foundCell'])
    g.plugin('Rules.esp', [g.main], *two)
    g.ask('each rule broken once', ('check', 'Rules.esp', '--what', 'rules'), broken + [CODE], [rf'\| Rules\.esp \|[^\n]*{k}' for k in kept])
    g.ask('the same among the lines of check', ('check', 'Rules.esp'), [rf'\| SEE \| The game does what its records say \|[^\n]*{CODE}', r'\| WARN \| A projectile with an explosion has the flag for it \| 1 \|', r'noFlag[^\n]*it names madeBoom'], [r'withFlag[^\n]*hasn.t'])
    g.plugin('Fine.esp', [g.main], g.top('PROJ', r('PROJ', b | 0x902, ed('withFlag'), shot(2, 0x802))))
    g.ask('a plugin that keeps them', ('check', 'Fine.esp'), [r'\| PASS \| The game does what its records say \| 0 \| \d+ rules'], [r'has the flag for it'])
    g.ask('every plugin at once', ('check', '@loaded', '--what', 'rules'), [r'\| Lists\.esm \|', r'\| Rules\.esp \|'], [r'\| Fine\.esp \|'])

for name, run in (('Skyrim', skyrim), ('Fallout4', fallout4), ('Oblivion', lambda: older('Oblivion')), ('Fallout3', lambda: older('Fallout3')), ('FalloutNV', lambda: older('FalloutNV')), ('Starfield', starfield)):
    if only and name.lower() not in only: continue
    if not folders and not os.path.exists(os.path.join(home, 'packs', name.lower(), 'pack.json')): print(f'SKIP  {name}: no pack in {home}'); continue
    if part: globals()[part](name); continue
    run()
    if folders: changes(made[name])
    if folders and name in ('Fallout4', 'Starfield'): partial_plugins(made[name])
    if folders and name == 'Skyrim': cell_plugins(made[name])
    if not folders and name in ('Fallout4', 'Starfield'): partial(name); broken(name); added(name); rules(name)
    if not folders and name in ('Fallout3', 'FalloutNV'): rules(name)
    if not folders and name == 'Skyrim': partial_skyrim()
    if not folders and name in ('Skyrim', 'Fallout4'): old_forms(name)
if folders: print('The made folders are in ' + work); sys.exit(0)
shutil.rmtree(work, ignore_errors=True)
if not asked: fails += 1; print('FAIL  no game was asked about')
print('RESULT: PASS' if not fails else f'RESULT: FAIL ({fails})'); sys.exit(1 if fails else 0)
