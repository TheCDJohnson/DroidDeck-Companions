#!/usr/bin/env python3
"""Writes both packages' preview/sample.txt. Places, items, icons and rooms are made up and drawn here, and the letters are
from Lora (SIL Open Font License); on a device the mods send the running game's own."""
import base64, io, json, math, pathlib, random, sys, zlib
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import distance_transform_edt as edt
ROOT = pathlib.Path(__file__).resolve().parents[1]
LORA = sys.argv[1] if len(sys.argv) > 1 else "/usr/share/fonts/truetype/google-fonts/Lora-Variable.ttf"

def font(send, id, caps):
    em, over, out, table = 44, 8, b"", []
    f = ImageFont.truetype(LORA, em * over); up, down = (v / over for v in f.getmetrics())
    for ch in map(chr, [*range(32, 127), 0xD7, 0xE9, 0x2019, 0x2014]):
        src = ch.upper() if caps else ch
        l, t, r, b = f.getbbox(src, anchor="ls"); adv = f.getlength(src) / over + (2 if caps else 0)
        if ch == " " or r <= l: table.append([ord(ch), 0, 0, 0, 0, round(adv, 2)]); continue
        x0, y0 = math.floor(l / over) - 2, math.floor(t / over) - 2; w, h = math.ceil(r / over) + 2 - x0, math.ceil(b / over) + 2 - y0
        im = Image.new("L", (w * over, h * over)); ImageDraw.Draw(im).text((-x0 * over, -y0 * over), src, 255, f, anchor="ls")
        a = np.asarray(im) > 127; d = (edt(a) - edt(~a)) / over
        field = np.clip(127.5 + d[over // 2::over, over // 2::over] * 32, 0, 255).astype(np.uint8)
        table.append([ord(ch), w, h, x0, -y0, round(adv, 2)]); out += field.tobytes()
    data = base64.b64encode(zlib.compress(out, 9)).decode(); size = 48000; n = math.ceil(len(data) / size)
    for i in range(n):
        m = dict(id=id, part=i, of=n, data=data[i * size:(i + 1) * size])
        if i == 0: m["head"] = dict(name="Lora", em=em, up=up, down=-down, glyphs=table)
        send("FONT", m)

def pic(send, id, im):
    o = io.BytesIO(); im.save(o, "PNG"); send("PIC", dict(id=id, part=0, of=1, data=base64.b64encode(o.getvalue()).decode())); return id

def icon(send, id, tone):
    r, s = random.Random(id), 192; im = Image.new("RGBA", (s, s)); d = ImageDraw.Draw(im); n = r.choice([3, 4, 5, 6, 8]); turn = r.random() * 6
    ring = lambda k, wob: [(96 + math.cos(turn + i * math.pi / n) * (k if i % 2 else k * wob) * 80, 96 + math.sin(turn + i * math.pi / n) * (k if i % 2 else k * wob) * 80) for i in range(2 * n)]
    d.polygon(ring(1, r.uniform(.5, .9)), tone, (15, 15, 22), 7); d.ellipse((66, 66, 126, 126), tuple(c // 3 for c in tone), (15, 15, 22), 5)
    return pic(send, id, im.resize((96, 96), Image.LANCZOS))

def rooms(send, seed, areas):
    r, out, names, pins = random.Random(seed), [], [], []
    for a, (name, tone, cx, cy, count) in enumerate(areas):
        x, y = cx, cy
        for i in range(count):
            w, h = r.uniform(.5, 1.5), r.uniform(.35, .9); W, H = int(w * 90), int(h * 90); im = Image.new("RGBA", (W * 2, H * 2)); d = ImageDraw.Draw(im)
            edge = [(8 + r.uniform(0, 14) + t * (2 * W - 30), 8 + r.uniform(0, 14)) for t in np.linspace(0, 1, 7)] + [(2 * W - 8 - r.uniform(0, 14), 8 + t * (2 * H - 24)) for t in (.3, .7)] + [(8 + r.uniform(0, 14) + t * (2 * W - 30), 2 * H - 8 - r.uniform(0, 14)) for t in np.linspace(1, 0, 7)]
            d.polygon(edge, (225, 225, 230, 90)); d.line(edge + edge[:1], (255, 255, 255, 255), 5, "curve")
            out.append(dict(i=pic(send, f"room{a}-{i}", im.resize((W, H), Image.LANCZOS)), s=f"{name}_{i}", x=round(x, 2), y=round(y, 2), w=round(w, 2), h=round(h, 2), c=tone))
            if i % 4 == 1: pins.append(dict(i="pin", k="bench", x=round(x, 2), y=round(y, 2), w=.3, h=.3, c="#ffffff"))
            if r.random() < .6: x += (w + .55) * r.choice([1, 1, -1])
            else: y += (h + .4) * r.choice([1, -1])
        names.append(dict(t=name, x=cx, y=round(cy + 1.1, 2), s=.42, c=tone))
    icon(send, "pin", (235, 225, 190))
    return dict(save="1", rooms=out, pins=pins, names=names)

def write(pkg, build):
    lines = []; build(lambda t, d: lines.append(t + "\t" + json.dumps(d, separators=(",", ":"), ensure_ascii=False)))
    (ROOT / "packages" / pkg / "preview/sample.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")

TEXT = "Sample text for the preview. On a device the game's own words appear here."
def hollow(send):
    font(send, "title", True); font(send, "body", False)
    send("STATE", dict(on=True, zone="Lantern Moor", hp=5, maxHp=7, blue=2, power=66, maxPower=99, money=1284, bench=True, menu=False, compass=True, hasMap=True))
    m = rooms(send, 4, [("Lantern Moor", "#9fc7ff", 0, 0, 11), ("Old Cisterns", "#8fe0c4", -4, -4, 9), ("Ash Stair", "#ffb79a", 5, -3.4, 8)]); send("MAP", m)
    send("ME", dict(on=True, s=m["rooms"][5]["s"], x=m["rooms"][5]["x"] + .1, y=m["rooms"][5]["y"]))
    names = ["Tin Compass", "Heavy Knot", "Quiet Bell", "Glass Seed", "Ember Coil", "Moth Lamp", "Salt Ring", "Split Reed", "Long Thread", "Cold Iron", "Moon Shard", "Rust Key"]
    items = [dict(id=i + 1, open="Charms", n=n, d=TEXT, i=icon(send, "c%d" % i, tuple(random.Random(n).randint(110, 235) for _ in range(3))), cost=1 + i % 3, on=[1, 0, 2, 3, 0, 4, 0, 0, 0, 0, 0, 0][i]) for i, n in enumerate(names)]
    send("GEAR", dict(weapon=dict(id="nail", open="Inv", n="Sharpened Pin", d=TEXT, i=icon(send, "w", (210, 220, 235)), note="13 damage"), items=items, slots=8, used=7, over=False, canOpen=True))

def silk(send):
    font(send, "title", True); font(send, "body", False)
    send("STATE", dict(on=True, zone="Copper Orchard", hp=1, maxHp=6, blue=0, power=7, maxPower=12, money=412, shards=230, bench=False, menu=False, compass=True, hasMap=True))
    m = rooms(send, 9, [("Copper Orchard", "#ffcf8a", 0, 0, 12), ("Weir Gate", "#a9d0ff", 5, 3, 8), ("Hollow Choir", "#ff9fa6", -4.6, 3.4, 9)]); send("MAP", m)
    send("ME", dict(on=True, s=m["rooms"][4]["s"], x=m["rooms"][4]["x"], y=m["rooms"][4]["y"]))
    im = Image.new("RGBA", (600, 600)); d = ImageDraw.Draw(im)
    for k in range(3): d.ellipse((40 + 70 * k, 40 + 70 * k, 560 - 70 * k, 560 - 70 * k), outline=(235, 220, 200, 200 - 50 * k), width=8)
    pic(send, "crest", im.resize((300, 300), Image.LANCZOS))
    tone = dict(red=(224, 110, 100), blue=(120, 160, 226), yellow=(230, 200, 110), skill=(205, 200, 215))
    def tool(n, t, **o): return dict(id=n, open="Tools", n=n, d=TEXT, i=icon(send, n, tone[t]), type=t, **o)
    slots = [dict(tool("Bent Needle", "red", left=8, max=12), slot="red", x=0, y=1.9), dict(tool("Spring Trap", "red", left=0, max=6), slot="red", x=0, y=-1.9), dict(tool("Thread Storm", "skill"), slot="skill", x=0, y=0),
        dict(tool("Felt Charm", "blue"), slot="blue", x=-1.7, y=.9), dict(open="Tools", type="blue", slot="blue", x=1.7, y=.9), dict(tool("Tin Compass", "yellow"), slot="yellow", x=-1.7, y=-.9), dict(open="Tools", type="yellow", slot="yellow", locked=True, x=1.7, y=-.9), dict(tool("Magnet Bead", "yellow"), slot="yellow")]
    items = [tool(n, t) for n, t in [("Fan Blade", "red"), ("Glue Pot", "red"), ("Bee Wax", "blue"), ("Mended Cloak", "blue"), ("Loose Button", "blue"), ("Coin Sieve", "yellow"), ("Climbing Hook", "yellow"), ("Piercing Note", "skill")]]
    send("GEAR", dict(weapon=dict(id="needle", open="Inv", n="Honed Spindle", d=TEXT, i=icon(send, "w", (235, 220, 200)), note="9 damage"), slots=slots, items=items,
        crest=dict(id="ring", open="Tools", n="Ring Crest", d=TEXT, i="crest", w=5.2, h=5.2), colors={k: "#%02x%02x%02x" % v for k, v in tone.items()}, canOpen=True))

write("hollow-knight-ds", hollow); write("silksong-ds", silk)
