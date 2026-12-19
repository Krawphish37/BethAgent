# The byte census: each plugin against its round-trip copy, byte for byte, every difference put under a cause.
#   python -I bytecensus.py <out folder> <original> <copy> [<original> <copy> ...]
# Writes bytes-current.tsv (Plugin, Cause, Type, Record), keeps the last one as bytes-previous.tsv, prints the causes
# with counts and what changed since the last run. Reads the files' bytes only (no Mutagen).
import io, os, struct, sys, zlib, collections

def walk(data):
    """Every group header and record of a plugin, in file order: (kind, sig, key, header, payload)."""
    items = []
    pos, n = 0, len(data)
    while pos + 24 <= n:
        sig = data[pos:pos + 4]
        size = struct.unpack_from('<I', data, pos + 4)[0]
        if sig == b'GRUP':
            label = data[pos + 8:pos + 12]
            gtype = struct.unpack_from('<i', data, pos + 12)[0]
            items.append(('G', 'GRUP', (label, gtype), data[pos:pos + 24], b''))
            pos += 24
        else:
            formid = struct.unpack_from('<I', data, pos + 12)[0]
            items.append(('R', sig.decode('latin-1'), formid, data[pos:pos + 24], data[pos + 24:pos + 24 + size]))
            pos += 24 + size
    return items

def subrecords(payload):
    out, pos, n, big = [], 0, len(payload), None
    while pos + 6 <= n:
        sig = payload[pos:pos + 4]
        size = struct.unpack_from('<H', payload, pos + 4)[0]
        if sig == b'XXXX':
            big = struct.unpack_from('<I', payload, pos + 6)[0]
            pos += 6 + size
            continue
        if big is not None:
            size, big = big, None
        out.append((sig.decode('latin-1'), payload[pos + 6:pos + 6 + size]))
        pos += 6 + size
    if pos != n: out.append(('????', payload[pos:]))
    return out

def content(header, payload):
    flags = struct.unpack_from('<I', header, 8)[0]
    if flags & 0x40000 and len(payload) >= 4:
        try: return zlib.decompress(payload[4:]), True
        except zlib.error: return payload, True
    return payload, False

def record_causes(sig, ha, pa, hb, pb):
    causes = []
    ca, za = content(ha, pa)
    cb, zb = content(hb, pb)
    if ha[8:24] != hb[8:24]:
        parts = []
        if ha[8:12] != hb[8:12]: parts.append('flags')
        if ha[12:16] != hb[12:16]: parts.append('FormID')
        if ha[16:20] != hb[16:20]: parts.append('version control')
        if ha[20:24] != hb[20:24]: parts.append('form version')
        causes.append('record header: ' + ', '.join(parts))
    if ca == cb:
        if pa != pb: causes.append('compressed again: same content, other compressed bytes')
        return causes or ['record header: size only']
    sa, sb = subrecords(ca), subrecords(cb)
    if sorted(sa) == sorted(sb):
        causes.append(f'{sig}: same subrecords in another order')
        return causes
    na, nb = collections.Counter(s for s, _ in sa), collections.Counter(s for s, _ in sb)
    lost = sorted((na - nb).keys()); added = sorted((nb - na).keys())
    changed = set()
    if not lost and not added:
        # same counts: which subrecords hold other bytes, taken in order by signature
        by_a, by_b = collections.defaultdict(list), collections.defaultdict(list)
        for s, v in sa: by_a[s].append(v)
        for s, v in sb: by_b[s].append(v)
        for s in by_a:
            if by_a[s] != by_b[s]:
                la = [len(v) for v in by_a[s]]; lb = [len(v) for v in by_b[s]]
                changed.add(s + (' (size)' if la != lb else ''))
        order = [s for s, _ in sa] != [s for s, _ in sb]
        if changed: causes.append(f'{sig}: other bytes in ' + ', '.join(sorted(changed)) + (' (and order)' if order else ''))
        elif order: causes.append(f'{sig}: same subrecords in another order')
    else:
        text = []
        if lost: text.append('lost ' + ', '.join(lost))
        if added: text.append('added ' + ', '.join(added))
        causes.append(f'{sig}: ' + '; '.join(text))
    return causes

def census(orig, copy):
    a, b = walk(io.open(orig, 'rb').read()), walk(io.open(copy, 'rb').read())
    rows = []
    def index(items):
        seen, out = collections.Counter(), {}
        for it in items:
            k = (it[0], it[1], it[2]); seen[k] += 1
            out[(k, seen[k])] = it
        return out
    ia, ib = index(a), index(b)
    for k, it in ia.items():
        kind, sig, key = it[0], it[1], it[2]
        name = f'{key:08X}' if kind == 'R' else f'{key[0].hex()} type {key[1]}'
        other = ib.get(k)
        if other is None:
            rows.append(('group missing in the copy' if kind == 'G' else f'{sig}: record missing in the copy', sig, name))
            continue
        if kind == 'G':
            if it[3][16:24] != other[3][16:24]: rows.append(('group header: stamp or the number at bytes 16-23', sig, name))
            continue
        if it[3] == other[3] and it[4] == other[4]: continue
        for c in record_causes(sig, it[3], it[4], other[3], other[4]): rows.append((c, sig, name))
    for k, it in ib.items():
        if k not in ia:
            name = f'{it[2]:08X}' if it[0] == 'R' else f'{it[2][0].hex()} type {it[2][1]}'
            rows.append(('group added in the copy' if it[0] == 'G' else f'{it[1]}: record added in the copy', it[1], name))
    # order of the items themselves
    if [(i[0], i[1], i[2]) for i in a] != [(i[0], i[1], i[2]) for i in b] and len(a) == len(b) and set(ia) == set(ib):
        rows.append(('records or groups in another order', '', ''))
    return rows

def main():
    out = sys.argv[1]
    pairs = sys.argv[2:]
    rows = []
    for i in range(0, len(pairs), 2):
        plugin = os.path.basename(pairs[i])
        for cause, sig, name in census(pairs[i], pairs[i + 1]):
            rows.append((plugin, cause, sig, name))
    cur, prev = os.path.join(out, 'bytes-current.tsv'), os.path.join(out, 'bytes-previous.tsv')
    old = None
    if os.path.exists(cur):
        old = [tuple(l.rstrip('\n').split('\t')) for l in io.open(cur, encoding='utf-8')][1:]
        if os.path.exists(prev): os.remove(prev)
        os.rename(cur, prev)
    with io.open(cur, 'w', encoding='utf-8', newline='\n') as f:
        f.write('Plugin\tCause\tType\tRecord\n')
        for r in sorted(rows): f.write('\t'.join(r) + '\n')
    lines = [f'Byte census: {len(rows):,} differences in {len(set(r[0] for r in rows))} plugins, {len(set(r[1] for r in rows))} causes.']
    groups = collections.Counter(r[1] for r in rows)
    sample = {}
    for r in rows: sample.setdefault(r[1], f'{r[0]} {r[3]}')
    shown = sorted(groups.items(), key=lambda kv: (-kv[1], kv[0]))
    for cause, n in shown[:45]: lines.append(f'  {n:>7,}  {cause[:110]}   [{sample[cause]}]')
    if len(shown) > 45: lines.append(f'  ... and {len(shown) - 45} more causes ({sum(n for _, n in shown[45:]):,} differences)')
    if old is not None:
        was, now = collections.Counter(r[1] for r in old), groups
        gone = [c for c in was if c not in now]; new = [c for c in now if c not in was]
        lines.append(f'Since the last run: {len(old):,} -> {len(rows):,} differences; {len(gone)} causes gone, {len(new)} new.')
        for c in new[:15]: lines.append(f'  NEW CAUSE  {now[c]:,}  {c[:120]}')
    text = '\n'.join(lines)
    print(text)
    with io.open(os.path.join(out, 'history.txt'), 'a', encoding='utf-8', newline='\n') as f: f.write(text + '\n\n')

main()
