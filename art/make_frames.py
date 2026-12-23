#!/usr/bin/env python3
"""Draws the page's pixel frames into page/ui/ as nine-slice PNGs, original work in the manner of the game's menus:
double bone-and-iron lines with a stud in each corner, green title bars, chunky buttons. One image pixel is one page pixel."""
import pathlib
from PIL import Image

OUT = pathlib.Path(__file__).resolve().parents[1] / "packages/megabonk-ds/page/ui"
OUT.mkdir(parents=True, exist_ok=True)
h = lambda s, a=255: tuple(int(s[i:i + 2], 16) for i in (0, 2, 4)) + (a,)
PAL = {".": (0, 0, 0, 0), "k": h("0c0c0c"), "w": h("eceadb"), "l": h("a79f92"), "d": h("645552"), "s": h("463c39")}


def nine(name, art, line, size, fill):
    """art: the top-left corner, mirrored to the others. line: letters from the edge inwards; the top edge is lit."""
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
                if c == "l" and y < x and j < size // 2:
                    c = "w"
            if c != " ":
                im.putpixel((i, j), PAL[c])
    im.save(OUT / name)


STUD = ["kkkkkkkkk", "kwwwwwlkk", "kwlkklldk", "kwkllkkdk", "kwkldkldk", "kllkklddk", "kllkldkk ", "kkddddk  ", "kkkkkk   "]
nine("panel.png", STUD, "klkdk", 21, h("232423"))
nine("title.png", STUD, "klkdk", 21, h("2a493d"))
SMALL = ["kkkkkk", "kwwlkk", "kwkkdk", "klkldk", "kkddk ", "kkkk  "]
nine("slot.png", SMALL, "klkk", 15, h("1c1c1c"))
nine("slot-on.png", SMALL, "klkk", 15, h("3f7288"))
nine("frame.png", STUD, "klkdk", 21, (0, 0, 0, 0))


def button(name, top, face, low, deep):
    W, H = 15, 16
    im = Image.new("RGBA", (W, H), PAL["."])
    for x in range(W):
        for y in range(H):
            ex, ey = min(x, W - 1 - x), min(y, H - 1 - y)
            if ex + ey < 2:
                continue
            edge = ex == 0 or ey == 0 or ex + ey == 2
            c = PAL["k"] if edge else h(deep) if y > H - 4 and ex < 3 else h(low) if y > H - 5 else h(top) if y == 1 or (ex + ey == 3 and y < 4) else h(face)
            im.putpixel((x, y), c)
    im.save(OUT / name)


button("btn.png", "5a5a5a", "404040", "2a2a2a", "191919")
button("btn-on.png", "3f97e0", "2d7dbf", "1b5486", "123a5e")
print("frames drawn")
