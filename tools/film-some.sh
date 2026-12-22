# film-some.sh "<numbers in guns.txt>" <out.png> : like film.sh, for any guns; also says which reloads never started
T="$(cd "$(dirname "$0")" && pwd)"; for i in $1; do sed -n "${i}p" "$T/guns.txt" | tr -d '\r'; done | while read -r l; do echo "$l|reload|12|0"; echo "$l|empty|12|0"; done > "$T/out/film.txt"
bash "$T/run.sh" film.cs | awk -F': ' '{ print (($2 ~ /Reload[^,]*, Reload/) ? "ok   " : "FAIL ") $1 }'; python -I "$(cygpath -m "$T/film.py")" "$2" 330
