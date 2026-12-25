# Third-party software

BethAgent is released under the GNU General Public License version 3 (see `LICENSE`), because the libraries it is built on require that.

Most of these libraries are downloaded from nuget.org when you build BethAgent. The exception is Mutagen and its serializer: BethAgent needs a build of them with fixes that aren't in a published version, so their packages are in `packages/`, one build for all six games. Their full source is public, as GPL-3.0 asks:
- **Mutagen** (Mutagen.Bethesda.Kernel, .Core, .Starfield, .Skyrim, .Fallout4, .Fallout3, which reads New Vegas too, and .Oblivion, all `0.55.0-rebuild.10`): https://github.com/Krawphish37/Mutagen, branch `clean-rebuild` (the upstream code at version 0.55.0, commit 3a19f92bd3671dbf18ef162cb61031b9629dfaf7, plus the changes on that branch; built from commit bf8ddc2dff2bf310e164fe85383deb5c12b2986d).
- **Mutagen.Bethesda.Serialization** (with .Newtonsoft and .SourceGenerator, `1.38.6-plain.2`): https://github.com/Krawphish37/Mutagen.Bethesda.Serialization, branch `bethagent-games` (the upstream code at tag 1.38.6, commit 55675ef962e7e234fa015122e37f5c1019a04db3, plus the changes on that branch; built from commit ca85d8bdd2ceca55c3af3e61874a49790134dc8f).

Each package's `.nuspec` names the commit it was built from.

## What reads the games (in `bin\` and `packs\<game>\` of the download)
| Library | Version | License | Source |
|---|---|---|---|
| Mutagen.Bethesda.Kernel, .Core, .Starfield, .Skyrim, .Fallout4, .Fallout3, .Oblivion | 0.55.0-rebuild.10 (modified; in `packages/`) | GPL-3.0-only | https://github.com/Krawphish37/Mutagen (branch `clean-rebuild`; upstream: https://github.com/Mutagen-Modding/Mutagen, version 0.55.0) |
| Mutagen.Bethesda.Serialization, .Newtonsoft | 1.38.6-plain.2 (modified; in `packages/`) | GPL-3.0-only | https://github.com/Krawphish37/Mutagen.Bethesda.Serialization (branch `bethagent-games`; upstream: https://github.com/Mutagen-Modding/Mutagen.Bethesda.Serialization, tag 1.38.6) |
| Mutagen.Bethesda.Serialization.SourceGenerator (used while building only: it writes code into `BethAgent.Records`) | 1.38.6-plain.2 (modified; in `packages/`) | GPL-3.0-only | as above |
| Noggog.CSharpExt | 5.0.2 | GPL-3.0 | https://github.com/Noggog/CSharpExt |
| Loqui | 4.0.0 | GPL-3.0 | https://github.com/Noggog/Loqui |
| GameFinder.Common, .RegistryUtils, .StoreHandlers.GOG, .StoreHandlers.Steam, .StoreHandlers.Xbox, .Wine | 4.9.0 | GPL-3.0-only | https://github.com/erri120/GameFinder |
| NexusMods.Paths | 0.19.1 | GPL-3.0-only | https://github.com/Nexus-Mods/NexusMods.Paths |
| Reloaded.Memory | 9.4.2 | GPL-3.0 (parts MIT) | https://github.com/Reloaded-Project/Reloaded.Memory |
| Microsoft.Data.Sqlite, .Core | 10.0.12 | MIT | https://github.com/dotnet/efcore |
| Microsoft.Extensions.DependencyInjection.Abstractions, .Logging.Abstractions | 10.0.10 | MIT | https://github.com/dotnet/runtime |
| System.IO.Hashing | 10.0.0 | MIT | https://github.com/dotnet/runtime |
| SQLitePCLRaw.bundle_e_sqlite3, .core, .lib.e_sqlite3, .provider.e_sqlite3 | 2.1.12 | Apache-2.0 | https://github.com/ericsink/SQLitePCL.raw |
| SQLite (inside e_sqlite3) | | Public domain | https://www.sqlite.org/copyright.html |
| Newtonsoft.Json | 13.0.4 | MIT | https://github.com/JamesNK/Newtonsoft.Json |
| System.Data.HashFunction.Core, .Interfaces, .xxHash | 2.0.0 | MIT (the project's LICENSE; the nuspec only links it) | https://github.com/brandondahler/Data.HashFunction |
| DynamicData | 9.4.31 | MIT | https://github.com/reactivemarbles/DynamicData |
| FluentResults | 3.15.2 | MIT | https://github.com/altmann/FluentResults |
| ini-parser-netstandard | 2.5.3 | MIT | https://github.com/rickyah/ini-parser |
| K4os.Compression.LZ4, .Streams | 1.3.8 | MIT | https://github.com/MiloszKrajewski/K4os.Compression.LZ4 |
| K4os.Hash.xxHash | 1.0.8 | MIT | https://github.com/MiloszKrajewski/K4os.Hash.xxHash |
| OneOf | 3.0.271 | MIT | https://github.com/mcintyre321/OneOf |
| SharpZipLib | 1.4.2 | MIT | https://github.com/icsharpcode/SharpZipLib |
| StrongInject | 1.4.4 | MIT | https://github.com/YairHalberstadt/stronginject |
| System.IO.Abstractions, TestableIO.System.IO.Abstractions, .Wrappers | 22.1.1 | MIT | https://github.com/TestableIO/System.IO.Abstractions |
| System.Reactive | 6.1.0 | MIT | https://github.com/dotnet/reactive |
| Testably.Abstractions.FileSystem.Interface | 10.1.0 | MIT | https://github.com/Testably/Testably.Abstractions |
| TransparentValueObjects.Abstractions | 1.1.0 | MIT | https://github.com/erri120/TransparentValueObjects |
| ValveKeyValue | 0.13.1.398 | MIT | https://github.com/ValveResourceFormat/ValveKeyValue |
| NETStandard.Library, Microsoft.NETCore.Platforms (restore metadata only: nothing of them is in the build) | 1.6.1, 1.1.0 | .NET Library License (as their nuspec links it) | https://github.com/dotnet/standard |

## The program itself and its agent server (`BethAgent.exe`)
| Library | Version | License | Source |
|---|---|---|---|
| ModelContextProtocol, .Core | 2.2.0 | Apache-2.0 | https://github.com/modelcontextprotocol/csharp-sdk |
| Microsoft.Extensions.AI.Abstractions | 10.8.3 | MIT | https://github.com/dotnet/extensions |
| Microsoft.Extensions.Hosting and its dependencies (.Hosting.Abstractions, .Configuration and its providers, .DependencyInjection, .Diagnostics, .FileProviders, .FileSystemGlobbing, .Logging and its providers, .Options, .Primitives, .Caching.Abstractions), System.Diagnostics.EventLog | 10.0.10 | MIT | https://github.com/dotnet/runtime |

## The tests (not part of BethAgent itself)
The test projects also use xunit and xunit.runner.visualstudio (Apache-2.0, https://github.com/xunit/xunit) and Microsoft.NET.Test.Sdk (MIT, https://github.com/microsoft/vstest). They are downloaded from nuget.org when you build the tests.

## .NET
The download carries the **.NET 10 runtime** (Microsoft.NETCore.App for Windows x64; MIT, https://github.com/dotnet/runtime) inside `bin\`, so that no .NET has to be installed. Its licence and the notices of what it is built on are `licenses\dotnet.LICENSE.TXT` and `licenses\dotnet.THIRD-PARTY-NOTICES.TXT` in the download. It is not in the repository: the build takes it from nuget.org (the .NET 10 SDK is needed to build).

## Champollion (in the download only)
The download carries **Champollion 1.3.2**, a Papyrus script decompiler that the `scripts` report runs, as `tools\champollion\Champollion.exe`. It is a separate program, not part of BethAgent, under the GNU Lesser General Public License version 3 (`licenses\Champollion.LGPL-3.0.txt` in the download, with `LICENSE` for the GPL-3.0 it adds to).
- **The file is the unchanged official release:** `Champollion.exe` from `Champollion.v1.3.2.zip` at https://github.com/Orvid/Champollion/releases/tag/v1.3.2 (SHA-256 of the exe `450d9c74dade66331d573cfad881ef3e55384b5478e019af6d90a82378d1a1ec`, of the zip `ea53054276ac8006ccd3b323286bfbc6e34a454fa419d08da9bd440cbd31b383`).
- **Its source:** https://github.com/Orvid/Champollion at tag `v1.3.2` (commit `108bb84fb960884639560c04cd67143ba0a9608f`).

## The Creation Kit's names
The display names BethAgent shows beside the engine's names (field, type and enum names, their tooltips, ranges and the "hidden" marks) are in `BethAgent.SchemaGen/inputs/ck-names-1.16.244.0.tsv`. They come from the Starfield Creation Kit 1.16.244.0, © Bethesda Softworks. The file holds names only, no game data or code, and they are used for interoperability: to show a field under the name modders see in the Creation Kit.

## Not included
- **The games and their plugins, and any mod's plugins or assets.** BethAgent ships none of them. It reads the copies already on your computer, and the working files it makes stay on your computer. Don't share them: they hold the game's and mods' data.
- **Champollion**, a Papyrus script decompiler (LGPL-3.0, https://github.com/Orvid/Champollion). The `scripts` report uses it to read scripts. It isn't in the repository: download it yourself from https://github.com/Orvid/Champollion/releases. The ready-made download carries it (above).
