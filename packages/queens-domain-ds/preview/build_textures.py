#!/usr/bin/env python3
"""Generates page/stone.png and page/moss.png: seamless textures in the style of the game's menu, made from noise only.

    python packages/queens-domain-ds/preview/build_textures.py      # needs Pillow
"""
import pathlib
import random
from PIL import Image

SIZE = 128
PAGE = pathlib.Path(__file__).resolve().parent.parent / "page"


def noise(rng, cells):
    """Smooth noise from 0 to 1 that repeats at the edges."""
    grid = [[rng.random() for _ in range(cells)] for _ in range(cells)]

    def at(x, y):
        fx, fy = x * cells / SIZE, y * cells / SIZE
        ix, iy = int(fx), int(fy)
        tx, ty = (t * t * (3 - 2 * t) for t in (fx - ix, fy - iy))
        a, b = grid[iy % cells], grid[(iy + 1) % cells]
        i, j = ix % cells, (ix + 1) % cells
        return (a[i] * (1 - tx) + a[j] * tx) * (1 - ty) + (b[i] * (1 - tx) + b[j] * tx) * ty
    return at


def octaves(rng, *cells):
    layers = [noise(rng, c) for c in cells]
    weights = [0.6 ** i for i in range(len(cells))]
    return lambda x, y: sum(w * n(x, y) for w, n in zip(weights, layers)) / sum(weights)


def mix(a, b, t):
    t = max(0.0, min(1.0, t))
    return tuple(p + (q - p) * t for p, q in zip(a, b))


def paint(name, pixel):
    image = Image.new("RGB", (SIZE, SIZE))
    image.putdata([tuple(max(0, min(255, round(c))) for c in pixel(x, y)) for y in range(SIZE) for x in range(SIZE)])
    image.quantize(48, dither=Image.Dither.NONE).save(PAGE / name, optimize=True)


def stone():
    rng = random.Random(7)
    tone, blot, rust = octaves(rng, 6, 13, 29, 64), octaves(rng, 9, 21, 47), octaves(rng, 5, 17, 40)

    def pixel(x, y):
        color = mix((78, 112, 113), (150, 176, 166), (tone(x, y) - 0.33) * 2.6)
        color = mix(color, (112, 104, 92), (rust(x, y) - 0.55) * 4)
        color = mix(color, (48, 68, 70), (blot(x, y) - 0.55) * 7)
        grain = rng.uniform(-9, 9)
        return tuple(c + grain for c in color)
    return pixel


def moss():
    rng = random.Random(11)
    tone, green, grey = octaves(rng, 6, 15, 33, 64), octaves(rng, 5, 12, 31), octaves(rng, 7, 19, 43)
    height, width = 32, 64

    def pixel(x, y):
        color = mix((20, 19, 12), (38, 35, 24), (tone(x, y) - 0.3) * 2.4)
        color = mix(color, (56, 55, 50), (grey(x, y) - 0.55) * 4.5)
        color = mix(color, (36, 45, 17), (green(x, y) - 0.5) * 5)
        row = y // height
        if y % height < 2 or (x + row * width // 2) % width < 2:  # joints between the bricks
            color = mix(color, (12, 12, 8), 0.6)
        grain = rng.uniform(-4, 4)
        return tuple(c + grain for c in color)
    return pixel


if __name__ == "__main__":
    paint("stone.png", stone())
    paint("moss.png", moss())
