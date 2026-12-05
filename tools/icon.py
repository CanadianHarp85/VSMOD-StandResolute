import os
from PIL import Image, ImageDraw, ImageFilter
W=256
img = Image.new("RGBA",(W,W))
d = ImageDraw.Draw(img)
for y in range(W):
    t=y/W
    d.line([(0,y),(W,y)], fill=(int(255-40*t), int(214-70*t), int(120-60*t),255))
glow = Image.new("RGBA",(W,W),(0,0,0,0)); g=ImageDraw.Draw(glow)
g.ellipse([48,40,208,200], fill=(255,250,220,170)); glow=glow.filter(ImageFilter.GaussianBlur(28))
img = Image.alpha_composite(img, glow)
f = Image.open(os.path.expanduser("~/sr/resources/assets/standresolute/textures/item/valkfeather.png")).crop((0,0,8,14)).resize((8*12,14*12), Image.NEAREST)
fl = f.rotate(28, expand=True, resample=Image.NEAREST); fr = f.transpose(Image.FLIP_LEFT_RIGHT).rotate(-28, expand=True, resample=Image.NEAREST)
img.alpha_composite(fl,(18,30)); img.alpha_composite(fr,(W-18-fr.width,30))
d = ImageDraw.Draw(img)
d.rectangle([118,60,138,190], fill=(120,124,138,255)); d.polygon([(110,60),(146,60),(128,28)], fill=(170,176,190,255))
img.save(os.path.expanduser("~/sr/resources/modicon.png"))
