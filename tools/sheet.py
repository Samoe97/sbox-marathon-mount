# sheet.py names… : the pictures map-shot.cs took on one sheet, tools/out/maps.png. An edge that covers part of a point is kept as brighter than it is
# and partly see-through, so each picture is laid on black first, and saved again like that.
import sys
from PIL import Image
def flat(k):
    p=f'tools/out/map_{k}.png'; im=Image.open(p)
    if im.mode=='RGBA': im=Image.alpha_composite(Image.new('RGBA',im.size,(0,0,0,255)),im).convert('RGB'); im.save(p)
    return im.convert('RGB')
n=sys.argv[1:]
W=Image.new('RGB',(1600,450*((len(n)+1)//2)))
for i,k in enumerate(n): W.paste(flat(k).resize((800,450)),((i%2)*800,i//2*450))
W.save('tools/out/maps.png')
