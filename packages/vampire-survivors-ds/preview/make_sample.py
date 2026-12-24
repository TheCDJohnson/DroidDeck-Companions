#!/usr/bin/env python3
"""Writes sample.txt (playing) and sample-pick.txt (a level-up). Items, icons and ground are made up and drawn here;
on a device the mod sends the game's own."""
import base64, io, json, math, pathlib, random
from PIL import Image, ImageDraw
lines, pics = [], []
send = lambda t, d, to=lines: to.append(t + "\t" + json.dumps(d, separators=(",", ":")))
def b64(im): o = io.BytesIO(); im.save(o, "PNG"); return base64.b64encode(o.getvalue()).decode()

def icon(id):
    r = random.Random(id); c = tuple(r.randint(90, 240) for _ in range(3)); im = Image.new("RGBA", (16, 16)); d = ImageDraw.Draw(im); k = (10, 8, 16)
    s = r.randrange(4)
    if s == 0: d.ellipse((2, 2, 13, 13), c, k); d.rectangle((5, 4, 6, 6), (255, 255, 255))
    elif s == 1: d.line((3, 12, 12, 3), k, 4); d.line((3, 12, 12, 3), c, 2)
    elif s == 2: d.polygon([(8, 1), (14, 7), (8, 14), (2, 7)], c, k)
    else: d.rectangle((3, 4, 12, 13), c, k); d.line((3, 8, 12, 8), k)
    send("ICON", {"id": id, "png": b64(im)}, pics)

I = lambda id, n, max=8, **o: dict(id=id, n=n, max=max, **o)
items = [I("LASH", "Ember Lash", into="GRANDLASH", **{"with": ["LOCKET"]}), I("GRANDLASH", "Bonfire Lash", 1, e=True), I("ORB", "Glass Orb"), I("NOVA", "Shatter Nova", 1, e=True, **{"from": ["ORB"], "req": ["TOME"]}),
    I("HOOP", "Thorn Hoop", into="CROWN", **{"with": ["CLOAK"]}), I("CROWN", "Briar Crown", 1, e=True), I("DART", "Tin Dart", into="STORM", **{"with": ["GLOVE"]}), I("STORM", "Needle Storm", 1, e=True),
    I("LOCKET", "Warm Locket", 5, p=True, s=["maxHp"]), I("TOME", "Blank Ledger", 5, p=True, s=["cooldown"]), I("CLOAK", "Moss Cloak", 5, p=True, s=["armor"]), I("GLOVE", "Quick Glove", 5, p=True, s=["speed"])]
for i in items: icon(i["id"])
for k in ("CHEST", "RELIC_X", "ROAST", "ROSARY", "COINBAG1"): icon("map:" + k)
icon("boss:X")
send("ITEMS", {"done": True, "list": items}); lines += pics
send("STAGE", {})
rnd = random.Random(4)
for n, (gx, gy) in enumerate([(0, 0), (22, 4), (40, 14)]):
    im = Image.new("RGB", (384, 384), "#33492f"); d = ImageDraw.Draw(im)
    for _ in range(900):
        x, y = rnd.randrange(384), rnd.randrange(384); d.rectangle((x, y, x + 3, y + 1), rnd.choice(["#3d5737", "#2b3f29", "#46633d"]))
    for _ in range(26):
        x, y = rnd.randrange(384), rnd.randrange(384); d.ellipse((x, y, x + 14, y + 11), "#22331f")
    png = b64(im); parts = -(-len(png) // 32000)
    for i in range(parts): send("GROUND", {"id": n, "part": i, "of": parts, "x": gx, "y": gy, "half": 24, "png": png[i * 32000:(i + 1) * 32000]})
send("BUILD", {"name": "Sample", "maxWeapons": 6, "maxPassives": 6, "weapons": [dict(id="LASH", lvl=8, max=8, dmg=48210, life=640), dict(id="ORB", lvl=5, max=8, dmg=30950, life=610), dict(id="HOOP", lvl=3, max=8, dmg=8120, life=300)],
    "passives": [dict(id="LOCKET", lvl=2, max=5), dict(id="GLOVE", lvl=1, max=5)], "stats": {"MaxHp": 120, "Regen": .4, "Armor": 1, "MoveSpeed": 1.1, "Power": 1.3, "Area": 1.1, "Speed": 1.1, "Duration": 1, "Amount": 1, "Cooldown": .92, "Luck": 1.2, "Growth": 1.09, "Greed": 1, "Curse": 1, "Magnet": 1.25, "Revivals": 1, "ReRolls": 2, "Skips": 1, "Banish": 0}})
send("RUN", {"on": True, "paused": False, "hp": 84, "maxHp": 120, "lvl": 27, "xp": .62, "time": "11:42", "kills": 3180, "gold": 412, "stage": "Sample", "viewW": 12, "viewH": 7})
D = lambda k, x, y, w=None, i=None: {"k": k, "w": w, "i": i or "map:" + (w or k), "x": x, "y": y}
send("DROPS", [D("CHEST", 52, 21), D("WEAPON", -38, 30, "CLOAK"), D("RELIC_X", 12, -70), D("ROAST", 25, -4), D("ROSARY", 51, 6), D("COINBAG1", 38, 8), D("BOSS", 48, 14, i="boss:X")])
send("POS", {"x": 38, "y": 12})
at = pathlib.Path(__file__).parent
(at / "sample.txt").write_text("\n".join(lines) + "\n")
send("PICK", {"kind": "level", "cards": [{"id": "DART"}, {"id": "ORB"}, {"id": "TOME"}, {"id": "CLOAK"}]})
(at / "sample-pick.txt").write_text("\n".join(lines) + "\n")
