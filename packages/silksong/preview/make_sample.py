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
say("HUD", {"play": True, "hp": 5, "hpMax": 7, "blue": 1, "silk": 9, "silkMax": 12, "geo": 1284, "shards": 312, "bench": True, "area": "The Marrow"})
say("CHEATS", {"health": 0, "silk": 0, "tools": 0, "jump": 0, "equip": 0, "compass": 0, "damage": 1})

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
items = [
    {"id": "Rosary String", "n": "Rosary String", "d": "Beads threaded onto cord.\n\nBreak it to receive rosaries.", "i": icon(RED, 8), "c": 4, "use": True},
    {"id": "Growstone", "n": "Growstone", "d": "Still growing. It can't be used yet.", "i": icon(GREEN, 7), "c": 1, "use": False},
]
for name, color, sides in [("Simple Key", YELLOW, 4), ("Craftmetal", BONE, 6), ("Memory Locket", BLUE, 5), ("Bell Fragment", YELLOW, 3), ("A Belonging With a Very Long Name Indeed", BONE, 9)]:
    items.append({"id": name, "n": name, "d": "Placeholder text for " + name + ".", "i": icon(color, sides), "c": random.randrange(1, 5)})
abilities = [{"n": n, "d": "Placeholder text.", "i": icon(BONE, k + 3, star=.6)} for k, n in enumerate(["Swift Step", "Cling Grip", "Clawline"])]
say("PAGE", {"tab": "items", "items": items, "abilities": abilities, "needle": 2, "needleDamage": 13, "masks": 7, "maskPieces": 2, "spool": 12, "spoolPieces": 1, "hearts": 1})

# ---- gear ----
tools = []
for n, t, on, left in [("Silkspear", "Skill", True, None), ("Thread Storm", "Skill", False, None), ("Straight Pin", "Red", True, (7, 12)), ("Threefold Pin", "Red", False, (0, 8)),
                       ("Sting Shard", "Red", False, (6, 6)), ("Druid's Eye", "Blue", False, None), ("Magma Bell", "Blue", True, None), ("Compass", "Yellow", True, None), ("Shard Pendant", "Yellow", False, None)]:
    tool = {"id": n, "n": n, "d": "Placeholder text about " + n + ". It runs over a second line so that there is something to wrap, and then a third.", "i": icon({"Skill": BONE, "Red": RED, "Blue": BLUE, "Yellow": YELLOW}[t], 3 + len(tools) % 6), "type": t, "on": on}
    if left:
        tool["left"], tool["max"] = left
    tools.append(tool)
slot = lambda x, y, t, tool="", locked=False, bind="": {"x": x, "y": y, "type": t, "bind": bind, "locked": locked, "tool": tool}
crests = [{"id": n, "n": n, "d": "", "i": icon(BONE, s, 180, 220, .55)} for n, s in [("Hunter", 5), ("Reaper", 7), ("Wanderer", 4), ("Beast", 6)]]
say("PAGE", {"tab": "gear", "change": True, "cursed": False, "keys": 2, "tools": tools, "crests": crests,
             "extra": [{"type": "Yellow", "tool": ""}, {"type": "Blue", "tool": ""}],
             "crest": dict(crests[0], w=5.4, h=6.6, slots=[slot(0, 1.0, "Skill", "Silkspear", bind="Neutral"), slot(0, 3.0, "Red", bind="Up"), slot(0, -1.4, "Red", "Straight Pin", bind="Down"),
                                                           slot(-2.2, .2, "Blue", "Magma Bell"), slot(2.2, .2, "Yellow", "Compass"), slot(-1.8, -2.6, "Blue", locked=True), slot(1.8, -2.6, "Yellow", locked=True)])})

# ---- tasks ----
say("PAGE", {"tab": "tasks", "tasks": [
    {"id": "a", "n": "Pebbles of the Road", "d": "Placeholder: gather what was asked for and bring it back.", "main": False, "done": False, "ready": False, "type": "Gather", "color": "#C98B5B", "i": icon(YELLOW, 6), "steps": [{"n": "Pebbles", "have": 7, "need": 12}]},
    {"id": "b", "n": "To the Citadel", "d": "Placeholder: climb.", "main": True, "done": False, "ready": False, "type": "Main", "color": "#E8E0CF", "i": icon(BONE, 5), "steps": []},
    {"id": "c", "n": "Two Kinds of Trouble", "d": "Placeholder: defeat both.", "main": False, "done": False, "ready": True, "type": "Hunt", "color": "#C0504D", "i": icon(RED, 3), "steps": [{"n": "First kind", "have": 3, "need": 3}, {"n": "Second kind", "have": 5, "need": 5}]},
    {"id": "d", "n": "A Finished Wish", "d": "Placeholder: done.", "main": False, "done": True, "ready": False, "type": "Wayfarer", "color": "#7F9FC0", "i": icon(BLUE, 4), "steps": []}]})

# ---- journal ----
beasts = []
for i in range(38):
    need = random.choice([1, 10, 20, 25])
    kills = random.choice([need, need, random.randrange(1, need + 1)])
    small = icon(random.choice([RED, BONE, BLUE, GREEN]), 3 + i % 7, 48, 48, .7)
    beasts.append({"id": f"e{i}", "n": f"Creature {i + 1}", "d": "Placeholder description of a creature of the wilds.", "notes": "Placeholder notes." if kills >= need else "", "i": small, "p": small, "k": kills, "r": need})
say("PAGE", {"tab": "journal", "list": beasts, "complete": sum(b["k"] >= b["r"] for b in beasts), "total": 230})

pathlib.Path(__file__).with_name("sample.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
print(len(lines), "lines, longest", max(map(len, lines)))
