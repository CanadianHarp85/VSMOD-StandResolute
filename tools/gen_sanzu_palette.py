# Rebuild the blue Resolute and gold/silver Sanzu texture palettes.
from PIL import Image
import math
from pathlib import Path
root = Path(__file__).resolve().parent.parent / 'resources/assets/standresolute/textures'
def pixel(x,y,sanzu,disc):
    r=math.hypot(x-7.5,y-7.5); a=math.atan2(y-7.5,x-7.5)
    if disc and (r>7.8 or (math.sin(a*3+r*.9)<=.1 and r>=1.8)): return (0,0,0,0)
    rgb=((250,205,85) if math.sin(a*2+r*.6)>0 else (210,228,246)) if sanzu else (85,180,250)
    v=(x*17+y*31)%21-10
    return tuple(max(0,min(255,c+v)) for c in rgb)+(255,)
for s in (False,True):
    atlas=Image.new('RGBA',(32,32)); bottle=Image.new('RGBA',(16,16))
    for y in range(16):
        for x in range(32): atlas.putpixel((x,y),pixel(x%16,y,s,x>=16))
        for x in range(16): bottle.putpixel((x,y),pixel(x,y,s,False))
    atlas.save(root/'entity'/('sanzurift.png' if s else 'resoluterift.png'))
    bottle.save(root/'item'/('sanzuswirl.png' if s else 'resoluteswirl.png'))
