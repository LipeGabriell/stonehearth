"""
Labelled preview of the machines, each assembled (fixed body plus turning parts at their
pivots), for judging the art:  python Tools/voxart/preview_machines.py OUT.png
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from PIL import Image, ImageDraw, ImageFont  # noqa: E402

import preview  # noqa: E402
import world  # noqa: E402


def merge(*parts):
    cells = {}
    for model, (ox, oy, oz) in parts:
        for (x, y, z), c in model.v.items():
            cells[(x + ox, y + oy, z + oz)] = c
    return cells


def turned(model, rot):
    """A model's voxels turned to face another side: rot is 'x+', 'x-', 'z+', 'z-', 'y+'."""
    out = {}
    for (x, y, z), c in model.v.items():
        p = {"x+": (x, y, z), "x-": (-x, y, -z), "z+": (-z, y, x), "z-": (z, y, -x), "y+": (-y, x, z)}[rot]
        out[p] = c
    m = type(model)(model.name)
    m.v = out
    return m


def rot_x(model, angle):
    """A model's voxels turned about the x axis through its pivot (rounded: for previews)."""
    import math
    ca, sa = math.cos(angle), math.sin(angle)
    m = type(model)(model.name)
    m.v = {}
    for (x, y, z), c in model.v.items():
        m.v[(x, round(y * ca - z * sa), round(y * sa + z * ca))] = c
    return m


def gearbox_scene():
    """A gearbox with an axle coming in from one side and leaving by two others."""
    parts = [(world.gearbox(), (0, 0, 0))]
    for rot in ("x+", "x-", "z+"):
        parts.append((turned(world.gear_bearing(), rot), (0, 0, 0)))
        parts.append((turned(world.gear_crown(), rot), (0, 0, 0)))
    parts.append((world.shaft(), (-10, 0, 0)))
    parts.append((world.shaft(), (10, 0, 0)))
    parts.append((turned(world.shaft(), "z+"), (0, 0, 10)))
    return merge(*parts)


def sawmill_scene(theta=1.1, feed=6):
    """The frame saw with its crank at angle theta and the carriage fed some way in."""
    import math
    r, L = world.SAW_R, world.SAW_L
    s = r * math.cos(theta) + math.sqrt(L * L - (r * math.sin(theta)) ** 2) - L
    phi = math.asin(-r * math.sin(theta) / L)
    return merge((world.sawmill(), (0, 0, 0)),
                 (rot_x(world.saw_crank(), theta), (0, 0, 0)),
                 (world.saw_sash(), (0, round(s), 0)),
                 (rot_x(world.saw_pitman(), phi), (world.SAW_PIN_X, L + round(s), 0)),
                 (world.saw_carriage(), (0, 0, feed)),
                 (world.saw_log(), (0, 0, feed)))


def shots():
    return [
        ("Roda d'água", merge((world.waterwheel(), (0, 0, 0)), (world.waterwheel_end(1), (0, 0, 0)), (world.waterwheel_end(-1), (0, 0, 0))), 5),
        ("3 rodas lado a lado", merge(*[(world.waterwheel(), (x * 10, 0, 0)) for x in range(3)],
                                      (world.waterwheel_end(-1), (0, 0, 0)), (world.waterwheel_join(1), (0, 0, 0)),
                                      (world.waterwheel_join(-1), (10, 0, 0)), (world.waterwheel_join(1), (10, 0, 0)),
                                      (world.waterwheel_join(-1), (20, 0, 0)), (world.waterwheel_end(1), (20, 0, 0))), 4),
        ("Moinho (coroa move a mó)", merge((world.millstone(), (0, 0, 0)), (world.millstone_runner(), (0, 0, 0)),
                                           (world.mill_crown(), (0, 0, 0)), (world.shaft(), (-20, 0, 0))), 6),
        ("Serra de quadro", sawmill_scene(), 5),
        ("Caixa de engrenagem (com eixos)", gearbox_scene(), 10),
        ("Manivela", merge((world.crank_base(), (0, 0, 0)), (world.crank_arm(), (0, 0, 0))), 14),
    ]


def main(out):
    try:
        font = ImageFont.truetype("C:/Windows/Fonts/segoeuib.ttf", 26)
    except OSError:
        font = ImageFont.load_default()
    imgs = [(name, preview.render(cells, scale=s)) for name, cells, s in shots()]
    gap, label_h = 30, 56
    widths = [max(i.width, int(font.getlength(n)) + 20) for n, i in imgs]
    W = sum(widths) + gap * (len(imgs) + 1)
    H = max(i.height for _, i in imgs) + label_h + 20
    img = Image.new("RGB", (W, H), (245, 236, 218))
    d = ImageDraw.Draw(img)
    x = gap
    for (name, pic), w in zip(imgs, widths):
        img.paste(pic, (x + (w - pic.width) // 2, H - label_h - pic.height))
        d.text((x + (w - font.getlength(name)) / 2, H - label_h + 12), name, fill=(75, 59, 44), font=font)
        x += w + gap
    img.save(out)
    print(out, img.size)


if __name__ == "__main__":
    main(sys.argv[1])
