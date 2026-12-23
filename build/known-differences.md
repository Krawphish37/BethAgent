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

- A color or rotation whose decimal differs in the last digit (a byte over 255 against a byte times 1/255; radians
  held as degrees).
- A stored counter that is not the number of entries after it; Mutagen writes the real count.
- Subrecords Mutagen writes for every record that a tool-made record lacks (a loading screen's NNAM, a stub cell's DATA,
  a response's NAM2 and NAM3, a perk effect's DATA), and markers with nothing after them.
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

Seen since on the clean rebuild (2026-12-20, `C:\mtg\clean-mutagen-rebuild`), the same kinds:

- A negative zero (exactly -0, the bits 80000000) written as zero: the same value, another form. No code.
- An empty group of a cell's children (a cell or worldspace with no placed records under it): Mutagen does not write
  an empty group, so its stamp and unknown field (0x34B4 and 0x2D in kinggathcreations_spaceship.esm, 337 cells and 12
  worldspaces) are not kept. No record or subrecord is lost; keeping empty groups was ruled out with the other
  byte-keeping pieces. Fallout 4 too: cell aaaMarkers (058955) of LootableCars-Exiguous.esp (bugs-1.1 M66, not a bug).
- A color a hair off (MATT CNAM): the rebuild keeps official's Color reading, decided 2026-12-20. All 256 values are
  whole steps of 255, so the color is exact, but a few are written back one bit off, e.g. MaterialShipMetal (054082)
  holds 3F50D0D2 (208/255) and is written 3F50D0D1. Same color; the "Colors a hair off" kind below.
- A deleted placed reference with no DATA (REFR, ACHR) gains a zero DATA on write: 5,862 of 6,918,978 official REFR
  hold no DATA, e.g. 234337:Starfield.esm (NAME only). Official writes DATA always; the clean base's PlacementParse,
  whose only job was to leave it out, is byte-keeping and was left out (2026-12-20). Seen 2026-12-21 on the
  full-Starfield.esm shape sample. No value is lost.

## The kinds, for every game

| Kind in the report | What it is |
|---|---|
| Colors a hair off (NPC_ QNAM of Skyrim; in Starfield LENS LFSD, MATT CNAM, IMGS TNAM, IMAD TNAM and NAM3, BNDS DNAM, FURN SNAM) | Mutagen keeps a color as whole steps of 255 and writes the nearest decimal: the last bit of the stored number changes, the color doesn't. Skyrim's LENS LFSD is read the same way; no installed plugin shows a difference. |
| Leftover bytes not kept (STAT MNAM of Skyrim and Fallout 4: what stands behind a path in its slot; Oblivion's PKDT in its old form) | Bytes that no field holds. The copy has zeros. (Until rebuild.4 this was a list of some twenty subrecords; their bytes are kept now.) |
| An older form brought up to date (Oblivion PKDT, SCHD, CTDT, XLOC, LVLI DATA, LVLD; Fallout 3 and New Vegas TERM RNAM and ITXT, INFO DATA, FACT DATA, PKPT, NPC_ DATA, WATR DATA; New Vegas AMMO DAT2, WEAP VATS) | The file holds a subrecord in an earlier, shorter layout. Mutagen reads it and writes today's layout with the same values. |
| A count written as it really is (Fallout 4 DIAL TIFC, NPC_ COCT, REFR XWPG) | The file's stored count differs from the number of entries that follow (a topic's lines; an item list; a power grid saved in two parts). The copy holds the true count. |
| A link to the plugin itself, numbered past its masters (REFR XRFG, LCTN RCSR, VMAD, NAVM MNAM, CELL XCLR, REGN RDSD and RDSI, INFO QSTI, ANIO DATA) | The game reads any master number past the last master as "this plugin". The copy uses the plugin's own number. |
| Order and grouping (RECORD ORDER, REPEATED ORDER, GROUP ORDER, GROUP HEADER, GROUPS) | Navmeshes, path grids and placed objects of a cell, a region's data blocks, and top-level groups come out in Mutagen's order; a group's time stamp is not kept; a cell block that is in the file twice is written once. Every record is there. |
| A deleted record gains what its type always writes (Fallout 4 the library.esp: 182 deleted REFR gain DATA; New Vegas Walking_Inertia.esm: a deleted SCPT gains SCHR) | A deleted record keeps its content when written, in every game (clean rebuild ffff9120). One that held less than its type always writes gains those subrecords, with default values (a zero position, an empty script header). Nothing held is lost. Same in Skyrim and Starfield. |
| Same text stored another way (text read through the code-page fallback) | A string that is not valid UTF-8 is read through the fallback code page (for example 0x92, a right single quote) and written back as UTF-8 (E2 80 99). The text is the same; its bytes differ. Since rebuild.5 the same holds for Chinese, Korean and Thai strings files with a letter in 1252 among them (a curly apostrophe), which came out as U+FFFD before. |
| Another form of the plugin's own FormID (Starfield, a Small or Medium plugin) | A link to the plugin's own record can be stored by its size's form or by its full index. The copy writes the full index: FE0001FF in sfbgs021.esm's NVMI is written 010001FF. The same record; the game reads both (clean rebuild, seen 2026-12-21). |
| The last three zeros of a script block not written (TMLM VMAD, 000869:MissionsGalore.esm) | The file ends the VMAD with three zero bytes more than its content needs. The copy ends where the content does (test case C-SF-198). |
| A next-ID counter raised (Fallout 4 QUST ANAM, `NextAliasID`) | 5 quests hold a next alias ID that is not above their highest alias. The copy writes the lowest one that is (bugs-1.1, 2026-12-21). |

## One of a kind

| Game | Finding | What it is |
|---|---|---|
| Fallout 3 | REFR XOWN, 045867 and 045869:Fallout3.esm | Not a difference in the bytes, a known limit of the typed look-up: their owner is a placed NPC (045733), and `IOwner` leaves placed NPCs out in Fallout 3 and New Vegas, so a look-up over `IOwner` finds nothing. The FormKey reads right; look it up as a major record (M103, clean rebuild b95dd5b4). |
| Fallout 4 | RECORD ONLY IN COPY QUST, DLCRobot.esm, 2 records | The plugin holds scenes of two Fallout4.esm quests without the quests themselves. The copy gains an empty record for each: loaded in the game, such a copy would blank those two quests. BethAgent does not show the two as records of DLCRobot.esm (112 quests both ways). A fault to fix before anything writes Fallout 4 plugins. **Fixed** in Mutagen `clean-base` `60f122f1b1` (2026-12-20), which BethAgent 1.1's Mutagen has: the stand-in is marked when read and not written, only its group; both reads give 112 quests, 184 scenes, 1,084 topics, and two plugins without orphans come out byte for byte as on plain.8. |
| New Vegas | ORIGINAL RECORD NOT READABLE, LAND 150FC0 | The file's own compressed data has a wrong check value. The game and Mutagen read it; so does BethAgent since 2026-12-17 (`BethAgent.Index\Inflating.cs`). The checker's own reader still says so. |
| Fallout 4 | ARMO OBTS, Toxic Raider Armour.esp 000806 and 00080E | The first count says 3 includes in subrecords that hold 1. The copy writes 1. The seven templates are read since clean rebuild 57c1ec00; before it, six were lost. |
| Fallout 4 | IMAD NAM3, 010F7A:SS2_XPAC_Chapter3.esm | Its last frame holds a piece of a file path: damage in the mod's own file. It comes back changed (test case C-F4-122). |
| Skyrim | EXPL DATA, TrapPoisonGasExplosion01 (0A036F:Skyrim.esm) | Form version 30: DATA is 48 bytes in today's order without VerticalOffsetMult. The copy writes today's 52-byte form with the same values and VerticalOffsetMult 0. The 6 older records (40 and 44 bytes, form 19-28) are written as read (clean rebuild, final review item 5; checked at 2ea4aadf). |
| Starfield | CELL XWCN and XWCU, NewAtlantisSpaceport (0125B6:Starfield.esm) | The file holds the water velocity pair after XTV2; the copy writes it just before XTV2, where the other two cells that hold it have it (DazraCityExt05 0470DD:ShatteredSpace.esm, BanditTrail06 2AD41B:Starfield.esm). Same bytes, another place: reordered only (clean rebuild, final review item 24). |
| Fallout 4 (and the same code in Skyrim, Starfield, Fallout 3 and Oblivion) | WRLD children group order, LootableCars-Exiguous.esp (WRLD 00003C) | The file has the top cell's children group after the block groups; the copy writes it right after the top cell, where the game's own files have it. Same records, another place: reordered only (clean rebuild, M38, 6d03b7f2). |
