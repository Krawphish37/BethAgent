# BethAgent: instructions for coding agents

BethAgent reads the plugins of Bethesda's games (`.esm`, `.esp`, `.esl`) live and answers lookups, load-order questions, comparisons, asset checks and patch checks. Use it for all plugin data of a game it has a pack for, instead of writing a parser. It never changes a plugin, and it holds a mod's or a patch's file only while a command reads it: another program can write that file between your calls.

**Which game.** Each game is a pack; `beth_status` (or `beth.cmd packs`) says which are there: Starfield, Skyrim Special Edition, Fallout 4, New Vegas, Fallout 3 and Oblivion can have one (`Starfield`, `Skyrim`, `Fallout4`, `FalloutNV`, `Fallout3`, `Oblivion`). Name the game on every call when there is more than one pack: the tools take `game` (`"game": "Skyrim"`), the command line `--game Skyrim` before the verb. With no game named, the only pack is used, or Starfield's when there are several. A game with no pack answers with one line that says so.

**Use the `bethagent` MCP tools when they're loaded:** `beth_find`, `beth_record`, `beth_describe`, `beth_query`, `beth_refs`, `beth_compare`, `beth_loadorder`, `beth_check`, `beth_saved`, `beth_run`, `beth_job`, `beth_status`. Otherwise run the command line from any folder:
```powershell
& "<BethAgent folder>\beth.cmd" [--game <name>] <verb> [arguments]
```
A question with `%`, `^`, `|` or `&` in it (SQL, a pattern) goes to `& "<BethAgent folder>\bin\BethAgent.exe"`, the same program: Windows changes those characters before a `.cmd` file sees them.
The verbs are `find`, `record`, `describe`, `query`, `refs`, `compare`, `loadorder`, `check`, `saved`, and the reports `leveled`, `dialogue`, `sources`, `archive`, `assets`, `materials`, `scripts`, `changes`. `<verb> --help` shows a verb's options.

**Before your first lookup, read `agent-docs/skills/bethagent/SKILL.md`.** It says which tool answers which question and how to read an answer. Its `references/` folder has SQL (`sql.md`: read before writing a query) and each tool in depth (`research.md`).

The rules:
1. **Write every record as `EditorID (FormID:plugin)`.** The same six digits are different records in different plugins; `beth_find` lists them all.
2. **Don't guess field names.** `beth_describe` gives them, with xEdit's name beside each. They differ between games: ask for the game you are in.
3. **Read the `[notes]` lines** under an answer (a missing master, a patch built for an older master, a part that wasn't searched) and pass on what matters. `[source]` says which copy of which plugins was read.
4. **`[more]` means the answer was cut:** repeat the call with its cursor.
5. **Heavy work runs without asking.** Reading millions of records or a whole plugin takes seconds to a minute; what it cost is in `[cost]`. It starts only when the PC has the memory and the disk for it, and says what is missing when it hasn't. Only where the user set `askBeforeHeavy` does an answer `Not run. …` state the cost first: then repeat with `allow_heavy`.
6. **A call that returns a job number is still working:** collect it with `beth_job`.
7. **Links are FormKeys.** In SQL, match one by name with `edid(column) = '…'`.
8. **On the command line, put SQL in a file (`--file query.sql`):** that is right in every shell. Typed as an argument it ends with `;`, and the shell may change it: Windows PowerShell 5.1 drops the double quotes inside an argument without a word (write `\"` for each), and Git Bash turns an argument that starts with `/` into a Windows path. Quote FormIDs.

**Nothing about a record is stored.** BethAgent keeps, for each game in `games\<game>\` of its folder: indexes in `indexes\` (which records exist, which plugin holds each, what points at what, in-game names: never a record's values; for a big Starfield load order about 0.8 GB, made again in about 20 s) and two small things in `kept\` (decompiled scripts, a history log); and for all games working files in `scratch\<game>\` (of a command run without the service: `games\<game>\scratch\`; emptied at every service start, and held to a limit) and the service's log and long answers saved to files in `Service\`. The indexes are the user's to keep or not: `beth_run ["indexes"]` shows each one's size and what it speeds up, `["indexes", "drop", "all"]` deletes them, and `keepStartupIndexes` in `bethagent.json` says whether they stay between service starts. One more, the world link index, is made only when the user agrees (an answer offers it as `save_index`). All of these hold game and mod data: never commit, upload or share them.

**`bethagent.json` belongs to the user.** Change it only when they ask. If you're changing BethAgent's own code, read `DEVELOPING.md` in its repository first.
