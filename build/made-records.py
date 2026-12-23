#!/usr/bin/env python
"""Writes small made plugins that hold cases no installed plugin has (GAPS S260), for build/columns-check.sh:

    python -I build/made-records.py <folder>      -> <folder>/<Game>/made.esm

Each case is a record whose bytes BethAgent once read otherwise than Mutagen: a perk effect of function 5 and one whose
value comes twice (Fallout 3, New Vegas); a condition of a kind Mutagen has no class for (Skyrim); a region with two data
blocks of one kind (Skyrim, Fallout 4); a response whose TNAM sets InterruptPercentage again (Fallout 4). And in every older game one name stored in code page 1252
and one in UTF-8 (GAPS S257): read alike from the bytes and by Mutagen. An Oblivion magic effect whose DATA ends before its
last object; Fallout 4 furniture with more markers enabled than stored. Since rebuild.4: a condition whose second parameter
is an input's number (GetWithinDistance under Use Pack Data, S272), a load screen with no NNAM and an armor addon with
model flags and no model (S277): these three stand in installed mods, as cases C-SK-093, C-SK-066 and C-F4-085."""
import struct, os, sys
root = sys.argv[1]
s = lambda sig, b: sig.encode() + struct.pack('<H', len(b)) + b
z = lambda t: t.encode() + b'\0'
def rec(sig, fid, fv, subs, flags=0):
    d = b''.join(subs); return sig.encode() + struct.pack('<IIIIHH', len(d), flags, fid, 0, fv, 0) + d
def grp(label, typ, body): return b'GRUP' + struct.pack('<I', 24 + len(body)) + label + struct.pack('<iII', typ, 0, 0) + body
def plugin(game, name, hedr, fv, body, extra=()):
    os.makedirs(os.path.join(root, game), exist_ok=True)
    h = rec('TES4', 0, fv, [s('HEDR', struct.pack('<fII', hedr, 5, 0x900)), s('CNAM', z('test')), *extra], 1)
    open(os.path.join(root, game, name), 'wb').write(h + body)
f = lambda *x: struct.pack('<%df' % len(x), *x)
# "Cafe" with an accent in code page 1252 (E9), in UTF-8 (C3 A9), and a curly quote in each
names = [b'Caf\xe9 \x93x\x94\0', b'Caf\xc3\xa9 \xe2\x80\x9cx\xe2\x80\x9d\0']
def texts(fv, header=24):
    made = [rec('MISC', 0x850 + i, fv, [s('EDID', z('madeText%d' % i)), s('FULL', n), s('DATA', struct.pack('<if', 5, 1.0))]) for i, n in enumerate(names)]
    return grp(b'MISC', 0, b''.join(made))
# Fallout 3 and New Vegas: function 5; and a function 1 whose EPFD comes twice
for game, hedr in (('Fallout3', 0.94), ('FalloutNV', 1.34)):
    head = [s('EDID', z('madePerk')), s('DATA', bytes([0, 1, 1, 1, 0]))]
    five = [s('PRKE', bytes([2, 0, 0])), s('DATA', bytes([10, 5, 1])), s('EPFT', bytes([2])), s('EPFD', f(16, 1.5)), s('PRKF', b'')]
    twice = [s('PRKE', bytes([2, 1, 3])), s('DATA', bytes([10, 1, 1])), s('EPFT', bytes([1])), s('EPFD', f(2)), s('EPFD', f(3)), s('PRKF', b'')]
    none = [s('PRKE', bytes([2, 1, 4])), s('DATA', bytes([10, 5, 1])), s('PRKF', b'')]
    plugin(game, 'made.esm', hedr, 15, texts(15) + grp(b'PERK', 0, rec('PERK', 0x801, 15, head + five + twice + none)))
# Skyrim: GetVATSValue (408) of a kind Mutagen has no class for, with a reference; and a known kind (0 = weapon is)
def ctda(kind, p2, runon=2, ref=0x14): return s('CTDA', bytes([0, 0, 0, 0]) + f(1) + struct.pack('<HHiIIIi', 408, 0, kind, p2, runon, ref, -1))
near = s('CTDA', bytes([8, 0, 0, 0]) + f(1) + struct.pack('<HHiIIIi', 639, 0, 26, 17, 0, 0, -1))
lscr = rec('LSCR', 0x809, 44, [s('EDID', z('madeLoadScreen')), s('DESC', z('No picture'))])
cobj = rec('COBJ', 0x802, 44, [s('EDID', z('madeCobj')), ctda(99, 0x803), ctda(0, 0x803), near, s('CNAM', struct.pack('<I', 0x803)), s('NAM1', struct.pack('<H', 1))])
misc = rec('MISC', 0x803, 44, [s('EDID', z('madeMisc')), s('OBND', bytes(12)), s('DATA', struct.pack('<If', 1, 1.0))])
wt = lambda *x: b''.join(struct.pack('<III', a, b, 0) for a, b in x)
def regn(fv): return rec('REGN', 0x804, fv, [s('EDID', z('madeRegion')), s('RCLR', bytes([1, 2, 3, 0])), s('RDAT', struct.pack('<IBBH', 3, 0, 50, 0)), s('RDWT', wt((0x810, 10), (0x811, 20))),
    s('RDAT', struct.pack('<IBBH', 3, 1, 60, 0)), s('RDWT', wt((0x812, 30))), s('RDAT', struct.pack('<IBBH', 4, 0, 5, 0)), s('RDMP', z('Map'))])
plugin('Skyrim', 'made.esm', 1.7, 44, texts(44)[:4] + struct.pack('<I', len(texts(44)) + len(misc)) + texts(44)[8:] + misc + grp(b'COBJ', 0, cobj) + grp(b'REGN', 0, regn(44)) + grp(b'LSCR', 0, lscr))
# Fallout 4: a response whose TNAM sets InterruptPercentage over TRDA's; one without
trda = lambda n, pct: s('TRDA', bytes([255] * 4) + bytes([n]) + bytes([0, 0, 0, 0, 1]) + struct.pack('<h', pct) + bytes([255] * 8))
resp = lambda n, pct, t: [trda(n, pct), s('NAM1', z('Hi'))] + [s(x, z('')) for x in ('NAM2', 'NAM3', 'NAM4')] + ([s('TNAM', struct.pack('<H', t))] if t is not None else [])
info = rec('INFO', 0x807, 131, [s('ENAM', bytes([0, 8, 0, 0])), *resp(1, 10, 55), *resp(2, 20, None), s('INAM', struct.pack('<I', 1))])
dial = rec('DIAL', 0x806, 131, [s('EDID', z('madeDial')), s('PNAM', f(50)), s('QNAM', struct.pack('<I', 0x805)), s('DATA', bytes(4)), s('SNAM', b'CUST'), s('TIFC', struct.pack('<I', 1))])
quest = rec('QUST', 0x805, 131, [s('EDID', z('madeQuest')), s('DNAM', bytes(12)), s('NEXT', b''), s('ANAM', struct.pack('<I', 0))])
q = lambda x: struct.pack('<I', x)
marker = lambda x: f(x, 0, 0, 1.5) + struct.pack('<IB3x', 0, 1)
furn = rec('FURN', 0x808, 131, [s('EDID', z('madeFurniture')), s('OBND', bytes(12)), s('MNAM', struct.pack('<I', 0x40000007)), s('SNAM', marker(1))])
arma = rec('ARMA', 0x809, 131, [s('EDID', z('madeAddon')), s('BOD2', struct.pack('<I', 3)), s('RNAM', struct.pack('<I', 0x13746)), s('DNAM', bytes(12)), s('MO2F', bytes([2])), s('MO3F', bytes([2]))])
plugin('Fallout4', 'made.esm', 1.0, 131, texts(131) + grp(b'ARMA', 0, arma) + grp(b'FURN', 0, furn) + grp(b'QUST', 0, quest + grp(q(0x805), 10, dial + grp(q(0x806), 7, info))) + grp(b'REGN', 0, regn(131)), [])
# Oblivion: 20-byte headers (no form version), its groups' too
def old(b, group=False): return b[:20] + b[24:]
def orec(sig, fid, subs, flags=0): return old(rec(sig, fid, 0, subs, flags))
def ogrp(label, body): return b'GRUP' + struct.pack('<I', 20 + len(body)) + label + struct.pack('<iI', 0, 0) + body
os.makedirs(os.path.join(root, 'Oblivion'), exist_ok=True)
mgef = lambda flags, third, tail: struct.pack('<IfIiiHHIfI', flags, 1.0, third, 3, -1, 0, 0, 0, 1.0, 0) + tail
effects = [orec('MGEF', 0x860 + i, [s('EDID', n), s('FULL', z(n.decode())), s('DATA', d)]) for i, (n, d) in enumerate((
    (b'MADA', mgef(0x70, 70, b'')), (b'MADB', mgef(0x70, 7, bytes(20) + f(1, 2))), (b'MADC', mgef(0x10000, 0x850, bytes(28)))))]
open(os.path.join(root, 'Oblivion', 'made.esm'), 'wb').write(orec('TES4', 0, [s('HEDR', struct.pack('<fII', 1.0, 3, 0x900)), s('CNAM', z('test'))], 1)
    + ogrp(b'MISC', b''.join(orec('MISC', 0x850 + i, [s('EDID', z('madeText%d' % i)), s('FULL', n), s('DATA', struct.pack('<if', 5, 1.0))]) for i, n in enumerate(names))) + ogrp(b'MGEF', b''.join(effects)))
