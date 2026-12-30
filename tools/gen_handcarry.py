# The hand that carries players out of Resolute discs. It hangs from the sky, palm facing +Z.
# (8, 0, 8) is where the held player's feet are, so the renderer only has to place that point on the player.
# Rest pose = open. The "grab" animation curls the fingers under the feet and up in front of the chest.
import json, os
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "resources", "assets", "standresolute", "shapes", "entity", "handcarry.json")
FACES = ["north", "east", "south", "west", "up", "down"]

def box(name, frm, size, pivot, rx=0, ry=0, rz=0, kids=()):
    return {"name": name, "from": [round(v, 3) for v in frm], "to": [round(frm[i] + size[i], 3) for i in range(3)],
            "faces": {f: {"texture": "#skin", "uv": [0, 0, 16, 16]} for f in FACES},
            "rotationOrigin": [round(frm[i] + pivot[i], 3) for i in range(3)],
            "rotationX": rx, "rotationY": ry, "rotationZ": rz, "children": list(kids)}

def finger(name, at, width, depth, lens, opens, rz=0):
    """Segments hang down from `at`, the top centre of the first one."""
    seg = None
    for i in reversed(range(len(lens))):
        L = lens[i]
        frm = [0, -L, 0] if i else [at[0] - width / 2, at[1] - L, at[2] - depth / 2]
        seg = box(f"{name}{i}", frm, [width, L, depth], [width / 2, L, depth / 2], rx=opens[i], rz=rz if i == 0 else 0, kids=[seg] if seg else [])
    return seg

PALM = [20.4, 24, 8]
palm_from = [8 - PALM[0] / 2, -2, -4]            # absolute; children below are relative to this corner
fingers = [finger(n, [2.3 + 5.25 * i, 2, 4], 4.6, 5, lens, [-20, -25, -20]) for i, (n, lens) in enumerate(
    [("Index", [14, 9, 7]), ("Middle", [15, 10, 7]), ("Ring", [14, 9, 7]), ("Little", [13, 7, 5])])]
thumb = finger("Thumb", [0.5, 15, 5], 5, 5, [10, 8, 6], [-20, -5, -5], rz=-55)
palm = box("Palm", [-1, -24, -0.5], PALM, [PALM[0] / 2, 24, 4], kids=fingers + [thumb])
ARM = [18.4, 340, 7]
arm = box("Forearm", [palm_from[0] + 1, palm_from[1] + 24, palm_from[2] + 0.5], ARM, [ARM[0] / 2, 340, 3.5], kids=[palm])

def k(rx=0, ry=0, rz=0):
    return {"rotationX": rx, "rotationY": ry, "rotationZ": rz}
closed = {"Thumb0": k(-45, 0, 40), "Thumb1": k(-20, 0, 35), "Thumb2": k(-15, 0, 35)}
for n in ("Index", "Middle", "Ring", "Little"):
    closed[n + "0"], closed[n + "1"], closed[n + "2"] = k(-66), k(-58), k(-20)
still = {n: k() for n in closed}
grab = {"name": "grab", "code": "grab", "quantityframes": 30, "onActivityStopped": "Rewind", "onAnimationEnd": "Hold",
        "keyframes": [{"frame": 0, "elements": still}, {"frame": 29, "elements": closed}]}
# Runs the whole time, so the game always works out a pose for the rest position.
idle = {"name": "open", "code": "open", "quantityframes": 2, "onActivityStopped": "Rewind", "onAnimationEnd": "Repeat",
        "keyframes": [{"frame": 0, "elements": still}]}
json.dump({"textureWidth": 16, "textureHeight": 16, "textures": {"skin": "standresolute:entity/gianthand"},
           "elements": [arm], "animations": [idle, grab]}, open(OUT, "w"), indent=1)
