# xEdit's names for a game's fields, without running xEdit: reads xEdit's own definitions of the game's
# records (Core\wbDefinitions<game>.pas and wbDefinitionsCommon.pas of the xEdit source) and BethAgent's schema of
# Mutagen's records of the game (schema.db), and pairs a Mutagen field with the xEdit element that is the same bytes of the file:
#   same subrecord   the subrecord holds one value on both sides (EDID, FULL, a keyword list);
#   same place       inside a subrecord both lay out as a struct: the same offset and the same size;
#   record header    the five header fields every record has.
# A flag is paired by its bit and an enum member by its number. A subrecord xEdit defines twice in a record is told
# apart by the names around it (OnBegin's Idle is "\OnBegin\INAM - Idle"); one it can't tell apart is left out. So is
# a struct the two sides cut differently (a Mutagen field that lies across the edge of an xEdit member), and one whose
# paired names mostly share no word (the sign of a layout shifted by a member). Nothing is checked on records:
# the pairs file says so (RecordsChecked 0), and describe words it as "matched by place".
#
# usage: python -I build/xedit_names.py <game> <xEdit Core folder> <schema.db of the game's build> <inputs\<game> folder> [report.txt]
#        game: Skyrim, Fallout4, Fallout3, FalloutNV, Oblivion
import io
import os
import re
import sqlite3
import sys

# each game: its name, xEdit's file of it, and xEdit's questions that are true for it (IsFO4Plus(a, b) is a when they are)
GAMES = {
    "Skyrim": ("Skyrim Special Edition", "TES5", {"issse", "istes5", "isskyrim"}),
    "Fallout4": ("Fallout 4", "FO4", {"isfo4plus"}),
    "FalloutNV": ("Fallout: New Vegas", "FNV", {"isfnv", "isfo3", "istes4fo3"}),
    "Fallout3": ("Fallout 3", "FO3", {"isfo3", "istes4fo3"}),
    "Oblivion": ("Oblivion", "TES4", {"istes4", "istes4fo3"}),
}
game_name, game_file, TRUE_HERE = GAMES[sys.argv[1]]
core, schema, out_dir = sys.argv[2], sys.argv[3], sys.argv[4]
report_path = sys.argv[5] if len(sys.argv) > 5 else None

# ---------------------------------------------------------------- tokens
TOKEN = re.compile(r"""
    (?P<ws>\s+)
  | (?P<c1>\{[^}]*\})
  | (?P<c2>\(\*.*?\*\))
  | (?P<c3>//[^\n]*)
  | (?P<str>'(?:[^']|'')*')
  | (?P<num>\$[0-9A-Fa-f]+|\d+(?:\.\d+)?(?:[eE][+-]?\d+)?)
  | (?P<id>[A-Za-z_][A-Za-z0-9_]*)
  | (?P<op>:=|<=|>=|<>|\.\.|[()\[\],.;:+\-*/=<>@^\#])
""", re.S | re.X)


def tokens_of(text):
    out, pos = [], 0
    n = len(text)
    while pos < n:
        m = TOKEN.match(text, pos)
        if not m:
            pos += 1
            continue
        pos = m.end()
        kind = m.lastgroup
        if kind in ("ws", "c1", "c2", "c3"):
            continue
        out.append((kind, m.group()))
    return out


# ---------------------------------------------------------------- expressions
# A node: ('str', text) ('num', text) ('id', name) ('list', [nodes]) ('call', name, [nodes]) ('raw', None)
ENDS = {",", ")", "]", ";"}


def parse_expr(t, i):
    node, i = parse_primary(t, i)
    # method chains (.SetCountPath(…)) and qualified names: taken off, the value stays
    while i < len(t) and t[i][1] == ".":
        if i + 1 < len(t) and t[i + 1][0] == "id":
            i += 2
            if i < len(t) and t[i][1] == "(":
                _, i = parse_args(t, i)
            if node[0] == "id":
                node = ("raw", None)
        else:
            break
    if i < len(t) and t[i][0] == "id" and t[i][1].lower() == "as":
        i += 2
    # anything else up to the end of this argument is an operator expression: not a definition
    if i < len(t) and t[i][1] not in ENDS:
        depth = 0
        while i < len(t):
            v = t[i][1]
            if v in ("(", "["):
                depth += 1
            elif v in (")", "]"):
                if depth == 0:
                    break
                depth -= 1
            elif v in (",", ";") and depth == 0:
                break
            i += 1
        if node[0] != "str":
            node = ("raw", None)
    return node, i


def parse_args(t, i):
    close = ")" if t[i][1] == "(" else "]"
    i += 1
    args = []
    while i < len(t) and t[i][1] != close:
        if t[i][1] == ",":
            i += 1
            continue
        node, j = parse_expr(t, i)
        if j == i:
            j += 1
        args.append(node)
        i = j
    return args, i + 1


def parse_primary(t, i):
    kind, v = t[i]
    if kind == "str":
        return ("str", v[1:-1].replace("''", "'")), i + 1
    if kind == "num":
        return ("num", v), i + 1
    if v == "[":
        args, j = parse_args(t, i)
        return ("list", args), j
    if kind == "id":
        if i + 1 < len(t) and t[i + 1][1] == "(":
            args, j = parse_args(t, i + 1)
            return ("call", v, args), j
        return ("id", v), i + 1
    return ("raw", None), i + 1


# ---------------------------------------------------------------- the source
variables = {}   # wbEDID -> node
functions = {}   # wbkeywords -> [(parameter names, their defaults, node)], one for each overload
records = []     # (sig, name, node)
templates, from_template = [], []


def read_source(path):
    text = io.open(path, encoding="utf-8", errors="replace").read()
    t = tokens_of(text)
    n = len(t)
    i = 0
    while i < n:
        kind, v = t[i]
        # wbName := expression;   (also "var wbName : Type := expression;")
        if kind == "id" and v.startswith("wb") and i + 1 < n and t[i + 1][1] == ":=":
            node, j = parse_expr(t, i + 2)
            variables.setdefault(v.lower(), []).append(node)
            i = j
            continue
        if kind == "id" and v.lower() in ("registerrecorddef", "registerrefrecorddef", "wbrefrecord", "wbrecord", "wbmainrecord") and i + 1 < n and t[i + 1][1] == "(":
            node, j = parse_expr(t, i)
            args = node[2]
            if args and args[0][0] == "id" and len(args) > 1 and args[1][0] == "str":
                records.append((args[0][1], args[1][1], node))
            elif args and args[0][0] == "id" and args[0][1].lower() == "asignature":
                templates.append(node)   # procedure ReferenceRecord: one definition for the placed projectiles
            i = j
            continue
        if kind == "id" and v.lower() == "referencerecord" and i + 3 < n and t[i + 1][1] == "(" and t[i + 2][0] == "id" and t[i + 3][1] == ",":
            node, j = parse_expr(t, i)
            args = node[2]
            if len(args) > 1 and args[1][0] == "str":
                from_template.append((args[0][1], args[1][1]))
            i = j
            continue
        # function wbName(parameters): Type; begin Result := expression; end;
        if kind == "id" and v.lower() == "function" and i + 1 < n and t[i + 1][0] == "id":
            q = i + 1
            if q + 2 < n and t[q + 1][1] == "." and t[q + 2][0] == "id":
                q += 2          # function TwbGameDefCommon.wbKeywords(…)
            name = t[q][1]
            if not name.startswith("wb"):
                i += 1
                continue
            j = q + 1
            params = []
            defaults = {}
            if j < n and t[j][1] == "(":
                depth = 0
                k = j
                expect = True
                while k < n:
                    if t[k][1] == "(":
                        depth += 1
                    elif t[k][1] == ")":
                        depth -= 1
                        if depth == 0:
                            break
                    elif depth == 1:
                        if t[k][1] == ";":
                            expect = True
                        elif t[k][1] == ":":
                            expect = False
                        elif t[k][1] == "=" and params:
                            node, k2 = parse_expr(t, k + 1)     # a parameter's default
                            defaults[params[-1]] = node
                            k = k2
                            continue
                        elif t[k][0] == "id" and expect and t[k][1].lower() not in ("const", "var", "out"):
                            params.append(t[k][1].lower())
                    k += 1
                j = k + 1
            # the body, when it follows at once
            k = j
            while k < n and k < j + 12 and t[k][1].lower() != "begin":
                if t[k][1].lower() in ("function", "procedure", "implementation", "var"):
                    k = n
                    break
                k += 1
            if k < n and t[k][1].lower() == "begin" and k + 2 < n and t[k + 1][1].lower() == "result" and t[k + 2][1] == ":=":
                node, m = parse_expr(t, k + 3)
                if m + 1 < n and t[m][1] == ";" and t[m + 1][1].lower() == "end":
                    functions.setdefault(name.lower(), []).append((params, defaults, node))
            i = q + 1
            continue
        i += 1


for f in ("wbDefinitionsCommon.pas", f"wbDefinitions{game_file}.pas"):
    read_source(os.path.join(core, f))
if templates:
    records += [(sig, name, templates[0]) for sig, name in from_template]

# ---------------------------------------------------------------- definitions
SIG = re.compile(r"^[A-Z0-9_]{4}$")
INT_SIZE = {"itu8": 1, "its8": 1, "itu16": 2, "its16": 2, "itu32": 4, "its32": 4, "itu64": 8, "its64": 8, "itu24": 3, "its24": 3}


class Def:
    def __init__(self, kind, sig=None, name=None, size=None, members=None, elem=None, count=None):
        self.kind, self.sig, self.name, self.size = kind, sig, name, size
        self.members, self.elem, self.count = members or [], elem, count
        self.bits, self.values = {}, {}   # a set of flags: bit -> name; an enum: number -> name
        self.names = []                   # an array of a fixed count: its elements' names

    def copy(self):
        d = Def(self.kind, self.sig, self.name, self.size, self.members, self.elem, self.count)
        d.bits, d.values, d.names = self.bits, self.values, self.names
        return d


def vec3(sig, name):
    return Def("struct", sig, name, 12, [Def("float", None, c, 4) for c in ("X", "Y", "Z")])


building = set()
# IsFO4Plus(for that game, for the others)
GAME_QUESTIONS = {"istes4", "istes4r", "istes4fo3", "isfo3", "isfnv", "istes5", "issse", "isskyrim", "isfo4", "isfo4plus", "isfo76", "isfo76sf1", "issf1", "isstarfield", "isenderal"}


def text_of(a):
    """A name: a string, or IsSSE('for Special Edition', 'for the first Skyrim')."""
    if a[0] == "str":
        return a[1]
    if a[0] == "call" and a[1].lower() in GAME_QUESTIONS and len(a[2]) > 1:
        pick = a[2][0 if a[1].lower() in TRUE_HERE else 1]
        return pick[1] if pick[0] == "str" else None
    return None


def number_of(a):
    if a[0] != "num":
        return None
    v = a[1]
    try:
        return int(v[1:], 16) if v.startswith("$") else int(v)
    except ValueError:
        return None


def sparse(items):
    out = {}
    for k in range(0, len(items) - 1, 2):
        n, name = number_of(items[k]), text_of(items[k + 1])
        if n is not None and name is not None:
            out[n] = name
    return out


def formatter(a, depth=0):
    """(bits, values) of wbFlags(…) or wbEnum(…), also through a variable that holds one."""
    if a[0] == "id" and a[1].lower() in variables and depth < 4:
        return formatter(variables[a[1].lower()][-1], depth + 1)
    if a[0] != "call":
        return None
    low = a[1].lower()
    args = a[2]
    if low in ("wbflags", "wbflagslist", "wbsparseflags"):
        if not args:
            return None
        first = args[0]
        if first[0] == "call" and first[1].lower() in ("wbflagslist", "wbsparseflags", "wbflags"):
            return formatter(first, depth + 1)
        if first[0] != "list":
            return None
        if low == "wbflags":
            return ({i: text_of(x) for i, x in enumerate(first[1]) if text_of(x) is not None}, {})
        return (sparse(first[1]), {})
    if low == "wbenum":
        values = {}
        lists = [x for x in args if x[0] == "list"]
        if lists:
            values.update({i: text_of(x) for i, x in enumerate(lists[0][1]) if text_of(x) is not None})
        if len(lists) > 1:
            values.update(sparse(lists[1][1]))
        return ({}, values)
    return None


calling = []


def call(key, args, env):
    """A helper function of xEdit's with these arguments: the overload that takes them."""
    if len(calling) > 12 or calling.count(key) > 2:
        return None
    by_sig = bool(args) and args[0][0] == "id" and bool(SIG.match(args[0][1])) and args[0][1].lower() not in variables
    fits = [f for f in functions[key] if len(args) <= len(f[0]) and all(p in f[1] for p in f[0][len(args):])]
    fits.sort(key=lambda f: (bool(f[0]) and f[0][0] == "asignature") != by_sig)
    if not fits:
        return None
    params, defaults, body = fits[0]
    inner = dict(defaults)
    inner.update({p: a for p, a in zip(params, args)})
    calling.append(key)
    try:
        return build(body, inner)
    finally:
        calling.pop()


def build(node, env):
    """The definition a node stands for, or None."""
    if node is None:
        return None
    kind = node[0]
    if kind == "id":
        key = node[1].lower()
        if key in env:
            return build(env[key], {})
        if key in variables:
            if key in building:
                return None
            building.add(key)
            try:
                # the last assignment that gives a definition (an earlier one may be a placeholder)
                for cand in reversed(variables[key]):
                    d = build(cand, {})
                    if d is not None:
                        return d.copy()
                return None
            finally:
                building.discard(key)
        if key in functions:
            return call(key, [], env)
        return None
    if kind != "call":
        return None
    name, args = node[1], node[2]
    low = name.lower()
    if low in TRUE_HERE:
        return build(args[0], env) if args else None
    if low in GAME_QUESTIONS:
        return build(args[1], env) if len(args) > 1 else None
    if low == "ifthen":
        # a parameter that is True takes the first; an option of xEdit's (SimpleRecords) is off: the second
        cond = args[0] if args else None
        while cond is not None and cond[0] == "id" and cond[1].lower() in env:
            cond = env[cond[1].lower()]
        if cond is not None and cond[0] == "id" and cond[1].lower() == "true":
            return build(args[1], env) if len(args) > 1 else None
        return build(args[2], env) if len(args) > 2 else None
    if low in ("wbfromversion", "wbbelowversion", "wbfromsize"):
        return build(args[-1], env) if args else None

    def resolve(a):
        # a parameter of a helper function, replaced by what it was called with
        while a[0] == "id" and a[1].lower() in env:
            a = env[a[1].lower()]
        return a

    args = [resolve(a) for a in args]
    sig = None
    rest = args
    if args and args[0][0] == "id" and SIG.match(args[0][1]) and args[0][1].lower() not in variables:
        sig = args[0][1]
        rest = args[1:]
    label = next((a[1] for a in rest if a[0] == "str"), None) or None
    after = rest
    for k, a in enumerate(rest):
        if a[0] == "str":
            after = rest[k + 1:]
            break

    def first_list():
        for a in after:
            if a[0] == "list":
                # a member that can't be read keeps its turn, without a size: the places after it aren't known
                return [m if m is not None else Def("opaque") for m in (build(x, env) for x in a[1])]
        return []

    if low == "wbinteger":
        size = next((INT_SIZE[a[1].lower()] for a in rest if a[0] == "id" and a[1].lower() in INT_SIZE), None)
        d = Def("int", sig, label, size)
        for a in after:
            got = formatter(a) if a[0] in ("call", "id") else None
            if got:
                d.bits, d.values = got
                break
        return d
    if low in ("wbfloat",):
        return Def("float", sig, label or "Unknown", 4)
    if low.startswith("wbformid"):
        return Def("formid", sig, label, 4)
    if low in ("wbstring", "wbstringkc", "wblstring", "wblstringkc", "wblenstring", "wbstringforward", "wbstringscript", "wbstringt"):
        size = next((int(a[1]) for a in after if a[0] == "num" and a[1].isdigit() and int(a[1]) > 0), None) if low in ("wbstring", "wbstringkc") else None
        return Def("string", sig, label, size)
    if low == "wbbytearray":
        size = next((int(a[1]) for a in after if a[0] == "num" and a[1].isdigit()), None)
        return Def("bytes", sig, label or "Unknown", size if size else None)
    if low == "wbunused":
        size = next((int(a[1]) for a in rest if a[0] == "num" and a[1].isdigit()), None)
        return Def("unused", sig, "Unused", size if size else None)
    if low == "wbunknown":
        size = next((int(a[1]) for a in rest if a[0] == "num" and a[1].isdigit()), None)
        return Def("unknown", sig, "Unknown", size if size else None)
    if low == "wbempty":
        return Def("empty", sig, label, 0)
    if low in ("wbstruct", "wbstructsk", "wbstructexsk", "wbstructc"):
        members = first_list()
        size = sum(m.size for m in members) if members and all(m.size is not None for m in members) else None
        return Def("struct", sig, label, size, members)
    if low in ("wbrstruct", "wbrstructsk", "wbrstructexsk", "wbrstructs"):
        return Def("rstruct", None, label, None, first_list())
    if low in ("wbarray", "wbarrays", "wbarraypt"):
        elem = None
        count = None
        names = []
        for k, a in enumerate(after):
            d = build(a, env)
            if d is not None:
                elem = d
                nxt = after[k + 1] if k + 1 < len(after) else None
                if nxt is not None and nxt[0] == "num" and nxt[1].isdigit() and int(nxt[1]) > 0:
                    count = int(nxt[1])
                elif nxt is not None and nxt[0] == "list" and nxt[1] and all(text_of(x) is not None for x in nxt[1]):
                    count = len(nxt[1])   # one element per name
                    names = [text_of(x) for x in nxt[1]]
                break
        size = elem.size * count if elem is not None and elem.size is not None and count else None
        d = Def("array", sig, label, size, None, elem, count)
        d.names = names
        return d
    if low in ("wbrarray", "wbrarrays"):
        elem = next((d for d in (build(a, env) for a in after) if d is not None), None)
        return Def("rarray", None, label, None, None, elem)
    if low == "wbunion":
        members = first_list()
        sizes = {m.size for m in members}
        return Def("union", sig, label, sizes.pop() if len(sizes) == 1 and None not in sizes else None, members)
    if low == "wbrunion":
        return Def("runion", None, label, None, first_list())
    if low == "wbvec3":
        return vec3(sig, label or "Unknown")
    if low == "wbvec3posrot":
        return Def("struct", sig, label or "Position/Rotation", 24, [vec3(None, "Position"), vec3(None, "Rotation")])
    if low in ("wbbytecolors", "wbbytergba"):
        last = "Alpha" if low == "wbbytergba" else "Unused"
        return Def("struct", sig, label or "Color", 4, [Def("int", None, c, 1) for c in ("Red", "Green", "Blue", last)])
    if low == "wbfloatcolors":
        return Def("struct", sig, label or "Color", 12, [Def("float", None, c, 4) for c in ("Red", "Green", "Blue")])
    if low == "wbenchantment":
        # the function sets its result in two steps: with a capacity, a group of the two subrecords
        capacity = bool(args) and args[0][0] == "id" and args[0][1].lower() == "true"
        if not capacity:
            return Def("formid", "EITM", "Enchantment", 4)
        return Def("rstruct", None, "Enchantment", None, [Def("formid", "EITM", "Effect", 4), Def("int", "EAMT", "Capacity", 2)])
    if low == "wbtexturedmodel" and len(args) >= 2 and args[1][0] == "list" and args[1][1]:
        # the function fills an array: the model's file name, its data, then the texture subrecords given
        sigs = [x[1] for x in args[1][1] if x[0] == "id"]
        members = [Def("string", sigs[0], "Model Filename")] + ([Def("opaque", sigs[1], "Bound Radius" if game_name == "Oblivion" else "Model Information")] if len(sigs) > 1 else [])
        if len(args) > 2 and args[2][0] == "list":
            members += [m for m in (build(x, env) for x in args[2][1]) if m is not None]
        return Def("rstruct", None, label, None, members)
    if low in functions:
        return call(low, args, env)
    if sig is not None:
        return Def("opaque", sig, label, None)
    return None




# ---------------------------------------------------------------- xEdit's records: subrecord -> (path, definition, in a repeating group)
xedit = {}   # record sig -> {subrecord sig: [(path, Def, repeating)]}
record_names = {}
record_flags = {}   # record sig -> bit -> name


def seg(d):
    return (f"{d.sig} - {d.name}" if d.name else d.sig) if d.sig else (d.name or "?")


def walk(d, prefix, into, repeating):
    if d is None:
        return
    if d.sig:
        into.setdefault(d.sig, []).append((prefix + "\\" + seg(d), d, repeating))
        return
    if d.kind == "rstruct":
        for m in d.members:
            walk(m, prefix + "\\" + (d.name or "?"), into, repeating)
    elif d.kind == "rarray":
        walk(d.elem, prefix + "\\" + (d.name or "?"), into, True)
    elif d.kind == "runion":
        for m in d.members:
            walk(m, prefix, into, repeating)


for sig, name, node in records:
    lists = [a for a in node[2] if a[0] == "list"]
    if not lists:
        continue
    members = max(lists, key=lambda a: sum(1 for x in a[1] if x[0] in ("call", "id")))
    into = {}
    for x in members[1]:
        walk(build(x, {}), "", into, False)
    if sig not in xedit or len(into) > len(xedit[sig]):
        xedit[sig] = into
        record_names[sig] = name
        flags = next((formatter(a) for a in node[2][2:] if a[0] == "call" and formatter(a)), None)
        record_flags[sig] = flags[0] if flags else {}


def flat(d, base, path, depth, out):
    """Every part of a struct that has a fixed place: (offset, size, path, depth, Def). Returns where the fixed places end."""
    off = base
    for m in d.members:
        if m.size is None:
            return off
        p = path + "\\" + (m.name or "?")
        out.append((off, m.size, p, depth, m))
        if m.kind == "struct":
            flat(m, off, p, depth + 1, out)
        elif m.kind == "array" and m.count and m.elem is not None and m.elem.size:
            for k in range(m.count):
                ep = p + "\\" + (m.names[k] if k < len(m.names) else f"{m.elem.name or '?'} #{k}")
                out.append((off + k * m.elem.size, m.elem.size, ep, depth + 1, m.elem))
                if m.elem.kind == "struct":
                    flat(m.elem, off + k * m.elem.size, ep, depth + 2, out)
        off += m.size
    return off


# ---------------------------------------------------------------- Mutagen's fields
con = sqlite3.connect(schema)
enums = {}   # enum -> [(member, value, is flags)]
for en, member, value, isflags in con.execute("SELECT Enum, Member, Value, IsFlags FROM Enums"):
    enums.setdefault(en, []).append((member, value, isflags))
rows = con.execute("SELECT Sig, Type, Path, Kind, Subrecord, Offset, Size, Enum, RefObject FROM Fields ORDER BY Sig, Type, Sort").fetchall()
record_types = {r[1] for r in rows if r[0] is not None}
# a record's fields also list the records kept inside it (a worldspace's cells, a cell's landscape and placed objects,
# a topic's responses): those are other records, with their own definitions
inner_records = {}
for sig, typ, path, kind, sub, off, size, en, ref in rows:
    if sig is not None and (ref in record_types or (ref or "").endswith("Block") or path.split(".")[-1] in ("Persistent[*]", "Temporary[*]")):
        inner_records.setdefault((sig, typ), []).append(path)
def num_or_none(v):
    try:
        return int(v)
    except (TypeError, ValueError):
        return None


types_of_sig = {}
paths_of_sig = {}
object_sizes = {}  # (sig, type, subrecord) -> the size Mutagen gives the object that is the whole subrecord
by_sub = {}       # (sig, type) -> subrecord -> rows
major_flags = {}  # sig -> (path, enum)
for sig, typ, path, kind, sub, off, size, en, ref in rows:
    if sig is None:
        continue
    if any(path == r or path.startswith(r + ".") for r in inner_records.get((sig, typ), ())):
        continue
    types_of_sig.setdefault(sig, [])
    if typ not in types_of_sig[sig]:
        types_of_sig[sig].append(typ)
    paths_of_sig.setdefault(sig, set()).add(path)
    if sub and kind == "Object" and num_or_none(off) is None and num_or_none(size) and "{" not in path:
        object_sizes.setdefault((sig, typ, sub), num_or_none(size))
    if path == "MajorFlags" and en:
        major_flags.setdefault(sig, (path, en))
    if not sub or "{" in path:
        continue
    by_sub.setdefault((sig, typ), {}).setdefault(sub, []).append((path, kind, off, size, en))

pairs = {}    # (sig, mutagen path) -> (subrecord, xedit path, method, translation)
stats = {"same subrecord": 0, "same place": 0, "same bit": 0, "record header": 0}
enum_members = 0
odd_flags = set()
left = {"defined twice": [], "layouts disagree": [], "names disagree": [], "no xEdit definition": [], "nothing to match": []}
told_apart = []
sizes_same, sizes_differ = [], []
HEADER = [("MajorRecordFlagsRaw", "\\Record Header\\Record Flags"), ("FormKey", "\\Record Header\\FormID"),
          ("VersionControl", "\\Record Header\\Version Control Info 1"), ("FormVersion", "\\Record Header\\Form Version"),
          ("Version2", "\\Record Header\\Version Control Info 2")]
POINT = re.compile(r"^P([23])")
NO_NAME = re.compile(r"^(unknown|unused)\b", re.I)


def num(v):
    try:
        return int(v)
    except (TypeError, ValueError):
        return None


def add(sig, path, sub, xpath, method, translation=""):
    if (sig, path) in pairs:
        return False
    pairs[(sig, path)] = (sub, xpath, method, translation)
    stats[method] += 1
    return True


def named(name):
    return bool(name) and not NO_NAME.match(name) and not name.isdigit()


def flag_pairs(sig, path, sub, xpath, bits, en):
    """Each flag by its bit."""
    if any(value == 0 and member.lower() not in ("none", "default") for member, value, _ in enums.get(en, [])):
        odd_flags.add(en)   # numbered 0, 1, 2: not bits
        return
    for member, value, isflags in enums.get(en, []):
        if value and value > 0 and value & (value - 1) == 0 and named(bits.get(value.bit_length() - 1)):
            add(sig, path + "." + member, sub, xpath + "\\" + bits[value.bit_length() - 1], "same bit")


def value_pair(sig, f, sub, xpath, d):
    """A field and the xEdit element at its bytes; an enum's members by number, a set of flags' by bit."""
    global enum_members
    path, kind, off, size, en = f
    translation = ""
    if en and en in enums:
        if d.bits and any(m[2] for m in enums[en]):
            flag_pairs(sig, path, sub, xpath, d.bits, en)
        elif d.values:
            entries = [f"{d.values[v]}={m} (1)" for m, v, _ in enums[en] if named(d.values.get(v)) and ";" not in d.values[v] and "=" not in d.values[v]]
            enum_members += len(entries)
            translation = "; ".join(entries)
    add(sig, path, sub, xpath, "same place" if num(off) is not None and d.sig is None else "same subrecord", translation)


def stars(path):
    return path.count("[*]")


def pair_group(sig, typ, sub, fields, xpath, d):
    if not fields:
        return
    base = min(stars(f[0]) for f in fields)
    here = [f for f in fields if stars(f[0]) == base]          # not inside a list of its own
    elem = d.elem if d.kind == "array" else None
    body = d if d.kind == "struct" else elem if elem is not None and elem.kind == "struct" else None
    if body is not None:
        parts = []
        inner_path = xpath if d.kind == "struct" else xpath + "\\" + (elem.name or "?")
        extent = flat(body, 0, inner_path, 0, parts)
        mine = object_sizes.get((sig, typ, sub))
        if mine and body.size and d.kind == "struct":
            (sizes_same if mine == body.size else sizes_differ).append(f"{sig} {sub} ({typ}): Mutagen {mine} bytes, xEdit {body.size} bytes, {xpath}")
        level = here
        if d.kind == "array" and not any(num(f[2]) is not None for f in here):
            level = [f for f in fields if stars(f[0]) == base + 1]   # the list's row, then its items' fields
        placed = [f for f in level if num(f[2]) is not None and num(f[3]) is not None and f[1] != "List"]
        found, comps = [], []
        for f in placed:
            off, size = num(f[2]), num(f[3])
            cands = [p for p in parts if p[0] == off and p[1] == size]
            if cands:
                # an object takes the outermost part of those bytes, a value the innermost
                found.append((f, min(cands, key=lambda p: p[3]) if f[1] == "Object" else max(cands, key=lambda p: p[3])))
            m = POINT.match(f[1] or "")
            if m and size:
                n = int(m.group(1))
                each = size // n
                got = []
                for k in range(n):
                    c = [p for p in parts if p[0] == off + k * each and p[1] == each and p[4].kind != "struct"]
                    if c:
                        got.append((f[0] + "." + "XYZ"[k], max(c, key=lambda p: p[3])))
                if len(got) == n:
                    comps += got
                    if not cands:
                        found.append((f, None))
        inside = [f for f in placed if num(f[2]) < extent]
        leaves = [(q[0], q[0] + q[1]) for q in parts if q[4].kind not in ("struct", "array") and q[1]]

        def across(f):
            a, b = num(f[2]), num(f[2]) + num(f[3])
            return any(max(a, c) < min(b, e) and not (a <= c and e <= b) and not (c <= a and b <= e) for c, e in leaves)

        cut = [f for f in inside if across(f)]
        if len(cut) * 5 > len(inside):
            left["layouts disagree"].append(f"{sig} {sub} ({typ}): {len(cut)} of {len(inside)} of Mutagen's placed fields lie across the edge of an xEdit member of {xpath}")
            return
        for f, best in found:
            if best is not None:
                value_pair(sig, f, sub, best[2], best[4])
        for path, best in comps:
            add(sig, path, sub, best[2], "same place")
        # the object that is the whole subrecord (or one item of the array), and the list
        wholes = [f for f in fields if f[1] == "Object" and num(f[2]) is None and stars(f[0]) <= base + 1
                  and all(g[0] == f[0] or g[0].startswith(f[0] + ".") or g[1] == "List" for g in fields)]
        if len(wholes) == 1:
            add(sig, wholes[0][0], sub, inner_path if wholes[0][0].endswith("[*]") else xpath, "same subrecord")
            if d.kind == "array":
                for g in fields:
                    if g[1] == "List" and wholes[0][0] == g[0] + "[*]":
                        add(sig, g[0], sub, xpath, "same subrecord")
        elif not found:
            tops = [f for f in here if f[1] not in ("Object", "List") and not f[0].endswith("[*]")]
            if len(tops) == 1 and len([f for f in here if f[1] != "Object"]) == 1 and num(tops[0][3]) in (None, body.size):
                value_pair(sig, tops[0], sub, xpath, d)     # the whole struct is one Mutagen value (a color)
            else:
                left["nothing to match"].append(f"{sig} {sub} ({typ}): {xpath} (a struct); Mutagen has {len(here)} fields there, none with a place")
        return
    if d.kind in ("unknown", "empty") or (d.kind == "opaque" and not d.name):
        return
    if d.kind == "array" and d.names:
        # an array of named elements (Male, Female): Mutagen's field of the same name
        got = False
        for f in fields:
            for name in d.names:
                if name and f[0].split(".")[-1].lower() == name.replace(" ", "").lower():
                    got = add(sig, f[0], sub, xpath + "\\" + name, "same subrecord") or got
        if got:
            return
    items = [f for f in fields if f[0].endswith("[*]") and stars(f[0]) == base + (0 if all(x[0].endswith("[*]") for x in here) else 1)]
    values = [f for f in here if f[1] not in ("List", "Object") and not f[0].endswith("[*]")]
    if len(values) > 1:
        depth = min(f[0].count(".") for f in values)
        values = [f for f in values if f[0].count(".") == depth]
    if len(values) == 1:
        value_pair(sig, values[0], sub, xpath, d)
    elif not values and len(items) == 1:
        # a list: its item is the array's element, or the subrecord that repeats
        inner = elem if elem is not None else d
        value_pair(sig, items[0], sub, xpath + ("\\" + (elem.name or "?") if elem is not None and elem.name else ""), inner)
    else:
        left["nothing to match"].append(f"{sig} {sub} ({typ}): {xpath} ({d.kind}); Mutagen has {len(values)} values and {len(items)} lists there")


def alike(a, b):
    short, long = (a, b) if len(a) <= len(b) else (b, a)
    return a == b or (len(short) >= 4 and len(long) > len(short) and long.startswith(short))


def name_words(s):
    return [w.lower() for w in re.findall(r"[A-Z]?[a-z]+|[A-Z]+(?![a-z])|\d+", s)]


def share(a, b):
    wb = name_words(b)
    return sum(1 for w in name_words(a) if any(alike(w, x) for x in wb))


def pair_checked(sig, typ, sub, fields, xpath, d):
    """pair_group, taken back when the names it paired by place mostly share no word."""
    before = set(pairs)
    pair_group(sig, typ, sub, fields, xpath, d)
    new = [k for k in pairs if k not in before]
    by_place = [k for k in new if pairs[k][2] == "same place" and named(pairs[k][1].split("\\")[-1])]
    if len(by_place) >= 6:
        good = sum(1 for k in by_place if share(k[1].split(".")[-1], pairs[k][1].split("\\")[-1]))
        if good * 2 < len(by_place):
            for k in new:
                stats[pairs[k][2]] -= 1
                del pairs[k]
            left["names disagree"].append(f"{sig} {sub} ({typ}): {good} of {len(by_place)} pairs by place share a word, {xpath}")


def clusters(fields):
    """The fields of one subrecord, by the object or the value they belong to."""
    out = []
    for f in sorted(fields, key=lambda f: f[0]):
        for root, members in out:
            if f[0].startswith(root + "."):
                members.append(f)
                break
        else:
            out.append((f[0], [f]))
    return out


def choose(root, defs):
    """The xEdit definition a Mutagen path means, by the names around both."""
    container = root.rsplit(".", 1)[0] if "." in root else ""
    scored = []
    for xpath, (d, repeating) in defs.items():
        xcontainer = xpath.rsplit("\\", 1)[0]
        # then the one that says the least besides: "Conditions" is "\\Conditions\\Condition\\CTDA", not a phase's
        extra = len(name_words(xpath)) - share(xpath, root)
        scored.append(((share(container, xcontainer), share(root, xpath), -extra), xpath, d))
    top = max(x[0] for x in scored)
    best = [x for x in scored if x[0] == top]
    if len(best) == 1:
        return best[0][1], best[0][2]
    if len({(x[1].rsplit("\\", 1)[-1], x[2].kind, x[2].size) for x in best}) == 1:
        return best[0][1], best[0][2]   # the same element under several parents: the first stands for them
    return None


for sig in sorted(types_of_sig):
    if sig not in xedit:
        left["no xEdit definition"].append(sig)
        continue
    for path, xpath in HEADER:
        if path in paths_of_sig[sig]:   # the plugin's own header record (TES4) has fewer
            add(sig, path, "", xpath, "record header")
    if sig in major_flags and record_flags.get(sig):
        flag_pairs(sig, major_flags[sig][0], "", "\\Record Header\\Record Flags", record_flags[sig], major_flags[sig][1])
    for typ in types_of_sig[sig]:
        for sub, fields in by_sub.get((sig, typ), {}).items():
            defs = xedit[sig].get(sub)
            if not defs:
                continue
            distinct = {}
            for xpath, d, repeating in defs:
                distinct.setdefault(xpath, (d, repeating))
            if len(distinct) == 1:
                xpath, (d, _) = next(iter(distinct.items()))
                pair_checked(sig, typ, sub, fields, xpath, d)
                continue
            # defined in several places: each of Mutagen's takes the one the names around it point to
            for root, members in clusters(fields):
                got = choose(root, distinct)
                if got is None:
                    left["defined twice"].append(f"{sig} {sub} ({typ}) {root}: " + " | ".join(sorted(distinct))[:200])
                else:
                    told_apart.append(f"{sig} {sub}: {root} = {got[0]}")
                    pair_checked(sig, typ, sub, members, got[0], got[1])

# ---------------------------------------------------------------- out
os.makedirs(out_dir, exist_ok=True)
with io.open(os.path.join(out_dir, "xedit-pairs.tsv"), "w", encoding="utf-8", newline="\n") as f:
    f.write(f"# xEdit's name for each Mutagen field ({game_name}), from xEdit's own definitions (Core\\wbDefinitions{game_file}.pas):\n")
    f.write("# a pair is the same bytes of the file on both sides (build\\xedit_names.py). No pair was checked on records. Don't edit by hand: rerun the script.\n")
    f.write("Sig\tSubrecord\txEditPath\tMutagenPath\tMethod\tRecordsChecked\tAgree\tDisagree\tTranslation\n")
    for (sig, path), (sub, xpath, method, translation) in sorted(pairs.items()):
        f.write(f"{sig}\t{sub}\t{xpath}\t{path}\t{method}\t0\t0\t0\t{translation}\n")
with io.open(os.path.join(out_dir, "xedit-record-names.tsv"), "w", encoding="utf-8", newline="\n") as f:
    f.write(f"# xEdit's record type names for {game_name}: xEdit source, Core\\wbDefinitions{game_file}.pas (build\\xedit_names.py)\n")
    f.write("Sig\tName\n")
    for sig in sorted(record_names):
        f.write(f"{sig}\t{record_names[sig]}\n")


def words(s):
    return {w.lower() for w in re.findall(r"[A-Z]?[a-z]+|[A-Z]+(?![a-z])|\d+", s)}


placed = [(k, v) for k, v in pairs.items() if v[2] in ("same place", "same bit") and named(v[1].split("\\")[-1])]
unlike = [(k, v) for k, v in placed if not (words(k[1].split(".")[-1]) & words(v[1].split("\\")[-1]))]
lines = [
    f"xEdit records read: {len(xedit)} ({sum(len(v) for v in xedit.values())} subrecord definitions); variables {len(variables)}, helper functions {len(functions)}",
    f"Mutagen record signatures: {len(types_of_sig)}; without an xEdit definition: {', '.join(left['no xEdit definition']) or 'none'}",
    f"Pairs: {len(pairs)} (" + ", ".join(f"{k} {v}" for k, v in stats.items()) + f"); enum members named: {enum_members}",
    f"Pairs by place or bit whose two names share a word: {len(placed) - len(unlike)} of {len(placed)}",
]
for why in ("defined twice", "layouts disagree", "names disagree", "nothing to match"):
    lines.append(f"Left out, {why}: {len(left[why])}")
    lines += ["  " + x for x in left[why]]
lines.append(f"Flags numbered 0, 1, 2 in Mutagen (not paired by bit): {', '.join(sorted(odd_flags)) or 'none'}")
lines.append(f"Structs both sides give a whole size: {len(sizes_same) + len(sizes_differ)}; the same size: {len(sizes_same)}; another size: {len(sizes_differ)}")
lines += ["  " + x for x in sizes_differ]
lines.append(f"Told apart by the names around them: {len(told_apart)}")
lines += ["  " + x for x in told_apart]
lines.append(f"Pairs by place or bit whose names share no word: {len(unlike)}")
lines += [f"  {k[0]} {v[0]}: {k[1]} = {v[1]}" for k, v in sorted(unlike)]
text = "\n".join(lines) + "\n"
if report_path:
    io.open(report_path, "w", encoding="utf-8", newline="\n").write(text)
print("\n".join(l for l in lines if not l.startswith("  ")))
