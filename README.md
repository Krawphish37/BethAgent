![BethAgent: Bethesda plugin data search for AI coding agents](.github/social-preview.png)

# BethAgent

BethAgent reads the plugins of Bethesda's games (`.esm`, `.esp`, `.esl`) and answers questions about them. It's built for AI coding agents working on mods: Claude Code, Codex, Cursor and the like. You can run it by hand too. Built on [Mutagen](https://github.com/Mutagen-Modding/Mutagen).

Think of it as xEdit's data, ready for an agent to search. Instead of writing its own plugin parser and getting things subtly wrong, an agent asks BethAgent:

- What is this FormID, in every plugin that has it? What is it called in game?
- Which version of this record wins in my load order, and what does each plugin change?
- What points at this record?
- What does this mod change in its masters? Are any of its overrides ITMs?
- How does my patch differ from another patch for the same mod?
- What changed since a mod updated, and which patches did that break?
- What do this mod's Papyrus scripts do?
- Is this plugin built right? (like xEdit's Check for Errors)
- What's inside this mod's archives, and are the textures behind its materials all there?
- What can this leveled list give, and what do this quest's characters say?
- What is in this plugin's header (masters, flags, record count)? Which plugins need this one?
- Anything else, in SQL, across any plugin or the whole load order.

**It only reads.** BethAgent never changes anything in a game's Data folder.

**It reads the plugins live, every time.** BethAgent keeps no database of your records, so an answer can't be out of date, and there is nothing to rebuild after a game or mod update.

## The games
BethAgent is one program that reads six games. One service answers for all of them at once.

| Game | Its name in a call | State |
|---|---|---|
| Starfield | `Starfield` | The full set of tools. This is SFSearch's reading code |
| Skyrim Special Edition | `Skyrim` | The main tools, archives (`.bsa`), scripts and leveled lists |
| Fallout 4 | `Fallout4` | As Skyrim, with its weapon parts (OMODs, templates), `.ba2` archives and scripts |
| Fallout: New Vegas | `FalloutNV` | Record, SQL, link, dialogue, asset and leveled-list tools; `scripts` reads the scripts in the records (these games have no Papyrus) |
| Fallout 3 | `Fallout3` | As New Vegas |
| Oblivion | `Oblivion` | As New Vegas |

**How the five other games were checked.** Each was read once across a collection of mods (Skyrim about 2,200 plugins, Fallout 4 738, New Vegas 238, Oblivion 195, Fallout 3 123), and the reading faults that showed were fixed. Their xEdit field names were matched by place in xEdit's definitions, not checked on records.

**A written copy is not the same bytes.** `check <plugin> --what roundtrip` reads a plugin, writes it and compares. The copy holds the same data, but some parts come back in another order or brought up to a newer form, so it is rarely the same byte for byte; the check says so. BethAgent itself never writes to a game's folder.

**The VR editions and the original Skyrim** are read as their game: point it at the edition's folder (`beth.cmd --game Skyrim SetData "...\SkyrimVR\Data"`, or `--game Fallout4` with `Fallout 4 VR\Data`). BethAgent sees which edition it is and takes that edition's own load order. One edition of a game at a time.

**The load order** is read as each game reads it. Oblivion, Fallout 3 and New Vegas load the plugins ticked in `plugins.txt` by their files' dates, and New Vegas also every plugin with a `.nam` file beside it. With no `plugins.txt` yet (a game that was never started), only what the game loads by itself counts as loaded; `loadorder` says so, and the other plugins can still be read by name.

**Naming the game.** An agent's tool takes `game` (`"game": "Skyrim"`); the command line takes `--game Skyrim` before the verb. With no game named, Starfield is used (or the game the `BETHAGENT_GAME` environment variable names). `beth.cmd packs` lists the games.

## Get it
There are two ways. Both end with the same folder.

### Download it
You need Windows 10 or 11 (x64) and the game. Nothing else has to be installed: .NET is inside the download.

1. **From the [Releases page](https://github.com/Krawphish37/BethAgent/releases), download `BethAgent-<version>-win-x64.zip`** (about 87 MB). It holds the program and all six games.
2. **Unpack it somewhere permanent,** for example `C:\Modding\BethAgent` (avoid `Program Files`). Keep its files together: `bethagent.home` marks the folder where BethAgent keeps its settings and indexes.
3. **Run `Setup.cmd`.** It checks that BethAgent starts, lists the games, registers BethAgent with Claude Code if you have it (the command-line program, or the Claude desktop app, whose Code tab is Claude Code), and prints the settings for any other agent. `Setup.cmd /noregister` does the same but registers nothing.
4. **Start a new agent session,** approve the `bethagent` server if asked, and ask something like "what is 000CF2 in Starfield.esm?".

**If Windows warns you.** BethAgent isn't signed, so Windows may say "Windows protected your PC" when you run `Setup.cmd`: choose **More info**, then **Run anyway**. To avoid the warning, right-click the downloaded zip before unpacking, choose **Properties**, tick **Unblock** and press OK. Microsoft Defender may also show "Security scan required" the first time BethAgent runs: it is checking a program it hasn't seen before, which takes about 10 seconds, and BethAgent starts when the scan is done.

**The games** are found by themselves for Steam installs (GOG and Xbox app installs are looked for too; that wasn't tested). Any other location, or a game BethAgent doesn't find: `beth.cmd --game <name> SetData "<path to Data>"`. A game you don't have costs nothing but its part of the folder.

**A copy of the game outside Steam's folder** (a portable game, MO2's "Stock Game") works the same once you have named its `Data` folder: `beth.cmd --game Skyrim SetData "D:\Portable\Skyrim\Data"`. BethAgent remembers it.

### With Mod Organizer 2
MO2 keeps your mods in folders of its own and shows them to the game only while it runs. Tell BethAgent once which MO2 instance you play a game with, and it reads the game as MO2 shows it: the mods that are on, in MO2's order, over the game's own files, with your profile's load order.

```powershell
& "C:\Modding\BethAgent\beth.cmd" --game Skyrim SetMO2 "C:\Modding\MO2"
```
- **The folder** is the instance's: the one that holds `ModOrganizer.ini` (in MO2: the folder button, **Open Instance folder**). MO2's program folder does too, when it has one instance for that game.
- **The profile** is the one chosen in MO2, followed when you choose another. `--profile "Testing"` names one that stays.
- **Nothing has to run or be started again.** MO2 can be closed. A mod you add, switch off or move is seen at the next question.
- **Answers say where a plugin comes from:** `[source] SkyUI_SE.esp 2 KB, key …, MO2 mod SkyUI`. `loadorder` says which instance and profile are in use.
- **BethAgent only reads MO2's files**, and writes into no mod. The setting is `mo2` in `bethagent.json`; `SetMO2 off` takes it out.

A "Stock Game" folder needs nothing more: MO2's settings name it. The merge was held against MO2 2.5.2 itself, file by file in all six games, for Starfield with a global instance too (one that isn't in MO2's own folder), and for Skyrim VR, Fallout 4 VR and the original Skyrim (their instances go with `--game Skyrim` and `--game Fallout4`).

Where no instance is set and BethAgent finds one with mods for the game, `loadorder` names it in a line. A portable MO2 is found when it handles your Nexus downloads or is open; else give `SetMO2` its folder. **If your mods come from Vortex, don't set an instance:** an old one would show the game without them.

**What it can't know:** files that a plugin of MO2 adds by itself when it starts a program (Root Builder and the like). If you need those, start BethAgent's service from MO2: add it to [MO2's list of programs](https://github.com/ModOrganizer2/modorganizer/wiki/Executables-window) with the binary `C:\Modding\BethAgent\bin\BethAgent.exe`, start in `C:\Modding\BethAgent`, arguments `Service restart`, and run it. It then sees what MO2 shows it, and leaves the setting aside; `beth.cmd Service status` says `Started by Mod Organizer 2`. After a change in MO2, run it from there again. (Versions of BethAgent before 1.1.1 crash when MO2 starts them; [MO2's page on it](https://github.com/ModOrganizer2/modorganizer/wiki/Disabling-Hardware%E2%80%90enforced-Stack-Protection-to-run-protected-executables-through-USVFS).)

**Vortex** needs none of this: it puts its mods into `Data` itself.

**Disk space:** about 265 MB unpacked; for a big Starfield load order about 1 GB of indexes that stay, and 1 to 2 GB of working files that come and go (see "What is on disk").

**Champollion is included.** The `scripts` report decompiles Papyrus scripts with [Champollion](https://github.com/Orvid/Champollion) 1.3.2, the unchanged official release, in `tools\champollion\`. It is a separate program under the LGPL-3.0 (`licenses\Champollion.LGPL-3.0.txt`). To use another copy, set its path in `bethagent.json`.

### Build it from source
You need Windows 10 or 11 (x64), git, and the **.NET 10 SDK** (`winget install Microsoft.DotNet.SDK.10`).

```powershell
git clone https://github.com/Krawphish37/BethAgent.git C:\Modding\BethAgent-src
cd C:\Modding\BethAgent-src
powershell -ExecutionPolicy Bypass -File build.ps1
```
That builds the program with every game and lays it out in `out\`: the same folder the download unpacks to, with `Setup.cmd` in it. `-Games Skyrim` builds it with one game only (several: `-Games Skyrim,Fallout4`); `-Out <folder>` puts the folder somewhere else. The packages it needs come from nuget.org and from `packages\` in the repository, which holds the Mutagen builds. `DEVELOPING.md` has the rest: the pieces, the download (`build.ps1 -Zip`), the check before a release, adding a game.

Champollion isn't fetched by a plain build: for the `scripts` report put `Champollion.exe` (1.3.2) in `out\tools\champollion\`, name it with `-Champollion <path>`, or set its path in `bethagent.json`.

## How agents use it
- **The agent server (an MCP server: `BethAgent.exe mcp`) is the main way in.** It gives an agent 12 tools with plain arguments: no shell quoting, and SQL can span lines.

  | Tool | Answers |
  |---|---|
  | `beth_find` | What a FormID, EditorID or in-game name is; records by pattern or type; who holds each and who wins |
  | `beth_record` | One record: its fields, its JSON, the file's bytes, every plugin's version, proof of a value |
  | `beth_describe` | What a record type's fields are called, with xEdit's name beside each |
  | `beth_query` | SQL over one plugin, several, or what the game uses from the whole load order |
  | `beth_refs` | What points at a record, and what it points at |
  | `beth_compare` | A record across the load order; two records; a plugin against its masters; two versions of a mod; a patch against a reference patch |
  | `beth_loadorder` | The load order, one plugin, the problems found, what changed since last time |
  | `beth_check` | Is a plugin built right: up to 19 checks (each game has the ones that fit it), ITMs, missing assets and textures, a read-and-write round trip |
  | `beth_saved` | Up to 32 ready-made queries (each game has the ones that fit it: recipes, keywords, attach points, leveled lists, …), and your own |
  | `beth_run` | The reports (leveled lists, dialogue, where items come from, archives, scripts) |
  | `beth_job`, `beth_status` | Collect a long answer; the service's health, and which games are there |

  Ten of them take `game`: the game the call is for.

- **Every answer has the same parts:** the answer, `[more]` with a cursor when it was cut, `[notes]` with warnings, `[source]` (which copy of which plugins it was read from) and `[cost]`. An error is one line that says what to do. This is a real answer:
  ```text
  > beth_record {"record": "kgcDoom_WEAP_SuperShotgun", "view": "fields", "fields": "AttackDamage,HasScope,Keywords[7],Name"}
  kgcDoom_WEAP_SuperShotgun (007751:kgcdoom.esm)
  WEAP Weapon in kgcdoom.esm (its own record), at 0xD313, 2,403 bytes, its FormID stored as FD007751 (the Medium form)
  Read from kgcdoom.esm: the plugin that wins it (the last loaded of the 2 that hold it). Held by (winner first): kgcdoom.esm > darkstarpatch_athellsgate.esm (not loaded).
    AttackDamage = 80.0
    HasScope = false   [the default: the record's JSON leaves it out, and the schema says the field is always there]
    Keywords[7] = kgcDoom_Tag_WeaponTypeDoom (0076BE:kgcdoom.esm)
    Name = Super Shotgun
  [source] kgcdoom.esm 3.5 MB, key 9561e0c8, strings 2d590079; load order (224 loaded, plugins.txt) 9 KB, key b730711a
  [cost] 33 ms; read 1 WEAP of kgcdoom.esm
  ```
- **Heavy work runs, and says what it cost.** Anything estimated over 10 seconds or 2 GB of memory is heavy: it runs alone, starts only when Windows has the memory and the disk has room for its working files, and says what is missing when they aren't there. It doesn't answer with its cost first and wait to be asked again; `"askBeforeHeavy": true` in `bethagent.json` turns that asking on (the answer `Not run. …`, repeated with `allow_heavy`). Where an index would make a kind of question fast (today the world link index: what points at a record from placed objects, cells and navmeshes), the answer also offers `allow_heavy: "save_index"` (for refs, `world: "save_index"`; command line `--allow-heavy=save-index`, `--world=save-index`): run it now, then make the index in the background and keep it, with its size, the time to make it and how fast the same question then gets. Where no index would help, the answer says so. A job that needs more memory than Windows has available is refused at once; it never makes the PC page.
- **The tools talk to the BethAgent service,** which starts by itself on the first call. It serves every game and many agents at once: several worker programs run commands side by side, a crashed worker is replaced and its command run again, and nothing hangs.
- **The command line works too:** `& "<folder>\bin\BethAgent.exe" [--game <name>] <verb> ...` in PowerShell (without the `&` in Git Bash and at a cmd prompt), with the same verbs and arguments as the tools (`find`, `record`, `describe`, `query`, `refs`, `compare`, `loadorder`, `check`, `saved`), and the reports and other verbs `beth_run` reaches: `leveled`, `dialogue`, `sources`, `archive` (also `grep` inside archived files and `encoding` of text files), `assets`, `materials`, `scripts`, `changes`, `profile` (a field, the conditions or the subrecords across many plugins) and `indexes` (what BethAgent keeps on disk). `beth.cmd help` lists them; `beth.cmd <verb> --help` shows a verb's options.
- **`beth.cmd` is the same program, shorter to type** in BethAgent's folder (`.\beth.cmd` in PowerShell). Windows' command shell runs it, though, and changes some questions before BethAgent sees them: a word between two `%` that Windows has a variable for is replaced (`%time%` becomes the time), and in an argument without spaces `^` is dropped and `|` and `&` start another command. So in scripts, and for agents, start `bin\BethAgent.exe` itself, and put SQL in a file (`--file query.sql`): that is right in every shell. What is typed as an argument, a shell may change, whatever program it starts:
  - **Windows PowerShell 5.1** (the one Windows comes with) drops the double quotes inside an argument, and the answer can't tell you: write `\"` for each. PowerShell 7.3 and later passes them as they are, so there write none.
  - **Git Bash** turns an argument that starts with `/` into a Windows path (`/data/x` becomes `C:/Program Files/Git/data/x`): put `MSYS_NO_PATHCONV=1` before the command.
  - **A cmd.exe prompt** replaces `%time%`: write `LIKE '%' || 'time' || '%'`.

## Connect your agent
`Setup.cmd` does this for Claude Code and for the Claude desktop app, prints the lines for other agents, and saves them as a complete file, `bethagent.mcp.json`, in BethAgent's folder. By hand, with `<folder>` being BethAgent's folder (the one you unpacked, or `out\` of a build):

**Claude Code**, for every project:
```powershell
claude mcp add bethagent --scope user -- "<folder>\bin\BethAgent.exe" mcp --home "<folder>"
```

**The Claude desktop app.** Its **Code tab** is Claude Code, but the app doesn't put a `claude` command on your PC, so the line above has nothing to run. `Setup.cmd` finds the copy of Claude Code that the app keeps and registers BethAgent with it; then start a new session in the Code tab. If `Setup.cmd` says Claude Code wasn't found, open the Code tab once and run it again. If it still isn't found, either of these works:
- Copy `bethagent.mcp.json` from BethAgent's folder into your project's folder and name it `.mcp.json`. Start a new session there and approve the `bethagent` server when asked. This is for that one project.
- Install Claude Code's command-line program (`winget install Anthropic.ClaudeCode`) and run `Setup.cmd` again. The app's Code tab uses the same registration, for every project.

The app's **Chat tab** keeps its own list: Settings, Developer, **Edit Config**, then add the `"bethagent"` entry below inside `"mcpServers"` (or paste the whole of `bethagent.mcp.json` if the file is empty), save, quit the app completely and open it again.

**Other agents that run local MCP servers** (Codex, Gemini CLI, Cursor, LM Studio and others): add this server to the agent's MCP settings. Most keep servers under `"mcpServers"`; VS Code uses `"servers"`; Codex uses a TOML file with the same command and arguments.
```json
{
  "mcpServers": {
    "bethagent": {
      "command": "<folder>\\bin\\BethAgent.exe",
      "args": ["mcp", "--home", "<folder>"]
    }
  }
}
```
(In JSON, write each `\` of the path twice.)

**Agents without MCP** can run the command line, from any folder (in PowerShell; quote FormIDs):
```powershell
& "<folder>\bin\BethAgent.exe" find "000CF2"
& "<folder>\bin\BethAgent.exe" --game Skyrim find IronSword
& "<folder>\bin\BethAgent.exe" version
```

**Give your agent the guide:** `AGENTS.md`, and `agent-docs\skills\bethagent\SKILL.md` (which tool answers which question, and how to read an answer). For Claude Code, copy the `agent-docs\skills\bethagent` folder into your project's `.claude\skills\` folder.

BethAgent has been tried with Claude (Claude Code, and the Code tab of the desktop app). Other agents use the same tools; how well a model does with them hasn't been measured.

**Coming from SFSearch:** BethAgent is its successor, and it reads Starfield the same way. The names changed: the tools are `beth_find`, `beth_record` and so on (they were `sfs_...`), the command is `beth.cmd`, the settings file is `bethagent.json`. BethAgent doesn't read SFSearch's folder: it makes its own indexes the first time it runs. SFSearch's add-ons don't work here: BethAgent has none.

## One way to run: the service
The service is started by the MCP tools, or by hand:
```powershell
.\beth.cmd Service start    # also: stop | restart | status | config
```
It starts a worker for a game when that game is first asked about. While it runs, every `beth.cmd` command goes to it. With no service, a command still works: it reads what it needs by itself and is slower, because nothing is held open between commands.

**Your mods' files stay yours.** The service holds a mod's or a patch's file only while a command reads it, so a mod manager, xEdit or a patcher can replace, rename or delete the file between commands, even a program that asks Windows for the file all to itself. The next command reads the file as it is then. Only a game's own plugins (Starfield.esm or Skyrim.esm, the expansions, Bethesda's Creations) stay open while the service runs: `beth.cmd Service stop` lets go of those too, before a game update or a file check by Steam.

**What the first question costs.** No record data is prepared ahead and kept: the service reads the plugin files. It keeps only indexes between starts (`indexes\`, below): its two start-up indexes, ready in a few seconds after the first start with only the parts of new or changed plugins made, and the world link index when you ask for it. Measured for Starfield on a Data folder of 370 plugins (3.96 GB, 12.2 million records):

| Step | Time |
|---|---|
| The service's index of every record (FormKey, type, EditorID, who holds it): ready for questions | about 2 s the first time; kept after that |
| Its index of links and in-game names, built in the background after that | about 15 s the first time (9.5 s on one run); kept after that |
| A later start, both indexes kept: until the link index is ready (each plugin then checked by a full hash: 0.4 s) | about 2.5 s (20 s when nothing is kept) |
| The first question about a record type reads that type: Starfield.esm's 406 weapons, its 7,131 NPCs | 0.03 s, 0.2 s |
| The same type asked again | found ready |
| The slowest ordinary type of Starfield.esm (126,347 dialogue lines) | 1.3 to 1.7 s |
| Every placed object of Starfield.esm (3,291,860), one field read from the records' bytes (Base) | about 3.4 s |
| The placed objects of one base among them (`PlacedObject WHERE Base = '…'`): doesn't ask | about 0.8 s |
| A typical answer once things are read | 0.03 to 0.15 s |
| What points at a Starfield.esm record from world data (placed objects, cells, navmeshes): XMarker, 5,489 records | 2 to 4 s, its world data searched by its bytes (left out unless asked); 0.17 s with the world link index |
| Making the world link index, once, when you ask (`beth.cmd indexes build world`) | about 14 s for every plugin with world data (275 MB); Starfield.esm alone about 7 s (77 MB) |

Until the link index is ready, tools still answer; they say what isn't there yet (in-game names for some plugins), and "what points at this" searches the files' bytes instead.

## What is on disk
Everything is in BethAgent's folder (the "home"): the folder you unpacked, or `out\` of a build. What belongs to one game is in that game's own folder, `games\<game>\`, so two games' files never mix.

**The one choice you have here is the indexes.** They are lists of what is in your plugins: which records exist, which plugin holds each, what points at what, and in-game names. They never hold a record's values (those are always read from the plugin file), and they are what lets a question start in a fraction of a second.
- **Kept on disk (the default):** about 0.8 GB for 370 plugins, and a service start is ready in about 2.5 s. Only a new or changed plugin's part is made again.
- **Not kept** (`"keepStartupIndexes": false` in `bethagent.json`): nothing stays on disk between starts, and every service start makes them again, about 20 s.
- `beth.cmd indexes` shows what is kept, how big it is and how long each would take to make again. `beth.cmd indexes drop all` deletes them; BethAgent makes them again when it needs them.

| Folder or file | What it is |
|---|---|
| `bin\`, `packs\<game>\` | The program (`BethAgent.exe`), .NET and the libraries every game shares; and each game's own part: its record code, its schema, its stored queries. `tools\champollion\` holds Champollion |
| `games\<game>\indexes\` | The service's two indexes: `header\` (every record's FormID, EditorID, type, who holds it) and `links\` (what points at what, in-game names); and `world\`, the world link index (what points at a record from placed objects, cells, navmeshes and terrain), only when you ask for it with `beth.cmd indexes build world [--in <plugins>]`: then kept whatever `keepStartupIndexes` says, made again for a plugin you named when it changes, deleted with `beth.cmd indexes drop world` (about 275 MB for 119 plugins with world data, 77 MB for Starfield.esm alone). Made from your plugin files, never record data; each plugin's part is named by its content, so a changed plugin's part is never read. **Kept between service starts** and brought up to date plugin by plugin; every plugin is checked by a full hash at start. A plugin no longer in Data loses its part at the next start, so one that comes back is indexed again, unless `keepRemovedPluginIndexMB` keeps those parts up to a size. For 370 plugins about 0.8 GB (header 481 MB, links 310 MB). `beth.cmd indexes` shows each one's size and age; `beth.cmd indexes drop all` deletes them (the service makes them again); `keepStartupIndexes: false` in `bethagent.json` empties them at every start instead |
| `scratch\<game>\` | Working files (of a command run without the service: `games\<game>\scratch\`): the tables SQL reads, round-trip copies. **Emptied at every service start.** Safe to delete when the service isn't running. The tables grow with what is asked (all ordinary record types of Starfield.esm: 1.1 GB), up to a limit for all games together (`scratchMaxGB`): over it the ones used longest ago are deleted. |
| `games\<game>\kept\` | Two small things that outlive a service start: decompiled Papyrus scripts (`kept\scripts\`), and the log of what changed in your Data folder (`kept\history\`). Safe to delete: scripts are decompiled again, and the history starts again. |
| `games\<game>\state\`, `state\` | Small files: the game's Data folder path if you set one with `SetData`, the running service's marker, and which one-time notes were shown |
| `bethagent.json` | Your settings, for every game |
| `games\<game>\queries\` | Stored queries you saved |
| `Service\` | The service's log (`logs\`) and long answers the MCP server saved to files (`results\`, deleted after a week). |

## Updating
- **A download:** stop the service (`beth.cmd Service stop`) and close your agent sessions, then unpack the new zip over BethAgent's folder. Your settings and stored queries stay. The indexes are made again by the new version, once, at the next start (about 20 s for 370 plugins), and the old ones are deleted. `beth.cmd saved check` then says whether a stored query of yours names a field that has another name now.
- **A build:** `git pull`, stop the service, and run `build.ps1` again.

Then start a new agent session (the agent server is loaded when a session starts). `beth.cmd version` shows the version, and for each game the Mutagen it is read with.

## Settings: `bethagent.json`
One file for every game. BethAgent writes it the first time the service starts (or when you run `beth.cmd Service config`), with every setting explained above its line: what it does, the values it takes and what they do, its default, and what the default comes to on your PC. It's yours: updates never change it. Edit and save: the service reads it again by itself. Delete a line to use its default; delete the file to go back to all of them. **`beth.cmd Service config` shows every setting in effect and where it came from** (the file, an environment variable, the default, or your PC).

The memory settings and `workerGarbageCollector` are worked out from your PC when they are left at their default, so the same file suits an 8 GB laptop and a 64 GB PC; a number you put in is kept. The table gives what they come to on an 8, 16, 32 and 64 GB PC with 10 or more cores (fewer cores allow fewer workers); `Service config` gives yours.

| Setting | What it does | Values | Default, and what it does |
|---|---|---|---|
| `workers` | How many commands run at once, each in its own worker program | 0, or 1 and up | 0: one per 2 GB of `serviceMaxMB`, at least 2, at most 8 and at most the cores less 2: **2 / 4 / 8 / 8** workers on an 8 / 16 / 32 / 64 GB PC |
| `serviceMaxMB` | The service and all its workers together may hold this much memory; above it no new command starts | 0, or 1,024 and up (MB) | 0: half the PC's memory: **4 / 8 / 16 / 32 GB** |
| `workerMaxMB` | One command is stopped, with a clear error, when its worker passes this much memory (a heavy command and the indexer's jobs have their own allowance). A SQL query is held to it too: a statement that would pass it stops a little under it with what to narrow, and big sorts and groups write what doesn't fit to temporary files (in the scratch folder) instead of growing in memory, up to 4 times this per query (4 to 32 GB) | 0, or 512 and up (MB) | 0: a third of `serviceMaxMB`, 1.5 to 6 GB: **1.5 / 2.7 / 5.3 / 6 GB** |
| `workerRecycleMB` | A worker that a command left holding more than this is replaced by a fresh one | 0, or 256 and up (MB) | 0: half of `workerMaxMB`, 1 to 3 GB: **1 / 1.3 / 2.7 / 3 GB** |
| `memoryFloorMB` | While commands run and Windows has less than this available, the indexer gives way, then the biggest command is stopped with one line (`Error: the PC was short of memory …`, exit code 8) and can be asked again | 0, or 256 and up (MB) | 0: the larger of 1.5 GB and 5% of the PC's memory: **1.5 / 1.5 / 1.6 / 3.2 GB** |
| `workerGarbageCollector` | How a command cleans up the memory Mutagen makes while it reads, which trades speed against memory. Covers every command: those the service runs and one run without the service. The service itself and the MCP server always use workstation | `"server"`: a read on many cores up to 2.5 times as fast, about 0.4 to 0.7 GB more memory at a command's peak. `"workstation"`: less memory, slower on many cores. `"auto"`: server in the service's workers on every PC (where one command may use less than 2.5 GB, `workerMaxMB`, a server worker holds .NET's memory under that limit, so it stays under it); in a command run without the service, server when one command may use 2.5 GB or more (`workerMaxMB`), else workstation | `"auto"`: **the workers server on every PC; a command without the service workstation on an 8 GB PC, server from about 15 GB**. On a 16-core 64 GB PC, workstation against server: every cell of Starfield.esm through the service 63 s against 26 s, refs of XMarker 11 s against 7 s; with an 8 GB PC's settings (1.5 GB a command, 8 cores) refs of XMarker 15 s against 8 s, every cell 94 s (stopped over 1.5 GB in two runs of three) against 38 to 46 s. A command run without the service where the setting picks workstation starts itself again on it (about 0.2 s more). |
| `jobTimeoutMinutes` | A command still running after this long is stopped with a clear error | 1 and up (minutes) | 10 |
| `workerRecycleCommands` | A worker is also replaced after this many commands | 1 and up | 500 |
| `queueLimit` | More waiting commands than this are turned away with "busy, try again" | 1 and up | 500 |
| `heavyMinMB` | A command that estimates it needs this much or more is heavy: heavy commands run one at a time | 1 and up (MB) | 2048: 2 GB or more is heavy |
| `heavySpareMB` | A heavy command starts only when Windows has its estimate plus this much available; if not, it fails at once with one line (it never waits, and never makes the PC page) | 0 and up (MB) | 4096: its estimate plus 4 GB |
| `heavyJobTimeoutMinutes` | A heavy command's own time limit | 1 and up (minutes) | 30 |
| `pluginCheckSeconds` | How often the idle service (no command for 30 s) checks the plugins in Data, so a plugin you add, remove or change is in its indexes before your next command; about 30 ms when nothing changed. A command checks the plugins it reads anyway, so nothing is read stale | 10 to 86400 (a day); outside counts as the nearest end. Shorter shows a change sooner and dates it closer in `changes` | 600: every 10 minutes |
| `historyLook` | Whether the service looks by itself for what changed in Data, for `changes`'s history (kept in `kept\history`: each plugin copy's FormKeys and record types, no record contents) | true: at its start and at each check above, so `changes` dates each change near when it happened. false: only `changes` looks, and dates a change by that call | true |
| `keepStartupIndexes` | Whether the header index and the link index are kept in `indexes\` between service starts | true: kept and brought up to date plugin by plugin, so a start has them ready in about 2.5 s instead of about 20 s (370 plugins, about 0.8 GB). false: emptied at every start and made again | true. `beth.cmd indexes` shows what is kept and its size |
| `scratchMaxGB` | How much disk the working files of all games may take together: the tables a query reads records into, kept so that the next question over them is answered at once, and round-trip copies. Over it, the ones used longest ago are deleted after a command that wrote some; a question may take more while it runs, when the drive has the room, and its `[cost]` says so from 2 GB on | 0, or 1 and up (GB) | 0: a quarter of the drive's free space, at least 4 and at most 32 GB. On a drive with little room they are held to less, so that 10 GB of it stay free, though never to less than 1 GB |
| `askBeforeHeavy` | Whether heavy work (estimated over 10 s, or at `heavyMinMB` of memory or more) answers with its cost first and runs only when asked again with `allow_heavy` | false: it runs (alone, and only when Windows has the memory and the disk the room; else it says what is missing). true: `Not run. …` with the cost first | false |
| `keepRemovedPluginIndexMB` | How much of the kept index parts of plugins no longer in Data to keep: a plugin you took out, or the copy a changed plugin replaced (only with `keepStartupIndexes` true) | 0: deleted when BethAgent notices (at the latest at the next start), so a plugin you put back is indexed again (a mod's part takes a fraction of a second to about 1 s, Starfield.esm's about 15 s). A number: kept up to that many MB; over it, the parts of the plugin out of Data longest go first, its segment and link file together, so switching between mod lists doesn't index the same plugins again | 0: deleted. **If you switch between mod lists often and starts get slow, please say so in an issue.** `beth.cmd indexes` lists what is kept for plugins not in Data |
| `pluginsTxt` | The load order (`plugins.txt`) BethAgent reads | A path (e.g. a second Windows account's: `C:\\Users\\Other\\AppData\\Local\\Starfield\\Plugins.txt`), or empty. One path is used for every game, so give each game its own: `{ "Starfield": "C:/…/Plugins.txt", "Skyrim": "D:/…/plugins.txt" }` (a game not named uses its own) | Empty: each game's own, in `%LOCALAPPDATA%` of your Windows user (`Starfield\Plugins.txt`, `Skyrim Special Edition\Plugins.txt`) |
| `mo2` | For users of Mod Organizer 2: the instance each game is played with (see "With Mod Organizer 2") | `{ "Skyrim": "C:\\MO2" }`, or with a profile `{ "Skyrim": { "folder": "C:\\MO2", "profile": "Testing" } }`; `SetMO2` writes it | `{}`: none |
| `champollion` | `Champollion.exe` (1.3.2 or newer), the Papyrus decompiler `scripts` uses | A path, or empty | Empty: BethAgent looks in its `tools\champollion\` folder |
| `settingsVersion` | The version of the file's settings, for BethAgent itself; leave it | 2 | 2 |

**Environment variables.** These are set outside the file (in Windows' settings, or in the `env` of an MCP server's configuration):

| Variable | What it does | Default |
|---|---|---|
| `BETHAGENT_HOME` | The BethAgent folder to use (settings, indexes, queries). The agent server takes `--home` instead | The folder above `bin\` that holds `bethagent.home` |
| `BETHAGENT_GAME` | The game used when a call names none | Starfield |
| `BETHAGENT_PACKS` | The folder the games' parts are in | `packs\` in BethAgent's folder |
| `BETHAGENT_DATA_<GAME>` (`BETHAGENT_DATA_STARFIELD`, `BETHAGENT_DATA_SKYRIM`) | That game's Data folder. `BETHAGENT_DATA`, with no game, is any game's: use it only when you ask about one game | The folder `beth.cmd --game <name> SetData` remembered, else found by itself (Steam, Xbox, the registry) |
| `BETHAGENT_PLUGINS_TXT` | Overrides `pluginsTxt` (for every game) | Not set: `pluginsTxt` |
| `BETHAGENT_PLUGINS_TXT_<GAME>` | Overrides `pluginsTxt` for one game (`BETHAGENT_PLUGINS_TXT_SKYRIM`); wins over `BETHAGENT_PLUGINS_TXT` | Not set |
| `BETHAGENT_MO2_<GAME>` | Overrides `mo2` for one game (`BETHAGENT_MO2_SKYRIM`): the instance's folder, or `folder\|profile`, or `off` | Not set: `mo2` |
| `BETHAGENT_CHAMPOLLION` | Overrides `champollion` | Not set: `champollion` |
| `BETHAGENT_AGENT` | The name a command line's commands carry in the service's status (who asked) | `cli` |
| `BETHAGENT_WORKERS`, `BETHAGENT_SERVICE_MAX_MB`, `BETHAGENT_WORKER_MAX_MB`, `BETHAGENT_WORKER_RECYCLE_MB`, `BETHAGENT_MEMORY_FLOOR_MB`, `BETHAGENT_JOB_MINUTES`, `BETHAGENT_SCRATCH_MAX_GB`, `BETHAGENT_WORKER_JOBS`, `BETHAGENT_QUEUE_LIMIT`, `BETHAGENT_HEAVY_MIN_MB`, `BETHAGENT_HEAVY_SPARE_MB`, `BETHAGENT_ASK_BEFORE_HEAVY`, `BETHAGENT_HEAVY_JOB_MINUTES` | Override `workers`, `serviceMaxMB`, `workerMaxMB`, `workerRecycleMB`, `memoryFloorMB`, `jobTimeoutMinutes`, `workerRecycleCommands`, `queueLimit`, `heavyMinMB`, `heavySpareMB`, `askBeforeHeavy` (1 or true), `heavyJobTimeoutMinutes` (a number above 0) | Not set: the file |

A running service keeps the values it was started with until `Service restart`; an answer says so when the Data folder or load order set for the call is another one.

`workerGarbageCollector`, `pluginCheckSeconds`, `historyLook`, `keepStartupIndexes` and `keepRemovedPluginIndexMB` have no environment variable: they are set in the file only.

## About the Mutagen build
BethAgent reads plugins with [Mutagen](https://github.com/Mutagen-Modding/Mutagen): one build for all six games, in `packages/`. It is official Mutagen 0.55.0 plus fixes to how some records are read (real data that was lost or read wrongly, each found on a real plugin) and a few additions BethAgent's reading calls. Nothing else is changed: field names are official's unless a file proved one wrong.

| Package | Version | Source |
|---|---|---|
| Mutagen.Bethesda.Kernel, .Core, and one library per game (.Starfield, .Skyrim, .Fallout4, .Fallout3, .Oblivion) | `0.55.0-rebuild.10` | branch `clean-rebuild` of [Krawphish37/Mutagen](https://github.com/Krawphish37/Mutagen/branches) |
| Mutagen.Bethesda.Serialization, .Newtonsoft, .SourceGenerator | `1.38.6-plain.2` | branch `bethagent-games` of [Krawphish37/Mutagen.Bethesda.Serialization](https://github.com/Krawphish37/Mutagen.Bethesda.Serialization/branches) |

New Vegas is read with Fallout 3's library. Their full source is public, as GPL-3.0 asks. Each package names the commit it was built from. To get them:
```powershell
git clone -b clean-rebuild https://github.com/Krawphish37/Mutagen
git clone -b bethagent-games https://github.com/Krawphish37/Mutagen.Bethesda.Serialization
```
(GitHub often times out showing pages of the Mutagen repository, which is very large; cloning always works.)

## Status
Version `1.1.3`. Checked on one PC (Steam installs):
- **Every game answers:** the six games answer through the agent tools, the command line and one service at once.
- **Read from the bytes where it can:** most fields a query names are read straight from the records' bytes, which is what makes a question fast. Before a release every such field is compared with Mutagen's reading of the same record, on a sample of every record type of each game's main file and on the whole of an expansion or DLC (`build/columns-check.sh`): about 390 million values for 1.1, none different. Skyrim.esm and Fallout4.esm were compared whole for 1.1 too: 1.7 billion values, none different.
- **Starfield:** the same records and values as SFSearch reads on one expansion file (65,496 records), under official Mutagen's field names where SFSearch's differ.
- **The other five games:** read once across a mod collection each (see "The games"), and the faults that showed were fixed.
- **Light plugins (Fallout 4, Skyrim):** a light plugin owns the last three digits of an ID. A file may write a light master's record or link with more digits (`0044EA` for `0004EA`); BethAgent reads those as the three-digit record in winners, `find`, `refs` and `Links`, and says "written as" where the file differs. A record's own fields show an ID as the file writes it; SQL `formkey(column)` gives the ID the game reads. Records a plugin adds under a master's IDs (injected records) are listed apart from faults.
- **The VR editions:** Skyrim VR and Fallout 4 VR and the original Skyrim answer with their base files: the load order, records, and each VR edition's own plugin (`SkyrimVR.esm`, `Fallout4_VR.esm`) read whole; and with small made mods through Mod Organizer 2.
- **The stored queries:** every game's are checked against that game's own field names before a release, and each was run on the game's files.
- **The download:** before a release it is built from a clean copy, unpacked into a folder with spaces in its name, set up and asked, with no .NET of the PC used (`build/release-check.sh`).
- **The numbers in "What the first question costs" and "What is on disk"** were measured with SFSearch 2.6.2 on a 370-plugin Starfield setup; BethAgent reads Starfield the same way.

Not tested yet: another PC; GOG and Game Pass installs; a VR edition or the original Skyrim with a big mod list; the light-plugin ID rule comes from the plugin files (ten of ten records matched), not from a run of the game; a plugin Mutagen can't read is reported, not read around. Found a problem? Open an issue with the output of `beth.cmd version` and the command you ran.

## License
GPL-3.0, because Mutagen and the libraries around it are. See `LICENSE` and `THIRD_PARTY_NOTICES.md`.
