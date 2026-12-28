"""
Paints the blades of the meadow into the blue channel of GroundDetail.png: tufts seen from above, light tips over dark roots,
without a seam at the borders. Red and green (photo scans, see docs/ASSET_LICENSES.md) stay as they are.

    python tools/art/grass_blades.py Assets/GodOfAccidents/Resources/Textures/GroundDetail.png
"""
import math
import random
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

FINE = 4            # painted this much finer than it is stored
METRES = 4.0        # one tile on the ground; the shader has the same number
TUFTS = 19          # along one side

rng = random.Random(7)


def paint(size):
    n = size * FINE
    px = n / METRES
    img = Image.new('L', (n, n), 78)
    draw = ImageDraw.Draw(img)

    def shape(points, value):
        xs, ys = [p[0] for p in points], [p[1] for p in points]
        for ox in (-n, 0, n):
            for oy in (-n, 0, n):
                if max(xs) + ox > 0 and min(xs) + ox < n and max(ys) + oy > 0 and min(ys) + oy < n:
                    draw.polygon([(x + ox, y + oy) for x, y in points], fill=int(max(0, min(255, value))))

    def blade(x, y, angle, length, width, bend, root, tip):
        steps = 7
        line = []
        for i in range(steps + 1):
            u = i / steps
            a = angle + bend * u
            line.append((x, y, a, width * (1 - u) ** 0.7 * (0.55 + 0.45 * min(1, u * 4))))
            x += math.cos(a) * length / steps * px
            y += math.sin(a) * length / steps * px

        def edge(i, side, shift=0.0):
            bx, by, a, w = line[i]
            return (bx - math.sin(a) * w * side * px + shift, by + math.cos(a) * w * side * px + shift)

        # the shade it throws on what lies below, then the blade, one half of it in the light
        drop = 0.016 * px
        shape([edge(i, -1.15, drop) for i in range(steps + 1)] + [edge(i, 1.15, drop) for i in range(steps, -1, -1)], root * 0.62)
        for i in range(steps):
            u = (i + 0.6) / steps
            v = root + (tip - root) * u ** 0.8
            shape([edge(i, -1), edge(i + 1, -1), edge(i + 1, 0.1), edge(i, 0.1)], v * 1.05)
            shape([edge(i, 0.1), edge(i + 1, 0.1), edge(i + 1, 1), edge(i, 1)], v * 0.88)

    spots = [(i, j) for i in range(TUFTS) for j in range(TUFTS)]
    rng.shuffle(spots)
    step = METRES / TUFTS * px
    for i, j in spots:
        x, y = (i + rng.uniform(0.05, 0.95)) * step, (j + rng.uniform(0.05, 0.95)) * step
        size_, tone, spin = rng.uniform(0.75, 1.25), rng.uniform(-14, 14), rng.uniform(0, 6.283)
        count = rng.randint(9, 13)
        for b in range(count):                                  # the long ones lie lowest
            t = b / count
            a = spin + b * 2.399 + rng.uniform(-0.25, 0.25)
            blade(x + math.cos(a) * 0.012 * px, y + math.sin(a) * 0.012 * px, a, (0.34 - 0.17 * t) * size_ * rng.uniform(0.85, 1.1),
                  0.021 * size_, rng.uniform(-0.7, 0.7), 84 + tone + 14 * t, 168 + tone + 40 * t + rng.uniform(-12, 12))
    return img.resize((size, size), Image.LANCZOS)


def main(path):
    old = Image.open(path).convert('RGB')
    size = old.size[0]
    v = np.asarray(paint(size), dtype=np.float32) / 255
    # no large light and dark patches, which would show how often the tile repeats
    wide = Image.fromarray((np.tile(v, (3, 3)) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(size / 14))
    low = np.asarray(wide, dtype=np.float32)[size:2 * size, size:2 * size] / 255
    v = v - low * 0.85
    v = 0.5 + (v - v.mean()) / v.std() * 0.19
    blue = Image.fromarray((np.clip(v, 0, 1) * 255 + 0.5).astype(np.uint8))
    r, g, _ = old.split()
    Image.merge('RGB', (r, g, blue)).save(path, optimize=True)
    print('painted', path, size, 'mean %.3f' % np.clip(v, 0, 1).mean())


if __name__ == '__main__':
    main(sys.argv[1])
