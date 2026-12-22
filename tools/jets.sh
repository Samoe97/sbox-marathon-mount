# jets.sh <out.png> "<kind view-yaw distance sideways [clip]>" ... : pictures of flying robots and their jets, side by side in tools/out
T="$(cd "$(dirname "$0")" && pwd)"; o="$1"; shift; printf '%s\n' "$@" > "$T/out/jets.txt"; bash "$T/run.sh" jets.cs
python -I - "$(cygpath -m "$T/out")" "$o" $# <<'P'
import sys
from PIL import Image
d,o,n=sys.argv[1:]; n=int(n); im=Image.new("RGB",(700*n,800))
for i in range(n): im.paste(Image.open(f"{d}/jet_{i:02}.png").convert("RGB"),(700*i,0))
im.save(f"{d}/{o}")
P
