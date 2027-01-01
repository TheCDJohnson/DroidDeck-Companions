#!/usr/bin/env python3
"""Rewrites sample.txt: made-up progress with drawn placeholder pictures, no game art."""
import base64
import json
import math
import pathlib
import random
import struct
import zlib

random.seed(4)
lines = []


def png(w, h, pixel=None, raw=None):
    if raw is None:
        raw = b"".join(b"\0" + b"".join(bytes(pixel(x, y)) for x in range(w)) for y in range(h))
    chunk = lambda t, d: struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    return base64.b64encode(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")).decode()


def say(topic, value):
    lines.append(topic + "\t" + json.dumps(value, separators=(",", ":"), ensure_ascii=False))


count = 0


def icon(color, sides, w=72, h=72, star=1.0):
    """A shaded polygon."""
    global count
    count += 1

    def pixel(x, y):
        dx, dy = (x + .5 - w / 2) / (w / 2), (y + .5 - h / 2) / (h / 2)
        r, a = math.hypot(dx, dy), math.atan2(dx, -dy)
        part = 2 * math.pi / sides
        edge = math.cos(part / 2) / math.cos((a % part) - part / 2) * (1 - (1 - star) * abs(((a % part) / part) * 2 - 1) ** .5 * 0 - (1 - star) * (1 - abs(((a % part) / part) * 2 - 1)))
        if r > edge * .97:
            return (0, 0, 0, 0)
        light = .55 + .45 * (1 - (dx + dy + 1.4) / 2.8) if r < edge * .86 else .25
        return tuple(min(255, int(c * light * 1.3)) for c in color) + (255,)

    say("IMG", {"id": count, "png": png(w, h, pixel)})
    return count


RED, BLUE, YELLOW, BONE, GREEN = (208, 72, 75), (108, 159, 224), (223, 184, 80), (239, 233, 220), (143, 206, 122)
say("HUD", {"play": True, "hp": 6, "hpMax": 8, "blue": 2, "soul": 66, "soulMax": 99, "spare": 0, "spareMax": 66, "geo": 1284, "essence": 312, "bench": True, "area": "Forgotten Crossroads"})
say("CHEATS", {"health": 0, "soul": 0, "notches": 0, "jump": 0, "equip": 0, "compass": 0, "damage": 1})

# ---- map: rooms as boxes in two tiles, x right and y up ----
S, W, H = 40, 1400, 900
grid = [bytearray(b"\0\0\0\xff" * W) for _ in range(H)]
zones = [((86, 58, 44), 100, 420, 620, 400), ((52, 84, 62), 560, 60, 520, 380), ((60, 66, 100), 840, 420, 460, 420)]
for color, zx, zy, zw, zh in zones:
    for _ in range(16):
        w, h = random.choice([(150, 46), (56, 130), (90, 70), (190, 40)])
        x, y = zx + random.randrange(max(1, zw - w)), zy + random.randrange(max(1, zh - h))
        for yy in range(y, y + h):
            edge = yy < y + 3 or yy >= y + h - 3
            line, fill = bytes(BONE) + b"\xff", bytes(color) + b"\xff"
            grid[yy][x * 4:(x + w) * 4] = line * w if edge else line * 3 + fill * (w - 6) + line * 3
half = W // 2
for i in range(2):
    text = png(half, H, raw=b"".join(b"\0" + bytes(row[i * half * 4:(i + 1) * half * 4]) for row in grid))
    size = 9000
    parts = [text[k:k + size] for k in range(0, len(text), size)]
    for p, part in enumerate(parts):
        say("MAP", {"id": 1, "tile": i, "tiles": 2, "x": -17.5 + i * half / S, "y": -11.25, "w": half / S, "h": H / S, "part": p, "of": len(parts), "jpg": part})
say("POS", {"compass": True, "x": -8.2, "y": -4.1, "left": False})
say("PAGE", {"tab": "map", "markers": [
    {"k": 0, "i": icon(RED, 3), "left": 7, "at": [[-10.5, -2.0], [2.0, 4.5]]},
    {"k": 1, "i": icon(BLUE, 4), "left": 8, "at": [[-6.0, -6.5]]},
    {"k": 2, "i": icon(YELLOW, 6), "left": 0, "at": [[8 + i * .9, -3] for i in range(9)]}]})

# ---- inventory ----
def things(rows):
    return [{"id": n, "n": n, "d": "Placeholder text for " + n + ".", "i": icon(c, s), "c": q} for n, c, s, q in rows]


say("PAGE", {"tab": "items", "nail": 2, "nailArt": 0, "nailDamage": 13, "masks": 6, "maskPieces": 2, "vessels": 2, "vesselPieces": 1,
             "items": things([("Pale Ore", BONE, 6, 2), ("Simple Key", YELLOW, 4, 1), ("Rancid Egg", GREEN, 9, 7), ("Hallownest Seal", RED, 5, 3), ("Lumafly Lantern", YELLOW, 7, 1), ("Tram Pass", BLUE, 4, 1)]) + [{"id": "x", "n": "An Item Without a Picture", "d": "Shown by name instead.", "i": 0, "c": 1}],
             "moves": things([("Mothwing Cloak", BLUE, 3, 1), ("Mantis Claw", GREEN, 5, 1), ("Crystal Heart", RED, 6, 1), ("Dream Nail", YELLOW, 3, 1)]),
             "spells": things([("Vengeful Spirit", BONE, 5, 1), ("Desolate Dive", BONE, 7, 1), ("Cyclone Slash", BONE, 8, 1)])})

# ---- charms ----
charms = []
for i in range(1, 41):
    if i % 5 == 0:
        continue
    charms.append({"id": i, "n": f"Charm Number {i}", "d": "Placeholder text about this charm. It runs over a second line so that there is something to wrap, and then a third.", "i": icon(random.choice([RED, BLUE, YELLOW, BONE, GREEN]), 3 + i % 7, star=.8), "cost": i % 5, "on": i in (2, 11, 17, 23)})
charms[18]["broken"] = True
say("PAGE", {"tab": "gear", "change": True, "slots": 9, "filled": 8, "over": False, "free": False, "owned": len(charms), "charms": charms, "worn": [11, 2, 23, 17]})

# ---- progress ----
row = lambda n, t, c, main, steps, i=0: {"id": n, "n": n, "d": "Placeholder about " + n + ".", "type": t, "color": c, "main": main, "done": all(s["have"] >= s["need"] for s in steps), "i": i, "steps": steps}
step = lambda n, have, need: {"n": n, "have": have, "need": need}
say("PAGE", {"tab": "tasks", "percent": 47, "tasks": [
    row("The Dreamers", "Story", "#E8E0CF", True, [step("Lurien the Watcher", 1, 1), step("Monomon the Teacher", 0, 1), step("Herrah the Beast", 0, 1)], icon(YELLOW, 3)),
    row("Lost Grubs", "Collect", "#C9A46B", False, [step("Grubs", 23, 46), step("Rewards", 20, 46)]),
    row("Essence", "Collect", "#C9A46B", False, [step("Next reward", 312, 500)], icon(YELLOW, 8)),
    row("Mask Shards", "Strength", "#7FA6CC", False, [step("Shards", 6, 16)]),
    row("Colosseum of Fools", "Battle", "#C75B57", False, [step("Trial of the Warrior", 1, 1), step("Trial of the Conqueror", 0, 1), step("Trial of the Fool", 0, 1)]),
    row("The Nail", "Strength", "#7FA6CC", False, [step("Upgrades", 4, 4)], icon(BONE, 4))]})

# ---- journal ----
beasts = []
for i in range(38):
    left = random.choice([0, 0, 0, 3, 12, 25])
    small = icon(random.choice([RED, BONE, BLUE, GREEN]), 3 + i % 7, 48, 48, .7)
    beasts.append({"id": f"e{i}", "n": f"Creature {i + 1}", "d": "Placeholder description of a creature of the caves.", "notes": "" if left else "Placeholder notes.", "i": small, "p": small, "left": left})
say("PAGE", {"tab": "journal", "has": True, "list": beasts, "complete": sum(not b["left"] for b in beasts), "total": 146})

pathlib.Path(__file__).with_name("sample.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
print(len(lines), "lines, longest", max(map(len, lines)))
