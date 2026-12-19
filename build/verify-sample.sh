#!/usr/bin/env bash
# Verifies a few records of every record type of a game's installed plugins with the game's built pack: record --view
# verify turns the JSON answer back into a record, has Mutagen write it, and compares that with the file's own bytes.
#   bash build/verify-sample.sh <Game> [records of each type, default 4]
# Needs the pack in out\packs\<game> (build/make.sh pack <Game>). Results go to C:\mtg\bethagent-logs\verify\<game>.txt.
G="${1:?give the game}"; K="${2:-4}"
P="/c/mtg/bethagent/out/packs/$(echo "$G" | tr A-Z a-z)/BethAgent.Pack.exe"; O=/c/mtg/bethagent-logs/verify; mkdir -p "$O"
cd /c/Windows/Temp || exit 2
"$P" query "SELECT 'R', FormKey, Type, Plugin FROM (SELECT FormKey, Type, Plugin, row_number() OVER (PARTITION BY Type ORDER BY FormKey) n, count(*) OVER (PARTITION BY Type) c FROM Forms) WHERE (n - 1) % max(1, c / $K) = 0 AND (n - 1) / max(1, c / $K) < $K;" --rows 5000 --max-chars 2000000 2>&1 \
  | sed -nE 's/^\| R \| ([^|]+) \| ([^|]+) \| ([^|]+) \|.*/\1|\2|\3/p' > "$O/$G.list"
echo "$(wc -l < "$O/$G.list") records of $(cut -d'|' -f2 "$O/$G.list" | sort -u | wc -l) types"
export P
xargs -P 6 -d '\n' -I{} bash -c 'IFS="|" read -r k t p <<< "{}"; r=$("$P" record "$k" --plugin "$p" --view verify --allow-heavy 2>&1 | sed -n "4,5p" | grep -vE "^\[|^Read from" | tr "\n" " " | cut -c1-330); echo "$t $k $p | $r"' < "$O/$G.list" > "$O/$G.txt"
echo "equal: $(grep -c ': equal' "$O/$G.txt")"; echo "not equal:"; grep -v ': equal' "$O/$G.txt" | sort | cut -c1-330 | head -${SHOW:-60}
