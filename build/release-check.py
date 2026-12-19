"""The second half of build/release-check.sh: the zip, the install and the questions. See that script for what is checked.

  python -I build/release-check.py <zip> <install folder> <build folder> <empty app-data folder> <logs folder> <mcp-ask.py>
"""
import getpass, json, os, socket, subprocess, sys, zipfile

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

# ---------------------------------------------------------------- unpack as Windows does
tar = os.path.join(os.environ.get('SystemRoot', r'C:\Windows'), 'System32', 'tar.exe')
code, out = run([tar, '-xf', zip_path, '-C', install])
home = os.path.join(install, 'BethAgent')
unpacked = sum(len(fs) for _, _, fs in os.walk(home))
check(code == 0 and unpacked == len(names), f"Windows' tar unpacked {unpacked} files into {install}", out[:200])
exe = os.path.join(home, 'bin', 'BethAgent.exe')
beth = os.path.join(home, 'beth.cmd')

# ---------------------------------------------------------------- 3. private words (before anything has run there)
user = getpass.getuser()
profile = os.environ.get('USERPROFILE', '')
words = {'the user name': user, 'the PC name': socket.gethostname(), 'the user folder': profile, 'the build folder': built_in}
for i, w in enumerate(filter(None, os.environ.get('BA_PRIVATE', '').split(','))): words[f'private word {i + 1}'] = w.strip()
hits = {k: [] for k in words}
for d, _, fs in os.walk(home):
    for f in fs:
        data = open(os.path.join(d, f), 'rb').read().lower()
        for k, w in words.items():
            if len(w) < 3: continue
            for form in (w, w.replace('\\', '/'), w.replace('\\', '\\\\')):
                if form.lower().encode('utf-8') in data or form.lower().encode('utf-16-le') in data:
                    hits[k].append(os.path.relpath(os.path.join(d, f), home)); break
for k, files in hits.items():
    check(not files, f'no file of the download holds {k}', f'{len(files)} file(s): ' + ', '.join(sorted(files)[:6]))
# The source the download was built from (what a public repository would hold: the committed tree without design\).
# The build's own outputs and the package cache are not source.
src_hits = {k: [] for k in words if k != 'the build folder'}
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
check('BethAgent 1.' in out or 'BethAgent ' in out and 'didn\'t start' not in out, 'Setup.cmd: BethAgent starts')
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
check(code == 0 and version_line.startswith('BethAgent 1.'), f'version: {version_line[:120]}', out[:300])
code, out = beth_run('packs')
check(code == 0 and all(g.lower() in out.lower() for g in GAMES), 'packs lists the six games', out[:400])
installed = []
for g, main in GAMES.items():
    code, out = beth_run('--game', g, 'query', 'select count(*) from Weapon;', '--plugins', main)
    cells = [l.strip('| ').strip() for l in out.splitlines() if l.startswith('|')]
    number = next((c for c in cells if c.replace(',', '').isdigit()), None)
    if number:
        installed.append(g); ok(f'{g}: found by itself, {number} weapons in {main}')
    elif 'SetData' in out and "Couldn't find" in out:
        ok(f'{g}: not installed on this PC, and the answer says how to name its Data folder')
    else:
        bad(f'{g}: {out.strip()[:400]}')
check(installed, f'at least one game is installed here to ask ({len(installed)} of 6)')
# Every game's stored queries against that game's own field names (1.0.0 went out with four of Starfield's naming
# fields the Mutagen build no longer has: no check asked)
import re as _re
for g in GAMES:
    code, out = beth_run('--game', g, 'saved', 'check')
    m = _re.search(r'(\d+) of (\d+) stored queries are in order', out)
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
    json.dump([{'tool': 'beth_status', 'args': {}, 'lines': 4},
               {'tool': 'beth_query', 'args': {'game': g, 'sql': 'select count(*) as N from Weapon', 'plugins': GAMES[g]}, 'lines': 6}], open(calls, 'w'))
    code, out = run([sys.executable, '-I', mcp_ask, f'{exe}|mcp|--home|{home}', home, calls], env={k: v for k, v in env.items()})
    open(os.path.join(logs, 'mcp.txt'), 'w', encoding='utf-8').write(out)
    first = out.splitlines()[:2]
    check(code == 0 and 'server: bethagent 1.' in out.lower() and 'tools: 12' in out and '(isError)' not in out,
          'the agent server: ' + ' | '.join(l[:90] for l in first), out[:600])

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

    code, out = beth_run('service', 'stop')
    check(code == 0, 'service stop', out[-200:])
    code, out = run(['powershell', '-NoProfile', '-Command', "@(Get-Process BethAgent -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $env:BA_EXE }).Count"], env=dict(env, BA_EXE=exe))
    check(out.strip() == '0', 'no BethAgent program from the install is left running', out.strip()[:100])

made = sorted(os.listdir(home))
print('the folder after use: ' + ' '.join(made))
sys.exit(1 if fails else 0)
