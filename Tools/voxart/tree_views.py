"""
Comparable renders of test trees: front, side, back (a slightly raised straight-on view) and the
isometric view, same framing, light and scale for every tree. Usage: python tree_views.py out.png
"""
import sys

from PIL import Image, ImageDraw, ImageFont

import voxlib
import preview
import flora

FRONT, TOP = 0.84, 1.0
BG = (236, 232, 222)


def _rgb(index, shade):
    h = voxlib.COLORS[index]
    return tuple(int(int(h[i:i + 2], 16) * shade) for i in (0, 2, 4))


def turned(cells, view):
    """The cells turned so that the viewer stands at +z, looking down -z."""
    out = {}
    for (x, y, z), c in cells.items():
        if view == "frente":
            p = (x, y, z)
        elif view == "costas":
            p = (-x, y, -z)
        elif view == "lado":          # from +x
            p = (-z, y, x)
        else:
            p = (z, y, -x)
        out[p] = c
    return out


def straight(cells, s, lo, hi, depth=0.35):
    """Straight-on from +z, raised a little so the tops show. lo/hi: bounds to frame alike."""
    (x0, y0), (x1, y1) = lo, hi
    W = int((x1 - x0 + 2) * s + 2 * s)
    H = int((y1 - y0 + 2) * s + 8 * s)
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)

    def P(x, y, z):
        return ((x - x0 + 1) * s, H - 2 * s - (y - y0) * s - (-z) * depth * s)

    for (x, y, z) in sorted(cells, key=lambda p: (p[2], p[1])):
        c = cells[(x, y, z)]
        if c == voxlib.PIVOT:
            continue
        if (x, y + 1, z) not in cells:
            d.polygon([P(x, y + 1, z + 1), P(x + 1, y + 1, z + 1), P(x + 1, y + 1, z), P(x, y + 1, z)], fill=_rgb(c, TOP))
        if (x, y, z + 1) not in cells:
            d.polygon([P(x, y, z + 1), P(x + 1, y, z + 1), P(x + 1, y + 1, z + 1), P(x, y + 1, z + 1)], fill=_rgb(c, FRONT))
    return img


def sheet(models, labels, path, s=14):
    font = ImageFont.truetype("C:/Windows/Fonts/segoeuib.ttf", 18)
    views = ["frente", "lado", "costas"]
    span = 0
    ylo, yhi = 0, 0
    for m in models:
        for (x, y, z) in m.v:
            span = max(span, abs(x), abs(z))
            yhi = max(yhi, y)
    lo, hi = (-span - 1, ylo), (span + 2, yhi + 1)
    rows = []
    for m in models:
        row = [straight(turned(m.v, v), s, lo, hi) for v in views] + [preview.render(m.v, int(s * 0.75), bg=BG)]
        rows.append(row)
    cw = [max(r[i].width for r in rows) for i in range(4)]
    rh = [max(i.height for i in r) for r in rows]
    W = sum(cw) + 20 * 5 + 120
    H = sum(rh) + 40 * len(rows) + 30
    out = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(out)
    y = 30
    x = 120
    for i, name in enumerate(views + ["isométrica"]):
        d.text((x + cw[i] // 2 - 30, 4), name, fill=(75, 59, 44), font=font)
        x += cw[i] + 20
    for r, row in enumerate(rows):
        d.text((10, y + rh[r] // 2 - 10), labels[r], fill=(75, 59, 44), font=font)
        x = 120
        for i, img in enumerate(row):
            out.paste(img, (x + (cw[i] - img.width) // 2, y + rh[r] - img.height))
            x += cw[i] + 20
        y += rh[r] + 40
    out.save(path)
    return out.size


if __name__ == "__main__":
    ms = [flora.test_oak(k) for k in "abc"]
    print(sheet(ms, ["A · larga", "B · em níveis", "C · alta"], sys.argv[1]))
