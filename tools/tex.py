import os, random, math
from PIL import Image
R = os.path.expanduser("~/sr/resources/assets/standresolute/textures")
random.seed(85)

def save(img, path):
    os.makedirs(os.path.dirname(path), exist_ok=True); img.save(path)

# Wing atlas 32x32: feathers 0..16, bone 16..32 x 0..2, tip 16..24 x 4..12, root 24..28 x 4..8
w = Image.new("RGBA", (32,32), (0,0,0,0))
px = w.load()
for x in range(16):
    for y in range(16):
        # vertical feather strips, white with faint warm shading, gold rim at bottom edge
        strip = x // 3
        base = 240 - (y*2) - (5 if x % 3 == 0 else 0) + random.randint(-4,4)
        r,g,b = base, base-4, base-18
        if y >= 14: r,g,b = 236,200,110
        if x % 3 == 0: r,g,b = r-25, g-25, b-30
        px[x,y] = (max(0,min(255,r)),max(0,min(255,g)),max(0,min(255,b)),255)
for x in range(16,32):
    for y in range(0,2):
        px[x,y] = (226,190,96,255) if (x+y)%3 else (250,222,140,255)
for x in range(16,24):
    for y in range(4,12):
        v = 235 - (y-4)*4 + random.randint(-5,5)
        px[x,y] = (v, v-6, v-24, 255) if y < 11 else (235,196,100,255)
for x in range(24,28):
    for y in range(4,8):
        px[x,y] = (214,176,88,255)
save(w, f"{R}/entity/valkoyev-wing.png")

# Enlightened glass, 32x32 block texture: pale golden glass with frame-ish edge and highlights
g = Image.new("RGBA", (32,32))
p = g.load()
for x in range(32):
    for y in range(32):
        edge = x in (0,31) or y in (0,31)
        if edge:
            p[x,y] = (238,205,110,230)
        else:
            a = 95 + random.randint(-8,8)
            p[x,y] = (255, 236, 150, a)
for i in range(4, 14):
    p[i, 18-i] = (255,252,225,200); p[i+1, 18-i] = (255,248,210,170)
for i in range(18, 26):
    p[i, 44-i] = (255,252,225,180)
save(g, f"{R}/block/enlightenedglass.png")

# Item glass texture 16x16 for bottle
gi = Image.new("RGBA", (16,16))
p = gi.load()
for x in range(16):
    for y in range(16):
        p[x,y] = (255, 232, 140, 150 + random.randint(-10,10))
for i in range(1,5): p[i,1] = (255,252,230,220)
save(gi, f"{R}/item/enlightenedglass.png")

# Rift swirl 16x16: dark violet with teal glints
rs = Image.new("RGBA", (16,16))
p = rs.load()
for x in range(16):
    for y in range(16):
        dx, dy = x-7.5, y-7.5
        ang = math.atan2(dy, dx); r = math.hypot(dx, dy)
        s = (math.sin(ang*3 + r*0.9) + 1)/2
        p[x,y] = (int(40+60*s), int(20+40*s), int(70+90*s), 255)
        if random.random() < 0.05: p[x,y] = (120,240,220,255)
save(rs, f"{R}/item/riftswirl.png")

# Cork
ck = Image.new("RGBA", (16,16))
p = ck.load()
for x in range(16):
    for y in range(16):
        v = random.randint(-12,12)
        p[x,y] = (150+v, 108+v, 70+v, 255)
save(ck, f"{R}/item/cork.png")

# Golden-white feather 16x16 (vane 0..8 x 0..14, quill 9..10)
f = Image.new("RGBA", (16,16), (0,0,0,0))
p = f.load()
for y in range(14):
    half = 4 * math.sin(math.pi * (y+1) / 15)
    for x in range(8):
        if abs(x - 3.5) <= half:
            v = 245 - abs(x-3.5)*6 + random.randint(-4,4)
            p[x,13-y] = (int(v), int(v-8), int(v-40), 255)
    p[3,13-y] = p[4,13-y] = (225,185,90,255)
for y in range(4):
    p[9,y] = (225,185,90,255)
save(f, f"{R}/item/valkfeather.png")
print("tex ok")
