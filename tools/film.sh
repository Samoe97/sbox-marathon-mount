# film.sh <from> <to> <out.png> : films both reloads of guns from..to (line numbers in guns.txt) into tools/out/<out.png>
T="$(cd "$(dirname "$0")" && pwd)"; mkdir -p "$T/out"
sed -n "$1,$2p" "$T/guns.txt" | while read -r l; do echo "$l|reload|12|0"; echo "$l|empty|12|0"; done > "$T/out/film.txt"
bash "$T/run.sh" film.cs | cut -c1-90; python -I "$(cygpath -m "$T/film.py")" "$3" 330
