#!/usr/bin/env bash
NUGET_USER="$(cygpath -w "$USERPROFILE")\\.nuget\\packages"   # this PC's NuGet cache, used as a package source
# Builds BethAgent's parts and lays them out as they are used:
#   out\bin\              the engine: BethAgent.exe (command line and service) and the agent server
#   out\beth.cmd          the command: beth [--game <name>] <verb> ...
#   out\packs\<game>\     one game pack: the program that reads that game's plugins, its Mutagen, its schema, pack.json
# usage: bash build/make.sh engine            the engine only
#        bash build/make.sh pack <Game>       one pack (Starfield, Skyrim, Fallout4, Fallout3, FalloutNV, Oblivion)
#        bash build/make.sh one [<Game> ...]  one program for every game: out\one (BethAgent.exe reads each game itself)
# Packages come from this PC's NuGet cache and this worktree's packages\ only: nothing is downloaded.
# A running service holds a pack's files: stop it before building that pack again.
ROOT=/c/mtg/bethagent
LOGS=/c/mtg/bethagent-logs
cd "$ROOT" || exit 2
mkdir -p "$LOGS" out/bin out/packs
export NUGET_PACKAGES='C:\mtg\sks-trial-nuget\'

build() { # <log name> <project> [extra arguments]
  local L="$LOGS/build-$1.log"; local P="$2"; shift 2
  HEAVY_EST_GB=${HEAVY_EST_GB:-4} bash C:/mtg/cov/agent-kit/heavy.sh bethagent dotnet build "$P" -c Release -v q -nodeReuse:false -m:4 \
    -p:UseSharedCompilation=false "-p:RestoreSources=$NUGET_USER%3BC:\\mtg\\bethagent\\packages%3BC:\\mtg\\o55\\nuget%3BC:\\mtg\\bethagent-stable-nuget" "$@" > "$L" 2>&1
  local E=$?
  echo "$(basename "$P"): exit $E | $(grep -c -E ': error ' "$L") error lines | $(grep -E '^\s+[0-9]+ (Warning|Error)\(s\)' "$L" | tr -s ' ' | tr '\n' ' ')"
  grep -E ': error ' "$L" | sed -E 's/^.*[\\/]([A-Za-z0-9_.]+\.(cs|csproj|props))\(([0-9]+),[0-9]+\): error ([A-Z0-9]+): /\1:\3 \4 /; s/ \[C:.*$//' | sort -u | head -${SHOW:-40} | cut -c1-230
  return $E
}

mirror() { # <from> <to>: make <to> the same as <from>
  rm -rf "$2.new" && mkdir -p "$2.new" && cp -r "$1"/. "$2.new"/ || return 1
  rm -rf "$2" && mv "$2.new" "$2"
}

case "$1" in
  engine)
    build engine BethAgent || exit 1
    build mcp BethAgent.Mcp || exit 1
    rm -rf /c/mtg/bethagent/out/bin.new && mkdir -p out/bin.new
    cp -r BethAgent/bin/Release/net10.0/. out/bin.new/ && cp -r BethAgent.Mcp/bin/Release/net10.0/. out/bin.new/ || exit 1
    rm -rf /c/mtg/bethagent/out/bin && mv out/bin.new out/bin || { echo "couldn't lay out out/bin (is the agent server running from it?)"; exit 1; }
    # The folder above bin\ is a home when none is named (BETHAGENT_HOME): this file marks it, as in a download
    rm -f /c/mtg/bethagent/out/sfsearch.home
    [ -f out/bethagent.home ] || echo "BethAgent's home folder (laid out by build\\make.sh)." > out/bethagent.home
    printf '@echo off\r\n"%%~dp0bin\\BethAgent.exe" %%*\r\n' > out/beth.cmd
    echo "engine: out/bin ($(du -sm out/bin | cut -f1) MB, $(ls out/bin | wc -l) entries)"
    ;;
  pack)
    G="${2:?give the game: Starfield, Skyrim, Fallout4, Fallout3, FalloutNV, Oblivion}"; g=$(echo "$G" | tr 'A-Z' 'a-z')
    build "pack-$G" BethAgent.Pack -p:Game=$G || exit 1
    mirror "BethAgent.Pack/bin/$G/Release/net10.0" "out/packs/$g" || { echo "couldn't lay out out/packs/$g (is a service using it?)"; exit 1; }
    # Each pack carries its own Mutagen, from the packages in packages\ (Directory.Build.props names each game's version).
    echo "$G pack: out/packs/$g ($(du -sm out/packs/$g | cut -f1) MB) | $(cat out/packs/$g/pack.json)"
    ;;
  one)
    # One program for every game: BethAgent.exe with the shared libraries once, and each game's own code in packs\<game>
    # (build/one-layout.py). Builds the engine and each named game, then lays out out\one. NOBUILD=1: lay out only.
    # SELF=1: the engine is published with .NET inside (win-x64, loose files, not one compressed file), so the PC that
    # runs it needs no .NET installed. The runtime pack comes from this PC's NuGet cache: nothing is downloaded.
    shift
    [ $# -gt 0 ] || set -- Starfield Skyrim Fallout4 Fallout3 FalloutNV Oblivion
    if [ -z "$NOBUILD" ]; then
      build engine BethAgent || exit 1
      for G in "$@"; do build "pack-$G" BethAgent.Pack -p:Game=$G || exit 1; done
    fi
    if [ -n "$SELF" ]; then
      rm -rf /c/mtg/bethagent/BethAgent/bin/self
      HEAVY_EST_GB=3 bash C:/mtg/cov/agent-kit/heavy.sh bethagent dotnet publish BethAgent -c Release -v q -nodeReuse:false -r win-x64 --self-contained true \
        -p:PublishSingleFile=false -p:UseSharedCompilation=false -o BethAgent/bin/self \
        "-p:RestoreSources=$NUGET_USER%3BC:\\mtg\\bethagent\\packages%3BC:\\mtg\\o55\\nuget%3BC:\\mtg\\bethagent-stable-nuget" > "$LOGS/build-engine-self.log" 2>&1 \
        || { echo "the engine with .NET inside didn't build:"; grep -E ': error ' "$LOGS/build-engine-self.log" | sort -u | head -8 | cut -c1-230; exit 1; }
      # A publish for one runtime leaves obj\ set for it: the plain build is restored again by the next 'make.sh engine'
    fi
    python -I build/one-layout.py "$@"
    ;;
  *) echo "usage: bash build/make.sh engine | pack <Game> | one [<Game> ...]"; exit 2 ;;
esac
