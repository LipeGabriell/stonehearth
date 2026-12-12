"""
Tree previews for judging variants: every variant of one kind and size side by side, each seen
isometric, from above and from the side, at one scale, a villager (3 blocks) for scale.

    python tree_sheet.py oak large out.png
    python tree_sheet.py all out_dir          (one sheet per kind and size)
"""
import os
import sys

from PIL import Image, ImageDraw, ImageFont

import voxlib
import preview
import tree_views
import flora

BG = tree_views.BG
FONT = ImageFont.truetype("C:/Windows/Fonts/segoeuib.ttf", 16)


def _rgb(index, shade=1.0):
    h = voxlib.COLORS[index]
    return tuple(int(int(h[i:i + 2], 16) * shade) for i in (0, 2, 4))


def top_view(cells, s, span):
    """From straight above: each column's top voxel, darker the lower it is."""
    W = (2 * span + 3) * s
    img = Image.new("RGB", (W, W), BG)
    d = ImageDraw.Draw(img)
    tops = {}
    for (x, y, z), c in cells.items():
        if c == voxlib.PIVOT:
            continue
        if (x, z) not in tops or y > tops[(x, z)][0]:
            tops[(x, z)] = (y, c)
    if not tops:
        return img
    hi = max(y for y, _ in tops.values())
    for (x, z), (y, c) in tops.items():
        shade = 0.6 + 0.4 * (y / max(1, hi))
        px, pz = (x + span + 1) * s, (z + span + 1) * s
        d.rectangle([px, pz, px + s - 1, pz + s - 1], fill=_rgb(c, shade))
    return img


def cells_of(plan, fruit_colour=None):
    m = plan.model("x")
    if fruit_colour:
        col = voxlib.INDEX[fruit_colour]
        for b in plan.boxes:
            if b[0] == flora.FRUIT:
                m.v[(b[2], b[3], b[4])] = col
    return m.v


def sheet(kind, size, path, s=9):
    name, sizes, plan = next(k for k in flora.KINDS if k[0] == kind)
    fruit = {"apple": "APPLE_RED", "orange": "ORANGE_FRUIT"}.get(kind)
    models = [cells_of(plan(size, v), fruit) for v in range(flora.VARIANTS)]
    span = max(max(abs(x), abs(z)) for c in models for (x, y, z) in c) + 1
    yhi = max(y for c in models for (x, y, z) in c) + 1
    villager = {(0, y, 0): voxlib.INDEX["TERRACOTTA" if y < 2 else "CREAM"] for y in range(3)}
    cols = []
    for c in models:
        with_v = dict(c)
        for (x, y, z), col in villager.items():
            with_v[(x + span + 2, y, z)] = col
        iso = preview.render(with_v, s, bg=BG)
        top = top_view(c, max(4, s // 2), span)
        side = tree_views.straight(tree_views.turned(c, "lado"), max(4, s // 2), (-span - 1, 0), (span + 2, yhi))
        cols.append((iso, top, side))
    cw = max(max(i.width for i in col) for col in cols) + 16
    rh = [max(col[r].height for col in cols) for r in range(3)]
    W = 100 + cw * len(cols)
    H = sum(rh) + 3 * 20 + 40
    out = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(out)
    d.text((10, 8), f"{kind} {size} - {len(cols)} variantes", fill=(75, 59, 44), font=FONT)
    y = 36
    for r, label in enumerate(("isométrica", "de cima", "de lado")):
        d.text((10, y + rh[r] // 2), label, fill=(110, 90, 70), font=FONT)
        for k, col in enumerate(cols):
            img = col[r]
            out.paste(img, (100 + k * cw + (cw - img.width) // 2, y + rh[r] - img.height))
        y += rh[r] + 20
    out.save(path)
    return out.size


if __name__ == "__main__":
    if sys.argv[1] == "all":
        os.makedirs(sys.argv[2], exist_ok=True)
        for name, sizes, plan in flora.KINDS:
            for size in sizes:
                print(name, size, sheet(name, size, os.path.join(sys.argv[2], f"{name}-{size}.png")))
    else:
        print(sheet(sys.argv[1], sys.argv[2], sys.argv[3]))
