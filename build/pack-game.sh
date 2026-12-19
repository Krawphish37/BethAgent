#!/usr/bin/env bash
NUGET_USER="$(cygpath -w "$USERPROFILE")\\.nuget\\packages"   # this PC's NuGet cache, used as a package source
# Builds and packs Kernel, Core and one game's library of C:\mtg\o55\work (branch bethagent-games: official 0.55.0 plus our
# shared fixes plus the games' own) with one version and the commit stamped, for that game's BethAgent pack.
# Usage: pack-game.sh <Fallout4|Fallout3|Oblivion> <version>   (never a version already in a NuGet cache)
G="${1:?give the game}"; V="${2:?give the version}"; OUT=/c/mtg/bethagent-logs/game-packs
cd /c/mtg/o55/work || exit 2
[ "$(git rev-parse --abbrev-ref HEAD)" = bethagent-games ] || { echo "not on bethagent-games"; exit 3; }
[ -z "$(git status --porcelain)" ] || { echo "tree not clean: commit first"; exit 3; }
mkdir -p "$OUT"; ls "$OUT"/*."$V".nupkg >/dev/null 2>&1 && { echo "$V exists"; exit 4; }
H=$(git rev-parse HEAD); export NUGET_PACKAGES='C:\mtg\o55\nuget\'
for p in Mutagen.Bethesda.Kernel Mutagen.Bethesda.Core Mutagen.Bethesda.$G; do
  HEAVY_EST_GB=6 bash C:/mtg/cov/agent-kit/heavy.sh bethagent dotnet build $p -c Release -v q -nodeReuse:false -m:4 \
    "-p:RestoreSources=C:\\mtg\\o55\\nuget%3B$NUGET_USER%3BC:\\mtg\\bethagent-stable-nuget%3BC:\\mtg\\sks-trial-nuget" \
    -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:DisableGitVersionTask=true -p:Version=$V -p:PackageVersion=$V \
    "-p:PackageOutputPath=C:\\mtg\\bethagent-logs\\game-packs" -p:RepositoryCommit=$H -p:SourceRevisionId=$H -p:RepositoryType=git \
    -p:RepositoryBranch=refs/heads/bethagent-games > "$OUT/pack-$V-$p.log" 2>&1
  E=$?; echo "$p exit=$E errors=$(grep -c ': error ' "$OUT/pack-$V-$p.log")"
  [ $E = 0 ] || { grep ': error ' "$OUT/pack-$V-$p.log" | sed 's/ \[C:.*//' | sort -u | cut -c1-250 | head -10; exit 1; }
done
echo "commit $H, definition files in the package: $(unzip -l "$OUT/Mutagen.Bethesda.$G.$V.nupkg" | grep -c 'loqui/')"
# BethAgent takes them from packages\: this game's older ones go
[ "${3:-}" = keep ] || { for p in Kernel Core $G; do rm -f /c/mtg/bethagent/packages/Mutagen.Bethesda.$p.${V%.*}.*.nupkg; cp "$OUT/Mutagen.Bethesda.$p.$V.nupkg" /c/mtg/bethagent/packages/; done; }
