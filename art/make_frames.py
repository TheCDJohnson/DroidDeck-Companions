#!/usr/bin/env python3
"""Draws the page's pixel frames into page/ui/ as nine-slice PNGs. One image pixel is one pixel of the page's grid."""
import math, pathlib
from PIL import Image

OUT = pathlib.Path(__file__).resolve().parents[1] / "packages/ball-x-pit-ds/page/ui"
h = lambda s, a=255: tuple(int(s[i:i + 2], 16) for i in (0, 2, 4)) + (a,)
CLEAR = (0, 0, 0, 0)


def nine(name, corner, line, size, fill):
    """corner: rows of palette letters for the top-left; mirrored to the others. line: letters from the edge inwards."""
    pal, art = corner
    im = Image.new("RGBA", (size, size), fill)
    n = len(art)
    for i in range(size):
        for j in range(size):
            x, y = min(i, size - 1 - i), min(j, size - 1 - j)
            if x < n and y < n:
                c = art[y][x]
            else:
                d = min(x, y)
                c = line[d] if d < len(line) else " "
            if c != " ":
                im.putpixel((i, j), pal[c])
    im.save(OUT / name)


def panel(name, bright, dark, fill):
    pal = {".": CLEAR, "a": bright, "b": dark, "k": h("120c0e"), "s": h("120c0e", 150)}
    art = ["bbbb....", "bkkbaaaa", "bkkbkkak", "bbbbkkak", ".akkkkak", ".akkkkak", ".aaaaaak", ".akkkkkk"]
    nine(name, (pal, art), ".ak", 19, fill)


panel("panel.png", h("945631"), h("6b3b2a"), h("2d171a"))
panel("panel-on.png", h("d47849"), h("8f4a34"), h("432328"))


def tab(name, hi, mid, low, fill):
    pal = {".": CLEAR, "h": hi, "m": mid, "l": low, "k": h("140d10")}
    art = ["h.mm......", ".hlmm.....", "mlh.lmmmmm", "mm.hl.kkkk", ".mllmmlmmm", "..m.mkmkkk", "..mklmk   ", "..mkmk    ", "..mkmk    ", "..mkmk    "]
    nine(name, (pal, art), "..mkmk", 23, fill)


tab("tab.png", h("9a6a56"), h("70443a"), h("4a2d2c"), h("21161c"))
tab("tab-on.png", h("f3b27c"), h("b36c2a"), h("7a4423"), h("473237"))


def tile(name, line, knot, fill):
    pal = {".": CLEAR, "a": line, "b": knot, "k": h("0e090b")}
    art = ["bbbb", "bkkb", "bkkb", "bbbb"]
    nine(name, (pal, art), ".ak", 13, fill)


tile("tile.png", h("7c4726"), h("54301f"), h("190e11"))
tile("tile-own.png", h("ffb552"), h("d47849"), h("2a1512"))

# Screen frame: a double line whose corners end in a small wheel, with a leaf along each side.
pal = {".": CLEAR, "a": h("a5672c"), "b": h("6a3a24"), "k": h("0e090b")}
art = ["..aaaa..........", ".akkbka.aa......", "akbkkbkaabaa.a..", "akkaakkabkkaaaaa", "abkaakka.bb.....", "akkbkkba..b.bbbb",
       ".akkbka..b......", "..aaaa..b.......", ".aab...b........", ".abkbb..........", "..ak.b..........", "..ak............",
       "...a.b..........", "..aa.b..........", "...a.b..........", "...a.b.........."]
nine("frame.png", (pal, art), "...a.b", 35, CLEAR)

# Background: faint winding lines, like the relief behind the game's menus. Repeats every 96 pixels.
S = 96
im = Image.new("RGB", (S, S), h("1c1316")[:3])
t = 2 * math.pi / S
for y in range(S):
    for x in range(S):
        v = (math.sin(3 * t * x + 1.7 * math.sin(2 * t * y)) + math.sin(4 * t * y + 1.9 * math.sin(3 * t * x + 1))
             + .7 * math.sin(5 * t * (x + y) + math.sin(2 * t * (x - y))))
        if (v * 3.2) % 1 < .34:
            im.putpixel((x, y), h("22181c")[:3])
im.save(OUT / "bg.png")
print("frames drawn")
