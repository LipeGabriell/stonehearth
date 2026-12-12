"""
Items and furniture in voxel art (a tenth of a block per voxel).

Items are small enough to hold in two hands and to stack a few to a stockpile cell; they sit
on their bottom centre. Furniture and workshops stand on the bottom centre of the voxel they
are anchored to, facing +z; the bed reaches one block further along +x (its second cell).
"""
from voxlib import Model


def _round_edges(m, x0, y0, z0, x1, y1, z1):
    for x in (x0, x1):
        for z in (z0, z1):
            m.clear(x, y0, z, x, y1, z)


# ---------------------------------------------------------------------------- items

def log():
    m = Model("log")
    for x in range(-2, 3):
        for y in range(0, 5):
            if abs(x) == 2 and y in (0, 4):
                continue
            m.box(x, y, -4, x, y, 4, "WOOD_DARK")
    m.speckle("WOOD_DEEP", 0.2, seed=2, where="WOOD_DARK")
    for z in (-4, 4):                     # cut ends with rings
        m.paint(-2, 0, z, 2, 4, z, "WOOD_LIGHT")
        m.paint(-1, 1, z, 1, 3, z, "WOOD")
        m.paint(0, 2, z, 0, 2, z, "WOOD_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def plank():
    m = Model("plank")
    for i, (y, dx) in enumerate(((0, 0), (1, 1), (2, -1))):
        m.box(-2 + dx, y, -4, 1 + dx, y, 4, "WOOD_LIGHT" if i % 2 == 0 else "WOOD")
        m.box(-2 + dx, y, -4, -2 + dx, y, 4, "WOOD")
    m.box(-2, 0, 0, 2, 2, 0, "LEATHER_SHADE")   # a strap round the bundle
    m.set_pivot(0, 0, 0)
    return m


def stone():
    m = Model("stone")
    m.box(-2, 0, -2, 2, 2, 2, "STONE")
    m.box(-1, 3, -1, 1, 3, 1, "STONE")
    m.box(-3, 0, -1, -3, 1, 1, "STONE_DARK")
    m.box(3, 0, -1, 3, 1, 0, "STONE")
    m.clear(2, 2, 2, 2, 2, 2)
    m.speckle("STONE_LIGHT", 0.25, seed=3, where="STONE")
    m.speckle("STONE_DARK", 0.15, seed=7, where="STONE")
    m.set_pivot(0, 0, 0)
    return m


def _crate(m, x0, x1, z0, z1, height):
    """A slatted wooden crate, open at the top."""
    m.box(x0, 0, z0, x1, height, z1, "WOOD")
    m.clear(x0 + 1, 1, z0 + 1, x1 - 1, height, z1 - 1)
    for x in (x0, x1):
        for z in (z0, z1):
            m.box(x, 0, z, x, height, z, "WOOD_DARK")           # corner posts
    m.paint(x0, height, z0, x1, height, z1, "WOOD_LIGHT")       # top rim
    m.paint(x0, 0, z0, x1, 0, z1, "WOOD_DARK")
    mid = height // 2
    m.paint(x0, mid, z0, x1, mid, z1, "WOOD_DARK", where="WOOD")  # a slat gap line


def _mound(m, x0, x1, z0, z1, y, colors, seed):
    """Produce heaped in a crate: a layer and a smaller one on top, mixed colours."""
    h = seed
    for layer in range(3):
        for x in range(x0 + layer, x1 - layer + 1):
            for z in range(z0 + layer, z1 - layer + 1):
                h = (h * 1103515245 + 12345 + x * 31 + z * 17) & 0xFFFFFFFF
                if layer == 2 and (h >> 9) % 3 == 0:
                    continue
                m.set(x, y + layer, z, colors[(h >> 12) % len(colors)])


def grain():
    """A bale of wheat, tied twice."""
    m = Model("grain")
    m.box(-3, 0, -2, 3, 4, 2, "WHEAT")
    m.box(-3, 0, -2, 3, 0, 2, "WHEAT_DARK")
    for x in (-3, 3):
        m.paint(x, 0, -2, x, 4, 2, "STRAW_LIGHT")              # cut ends
    for x in (-1, 1):
        m.paint(x, 0, -2, x, 4, 2, "TERRACOTTA")               # the ties
    m.speckle("WHEAT_DARK", 0.25, seed=4, where="WHEAT")
    m.box(-2, 5, -1, 2, 5, 1, "WHEAT")                          # ears peeking out on top
    m.set(-2, 6, 0, "WHEAT_DARK"); m.set(1, 6, -1, "WHEAT")
    m.set_pivot(0, 0, 0)
    return m


def flour():
    """A little wooden bin of flour."""
    m = Model("flour")
    m.box(-2, 0, -2, 2, 4, 2, "WOOD_DARK")
    m.paint(-2, 4, -2, 2, 4, 2, "WOOD")
    m.box(-1, 4, -1, 1, 4, 1, "FLOUR")
    m.set(0, 5, 0, "FLOUR")
    m.box(-1, 1, 2, 1, 2, 2, "WOOD_LIGHT")                      # a label board
    m.set(0, 2, 2, "FLOUR")
    m.set_pivot(0, 0, 0)
    return m


def bread():
    """A plump loaf with a scored, golden top."""
    m = Model("bread")
    m.box(-3, 0, -2, 3, 2, 2, "CRUST")
    _round_edges(m, -3, 0, -2, 3, 2, 2)
    m.box(-2, 3, -1, 2, 3, 1, "BREAD")
    m.paint(-3, 0, -2, 3, 0, 2, "HONEY_DARK")
    for x in (-2, 0, 2):
        m.set(x, 3, 0, "CRUST")                                 # scoring
    m.set_pivot(0, 0, 0)
    return m


def berries():
    """A crate of berries, heaped."""
    m = Model("berries")
    _crate(m, -3, 3, -3, 3, 3)
    m.box(-2, 1, -2, 2, 3, 2, "BERRY_DARK")                     # full to the brim
    m.box(-2, 4, -2, 2, 4, 2, "BERRY")                          # a blocky heap: a full layer
    m.box(-1, 5, -2, 2, 5, 1, "BERRY")                          # and a smaller one off-centre
    m.box(-1, 6, -1, 0, 6, 0, "LEAF")                           # a leaf on top
    m.set_pivot(0, 0, 0)
    return m


# ---------------------------------------------------------------------------- furniture

def _within_block(m):
    """Keep a one-block object inside its block: nothing above its top (y 0..9)."""
    for p in [p for p in m.v if p[1] > 9]:
        del m.v[p]
    return m


def workbench():
    m = Model("workbench")
    for x in (-4, 3):
        for z in (-4, 3):
            m.box(x, 0, z, x + 1, 6, z + 1, "WOOD_DARK")
    m.box(-4, 2, -4, 4, 2, 4, "WOOD")                 # lower shelf
    m.box(-5, 7, -5, 5, 8, 4, "WOOD_LIGHT")           # top
    for x in (-3, 0, 3):
        m.paint(x, 8, -5, x, 8, 4, "WOOD", where="WOOD_LIGHT")
    m.box(-4, 3, -4, -2, 4, -2, "WOOD_LIGHT")          # offcuts on the shelf
    m.box(1, 3, -3, 3, 3, 2, "WOOD_LIGHT")
    m.box(-4, 9, -1, -4, 9, 3, "WOOD_DARK")            # a saw lying on top
    m.box(-3, 9, 0, 1, 9, 2, "METAL")
    m.box(2, 9, -3, 2, 9, -1, "WOOD_DARK")             # a mallet
    m.box(1, 9, -4, 3, 10, -4, "WOOD_DEEP")
    m.box(4, 7, 3, 5, 10, 4, "METAL_DARK")             # a vice on the corner
    m.set_pivot(0, 0, 0)
    return _within_block(m)


def oven():
    m = Model("oven")
    m.box(-5, 0, -5, 5, 2, 4, "STONE_DARK")            # plinth
    m.box(-4, 3, -4, 4, 8, 4, "CLAY")                  # dome
    _round_edges(m, -4, 3, -4, 4, 8, 4)
    m.box(-3, 9, -3, 3, 9, 3, "CLAY")
    m.box(-2, 10, -2, 2, 10, 2, "CLAY")
    for y in (4, 6, 8):
        m.paint(-4, y, -4, 4, y, 4, "CLAY_DARK", where="CLAY")
    m.clear(-2, 3, 4, 2, 6, 4)                         # the mouth
    m.box(-2, 3, 3, 2, 6, 3, "CHARCOAL")
    m.box(-1, 3, 3, 1, 4, 3, "FLAME_3")                # embers
    m.box(-3, 7, 4, 3, 7, 4, "STONE")                  # lintel
    m.box(1, 11, -2, 2, 14, -1, "STONE")               # chimney
    m.box(-5, 3, 4, -5, 5, 5, "WOOD")                  # firewood by the door
    m.box(5, 3, 4, 5, 4, 5, "WOOD_DARK")
    m.set_pivot(0, 0, 0)
    return m


def oven_fire():
    """Flames in the oven's mouth, drawn and flickered separately."""
    m = Model("oven_fire")
    m.box(-1, 0, 0, 1, 1, 0, "FLAME_2")
    m.set(0, 2, 0, "FLAME_1")
    m.set(-1, 2, 0, "FLAME_3")
    m.set_pivot(0, 0, 0)
    return m


def _post(m, x0, z0, top, cap="WOOD_LIGHT"):
    """A chunky 3 x 3 post from the floor to top, with a stepped, carved cap and a knob."""
    m.box(x0, 0, z0, x0 + 2, top, z0 + 2, "WOOD_DARK")
    m.box(x0, 0, z0, x0 + 2, 0, z0 + 2, "WOOD_DEEP")      # foot
    for y in range(3, top - 1, 4):                        # carved rings
        m.paint(x0, y, z0, x0 + 2, y, z0 + 2, "WOOD_DEEP")
    m.box(x0, top + 1, z0, x0 + 2, top + 1, z0 + 2, "WOOD")
    m.set(x0 + 1, top + 2, z0 + 1, cap)                   # knob


def bed():
    """A sturdy bed two blocks wide and four long (a villager is three and a bit), along +x from
    the anchor; the head is the -x end. Voxels x -5..34, z -5..14; the mattress's top is 0.8 up.
    Thick 3 x 3 posts with carved rings and knobs (taller at the head), thick side rails with a
    groove, and at the head a heavier, taller board with a carved top, so it is plain which end
    is the head while the sleeper's head still shows over it. Empty, it shows its pillow
    (bed_pillow); slept in, a thick blanket (bed_blanket) covers the sleeper up to the neck."""
    m = Model("bed")
    for z0 in (-5, 12):
        _post(m, -5, z0, 13)                              # head posts
        _post(m, 32, z0, 9)                               # foot posts
    for z in (-5, -4, 13, 14):                            # thick side rails with a groove
        m.box(-2, 2, z, 31, 5, z, "WOOD")
    for z in (-5, 14):
        m.paint(-2, 3, z, 31, 3, z, "WOOD_DARK")
        m.paint(-2, 5, z, 31, 5, z, "WOOD_LIGHT")
    m.box(-5, 2, -2, -4, 11, 11, "WOOD")                  # head board: two thick, up to 1.2
    for z in range(-2, 12):                               # its carved top: a wave
        m.set(-5, 11 + (1 if z % 4 in (1, 2) else 0), z, "WOOD_DARK")
    m.paint(-5, 6, -2, -5, 6, 11, "WOOD_DARK")
    m.box(33, 2, -2, 33, 7, 11, "WOOD")                   # low foot board
    m.paint(33, 7, -2, 33, 7, 11, "WOOD_DARK")
    m.box(-3, 4, -3, 31, 4, 12, "WOOD_DARK")              # slats
    m.box(-3, 5, -3, 31, 7, 12, "CREAM")                  # mattress, top 0.8 up
    m.paint(-3, 7, -3, 31, 7, -3, "WHITE_SHADE"); m.paint(-3, 7, 12, 31, 7, 12, "WHITE_SHADE")
    m.bevel(only={"WOOD"})
    m.set_pivot(0, 0, 0)
    return m


def bed_pillow():
    """The pillow and the folded blanket, while the bed is empty."""
    m = Model("bed_pillow")
    m.box(-2, 8, -1, 3, 9, 10, "WHITE")
    m.set(-2, 9, -1, "WHITE_SHADE"); m.set(-2, 9, 10, "WHITE_SHADE")
    m.box(24, 8, -3, 31, 8, 12, "BERRY")
    m.box(24, 8, -3, 24, 8, 12, "ROSE")
    m.set_pivot(0, 0, 0)
    return m


def bed_blanket():
    """Over a sleeper: a thick blanket the bed's width, from the neck to the foot, rolled over at
    the neck; hollow, the sleeper lies inside it (the body hidden, the head on the mattress)."""
    m = Model("bed_blanket")
    m.box(23, 23, -4, 31, 24, 13, "BERRY")                # top
    for x in range(25, 32, 3):
        m.paint(x, 24, -4, x, 24, 13, "ROSE")
    m.box(20, 23, -4, 22, 25, 13, "WHITE")                # the sheet rolled over at the neck
    m.box(20, 25, -4, 22, 25, 13, "WHITE_SHADE")
    for z in (-4, 13):
        m.box(20, 8, z, 31, 22, z, "BERRY")               # sides, down to the mattress
    m.box(31, 8, -3, 31, 22, 12, "BERRY")                 # foot end
    m.set_pivot(0, 0, 0)
    return m


def table():
    m = Model("table")
    for x in (-4, 3):
        for z in (-4, 3):
            m.box(x, 0, z, x + 1, 6, z + 1, "WOOD_DARK")
            m.box(x, 0, z, x + 1, 0, z + 1, "WOOD_DEEP")   # feet
    m.box(-4, 5, -4, 4, 5, 4, "WOOD")                     # apron under the top
    m.box(-5, 6, -5, 5, 7, 4, "WOOD")                     # thick top, overhanging
    m.box(-5, 7, -5, 5, 7, 4, "WOOD_LIGHT")
    m.paint(-5, 6, -5, 5, 6, -5, "WOOD_DARK"); m.paint(-5, 6, 4, 5, 6, 4, "WOOD_DARK")
    m.box(-3, 8, -2, 1, 8, 2, "CREAM")                    # a cloth runner
    m.box(2, 8, -1, 3, 9, 0, "HONEY")                     # a candle
    m.set_pivot(0, 0, 0)
    return _within_block(m)


def chair():
    """A chair a block wide, seat 0.65 up, with a back up to 1.55."""
    m = Model("chair")
    for x in (-4, 3):
        for z in (-4, 3):
            m.box(x, 0, z, x + 1, 3, z + 1, "WOOD_DARK")
    m.box(-4, 4, -4, 4, 5, 4, "WOOD")                     # thick seat
    m.paint(-4, 5, -4, 4, 5, 4, "WOOD_LIGHT")
    for x in (-4, 4):                                     # back posts and slats
        m.box(x, 6, -4, x, 15, -4, "WOOD_DARK")
    for x in (-2, 0, 2):
        m.box(x, 6, -4, x, 13, -4, "WOOD")
    m.box(-4, 14, -4, 4, 15, -4, "WOOD")
    m.box(-4, 15, -4, 4, 15, -4, "WOOD_LIGHT")
    m.box(-3, 6, -3, 3, 6, 3, "CLOTH")                    # a cushion (the accent colour)
    m.set_pivot(0, 0, 0)
    return m


# A window, 2 x 2: placed at the centre of its left cell (as it faces out, +z), the wall's
# thickness z -5..4, its two cells x -5..14 and y -5..14; the row outside (z 5..14) is where
# the shutters swing open.

def window_frame():
    """Jambs and lintel the wall's thickness, a diamond lattice across the middle of the wall
    (open between its bars), a deep sill outside carrying a flower box."""
    m = Model("window_frame")
    for x in (-5, 14):
        m.box(x, -5, -5, x, 13, 4, "WOOD_DARK")           # jambs
    m.box(-5, 14, -5, 14, 14, 4, "WOOD_DARK")             # lintel
    m.box(-5, 14, 4, 14, 14, 4, "WOOD_LIGHT")
    for x in range(-3, 13, 3):
        m.set(x, 14, 4, "WOOD_DEEP")                      # notches along it
    m.box(-5, -5, -5, 14, -5, 8, "WOOD")                  # sill, deep outside
    m.paint(-5, -5, 8, 14, -5, 8, "WOOD_DARK")
    for x in range(-4, 14):                               # diamond lattice in the wall's middle
        for y in range(-4, 14):
            if (x + y) % 5 == 0 or (x - y) % 5 == 0:
                m.set(x, y, 0, "WOOD_DARK")
    m.box(-4, -4, 0, 13, -4, 0, "WOOD_DARK"); m.box(-4, 13, 0, 13, 13, 0, "WOOD_DARK")
    m.box(4, -4, 0, 5, 13, 0, "WOOD")                     # the middle mullion
    # A flower box on the sill, out past where the shutters close, between their hinges.
    m.box(-2, -4, 6, 11, -3, 8, "WOOD")
    m.paint(-2, -3, 6, 11, -3, 8, "WOOD_DARK")
    m.box(-1, -2, 7, 10, -2, 7, "LEAF")
    for i, x in enumerate(range(-1, 11, 2)):
        m.set(x, -1, 7, ("BERRY", "HONEY", "ROSE", "PLUM")[i % 4])
        m.set(x + 1, -1, 7, "LEAF_LIGHT")
    m.bevel(only={"WOOD"})
    m.set_pivot(0, 0, 0)
    return m


def window_shutter(side):
    """One shutter leaf, a block wide, from its hinge (the pivot) across half the opening: +x for
    the left (side -1), -x for the right. It covers the opening above the flower box (y 0..13),
    so it swings clear of it. Boards in a dark frame, a Z brace, a crescent moon cut through it,
    iron strap hinges."""
    m = Model("window_shutter_" + ("left" if side < 0 else "right"))
    d = 1 if side < 0 else -1
    w, y0, y1 = 10, 0, 13
    for i in range(w):
        x = i * d
        m.box(x, y0, 0, x, y1, 0, "SAGE" if (i // 2) % 2 == 0 else "SAGE_DARK")
    m.box(0, y0, 0, (w - 1) * d, y0, 0, "WOOD_DARK"); m.box(0, y1, 0, (w - 1) * d, y1, 0, "WOOD_DARK")
    m.box(0, y0, 0, 0, y1, 0, "WOOD_DARK")                # hinge stile
    m.box((w - 1) * d, y0, 0, (w - 1) * d, y1, 0, "WOOD_DARK")
    m.box(d, 3, 0, (w - 2) * d, 3, 0, "WOOD_DARK")        # Z brace: two rails and a diagonal
    m.box(d, 9, 0, (w - 2) * d, 9, 0, "WOOD_DARK")
    for k in range(1, 6):
        m.set(round(d * (1 + k * (w - 3) / 6)), 3 + k, 0, "WOOD_DARK")
    for (cx, cy) in ((5, 11), (6, 11), (5, 10), (6, 12), (4, 11)):   # a crescent moon cut through
        m.clear(cx * d, cy, 0, cx * d, cy, 0)
    for y in (2, 11):                                     # iron strap hinges
        for i in range(0, 4):
            m.set(i * d, y, 0, "METAL_DARK")
    m.set_pivot(0, 0, 0)
    return m


# A door, 3 wide and 4 tall: placed at the centre of its middle, lowest cell, the wall's
# thickness z -5..4 (+z outside); its cells x -15..14, y -5..34; the two rows inside (z -25..-6)
# are where its two leaves swing. Two doors side by side make one wide door: the lintel runs
# across, the jambs between them go.

def _iron_strap(m, x0, x1, y, z):
    """A strap hinge across a leaf at height y: two voxels tall, studs, a scrolled free end."""
    step = 1 if x1 >= x0 else -1
    for x in range(x0, x1 + step, step):
        m.set(x, y, z, "METAL_DARK")
        m.set(x, y + 1, z, "METAL_DARK")
    for x in range(x0 + 2 * step, x1, 3 * step):
        m.set(x, y, z, "METAL")                           # studs
    m.set(x1 + step, y + 1, z, "METAL_DARK"); m.set(x1 + step, y + 2, z, "METAL_DARK")
    m.set(x1, y + 2, z, "METAL_DARK"); m.set(x1 + step, y - 1, z, "METAL_DARK")


def door_leaf(side):
    """One of a door's two leaves, a block and a half wide, from its hinge (the pivot, on the
    leaf's inner face) across to the middle: +x for the left leaf (side -1), -x for the right.
    Upright boards in two tones with dark seams, three iron strap hinges with scrolled ends and
    studs, a carved band of diamonds near the top, a ring pull outside by the meeting edge."""
    m = Model("door_leaf_" + ("left" if side < 0 else "right"))
    d = 1 if side < 0 else -1
    width, top = 14, 32
    for i in range(width):
        x = i * d
        m.box(x, -5, 0, x, top, 1, "WOOD" if (i // 3) % 2 == 0 else "WOOD_LIGHT")
        if i % 3 == 2 and i < width - 1:
            m.paint(x, -5, 0, x, top, 1, "WOOD_DARK")     # seams between boards
    m.box(0, top, 0, (width - 1) * d, top, 1, "WOOD_DARK")  # cap rail
    m.box((width - 1) * d, -5, 0, (width - 1) * d, top, 1, "WOOD_DARK")  # meeting stile
    for i in range(width - 1):                            # carved band: a row of little diamonds
        x = i * d
        m.set(x, 26, 1, "WOOD_DARK" if i % 2 == 0 else "WOOD_DEEP")
        m.set(x, 28, 1, "WOOD_DARK" if i % 2 == 1 else "WOOD_DEEP")
        m.set(x, 27, 1, "WOOD_DEEP" if i % 2 == 0 else "WOOD")
    for y in (-1, 11, 21):                                # strap hinges, both faces
        for z in (0, 1):
            _iron_strap(m, 0, (width - 4) * d, y, z)
    rx = (width - 3) * d                                  # ring pull outside, by the meeting edge
    for y in (6, 10):
        m.set(rx, y, 2, "METAL_DARK")
    m.set(rx, 7, 2, "METAL"); m.set(rx, 9, 2, "METAL"); m.set(rx, 8, 2, "METAL_LIGHT")
    m.set(rx - d, 7, 2, "METAL_DARK"); m.set(rx - d, 9, 2, "METAL_DARK")
    m.set(rx, 8, -1, "WOOD_DARK")                         # a wooden pull inside
    m.set_pivot(0, 0, 0)
    return m


def door_jamb(side):
    """A jamb at one side of the doorway, the wall's thickness, two voxels deep into the opening,
    with carved notches and a capital; side -1 at x -15, +1 at x 14."""
    m = Model("door_jamb_" + ("left" if side < 0 else "right"))
    x = -15 if side < 0 else 14
    m.box(x, -5, -5, x, 32, 4, "WOOD_DARK")
    m.box(x, 29, -5, x, 31, 4, "WOOD")                    # capital
    m.set(x, 31, 4, "WOOD_LIGHT"); m.set(x, 31, -5, "WOOD_LIGHT")
    for y in range(-3, 28, 4):                            # notches down the faces
        m.set(x, y, 4, "WOOD_DEEP"); m.set(x, y, -5, "WOOD_DEEP")
    m.set_pivot(0, 0, 0)
    return m


def door_lintel():
    """The beam over the doorway, the wall's thickness, carved on the outside with a running
    knot and a little sun in the middle; two doors' lintels join into one."""
    m = Model("door_lintel")
    m.box(-15, 33, -5, 14, 34, 4, "WOOD_DARK")
    for x in range(-15, 15):                              # running knot, over and under
        m.set(x, 33 + (1 if x % 2 == 0 else 0), 4, "WOOD")
    m.box(-2, 33, 4, 1, 34, 4, "HONEY")                   # a little carved sun
    m.set(-1, 34, 4, "HONEY_DARK"); m.set(0, 33, 4, "HONEY_DARK")
    m.set_pivot(0, 0, 0)
    return m


def _fruit_crate(name, colour, dark, leaf):
    """A crate of fruit heaped in big square fruit: a full layer and a smaller one off-centre."""
    m = Model(name)
    _crate(m, -3, 3, -3, 3, 3)
    m.box(-2, 1, -2, 2, 3, 2, dark)
    m.box(-2, 4, -2, -1, 5, -1, colour)                         # four big fruit in the top layer
    m.box(1, 4, -2, 2, 5, -1, colour)
    m.box(-2, 4, 1, -1, 5, 2, colour)
    m.box(1, 4, 1, 2, 5, 2, colour)
    m.box(0, 5, 0, 1, 6, 1, colour)                             # and one on top
    m.set(0, 7, 0, leaf)
    m.set_pivot(0, 0, 0)
    return m


def apple():
    return _fruit_crate("apple", "APPLE_RED", "APPLE_RED_DARK", "LEAF")


def orange():
    return _fruit_crate("orange", "ORANGE_FRUIT", "ORANGE_FRUIT_DARK", "LEAF_DARK")


ITEMS = [log, plank, stone, grain, flour, bread, berries, apple, orange]
FURNITURE = [workbench, oven, oven_fire, bed, bed_pillow, bed_blanket, table, chair,
             window_frame, lambda: window_shutter(-1), lambda: window_shutter(1),
             lambda: door_leaf(-1), lambda: door_leaf(1), lambda: door_jamb(-1), lambda: door_jamb(1), door_lintel]


def groups():
    return [("items", [f() for f in ITEMS]), ("furniture", [f() for f in FURNITURE])]
