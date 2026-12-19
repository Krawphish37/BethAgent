# Runs every stored query of a game's built pack with the examples it prints, and says how many lines each gave.
#   bash build/run-stored-queries.sh <Game>
S='C:\Program Files (x86)\Steam\steamapps\common'; export BETHAGENT_DATA_FALLOUT4="$S\\Fallout 4\\Data" BETHAGENT_DATA_FALLOUT3="$S\\Fallout 3 goty\\Data" BETHAGENT_DATA_FALLOUTNV="$S\\Fallout New Vegas\\Data" BETHAGENT_DATA_OBLIVION="$S\\Oblivion\\Data"
P=/c/mtg/bethagent/out/packs/${1,,}/BethAgent.Pack.exe; d=/c/mtg/bethagent/out/packs/${1,,}/queries
for n in $(ls $d | grep sql | sed 's/.sql//'); do "$P" saved show $n < /dev/null 2>/dev/null | tr -d '\r' | sed -n "s/^Example: $n //p" | while read -r ex; do
 "$P" saved run $n $ex --rows 3 < /dev/null > /tmp/rq$1.txt 2>&1; echo "$n [$ex] lines $(grep -cE '^\| ' /tmp/rq$1.txt) $(grep -m1 -iE '^Error' /tmp/rq$1.txt | cut -c1-230)"; done; done
