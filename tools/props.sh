# props.sh <offset> <path regex> <out.png> : renders 48 evenly spaced props whose path matches
T="$(cd "$(dirname "$0")" && pwd)"; mkdir -p "$T/out"; echo -n "$1 $2" > "$T/out/grid.txt"
bash "$T/run.sh" props-place.cs; sleep 5; bash "$T/run.sh" props-shot.cs; mv "$T/out/grid.png" "$T/out/$3"
