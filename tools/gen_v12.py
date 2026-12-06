# Stand Resolute 1.2.0 assets: Resolute Rift, giant hand, resolute bottle swirl.
import os, json, math, random
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
A = os.path.join(HERE, "..", "resources", "assets", "standresolute")
random.seed(1202)

def save(img, rel):
    p = os.path.join(A, "textures", rel); os.makedirs(os.path.dirname(p), exist_ok=True); img.save(p)

def clamp(v): return max(0, min(255, int(v)))

# ---------------------------------------------------------------- textures
# Rift atlas 32x32: [0..16,0..16] gold ring metal, [16..32,0..16] swirl disc (opaque arms, clear gaps)
rt = Image.new("RGBA", (32, 32), (0, 0, 0, 0)); p = rt.load()
for x in range(16):
    for y in range(16):
        v = random.randint(-14, 14)
        stripe = 18 if (x + y) % 5 == 0 else 0
        p[x, y] = (clamp(250 + v), clamp(212 + v + stripe), clamp(96 + v + stripe), 255)
for x in range(16):
    for y in range(16):
        dx, dy = x - 7.5, y - 7.5
        r = math.hypot(dx, dy); a = math.atan2(dy, dx)
        if r > 7.8: continue
        arm = math.sin(a * 3 + r * 0.9)
        if arm > 0.1 or r < 1.8:
            t = 1 - r / 8
            p[16 + x, y] = (255, clamp(225 + 30 * t), clamp(130 + 110 * t), 255)
# hand 16x16 region [0..16,16..32]: warm gold skin with faint creases
for x in range(16):
    for y in range(16):
        v = random.randint(-10, 10)
        crease = -28 if (y % 6 == 0 and 2 < x < 14) else 0
        p[x, 16 + y] = (clamp(244 + v + crease), clamp(196 + v + crease), clamp(90 + v + crease), 255)
save(rt, "entity/resoluterift.png")

hand = Image.new("RGBA", (16, 16)); hp = hand.load()
for x in range(16):
    for y in range(16):
        v = random.randint(-10, 10)
        crease = -30 if (y % 5 == 0 and 2 < x < 14) else 0
        hp[x, y] = (clamp(246 + v + crease), clamp(200 + v + crease), clamp(96 + v + crease), 255)
save(hand, "entity/gianthand.png")

# bottle swirl 16x16: bright gold swirl (replaces the violet rift swirl)
sw = Image.new("RGBA", (16, 16)); sp = sw.load()
for x in range(16):
    for y in range(16):
        dx, dy = x - 7.5, y - 7.5
        r = math.hypot(dx, dy); a = math.atan2(dy, dx)
        arm = math.sin(a * 2 + r * 0.8)
        if arm > 0:
            sp[x, y] = (255, clamp(230 + 20 * arm), clamp(120 + 100 * arm), 255)
        else:
            sp[x, y] = (232, 170, 60, 255)
save(sw, "item/resoluteswirl.png")

# ---------------------------------------------------------------- shapes
def box(name, frm, to, tex, uv, rot=None, origin=None, children=None, faces=None):
    e = {"name": name, "from": frm, "to": to, "faces": {}}
    for f in (faces or ["north", "east", "south", "west", "up", "down"]):
        e["faces"][f] = {"texture": "#" + tex, "uv": uv}
    if origin: e["rotationOrigin"] = origin
    if rot:
        for k, v in rot.items(): e["rotation" + k] = v
    if children: e["children"] = children
    return e

def write_shape(rel, shape):
    p = os.path.join(A, "shapes", rel); os.makedirs(os.path.dirname(p), exist_ok=True)
    json.dump(shape, open(p, "w"), indent=1)

# Resolute Rift: a standing ring of 16 gold segments around a swirling disc.
cy, R = 25.6, 19.0
segs = []
for i in range(16):
    segs.append(box(f"Seg{i}", [8 - 4, cy + R - 1.6, 8 - 1.6], [8 + 4, cy + R + 1.6, 8 + 1.6], "ring", [0, 0, 8, 3],
                    rot={"Z": i * 22.5}, origin=[8, cy, 8]))
disc = box("Disc", [8 - 17, cy - 17, 8 - 0.2], [8 + 17, cy + 17, 8 + 0.2], "ring", [16, 0, 32, 16], faces=["north", "south"])
inner = box("Inner", [8 - 9, cy - 9, 8 - 0.6], [8 + 9, cy + 9, 8 + 0.6], "ring", [16, 0, 32, 16], faces=["north", "south"], rot={"Z": 45}, origin=[8, cy, 8])
write_shape("entity/resoluterift.json", {
    "textureWidth": 32, "textureHeight": 32,
    "textures": {"ring": "standresolute:entity/resoluterift"},
    "elements": [{"name": "Core", "from": [0, 0, 0], "to": [0, 0, 0], "faces": {}, "children": segs + [disc, inner]}],
    "animations": []
})

# Giant hand. Palm faces +Z. Built in voxels; rendered at 30x scale (1 voxel ~ 1.9 blocks).
uvh = [0, 0, 16, 16]
def finger(name, x, width, lens, depth=7):
    # nested segments; each child is relative to its parent's "from"
    segs = None
    for idx in reversed(range(len(lens))):
        L = lens[idx]
        e = box(f"{name}{idx}", [0, 0, 0], [width, L, depth], "skin", uvh, origin=[width / 2, 0, depth / 2], rot={"X": 0, "Y": 0, "Z": 0},
                children=[segs] if segs else None)
        if segs:
            segs["from"] = [0, L, 0]; segs["to"] = [width, L + lens[idx + 1], depth]
            segs["rotationOrigin"] = [width / 2, L, depth / 2]
        segs = e
    return segs

fingers = []
spec = [("Index", 0.0, [10, 7, 5]), ("Middle", 5.2, [11, 8, 6]), ("Ring", 10.4, [10, 7, 5]), ("Little", 15.6, [8, 5, 4])]
for nm, x, lens in spec:
    f = finger(nm, x, 4.6, lens)
    f["from"] = [x, 24, 1.5]; f["to"] = [x + 4.6, 24 + lens[0], 8.5]; f["rotationOrigin"] = [x + 2.3, 24, 5]
    fingers.append(f)
thumb = finger("Thumb", 0, 5, [8, 6, 5], depth=6)
thumb["from"] = [-4.5, 6, 3]; thumb["to"] = [0.5, 14, 9]; thumb["rotationOrigin"] = [-2, 6, 6]; thumb["rotationZ"] = 28

palm = box("Palm", [-1, 40, 2], [19.4, 64, 12], "skin", uvh, origin=[9, 40, 7], rot={"X": 0, "Y": 0, "Z": 0}, children=fingers + [thumb])
palm["from"] = [-1, 40, 2]; palm["to"] = [19.4, 64, 12]
# children positions are relative to palm "from": fingers at y=24 = top of palm, x from 0.
arm = box("Forearm", [0, 0, 3], [18.4, 40, 11], "skin", uvh, origin=[9.2, 0, 7], rot={"X": 0, "Y": 0, "Z": 0}, children=[])
# make palm a child of the arm (relative coords)
palm["from"] = [-1, 40, -1]; palm["to"] = [19.4, 64, 9]; palm["rotationOrigin"] = [9.2, 40, 4]
arm["children"] = [palm]
# center the whole hand around x=8,z=8
arm["from"] = [8 - 9.2, -60, 8 - 4]; arm["to"] = [8 + 9.2, -20, 8 + 4]; arm["rotationOrigin"] = [8, -60, 8]
# palm sits on top of the 40-tall forearm, so the hand's top is at about y=+15 voxels

names_curl = [f"{n}{i}" for n, _, _ in spec for i in range(3)]
def frame(t, curl, sway, thumbcurl):
    els = {}
    els["Forearm"] = {"rotationX": 0, "rotationY": 0, "rotationZ": sway, "offsetX": 0, "offsetY": 0, "offsetZ": 0}
    els["Palm"] = {"rotationX": curl * 0.25, "rotationY": 0, "rotationZ": -sway * 0.5, "offsetX": 0, "offsetY": 0, "offsetZ": 0}
    for k, (n, _, _) in enumerate(spec):
        c = curl * (1 + 0.15 * k)
        for i in range(3):
            els[f"{n}{i}"] = {"rotationX": c * (0.7 + 0.3 * i), "rotationY": 0, "rotationZ": 0, "offsetX": 0, "offsetY": 0, "offsetZ": 0}
    for i in range(3):
        els[f"Thumb{i}"] = {"rotationX": thumbcurl * 0.5, "rotationY": 0, "rotationZ": -thumbcurl * (0.6 if i else 0.3), "offsetX": 0, "offsetY": 0, "offsetZ": 0}
    return {"frame": t, "elements": els}

flex = {"name": "flex", "code": "flex", "quantityframes": 160, "onActivityStopped": "Rewind", "onAnimationEnd": "Repeat",
        "keyframes": [frame(0, 0, 0, 0), frame(40, 28, 4, 20), frame(80, 8, 0, 6), frame(120, 34, -4, 26)]}
write_shape("entity/gianthand.json", {
    "textureWidth": 16, "textureHeight": 16,
    "textures": {"skin": "standresolute:entity/gianthand"},
    "elements": [arm],
    "animations": [flex]
})
print("ok")

# ---------------------------------------------------------------- Valkoyev kneel (added to the wings overlay's animations)
def k(rx=0, ry=0, rz=0, ox=0, oy=0, oz=0):
    return {"offsetX": ox, "offsetY": oy, "offsetZ": oz, "rotationX": rx, "rotationY": ry, "rotationZ": rz}
kneel_pose = {
    "LowerTorso": k(oy=-7.2, rz=6),
    "UpperTorso": k(rz=8),
    "Neck": k(rz=8),
    "Head": k(rz=22),
    # right leg: foot planted, thigh forward, shin straight down
    "UpperFootR": k(rz=-88),
    "LowerFootR": k(rz=88),
    # left leg: knee on the ground, shin back along the ground
    "UpperFootL": k(rz=-4),
    "LowerFootL": k(rz=92),
    # right forearm rests on the raised knee, left arm hangs
    "UpperArmR": k(rz=-38),
    "LowerArmR": k(rz=-40),
    "UpperArmL": k(rz=-8, rx=-4),
    "LowerArmL": k(rz=-12),
}
breath = {n: dict(v) for n, v in kneel_pose.items()}
breath["UpperTorso"] = k(rz=10); breath["Head"] = k(rz=25)
wp = os.path.join(A, "shapes", "entity", "valkoyev-wings.json")
wings = json.load(open(wp))
wings["animations"] = [a for a in wings.get("animations", []) if a.get("code") != "kneel"]
wings["animations"].append({"name": "Kneel", "code": "kneel", "quantityframes": 80, "onActivityStopped": "EaseOut", "onAnimationEnd": "Repeat",
                            "keyframes": [{"frame": 0, "elements": kneel_pose}, {"frame": 40, "elements": breath}]})
json.dump(wings, open(wp, "w"), indent=1)
print("kneel ok")

# Apply current rift palettes after legacy asset generation.
import runpy
runpy.run_path(os.path.join(HERE, 'gen_sanzu_palette.py'))
