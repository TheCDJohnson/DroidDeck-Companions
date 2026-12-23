#!/usr/bin/env python3
"""Rewrites sample.txt and sample-map.txt: a made-up run with made-up cards, enemies and drawn placeholder icons.

On a device the mod sends the game's own pictures, names and texts instead.
"""
import base64
import io
import json
import pathlib
import random

from PIL import Image, ImageDraw

HERE = pathlib.Path(__file__).resolve().parent
lines, S = [], 4


def send(topic, data):
    lines.append(topic + "\t" + json.dumps(data, separators=(",", ":")))


def pic(name, draw, w=48, h=48):
    big = Image.new("RGBA", (w * S, h * S))
    draw(ImageDraw.Draw(big), w * S, h * S)
    out = io.BytesIO()
    big.resize((w, h), Image.LANCZOS).save(out, "PNG")
    send("PIC", {"id": name, "part": 0, "of": 1, "data": base64.b64encode(out.getvalue()).decode()})
    return name


def shape(kind, fill, edge="#1b1510"):
    def draw(d, w, h):
        c, m, t = w // 2, w // 8, w // 16
        if kind == "disc": d.ellipse((m, m, w - m, h - m), fill, edge, t)
        if kind == "diamond": d.polygon([(c, m), (w - m, c), (c, h - m), (m, c)], fill, edge, t)
        if kind == "square": d.rounded_rectangle((m, m, w - m, h - m), w // 8, fill, edge, t)
        if kind == "tri": d.polygon([(c, m), (w - m, h - m), (m, h - m)], fill, edge, t)
        if kind == "flame": d.polygon([(c, m), (w - 2 * m, c), (w - 2 * m, h - 2 * m), (c, h - m), (2 * m, h - 2 * m), (2 * m, c)], fill, edge, t)
        if kind == "cards": [d.rounded_rectangle((m + i * m, 2 * m - i * t, w - 4 * m + i * m, h - 2 * m), t, fill, edge, t) for i in range(3)]
        if kind == "drop": d.polygon([(c, m), (w - 2 * m, c + m), (c, h - m), (2 * m, c + m)], fill, edge, t)
    return draw


def scene(a, b, seed):
    def draw(d, w, h):
        r = random.Random(seed)
        d.rectangle((0, 0, w, h), a)
        for _ in range(7):
            x, y, s = r.randrange(w), r.randrange(h), r.randrange(w // 8, w // 3)
            d.polygon([(x, y - s), (x + s, y + s // 2), (x - s // 2, y + s)], b)
    return draw


top = {k: pic("ui:" + k, shape(*v)) for k, v in {
    "hp": ("diamond", "#d8463a"), "gold": ("disc", "#efc851"), "floor": ("tri", "#a9b6b2"), "energy": ("disc", "#c9622a"), "draw": ("cards", "#7f9c8c"),
    "discard": ("cards", "#9c7f8c"), "exhaust": ("cards", "#6b6b78")}.items()}
for t, v in {"Monster": ("tri", "#c9573f"), "Elite": ("diamond", "#d98a2b"), "RestSite": ("flame", "#e2703a"), "Shop": ("disc", "#d9b23c"), "Treasure": ("square", "#c9a24a"),
             "Unknown": ("drop", "#6fae7b"), "Ancient": ("disc", "#8d7ad0"), "boss:SAMPLE": ("diamond", "#b03a4a")}.items():
    pic("map:" + t, shape(*v), *((96, 96) if "boss" in t else (48, 48)))


def power(name, a, kind, text, look):
    key = "power:" + name
    if key not in power.made:
        power.made.add(pic(key, shape(*look)))
    return {"id": name, "n": name, "a": a, "t": kind, "d": text, "i": key}


power.made = set()


def card(name, kind, cost, text, n=1, up=False, no=None):
    key, tone = "card:" + name, {"Attack": ("#5c2a24", "#b8604a"), "Skill": ("#20463d", "#5fae92"), "Power": ("#26395c", "#6f98d0"), "Status": ("#333", "#777")}[kind]
    if key not in card.made:
        card.made.add(pic(key, scene(*tone, name), 120, 90))
    c = {"id": name, "n": name + ("+" if up else ""), "t": kind, "r": "Common", "cost": cost, "d": text, "i": key}
    if n > 1: c["c"] = n
    if up: c["up"] = True
    if no: c["no"] = no
    return c


card.made = set()
B = "[gold]Block[/gold]"
jab = card("Lantern Jab", "Attack", "1", "Deal [blue]8[/blue] damage.")
brace = card("Brace", "Skill", "1", f"Gain [blue]5[/blue] {B}.")
arc = card("Wide Arc", "Attack", "2", "Deal [blue]11[/blue] damage to ALL enemies.", up=True)
oil = card("Spilled Oil", "Skill", "0", "Apply [blue]2[/blue] [gold]Brittle[/gold].")
vow = card("Long Vow", "Power", "3", "At the start of your turn, gain [blue]1[/blue] [gold]Vigil[/gold].", no="EnergyCostTooHigh")
grit = card("Grit", "Skill", "1", f"Gain [blue]7[/blue] {B}. Draw [blue]1[/blue] card.")
soot = card("Soot", "Status", "-1", "Unplayable.", no="HasUnplayableKeyword")
many = lambda c, n: dict(c, c=n)

vigil = power("Vigil", 2, "Buff", "Attacks deal [blue]2[/blue] additional damage.", ("tri", "#e8a13a"))
frayed = power("Frayed", 1, "Debuff", f"Gain [blue]25%[/blue] less {B} from cards for [blue]1[/blue] turn.", ("diamond", "#9b6fc0"))
brittle = power("Brittle", 2, "Debuff", "Takes [blue]50%[/blue] more attack damage for [blue]2[/blue] turns.", ("square", "#c05a7a"))
shell = power("Shell", 6, "Buff", f"At the end of its turn, gains [blue]6[/blue] {B}.", ("disc", "#5a9cc0"))
hit, guard = pic("intent:Attack", shape("tri", "#e5533d")), pic("intent:Defend", shape("square", "#5a9cc0"))
relics = [{"id": "r%d" % i, "n": n, "d": d, "i": pic("relic:%d" % i, shape(k, c)), **({"a": a} if a else {})} for i, (n, d, k, c, a) in enumerate([
    ("Brass Compass", "Start each fight with [blue]1[/blue] extra card.", "disc", "#c89a4a", None), ("Tally Stick", "Every [blue]10[/blue] attacks, gain [blue]1[/blue] energy.", "square", "#8a6a4a", 7)])]
potions = [{"id": "p", "n": "Cloudy Flask", "d": f"Gain [blue]12[/blue] {B}.", "i": pic("potion:p", shape("drop", "#5fb0c0"))}]

def journey(seed):
    r = random.Random(seed)
    rooms = {(3, 0): ["Ancient", set()], (3, 16): ["Boss", set()]}
    kinds = ["Monster"] * 5 + ["Unknown"] * 4 + ["Elite", "RestSite", "RestSite", "Shop"]
    for _ in range(6):
        before, c = (3, 0), r.randrange(7)
        for row in range(1, 16):
            t = "Monster" if row == 1 else "Treasure" if row == 8 else "RestSite" if row == 15 else r.choice([k for k in kinds if row > 4 or k in ("Monster", "Unknown", "Shop")])
            rooms.setdefault((c, row), [t, set()])
            rooms[before][1].add((c, row))
            before, c = (c, row), max(0, min(6, c + r.randrange(-1, 2)))
        rooms[before][1].add((3, 16))
    been, at = [[3, 0]], (3, 0)
    for _ in range(5):
        at = max(sorted(rooms[at][1]), key=lambda p: len(rooms[p][1]))
        been.append(list(at))
    return r, rooms, been, at


# The first seed that stops at a fork, so there is something to choose.
r, rooms, been, at = next(j for j in map(journey, range(99)) if len(j[1][j[3]][1]) > 2)
nodes = [{"c": c, "r": w, "t": t, "x": 200 + c * 150 + r.randrange(-22, 23) * (0 < w < 16), "y": 2300 - w * 140 + r.randrange(-18, 19), "ch": [list(p) for p in sorted(ch)],
          "i": "map:" + ("boss:SAMPLE" if t == "Boss" else t), **({"n": "The Placeholder"} if t == "Boss" else {})} for (c, w), (t, ch) in rooms.items()]
run = {"on": True, "name": "Sample", "hp": 31, "maxHp": 80, "gold": 157, "floor": 5, "act": 0, "slots": 3, "relics": relics, "potions": potions, "pics": top}
send("RUN", run)
send("DECK", {"count": 17, "cards": [many(jab, 5), many(brace, 5), arc, many(oil, 2), vow, many(grit, 3)]})
send("MAP", {"on": True, "act": 0, "nodes": nodes, "been": been, "next": [list(p) for p in sorted(rooms[at][1])], "bg": [], "paper": "#a39a78", "ink": "#5b553f", "walked": "#27221c"})
(HERE / "sample-map.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
foe = lambda n, hp, top, block, powers, intents: {"n": n, "hp": hp, "maxHp": top, "block": block, "powers": powers, "intents": intents}
send("COMBAT", {"on": True, "round": 3, "mine": True, "kind": "Monster", "hp": 31, "maxHp": 80, "block": 5, "energy": 2, "maxEnergy": 3, "incoming": 16, "powers": [vigil, frayed],
     "hand": [jab, brace, arc, oil, vow, grit, soot], "draw": [many(brace, 3), many(jab, 3), oil], "discard": [grit, jab, brace], "exhaust": [grit], "orbs": [], "slots": 0, "pets": [],
     "enemies": [foe("Moss Warden", 38, 52, 0, [brittle, shell], [{"t": "Attack", "dmg": 5, "hits": 2, "n": "Aggressive", "d": "Intends to attack for [blue]5[/blue] damage [blue]2[/blue] times.", "i": hit}]),
                 foe("Lamp Moth", 14, 21, 6, [], [{"t": "Attack", "dmg": 6, "n": "Aggressive", "d": "Intends to attack for [blue]6[/blue] damage.", "i": hit}, {"t": "Defend", "n": "Defensive", "d": f"Intends to gain {B}.", "i": guard}])]})
(HERE / "sample.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
