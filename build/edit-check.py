# After "bethroundtrip mutable-edit": is the copy the file with only the edited records changed?
#   python -I build/edit-check.py <original plugin> <copy> <header length: 20 for Oblivion, else 24>
# Walks both files side by side: every group header and every record must be the same bytes (a group's length aside),
# except the records that differ, which are listed with the subrecords that differ.
import struct, sys, zlib

def walk(d, hl):
    out = []
    def go(q, end):
        while q < end:
            t, s = struct.unpack_from('<4sI', d, q)
            if t == b'GRUP':
                out.append(('G', d[q + 8:q + hl], None)); go(q + hl, q + s); q += s
            else:
                out.append(('R', d[q:q + 4] + d[q + 8:q + hl], d[q + hl:q + hl + s])); q += hl + s
    go(0, len(d))
    return out

def subs(head, body):
    if struct.unpack_from('<I', head, 4)[0] & 0x40000:
        try: body = zlib.decompress(body[4:])
        except zlib.error: body = zlib.decompressobj(-15).decompress(body[6:])
    res = []; q = 0; big = None
    while q + 6 <= len(body):
        t, s = struct.unpack_from('<4sH', body, q)
        if t == b'XXXX': big = struct.unpack_from('<I', body, q + 6)[0]; q += 6 + s; continue
        if big is not None: s = big; big = None
        res.append((t.decode('latin-1'), body[q + 6:q + 6 + s])); q += 6 + s
    return res

a = walk(open(sys.argv[1], 'rb').read(), int(sys.argv[3])); b = walk(open(sys.argv[2], 'rb').read(), int(sys.argv[3]))
if len(a) != len(b): print(f'RESULT bad: {len(a)} groups and records in the file, {len(b)} in the copy'); sys.exit(1)
bad = 0; changed = []
for x, y in zip(a, b):
    if x[0] != y[0] or x[1] != y[1]: bad += 1; continue
    if x[2] != y[2]: changed.append((x, y))
for x, y in changed:
    sx, sy = subs(x[1], x[2]), subs(y[1], y[2])
    diff = [f'{t} {v!r} -> {w!r}' if len(v) < 60 else t for (t, v), (u, w) in zip(sx, sy) if (t, v) != (u, w)]
    if len(sx) != len(sy): diff.append(f'{len(sx)} subrecords -> {len(sy)}')
    print(f"  {x[1][:4].decode('latin-1')} {struct.unpack_from('<I', x[1], 8)[0]:08X}: {'; '.join(diff)[:200]}")
print(f"RESULT {'ok' if bad == 0 else 'bad'}: {len(a)} groups and records, {len(changed)} records differ, {bad} headers differ")
sys.exit(0 if bad == 0 else 1)
