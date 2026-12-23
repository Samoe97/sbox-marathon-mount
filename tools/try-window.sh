# try-window.sh <out/look file> <name> : applies a look to the open map and takes the real window from out/window-shot.txt as out/w_<name>.png
T="$(cd "$(dirname "$0")" && pwd)"; cp "$T/out/$1" "$T/out/look.txt"; timeout 20 bash "$T/run.sh" look.cs | tail -1 | grep -v ^ok; timeout 20 bash "$T/run.sh" window-shot.cs >/dev/null
P="$("/c/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe" --call ui_screenshot "{}" 2>&1 | grep -m1 -o 'C:.*png')"; cp "$(cygpath -u "$P")" "$T/out/w_$2.png"; sleep 1.5
