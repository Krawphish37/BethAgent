# What the read/write check still reports, and why

`build\check-mutagen.sh <Game>` reads every plugin of a game, has Mutagen write it back, and compares the copy with the
file. Starfield and Skyrim report nothing. The four games built on official Mutagen 0.55.0 plus our fixes report the
kinds below. Each was looked at on the records themselves (2026-12-16 and 17). None is a value BethAgent shows wrongly;
they matter to a tool that writes plugins. A kind that is not in this list is new: look at it before adding it here.

Everything is written in every game: no plugin fails.

## The exact versions are frozen (2026-12-18)

For a while each of these games, and Skyrim, also had a Mutagen version that wrote every plugin back byte for byte
from the records' fields (`oblx`, `fo3x`, `fo4x`, `skyx`; branches `bethagent-games-exact` and `skyrim-exact`). The
owner froze that work on 2026-12-18: the packs stay on one line per game, and the exact branches are a reference only.
What it found that a search shows wrongly was carried over as read fixes (Skyrim `0.55.0-sky.17`, Oblivion
`0.55.0-obl.9`, Fallout 3 and New Vegas `0.55.0-fo3.8`, Fallout 4 `0.55.0-fo4.8`): old-form Skyrim explosions,
weather lighting in old-version weather records, and bytes the definitions passed over as zero that hold values in the
game files (now Unknown fields).

Writing a plugin from its fields and comparing stays as a way to find what is not read. One question decides each kind
of difference: is information lost or in the wrong field (fix the read), or is the same value stored another way (add
it below, write no code).

### Stored another way: harmless, not reproduced

Seen when a plugin is written from its fields (Skyrim: 2,249 plugins of a mod collection; the other games: their own
files). The value a search shows is the same.

- A colour or rotation whose decimal differs in the last digit (a byte over 255 against a byte times 1/255; radians
  held as degrees).
- A stored counter that is not the number of entries after it; Mutagen writes the real count.
- Subrecords Mutagen writes for every record that a tool-made record lacks (a loading screen's NNAM, a stub cell's DATA,
  a response's NAM2 and NAM3, a perk effect's DATA or EPFT), and markers with nothing after them.
- The order of top-level groups, of a region's blocks and of furniture markers; empty groups and group stamps.
- A master's file size in the header (written 0).
- A yes/no stored in a byte with another value than 0 or 1, and a short or long global stored with a fraction: leads in
  `field-leads.md`, the field keeps Mutagen's reading.
- DATA left out on a deleted placed record; a one-byte form of a value Mutagen writes in two or four.
- A record Mutagen rejects (a malformed plugin): not read past, reported by the answer that leaves it out.

### Starfield on the clean base (2026-12-18)

Starfield's pack on the one line every game uses (official 0.55.0 plus read fixes; its released line, fixes.31, keeps
bytes and reports nothing). `build/verify-sample.sh Starfield 3`: 540 records of 187 types over the 46 installed
plugins, 524 equal. The 16 others, each looked at, are the same value stored another way:

- A negative zero written as zero, in positions, rotations and ship-part data (PHZD, PGRE and ACHR DATA and XRGD, SCOL
  DATA, GBFM BUO4): 10 records.
- The last digit of a planet's mass (PNDT FNAM): official stores it over Earth's mass and the division does not come
  back to the bit: 1.
- The order of a package's data entries (PACK): each value keeps its input index; Mutagen writes them in its own
  order: 3.
- The order of two subrecords (ACHR XLCN before XLCM): 1.
- An own FormID stored with an index past the master list (a mod's MISC, 04 where the plugin's own index is 03): the
  game reads any index past the list as the plugin itself: 1.

The check compares two things by what they mean, since official Mutagen writes them another way: a translated text's
string number (the strings files are numbered anew on write), and a Small or Medium plugin's own FormID (official
writes the full index for every plugin outside a built-in list of ten; files hold the size form too, and the game
reads both). The result line says how many of each it compared that way.

## The kinds, for every game

| Kind in the report | What it is |
|---|---|
| Colours a hair off (REFR XPRM, NPC_ QNAM, LENS LFSD, MATT CNAM, IMGS TNAM, IMAD TNAM and NAM3, GDRY DATA, BNDS DNAM, FURN SNAM) | Mutagen keeps a colour as whole steps of 255 and writes the nearest decimal: the last bit of the stored number changes, the colour doesn't. |
| Leftover bytes not kept (XOWN, AIDT, DEST, XAPD, CRDT, CSTD, XSED, WATR DATA in Oblivion, STAT MNAM, XBSD; and since the census of 2026-12-17: XESP, XLOC, XCLC, BMDT, BODT, SPIT, SCIT, ENIT of ENCH, ALCH and INGR, PKDT, QSTA, SLSD, LAND ATXT and BTXT, EFSH DATA, GRAS DATA, AMMO DNAM) | Bytes after a one-byte value in a wider slot, or after the end of a text in a fixed block, hold whatever was in memory when the game's editor saved. The copy has zeros (or 01 for a yes). |
| An older form brought up to date (Oblivion PKDT, SCHD, CTDT, XLOC, LVLI DATA, LVLD; Fallout 3 and New Vegas TERM RNAM and ITXT, INFO DATA, FACT DATA, PKPT, NPC_ DATA, WATR DATA; New Vegas WTHR NAM0 and PNAM, AMMO DAT2, WEAP VATS) | The file holds a subrecord in an earlier, shorter layout. Mutagen reads it and writes today's layout with the same values. |
| A count written as it really is (Fallout 4 DIAL TIFC, NPC_ COCT, REFR XWPG) | The file's stored count differs from the number of entries that follow (a topic's lines; an item list; a power grid saved in two parts). The copy holds the true count. |
| A link to the plugin itself, numbered past its masters (REFR XRFG, LCTN RCSR, VMAD, NAVM MNAM, CELL XCLR, REGN RDSD and RDSI, INFO QSTI, ANIO DATA) | The game reads any master number past the last master as "this plugin". The copy uses the plugin's own number. |
| A tiny decimal written as 0 (Oblivion LIGH DATA, Fallout 3 ACHR DATA) | A stored 0.000…001 (the bits 00000001) comes back as 0. Three records in all. |
| Order and grouping (RECORD ORDER, REPEATED ORDER, GROUP ORDER, GROUP HEADER, GROUPS) | Navmeshes, path grids and placed objects of a cell, a region's data blocks, and top-level groups come out in Mutagen's order; a group's time stamp is not kept; a cell block that is in the file twice is written once. Every record is there. |

## One of a kind

| Game | Finding | What it is |
|---|---|---|
| Fallout 4 | LVLI LVLO, 96 entries | A "chance none" above 100 (155, 163, 182, 210) is written as 0. See `field-leads.md`. |
| Fallout 4 | ARMA DNAM, 20 records | The weight slider byte 03 is written as 02 (a yes/no in Mutagen). In `field-leads.md`. |
| Fallout 4 | RECORD ONLY IN COPY QUST, DLCRobot.esm, 2 records | The plugin holds scenes of two Fallout4.esm quests without the quests themselves. The copy gains an empty record for each: loaded in the game, such a copy would blank those two quests. BethAgent does not show the two as records of DLCRobot.esm (112 quests both ways). A fault to fix before anything writes Fallout 4 plugins. **Fixed** in Mutagen `clean-base` `60f122f1b1` (2026-12-20; not packaged: BethAgent stays on 0.55.0-plain.8 until the next package): the stand-in is marked when read and not written, only its group; both reads give 112 quests, 184 scenes, 1,084 topics, and two plugins without orphans come out byte for byte as on plain.8. |
| New Vegas | QUST QSTA, 1 record | A flags byte E4 is read as "yes" and written 01. In `field-leads.md`. |
| New Vegas | ORIGINAL RECORD NOT READABLE, LAND 150FC0 | The file's own compressed data has a wrong check value. The game and Mutagen read it; so does BethAgent since 2026-12-17 (`BethAgent.Index\Inflating.cs`). The checker's own reader still says so. |
