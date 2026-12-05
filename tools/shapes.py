import json, os
R = os.path.expanduser("~/sr/resources/assets/standresolute")

def faces(w, h, d, tex, uvmap):
    # uvmap: dict face->(u1,v1,u2,v2) or a default rect scaled
    out = {}
    for f in ["north","east","south","west","up","down"]:
        out[f] = {"texture": "#"+tex, "uv": uvmap.get(f, uvmap["default"])}
    return out

def el(name, frm, to, tex, uv, children=None, rot=None, origin=None, step=None):
    e = {"name": name, "from": frm, "to": to}
    if step: e["stepParentName"] = step
    if origin is not None: e["rotationOrigin"] = origin
    if rot:
        for k,v in rot.items(): e[k] = v
    e["faces"] = faces(0,0,0,tex,uv)
    if children: e["children"] = children
    return e

# --- Wings -------------------------------------------------------------------
FEATH = {"default": [0,0,16,16]}
BONE = {"default": [16,0,32,2]}
TIP = {"default": [16,4,24,12]}
ROOT = {"default": [24,4,28,8]}

def wing(side):
    s = 1 if side == "L" else -1
    def z(a, b):
        return (a, b) if s == 1 else (-b, -a)
    rz = z(0.5, 2.0)
    bz = z(1.5, 11) if s==1 else (-9.5, 0)
    fz = z(1.5, 12) if s==1 else (-10.5, 0)
    tz = z(11, 14) if s==1 else (-12.5, -9.5)
    bone = el("Bone"+side, [0,0.5,bz[0]], [1,1.6,bz[1]], "wing", BONE)
    feath = el("Feathers"+side, [0.25,-6,fz[0]], [0.75,0.6,fz[1]], "wing", FEATH)
    tip = el("Tip"+side, [0.25,-3,tz[0]], [0.75,1.2,tz[1]], "wing", TIP)
    root = el("WingRoot"+side, [0.4,-0.5,rz[0]], [1.4,1.5,rz[1]], "wing", ROOT,
              children=[bone, feath, tip],
              rot={"rotationX": 70*s, "rotationY": 10*s},
              origin=[0.9, 0.5, 0.5*s], step="UpperBackAttachment")
    return root

def kf(frame, lx, ly):
    return {"frame": frame, "elements": {
        "WingRootL": {"rotationX": lx, "rotationY": ly, "rotationZ": 0},
        "WingRootR": {"rotationX": -lx, "rotationY": -ly, "rotationZ": 0}}}

wings = {
    "textureWidth": 32, "textureHeight": 32,
    "textures": {"wing": "standresolute:entity/valkoyev-wing"},
    "elements": [wing("L"), wing("R")],
    "animations": [{
        "name": "Hover", "code": "hover", "quantityframes": 30,
        "onActivityStopped": "EaseOut", "onAnimationEnd": "Repeat",
        "keyframes": [kf(0, -105, 8), kf(15, -55, 2)]
    }]
}
json.dump(wings, open(f"{R}/shapes/entity/valkoyev-wings.json","w"), indent=1)

# --- Bottle (item) ------------------------------------------------------------
G = {"default": [0,0,6,6]}
GN = {"default": [6,0,8,3]}
CORK = {"default": [8,0,10,2]}
IN = {"default": [0,8,4,12]}
def bottle(filled):
    els = [
        el("Body", [5,0,5], [11,6,11], "glass", G),
        el("Shoulder", [6,6,6], [10,7,10], "glass", {"default":[0,6,4,7]}),
        el("Neck", [7,7,7], [9,10,9], "glass", GN),
        el("Cork", [6.8,10,6.8], [9.2,11.5,9.2], "cork", CORK),
    ]
    if filled:
        els.insert(0, el("Rift", [6,0.6,6], [10,5.2,10], "rift", IN))
    shape = {"textureWidth": 16, "textureHeight": 16,
             "textures": {"glass": "standresolute:item/enlightenedglass", "cork": "standresolute:item/cork", "rift": "standresolute:item/riftswirl"},
             "elements": els}
    return shape
json.dump(bottle(False), open(f"{R}/shapes/item/enlightenedbottle-empty.json","w"), indent=1)
json.dump(bottle(True), open(f"{R}/shapes/item/enlightenedbottle-rift.json","w"), indent=1)

# --- Feather (spawn item) ------------------------------------------------------
feather = {"textureWidth": 16, "textureHeight": 16,
  "textures": {"feather": "standresolute:item/valkfeather"},
  "elements": [
    el("Vane", [7.75,0,4], [8.25,14,12], "feather", {"default":[0,0,8,14], "east":[0,0,8,14], "west":[0,0,8,14]}),
    el("Quill", [7.6,-3,7.6], [8.4,1,8.4], "feather", {"default":[9,0,10,4]})
  ]}
json.dump(feather, open(f"{R}/shapes/item/valkfeather.json","w"), indent=1)
print("shapes ok")
