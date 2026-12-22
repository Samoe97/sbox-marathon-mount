import sys,glob,os
from PIL import Image,ImageDraw
import os
S=os.path.join(os.path.dirname(os.path.abspath(__file__)),"out","").replace("\\","/")
# film.py out tw  : one row per line in film.txt
rows=[l.strip().split("|") for l in open(S+"film.txt") if l.strip()]
tw=int(sys.argv[2]); cols=int(sys.argv[3]) if len(sys.argv)>3 else 99; th=tw*9//16; cells=[]
for a in rows:
    fs=sorted(glob.glob(S+f"film/??_{a[0].replace(' ','_')}_{a[2]}.png"))[:int(a[3])]
    for i in range(0,len(fs),cols): cells.append((a[0]+" "+a[2]+(f" +{i}" if i else ""),fs[i:i+cols]))
W=max(len(c[1]) for c in cells)*tw; o=Image.new("RGB",(W,len(cells)*(th+14)))
for r,(n,fs) in enumerate(cells):
    ImageDraw.Draw(o).text((2,r*(th+14)+1),n,fill="yellow")
    for k,f in enumerate(fs): o.paste(Image.open(f).convert("RGB").resize((tw,th)),(k*tw,r*(th+14)+14))
o.save(S+sys.argv[1])
