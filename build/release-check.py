"""The second half of build/release-check.sh: the zip, the install and the questions. See that script for what is checked.

  python -I build/release-check.py <zip> <install folder> <build folder> <empty app-data folder> <logs folder> <mcp-ask.py>
"""
import getpass, hashlib, json, os, re, shutil, socket, struct, subprocess, sys, zipfile

zip_path, install, built_in, appdata, logs, mcp_ask = sys.argv[1:7]
fails = []
elsewhere = os.environ.get('SystemRoot', r'C:\Windows')    # commands are run from a folder that is not BethAgent's
GAMES = {'Starfield': 'Starfield.esm', 'Skyrim': 'Skyrim.esm', 'Fallout4': 'Fallout4.esm', 'Fallout3': 'Fallout3.esm',
         'FalloutNV': 'FalloutNV.esm', 'Oblivion': 'Oblivion.esm'}


def ok(text): print('PASS  ' + text)


def bad(text):
    print('FAIL  ' + text); fails.append(text)


def check(cond, text, detail=''):
    ok(text) if cond else bad(text + (': ' + detail if detail else ''))


# The environment a downloader has: no BethAgent variable, and app-data folders with no Claude in them, so that even a
# Setup.cmd run without /noregister would find nothing to register with through them.
env = {k: v for k, v in os.environ.items() if not k.upper().startswith(('BETHAGENT_', 'SFSEARCH_', 'DOTNET_', 'NUGET_'))}
env['LOCALAPPDATA_REAL'] = os.environ.get('LOCALAPPDATA', '')
# What this build calls itself, the version that is out, and the Mutagen it is built with: the tree's own words
props = open(os.path.join(built_in, 'Directory.Build.props'), encoding='utf-8-sig').read()
prop = lambda name: re.search(rf'<{name}[^>]*>([^<]+)</{name}>', props).group(1)
VERSION, LAST, MUTAGEN = prop('BethAgentVersion'), prop('BethAgentLastRelease'), prop('MutagenVersion')


def run(args, timeout=600, **more):
    p = subprocess.run(args, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=more.pop('env', env), timeout=timeout, **more)
    return p.returncode, p.stdout.decode('utf-8', 'replace')


def beth_run(*args, **more):
    """beth.cmd with arguments, as a terminal runs it. (cmd /c drops the outer quotes of a line that starts with one
    and has more than two, so the whole line is quoted once more and /s says so.)"""
    return run('cmd /s /c "' + subprocess.list2cmdline([beth, *args]) + '"', cwd=elsewhere, **more)


# ---------------------------------------------------------------- 2. the zip
z = zipfile.ZipFile(zip_path)
names = z.namelist()
tops = sorted({n.split('/')[0] for n in names})
check(not [n for n in names if '\\' in n], f'the zip has {len(names)} entries, every name with forward slashes')
check(tops == ['BethAgent'], 'the zip unpacks to one folder, BethAgent', str(tops))
need = ['BethAgent/bin/BethAgent.exe', 'BethAgent/bin/coreclr.dll', 'BethAgent/bin/hostfxr.dll', 'BethAgent/Setup.cmd', 'BethAgent/beth.cmd',
        'BethAgent/bethagent.home', 'BethAgent/README.md', 'BethAgent/AGENTS.md', 'BethAgent/LICENSE', 'BethAgent/THIRD_PARTY_NOTICES.md',
        'BethAgent/licenses/README.md', 'BethAgent/licenses/dotnet.LICENSE.TXT', 'BethAgent/agent-docs/skills/bethagent/SKILL.md',
        'BethAgent/tools/champollion/Champollion.exe']
need += [f'BethAgent/packs/{g.lower()}/{f}' for g in GAMES for f in ('pack.json', 'BethAgent.Pack.dll', 'schema.db')]
missing = [n for n in need if n not in names]
check(not missing, '.NET, the six games, the guides, the licences and Champollion are in the zip', ', '.join(missing))
stray = [n for n in names if n.lower().endswith(('.pdb', '.mcp.json')) or '/games/' in n or '/scratch/' in n or n.endswith('bethagent.json')]
check(not stray, 'no debug files, settings or working files in the zip', ', '.join(stray[:5]))
GAME_FILES = ('.esm', '.esp', '.esl', '.ba2', '.bsa', '.strings', '.dlstrings', '.ilstrings', '.pex', '.nif', '.dds')
theirs = [n for n in names if n.lower().endswith(GAME_FILES)]
for d, dirs, fs in os.walk(built_in):
    dirs[:] = [x for x in dirs if x not in ('bin', 'obj', 'dist', 'out', '.git')]
    theirs += [os.path.relpath(os.path.join(d, f), built_in) for f in fs if f.lower().endswith(GAME_FILES)]
check(not theirs, "no plugin, archive or other file of a game in the zip or its source", ', '.join(theirs[:5]))
check(VERSION != LAST and os.path.basename(zip_path) == f'BethAgent-{VERSION}-win-x64.zip', f'this is version {VERSION}, and the one that is out is {LAST}', os.path.basename(zip_path))
# The texts that go out name the Mutagen that is in it, by version, branch and commit (GPL: the source of what is shipped)
core = zipfile.ZipFile(os.path.join(built_in, 'packages', f'Mutagen.Bethesda.Core.{MUTAGEN}.nupkg'))
repo = re.search(r'<repository [^>]*>', core.read(next(n for n in core.namelist() if n.endswith('.nuspec'))).decode('utf-8')).group(0)
branch, commit = re.search(r'branch="(?:refs/heads/)?([^"]+)"', repo).group(1), re.search(r'commit="([^"]+)"', repo).group(1)
for f, words_ in (('README.md', (VERSION, MUTAGEN, branch)), ('THIRD_PARTY_NOTICES.md', (MUTAGEN, branch, commit)), ('DEVELOPING.md', (MUTAGEN, branch, commit[:8])), ('nuget.config', (MUTAGEN, branch))):
    text = open(os.path.join(built_in, f), encoding='utf-8-sig').read()
    lost = [w for w in words_ if w not in text]; old = sorted({m for m in re.findall(r'0\.55\.0-[a-z]+\.\d+', text) if m != MUTAGEN})
    check(not lost and not old, f'{f} names {", ".join(w[:12] for w in words_)}', f"without {lost}; names {old} too" if old else f'without {lost}')
packed = sorted(f for f in os.listdir(os.path.join(built_in, 'packages')) if f.startswith('Mutagen.Bethesda.') and '.0.55.0-' in f and not f.endswith(f'{MUTAGEN}.nupkg'))
check(not packed, f'packages holds no Mutagen but {MUTAGEN}', ', '.join(packed[:4]))

# ---------------------------------------------------------------- unpack as Windows does
tar = os.path.join(os.environ.get('SystemRoot', r'C:\Windows'), 'System32', 'tar.exe')
code, out = run([tar, '-xf', zip_path, '-C', install])
home = os.path.join(install, 'BethAgent')
unpacked = sum(len(fs) for _, _, fs in os.walk(home))
check(code == 0 and unpacked == len(names), f"Windows' tar unpacked {unpacked} files into {install}", out[:200])
exe = os.path.join(home, 'bin', 'BethAgent.exe')
beth = os.path.join(home, 'beth.cmd')

# Marked as made for Windows' shadow stack (CET), as the .NET SDK does by itself, the program crashes when Mod Organizer 2 starts it (GAPS S301)
def cet(path):
    b = open(path, 'rb').read(); u = lambda f, at: struct.unpack_from(f, b, at)[0]; pe = u('<I', 0x3c); opt = pe + 24
    sections = [struct.unpack_from('<IIII', b, opt + u('<H', pe + 20) + 40 * i + 8) for i in range(u('<H', pe + 6))]
    rva, size = struct.unpack_from('<II', b, opt + 112 + 6 * 8); at = next((rva - va + raw for vs, va, rs, raw in sections if va <= rva < va + max(vs, rs)), None)
    return at is not None and any(u('<I', at + 28 * i + 12) == 20 and u('<I', u('<I', at + 28 * i + 24)) & 1 for i in range(size // 28))
check(not cet(exe), "BethAgent.exe isn't marked CET compatible: Mod Organizer 2 can start it")

# ---------------------------------------------------------------- 3. private words (before anything has run there)
user = getpass.getuser()
profile = os.environ.get('USERPROFILE', '')
words = {'the user name': user, 'the PC name': socket.gethostname(), 'the user folder': profile, 'the build folder': built_in}
for i, w in enumerate(filter(None, os.environ.get('BA_PRIVATE', '').split(','))): words[f'private word {i + 1}'] = w.strip()
# (folders of the PC the libraries were built on: looked for in the download, not in the source, whose scripts name some)
folders = {f'the folder {w.strip()}': w.strip() for w in os.environ.get('BA_ZIP_WORDS', '').split(',') if w.strip()}; words.update(folders)
# (two libraries that have been out since 1.0.7 as they are: they name the folder of their debug file, and no person. Known by
# name and by content, and for a folder only: any other file, or another build of these, is a fault)
KNOWN = {'bin\\Mutagen.Bethesda.Serialization.dll': '7927f059a94c6ad3ea3f5349a918b96d673b3427e8f66ae4e69e86577f246144',
         'bin\\Mutagen.Bethesda.Serialization.Newtonsoft.dll': 'ae03bcdf154b502879f80f400f2b259b2d817c4e4128594ea768781024e636f6'}
known = []
if not os.environ.get('BA_PRIVATE'): print('NOTE  BA_PRIVATE is not set: an email address or a nickname in the download would not be found')
hits = {k: [] for k in words}
for d, _, fs in os.walk(home):
    for f in fs:
        raw = open(os.path.join(d, f), 'rb').read(); data = raw.lower()
        for k, w in words.items():
            if len(w) < 3: continue
            for form in (w, w.replace('\\', '/'), w.replace('\\', '\\\\')):
                if form.lower().encode('utf-8') in data or form.lower().encode('utf-16-le') in data:
                    name = os.path.relpath(os.path.join(d, f), home)
                    if k in folders and KNOWN.get(name) == hashlib.sha256(raw).hexdigest(): known.append(name); break
                    hits[k].append(name); break
for k, files in hits.items():
    but = f" (but {', '.join(sorted(set(known)))}: known by name and SHA-256)" if k in folders and known else ''
    check(not files, f'no file of the download holds {k}{but}', f'{len(files)} file(s): ' + ', '.join(sorted(files)[:6]))
# The source the download was built from (what a public repository would hold: the committed tree without design\).
# The build's own outputs and the package cache are not source.
src_hits = {k: [] for k in words if k != 'the build folder' and k not in folders}
for d, dirs, fs in os.walk(built_in):
    dirs[:] = [x for x in dirs if x not in ('bin', 'obj', 'dist', 'out', '.git')]
    for f in fs:
        if f.endswith('.nupkg'): continue
        data = open(os.path.join(d, f), 'rb').read().lower()
        for k in src_hits:
            w = words[k]
            if len(w) < 3: continue
            for form in (w, w.replace('\\', '/'), w.replace('\\', '\\\\')):
                if form.lower().encode('utf-8') in data or form.lower().encode('utf-16-le') in data:
                    src_hits[k].append(os.path.relpath(os.path.join(d, f), built_in)); break
for k, files in src_hits.items():
    check(not files, f'no source file holds {k}', f'{len(files)} file(s): ' + ', '.join(sorted(files)[:6]))

# ---------------------------------------------------------------- 4. Setup.cmd /noregister
setup_env = dict(env, LOCALAPPDATA=appdata, APPDATA=appdata)
code, out = run(['cmd', '/c', os.path.join(home, 'Setup.cmd'), '/noregister'], env=setup_env, cwd=os.environ.get('SystemRoot', r'C:\Windows'))
open(os.path.join(logs, 'setup.txt'), 'w', encoding='utf-8').write(out)
check('Nothing was registered' in out and 'Registering BethAgent' not in out, 'Setup.cmd /noregister ran and registered nothing', out[-300:])
check(f'BethAgent {VERSION}' in out and "didn't start" not in out, 'Setup.cmd: BethAgent starts', out[:300])
# A program that can't start (a file taken by a virus scanner, half an unpack): Setup.cmd says so and goes no further
part = os.path.join(home, 'bin', 'hostfxr.dll'); os.rename(part, part + '.gone')
try:
    code, broken = run(['cmd', '/c', os.path.join(home, 'Setup.cmd'), '/noregister'], env=setup_env, cwd=os.environ.get('SystemRoot', r'C:\Windows'))
    check("BethAgent didn't start" in broken and 'Nothing was registered' not in broken, "Setup.cmd says when BethAgent can't start, and stops there", broken[-300:])
finally: os.rename(part + '.gone', part)
settings = os.path.join(home, 'bethagent.mcp.json')
try:
    s = json.loads(open(settings, 'rb').read().decode('utf-8'))['mcpServers']['bethagent']
    check(os.path.normcase(s['command']) == os.path.normcase(exe) and os.path.isfile(s['command']) and s['args'] == ['mcp', '--home', home],
          'bethagent.mcp.json is UTF-8 JSON and names the program and folder that are there', json.dumps(s, ensure_ascii=False))
except Exception as e:
    bad(f'bethagent.mcp.json: {e}')

# ---------------------------------------------------------------- 5. the command line, from another folder
code, out = beth_run('version')
version_line = out.strip().splitlines()[0] if out.strip() else ''
check(code == 0 and re.match(rf'BethAgent {re.escape(VERSION)}(?![\d.])', version_line) is not None and MUTAGEN in out, f'version: {version_line[:120]}', out[:300])
code, out = beth_run('packs')
check(code == 0 and all(g.lower() in out.lower() for g in GAMES), 'packs lists the six games', out[:400])
installed = []
for g, main in GAMES.items():
    code, out = beth_run('--game', g, 'query', 'select count(*) from Weapon;', '--plugins', main)
    cells = [l.strip('| ').strip() for l in out.splitlines() if l.startswith('|')]
    number = next((c for c in cells if c.replace(',', '').isdigit()), None)
    if number and int(number.replace(',', '')) > 0:
        installed.append(g); ok(f'{g}: found by itself, {number} weapons in {main}')
    elif 'SetData' in out and "Couldn't find" in out:
        ok(f'{g}: not installed on this PC, and the answer says how to name its Data folder')
    else:
        bad(f'{g}: {out.strip()[:400]}')
check(installed, f'at least one game is installed here to ask ({len(installed)} of 6)')
# Every game's stored queries against that game's own field names (1.0.0 went out with four of Starfield's naming
# fields the Mutagen build no longer has: no check asked)
for g in GAMES:
    code, out = beth_run('--game', g, 'saved', 'check')
    m = re.search(r'(\d+) of (\d+) stored queries are in order', out)
    if m and m.group(1) == m.group(2) and int(m.group(2)) > 0:
        ok(f'{g}: its {m.group(2)} stored queries are in order')
    elif m:
        faulty = [l.split()[1] for l in out.splitlines() if l.startswith('FAULTY') and len(l.split()) > 1]
        bad(f"{g}: {m.group(1)} of {m.group(2)} stored queries are in order; faulty: {', '.join(faulty)}")
    elif g not in installed:
        ok(f'{g}: not installed on this PC; its stored queries were not checked')
    else:
        bad(f'{g}: saved check gave no count: {out.strip()[:300]}')

# ---------------------------------------------------------------- 6. the service
if installed:
    g = installed[0]
    code, out = beth_run('service', 'start')
    check(code == 0 and 'tarted' in out, 'service start', out[-300:])
    code, out = beth_run('--game', g, 'find', GAMES[g][:-4])
    check(code == 0 and '[cost]' in out, f'a question through the service ({g})', out[:300])
    code, out = beth_run('service', 'status')
    check(code == 0 and 'running' in out.lower(), 'service status says it is running', out[:300])

    # ------------------------------------------------------------ 7. the agent server, as Setup.cmd registers it
    calls = os.path.join(logs, 'mcp-calls.json')
    json.dump([{'tool': 'beth_status', 'args': {}, 'lines': 60},
               {'tool': 'beth_query', 'args': {'game': g, 'sql': 'select count(*) as N from Weapon', 'plugins': GAMES[g]}, 'lines': 6}], open(calls, 'w'))
    code, out = run([sys.executable, '-I', mcp_ask, f'{exe}|mcp|--home|{home}', home, calls], env={k: v for k, v in env.items()})
    open(os.path.join(logs, 'mcp.txt'), 'w', encoding='utf-8').write(out)
    first = out.splitlines()[:2]
    check(code == 0 and f'server: bethagent {VERSION}' in out.lower() and 'tools: 12' in out and '(isError)' not in out,
          'the agent server: ' + ' | '.join(l[:90] for l in first), out[:600])
    check(home.lower() in out.lower(), "the agent server works in the folder --home names, with no variable set", out[:600])

    # ------------------------------------------------------------ 8. no installed .NET in the running programs
    ps = ("Get-Process BethAgent -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $env:BA_EXE } | "
          "ForEach-Object { $_.Modules | ForEach-Object { $_.FileName } } | Sort-Object -Unique")
    code, out = run(['powershell', '-NoProfile', '-Command', ps], env=dict(env, BA_EXE=exe))
    modules = [l.strip() for l in out.splitlines() if l.strip()]
    inside = [m for m in modules if os.path.normcase(m).startswith(os.path.normcase(home))]
    outside = [m for m in modules if not os.path.normcase(m).startswith(os.path.normcase(home)) and not os.path.normcase(m).startswith(os.path.normcase(elsewhere))]
    check(len(inside) > 20 and any(m.lower().endswith('coreclr.dll') for m in inside) and not outside,
          f"the running programs load .NET from BethAgent's folder only ({len(inside)} libraries from it, {len(modules) - len(inside)} of Windows)",
          'from elsewhere: ' + ', '.join(outside[:6]) if outside else out[:300])

    # A game's programs load that game's Mutagen library, not the other games' too (each costs time and memory at every start: GAPS S311)
    others = [m for m in inside if re.fullmatch(r'mutagen\.bethesda\.(oblivion|skyrim|starfield|fallout3|fallout4|falloutnv)\.dll', os.path.basename(m).lower())
              and os.path.basename(m).lower() != f"mutagen.bethesda.{'fallout3' if g == 'FalloutNV' else g.lower()}.dll"]
    own = [m for m in inside if os.path.basename(m).lower().startswith('mutagen.bethesda.')]
    check(own and not others, f"the programs for {g} load that game's record types only", 'too: ' + ', '.join(os.path.basename(m) for m in others) if others else f'no Mutagen library among the {len(inside)} loaded')

    code, out = beth_run('service', 'stop')
    check(code == 0, 'service stop', out[-200:])
    code, out = run(['powershell', '-NoProfile', '-Command', "@(Get-Process BethAgent -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $env:BA_EXE }).Count"], env=dict(env, BA_EXE=exe))
    check(out.strip() == '0', 'no BethAgent program from the install is left running', out.strip()[:100])

# ---------------------------------------------------------------- 8a. a PC that is always short of memory
if installed:
    # (a floor no PC reaches: every new command waits for memory that never comes. One must run all the same, S278)
    short = dict(env, BETHAGENT_MEMORY_FLOOR_MB='1000000')
    beth_run('service', 'start', env=short)
    try: code, out = beth_run('--game', installed[0], 'query', 'select count(*) from Weapon;', '--plugins', GAMES[installed[0]], timeout=90, env=short)
    except subprocess.TimeoutExpired: code, out = -1, 'no answer in 90 s'
    check(code == 0 and re.search(r'^\| \d+ \|', out, re.M) is not None, 'a command on a PC that stays short of memory is answered', out[:300])
    beth_run('service', 'stop')

# ---------------------------------------------------------------- 8b. an update over the version that is out (BA_LAST_ZIP)
last_zip = os.environ.get('BA_LAST_ZIP')
if not last_zip: print(f'NOTE  BA_LAST_ZIP is not set: unpacking over {LAST} was not tried')
elif installed:
    g = installed[-1]; up = os.path.join(install, 'update'); os.makedirs(up)
    old_home = os.path.join(up, 'BethAgent'); old_exe = os.path.join(old_home, 'bin', 'BethAgent.exe')
    run([tar, '-xf', last_zip, '-C', up])
    ask = lambda *a: run([old_exe, *a], cwd=elsewhere)
    code, out = ask('version'); check(out.startswith(f'BethAgent {LAST}'), f'an update: starts from {out.splitlines()[0][:60] if out else "nothing"}', out[:200])
    ask('service', 'config')
    cfg = os.path.join(old_home, 'bethagent.json'); text = open(cfg, encoding='utf-8').read()
    mine = re.sub(r'("askBeforeHeavy"\s*:\s*)false', r'\1true', text); open(cfg, 'w', encoding='utf-8', newline='').write(mine)
    q = os.path.join(up, 'mine.sql'); open(q, 'w', encoding='utf-8').write('-- name: mine\n-- answers: How many weapons.\n-- param: plugin | text | needed | The plugin.\n-- scope: plugins\n-- column: N | How many.\nSELECT count(*) AS N FROM Weapon;\n')
    ask('--game', g, 'saved', 'save', 'mine', '--file', q)
    old_bin = os.path.join(up, 'old-bin'); os.makedirs(old_bin)
    for f in ('BethAgent.exe', 'BethAgent.dll', 'BethAgent.Host.dll'): shutil.copy(os.path.join(old_home, 'bin', f), old_bin)
    run([tar, '-xf', zip_path, '-C', up])
    code, out = ask('version'); check(out.startswith(f'BethAgent {VERSION}'), f'an update: unpacked over it, it is {VERSION}', out[:200])
    check(open(cfg, encoding='utf-8').read() == mine and mine != text, "an update: the settings file is as it was")
    code, out = ask('--game', g, 'saved', 'run', 'mine', f'plugin={GAMES[g]}'); check(code == 0 and re.search(r'^\| \d+ \|', out, re.M) is not None, 'an update: a saved query of the user still answers', out[:300])
    # An open agent session holds the program's three files, and an unpack that skips them leaves them old
    for f in os.listdir(old_bin): shutil.copy(os.path.join(old_bin, f), os.path.join(old_home, 'bin', f))
    code, out = ask('--game', g, 'query', 'select count(*) from Weapon;', '--plugins', GAMES[g])
    check(code != 0 and 'unpack' in out and 'Method not found' not in out, 'an update that left the old program in bin: the answer says to unpack it again', out[:300])
    shutil.rmtree(up, ignore_errors=True)

made = sorted(os.listdir(home))
print('the folder after use: ' + ' '.join(made))
sys.exit(1 if fails else 0)
