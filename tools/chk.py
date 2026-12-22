import sys,glob
from PIL import Image,ImageDraw
import os
S=os.path.join(os.path.dirname(os.path.abspath(__file__)),"out","").replace("\\","/")
a,b=int(sys.argv[1]),int(sys.argv[2]);W,H=250,141
o=Image.new("RGB",(W*10,H*(b-a+1)))
for r,g in enumerate(range(a,b+1)):
    for c,f in enumerate(sorted(glob.glob(S+f"chk/{g:02d}_*.png"))):o.paste(Image.open(f).convert("RGB").resize((W,H)),(c*W,r*H))
    ImageDraw.Draw(o).text((3,r*H+2),open(S+"../guns.txt").read().split("\n")[g-1].split("|")[0],fill=(255,255,0))
o.save(S+sys.argv[3])
