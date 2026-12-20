"""
Quick isometric previews of voxel models (painter's algorithm, flat shaded), to judge the art
without opening Unity or an editor.
"""
from PIL import Image, ImageDraw

import voxlib
import villager

TOP, LEFT, RIGHT = 1.0, 0.82, 0.66


def _rgb(index, shade):
    h = voxlib.COLORS[index]
    return tuple(int(int(h[i:i + 2], 16) * shade) for i in (0, 2, 4))


def render(cells, scale=6, bg=(245, 236, 218)):
    """cells: {(x, y, z): palette index} in game axes; seen from front-right, above."""
    if not cells:
        return Image.new("RGB", (8, 8), bg)

    def proj(x, y, z):
        # View from +x +z (front right) looking down: screen x = x - z, screen y = -(y) + (x + z)/2.
        return ((x - z) * scale, (-y * 1.15 + (x + z) * 0.5) * scale)

    pts = [proj(*p) for p in cells]
    pad = 3 * scale
    minx = min(p[0] for p in pts) - pad
    maxx = max(p[0] for p in pts) + pad
    miny = min(p[1] for p in pts) - 2 * pad
    maxy = max(p[1] for p in pts) + 2 * pad
    img = Image.new("RGB", (int(maxx - minx), int(maxy - miny)), bg)
    d = ImageDraw.Draw(img)

    def o(p):
        return (p[0] - minx, p[1] - miny)

    for (x, y, z) in sorted(cells, key=lambda p: (p[0] + p[2], p[1])):
        col = cells[(x, y, z)]
        if col == voxlib.PIVOT:
            continue
        # The three visible faces of the cube: top (+y), right (+x), front (+z).
        t = [proj(x, y + 1, z), proj(x + 1, y + 1, z), proj(x + 1, y + 1, z + 1), proj(x, y + 1, z + 1)]
        r = [proj(x + 1, y, z), proj(x + 1, y + 1, z), proj(x + 1, y + 1, z + 1), proj(x + 1, y, z + 1)]
        f = [proj(x, y, z + 1), proj(x + 1, y, z + 1), proj(x + 1, y + 1, z + 1), proj(x, y + 1, z + 1)]
        if (x, y + 1, z) not in cells:
            d.polygon([o(p) for p in t], fill=_rgb(col, TOP))
        if (x + 1, y, z) not in cells:
            d.polygon([o(p) for p in r], fill=_rgb(col, RIGHT))
        if (x, y, z + 1) not in cells:
            d.polygon([o(p) for p in f], fill=_rgb(col, LEFT))
    return img


def sheet(models, path, per_row=6):
    images = [(m.name, render(m.v)) for m in models]
    w = max(i.width for _, i in images) + 10
    h = max(i.height for _, i in images) + 24
    rows = (len(images) + per_row - 1) // per_row
    out = Image.new("RGB", (w * per_row, h * rows), (245, 236, 218))
    d = ImageDraw.Draw(out)
    for k, (name, img) in enumerate(images):
        cx, cy = (k % per_row) * w, (k // per_row) * h
        out.paste(img, (cx + (w - img.width) // 2, cy + 4))
        d.text((cx + 6, cy + h - 18), name, fill=(75, 59, 44))
    out.save(path)


def _place(cells, model, offset):
    ox, oy, oz = offset
    for (x, y, z), col in model.v.items():
        cells[(x + ox, y + oy, z + oz)] = col


def animals_assembled(models, path):
    parts = {m.name: m for m in models}
    poses = []
    for name, hip, front, neck in (("wolf", 2, 5, 5), ("bear", 4, 6, 7)):
        m = voxlib.Model(name)
        _place(m.v, parts[name + "_body"], (0, 6, 0))
        _place(m.v, parts[name + "_head"], (0, 6 + neck, front + 2))
        _place(m.v, parts[name + "_tail"], (0, 5 + neck, -front - 2))
        for side in (-hip, hip):
            for z in (-front, front):
                _place(m.v, parts[name + "_leg"], (side, 6, z))
        poses.append(m)
    for name in ("orc", "orc_captor_full"):
        m = voxlib.Model(name)
        _place(m.v, parts[name], (0, 0, 0))
        for side in (-1, 1):
            hand = parts["orc_hand"]
            _place(m.v, hand if side == 1 else hand.mirrored("left"), (9*side, 8, 1))
            _place(m.v, villager.boot(), (3*side, 1, 0))
        poses.append(m)
    sheet(poses, path, per_row=4)


def assembled(path):
    """A few villagers put together as the game does (standing, no animation)."""
    looks = [("worker", 0, None, False), ("farmer", 1, "farmer", False), ("woodcutter", 3, "woodcutter", True),
             ("cook", 2, "cook", False), ("miner", 4, "miner", True), ("trader", 1, "trader", False),
             ("carpenter", 0, "carpenter", False)]
    images = []
    for outfit, style, hat, beard in looks:
        cells = {}
        _place(cells, villager.boot(), (3, 1, 0))
        _place(cells, villager.boot().mirrored("l"), (-3, 1, 0))
        _place(cells, villager.torso(outfit), (0, 5, 0))
        _place(cells, villager.hand(), (9, 8, 1))
        _place(cells, villager.hand().mirrored("l"), (-9, 8, 1))
        _place(cells, villager.head(closed=outfit == "cook"), (0, 15, 0))
        _place(cells, villager.hair(style, hatted=hat is not None), (0, 15, 0))
        if beard:
            _place(cells, villager.beard(), (0, 15, 0))
        if hat:
            _place(cells, villager.hat(hat), (0, 15, 0))
        images.append(render(cells, scale=7))
    w = sum(i.width for i in images) + 20 * len(images)
    h = max(i.height for i in images) + 20
    out = Image.new("RGB", (w, h), (245, 236, 218))
    x = 10
    for img in images:
        out.paste(img, (x, h - img.height - 10))
        x += img.width + 20
    out.save(path)
