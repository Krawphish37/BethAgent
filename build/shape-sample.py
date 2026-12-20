# The shape sample: one record of each shape a plugin holds (the cheapest to keep), copied byte for byte into one small plugin.
#   python -I build/shape-sample.py <Game> <source plugin> <out plugin> [--quick] [--as-override] [--count-only]
# A check that compares two ways of reading a record gives the same result on every record of one shape, so it is run
# on this small plugin instead of on the whole file.
#
# A record's shape: its type, its form version, whether it is compressed, deleted or partial, which subrecords it holds
# in the order they first appear, whether each is there once or more than once, and each subrecord's length where that
# subrecord has only a few lengths in that record type (a struct that grew between versions); for the others (text,
# lists) only whether it is empty.
#
# --quick keeps far fewer records: enough that every part of a shape is there at least once (each record type in each
# form version and state, each subrecord in each of its lengths, once and repeated, and each pair of subrecords that
# follow one another), not every combination of them.
#
# The sample stands alone: it has the source's own header and master list, so a sample of a game's main file (which
# has no masters) needs no other file, and its records are its own, with the FormIDs they have in the game. A link to a
# record that was not picked points at nothing, which reading, writing and comparing don't mind.
# --as-override makes it an override plugin instead: the source is added as its last master, so every link resolves, but
# the source must be there.
# Groups keep their nesting; a cell, worldspace, quest or topic whose children were picked is kept too, without its
# subrecords over 4 KB (groups of type 1, 6, 7 and 10 belong to the record before them). Reads the file's bytes only
# (no Mutagen).
import mmap, os, struct, sys, zlib, collections

FEW = 6                                   # a subrecord with at most this many lengths in a record type keeps its length in the shape
COMPRESSED, DELETED, PARTIAL = 0x00040000, 0x20, 0x4000
count_only = '--count-only' in sys.argv
if count_only: sys.argv.remove('--count-only')
quick = '--quick' in sys.argv
if quick: sys.argv.remove('--quick')
as_override = '--as-override' in sys.argv
if as_override: sys.argv.remove('--as-override')
game, src, out = sys.argv[1], sys.argv[2], sys.argv[3]
H = 20 if game == 'Oblivion' else 24      # header length of a record and of a group
u32 = struct.Struct('<I').unpack_from; u16 = struct.Struct('<H').unpack_from

def subs(payload):
    """(sig, length) of each subrecord; XXXX gives the length of the one after it."""
    pos, n, big, res = 0, len(payload), None, []
    while pos + 6 <= n:
        sig = payload[pos:pos + 4]; ln = u16(payload, pos + 4)[0]
        if sig == b'XXXX':
            big = u32(payload, pos + 6)[0]; pos += 6 + ln; continue
        if big is not None: ln, big = big, None
        res.append((sig, ln)); pos += 6 + ln
    return res

f = open(src, 'rb'); data = mmap.mmap(f.fileno(), 0, access=mmap.ACCESS_READ); size = len(data)
lengths = collections.defaultdict(set)    # (type, sig) -> lengths seen, until there are more than FEW
many = set()                              # (type, sig) with more than FEW lengths
first = {}                                # provisional shape -> (cost, offset) of the cheapest record that has it: its own
                                          # length plus the lengths of the parents that must be kept with it
bad = 0

def shape(sig, pos, sz, settled):
    """A record's shape. Until every length is known (settled False) a subrecord's lengths are still being counted."""
    global bad
    flags = u32(data, pos + 8)[0]; ver = u16(data, pos + 20)[0] if H == 24 else 0
    payload = data[pos + H:pos + H + sz]
    if flags & COMPRESSED:
        try: payload = zlib.decompress(payload[4:])
        except zlib.error: bad += 0 if settled else 1; payload = b''
    seen = {}
    for s, ln in subs(payload):
        k = (sig, s)
        if not settled and k not in many:
            ls = lengths[k]; ls.add(ln)
            if len(ls) > FEW: many.add(k)
        if k in many: ln = min(ln, 1)
        e = seen.get(s)
        if e is None: seen[s] = [ln, 1]
        else: e[1] = 2; e[0] = max(e[0], ln)
    return (sig, ver, flags & (COMPRESSED | DELETED | PARTIAL), tuple((s, e[0], e[1]) for s, e in seen.items()))

def scan(pos, end, above, chain, visit):
    """Every record between pos and end: visit(sig, offset, length, lengths of its parents, offsets of its parents)."""
    last = None                           # offset of the record just passed (None after a group)
    while pos + H <= end:
        sig = data[pos:pos + 4]; sz = u32(data, pos + 4)[0]
        if sig == b'GRUP':
            gtype = struct.unpack_from('<i', data, pos + 12)[0]
            if last is not None and gtype in (1, 6, 7, 10):
                scan(pos + H, pos + sz, above + H + u32(data, last + 4)[0], chain + (last,), visit)
            else: scan(pos + H, pos + sz, above, chain, visit)
            pos += sz; last = None; continue
        visit(sig, pos, sz, above, chain)
        last = pos; pos += H + sz

def note_first(sig, pos, sz, above, chain):
    key = shape(sig, pos, sz, False)
    e = first.get(key)
    if e is None or sz + above < e[0]: first[key] = (sz + above, pos, above, chain)

tes4_size = u32(data, 4)[0]; body = H + tes4_size
scan(body, size, 0, (), note_first)
# Settle the shapes now that every subrecord's lengths are known: a many-length subrecord keeps only "empty or not".
picked, per_type = {}, collections.Counter()
for (sig, ver, fl, parts), v in sorted(first.items(), key=lambda kv: kv[1][:2]):
    key = (sig, ver, fl, tuple((s, (ln if (sig, s) not in many else min(ln, 1)), c) for s, ln, c in parts))
    if key not in picked: picked[key] = v; per_type[sig] += 1
del first
print(f'{os.path.basename(src)}: {len(picked)} shapes in {len(per_type)} record types' + (f'; {bad} records could not be decompressed' if bad else ''))
for sig, n in per_type.most_common(12): print(f'  {sig.decode("latin-1")}: {n}')
if quick:                                 # cheapest first; a shape is kept if it shows a part no kept shape shows
    seen_parts, some = set(), {}
    for key, v in sorted(picked.items(), key=lambda kv: kv[1][:2]):
        sig, ver, fl, parts = key
        new = {(sig, ver, fl)} | {(sig, part) for part in parts} | {(sig, a[0], b[0]) for a, b in zip(parts, parts[1:])}
        if not new <= seen_parts: seen_parts |= new; some[key] = v
    print(f'--quick: {len(some)} of the {len(picked)} shapes show every part')
    picked = some
if count_only: sys.exit(0)

# Large parents: a shape whose cheapest record sits under more than BIG bytes of parents is picked again, so that such
# shapes share as few large parents as they can (a cell with a long traversal list is megabytes).
BIG = 16384
parents = set()                           # offsets of the parents kept so far
for cost, pos, above, chain in picked.values():
    if above <= BIG: parents.update(chain)
dear = {k for k, v in picked.items() if v[2] > BIG}
if dear:
    free = {}                             # shape -> (length, offset) of a record whose parents are all kept already
    under = collections.defaultdict(dict) # parents (offsets) -> shape -> (length, offset) of its smallest record there
    def note_dear(sig, pos, sz, above, chain):
        if not chain: return
        key = shape(sig, pos, sz, True)
        if key not in dear: return
        d = free if parents.issuperset(chain) else under[chain]
        e = d.get(key)
        if e is None or sz < e[0]: d[key] = (sz, pos)
    scan(body, size, 0, (), note_dear)
    for k, (sz, pos) in free.items(): picked[k] = (sz, pos, 0, ()); dear.discard(k)
    rlen = lambda o: H + u32(data, o + 4)[0]
    while dear:                           # the parents that cost least per shape still wanted, until none is wanted
        best = None
        for chain, shapes in under.items():
            n = sum(1 for k in shapes if k in dear)
            if not n: continue
            w = sum(rlen(o) for o in chain if o not in parents) / n
            if best is None or w < best[0]: best = (w, chain)
        if best is None: break
        chain = best[1]; parents.update(chain)
        for k, (sz, pos) in under.pop(chain).items():
            if k in dear: picked[k] = (sz, pos, 0, chain); dear.discard(k)
keep = {v[1] for v in picked.values()}
kept_records = 0
TRIM = 4096

def trimmed(pos, ln):
    """A parent that was not picked itself is only there to hold its children: its subrecords over TRIM bytes are
    left out (a cell's traversal list is megabytes), so it is the one kind of record here that is not as in the file."""
    flags = u32(data, pos + 8)[0]; payload = data[pos + H:pos + ln]
    if flags & COMPRESSED:
        try: payload = zlib.decompress(payload[4:])
        except zlib.error: return data[pos:pos + ln]
    p, n, out, cut, big = 0, len(payload), [], False, None
    while p + 6 <= n:
        sub = payload[p:p + 4]; sl = u16(payload, p + 4)[0]
        if sub == b'XXXX': big = (p, u32(payload, p + 6)[0]); p += 6 + sl; continue
        start, real = (big[0], big[1]) if big else (p, sl); big = None
        if real > TRIM: cut = True
        else: out.append(payload[start:p + 6 + real])
        p += 6 + real
    if not cut: return data[pos:pos + ln]
    payload = b''.join(out)
    if flags & COMPRESSED: payload = struct.pack('<I', len(payload)) + zlib.compress(payload)
    return data[pos:pos + 4] + struct.pack('<I', len(payload)) + data[pos + 8:pos + H] + payload

def build(pos, end):
    """The kept bytes between pos and end, groups rebuilt with their new sizes."""
    global kept_records
    parts = []; last = None               # last: (index in parts or None, offset, length) of the record just passed
    while pos + H <= end:
        sig = data[pos:pos + 4]; sz = u32(data, pos + 4)[0]
        if sig == b'GRUP':
            inner = build(pos + H, pos + sz)
            if inner:
                gtype = struct.unpack_from('<i', data, pos + 12)[0]
                if last is not None and last[0] is None and gtype in (1, 6, 7, 10):
                    parts.append(trimmed(last[1], last[2])); kept_records += 1
                parts.append(b'GRUP' + struct.pack('<I', H + len(inner)) + data[pos + 8:pos + H] + inner)
            pos += sz; last = None; continue
        ln = H + sz
        if pos in keep:
            parts.append(data[pos:pos + ln]); kept_records += 1; last = (len(parts) - 1, pos, ln)
        else: last = (None, pos, ln)
        pos += ln
    return b''.join(parts)

groups = build(body, size)
# The header: the source's own, with the source added as the last master and the record count set.
hp = bytearray(data[H:body]); pos, after_mast, hedr = 0, None, None
while pos + 6 <= len(hp):
    s = bytes(hp[pos:pos + 4]); ln = u16(hp, pos + 4)[0]
    if s == b'HEDR': hedr = pos + 6
    if s in (b'HEDR', b'CNAM', b'SNAM', b'OFST', b'DELE') and after_mast is None or s == b'MAST': anchor = pos + 6 + ln
    if s == b'MAST':
        nxt = pos + 6 + ln
        after_mast = nxt + 6 + u16(hp, nxt + 4)[0] if bytes(hp[nxt:nxt + 4]) == b'DATA' else nxt
    pos += 6 + ln
name = os.path.basename(src).encode('latin-1') + b'\0'
mast = b'MAST' + struct.pack('<H', len(name)) + name
if game != 'Starfield': mast += b'DATA' + struct.pack('<H', 8) + bytes(8)
at = after_mast if after_mast is not None else anchor
if as_override: hp[at:at] = mast
struct.pack_into('<I', hp, hedr + 4, kept_records)
header = bytearray(data[0:H]); struct.pack_into('<I', header, 4, len(hp))
with open(out, 'wb') as o: o.write(header); o.write(hp); o.write(groups)
print(f'{out}: {kept_records} records ({len(keep)} picked, {kept_records - len(keep)} parents kept with them), {os.path.getsize(out):,} bytes')
