---
name: bethagent
description: Read this before any lookup in a plugin (.esm, .esp, .esl) of Starfield, Skyrim (Special Edition, VR), Fallout 4, Fallout: New Vegas, Fallout 3 or Oblivion. BethAgent reads the plugins live and answers what a FormID, EditorID or in-game name is, shows records and fields, runs SQL, finds what points at a record, says who wins in the load order and what each plugin changes, compares patches, and checks a plugin, its assets and its scripts. This guide says which bethagent tool (beth_find, beth_record, beth_describe, beth_query and eight more, or the beth.cmd command line) answers which question and how to read the answer. Never write a script to parse a plugin instead.
---

# BethAgent

BethAgent reads the plugins of Bethesda's games live through Mutagen and answers questions about them. Nothing about a record is stored, so no answer is stale. Use it for every plugin lookup, comparison and check; don't write a parser.

It never changes a plugin, and it holds a mod's or a patch's file only while a command reads it: a patcher or xEdit can write that file between your calls, and the next call reads it as it is then (only the game's own plugins stay open while the service runs). Use the `bethagent` MCP tools when they are loaded; otherwise the command line (below). The first call starts the BethAgent service by itself.

**Which game.** Each game is a pack: `Starfield`, `Skyrim`, `Fallout4`, `FalloutNV`, `Fallout3`, `Oblivion` (`beth_status` names the ones on this PC). Ten of the twelve tools take `game` (`"game": "Skyrim"`); on the command line `--game Skyrim` comes before the verb. With no game named, the only pack is used, or Starfield's when there are several: so name the game on every call when you work on another one. Each game has its own record types and field names (`beth_describe`), its own indexes and its own stored queries. The examples in this guide are Starfield's; the tools, arguments and answer parts are the same for every game.

**Mods missing?** A user of Mod Organizer 2 has their mods outside `Data`. BethAgent reads them when the setting `mo2` names their instance: `beth_loadorder` then says `Read through Mod Organizer 2`. If a mod the user has isn't found, ask whether they use MO2, and offer `beth.cmd --game <Game> SetMO2 "<folder with ModOrganizer.ini>"`; see "What happens behind a call" in `references/research.md`.

**What differs in the older games (Oblivion, Fallout 3, New Vegas).** They have no Papyrus: `scripts` lists the scripts in the records (script records, and the ones inside quests, dialogue, packages and terminals), `scripts <plugin> --show <EditorID>` prints one and `--find <text>` searches them. Their plugins hold their own text, so `language` does nothing. A dialogue topic belongs to no quest; its lines name theirs, and `dialogue <quest>` gathers them. Plugins have no light or medium size. Oblivion's records have no form version. `check` with `what: roundtrip` says DIFFERENT for these games, Skyrim and Fallout 4 even when nothing is wrong. If `loadorder` notes that there is no `plugins.txt`, only the game's own plugin counts as loaded: name an add-on's plugin in the call (`query --plugins Anchorage.esm`), or the winners leave it out.

## Which tool answers which question
Each example call was run as written. `references/research.md` shows what the tools print.

| The question | Tool | Example call |
|---|---|---|
| What is this FormID, FormKey or EditorID? (several at once) | `beth_find` | `{"query": "0003E6 000AA2", "in": "darkstar.esm"}` |
| A FormID with no plugin named: which plugins have it? | `beth_find` | `{"query": "000CF2"}` lists every record with that ID and picks none |
| What is it called in game? Which record has this in-game name? | `beth_find` | `{"query": "Super Shotgun", "in": "kgcdoom.esm"}` |
| Which records have this text or character in a name, description, book, dialogue line, quest log entry, game setting or perk text? Text outside plain ASCII? | `beth_find` | `{"text": "(?i)galaxy handbook"}`, `{"text": "[^\\x00-\\x7F]", "from": "stored"}`; `"language": "de"` searches the German strings files; `"world": true` adds map markers' names; `"plain": true` adds the fields that are never translated (EditorIDs, quest log notes, script names and string properties): `{"text": "LLInjection", "plain": true, "in": "atom74.esm"}` |
| Which weapons (or any type) does a plugin hold? | `beth_find` | `{"type": "WEAP", "in": "kgcdoom.esm"}` |
| Is a plugin Full, Medium or Light (Small)? Loaded? Its console prefix, masters, room for new records, records per type (new and overrides)? Can I trust it? | `beth_loadorder` | `{"view": "plugin", "plugin": "atom74.esm"}` |
| The load order. Which plugins have problems (a missing master, a patch built for an older master)? | `beth_loadorder` | `{}`, `{"view": "problems"}` |
| What changed in Data since last time? Which patches are at risk? | `beth_loadorder` | `{"view": "changes"}` |
| Show me one record | `beth_record` | `{"record": "kgcDoom_WEAP_SuperShotgun"}`: its card, long lists closed to a line each (`"view": "full"` opens them all) |
| One value: its damage, its keywords, what a recipe makes, its templates | `beth_record` | `{"record": "kgcDoom_WEAP_SuperShotgun", "view": "fields", "fields": "AttackDamage,Keywords"}` |
| Prove a value from the file's bytes | `beth_record` | `{"record": "kgcDoom_WEAP_SuperShotgun", "view": "evidence", "fields": "AttackDamage"}` |
| A plugin file outside Data (a backup, a test build, a downloaded mod) | `beth_record`, `beth_compare` | `{"record": "kgcDoom_WEAP_SuperShotgun", "plugin": "C:/backup/kgcdoom.esm"}`; `beth_compare` with `"kind": "plugins"` takes two paths |
| A plugin's header: its masters, flags, record count (HEDR), author | `beth_record` | `{"record": "darkstar.esm"}` (the plugin's name is its header, TES4); `"view": "evidence", "fields": "Flags,Stats.NumRecords,MasterReferences[0].Master"` gives each one's bytes |
| Every plugin's header at once: which are light or medium, the most records or masters, which need a given master | `beth_query` | `SELECT Plugin, Size, NumRecords, MasterCount FROM Plugins ORDER BY MasterCount DESC`; `SELECT p.Plugin FROM Plugins p, json_each(p.Masters) m WHERE m.value = 'darkstar.esm' COLLATE NOCASE` (every plugin in Data, read from the headers alone; a value out of a list compares by letter case without `COLLATE NOCASE`) |
| Every subrecord as the file has it; a record Mutagen can't read | `beth_record` | `{"record": "000863:darkstarpatch_bublumi.esm", "view": "raw"}`: header and each subrecord's bytes, from the file itself. A subrecord of over 64 bytes is cut; `"fields": "DATA"` shows the named subrecords whole |
| What is this field called? What fields does a record type have? An enum's values? | `beth_describe` | `{"what": "WEAP", "filter": "damage"}` |
| Reflected data (a REFL subrecord: atmospheres, weather settings, image spaces, fog volumes, effect sequences, LOD and material components) | `beth_record`, `beth_describe` | The card decodes it under `Decoded`: `{"record": "0EC2B1:Starfield.esm"}` shows `Image Space: Day (pImageSpaceDay): IS_Atmo_Orange_LUT_Day (13DAAF:Starfield.esm)`; `"view": "evidence", "fields": "ReflectionDiff.Decoded.Settings.Misc.pImageSpaceDay"` gives its bytes. `{"what": "BGSAtmosphere::MiscSettings"}` lists a reflected class's fields, with the Creation Kit's name beside the engine's |
| How many, or which, records of a plugin fit a condition? | `beth_query` | `{"plugins": "kgcdoom.esm", "sql": "SELECT count(*) AS N FROM Weapon_Keywords WHERE edid(Value) = 'kgcDoom_Tag_WeaponTypeDoom'"}` |
| The same over what the game uses (the winners of the load order) | `beth_query` | `{"sql": "SELECT count(*) AS N FROM Weapon"}` |
| Recipes, keywords, attach points, templates, FormLists, OMODs, armor meshes, leveled lists, new records, overrides, broken links: ready-made | `beth_saved` | `{"action": "list"}`, then `{"action": "run", "name": "cobj", "args": {"plugin": "kgcdoom.esm"}}` |
| What points at this record? Does anything use it? | `beth_refs` | `{"record": "0076BE:kgcdoom.esm", "in": "kgcdoom.esm"}` |
| What does this record point at? | `beth_refs` | `{"record": "kgcDoom_WEAP_CrucibleBlade", "direction": "out"}` |
| Who wins this record, and what does each plugin change? | `beth_compare` | `{"kind": "versions", "record": "2377CF:Starfield.esm"}` |
| What does this plugin or patch change in its masters? In one record? | `beth_compare` | `{"kind": "plugin_vs_masters", "a": "darkstarpatch_atom74.esm", "detail": true}`; add `"filter": "<EditorID text, FormKey or type>"` |
| What does the game have of a location's lists, or of a setting several plugins set? (Fallout 4, Starfield: it adds the lists up, and finds a setting by its name) | `beth_record` | `{"record": "CityNewAtlantisLocation", "view": "game"}` |
| How do two records differ? | `beth_compare` | `{"kind": "records", "a": "219447:Starfield.esm", "b": "0082B0:darkstar.esm"}` |
| What does a patch change in one record of its master? | `beth_compare` | `{"kind": "records", "a": "atom74.esm", "record": "ccAtom74Mk2", "b": "darkstarpatch_atom74.esm"}` |
| What changed between two versions of a mod? My patch against a reference patch? | `beth_compare` | `{"kind": "plugins", "a": "<old file>", "b": "<new file>"}`, `{"kind": "patch_vs_reference", "a": "<my patch>", "b": "<reference patch>"}` |
| Is this plugin built right? | `beth_check` | `{"plugin": "atom74.esm"}` |
| Which records of the installed mods don't work the way their makers meant? | `beth_check` | `{"plugin": "@loaded", "what": "rules"}` (Fallout 4, Starfield, New Vegas, Fallout 3) |
| How many overrides change nothing (ITMs)? | `beth_check` | `{"plugin": "darkstar.esm", "what": "itm"}` |
| Are the meshes and other files there? The textures behind the materials? | `beth_check` | `{"plugin": "atom74.esm", "what": "assets"}`, `"what": "materials"` |
| What is this material made of (layers, texture sets, textures, parent), compiled or a `.mat` file, and which copy does the game use? Which materials (compiled and `.mat` files) use this texture? | `beth_run` | `{"args": ["materials", "--material", "materials\\water\\waterchoppylarge.mat"]}`, `{"args": ["materials", "--texture", "textures\\water\\foamdefault_color.dds"]}`; add `"--all-paths"` when the answer says some materials' paths aren't told (a few seconds, once; then kept) |
| Does Mutagen read and write this plugin without loss? | `beth_check` | `{"plugin": "atom74.esm", "what": "roundtrip"}` |
| How does the player get this item? | `beth_run` | `{"args": ["sources", "kgcdoom.esm", "--item", "kgcDoom_WEAP_SuperShotgun"]}` |
| What can this leveled list give? | `beth_run` | `{"args": ["leveled", "kgcDoom_LL_Weapon_SuperShotgun_HighestQuality"]}` |
| What do this quest's characters say? | `beth_run` | `{"args": ["dialogue", "kgcDoom_MQ01"]}` |
| What is in a mod's archives? Which archive has this file? | `beth_run` | `{"args": ["archive", "atom74.esm"]}` |
| Which mod's file names this material, texture, sound or script string (inside meshes, material databases, interface files, scripts)? | `beth_run` | `{"args": ["archive", "all", "grep", "textures\\common\\concrete", "--ext", "mat,cdb"]}`; add `"--count"` for hits and files per kind of file instead of the hits |
| How is a string table or text file written (UTF-8, Windows-1252, mixed, UTF-16)? Which strings aren't UTF-8? | `beth_run` | `{"args": ["archive", "darkstar.esm", "encoding", "--ext", "strings,dlstrings,ilstrings"]}`; `"--detail"` lists every string not in UTF-8 |
| What do this mod's Papyrus scripts do? | `beth_run` | `{"args": ["scripts", "atom74.esm"]}` |
| What values does this field take across plugins (zeros, top values, are they FormIDs, strings IDs or floats)? The unknown fields of a type? The GRUP headers? | `beth_run` | `{"args": ["profile", "Planet.OrbitalData.Unknown1", "--in", "@official"]}`, `{"args": ["profile", "--unknown", "--type", "NPC_", "--in", "@official"]}`, `{"args": ["profile", "--groups", "--in", "kgcdoom.esm"]}` |
| Which condition functions do the plugins use, how often, where? | `beth_run` (census), `beth_query` (rows) | `{"args": ["profile", "--conditions", "--in", "@official"]}`, `{"args": ["profile", "--conditions", "--function", "961", "--in", "@all"]}` (heavy: about 32 s and 78 s); `SELECT FormKey, Path, Param1 FROM Conditions WHERE Function = 961` |
| What does a link field point at across plugins (record types, distinct targets, nulls, missing)? Which record types actually hold a subrecord? | `beth_run` | `{"args": ["profile", "*.GroupedPackIn.HNAM", "--in", "@all", "--allow-heavy"]}`, `{"args": ["profile", "--subrecords", "STRD"]}` |
| In what order does the game write a type's subrecords (is BNAM always right after UNAM, what follows XNAM)? | `beth_run` | `{"args": ["profile", "--subrecords", "XNAM,UNAM,BNAM,PNAM", "--order", "--type", "PACK", "--in", "@all"]}`; `"*"` for every subrecord |
| What does a record type hold, how big, how linked (every subrecord with counts and bytes, links per field)? | `beth_run` | `{"args": ["profile", "--subrecords", "*", "--type", "CELL", "--in", "Starfield.esm"]}` |
| Which values does a subrecord take across plugins (which component kinds exist; a subrecord no field covers)? | `beth_run` | `{"args": ["profile", "--subrecords", "BFCB", "--values", "--in", "@all", "--allow-heavy"]}` (about 20 s) |
| Which subrecords are empty (no bytes), always or only sometimes; which have one length? | `beth_run` | `{"args": ["profile", "--subrecords", "*", "--lengths", "--in", "@official", "--allow-heavy"]}` (about 20 s); one type: `--type SCEN`; every record with a subrecord of one length: `--length 72` |
| Which plugins store FormIDs oddly (past the master list, FE outside a Small plugin, FD outside a Medium one, own records in two forms)? | `beth_run` | `{"args": ["profile", "--formids", "--in", "@all", "--allow-heavy"]}`; one plugin: `--in <plugin>`; `check <plugin>` names each record of a plugin that mixes its forms |
| Any verb's full options | `beth_run` | `{"args": ["help"]}`, `{"args": ["refs", "--help"]}` |
| A call came back "Still working on it (job …)" | `beth_job` | `{"job": "<the job number>"}`; `"cancel": true` stops it |
| Is the service healthy? Are the indexes ready? | `beth_status` | `{}` |
| What does BethAgent keep on disk, how big is it, and how does the user delete it? | `beth_run` | `{"args": ["indexes"]}` (each index, its size, age, what it speeds up); `{"args": ["indexes", "drop", "all"]}` deletes them. Only indexes made from the plugin files are kept, never record data; `keepStartupIndexes` in bethagent.json turns keeping them between starts off |
| The user asks often what points at Starfield.esm records from placed objects, cells or navmeshes | `beth_run` | `{"args": ["indexes", "build", "world"], "allow_heavy": true}` once, when the user agrees (about 14 to 16 s and 275 MB for every plugin; `"--in", "Starfield.esm"` about 7 s and 77 MB): `beth_refs` then reads world data from this world link index in a fraction of a second. Kept until `{"args": ["indexes", "drop", "world"]}` |

Try a purpose-built tool first. Write SQL for what they don't cover, and read `references/sql.md` before you do.

## How to read an answer
Every tool answers in the same parts. A real call and its answer:
```text
> beth_find {"type": "KYWD", "in": "kgcdoom.esm", "limit": 3}
| Record | Type | Name | Held by (winner first) |
| :--- | :--- | :--- | :--- |
| kgcDoom_ma_Spacesuit_Praetor_Body (0076BA:kgcdoom.esm) | KYWD Keyword |  | kgcdoom.esm |
| kgcDoom_Tag_SpeechChallenge_Mitch03 (0076BB:kgcdoom.esm) | KYWD Keyword |  | kgcdoom.esm |
| kgcDoom_ap_Quality (0076BC:kgcdoom.esm) | KYWD Keyword | Quality | kgcdoom.esm |
[more] 3 of 42 rows shown. Next: cursor "3.a819".
[source] kgcdoom.esm 3.5 MB, key 9561e0c8, strings 2d590079; load order (224 loaded, plugins.txt) 9 KB, key b730711a
[cost] 126 ms; read the header index of 370 plugins (checked in 19 ms), each row's in-game name from the record's own bytes
```
- **`[more]`**: the answer was cut. Repeat the call with the same arguments and `cursor` set to the text in quotes. A cursor only works for the question that gave it. Nothing is cut without this line. A page of `beth_query` also ends by its size, however many `rows` were asked for: the text form shows a long value as its first 600 characters and its length, and `format: "json"` gives whole values, up to 32 million characters a page.
- **`[notes]`**: warnings and reasons. Read them every time, and pass on the ones that matter. Problems of a plugin (a patch built for an older master) come first. An answer with no rows says why here.
- **`[source]`**: which copy of which plugins the answer was read from: size, a key of the file's content, and the path when the file is outside Data. Every tool writes a size the same way: 1 KB is 1,024 bytes; whole KB rounded down under 1 MB (53,235 bytes is `51 KB`), one decimal for MB, two for GB.
- **`[cost]`**: the time, and what had to be read. The first question about a record type reads it (Starfield.esm's 7,131 NPCs: 0.2 s); later ones find it ready.
- **An error is one line:** `Error: <what is wrong>. Fix: <what to do>.` Do what the fix says.
- **Heavy work runs without asking** (over 10 s or 2 GB: millions of records, a whole plugin's round trip). It runs alone and starts only when the PC has the memory and disk for it; an answer that says memory or disk is missing is final for now. Its `[cost]` line says what it took. **`Not run. … about N s and M GB of memory.`** comes only where the user set `askBeforeHeavy` in bethagent.json. That line gives three answers: `allow_heavy: true` runs it now; leaving it out runs nothing; and, where an index would make that kind of question fast, `allow_heavy: "save_index"` runs it now and then saves that index (the line gives its size, the time to make it in the background, and how fast the same kind of question then gets). Where no index would help, the line says so. A line about world data left out of `beth_refs` gives the same three as `world: true`, leaving it out, and `world: "save_index"`. Ask the user first when it is many GB (Starfield.esm's round trip is about 71 s and 13.8 GB), and before saving an index: it stays on their disk (`beth_run ["indexes"]` shows it, `["indexes", "drop", "world"]` deletes it).
- **`Still working on it (job …)`**: a call waits up to 45 s. Collect the answer with `beth_job`.
- **Shared arguments:** `limit` or `rows` (rows a page, default 40), `max_chars` (default 24,000), `language` (default English), `format: "json"` (the parts as fields; `beth_query`, `beth_saved`, `beth_compare`, `beth_check` and the reports give their rows as values).

## The rules that still matter
1. **Write every record as `EditorID (FormID:plugin)`,** as the tools print it. Never a bare FormID in a reply or a note. A record that has no EditorID is printed `[no EditorID] (FormID:plugin)`; a link to one of the game's own built-in forms as `PlayerRef [built into the game] (000014:Starfield.esm)`.
2. **Don't guess field names.** `beth_describe` gives the name SQL, `beth_record` and the cards use. A wrong name is answered with the nearest real ones. (An older query or script stopped at 1.1: `references/names-changed-1.1.md` lists every name that changed since 1.0.7, by game; `references/names-changed-1.1.2.md` those since 1.1.1, with the names that mean something else now.)
3. **Read `[notes]`.**
4. **Links are FormKeys** (`0476C4:Starfield.esm`). To match a link by name in SQL, write `edid(column) = 'TheEditorID'`. In Fallout 4 and Skyrim a file may write a light master's ID with extra digits (`0029A4` for `0009A4`): `find`, `refs`, the winners and `Links.ToKey` use the ID the game reads, a record's own fields show it as written, and `formkey(column)` turns a field into the ID the game reads (use it when holding a link column against `FormKey`).
5. **Say whose version you read.** `beth_record` reads the version the game uses unless `plugin` names another, and its third line says which. A plugin that isn't loaded never wins.
6. **A plugin is a file name in Data or the full path of a file elsewhere.** A record is a FormKey, an EditorID, or a FormID with its plugin.
7. **`bethagent.json` in the BethAgent folder is the user's.** Change it only when asked.
8. **"No record holds it" covers only the plugins that were looked at.** `profile` on fields looks at `@winners` unless `--in` says otherwise, `--subrecords` and `--formids` at `@all`, `--groups` at `@loaded`; `@official` leaves out every mod. An answer over fewer plugins than Data holds says so in `[notes]` ("Not looked at: … records in N other plugins"). Before you say a field, a subrecord or a value exists nowhere, ask with `--in @all`.

## What is no longer a worry
The 16 traps of the old guide are gone or caught. Each has a tested case (`tests\BethAgent.Harness\traps\traps.json`).

| Was | Now |
|---|---|
| An unquoted FormID in PowerShell turned into a number | MCP takes text. On the command line an error says to quote it |
| The same six digits in different plugins | A bare ID lists every record that has it and picks none |
| New or override judged by a database's name | `IsOverride` comes from the record's FormKey. There are no databases |
| Searching record data by EditorID found 0 | SQL gets a note that names `edid()`; `beth_refs` takes either |
| OMODs weren't `ObjectModification` | `ObjectModification` holds all 8 OMOD types, with a `Type` column |
| Vanilla text came German first | Text is English, or the `language` asked for |
| Two files of one name shared one database | Each file is read by its content; `[source]` shows the key and the path |
| A plugin comparison dropped repeated EditorIDs | Pairs are by FormKey. With `match: "editorid"` a warning lists the repeated ones |
| Many record types weren't stored | Every type is read on request |
| Inline SQL cut at a line break ran as a shorter query | MCP takes any SQL. The command line refuses inline SQL that doesn't end with `;` |
| `json_each` per row was slow; the shell's 2-minute limit | Every list is a view with its own rows. A note says so; long work is a job |
| A patch whose master was renamed couldn't be paired | An error names the expected master; `as` reads the file under that name |
| Assets of a file outside Data read Data's archives silently | A note and `[source]` say which archives were read; `beside` reads the ones next to the file |
| A missing master put FormIDs on the wrong plugin | An error names the master. Nothing is read through a guess |
| A patch built before its master changed size read wrong | The warning leads `[notes]` of every answer that reads it |
| SQL with no `ORDER BY` changed row order | A note says the order isn't fixed |

## The command line
For scripts, and when the MCP tools aren't loaded:
```powershell
& "<BethAgent folder>\beth.cmd" [--game <name>] <verb> [arguments]
```
**Put SQL in a file, `--file q.sql`:** that is right in every shell. Another question with `%`, `^`, `|` or `&` in it (a pattern) goes to `& "<BethAgent folder>\bin\BethAgent.exe"`, the same program: Windows changes those characters before a `.cmd` file sees them. The shell itself changes an argument too: Windows PowerShell 5.1 drops the double quotes inside it without a word (write `\"` for each; not in PowerShell 7.3 and later, which passes them as they are), and Git Bash turns one that starts with `/` into a Windows path (put `MSYS_NO_PATHCONV=1` before the command).

| Tool | Verb | | Tool | Verb |
|---|---|---|---|---|
| `beth_find` | `find` | | `beth_compare` | `compare` |
| `beth_record` | `record` | | `beth_loadorder` | `loadorder` |
| `beth_describe` | `describe` | | `beth_check` | `check` |
| `beth_query` | `query` | | `beth_saved` | `saved` |
| `beth_refs` | `refs` | | `beth_status`, `beth_job` | `status`, `job` |

The reports are verbs too: `leveled`, `dialogue`, `sources`, `archive`, `assets`, `materials`, `scripts`, `changes`, `profile`.
- **A tool's arguments are the verb's options:** `max_chars` is `--max-chars`, a yes/no argument is a bare flag. The first words fill the main arguments: `record Eon --view versions`, `query kgcdoom.esm "SELECT …;"`, `saved run cobj plugin=kgcdoom.esm`.
- **`<verb> --help` shows a verb's options.** `--json` gives the answer's parts as one JSON object.
- **Quote FormIDs** in a shell, and **end inline SQL with `;`**. SQL in `--file q.sql` or `--stdin` needs no `;`.
- Exit codes, the same for every verb: 0 an answer (also one with no rows); 1 an answer that is a failure of what was asked (`check` found errors, a round trip differs, `compare records` with `expect` found another difference); 2 an error (the one line `Error: … Fix: …`); 7 "not run" (heavy work that wasn't allowed); 8 not enough memory free for heavy work that was allowed, or the PC ran short of memory while the command ran (ask again).

## Detail files (read when needed)
- `references/sql.md`: what SQL sees, the scopes, the functions, the checks, the stored queries. Read before writing SQL.
- `references/research.md`: each tool in depth, with real answers.

## Keeping this skill up to date
- **Edit in place.** When a tool, argument or rule changes, change its line here. Don't append dated notes.
- **Every example is real.** Run it and paste what it printed.
- Keep this file under about 150 lines. Detail goes in `references/`.
