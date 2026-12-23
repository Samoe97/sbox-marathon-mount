# try.sh <out/look file> <name> : applies a look to the open map and takes the pictures of out/map-shot.txt as <name>_*.png
T="$(cd "$(dirname "$0")" && pwd)"; cp "$T/out/$1" "$T/out/look.txt" 2>/dev/null; timeout 20 bash "$T/run.sh" look.cs | tail -1; timeout 55 bash "$T/run.sh" map-shot.cs | grep -v "0 missing"
for f in $(awk '{print $1}' "$T/out/map-shot.txt"); do cp "$T/out/map_$f.png" "$T/out/$2_$f.png"; done
