# npcs-clips.sh <kind> <out.png> <tag> ... : one labelled row of eight moments for each enemy clip, into tools/out
T="$(cd "$(dirname "$0")" && pwd)"; k="$1"; o="$2"; shift 2; echo "$k $*" > "$T/out/npcs-clips.txt"; rm -f "$T"/out/clip_*.png; bash "$T/run.sh" npcs-clips.cs
python -I - "$(cygpath -m "$T/out")" "$o" "$@" <<'P'
import sys
from PIL import Image,ImageDraw
d,o,*t=sys.argv[1:]; im=Image.new("RGB",(1600,260*len(t))); g=ImageDraw.Draw(im)
for i,x in enumerate(t): im.paste(Image.open(f"{d}/clip_{i:02}.png").convert("RGB"),(0,260*i)); g.text((4,260*i+4),x,fill=(255,255,0))
im.save(f"{d}/{o}")
P
