#!/usr/bin/env python3
"""Writes sample.txt, a made-up run for tools/preview.py. Its map and icons are drawn here as placeholders; on a device
the mod sends the game's own."""
import base64, colorsys, io, json, math, pathlib, random
from PIL import Image, ImageDraw

rnd = random.Random(7)
lines = []
send = lambda topic, data: lines.append(topic + "\t" + json.dumps(data, separators=(",", ":")))
def b64(im):
    out = io.BytesIO(); im.save(out, "PNG"); return base64.b64encode(out.getvalue()).decode()


def icon(id, kind="gem"):
    r = random.Random(id); c = lambda v, s=.7: tuple(int(255 * x) for x in colorsys.hsv_to_rgb(r.random() if v is None else v, s, .9)) + (255,)
    hue = r.random(); im = Image.new("RGBA", (32, 32)); d = ImageDraw.Draw(im); k = (12, 12, 12, 255)
    shape = r.choice(["disc", "blade", "book", "gem"]) if kind == "gem" else kind
    if shape == "disc": d.ellipse((4, 4, 27, 27), c(hue), k, 2); d.ellipse((9, 8, 15, 14), (255, 255, 255, 150))
    elif shape == "blade": d.line((6, 26, 26, 6), k, 8); d.line((7, 25, 25, 7), c(hue, .2), 4); d.line((6, 18, 14, 26), k, 5); d.line((7, 19, 13, 25), c(hue), 2)
    elif shape == "book": d.rectangle((6, 4, 25, 27), c(hue), k, 2); d.rectangle((9, 21, 25, 25), (235, 230, 210, 255)); d.rectangle((12, 9, 19, 15), (255, 255, 0, 255))
    elif shape == "head": d.rectangle((9, 5, 22, 24), (170, 175, 190, 255), k, 2); d.rectangle((11, 12, 20, 14), k); d.rectangle((4, 24, 27, 31), (110, 115, 130, 255), k, 2); d.line((15, 6, 15, 22), (225, 228, 235, 255), 2)
    else: d.polygon([(16, 3), (28, 14), (16, 29), (4, 14)], c(hue), k); d.polygon([(16, 6), (22, 14), (10, 14)], (255, 255, 255, 140))
    send("ICON", {"id": id, "png": b64(im)}); return id


# Terrain: tiles of a few heights, water around, a path.
N, S = 1024, 15
im = Image.new("RGB", (N, N), "#17212b"); d = ImageDraw.Draw(im); t = N // S
for i in range(S):
    for j in range(S):
        if math.hypot(i - 7, j - 7) > 7.6 + rnd.random(): continue
        level = rnd.choice([0, 0, 0, 1, 1, 2]); base = (58 + 22 * level, 84 + 24 * level, 44 + 12 * level)
        for a in range(8):
            for b in range(8):
                v = rnd.randint(-5, 5); x, y = i * t + a * t / 8, j * t + b * t / 8
                d.rectangle((x, y, x + t / 8, y + t / 8), tuple(max(0, q + v) for q in base))
        if level: d.line((i * t, j * t + t, i * t + t, j * t + t), (30, 45, 28), 5)
        for _ in range(rnd.randint(0, 5)):
            x, y = i * t + rnd.random() * t, j * t + rnd.random() * t; d.ellipse((x - 6, y - 6, x + 6, y + 6), (34, 58, 34))
send("STAGE", {})
png = b64(im); size = 32000; parts = -(-len(png) // size)
for i in range(parts): send("MAP", {"id": 1, "part": i, "of": parts, "x": 0, "z": 0, "half": 300, "png": png[i * size:(i + 1) * size]})

objects = []
for kind, n, detail in [("chest", 22, None), ("shady", 2, "Rare"), ("microwave", 1, "Epic"), ("charge", 7, None), ("moai", 2, None), ("greed", 3, None), ("cursed", 2, None), ("challenge", 3, None), ("magnet", 1, None), ("boss", 1, None)]:
    shape = {"chest": "book", "boss": "disc", "charge": "gem"}.get(kind, "gem")
    drawn = kind not in ("moai", "challenge")   # two without an icon, to see the stand-ins
    if drawn: icon("map:" + kind, shape)
    for k in range(n):
        a, r = rnd.random() * 6.28, 240 * math.sqrt(rnd.random())
        objects.append({"k": kind, "d": "Free" if kind == "chest" and k < 2 else detail, "i": "map:" + kind if drawn else None, "x": int(r * math.cos(a)), "z": int(r * math.sin(a))})
send("RUN", {"on": True, "paused": False, "hp": 87, "maxHp": 140, "shield": 18, "maxShield": 25, "over": 0, "lvl": 34, "xp": 610, "maxXp": 980, "gold": 1843, "kills": 2716, "time": 487, "stageTime": 487, "map": "Forest", "stage": 1, "tier": 2})
send("OBJ", objects)
send("POS", {"x": 32, "z": 18}); send("POS", {"x": 33.4, "z": 19.2})

weapon = lambda n, l, t: {"n": n, "d": t, "i": icon("weapon:" + n, "blade"), "lvl": l}
tome = lambda n, l: {"n": n + " Tome", "d": f"Increases {n.lower()}", "i": icon("tome:" + n, "book"), "lvl": l}
item = lambda n, c, r: {"n": n, "d": "A sample item description.", "i": icon("item:" + n), "c": c, "r": r}
send("BUILD", {"name": "Sir Oofie", "desc": "He's slow, but his armor makes him pretty chunky.", "icon": icon("char:SirOofie", "head"),
    "passive": {"n": "Reinforced", "d": "Gain 1% Armor per level.", "i": icon("passive:Reinforced", "disc")},
    "weapons": [weapon("Sword", 14, "Slashes through multiple enemies"), weapon("Lightning Staff", 11, "Strikes enemies with lightning"), weapon("Aura", 9, "Damages nearby enemies"), weapon("Bone", 6, "Bouncing bones")],
    "tomes": [tome("Damage", 9), tome("Quantity", 4), tome("Cooldown", 7), tome("XP", 8)],
    "items": [item("Clover", 3, "Rare"), item("Gym Sauce", 5, "Common"), item("Battery", 2, "Common"), item("Spicy Meatball", 1, "Legendary"), item("Beefy Ring", 1, "Epic"), item("Key", 4, "Common"), item("Mirror", 1, "Rare")],
    "stats": {"MaxHealth": 140, "HealthRegen": 32, "Shield": 25, "Thorns": 0, "Armor": .28, "Evasion": .12, "SizeMultiplier": 1.35, "DurationMultiplier": 1, "ProjectileSpeedMultiplier": 1.1, "DamageMultiplier": 2.46, "AttackSpeed": 1.62, "Projectiles": 3, "Lifesteal": .04, "CritChance": .37, "CritDamage": 1.2, "EliteDamageMultiplier": 1.15, "KnockbackMultiplier": 1, "MoveSpeedMultiplier": 1.2, "JumpHeight": 8, "PickupRange": 7, "Luck": .45, "GoldIncreaseMultiplier": 1.3, "XpIncreaseMultiplier": 1.72, "Difficulty": .1, "ProjectileBounces": 1, "ExtraJumps": 1, "Overheal": 1, "SilverIncreaseMultiplier": 1, "EliteSpawnIncrease": 1, "PowerupBoostMultiplier": 1, "PowerupChance": 1}})
line = [round(max(300, 9000 + 5200 * math.sin(i / 7) + rnd.gauss(0, 2600) + 90 * i)) for i in range(60)]
line[41] = 31200
avg = sum(line) / 60
share = [("Lightning Staff", .41, "weapon:Lightning Staff"), ("Sword", .27, "weapon:Sword"), ("Aura", .17, "weapon:Aura"), ("Bone", .09, "weapon:Bone"), ("Spicy Meatball", .05, "item:Spicy Meatball"), ("Thorns", .01, None)]
send("DPS", {"secs": 60, "avg": avg, "now": sum(line[-3:]) / 3, "best": max(line), "total": 2.916e6, "time": 487, "line": line,
    "src": [{"n": n, "icon": i, "avg": avg * s, "total": 2.916e6 * s} for n, s, i in share]})
pathlib.Path(__file__).with_name("sample.txt").write_text("\n".join(lines) + "\n")
print(len(lines), "lines")
