import sys
from PIL import Image
n=sys.argv[1:]
W=Image.new('RGB',(1600,450*((len(n)+1)//2)))
for i,k in enumerate(n): W.paste(Image.open(f'tools/out/map_{k}.png').convert('RGB').resize((800,450)),((i%2)*800,i//2*450))
W.save('tools/out/maps.png')
