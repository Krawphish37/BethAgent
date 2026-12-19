// The game this build of BethAgent reads. One codebase, one build per game: `-p:Game=<game>` (see Directory.Build.props)
// defines GAME_<GAME> and swaps the Mutagen game package; without it the build is the Starfield one. Fallout 3 and New
// Vegas are one Mutagen library read as two releases: both define GAME_FALLOUT3, New Vegas GAME_FALLOUTNV too. Where only
// Starfield differs from all the others, the code asks GAME_STARFIELD.
// This file is compiled into every project that names the game's Mutagen types; the names below are the only ones
// the shared code uses for "the game's mod", "its header" and "its namespace". GameInfo (BethAgent.SchemaGen) holds
// the values: the release, the namespace as text, the main plugin.
#if GAME_SKYRIM
global using GameNs = Mutagen.Bethesda.Skyrim;
global using GameMod = Mutagen.Bethesda.Skyrim.SkyrimMod;
global using IGameMod = Mutagen.Bethesda.Skyrim.ISkyrimMod;
global using IGameModGetter = Mutagen.Bethesda.Skyrim.ISkyrimModGetter;
global using IGameModDisposableGetter = Mutagen.Bethesda.Skyrim.ISkyrimModDisposableGetter;
global using GameModHeader = Mutagen.Bethesda.Skyrim.SkyrimModHeader;
global using IGameModHeaderGetter = Mutagen.Bethesda.Skyrim.ISkyrimModHeaderGetter;
global using GameModRelease = Mutagen.Bethesda.Skyrim.SkyrimRelease;
global using GameMajorRecord = Mutagen.Bethesda.Skyrim.SkyrimMajorRecord;
#elif GAME_FALLOUT4
global using GameNs = Mutagen.Bethesda.Fallout4;
global using GameMod = Mutagen.Bethesda.Fallout4.Fallout4Mod;
global using IGameMod = Mutagen.Bethesda.Fallout4.IFallout4Mod;
global using IGameModGetter = Mutagen.Bethesda.Fallout4.IFallout4ModGetter;
global using IGameModDisposableGetter = Mutagen.Bethesda.Fallout4.IFallout4ModDisposableGetter;
global using GameModHeader = Mutagen.Bethesda.Fallout4.Fallout4ModHeader;
global using IGameModHeaderGetter = Mutagen.Bethesda.Fallout4.IFallout4ModHeaderGetter;
global using GameModRelease = Mutagen.Bethesda.Fallout4.Fallout4Release;
global using GameMajorRecord = Mutagen.Bethesda.Fallout4.Fallout4MajorRecord;
#elif GAME_FALLOUT3
global using GameNs = Mutagen.Bethesda.Fallout3;
global using GameMod = Mutagen.Bethesda.Fallout3.Fallout3Mod;
global using IGameMod = Mutagen.Bethesda.Fallout3.IFallout3Mod;
global using IGameModGetter = Mutagen.Bethesda.Fallout3.IFallout3ModGetter;
global using IGameModDisposableGetter = Mutagen.Bethesda.Fallout3.IFallout3ModDisposableGetter;
global using GameModHeader = Mutagen.Bethesda.Fallout3.Fallout3ModHeader;
global using IGameModHeaderGetter = Mutagen.Bethesda.Fallout3.IFallout3ModHeaderGetter;
global using GameModRelease = Mutagen.Bethesda.Fallout3.Fallout3Release;
global using GameMajorRecord = Mutagen.Bethesda.Fallout3.Fallout3MajorRecord;
#elif GAME_OBLIVION
global using GameNs = Mutagen.Bethesda.Oblivion;
global using GameMod = Mutagen.Bethesda.Oblivion.OblivionMod;
global using IGameMod = Mutagen.Bethesda.Oblivion.IOblivionMod;
global using IGameModGetter = Mutagen.Bethesda.Oblivion.IOblivionModGetter;
global using IGameModDisposableGetter = Mutagen.Bethesda.Oblivion.IOblivionModDisposableGetter;
global using GameModHeader = Mutagen.Bethesda.Oblivion.OblivionModHeader;
global using IGameModHeaderGetter = Mutagen.Bethesda.Oblivion.IOblivionModHeaderGetter;
global using GameModRelease = Mutagen.Bethesda.Oblivion.OblivionRelease;
global using GameMajorRecord = Mutagen.Bethesda.Oblivion.OblivionMajorRecord;
#else
global using GameNs = Mutagen.Bethesda.Starfield;
global using GameMod = Mutagen.Bethesda.Starfield.StarfieldMod;
global using IGameMod = Mutagen.Bethesda.Starfield.IStarfieldMod;
global using IGameModGetter = Mutagen.Bethesda.Starfield.IStarfieldModGetter;
global using IGameModDisposableGetter = Mutagen.Bethesda.Starfield.IStarfieldModDisposableGetter;
global using GameModHeader = Mutagen.Bethesda.Starfield.StarfieldModHeader;
global using IGameModHeaderGetter = Mutagen.Bethesda.Starfield.IStarfieldModHeaderGetter;
global using GameModRelease = Mutagen.Bethesda.Starfield.StarfieldRelease;
global using GameMajorRecord = Mutagen.Bethesda.Starfield.StarfieldMajorRecord;
#endif
