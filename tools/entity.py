import json5, json, os, copy
R = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "resources/assets/standresolute")
pb = json5.load(open("/mnt/user-data/uploads/Vintagestory/assets/survival/entities/humanoid/playerbot.json"))

parts = copy.deepcopy(pb["attributes"]["skinnableParts"])
def g(s): return s if ":" in s else "game:" + s
for part in parts:
    for k in ("shapeTemplate",):
        if k in part: part[k]["base"] = g(part[k]["base"])
    if "textureTemplate" in part: part["textureTemplate"] = g(part["textureTemplate"])
    for v in part.get("variants", []):
        if "texture" in v: v["texture"] = g(v["texture"])
        if "shape" in v: v["shape"]["base"] = g(v["shape"]["base"])
        if "sound" in v: v["sound"] = g(v["sound"])

anims = copy.deepcopy(pb["client"]["animations"])
anims = [a for a in anims if a["code"] not in ("glide",)]
anims.append({"code": "hover", "animation": "hover", "blendMode": "Add"})
anims.append({"code": "rage", "animation": "rage", "animationSpeed": 1.6, "blendMode": "Average"})

drift = ["drifter-*", "bowtorn-*", "shiver-*"]
tasks = [
    {"code": "standresolute.sonicblast", "entityCodes": drift, "priority": 2.6, "slot": 0,
     "mincooldown": 2500, "maxcooldown": 5000, "damage": 7, "damageTier": 3, "minRange": 3.5, "maxRange": 18,
     "durationMs": 1100, "releaseAtMs": 550, "animation": "rage", "animationSpeed": 1.6},
    {"code": "meleeattack", "entityCodes": drift, "priority": 3, "slot": 0,
     "damage": 9, "damageTier": 4, "damageType": "PiercingAttack", "mincooldown": 900, "maxcooldown": 1600,
     "attackDurationMs": 900, "damagePlayerAtMs": 450, "minDist": 2.6, "minVerDist": 3,
     "animation": "spearhit", "animationSpeed": 1.4},
    {"code": "seekentity", "entityCodes": drift, "priority": 2.0, "slot": 0, "movespeed": 0.032,
     "seekingRange": 32, "mincooldown": 400, "maxcooldown": 800, "belowTempSeekingRange": 32},
    {"code": "getoutofwater", "priority": 1.4, "movespeed": 0.02},
    {"code": "wander", "priority": 1.0, "movespeed": 0.012, "wanderChance": 0.02, "maxHeight": 6},
    {"code": "lookaround", "priority": 0.5}
]

ent = {
    "code": "valkoyev",
    "class": "EntityValkoyev",
    "tags": ["humanoid"],
    "canClimb": True,
    "climbTouchDistance": 0.5,
    "weight": 110,
    "hitboxSize": {"x": 0.72, "y": 2.2},
    "deadHitboxSize": {"x": 0.9, "y": 0.6},
    "eyeHeight": 2.04,
    "attributes": {"skinnableParts": parts},
    "behaviorConfigs": {"controlledphysics": {"stepHeight": 1.1, "airMovingStrength": 0.03}},
    "client": {
        "renderer": "Shape",
        "size": 1.2,
        "pitchStep": False,
        "shape": {"base": "game:entity/humanoid/seraph-faceless", "overlays": [{"base": "standresolute:entity/valkoyev-wings"}]},
        "textures": {"all": {"base": "game:entity/humanoid/seraph-naked-hairless"}, "wing": {"base": "standresolute:entity/valkoyev-wing"}},
        "behaviors": [
            {"code": "repulseagents"}, {"code": "controlledphysics"}, {"code": "interpolateposition"},
            {"code": "extraskinnable"}, {"code": "seraphinventory"}, {"code": "standresolute.valkoyevwings"}
        ],
        "animations": anims
    },
    "server": {
        "behaviors": [
            {"code": "repulseagents"}, {"code": "controlledphysics"},
            {"code": "health", "currenthealth": 45, "maxhealth": 45},
            {"code": "breathe"},
            {"code": "extraskinnable"}, {"code": "seraphinventory"},
            {"code": "standresolute.valkoyevwings"},
            {"code": "taskai", "aitasks": tasks}
        ]
    },
    "sounds": {"hurt": "game:player/hurt", "death": "game:player/death", "swim": "game:player/swim"}
}
json.dump(ent, open(f"{R}/entities/valkoyev.json", "w"), indent=1)
print(len(parts), "skin parts,", len(anims), "anims")
