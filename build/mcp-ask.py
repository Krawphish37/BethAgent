"""Asks BethAgent's agent server (the MCP program) a few tool calls over its own protocol and prints the answers.

  python -I build/mcp-ask.py <path to BethAgent.Mcp.exe> <home> <calls.json>
  python -I build/mcp-ask.py "<path to BethAgent.exe>|mcp" <home> <calls.json>      (the server as a mode of the one program)

calls.json: a list of {"tool": "beth_find", "args": {"query": "Eon", "game": "Starfield"}}.
Prints, for each call, the first lines of the answer; before them, how many tools the server lists, how long that
list is, and which tools take a game.
"""
import json, os, subprocess, sys, threading


def main():
    exe, home, calls_file = sys.argv[1], sys.argv[2], sys.argv[3]
    calls = json.load(open(calls_file, encoding="utf-8"))
    # A command that names its home itself (mcp --home <folder>, as Setup.cmd registers it) gets no other word of it
    named = '--home' in exe.split('|')
    env = {k: v for k, v in os.environ.items() if k != 'BETHAGENT_HOME'} if named else dict(os.environ, BETHAGENT_HOME=home)
    p = subprocess.Popen(exe.split('|'), stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, env=env,
                         cwd=os.environ.get('SystemRoot', home) if named else home)
    threading.Thread(target=lambda: [None for _ in p.stderr], daemon=True).start()
    n = [0]

    def send(method, params=None, note=False):
        msg = {"jsonrpc": "2.0", "method": method}
        if params is not None:
            msg["params"] = params
        if not note:
            n[0] += 1
            msg["id"] = n[0]
        p.stdin.write((json.dumps(msg) + "\n").encode("utf-8"))
        p.stdin.flush()
        if note:
            return None
        while True:
            line = p.stdout.readline()
            if not line:
                raise SystemExit("the server closed its output")
            try:
                r = json.loads(line)
            except ValueError:
                continue
            if r.get("id") == n[0]:
                return r

    init = send("initialize", {"protocolVersion": "2025-03-26", "capabilities": {}, "clientInfo": {"name": "mcp-ask", "version": "1"}})
    info = init.get("result", {}).get("serverInfo", {})
    print(f"server: {info.get('name')} {info.get('version')}")
    send("notifications/initialized", note=True)
    tools = send("tools/list").get("result", {}).get("tools", [])
    with_game = [t["name"] for t in tools if "game" in t.get("inputSchema", {}).get("properties", {})]
    print(f"tools: {len(tools)}; the list is {len(json.dumps(tools))} characters; {len(with_game)} take a game: {', '.join(with_game)}")
    for c in calls:
        r = send("tools/call", {"name": c["tool"], "arguments": c.get("args", {})})
        res = r.get("result", {})
        text = "\n".join(x.get("text", "") for x in res.get("content", []) if x.get("type") == "text") or json.dumps(r.get("error"))
        lines = text.splitlines()
        show = c.get("lines", 6)
        print(f"--- {c['tool']} {json.dumps(c.get('args', {}))}{' (isError)' if res.get('isError') or 'error' in r else ''}")
        for line in lines[:show]:
            print("  " + line[:230])
        if len(lines) > show:
            print(f"  ... {len(lines) - show} more line(s); last: {lines[-1][:200]}")
    p.stdin.close()
    try:
        p.wait(10)
    except subprocess.TimeoutExpired:
        p.kill()


main()
