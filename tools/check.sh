# check.sh <from> <to> <out.png> : hip, aim, aimed jump, walk, crouch, sprint, sprint jump, jump while reloading; one row per gun
T="$(cd "$(dirname "$0")" && pwd)"; mkdir -p "$T/out"; echo "$1 $2" > "$T/out/chk.txt"
bash "$T/run.sh" chk.cs | cut -c1-150; python -I "$(cygpath -m "$T/chk.py")" "$1" "$2" "$3"
