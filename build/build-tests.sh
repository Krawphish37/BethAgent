#!/usr/bin/env bash
NUGET_USER="$(cygpath -w "$USERPROFILE")\\.nuget\\packages"   # this PC's NuGet cache, used as a package source
# Builds every test program and runner (it runs none of them): a check that they still compile.
# usage: bash build/build-tests.sh [Game]      (default Starfield: the tests are written against Starfield)
ROOT=/c/mtg/bethagent
LOGS=/c/mtg/bethagent-logs
G="${1:-Starfield}"
cd "$ROOT" || exit 2
mkdir -p "$LOGS"
export NUGET_PACKAGES='C:\mtg\sks-trial-nuget\'
ok=0; bad=0
for P in BethAgent.*.Runner BethAgent.*.Tests tests/BethAgent.*; do
  [ -d "$P" ] || continue
  N=$(basename "$P"); L="$LOGS/build-test-$N.log"
  HEAVY_EST_GB=${HEAVY_EST_GB:-4} bash C:/mtg/cov/agent-kit/heavy.sh bethagent dotnet build "$P" -c Release -v q -nodeReuse:false -m:4 \
    -p:UseSharedCompilation=false -p:Game=$G "-p:BethExtensionsDir=C:\\mtg\\bethagent-logs\\test-extensions" "-p:RestoreSources=$NUGET_USER%3BC:\\mtg\\bethagent\\packages" > "$L" 2>&1
  E=$?
  if [ $E -eq 0 ]; then ok=$((ok+1)); else bad=$((bad+1)); fi
  echo "$N: exit $E | $(grep -c -E ': error ' "$L") error lines"
  grep -E ': error ' "$L" | sed -E 's/^.*[\\/]([A-Za-z0-9_.]+\.(cs|csproj|props))\(([0-9]+),[0-9]+\): error ([A-Z0-9]+): /\1:\3 \4 /; s/ \[C:.*$//' | sort -u | head -8 | cut -c1-220
done
echo "built: $ok, failed: $bad"
