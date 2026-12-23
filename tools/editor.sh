# editor.sh : runs the s&box editor on this project without a window. Keep it in the background; stop it before starting another.
T="$(cd "$(dirname "$0")" && pwd)"; cd "$T/.."; sleep "${1:-3}"
(tail -f /dev/null | "/c/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe" --project . --idle-timeout 86400 --startup-timeout 900) > /dev/null 2>&1
