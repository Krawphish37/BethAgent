# Builds BethAgent from source and lays it out ready to run: the same folder the download unpacks to.
#
#   powershell -ExecutionPolicy Bypass -File build.ps1                    every game, into out\
#   powershell -ExecutionPolicy Bypass -File build.ps1 -Games Skyrim      one game (or several: -Games Skyrim,Fallout4)
#   powershell -ExecutionPolicy Bypass -File build.ps1 -Zip               the download, into dist\ (see below)
#
# What you need: Windows 10 or 11 (x64) and the .NET 10 SDK (https://dotnet.microsoft.com/download/dotnet/10.0).
# Packages come from nuget.org and from packages\ here, which holds the Mutagen builds (nuget.config).
#
# BethAgent is one program for every game. The folder this makes:
#   bin\                BethAgent.exe (the command line, the service and the agent server: "BethAgent.exe mcp"), .NET
#                       itself, and every library the games share, once
#   packs\<game>\       what is built for one game only: its record code, its schema, its stored queries, pack.json
#   beth.cmd            the command: beth [--game <name>] <verb> ...
#   Setup.cmd           connects BethAgent to your AI agent
#   bethagent.home      marks the folder as BethAgent's home: settings, indexes and working files are kept in it
# .NET is inside bin\: the PC that runs BethAgent needs no .NET installed.
# Building again replaces bin\ and packs\ and leaves everything else in the folder as it is (your settings, indexes,
# stored queries). Stop the service first: 'beth Service stop'.
#
# -Zip makes the download from a fresh folder, dist\BethAgent\:
#   dist\BethAgent-<version>-win-x64.zip          everything: the program, the games, the guides and Champollion
# Champollion (the Papyrus decompiler the scripts report runs) goes into the zip: its official release is fetched once
# into dist\cache and held to the hashes below, or name a Champollion.exe you have (-Champollion <path>), which is
# held to the same hash.
param(
    [string[]]$Games,
    [string]$Out,
    [switch]$Zip,
    [string]$Dist,
    [string]$Champollion
)
$ErrorActionPreference = 'Stop'
$repo = $PSScriptRoot
$allGames = 'Starfield', 'Skyrim', 'Fallout4', 'FalloutNV', 'Fallout3', 'Oblivion'   # a new game's pack: its name here, and its Mutagen version in Directory.Build.props
if (-not $Games) { $Games = $allGames }
$Games = @($Games | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
foreach ($g in $Games) { if ($allGames -notcontains $g) { throw "There is no pack for '$g'. The games: $($allGames -join ', ')." } }
$Games = @($Games | ForEach-Object { $g = $_; $allGames | Where-Object { $_ -eq $g } })   # written as the list has them
if (-not $Dist) { $Dist = Join-Path $repo 'dist' }
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Read-Text([string]$p) { [IO.File]::ReadAllText($p) }
function Write-Text([string]$p, [string]$t) { [IO.File]::WriteAllText($p, $t, $utf8) }
function Remove-Folder([string]$p, [string]$why) {
    if (-not (Test-Path -LiteralPath $p)) { return }
    try { Remove-Item -LiteralPath $p -Recurse -Force }
    catch { throw "$p couldn't be replaced ($($_.Exception.Message)). $why" }
}

$version = [regex]::Match((Read-Text (Join-Path $repo 'Directory.Build.props')), '<BethAgentVersion>([^<]+)</BethAgentVersion>').Groups[1].Value
if (-not $version) { throw 'No <BethAgentVersion> in Directory.Build.props.' }

# ---------------------------------------------------------------- 0. The .NET 10 SDK
$sdk = ''
try { $sdk = (& dotnet --version 2>$null | Select-Object -First 1) } catch { }
if ("$sdk" -notmatch '^10\.') { throw "The .NET 10 SDK is needed to build BethAgent (found: $(if ($sdk) { $sdk } else { 'no dotnet command' })). Get it at https://dotnet.microsoft.com/download/dotnet/10.0 (SDK, x64)." }

if ($Zip) {
    $Out = Join-Path $Dist 'BethAgent'
    Remove-Folder $Out 'Close what is using it.'
} elseif (-not $Out) { $Out = Join-Path $repo 'out' }
$work = Join-Path $Dist 'work'
Remove-Folder $work 'Close what is using it.'
New-Item -ItemType Directory -Force -Path $Out, $work | Out-Null
$stopFirst = "If BethAgent's service or an agent session is running from it, stop it first ('beth Service stop', close the agent)."

function Invoke-Dotnet([string]$what, [string[]]$arguments) {
    Write-Host "[build] $what"
    $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    $log = & dotnet @arguments --nologo -v q 2>&1 | ForEach-Object { "$_" }
    $code = $LASTEXITCODE
    $ErrorActionPreference = $old
    if ($code -ne 0) { $log | Write-Host; throw "Building $what failed." }
    if ($log -match ': warning ') { $log | Where-Object { $_ -match ': warning ' } | Select-Object -Unique | Write-Host; throw "Building $what gave warnings." }
}
function Get-Files([string]$top) {
    $top = $top.TrimEnd('\')
    foreach ($f in Get-ChildItem -LiteralPath $top -Recurse -File) { [pscustomobject]@{ Rel = $f.FullName.Substring($top.Length + 1); Full = $f.FullName } }
}
# What a build leaves that the folder doesn't carry: debug files, other systems' native libraries
function Test-Skip([string]$rel) {
    $low = $rel.ToLowerInvariant()
    if ($low.EndsWith('.pdb')) { return $true }
    if ($low.StartsWith('runtimes\') -and -not $low.StartsWith('runtimes\win-x64\')) { return $true }
    return $false
}
function Get-Hash([string]$p) { (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash }

# ---------------------------------------------------------------- 1. The program, with .NET inside
# For Windows x64, as loose files (not one compressed file: that starts slower and trips more virus scanners).
$engine = Join-Path $work 'engine'
Invoke-Dotnet 'BethAgent (the program, with .NET inside)' @('publish', (Join-Path $repo 'BethAgent\BethAgent.csproj'), '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:PublishSingleFile=false', '-p:DebugType=none', '-o', $engine)
foreach ($f in 'BethAgent.exe', 'BethAgent.dll', 'BethAgent.Host.dll', 'coreclr.dll', 'System.Private.CoreLib.dll') { if (-not (Test-Path -LiteralPath (Join-Path $engine $f))) { throw "The program's build has no $f." } }
if (Get-ChildItem -LiteralPath $engine -Filter 'Mutagen*.dll') { throw 'The program itself carries a Mutagen library: Mutagen comes with the games.' }
# .NET's own files: a game's build may carry a newer copy of one as a package. The program runs on its own, so the
# game's copy is left out.
$dotnetFiles = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
$engineDeps = Read-Text (Join-Path $engine 'BethAgent.deps.json') | ConvertFrom-Json
$dotnetVersion = ''
foreach ($target in $engineDeps.targets.PSObject.Properties) {
    foreach ($lib in $target.Value.PSObject.Properties) {
        if ($lib.Name -notlike 'runtimepack.*') { continue }
        if ($lib.Name -like 'runtimepack.Microsoft.NETCore.App.Runtime.*') { $dotnetVersion = $lib.Name.Split('/')[1] }
        foreach ($kind in 'runtime', 'native') { if ($lib.Value.$kind) { foreach ($file in $lib.Value.$kind.PSObject.Properties) { [void]$dotnetFiles.Add($file.Name.Replace('/', '\')) } } }
    }
}
if (-not $dotnetVersion) { throw "The program's build doesn't name the .NET it carries." }

# ---------------------------------------------------------------- 2. Each game's code
# A game's own files (its record code, schema and stored queries) go to packs\<game>\; every library the games share
# goes to bin\ once. A shared library that differs between two games' builds stops the build: one program holds one copy.
$ownNames = 'BethAgent.Pack.', 'BethAgent.Index.', 'BethAgent.Records.', 'BethAgent.Query.', 'BethAgent.Compare.', 'BethAgent.Reports.', 'schemagen.'
function Test-Own([string]$name) { foreach ($o in $ownNames) { if ($name.StartsWith($o, [StringComparison]::OrdinalIgnoreCase)) { return $true } }; return $false }
$made = @{}
foreach ($g in $Games) {
    $made[$g] = Join-Path $work ("game-" + $g.ToLowerInvariant())
    Invoke-Dotnet "$g" @('publish', (Join-Path $repo 'BethAgent.Pack\BethAgent.Pack.csproj'), '-c', 'Release', "-p:Game=$g", '--self-contained', 'false', '-p:DebugType=none', '-o', $made[$g])
    $library = if ($g -eq 'FalloutNV') { 'Fallout3' } else { $g }   # New Vegas is read by Fallout 3's Mutagen library
    foreach ($f in 'BethAgent.Pack.dll', 'pack.json', 'schema.db', 'schemagen.dll', 'queries', "Mutagen.Bethesda.$library.dll") {
        if (-not (Test-Path -LiteralPath (Join-Path $made[$g] $f))) { throw "The build of $g has no $f." }
    }
}
$bin = Join-Path $Out 'bin'
$packs = Join-Path $Out 'packs'
Remove-Folder $bin $stopFirst
Remove-Folder $packs $stopFirst
New-Item -ItemType Directory -Force -Path $bin, $packs | Out-Null
foreach ($f in Get-Files $engine) {
    if (Test-Skip $f.Rel) { continue }
    $to = Join-Path $bin $f.Rel
    New-Item -ItemType Directory -Force -Path (Split-Path $to -Parent) | Out-Null
    Copy-Item -LiteralPath $f.Full -Destination $to
}
$shared = @{}; $clash = @()
foreach ($g in $Games) {
    $pack = Join-Path $packs $g.ToLowerInvariant()
    New-Item -ItemType Directory -Force -Path $pack | Out-Null
    foreach ($f in Get-Files $made[$g]) {
        if (Test-Skip $f.Rel) { continue }
        $name = Split-Path $f.Rel -Leaf
        if ($f.Rel.StartsWith('queries\') -or $name -eq 'schema.db' -or ((Test-Own $name) -and $name.EndsWith('.dll'))) {
            $to = Join-Path $pack $f.Rel
            New-Item -ItemType Directory -Force -Path (Split-Path $to -Parent) | Out-Null
            Copy-Item -LiteralPath $f.Full -Destination $to
            continue
        }
        # A game's own start files and the program's library are not carried: BethAgent.exe is the program
        if ((Test-Own $name) -or $name.StartsWith('BethAgent.Host.') -or $name -eq 'pack.json') { continue }
        if ($dotnetFiles.Contains($f.Rel)) { continue }
        $to = Join-Path $bin $f.Rel
        if (Test-Path -LiteralPath $to) {
            $hash = Get-Hash $f.Full
            if (-not $shared.ContainsKey($f.Rel)) { $shared[$f.Rel] = @((Get-Hash $to), 'the program') }
            if ($shared[$f.Rel][0] -ne $hash) { $clash += "$($f.Rel): $g differs from $($shared[$f.Rel][1])" }
            continue
        }
        New-Item -ItemType Directory -Force -Path (Split-Path $to -Parent) | Out-Null
        Copy-Item -LiteralPath $f.Full -Destination $to
        $shared[$f.Rel] = @((Get-Hash $f.Full), $g)
    }
    # The game's code is run inside BethAgent.exe: pack.json names the library, not a program of its own
    $json = Read-Text (Join-Path $made[$g] 'pack.json') | ConvertFrom-Json
    $json.program = 'BethAgent.Pack.dll'
    Write-Text (Join-Path $pack 'pack.json') ($json | ConvertTo-Json -Compress)
}
if ($clash) { throw ("Shared libraries that differ between games (one program can hold one copy):`n  " + ($clash -join "`n  ")) }

# ---------------------------------------------------------------- 3. The folder's own files, the guides, the agent files
foreach ($f in 'beth.cmd', 'Setup.cmd', 'bethagent.home') { Copy-Item -LiteralPath (Join-Path $repo "packaging\$f") -Destination $Out -Force }
foreach ($f in 'README.md', 'AGENTS.md', 'LICENSE', 'THIRD_PARTY_NOTICES.md') { Copy-Item -LiteralPath (Join-Path $repo $f) -Destination $Out -Force }
Remove-Folder (Join-Path $Out 'agent-docs') 'Close what is using it.'
Copy-Item -LiteralPath (Join-Path $repo 'agent-docs') -Destination $Out -Recurse

# Champollion, the Papyrus decompiler the scripts report runs (a separate program, LGPL-3.0): its unchanged official
# release. Its source: https://github.com/Orvid/Champollion at tag v1.3.2 (commit
# 108bb84fb960884639560c04cd67143ba0a9608f). A new release: change the four values, and THIRD_PARTY_NOTICES.md.
$champVersion = '1.3.2'
$champUrl = 'https://github.com/Orvid/Champollion/releases/download/v1.3.2/Champollion.v1.3.2.zip'
$champZipHash = 'EA53054276AC8006CCD3B323286BFBC6E34A454FA419D08DA9BD440CBD31B383'
$champExeHash = '450D9C74DADE66331D573CFAD881EF3E55384B5478E019AF6D90A82378D1A1EC'
$champTo = Join-Path $Out 'tools\champollion\Champollion.exe'
if ($Champollion) {
    if (-not (Test-Path -LiteralPath $Champollion)) { throw "-Champollion: $Champollion isn't there." }
    if ((Get-FileHash -LiteralPath $Champollion -Algorithm SHA256).Hash -ne $champExeHash) { throw "$Champollion isn't the Champollion.exe of release $champVersion (its SHA-256 differs)." }
    New-Item -ItemType Directory -Force -Path (Split-Path $champTo -Parent) | Out-Null
    Copy-Item -LiteralPath $Champollion -Destination $champTo -Force
} elseif ($Zip) {
    $cache = Join-Path $Dist 'cache'
    New-Item -ItemType Directory -Force -Path $cache | Out-Null
    $champZip = Join-Path $cache (Split-Path $champUrl -Leaf)
    if (-not (Test-Path -LiteralPath $champZip)) {
        Write-Host "[build] Downloading $champUrl..."
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -Uri $champUrl -OutFile $champZip -UseBasicParsing
    }
    if ((Get-FileHash -LiteralPath $champZip -Algorithm SHA256).Hash -ne $champZipHash) { throw "$champZip isn't the Champollion $champVersion release this script names (its SHA-256 differs). Delete it and run again." }
    $champWork = Join-Path $work 'champollion'
    Expand-Archive -LiteralPath $champZip -DestinationPath $champWork
    $champExe = Join-Path $champWork 'Champollion.exe'
    if ((Get-FileHash -LiteralPath $champExe -Algorithm SHA256).Hash -ne $champExeHash) { throw "Champollion.exe in $champZip isn't the file this script names (its SHA-256 differs)." }
    New-Item -ItemType Directory -Force -Path (Split-Path $champTo -Parent) | Out-Null
    Copy-Item -LiteralPath $champExe -Destination $champTo -Force
}
$hasChamp = Test-Path -LiteralPath $champTo

# ---------------------------------------------------------------- 4. The licence of every library in a folder of programs
$own = Join-Path $repo 'packaging\licenses'
$map = @(Get-Content -LiteralPath (Join-Path $own 'map.tsv') | Where-Object { $_.Trim() } | ForEach-Object { $c = $_.Split("`t"); [pscustomobject]@{ Pattern = $c[0]; Licence = $c[1]; File = $c[2] } })
$nuget = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
# One folder for the whole program: the libraries of the program's build and of every game's build.
function Write-Licences([string[]]$depsFiles, [string]$lic, [string[]]$after) {
    Remove-Folder $lic 'Close what is using it.'
    New-Item -ItemType Directory -Force -Path $lic | Out-Null
    foreach ($f in 'MIT.txt', 'Apache-2.0.txt') { Copy-Item -LiteralPath (Join-Path $own $f) -Destination $lic }
    Copy-Item -LiteralPath (Join-Path $repo 'LICENSE') -Destination (Join-Path $lic 'GPL-3.0.txt')
    $packages = @{}
    foreach ($deps in $depsFiles) {
        $json = Read-Text $deps | ConvertFrom-Json
        foreach ($prop in $json.libraries.PSObject.Properties) {
            if ($prop.Value.type -ne 'package' -or $prop.Name -like 'runtimepack.*') { continue }
            $packages[$prop.Name] = $prop.Value.path
        }
    }
    $rows = @(); $problems = @()
    foreach ($key in ($packages.Keys | Sort-Object)) {
        $id, $ver = $key.Split('/')
        $folder = Join-Path $nuget ($packages[$key] -replace '/', '\')
        if (-not (Test-Path -LiteralPath $folder)) { $problems += "$key isn't in the NuGet cache ($folder)"; continue }
        $licence = ''; $copyright = ''
        $nuspec = Get-ChildItem -LiteralPath $folder -Filter '*.nuspec' | Select-Object -First 1
        if ($nuspec) {
            $meta = ([xml](Read-Text $nuspec.FullName)).package.metadata
            if ($meta.license -and $meta.license.type -eq 'expression') { $licence = $meta.license.'#text' }
            $copyright = "$($meta.copyright)".Trim()
        }
        $files = @()
        foreach ($f in Get-ChildItem -LiteralPath $folder -File | Where-Object { $_.Name -match '^(license|licence|notice|third.?party|copying)' }) {
            Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $lic "$id.$($f.Name)"); $files += "$id.$($f.Name)"
        }
        $m = $map | Where-Object { $id -like $_.Pattern } | Select-Object -First 1
        if ($m) {
            $licence = $m.Licence
            if ($m.File) { Copy-Item -LiteralPath (Join-Path $own $m.File) -Destination $lic -Force; $files += $m.File }
        }
        $hasText = @($files | Where-Object { $_ -match 'licen[sc]e|copying' }).Count -gt 0
        $text = if ($files) { ($files | ForEach-Object { "``$_``" }) -join ', ' } else { '' }
        if (-not $hasText) {
            if ($licence -match 'GPL') { $text = (@('`GPL-3.0.txt`') + @($text | Where-Object { $_ })) -join ', ' }
            elseif ($licence -match 'Apache' -and $copyright) { $text = (@('`Apache-2.0.txt`') + @($text | Where-Object { $_ })) -join ', ' }
            elseif ($licence -match 'MIT' -and $copyright) { $text = (@('`MIT.txt`') + @($text | Where-Object { $_ })) -join ', ' }
            else { $problems += "$key ($licence): no licence text in the package and no copyright line: add its licence file to packaging\licenses and a line to map.tsv" }
        }
        $rows += "| $id | $ver | $licence | $copyright | $text |"
    }
    # .NET itself is inside bin\: its licence and notices come from the runtime pack the build used
    $runtime = Join-Path $nuget "microsoft.netcore.app.runtime.win-x64\$dotnetVersion"
    foreach ($f in 'LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT') {
        if (-not (Test-Path -LiteralPath (Join-Path $runtime $f))) { $problems += ".NET $dotnetVersion has no $f in the NuGet cache ($runtime)"; continue }
        Copy-Item -LiteralPath (Join-Path $runtime $f) -Destination (Join-Path $lic "dotnet.$f")
    }
    if ($problems) { throw ("Licences:`n  " + ($problems -join "`n  ")) }
    $index = @(
        '# Licences of what is in `bin\` and `packs\`', '',
        'BethAgent itself is GPL-3.0, as are Mutagen and the other GPL libraries below: `GPL-3.0.txt` is their licence text.',
        'A library with a licence or notices file of its own has it here, named in the last column. For the others the text is',
        '`MIT.txt` or `Apache-2.0.txt` here, with the copyright line in this table. Where each library comes from:',
        "``THIRD_PARTY_NOTICES.md`` in BethAgent's folder, and in its repository.", '',
        "**.NET $dotnetVersion** (the runtime, inside ``bin\``): MIT, Copyright (c) .NET Foundation and Contributors. Its licence is",
        '`dotnet.LICENSE.TXT`, and the notices of what it is built on are `dotnet.THIRD-PARTY-NOTICES.TXT`.', '',
        'SQLite itself (inside `e_sqlite3.dll`) is in the public domain: https://www.sqlite.org/copyright.html', '',
        '| Library | Version | Licence | Copyright | Text |', '|---|---|---|---|---|') + $rows + $after
    Write-Text (Join-Path $lic 'README.md') (($index -join "`n") + "`n")
    $rows.Count
}
$after = @()
if ($hasChamp) {
    $after = @('',
        "Champollion (``..\tools\champollion\Champollion.exe``, a separate program that the scripts report runs), version ${champVersion}: LGPL-3.0,",
        'which adds to the GPL-3.0: `Champollion.LGPL-3.0.txt` and `GPL-3.0.txt`. It is the unchanged official release; its source',
        'is named in `..\THIRD_PARTY_NOTICES.md`.')
}
$depsFiles = @(Join-Path $engine 'BethAgent.deps.json') + @($Games | ForEach-Object { Join-Path $made[$_] 'BethAgent.Pack.deps.json' })
$libs = Write-Licences $depsFiles (Join-Path $Out 'licenses') $after
if ($hasChamp) { Copy-Item -LiteralPath (Join-Path $own 'Champollion.LGPL-3.0.txt') -Destination (Join-Path $Out 'licenses') }

function Get-Size([string]$folder, [string[]]$skip) {
    $files = @(Get-ChildItem -LiteralPath $folder -Recurse -File | Where-Object { $rel = $_.FullName.Substring($folder.Length + 1); -not ($skip | Where-Object { $rel -like "$_\*" -or $rel -eq $_ }) })
    '{0:N0} MB, {1} files' -f (($files | Measure-Object Length -Sum).Sum / 1MB), $files.Count
}
$sizes = "the program and .NET {0}; " -f (Get-Size $bin @())
$sizes += (@($Games | ForEach-Object { "{0} {1}" -f $_, (Get-Size (Join-Path $packs $_.ToLowerInvariant()) @()) }) -join '; ')
if (-not $Zip) {
    Remove-Folder $work 'Close what is using it.'
    Write-Host "[build] BethAgent $version is in $Out"
    Write-Host "[build]   $sizes"
    Write-Host "[build]   $libs libraries listed in licenses\README.md"
    if (-not $hasChamp) { Write-Host '[build]   Champollion is not in it: the scripts report needs it (README.md, "Champollion").' }
    Write-Host "[build] Next: run $Out\Setup.cmd to connect your agent, or $Out\beth.cmd version."
    return
}

# ---------------------------------------------------------------- 5. The zip
# Written entry by entry, each name with forward slashes as the zip format asks. Compress-Archive of Windows
# PowerShell 5.1 writes backslashes: Explorer and 7-Zip on Windows unpack that, but tools that follow the format
# (and the scanners of download sites) see one flat list of odd names.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
function Write-Zip([string]$zip, [string]$base, [object[]]$files) {
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip }
    $base = $base.TrimEnd('\') + '\'
    $stream = [IO.File]::Open($zip, [IO.FileMode]::Create)
    $archive = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($f in @($files | Sort-Object FullName)) {
            $entry = $f.FullName.Substring($base.Length).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.FullName, $entry, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $archive.Dispose(); $stream.Dispose() }
    $check = [IO.Compression.ZipFile]::OpenRead($zip)
    try { $bad = @($check.Entries | Where-Object { $_.FullName.Contains('\') }); $entries = $check.Entries.Count } finally { $check.Dispose() }
    if ($bad.Count) { throw "$zip has $($bad.Count) names with a backslash." }
    if ($entries -ne @($files).Count) { throw "$zip does not hold every file." }
    Write-Host ("[build] {0}: {1:N1} MB ({2} files, {3:N0} MB unpacked)" -f $zip, ((Get-Item $zip).Length / 1MB), $entries, ((@($files) | Measure-Object Length -Sum).Sum / 1MB))
}
Remove-Folder $work 'Close what is using it.'
# One zip: the folder BethAgent\ with everything in it. It unpacks to a folder named BethAgent.
Write-Zip (Join-Path $Dist "BethAgent-$version-win-x64.zip") (Split-Path $Out -Parent) @(Get-ChildItem -LiteralPath $Out -Recurse -File)
Write-Host "[build]   $sizes"
Write-Host "[build] The folder the zip was made from: $Out"
