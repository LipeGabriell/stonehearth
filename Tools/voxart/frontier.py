"""The pieces the frontier work left with stand-ins: the well, the dens, the orc camp and the
outpost's marker. build.py writes them under Resources/Vox/frontier; `python frontier.py` draws the
sheet to look at them. One block is ten voxels; a piece of one block stands on x and z -5..4.
In the game so far: the camp's totem, fire, tents, depot (three fillings) and cage (H1-1, H1-3)."""
import math
from voxlib import Model


def _stones(m, x0, y0, z0, x1, y1, z1, seed=3):
    """A wall of big stones: three tones in runs, never single specks."""
    tones = ("STONE", "STONE_LIGHT", "STONE_DARK", "STONE", "STONE_SOFT_DARK")
    m.box(x0, y0, z0, x1, y1, z1, "STONE")
    k = seed
    for y in range(y0, y1 + 1, 3):
        off = (y // 3) % 2 * 2
        for x in range(x0 - off, x1 + 1, 4):
            for z in (z0, z1):
                k = (k * 7 + 3) % 5
                m.paint(max(x, x0), y, z, min(x + 3, x1), min(y + 2, y1), z, tones[k])
        for z in range(z0 - off, z1 + 1, 4):
            for x in (x0, x1):
                k = (k * 7 + 3) % 5
                m.paint(x, y, max(z, z0), x, min(y + 2, y1), min(z + 3, z1), tones[k])


def _turned(m):
    """Face the other way along z: the previews (and the game's default view) look at the +z side."""
    m.v = {(x, y, -1 - z): c for (x, y, z), c in m.v.items()}
    return m


def well():
    """A round-shouldered stone well, two blocks square: a ring of big stones, water low inside,
    two posts and a little pitched roof, the bucket hanging on its rope."""
    m = Model("well")
    _stones(m, -8, 0, -8, 7, 7, 7)
    m.clear(-6, 1, -6, 5, 7, 5)
    for (x, z) in ((-8, -8), (7, -8), (-8, 7), (7, 7)):          # chipped corners
        m.clear(x, 0, z, x, 7, z)
    m.box(-8, 8, -7, 7, 8, 6, "STONE_LIGHT"); m.box(-7, 8, -8, 6, 8, 7, "STONE_LIGHT")   # the rim
    m.clear(-6, 8, -6, 5, 8, 5)
    m.box(-6, 3, -6, 5, 3, 5, "WATER"); m.box(-3, 3, -2, 1, 3, 0, "WATER_LIGHT")
    m.box(-6, 1, -6, 5, 2, 5, "WATER_DEEP")
    for x in (-9, 7):                                             # the posts
        m.box(x, 0, -1, x + 1, 21, 0, "WOOD_DARK")
        m.box(x, 9, -1, x + 1, 10, 0, "WOOD")
    m.box(-9, 19, -1, 8, 20, 0, "WOOD")                           # the windlass
    m.box(-11, 19, -1, -10, 20, 0, "WOOD_DARK"); m.box(-11, 17, -1, -11, 18, 0, "WOOD_DARK")
    for i in range(5):                                            # the roof, two slopes
        m.box(-10, 22 + i, -6 + i, 9, 22 + i, -6 + i, "WOOD_DEEP" if i % 2 else "WOOD_DARK")
        m.box(-10, 22 + i, 5 - i, 9, 22 + i, 5 - i, "WOOD_DEEP" if i % 2 else "WOOD_DARK")
    m.box(-10, 21, -6, 9, 21, 5, "WOOD_DARK"); m.clear(-9, 21, -5, 8, 21, 4)
    m.box(-1, 12, -1, 0, 18, 0, "STRAW_SHADE")                    # the rope
    m.box(-2, 8, -2, 1, 11, 1, "WOOD"); m.box(-2, 10, -2, 1, 10, 1, "IRON_DARK"); m.clear(-1, 11, -1, 0, 11, 0)
    m.set_pivot(0, 0, 0)
    return m


def _bone(m, x, y, z, along="x", n=4):
    for i in range(n):
        m.set(x + (i if along == "x" else 0), y, z + (i if along == "z" else 0), "CREAM")
    a = (x - 1, z) if along == "x" else (x, z - 1)
    b = (x + n, z) if along == "x" else (x, z + n)
    for (px, pz) in (a, b):
        m.set(px, y, pz, "CREAM_SHADE")


def wolf_den():
    """A hollow under a rock bank: two big stones leaning together over a dark mouth, earth heaped
    behind, grass on top, gnawed bones in front."""
    m = Model("wolf_den")
    m.box(-11, 0, -4, 10, 5, 9, "FARM_SOIL"); m.box(-9, 6, -2, 8, 8, 8, "FARM_SOIL_LIGHT")     # the bank
    m.box(-7, 9, 0, 6, 9, 7, "LEAF_DARK"); m.box(-4, 10, 2, 3, 10, 6, "LEAF")
    m.box(-13, 0, -8, -6, 9, -1, "STONE"); m.box(-12, 10, -7, -7, 11, -2, "STONE_LIGHT")       # the left stone
    m.box(5, 0, -8, 12, 7, -1, "STONE_DARK"); m.box(6, 8, -7, 11, 8, -2, "STONE")              # the right stone
    m.box(-7, 8, -7, 6, 10, -3, "STONE_SOFT_DARK")                                              # the lintel
    m.box(-5, 0, -8, 4, 7, -3, "CHARCOAL")                                                      # the mouth
    m.clear(-5, 0, -8, 4, 6, -5)
    _bone(m, -11, 0, -13); _bone(m, 6, 0, -12, "z", 3); _bone(m, 1, 0, -14, "x", 3)
    m.box(-4, 0, -13, -2, 1, -12, "CREAM"); m.set(-4, 1, -13, "INK")                            # a skull
    m.set_pivot(0, 0, 0)
    return _turned(m)


def bear_den():
    """A cave mouth in a rock: taller and wider than a bear, moss on its brow, claw-marked."""
    m = Model("bear_den")
    for (x0, x1, top, c) in ((-14, -8, 14, "STONE_DARK"), (-9, 8, 20, "STONE"), (7, 13, 12, "STONE_SOFT_DARK")):
        m.box(x0, 0, -6, x1, top, 9, c)
    m.box(-9, 21, -4, 8, 22, 7, "STONE_LIGHT"); m.box(-6, 23, -2, 5, 23, 5, "LEAF_DARK"); m.box(-3, 24, 0, 2, 24, 3, "LEAF")
    m.box(-14, 15, -4, -9, 15, 6, "LEAF_DARK")
    m.clear(-6, 0, -6, 5, 13, 2)                                  # the mouth
    m.clear(-5, 14, -6, 4, 15, 2)
    m.box(-6, 0, 3, 5, 15, 3, "CHARCOAL")
    for (x, y) in ((-7, 8), (-7, 6), (-7, 4)):                    # claw marks on the jamb
        m.set(x, y, -6, "STONE_LIGHT"); m.set(x - 1, y - 1, -6, "STONE_LIGHT")
    m.box(-12, 0, -9, -9, 2, -7, "STONE"); m.box(8, 0, -10, 12, 3, -7, "STONE_DARK")
    _bone(m, -2, 0, -10, "x", 5)
    m.set_pivot(0, 0, 0)
    return _turned(m)


def orc_totem():
    """The camp's heart: a thick dark post hung with red rags, a horned skull on top."""
    m = Model("orc_totem")
    m.box(-4, 0, -4, 3, 1, 3, "STONE_DARK"); m.box(-3, 2, -3, 2, 2, 2, "STONE")
    m.box(-2, 0, -2, 1, 27, 1, "WOOD_DEEP")
    for y in (6, 13, 20):
        m.box(-3, y, -3, 2, y + 1, 2, "TERRACOTTA_DARK")
    m.box(-3, 3, -3, -3, 5, -3, "TERRACOTTA_DARK"); m.box(2, 10, 2, 2, 12, 2, "TERRACOTTA_DARK")
    m.box(-2, 16, -3, 1, 18, -3, "WOOD_DARK"); m.set(-1, 17, -3, "INK"); m.set(0, 17, -3, "INK")   # a carved face
    m.box(-3, 28, -3, 2, 33, 2, "CREAM"); m.box(-3, 28, -3, 2, 28, 2, "CREAM_SHADE")               # the skull
    m.box(-2, 31, -3, -1, 32, -3, "INK"); m.box(0, 31, -3, 1, 32, -3, "INK"); m.box(-1, 29, -3, 0, 29, -3, "INK")
    for s in (-1, 1):                                              # the horns
        x = -5 if s < 0 else 3
        m.box(x, 31, -1, x + 1, 32, 0, "CREAM_SHADE"); m.box(x + (0 if s < 0 else 1), 33, -1, x + (0 if s < 0 else 1), 35, 0, "CREAM")
    m.set_pivot(0, 0, 0)
    return _turned(m)


def orc_fire():
    """A big fire pit: a ring of stones, thick logs leaning together over a bed of embers. No flame
    in the model: the fire itself is drawn by the game's cube particles, at night."""
    m = Model("orc_fire")
    for (x, z) in ((-7, -2), (-7, 1), (5, -2), (5, 1), (-2, -7), (1, -7), (-2, 5), (1, 5), (-6, -6), (4, -6), (-6, 4), (4, 4)):
        m.box(x, 0, z, x + 2, 2, z + 2, "STONE_DARK" if (x + z) % 2 else "STONE")
        m.box(x, 3, z, x + 1, 3, z + 1, "STONE_LIGHT" if (x * z) % 3 == 0 else "STONE")
    m.box(-4, 0, -4, 3, 0, 3, "CHARCOAL")                           # the bed of ash
    m.box(-2, 1, -2, 1, 1, 1, "ASH"); m.box(-1, 1, -1, 0, 1, 0, "FLAME_3"); m.set(-2, 1, 1, "FLAME_3"); m.set(1, 1, -2, "FLAME_2")
    for (dx, dz) in ((1, 0), (-1, 0), (0, 1), (0, -1)):             # four thick logs leaning to the middle
        for k in range(5):
            x0 = dx * (4 - k) - (1 if dx <= 0 else 0) + (0 if dx else -1)
            z0 = dz * (4 - k) - (1 if dz <= 0 else 0) + (0 if dz else -1)
            tone = "WOOD_DEEP" if k % 2 else "CHARCOAL" if k == 4 else "WOOD_DARK"
            m.box(x0, 1 + k * 2, z0, x0 + 1, 2 + k * 2, z0 + 1, tone)
    m.set_pivot(0, 0, 0)
    return m


def orc_store(piles=2):
    """Where the loot goes: stitched hides slung low over crossed poles, open at the front, the
    crates and sacks under it."""
    m = Model(f"orc_store_{piles}")
    for (x, z, h) in ((-10, -9, 17), (8, -9, 17), (-10, 8, 6), (8, 8, 6)):
        m.box(x, 0, z, x + 1, h, z + 1, "WOOD_DEEP")
    m.box(-10, 18, -9, -9, 21, -8, "WOOD_DEEP"); m.box(8, 18, -9, 9, 20, -8, "WOOD_DEEP")       # pole tips above the hide
    for z in range(-10, 11):                                         # the hide, falling to the back in big patches
        y = 17 - int((z + 10) * 11 / 20)
        for x0 in range(-11, 11, 6):
            patch = ((x0 + 11) // 6 + (z + 10) // 7) % 3
            m.box(x0, y + 1, z, min(x0 + 5, 10), y + 1, z, ("LEATHER", "LEATHER_SHADE", "FUR")[patch])
    for x0 in (-5, 1, 7):                                            # the seams
        for z in range(-10, 11, 2):
            y = 17 - int((z + 10) * 11 / 20)
            m.set(x0, y + 1, z, "STRAP_DARK")
    for x in (-11, 10):                                              # ragged flaps down the sides
        for z in range(-6, 9, 4):
            y = 17 - int((z + 10) * 11 / 20)
            m.box(x, y - 2 - (z % 3), z, x, y, z + 2, "LEATHER_SHADE")
    if piles >= 1:
        m.box(-7, 0, -6, -1, 5, 0, "WOOD_DARK"); m.box(-7, 5, -6, -1, 5, 0, "WOOD"); m.box(-7, 2, -6, -1, 2, -6, "IRON_DARK")
        m.box(1, 0, -5, 6, 4, -1, "SACK"); m.box(2, 5, -4, 5, 5, -2, "SACK_SHADE")
    if piles >= 2:
        m.box(-6, 6, -5, -2, 9, -1, "WOOD"); m.box(-6, 9, -5, -2, 9, -1, "WOOD_LIGHT")
        m.box(0, 0, 1, 6, 3, 5, "WOOD_DARK"); m.box(1, 4, 2, 5, 5, 4, "SACK")
    m.set_pivot(0, 0, 0)
    return _turned(m)


def orc_cage(shut=True):
    """A cage of lashed poles for a captive: a block and a half square, taller than a villager."""
    m = Model("orc_cage" if shut else "orc_cage_open")
    m.box(-8, 0, -8, 7, 0, 7, "WOOD_DEEP")
    m.box(-8, 30, -8, 7, 31, 7, "WOOD_DEEP"); m.clear(-6, 30, -6, 5, 31, 5)
    for i in range(-8, 8, 3):
        for (x, z) in ((i, -8), (i, 7), (-8, i), (7, i)):
            if not shut and z == -8 and -5 <= x <= 1:
                continue
            m.box(x, 1, z, x, 29, z, "WOOD_DARK")
    for y in (10, 20):
        m.box(-8, y, 7, 7, y, 7, "STRAP"); m.box(-8, y, -8, -8, y, 7, "STRAP"); m.box(7, y, -8, 7, y, 7, "STRAP")
        if shut:
            m.box(-8, y, -8, 7, y, -8, "STRAP")
    for (x, z) in ((-8, -8), (7, -8), (-8, 7), (7, 7)):
        m.box(x, 1, z, x, 29, z, "WOOD_DEEP")
    m.box(-4, 1, -4, 3, 1, 3, "STRAW_SHADE")                      # straw on the floor
    m.set_pivot(0, 0, 0)
    return m


def orc_tent():
    """A hide tent, two blocks by two and a half: stitched skins over crossed poles, a dark way in."""
    m = Model("orc_tent")
    for i in range(11):                                           # the two slopes
        y0, y1 = i * 2, i * 2 + 1
        c = "LEATHER" if (i // 2) % 2 == 0 else "LEATHER_SHADE"
        m.box(-11 + i, y0, -12, -11 + i, y1, 11, c)
        m.box(10 - i, y0, -12, 10 - i, y1, 11, c)
    for i in range(10):
        m.box(-10 + i, i * 2, 11, 9 - i, i * 2 + 1, 11, "LEATHER_SHADE")   # the back wall
        m.box(-10 + i, i * 2, -12, 9 - i, i * 2 + 1, -12, "LEATHER")       # the front
    m.clear(-3, 0, -12, 2, 9, -12); m.clear(-2, 10, -12, 1, 11, -12)        # the way in
    m.box(-3, 0, -11, 2, 11, -11, "CHARCOAL")
    for z in (-6, 0, 6):                                          # stitches
        m.box(-8, 6, z, -8, 7, z, "STRAP_DARK"); m.box(7, 6, z, 7, 7, z, "STRAP_DARK")
    for (x, d) in ((-1, -1), (0, 1)):                             # the poles crossing above
        for k in range(5):
            m.box(x + d * k, 22 + k, -12, x + d * k, 22 + k, -11, "WOOD_DEEP")
            m.box(x + d * k, 22 + k, 10, x + d * k, 22 + k, 11, "WOOD_DEEP")
    m.box(-1, 20, -12, 0, 21, 11, "WOOD_DEEP")
    m.set_pivot(0, 0, 0)
    return _turned(m)


def orc_stakes():
    """Three thick sharpened logs to the block, driven in at a lean and lashed with one strap."""
    m = Model("orc_stakes")
    for i, x in enumerate((-5, -1, 2)):
        tone = ("WOOD_DARK", "WOOD_DEEP", "WOOD_DARK")[i]
        top = (18, 21, 17)[i]
        for y in range(top):
            z = 1 - y // 6
            m.box(x, y, z, x + 2, y, z + 2, tone)
            if y % 7 == 3:
                m.box(x, y, z, x + 2, y, z, "WOOD")                 # a ring of paler bark
        z = 1 - (top - 1) // 6
        m.box(x, top, z, x + 2, top + 1, z + 1, "WOOD"); m.box(x + 1, top + 2, z, x + 1, top + 3, z + 1, "WOOD_LIGHT")
    m.box(-5, 8, 3, 4, 10, 3, "STRAP"); m.box(-5, 8, 0, -5, 10, 3, "STRAP"); m.box(4, 8, 0, 4, 10, 3, "STRAP")
    m.set_pivot(0, 0, 0)
    return _turned(m)


def outpost_marker(fallen=False):
    """The outpost's marker: a small banner on a stone foot, the village's cloth on it."""
    m = Model("outpost_marker_fallen" if fallen else "outpost_marker")
    m.box(-3, 0, -3, 2, 1, 2, "STONE"); m.box(-2, 2, -2, 1, 2, 1, "STONE_LIGHT")
    if fallen:
        m.box(-1, 2, -1, 0, 5, 0, "WOOD_DARK"); m.set(-1, 6, -1, "WOOD_LIGHT")
        m.box(2, 0, -1, 22, 1, 0, "WOOD_DARK")
        m.box(10, 0, 1, 19, 0, 8, "CLOTH"); m.box(10, 0, 5, 19, 0, 5, "CLOTH_SHADE"); m.box(14, 1, 3, 15, 1, 4, "HONEY")
    else:
        m.box(-1, 0, -1, 0, 26, 0, "WOOD_DARK"); m.box(-1, 27, -1, 0, 28, 0, "HONEY")
        m.box(-1, 24, 1, 0, 24, 8, "WOOD")
        m.box(-1, 13, 1, 0, 23, 8, "CLOTH"); m.box(-1, 13, 1, 0, 14, 8, "CLOTH_SHADE")
        m.clear(-1, 13, 4, 0, 13, 5)                              # a swallow-tail notch
        m.box(-1, 18, 4, 0, 19, 5, "HONEY")
    m.set_pivot(0, 0, 0)
    return m


def models():
    return [well(), wolf_den(), bear_den(), orc_totem(), orc_fire(), orc_store(0), orc_store(1), orc_store(2), orc_cage(), orc_cage(False),
            orc_tent(), outpost_marker(), outpost_marker(True)]


if __name__ == "__main__":
    import os, sys
    import icons, villager
    out = sys.argv[1] if len(sys.argv) > 1 else "../../Captures/Fronteira/"
    os.makedirs(out, exist_ok=True)
    labels = {"well": "Poço", "wolf_den": "Toca de lobos", "bear_den": "Toca de urso", "orc_totem": "Totem", "orc_fire": "Fogueira",
              "orc_store_0": "Depósito vazio", "orc_store_1": "Depósito pela metade", "orc_store_2": "Depósito cheio", "orc_cage": "Jaula", "orc_cage_open": "Jaula aberta",
              "orc_tent": "Tenda", "orc_stakes": "Estacas", "outpost_marker": "Marco do posto", "outpost_marker_fallen": "Marco caído"}
    ms = models()
    icons.sheet([icons.icon(m, size=420) for m in ms], [labels[m.name] for m in ms], out + "arte-fronteira.png", per_row=4)
    print(out + "arte-fronteira.png", len(ms))


# ---- Stake proposals, round 3: three ways to read "the camp's half ring" ----
def stakes_palisade():
    """A: a tight row of thick upright logs of uneven height, each cut to a point: a short wall."""
    m = Model("stakes_palisade")
    for i, x in enumerate((-5, -2, 2)):
        w = 3 if i != 1 else 4
        top = (20, 24, 18)[i]
        tone = ("WOOD_DARK", "WOOD_DEEP", "WOOD_DARK")[i]
        m.box(x, 0, -2, x + w - 1, top, 1, tone)
        m.box(x, top - 6, -2, x + w - 1, top - 6, 1, "WOOD")                    # a pale ring of bark
        m.box(x, top + 1, -1, x + w - 1, top + 2, 0, "WOOD"); m.box(x + 1, top + 3, -1, x + w - 2, top + 4, 0, "WOOD_LIGHT")
    m.box(-5, 9, -3, 4, 11, -3, "STRAP"); m.box(-5, 9, 2, 4, 11, 2, "STRAP")
    m.set_pivot(0, 0, 0)
    return m


def stakes_cross():
    """B: crossed spikes on a beam, the kind dragged into place: two X of sharpened logs on a log."""
    m = Model("stakes_cross")
    m.box(-5, 5, -1, 4, 7, 1, "WOOD_DEEP")                                       # the beam
    for x in (-4, 2):
        for k in range(8):                                                       # one arm leaning forward, one back
            m.box(x, k * 2, 5 - k, x + 1, k * 2 + 1, 6 - k, "WOOD_DARK")
            m.box(x, k * 2, -6 + k, x + 1, k * 2 + 1, -5 + k, "WOOD_DARK")
        m.box(x, 16, -3, x + 1, 17, -2, "WOOD_LIGHT"); m.box(x, 16, 2, x + 1, 17, 3, "WOOD_LIGHT")
        m.box(x - 1, 5, -2, x + 2, 7, 2, "STRAP")
    m.set_pivot(0, 0, 0)
    return m


def stakes_outward():
    """C: a low bank of earth and stone with thick spikes set in it, all pointing out."""
    m = Model("stakes_outward")
    m.box(-5, 0, -3, 4, 3, 3, "FARM_SOIL"); m.box(-5, 4, -2, 4, 5, 2, "FARM_SOIL_LIGHT")
    m.box(-5, 0, -4, -2, 2, -3, "STONE"); m.box(1, 0, -4, 4, 3, -3, "STONE_DARK")
    for i, x in enumerate((-4, -1, 2)):
        for k in range(7):
            m.box(x, 4 + k * 2, -1 - k, x + 2, 5 + k * 2, 1 - k, "WOOD_DEEP" if (i + k // 3) % 2 else "WOOD_DARK")
        m.box(x, 18, -8, x + 2, 19, -7, "WOOD"); m.box(x + 1, 20, -9, x + 1, 21, -8, "WOOD_LIGHT")
    m.set_pivot(0, 0, 0)
    return _turned(m)


def stakes_sheet(out):
    import icons, villager
    ms = [("A · Paliçada curta", stakes_palisade()), ("B · Espinhos cruzados", stakes_cross()), ("C · Barranco com espinhos", stakes_outward())]
    icons.sheet([icons.icon(m, size=520) for _, m in ms], [l for l, _ in ms], out, per_row=3)
