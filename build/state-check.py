# The derived state columns (an object's Versioning, a data block's DataTypeState) of every record type that has a
# hand-read layout, held against Mutagen by build/layout-check.py: these have no bytes of their own, so a reader works
# them out from where the data ends, and a hand layout that lays the object out must give what Mutagen's reader sets.
#   python -I build/state-check.py <Game> <plugin[,plugin]> --home <an existing folder> [--skip Type,Type] [--only Type,Type]
#     [--all: every record type, not only those with a hand layout] [--pack <a pack's folder>: another build]
# BETHAGENT_DATA_<GAME> must be set, as for layout-check.py.
import json, os, sqlite3, subprocess, sys

def main():
    a = sys.argv[1:]
    game, plugins = a[0], a[1]
    home = a[a.index("--home") + 1]
    skip = set(a[a.index("--skip") + 1].split(",")) if "--skip" in a else set()
    only = set(a[a.index("--only") + 1].split(",")) if "--only" in a else None
    here = os.path.dirname(os.path.abspath(__file__))
    pack = a[a.index("--pack") + 1] if "--pack" in a else os.path.join(here, "..", "BethAgent.Pack", "bin", game, "Release", "net10.0")
    db = sqlite3.connect(os.path.join(pack, "schema.db"))
    types = [r[0] for r in db.execute("select Type from RecordTypes order by 1" if "--all" in a else "select distinct Object from HandLayouts where Kind = 'Record' order by 1")]
    known = {r[0] for r in db.execute("select Type from RecordTypes")}
    env = dict(os.environ, BETHAGENT_HOME=home)
    total = [0, 0, 0, 0]
    for t in types:
        if t not in known or t in skip or (only is not None and t not in only): continue
        out = subprocess.run([os.path.join(pack, "BethAgent.Pack.exe"), "query", f"select * from {t} limit 0;", "--plugins", plugins, "--format", "json"],
                             capture_output=True, text=True, encoding="utf-8", errors="replace", env=env, stdin=subprocess.DEVNULL).stdout
        try: cols = json.loads(out)["data"]["columns"]
        except Exception: print(f"{t}: no column list ({out[:120]!r})"); continue
        want = [c for c in cols if c.endswith("Versioning") or c.endswith("DataTypeState")]
        if not want: continue
        r = subprocess.run([sys.executable, "-I", os.path.join(here, "layout-check.py"), game, t, plugins, "--columns", ",".join(want), "--home", home] + (["--pack", pack] if "--pack" in a else []),
                           capture_output=True, text=True, encoding="utf-8", errors="replace", env=env, stdin=subprocess.DEVNULL)
        lines = [l for l in r.stdout.splitlines() if l.startswith("TOTAL")]
        if not lines: print(f"{t}: layout-check said nothing ({(r.stdout + r.stderr)[-200:]!r})"); continue
        for l in lines:
            print(l[:230])
            import re
            m = re.search(r": (\d+) records .*?, (\d+) equal, (\d+) different, (\d+) through Mutagen", l)
            if m:
                for i in range(4): total[i] += int(m.group(i + 1))
    print(f"ALL {game} {plugins}: {total[0]} record-columns, {total[1]} equal, {total[2]} different, {total[3]} through Mutagen")

main()
