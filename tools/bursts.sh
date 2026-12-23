# bursts.sh : pictures of every kind of hit and death, joined into tools/out/bursts.png
T="$(cd "$(dirname "$0")" && pwd)"; rm -f "$T"/out/burst_*.png; timeout 50 bash "$T/run.sh" "$T/bursts.cs"
python -I - "$(cygpath -m "$T/out")" <<'P'
import sys,os
from PIL import Image
d=sys.argv[1]; im=Image.new("RGB",(1680,1920))
for n in range(8):
    for i in range(7):
        p=f"{d}/burst_{n}_{i}.png"
        if os.path.exists(p): im.paste(Image.open(p).convert("RGB"),(240*i,240*n))
im.save(f"{d}/bursts.png")
P
