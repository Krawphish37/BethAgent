#!/usr/bin/env python
"""Questions to an installed BethAgent's service and agent server over a small made Skyrim Data folder: arguments a tool
doesn't have, cursors, the JSON form, another environment than the service's, a command killed from outside, what the
command line passes on (GAPS S279, S282). No installed game is read, and no game is needed. The home is a folder of its own
under the temp folder; the service started for it is stopped at the end.

    python -I build/made-answers-serve.py <BethAgent folder>      (its bin\\BethAgent.exe and packs\\skyrim are run)

Prints PASS or FAIL for each; exit code 1 when one fails."""
import base64, ctypes, ctypes.wintypes as wt, hashlib, json, os, re, shutil, struct, subprocess, sys, tempfile, threading, time
home = os.path.abspath(sys.argv[1]); exe = os.path.join(home, 'bin', 'BethAgent.exe'); fails = 0
work = tempfile.mkdtemp(prefix='beth-serve-'); data = os.path.join(work, 'game', 'Data'); other = os.path.join(work, 'other', 'Data'); bh = os.path.join(work, 'home')
for f in (data, other, bh): os.makedirs(f)
# The marker of a download's home: the service then runs in place, not from a copy of the whole program
open(os.path.join(bh, 'bethagent.home'), 'w').write('A test home.\n')

# ---- The made plugins (as in made-answers.py)
s = lambda sig, b: sig.encode() + struct.pack('<H', len(b)) + b
z = lambda t: t.encode() + b'\0'
def rec(sig, fid, subs, flags=0): d = b''.join(subs); return sig.encode() + struct.pack('<IIIIHH', len(d), flags, fid, 0, 44, 0) + d
def grp(sig, *recs): b = b''.join(recs); return b'GRUP' + struct.pack('<I4sIII', 24 + len(b), sig.encode(), 0, 0, 0) + b
def plugin(path, masters, *groups, flags=0):
    head = rec('TES4', 0, [s('HEDR', struct.pack('<fII', 1.7, len(groups) * 2, 0x900)), s('CNAM', z('made')), *[x for m in masters for x in (s('MAST', z(m)), s('DATA', bytes(8)))]], flags)
    open(path, 'wb').write(head + b''.join(groups))
key = lambda fid, name: rec('KYWD', fid, [s('EDID', z(name))])
flst = lambda fid, name, *to: rec('FLST', fid, [s('EDID', z(name)), *[s('LNAM', struct.pack('<I', t)) for t in to]])
KEYS = 600; long_name = lambda i: f'madeKeyword_{i:04d}_' + 'x' * 60
plugin(os.path.join(data, 'Skyrim.esm'), [], grp('KYWD', *[key(0x800 + i, long_name(i)) for i in range(KEYS)]),
       grp('FLST', flst(0xE00, 'madeList', *[0x800 + i for i in range(60)]), flst(0xE01, 'madeOuter', 0xE00)), flags=1)
plugin(os.path.join(data, 'Good.esp'), ['Skyrim.esm'], grp('KYWD', key(0x01000800, 'made\u00c6ther')))
plugin(os.path.join(data, 'Many.esp'), ['Skyrim.esm'], grp('KYWD', *[key(0x800 + i, f'changed_{i:04d}_' + 'y' * 60) for i in range(60)])) # in Data, not loaded
plugin(os.path.join(other, 'Skyrim.esm'), [], grp('KYWD', key(0x800, 'elsewhere')), flags=1)
txt = os.path.join(work, 'plugins.txt'); open(txt, 'w').write('*Good.esp\n')
ALL = KEYS + 1 # the keywords the load order has

env = {k: v for k, v in os.environ.items() if not k.upper().startswith('BETHAGENT_')}
env.update(BETHAGENT_HOME=bh, BETHAGENT_PACKS=os.path.join(home, 'packs'), BETHAGENT_GAME='Skyrim', BETHAGENT_WORKERS='2', BETHAGENT_DATA_SKYRIM=data, BETHAGENT_PLUGINS_TXT_SKYRIM=txt)

def run(cmd, **more):
    r = subprocess.run(cmd, capture_output=True, text=True, encoding='utf-8', errors='replace', stdin=subprocess.DEVNULL, timeout=300, env={**env, **more})
    return r.stdout + r.stderr
def beth(*args, **more): return run([exe, *(() if args[0].lower() == 'service' else ('--game', 'Skyrim')), *args], **more)
def say(what, good, why=''):
    global fails
    fails += not good
    print(f"{'PASS' if good else 'FAIL'}  {what}" + ('' if good else ': ' + why.strip().replace('\n', '\n    ')[:1800]), flush=True)
def check(what, a, has=(), hasnt=()):
    lost = [x for x in has if not re.search(x, a)]; there = [x for x in hasnt if re.search(x, a)]
    say(what, not lost and not there, f"{'without ' + repr(lost) if lost else ''}{' with ' + repr(there) if there else ''}\n{a}")
def as_json(a):
    try: d = json.loads(a); return d if isinstance(d, dict) else {}
    except ValueError: return {}
def until(when, seconds):
    end = time.time() + seconds
    while time.time() < end:
        r = when()
        if r: return r
        time.sleep(0.25)
    return when()

# ---- The programs under a program (Windows' own list)
class Entry(ctypes.Structure):
    _fields_ = [('size', wt.DWORD), ('usage', wt.DWORD), ('pid', wt.DWORD), ('heap', ctypes.c_size_t), ('module', wt.DWORD), ('threads', wt.DWORD), ('parent', wt.DWORD), ('base', wt.LONG), ('flags', wt.DWORD), ('exe', ctypes.c_char * 260)]
k32 = ctypes.WinDLL('kernel32'); k32.CreateToolhelp32Snapshot.restype = wt.HANDLE; k32.CreateToolhelp32Snapshot.argtypes = [wt.DWORD, wt.DWORD]
k32.Process32First.argtypes = k32.Process32Next.argtypes = [wt.HANDLE, ctypes.POINTER(Entry)]; k32.CloseHandle.argtypes = [wt.HANDLE]
def programs():
    snap = k32.CreateToolhelp32Snapshot(2, 0); e = Entry(); e.size = ctypes.sizeof(Entry); found = {}
    more = k32.Process32First(snap, ctypes.byref(e))
    while more: found[e.pid] = (e.parent, e.exe.decode('mbcs', 'replace')); more = k32.Process32Next(snap, ctypes.byref(e))
    k32.CloseHandle(snap); return found
def under(pid):
    every = programs(); found, at = set(), {pid}
    while at: at = {p for p, (up, name) in every.items() if up in at and name.lower().startswith('bethagent')} - found; found |= at
    return found
ENDLESS = 'SELECT count(*) AS N FROM Keyword a JOIN Keyword b JOIN Keyword c JOIN Keyword d ON a.EditorID || b.EditorID <> c.EditorID || d.EditorID;'

# ---- The agent server, over its own protocol
class Mcp:
    def __init__(self, at=bh, **more):
        """at: its --home; None: the one BETHAGENT_HOME names."""
        self.p = subprocess.Popen([exe, 'mcp', *(['--home', at] if at else [])], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, env={**env, **more}, cwd=work); self.n = 0
        self.guard = threading.Timer(900, self.p.kill); self.guard.daemon = True; self.guard.start()
        self.says = self.send('initialize', {'protocolVersion': '2025-03-26', 'capabilities': {}, 'clientInfo': {'name': 'made-answers-serve', 'version': '1'}}).get('result', {}).get('instructions') or ''
        self.write({'jsonrpc': '2.0', 'method': 'notifications/initialized'})
    def write(self, m): self.p.stdin.write((json.dumps(m) + '\n').encode()); self.p.stdin.flush()
    def send(self, method, params):
        self.n += 1; self.write({'jsonrpc': '2.0', 'id': self.n, 'method': method, 'params': params})
        while True:
            line = self.p.stdout.readline()
            if not line: raise SystemExit('the agent server closed its output')
            try: r = json.loads(line)
            except ValueError: continue
            if r.get('id') == self.n: return r
    def __call__(self, tool, _args=None, /, **more):
        r = self.send('tools/call', {'name': tool, 'arguments': {**(_args or {}), **more}}); res = r.get('result', {})
        self.error = bool(res.get('isError')) or 'error' in r
        return '\n'.join(x.get('text', '') for x in res.get('content', []) if x.get('type') == 'text') or json.dumps(r.get('error'))
    def close(self):
        self.guard.cancel(); self.p.stdin.close()
        try: self.p.wait(15)
        except subprocess.TimeoutExpired: self.p.kill()
def wire(request):
    """One request to the service over its pipe, past the command line, whose own environment always names this home (Protocol.cs)."""
    for _ in range(40):
        for at in dict.fromkeys((bh, os.path.realpath(bh))):
            try:
                with open(r'\\.\pipe\bethagent_service_' + hashlib.sha1(at.lower().encode()).hexdigest()[:12].upper(), 'r+b', buffering=0) as p:
                    p.write((json.dumps(request) + '\n').encode()); return json.loads(p.readline())
            except (OSError, ValueError): time.sleep(0.25)
    return {}
def more_of(a): m = re.search(r'\[more\].*cursor "([^"]+)"', a); return m[1] if m else None
def counts_possible(a): return all(int(x.replace(',', '')) <= int(y.replace(',', '')) <= int(t.replace(',', '')) for x, y, t in re.findall(r'([\d,]+) to ([\d,]+) of ([\d,]+) shown', a))

try:
    # ================ Without the service
    check('without the service a query answers', beth('query', 'SELECT count(*) AS N FROM Keyword;'), [rf'\| {ALL} \|'])
    own_scratch = os.path.join(bh, 'games', 'skyrim', 'scratch')
    left = lambda: [f for _, _, fs in os.walk(own_scratch) for f in fs if f != '.bethagent-scratch']
    say('it leaves working files in the game\'s own scratch folder (what the service\'s start has to empty)', len(left()) > 0, own_scratch)
    p = subprocess.Popen([exe, '--game', 'Skyrim', 'query', ENDLESS], stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, env=env)
    until(lambda: under(p.pid) or p.poll() is not None, 60); time.sleep(4)
    kids = under(p.pid); running = p.poll() is None
    p.kill(); p.wait(30)
    gone = until(lambda: not (kids & set(programs())), 10)
    say('a command killed from outside takes the program that reads for it along', running and len(kids) > 0 and bool(gone), f'running {running}, programs under it {kids}, still there {kids & set(programs())}')
    for k in kids & set(programs()): subprocess.run(['taskkill', '/f', '/pid', str(k)], capture_output=True)
    check('bin\\BethAgent.exe gets the question as it was asked: %time%, ^, | and &', beth('query', "SELECT '%time%' AS A, 'a^b|c&d' AS B;"), [r'%time%', r'a\^b\\\|c&d'])
    line = f"[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false); & '{exe}' --game Skyrim find --text '[^\\x00-\\x7F]' --plain"
    check("the same from PowerShell, in the guide's form, an argument without spaces", run(['powershell', '-NoProfile', '-NonInteractive', '-EncodedCommand', base64.b64encode(line.encode('utf-16-le')).decode()]),
          [r'\[\^\\x00-\\x7F\]', r'000800:Good\.esp'], [r'000801:Skyrim\.esm'])
    # (the ways README and the guide give for double quotes from Windows PowerShell, which drops them; "Shield" isn't "EnergyShield", so 0 is right)
    sql_file = os.path.join(work, 'quotes.sql'); open(sql_file, 'w').write("""SELECT '["EnergyShield"]' LIKE '%"Shield"%' AS Fits;""")
    line = f"& '{exe}' --game Skyrim query --file '{sql_file}'; & '{exe}' --game Skyrim query 'SELECT ''[\\\"EnergyShield\\\"]'' LIKE ''%\\\"Shield\\\"%'' AS Fits;'"
    a = run(['powershell', '-NoProfile', '-NonInteractive', '-EncodedCommand', base64.b64encode(line.encode('utf-16-le')).decode()])
    say('double quotes from Windows PowerShell: in a file, and as \\"', len(re.findall(r'^\| 0 \|', a, re.M)) == 2 and not re.search(r'^\| 1 \|', a, re.M), a)
    check('help says up to 19 checks', beth('help'), [r'up to 19 checks'])
    d = as_json(run([exe, '--game', 'Morrowind', 'find', 'x', '--json'])); say('a wrong game on the command line, asked for as JSON', bool(d.get('error', {}).get('fix')), str(d))

    # ================ The service
    a = beth('Service', 'start')
    check('the start names the scratch folder and says what became of it', a, [r'Service started', re.escape(os.path.join(bh, 'scratch')), r'emptied at start'])
    say("the game's own scratch folder was emptied too", len(left()) == 0, str(left()))
    check('a call with another Data folder than the service has: the answer says so', beth('find', '000800:Skyrim.esm', BETHAGENT_DATA_SKYRIM=other),
          [r'madeKeyword_0000', r'\[session\] BETHAGENT_DATA_SKYRIM is ' + re.escape(other), r'Service restart'], [r'elsewhere'])
    check('a call with the same folder: nothing is said', beth('find', '000800:Skyrim.esm', BETHAGENT_DATA_SKYRIM=data + '\\'), [r'madeKeyword_0000'], [r'\[session\] BETHAGENT'])
    check('Service config while the service runs: its own values', beth('Service', 'config', BETHAGENT_WORKERS='5'),
          [r'running service', r'\| workers \| 2 \| set by BETHAGENT_WORKERS', r'BETHAGENT_WORKERS=5 \(the service: 2\)', r'BETHAGENT_DATA_SKYRIM \(the Data folder\) \| ' + re.escape(data), r'BETHAGENT_HOME \(the home\) \| [^|]+ \| set by BETHAGENT_HOME'])
    check('Service config asked where no BETHAGENT_HOME is set: nobody set it, though the service has it', wire({'op': 'config'}).get('out', ''),
          [r'running service', r'BETHAGENT_HOME \(the home\) \| ' + re.escape(bh) + r' \| the default'], [r'set by BETHAGENT_HOME'])

    mcp = Mcp()
    g = {'game': 'Skyrim'}
    def follow(what, a, has=()):
        """The beth_run call an error names, sent as it stands."""
        m = re.search(r'beth_run (\{"args": \[.*?\][^{}]*\})', a)
        if not m: return say(what, False, 'no beth_run form in: ' + a)
        b = mcp('beth_run', json.loads(m[1])); check(what, ('isError\n' if mcp.error else '') + b, has, [r'^isError', r'Error:'])
    # ---- Arguments a tool doesn't have
    check('beth_query with plugin: refused, plugins named', mcp('beth_query', g, sql='SELECT count(*) AS N FROM Keyword', plugin='Good.esp'), [r"^Error: beth_query has no argument named 'plugin'", r'Fix: write "plugins": "Good\.esp"'], [r'\[cost\]'])
    check('beth_find with plugin: in named', mcp('beth_find', g, type='KYWD', plugin='Good.esp'), [r'"in": "Good\.esp"'], [r'\[cost\]'])
    check('beth_query with limit: rows named', mcp('beth_query', g, sql='SELECT EditorID FROM Keyword', limit=3), [r'"rows": 3'], [r'\[cost\]'])
    check('a typing error in a name', mcp('beth_record', g, recrod='madeList'), [r'"record": "madeList"'])
    check("a stored query's parameter as an argument: args named", mcp('beth_saved', g, action='run', name='kw', plugin='Good.esp'), [r'"args": \{"plugin": "Good\.esp"\}'])
    follow('an argument only beth_run takes: the form it names works (check)', mcp('beth_check', g, plugin='Good.esp', max_chars=5000), [r'Good\.esp'])
    follow('the same for beth_describe', mcp('beth_describe', g, what='Keyword', all=True), [r'Keyword'])
    follow('the same for beth_query', mcp('beth_query', g, sql='SELECT count(*) AS N FROM Keyword', max_chars=5000), [rf'\| {ALL} \|'])
    follow('the same for beth_saved', mcp('beth_saved', g, action='show', name='kw', language='de'), [r'kw'])
    check("beth_check with name: the plugin, not which check", mcp('beth_check', g, name='Good.esp'), [r'Fix: write "plugin": "Good\.esp"'], [r'"what": "Good'])
    check('the same with what given too', mcp('beth_check', g, name='Good.esp', what='itm'), [r'Fix: write "plugin": "Good\.esp"'], [r'use what alone'])
    check("beth_check with a FormID: no name of a check is made of it", mcp('beth_check', g, plugin='Good.esp', formid='000800'), [r'Fix: leave it out'], [r'"what"', r'"format"'])
    check('beth_compare with record_a and record_b', mcp('beth_compare', g, kind='records', a='Skyrim.esm', b='Many.esp', record_a='000800:Skyrim.esm', record_b='000800:Skyrim.esm'), [r'Fix: write "record": "000800:Skyrim\.esm"'], [r'use record_b alone'])
    # What 1.1.2 added, through the agent server (GAPS S290, S292, S295, S297, S299)
    good = open(os.path.join(data, 'Good.esp'), 'rb').read(); at = '0x%X' % good.index(b'KYWD', good.index(b'GRUP') + 24)
    check('a record by its place in the file', mcp('beth_record', g, record=at, plugin='Good.esp'), [r'made\u00c6ther', rf'at {at}\b'], [r'Error'])
    check('two files byte by byte', mcp('beth_compare', g, kind='plugins', a='Skyrim.esm', b=os.path.join(other, 'Skyrim.esm'), bytes=True), [r'byte by byte: 0 records are the same', r'\| EDID \| 0 \|'], [r'Error'])
    check('bytes with another kind: what to ask', mcp('beth_compare', g, kind='versions', record='000800:Skyrim.esm', bytes=True), [r'^Error: bytes compares two plugin files', r'Fix: '])
    check('the form versions of every type', mcp('beth_run', g, args=['profile', '--versions', '--in', 'Skyrim.esm']), [r'\| KYWD \| 600 \| 1 \| 44: 600 \|'], [r'Error'])
    check('the records with a subrecord of one length', mcp('beth_run', g, args=['profile', '--subrecords', 'LNAM', '--length', '4', '--in', 'Skyrim.esm']), [r'madeList [^\n]*LNAM x60', r'madeOuter '], [r'Error'])
    check('the records a header lists, in a query', mcp('beth_query', g, sql='SELECT count(*) AS N FROM Plugins WHERE OverriddenForms IS NULL'), [r'\| 3 \|'], [r'Error'])
    check("the game's rules in a game whose code wasn't read", mcp('beth_check', g, plugin='@loaded', what='rules'), [r'^Error: no rule is known for Skyrim', r'Fix: '])
    check('the view game there', mcp('beth_record', g, record='madeList', view='game'), [r'^Error: nothing is known', r'Fix: '])
    check('beth_compare with type: its kind', mcp('beth_compare', g, type='versions', record='000800:Skyrim.esm'), [r'Fix: write "kind": "versions"'])
    check('beth_refs with allow_heavy: world', mcp('beth_refs', g, record='madeList', allow_heavy=True), [r"^Error: beth_refs has no argument named 'allow_heavy'", r'Fix: write "world": true'], [r'leave it out'])
    check('the same with save_index, and with false', mcp('beth_refs', g, record='madeList', allow_heavy='save_index') + '\n' + mcp('beth_refs', g, record='madeList', allow_heavy=False), [r'Fix: write "world": "save_index"', r'Fix: leave it out'], [r'"world": false'])
    check("the server's instructions name world for beth_refs' yes", mcp.says, [r'allow_heavy=true \(beth_refs[^)]*world=true\) runs it now'])
    # ---- Missing and wrongly typed ones
    check('beth_record with nothing: what it needs', mcp('beth_record'), [r'^Error: beth_record needs record', r'Fix: add "record"'])
    check('beth_run with a text for its list', mcp('beth_run', args='sources Good.esp'), [r"^Error: beth_run's args takes a list", r'"args": \["sources", "Good\.esp"\]'])
    a = mcp('beth_run', g, args='["find", "--type", "KYWD", "--limit", "3"]'); check('beth_run with its list as one text in JSON: read as that list', a, [r'\[more\] 3 of', r'\[cost\]'], [r'Error:'])
    check('the same beside an argument of the verb: in the form named', mcp('beth_run', g, args='["check", "Good.esp"]', max_chars=5000), [r'"args": \["check", "Good\.esp", "--max-chars", "5000"\]'])
    check('a text that begins as a list and is none in JSON: no words are made of its pieces', mcp('beth_run', args="['sources', 'Good.esp']"), [r"^Error: beth_run's args takes a list", r'Fix: give the verb and its words as a list'], [r'"args": \["\["', r'write "args"'])
    check("a stored query's parameters as one text in JSON", mcp('beth_saved', g, action='run', name='flst', args='{"plugin": "Skyrim.esm"}'), [r'shipped\.flst', r'madeList'], [r'Error:'])
    check('beth_query with a list for a text', mcp('beth_query', g, sql='SELECT 1', plugins=['Good.esp', 'Skyrim.esm']), [r"beth_query's plugins takes one text", r'"plugins": "Good\.esp,Skyrim\.esm"'])
    check('a word where a number belongs', mcp('beth_query', g, sql='SELECT 1', rows='many'), [r"beth_query's rows takes a whole number"])
    check('a number written as a text is taken, and null is not given', mcp('beth_query', g, sql='SELECT EditorID FROM Keyword', rows='5', plugins=None), [rf'\[more\] 5 of {ALL} rows shown'])
    # ---- Cursors
    ask = {'args': ['find', '--type', 'KYWD', '--limit', '3'], **g}
    first = mcp('beth_run', ask); c = more_of(first)
    check("beth_run: a verb's own cursor, set as cursor", mcp('beth_run', ask, cursor=c or 'none'), [r'rows 4 to 6 of', r'Next: cursor'])
    check('the same cursor among its words', mcp('beth_run', args=ask['args'] + ['--cursor', c or 'none'], **g), [r'rows 4 to 6 of'])
    ask = {'args': ['query', 'SELECT FormKey, EditorID, Plugin FROM Keyword ORDER BY 1, 3;', '--rows', '5000', '--max-chars', '1000000'], **g}
    seen, pages, page, c, second = [], 0, mcp('beth_run', ask), None, None
    while pages < 30:
        pages += 1; seen += re.findall(r'^\| ([0-9A-F]{6}:\w+\.es[mp]) \|', page, re.M); ok = counts_possible(page); c = more_of(page)
        if not c or not ok: break
        second = second or c; page = mcp('beth_run', ask, cursor=c)
    say("beth_run: the service's own cursor to the end", pages >= 2 and len(seen) == ALL == len(set(seen)) and 'That is the end' in page and bool(re.match(r'j[0-9a-f]+-\d+@\d+$', second or '')), f'{pages} pages, {len(seen)} rows, {len(set(seen))} records, cursor {second}\n' + page[-600:])
    again = mcp('beth_run', args=ask['args'] + ['--cursor', second or 'none'], **g)
    say('the same cursor among its words', seen[0:1] != re.findall(r'^\| ([0-9A-F]{6}:\w+\.es[mp]) \|', again, re.M)[0:1] and 'rows ' in again and not mcp.error, again[:600])
    ask = {'args': ['compare', 'plugin_vs_masters', 'Many.esp', '--max-chars', '1500'], **g}
    pages, page, bad = 0, mcp('beth_run', ask), ''
    while pages < 100:
        pages += 1; bad = bad or ('' if counts_possible(page) else page); c = more_of(page)
        if not c: break
        page = mcp('beth_run', ask, cursor=c)
    say('a paged compare: no impossible counts, and the last page says it is the end', pages >= 2 and not bad and 'That is the end' in page, f'{pages} pages\n' + (bad or page)[-900:])
    # ---- An error that only mentions the scope gets no call with another one
    ask = {'action': 'run', 'name': 'flst', **g}; c = more_of(mcp('beth_saved', ask, args={'plugin': 'Skyrim.esm'}, rows=1))
    check("beth_saved: the cursor of another question", mcp('beth_saved', ask, args={'plugin': 'Good.esp'}, rows=1, cursor=c or 'none'), [r"doesn't belong to this query", r'same SQL and scope'], [r'beth_run', r'winners'])
    count = 'SELECT count(*) AS N FROM Keyword;'
    check('beth_run query: plugins and the winners scope', mcp('beth_run', args=['query', count, '--plugins', 'Good.esp', '--scope', 'winners'], **g), [r'plugins were named too', r'Fix: leave plugins out'], [r'With --scope'])
    check('beth_run query: the plugins scope and no plugin: there it is named', mcp('beth_run', args=['query', count, '--scope', 'plugins'], **g), [r'names no plugin', r'With --scope: \{"args": \["query", .*"--scope", "winners"\]'])
    # ---- What an answer says of itself
    long_value = "SELECT Json FROM FormList WHERE EditorID = 'madeList'"
    check('a long value cut: the note names the way that works', mcp('beth_query', g, sql=long_value), [r'\([\d,]+ characters\)', r'format json'], [r'column alone'])
    d = as_json(mcp('beth_query', g, sql=long_value, format='json')); say('and that way gives it whole', len(((d.get('data') or {}).get('rows') or [['']])[0][0]) > 1000, str(d)[:600])
    header = '-- name: mine\n-- answers: How many keywords there are.\n-- scope: winners\n-- column: N | How many.\nSELECT count(*) AS N FROM Keyword;\n'
    check('a stored query is saved', mcp('beth_saved', g, action='save', name='mine', sql=header), [r'Saved as user\.mine'])
    check('saved again: the beth_run form that replaces it', mcp('beth_saved', g, action='save', name='mine', sql=header), [r'is there already', r'beth_run \{"args": \["saved", "save", "mine".*"--overwrite"\]'], [r'README'])
    check('a query with no header: the guide that describes it', mcp('beth_saved', g, action='save', name='mine2', sql='SELECT 1'), [r'sql\.md'], [r'README'])
    follow('a stored query with no plugin: the scope it names, through beth_run', mcp('beth_saved', g, action='run', name='kw'), [r'shipped\.kw'])
    # ---- The JSON form
    d = as_json(mcp('beth_refs', g, record='madeList', direction='both', limit=1000, format='json')); t = d.get('tables') or []
    say('format json: every table as fields', len(t) >= 2 and any('madeOuter' in str(x['rows']) for x in t[1:]) and d.get('table', {}).get('rows') == t[0]['rows'], str(d)[:900])
    for what, tool, args in (('a wrong game', 'beth_find', {'query': 'x', 'game': 'Morrowind'}), ('a cursor no longer kept', 'beth_find', {'query': 'x', 'cursor': 'j1-1@5', **g}),
                             ("an argument the tool doesn't have", 'beth_query', {'sql': 'SELECT 1', 'plugin': 'x', **g}), ("a job that isn't there", 'beth_job', {'job': 'j1-1'})):
        a = mcp(tool, args, format='json'); e = as_json(a).get('error') or {}; say(f'format json: {what} is one JSON object with its fix', bool(e.get('fix')) and str(e.get('message')).startswith('Error:'), a)
    a = mcp('beth_run', args=['loadorder', '--json'], **g); say("beth_run with --json among its words: one JSON object", 'exitCode' in as_json(a), a)
    # ---- A command whose caller has left
    p = subprocess.Popen([exe, '--game', 'Skyrim', 'query', ENDLESS], stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, env=env)
    number = lambda: re.search(r'\] job (j[0-9a-f]+-\d+): query ', beth('Service', 'status'))
    m = until(number, 60); job = m[1] if m else 'none'
    a = mcp('beth_job', job=job, wait_seconds=0, format='json'); d = as_json(a)
    say('status gives the job number of a running command; "Still working" is JSON when asked for', 'Still working' in d.get('answer', '') and d.get('job') == job and bool(d.get('state')), a)
    p.kill(); p.wait(30); time.sleep(1)
    say("with the service a command goes on when its caller is gone, and status still names it", bool(number()), beth('Service', 'status'))
    check('and it can be canceled by that number', beth('job', job, '--cancel'), [r'(?i)cancell?ed'], [r'Error'])
    say('it is gone then', bool(until(lambda: not number(), 20)), beth('Service', 'status'))
    # ---- The guide's own query for the plugins that need a master, in another letter case
    try: guide = open(os.path.join(home, 'agent-docs', 'skills', 'bethagent', 'SKILL.md'), encoding='utf-8').read()
    except OSError as e: guide = str(e)
    m = re.search(r"`(SELECT p\.Plugin FROM Plugins p, json_each\(p\.Masters\) m WHERE [^`]*)`", guide)
    check("the guide's query for a master's plugins, the master in another letter case", mcp('beth_query', g, sql=m[1].replace('darkstar.esm', 'SKYRIM.Esm')) if m else 'no such query in the guide: ' + guide[:200], [r'\| Good\.esp \|', r'\| Many\.esp \|'])
    mcp.close()
    # ---- A home that isn't there: every call says so, at once
    nowhere = os.path.join(work, 'nowhere')
    for what, at, more in (('--home', nowhere, {}), ('BETHAGENT_HOME', None, {'BETHAGENT_HOME': nowhere})):
        lost = Mcp(at, **more); t = time.time()
        said = [lost('beth_find', g, query='x'), lost('beth_find', g, query='x'), lost('beth_status'), lost('beth_job', job='j1-1', cancel=True)]; t = time.time() - t; d = as_json(lost('beth_find', g, query='x', format='json')); lost.close()
        say(f"a home that isn't there ({what}): each answer names it, at once", t < 4 and all(a.startswith("Error: BethAgent's home folder isn't there: " + nowhere) and what in a and 'Fix: put that folder back' in a and a.count('Error:') == 1 and 'ask again' not in a for a in said)
            and nowhere in str(d.get('error', {}).get('message')) and bool(d.get('error', {}).get('fix')), f'{t:.1f} s\n' + '\n'.join(said) + f'\n{d}')
    say('and none is made', not os.path.exists(nowhere), nowhere)
    # ---- Broken settings, saved again still broken
    settings = os.path.join(bh, 'bethagent.json'); broken = lambda n: open(settings, 'w').write('{\n  "queueLimit": %d,\n  "pluginsTxt": "D:\\MO2\\plugins.txt"\n}\n' % n)
    broken(70); check('settings broken while the service runs: the last good ones are used', beth('Service', 'config'), [r"WARNING: The settings file .* couldn't be read", r'the last good settings are used'])
    beth('Service', 'stop'); beth('Service', 'start')
    first = beth('Service', 'config'); time.sleep(0.1); broken(71); second = beth('Service', 'config')
    for what, a in (('at the start', first), ('saved again, still broken', second)):
        check(f'settings broken {what}: only the defaults are used', a, [r'running service', r'none of its settings is used, only the defaults', r'your own pluginsTxt neither'], [r'last good settings'])
finally:
    beth('Service', 'stop')
    shutil.rmtree(work, ignore_errors=True)
print('RESULT: PASS' if not fails else f'RESULT: FAIL ({fails})'); sys.exit(1 if fails else 0)
