"""
Icons and look-sheets of the voxel art, in the manner of the Stonehearth icons: the model seen
from the front-right and a little above, lit from the upper left, with a soft dark outline
around its silhouette on a transparent square. Tools and weapons stand upright (the handle
down, the head up, leaning a little), so the head reads first.

The renderer takes parts with their own rotation and place, so a tool can be posed at any angle
(not only the voxel grid's quarter turns): faces are flat-shaded by their direction to the light,
darkened a little where other voxels close them in (ambient occlusion), drawn far to near and
supersampled for smooth edges.

    python Tools/voxart/icons.py OUT_DIR        # every icon of the recipes wiki
"""
import math
import os
import sys

from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import voxlib  # noqa: E402

# ---------------------------------------------------------------------------- maths


def rot_x(deg):
    a = math.radians(deg)
    c, s = math.cos(a), math.sin(a)
    return ((1, 0, 0), (0, c, -s), (0, s, c))


def rot_y(deg):
    a = math.radians(deg)
    c, s = math.cos(a), math.sin(a)
    return ((c, 0, s), (0, 1, 0), (-s, 0, c))


def rot_z(deg):
    a = math.radians(deg)
    c, s = math.cos(a), math.sin(a)
    return ((c, -s, 0), (s, c, 0), (0, 0, 1))


def mul(a, b):
    return tuple(tuple(sum(a[i][k] * b[k][j] for k in range(3)) for j in range(3)) for i in range(3))


def apply(m, v):
    return (m[0][0] * v[0] + m[0][1] * v[1] + m[0][2] * v[2],
            m[1][0] * v[0] + m[1][1] * v[1] + m[1][2] * v[2],
            m[2][0] * v[0] + m[2][1] * v[1] + m[2][2] * v[2])


IDENTITY = ((1, 0, 0), (0, 1, 0), (0, 0, 1))

AXES = {"x": (1, 0, 0), "-x": (-1, 0, 0), "y": (0, 1, 0), "-y": (0, -1, 0), "z": (0, 0, 1), "-z": (0, 0, -1)}


def frame(right, up):
    """The rotation that turns the model's `right` axis to the world's x and its `up` axis to y
    (axes as "x", "-z", ...): the third follows, so it is a turn and never a mirror."""
    r, u = AXES[right], AXES[up]
    f = (r[1] * u[2] - r[2] * u[1], r[2] * u[0] - r[0] * u[2], r[0] * u[1] - r[1] * u[0])
    # Rows are the world axes expressed in the model: world = M * model.
    return (r, u, f)


# ---------------------------------------------------------------------------- rendering

# The six faces of a voxel: outward normal and corners (as offsets from its low corner).
FACES = [
    ((1, 0, 0), ((1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1))),
    ((-1, 0, 0), ((0, 0, 0), (0, 0, 1), (0, 1, 1), (0, 1, 0))),
    ((0, 1, 0), ((0, 1, 0), (0, 1, 1), (1, 1, 1), (1, 1, 0))),
    ((0, -1, 0), ((0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1))),
    ((0, 0, 1), ((0, 0, 1), (1, 0, 1), (1, 1, 1), (0, 1, 1))),
    ((0, 0, -1), ((0, 0, 0), (0, 1, 0), (1, 1, 0), (1, 0, 0))),
]

# Towards the light, in view space (x right, y up, z towards the eye): from the upper left.
LIGHT = (-0.42, 0.80, 0.42)
_ln = math.sqrt(sum(c * c for c in LIGHT))
LIGHT = tuple(c / _ln for c in LIGHT)


def _rgb(index):
    h = voxlib.COLORS[index]
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def _occlusion(cells, p, n):
    """How closed in a face is: voxels beside the cell in front of it (0..4)."""
    x, y, z = p[0] + n[0], p[1] + n[1], p[2] + n[2]
    count = 0
    for t in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)):
        if t[0] * n[0] + t[1] * n[1] + t[2] * n[2] != 0:
            continue
        if (x + t[0], y + t[1], z + t[2]) in cells:
            count += 1
    return count


def faces_of(parts, view):
    """Every visible face of the parts as (depth, 2D points, colour).
    parts: [(cells, rotation, offset)], cells {(x, y, z): palette index} about the pivot voxel."""
    out = []
    for cells, rot, off in parts:
        m = mul(view, rot)
        o = apply(view, off)
        for p, col in cells.items():
            if col == voxlib.PIVOT:
                continue
            base = _rgb(col)
            for n, corners in FACES:
                if (p[0] + n[0], p[1] + n[1], p[2] + n[2]) in cells:
                    continue
                nv = apply(m, n)
                if nv[2] <= 1e-6:
                    continue
                pts = []
                depth = 0.0
                for c in corners:
                    w = apply(m, (p[0] + c[0] - 0.5, p[1] + c[1] - 0.5, p[2] + c[2] - 0.5))
                    w = (w[0] + o[0], w[1] + o[1], w[2] + o[2])
                    pts.append((w[0], -w[1]))
                    depth += w[2]
                lit = max(0.0, nv[0] * LIGHT[0] + nv[1] * LIGHT[1] + nv[2] * LIGHT[2])
                shade = 0.66 + 0.40 * lit
                shade *= 1.0 - 0.07 * _occlusion(cells, p, n)
                colour = tuple(min(255, int(ch * shade)) for ch in base)
                out.append((depth / 4.0, pts, colour))
    out.sort(key=lambda f: f[0])
    return out


def render(parts, view, size=128, margin=0.1, supersample=4, scale=None, bg=None):
    """The parts drawn in a square image of `size` pixels (fit to it unless `scale`, pixels per
    voxel, is given), transparent unless `bg` is an RGB colour."""
    faces = faces_of(parts, view)
    if not faces:
        return Image.new("RGBA", (size, size), (0, 0, 0, 0))
    xs = [p[0] for f in faces for p in f[1]]
    ys = [p[1] for f in faces for p in f[1]]
    w, h = max(xs) - min(xs), max(ys) - min(ys)
    if scale is None:
        scale = size * (1 - 2 * margin) / max(w, h, 1e-6)
    S = supersample
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    img = Image.new("RGBA", (size * S, size * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    half = size * S / 2
    for _, pts, colour in faces:
        d.polygon([((x - cx) * scale * S + half, (y - cy) * scale * S + half) for x, y in pts], fill=colour + (255,))
    img = img.resize((size, size), Image.LANCZOS)
    if bg is not None:
        back = Image.new("RGBA", img.size, bg + (255,))
        back.alpha_composite(img)
        return back
    return img


def outlined(img, radius=None, colour=(52, 38, 30), opacity=0.55):
    """A soft dark rim around the silhouette, as on the game's icons."""
    radius = radius or max(1, round(img.width / 48))
    alpha = img.getchannel("A").point(lambda a: 255 if a > 40 else 0)
    grown = alpha.filter(ImageFilter.MaxFilter(2 * radius + 1)).filter(ImageFilter.GaussianBlur(0.6))
    rim = Image.new("RGBA", img.size, colour + (0,))
    rim.putalpha(grown.point(lambda a: int(a * opacity)))
    rim.alpha_composite(img)
    return rim


# ---------------------------------------------------------------------------- views

# The usual view: from the front-right (+x +z) and above.
YAW, PITCH = -38.0, 28.0


def world_view(yaw=YAW, pitch=PITCH):
    return mul(rot_x(pitch), rot_y(yaw))


def item_parts(model):
    return [(model.v, IDENTITY, (0, 0, 0))]


def upright_parts(model, right="y", up="z", lean=-18.0, turn=0.0, tip=0.0):
    """A tool stood on its handle: its `up` axis (the handle, towards the head) up and its
    `right` axis (where the head reaches) across the picture, leaning `lean` degrees, turned
    `turn` degrees about the upright so its side shows and tipped `tip` degrees towards the eye
    (a blade square to the handle, like the hoe's, then shows its face)."""
    rot = mul(rot_x(tip), mul(rot_y(turn), mul(rot_z(lean), frame(right, up))))
    return [(model.v, rot, (0, 0, 0))]


def icon(model, upright=None, size=128):
    """The icon of a model: upright (a dict of upright_parts' arguments) for tools and weapons."""
    if upright is not None:
        parts = upright_parts(model, **upright)
        view = mul(rot_x(16.0), rot_y(-24.0))
    else:
        parts = item_parts(model)
        view = world_view()
    return outlined(render(parts, view, size=size, margin=0.09))


def sheet(images, labels, path, per_row=6, cell=None, bg=(245, 236, 218)):
    from PIL import ImageFont  # noqa: F401
    cell = cell or max(i.width for i in images)
    rows = (len(images) + per_row - 1) // per_row
    out = Image.new("RGBA", (cell * per_row, (cell + 18) * rows), bg + (255,))
    d = ImageDraw.Draw(out)
    for k, (img, label) in enumerate(zip(images, labels)):
        x, y = (k % per_row) * cell, (k // per_row) * (cell + 18)
        out.alpha_composite(img, (x + (cell - img.width) // 2, y))
        d.text((x + 4, y + cell + 2), label, fill=(75, 59, 44))
    out.save(path)
    return out


# ---------------------------------------------------------------------------- the recipes wiki

# How each tool stands in its icon (upright_parts' arguments): the handle up the picture, the
# head's broad face to the eye, reaching left (the heads sit on the tool's +y, the side that is
# up at the end of the stroke). The bow stands on its length (y), the ladle shows its bowl.
TOOL_POSE = {
    "bow": dict(right="z", up="y", lean=-12.0),
    "ladle": dict(right="-x", up="z"),
    "hoe": dict(right="-y", up="z", turn=25.0, tip=25.0),
}

# Wiki item id -> the villager's tool kind and its metal (None: the tool's own).
TOOL_ICONS = {
    "Axe": ("axe", None), "Pickaxe": ("pickaxe", None), "Hoe": ("hoe", None), "Saw": ("saw", None),
    "Ladle": ("ladle", None), "IronAxe": ("axe", "IRON"), "IronPickaxe": ("pickaxe", "IRON"),
    "Sword": ("sword", None), "Hammer": ("hammer", None), "Chisel": ("chisel", None),
    "FishingRod": ("rod", None), "Crook": ("crook", None), "Snare": ("snare", None), "Bow": ("bow", None),
    "Spindle": ("spindle", None), "Spatula": ("spatula", None), "Smoker": ("smoker", None),
}

# Wiki ids drawn from furniture (one model, or several drawn together).
FURNITURE_ICONS = {
    "Workbench": ["workbench"], "Oven": ["oven"], "Bed": ["bed", "bed_pillow"],
    "Table": ["table"], "Chair": ["chair"], "Chest": ["chest", "chest_lid"], "Crate": ["crate"],
    "Strongbox": ["strongbox", "strongbox_lid"], "Rug": ["rug"], "FlowerPot": ["flowerpot"], "Lamp": ["lamp"],
    "MarketStall": ["stall"], "Forge": ["forge"], "Anvil": ["anvil"], "MasonBench": ["masonbench"],
    "TrainingDummy": ["dummy"], "ApprenticeBench": ["apprenticebench"], "VillageHearth": ["villagehearth"],
    "Shrine": ["shrine"], "LampPost": ["lamppost"], "Beehive": ["beehive"], "Gate": ["gate"],
    "Watchtower": ["watchtower"], "Trap": ["trap"], "TrophyStand": ["trophystand"], "Statue": ["statue"],
    "Fountain": ["fountain"], "Loom": ["loom"], "Kiln": ["kiln"], "Vase": ["vase_big"],
    "ClothBanner": ["clothbanner"], "Smelter": ["smelter"],
}

# Wiki ids drawn from the world's machines and props: (model, offset in voxels) drawn together,
# as the game puts them.
PART_ICONS = {
    "Shaft": [("shaft", (0, 0, 0))], "VerticalShaft": [("vshaft", (0, 0, 0))],
    "Gearbox": [("gearbox", (0, 0, 0)), ("gear_crown", (0, 0, 0)), ("gear_bearing", (0, 0, 0))],
    "HandCrank": [("crank_base", (0, 0, 0)), ("crank_arm", (0, 0, 0))],
    "WaterWheel": [("waterwheel", (0, 0, 0)), ("waterwheel_end_pos", (0, 0, 0)), ("waterwheel_end_neg", (0, 0, 0))],
    "Millstone": [("millstone", (0, 0, 0)), ("mill_crown", (0, 0, 0))],
    "Sawmill": [("sawmill", (0, 0, 0))],
    "ChainSprocket": [("shaft", (0, 0, 0)), ("chain_sprocket", (0, 0, 0))],
    "Fence": [("fence_j5", (0, 0, 0))],
    "Window": [("window_frame", (0, 0, 0))],
    "Door": [("door_jamb_left", (0, 0, 0)), ("door_jamb_right", (0, 0, 0)), ("door_beam", (0, 0, 0)),
             ("door_leaf", (-13, 0, 0)), ("door_leaf_r", (12, 0, 0))],
}

# Items that stand up in their icon although they lie on the ground.
ITEM_POSE = {"Shield": dict(right="-x", up="z", lean=-8.0)}


def _models_by_name():
    """(items, furniture): the models of each group by name (a name can be in both)."""
    import animals
    import things
    groups = dict(things.groups())
    items = {m.name: m for m in groups["items"]}
    for _, models in animals.groups():
        for m in models:
            items.setdefault(m.name, m)
    furniture = {m.name: m for m in groups["furniture"]}   # with the furniture's iron
    return items, furniture


def wiki_icons(out_dir, item_ids, part_ids, size=128):
    """Write <Id>.png for items and part-<Id>.png for placed parts."""
    import villager
    os.makedirs(out_dir, exist_ok=True)
    items, furniture = _models_by_name()
    written = []
    for item in item_ids:
        if item in TOOL_ICONS:
            kind, metal = TOOL_ICONS[item]
            head = villager.IRON_HEAD if metal == "IRON" else None
            img = icon(villager.tool(kind, metal=head), upright=TOOL_POSE.get(kind, dict(right="-y", up="z")), size=size)
        elif item in FURNITURE_ICONS:
            img = outlined(render([(furniture[n].v, IDENTITY, (0, 0, 0)) for n in FURNITURE_ICONS[item]],
                                  world_view(), size=size, margin=0.09))
        else:
            m = items[item.lower()]
            img = icon(m, upright=ITEM_POSE.get(item), size=size)
        path = os.path.join(out_dir, f"{item}.png")
        img.save(path)
        written.append(path)
    world_models = None
    for part in part_ids:
        if part in PART_ICONS:
            if world_models is None:
                import world
                world_models = {m.name: m for _, ms in world.groups() for m in ms}
                world_models.update(furniture)
            cells = [(world_models[n].v, IDENTITY, off) for n, off in PART_ICONS[part]]
        else:
            cells = [(furniture[n].v, IDENTITY, (0, 0, 0)) for n in FURNITURE_ICONS[part]]
        img = outlined(render(cells, world_view(), size=size, margin=0.09))
        path = os.path.join(out_dir, f"part-{part}.png")
        img.save(path)
        written.append(path)
    return written


def main():
    """python icons.py [WIKI_DIR]: the recipes wiki's icons from its data.json."""
    import json
    root = os.path.abspath(os.path.join(HERE, "..", ".."))
    wiki = sys.argv[1] if len(sys.argv) > 1 else os.path.join(root, "reports", "receitas")
    with open(os.path.join(wiki, "data.json"), encoding="utf-8") as f:
        data = json.load(f)
    items = [i["id"] for i in data["items"] if i.get("icon")]
    parts = [p["id"] for p in data["parts"] if p.get("icon")]
    written = wiki_icons(os.path.join(wiki, "icons"), items, parts)
    print(f"{len(written)} icons written to {os.path.join(wiki, 'icons')}")


if __name__ == "__main__":
    main()
