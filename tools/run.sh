# run.sh <script.cs|script.body> : runs C# in the open editor. A .body gets pre.inc in front, which gives it the mount's internals.
# The scripts name the folder they were written in; it is replaced by the one this copy of the project is in.
T="$(cd "$(dirname "$0")" && pwd)"; mkdir -p "$T/out"; f="$1"; [ -f "$f" ] || f="$T/$1"
here="$(cygpath -m "$(cd "$T/.." && pwd)")"; to="$(printf %s "$here" | sed 's/[&|\\]/\\&/g')"
case "$f" in *.body) cat "$T/pre.inc" "$f";; *) cat "$f";; esac | sed "s|C:/Users/samoe/Documents/Code/s&box/mounts/marathon|$to|g" > "$T/out/run_$$.cs"
"/c/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe" --call run_csharp "{\"path\":\"$(cygpath -m "$T/out/run_$$.cs")\"}" | sed 's/\\n/\n/g; s/\\t/\t/g; s/\\u0022/"/g; s/\\u0026/\&/g'
rm -f "$T/out/run_$$.cs"
