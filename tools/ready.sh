# ready.sh : after relaunching the editor, waits for the mount, then enters play mode and waits for the player
CLI="/c/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe"; L="/c/Program Files (x86)/Steam/steamapps/common/sbox/logs/sbox-dev.log"; T="$(cd "$(dirname "$0")" && pwd)"; mkdir -p "$T/out"; sleep 7
for i in $(seq 1 90); do grep -q "Marathon: ready\|Compile of 'local.marathon' Failed" "$L" && break; sleep 0.8; done
grep "Error |" "$L" | cut -c30-280 | head; grep -q "Compile of 'local.marathon' Failed" "$L" && exit 1
grep "Marathon: ready" "$L" | tail -1 | cut -c12-170
for i in $(seq 1 30); do timeout 8 "$CLI" --call play_start 2>/dev/null | grep -q IsPlaying && break; sleep 1.5; done
echo 'return Game.ActiveScene?.GetAllComponents<BaseInventoryComponent>().Any() == true ? "player ready" : "no";' > "$T/out/up.cs"
for i in $(seq 1 30); do bash "$T/run.sh" "$T/out/up.cs" 2>/dev/null | grep "player ready" && exit 0; sleep 1.5; done; echo "no player"; exit 1
