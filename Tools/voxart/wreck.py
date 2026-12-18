"""Wrecked furniture and siege shots: what raiders leave behind, and what the engines throw.
Each wreck keeps the footprint and pivot of the piece it was, so it stands in the same place.
A fresh break shows the wood's pale inside (WOOD_LIGHT) on its ragged edge."""
from voxlib import Model
import things


def _splinter(m, cells):
    for (x, y, z) in cells:
        if (x, y, z) in m.v:
            m.set(x, y, z, "WOOD_LIGHT")


def bed_broken():
    """The bed after a raid, still standing where it was: the head board hacked down to ragged
    boards, a head post and a foot post snapped, the near rail broken through with its piece on
    the floor, the mattress slashed corner to corner with the straw coming out and a corner of it
    torn away over broken slats, the foot board smashed. No pillow, no blanket."""
    m = things.bed()
    m.name = "bed_broken"
    for (z0, z1, top) in ((-2, 0, 11), (1, 3, 5), (4, 6, 9), (7, 9, 4), (10, 11, 8)):   # the head board, hacked
        m.clear(-5, top + 1, z0, -4, 13, z1)
        if top < 11:
            m.box(-5, top, z0, -4, top, z1, "WOOD_LIGHT")
            m.clear(-5, top, z0, -4, top, z0)
    m.clear(-5, 9, 12, -3, 16, 14)                           # a head post snapped
    m.box(-5, 8, 12, -3, 8, 14, "WOOD"); m.set(-4, 9, 13, "WOOD_LIGHT"); m.set(-5, 9, 14, "WOOD_LIGHT")
    m.clear(22, 4, -5, 24, 7, -3)                            # and a foot post
    m.box(22, 3, -5, 24, 3, -3, "WOOD_LIGHT"); m.set(23, 4, -4, "WOOD_LIGHT")
    m.clear(7, 2, -5, 12, 5, -4)                             # the near rail broken through,
    for (x, y) in ((6, 5), (6, 3), (13, 4), (13, 2)):
        m.set(x, y, -5, "WOOD_LIGHT")
    m.clear(6, 4, -5, 6, 4, -5); m.clear(13, 5, -5, 13, 5, -5)
    m.box(6, 0, -5, 12, 0, -4, "WOOD"); m.set(12, 0, -5, "WOOD_LIGHT")    # its piece on the floor
    for k in range(13):                                      # the mattress slashed corner to corner
        x, z = 2 + k, -2 + k
        m.clear(x, 7, z, x + 2, 7, z)
        m.box(x, 6, z, x + 2, 6, z, "STRAW")
    for (x, z) in ((5, 0), (8, 3), (9, 5), (12, 8), (14, 10)):   # the straw coming out
        m.box(x, 7, z, x + 1, 7, z, "STRAW_LIGHT")
    m.box(6, 8, 2, 7, 8, 2, "STRAW"); m.box(11, 8, 7, 12, 8, 7, "STRAW")
    m.clear(17, 5, -3, 23, 7, 2)                             # a corner of it torn away,
    for z in range(-3, 3):
        m.set(16, 7, z, "CREAM_SHADE")
    m.clear(19, 4, -3, 21, 4, 0)                             # over broken slats
    m.set(18, 4, -2, "WOOD_LIGHT"); m.set(22, 4, -1, "WOOD_LIGHT")
    m.box(18, 5, -1, 20, 5, 1, "STRAW_SHADE")
    for (z0, z1, top) in ((-2, 1, 4), (2, 5, 6), (6, 8, 3), (9, 11, 5)):   # the foot board smashed
        m.clear(24, top + 1, z0, 24, 7, z1)
        m.box(24, top, z0, 24, top, z1, "WOOD_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def table_broken():
    """The table broken in two, nothing left leaning: one trestle stands with its half of the top,
    a corner board torn from it; the other trestle lies flat on the floor with its half of the
    top flat on it; the break ragged and pale on both, the stretcher snapped to a stub."""
    m = Model("table_broken")
    x0 = -4
    m.box(x0, 0, -4, x0 + 2, 0, 13, "WOOD_DARK")             # the trestle that stood
    m.box(x0, 1, -2, x0 + 2, 7, 11, "WOOD_DARK")
    m.clear(x0, 1, 2, x0 + 2, 3, 7)
    m.box(x0, 4, 3, x0 + 2, 4, 6, "WOOD_DARK")
    m.box(-1, 3, 4, 1, 4, 5, "WOOD"); m.box(1, 3, 4, 1, 4, 5, "WOOD_LIGHT")   # the stretcher's stub
    m.box(-5, 5, 4, -5, 5, 5, "WOOD_LIGHT")
    def half(xa, xb, y, strap):
        m.box(xa, y, -5, xb, y + 1, 14, "WOOD")
        for z in range(-5, 15):
            if ((z + 5) // 5) % 2 == 1:
                m.paint(xa, y, z, xb, y + 1, z, "WOOD_LIGHT")
        m.paint(strap, y + 1, -5, strap, y + 1, 14, "IRON_DARK")
        for z in (-3, 2, 7, 12):
            m.set(strap, y + 1, z, "IRON_LIGHT")
    half(-5, 2, 8, -3)                                       # its half of the top,
    for (z0, z1, x) in ((-5, -1, 3), (0, 4, 1), (5, 9, 3), (10, 14, 2)):     # broken board by board
        m.clear(x + 1, 8, z0, 2, 9, z1) if x < 2 else m.box(2, 8, z0, x, 9, z1, m.v[(0, 8, z0)])
        m.box(x, 8, z0, x, 9, z1, "WOOD_LIGHT")
    m.clear(-2, 8, 10, 3, 9, 14)                             # a corner board torn from it
    m.box(-2, 8, 10, -2, 9, 14, "WOOD_LIGHT")
    m.box(8, 0, -2, 14, 1, 11, "WOOD_DARK")                  # the other trestle, flat on the floor
    m.box(10, 1, 3, 12, 1, 6, "WOOD_DEEP")
    half(6, 14, 2, 12)                                       # its half of the top flat on it
    for (z0, z1, x) in ((-5, -1, 7), (0, 4, 5), (5, 9, 6), (10, 14, 8)):
        m.clear(5, 2, z0, x - 1, 3, z1)
        if x < 6:
            m.box(x, 2, z0, 5, 3, z1, m.v[(8, 2, z0)])
        m.box(x, 2, z0, x, 3, z1, "WOOD_LIGHT")
    m.box(3, 0, 11, 7, 0, 13, "WOOD_LIGHT")                  # the torn board on the floor
    m.set(3, 0, 12, "WOOD")
    m.set_pivot(0, 0, 0)
    return m


def chair_broken():
    """The chair kicked apart: a front leg knocked out and lying beside its stump, that corner of
    the seat gone, a back post snapped and the back board split to half."""
    m = things.chair()
    m.name = "chair_broken"
    m.clear(3, 1, 2, 4, 5, 3)                                # a front leg knocked out,
    m.set(3, 1, 2, "WOOD_LIGHT")
    m.clear(1, 6, 0, 4, 7, 3)                                # that corner of the seat gone
    _splinter(m, [(0, 7, 0), (0, 7, 2), (0, 7, 3), (1, 7, -1), (3, 7, -1)])
    m.clear(3, 11, -4, 4, 18, -3)                            # a back post snapped
    m.set(3, 11, -4, "WOOD_LIGHT")
    m.clear(0, 9, -4, 2, 16, -4)                             # the back board split
    m.box(0, 9, -4, 0, 11, -4, "WOOD")
    _splinter(m, [(-1, 15, -4), (0, 11, -4), (-1, 16, -4)])
    m.box(-1, 0, 4, 3, 1, 4, "WOOD_DARK")                    # the leg on the floor
    m.set(3, 1, 4, "WOOD_LIGHT")
    m.clear(4, 2, -3, 4, 2, 1)
    m.set_pivot(0, 0, 0)
    return m


def gate_broken():
    """The gate forced: its posts stand, a few boards hang ragged from the hinges, the rest lie
    on the ground with the brace."""
    m = Model("gate_broken")
    for x0 in (-5, 3):
        m.box(x0, 0, -1, x0 + 1, 8, 0, "WOOD_DARK")
        m.box(x0, 9, -1, x0 + 1, 9, 0, "WOOD_LIGHT")
    for x, top in ((-3, 7), (-2, 5), (-1, 3)):               # what hangs from the hinges
        m.box(x, 1, 0, x, top, 0, "WOOD" if x % 2 else "WOOD_LIGHT")
        m.set(x, top, 0, "WOOD_LIGHT")
    m.box(-3, 2, -1, -1, 2, -1, "WOOD_DARK")
    m.box(-4, 2, 0, -2, 2, 0, "IRON_DARK")                   # the low hinge holds
    m.box(-4, 7, 0, -4, 7, 0, "IRON_DARK")                   # the high one torn
    m.box(-1, 0, 2, 3, 0, 2, "WOOD")                         # boards on the ground
    m.box(0, 0, 3, 4, 0, 3, "WOOD_LIGHT")
    m.box(-2, 0, 4, 1, 0, 4, "WOOD")
    m.box(1, 1, 2, 2, 1, 3, "WOOD_DARK")                     # the brace across them
    m.set(3, 0, 2, "WOOD_LIGHT"); m.set(-2, 0, 4, "WOOD_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def door_leaf_broken(side=-1):
    """A leaf smashed in: its boards broken off at ragged heights, tallest by the hinge, the low
    iron strap still across them and bent free at its end."""
    m = Model("door_leaf_broken" + ("" if side < 0 else "_r"))
    d = 1 if side < 0 else -1
    tops = (things.DOOR_TOP, things.DOOR_TOP, 23, 13, 8, 4, 6, 10, 5, 1, 3, 12, 7)
    for i, top in enumerate(tops):
        m.box(i * d, -5, -1, i * d, top, 0, "WOOD_DEEP" if i % 5 == 4 else "WOOD_DARK")
        if top < things.DOOR_TOP:
            m.set(i * d, top, 0, "WOOD_LIGHT"); m.set(i * d, top, -1, "WOOD")
    for i in range(0, 9):                                    # the low strap
        for y in range(2, 6):
            if y <= tops[i]:
                m.set(i * d, y, 0, "CHARCOAL")
    for (dx, dy) in ((0, 1), (1, 1), (0, 2), (1, 2)):
        m.set((2 + dx) * d, 2 + dy, 0, "COAL_LIGHT")
    for i in range(0, 2):                                    # what is left of the high one
        for y in range(20, 24):
            m.set(i * d, y, 0, "CHARCOAL")
    m.set_pivot(0, 0, 0)
    return m


def ballista_bolt():
    """A ballista's bolt, flying along +z: a long pale shaft, a flat iron head narrowing in steps
    to a point, short stiff vanes at the tail."""
    m = Model("ballista_bolt")
    m.box(0, 0, -10, 1, 1, 5, "WOOD_LIGHT")
    m.paint(0, 0, -10, 1, 0, 5, "WOOD")
    m.box(0, 0, 4, 1, 1, 5, "IRON_DARK")                     # the socket
    for (z, half, col) in ((6, 2, "IRON_DARK"), (7, 2, "IRON"), (8, 1, "IRON"), (9, 1, "IRON"),
                           (10, 0, "IRON"), (11, 0, "IRON_LIGHT"), (12, 0, "IRON_LIGHT")):
        m.box(-half, 0, z, 1 + half, 1, z, col)             # the head, to a point
    m.box(0, 0, 13, 1, 0, 13, "IRON_LIGHT")
    for (z, w) in ((-10, 2), (-9, 2), (-8, 2), (-7, 1)):     # the vanes
        m.box(-w, 0, z, -1, 0, z, "CREAM"); m.box(2, 0, z, 1 + w, 0, z, "CREAM")
        m.box(0, 2, z, 1, 1 + w, z, "CREAM_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def catapult_stone():
    """A catapult's stone: a boulder half a block across, chipped at the corners, a crack across it."""
    m = Model("catapult_stone")
    things._lump(m, -3, 0, -3, 2, 5, 2, "STONE", top="STONE_LIGHT")
    m.paint(-3, 0, -3, 2, 1, 2, "STONE_DARK")
    for (x, y, z) in ((-1, 3, -3), (0, 3, -3), (0, 2, -3), (1, 2, -3), (2, 3, 0), (2, 3, 1), (2, 2, 1)):
        if (x, y, z) in m.v:
            m.set(x, y, z, "STONE_DARK")
    m.set_pivot(0, 0, 0)
    return m


# ---------------------------------------------------------------- proposals for the whole pieces

def door_leaf_framed(side=-1, wide=False):
    """Proposal A: a framed leaf. A dark frame of stiles and rails two thick, and sunk in it two
    panels of warm upright boards; short iron hinges, an iron pull on the middle rail."""
    width = 23 if wide else 13
    m = Model("door_leaf_framed" + ("_wide" if wide else "") + ("" if side < 0 else "_r"))
    d = 1 if side < 0 else -1
    top = things.DOOR_TOP
    for i in range(width):
        for y in range(-5, top + 1):
            frame = i < 2 or i > width - 3 or y < -2 or y > top - 3 or 12 <= y <= 14
            if frame:
                m.box(i * d, y, -1, i * d, y, 0, "WOOD_DARK")
            else:
                m.set(i * d, y, -1, "WOOD_LIGHT" if ((i - 2) // 3) % 2 else "WOOD")
    m.paint(0, top, -1, (width - 1) * d, top, 0, "WOOD")
    for y0 in (1, 23):                                       # the hinges
        m.box(0, y0, 0, 4 * d, y0 + 1, 0, "IRON_DARK")
        m.set(4 * d, y0, 0, "IRON"); m.set(4 * d, y0 + 1, 0, "IRON")
    m.box((width - 4) * d, 12, 1, (width - 3) * d, 14, 1, "IRON_DARK")          # the pull
    m.set((width - 4) * d, 13, 1, "IRON_LIGHT"); m.set((width - 3) * d, 13, 1, "IRON_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def door_leaf_grated(side=-1, wide=False):
    """The reinforced leaf: broad warm boards on two dark ledges with iron studs, a small barred
    window by its free edge (the two leaves make one in the middle), long pointed iron hinges, a ring."""
    width = 23 if wide else 13
    m = Model("door_leaf_grated" + ("_wide" if wide else "") + ("" if side < 0 else "_r"))
    d = 1 if side < 0 else -1
    top = things.DOOR_TOP
    e = width - 1
    for i in range(width):
        m.box(i * d, -5, -1, i * d, top, 0, "WOOD_DARK" if i % 4 == 3 else ("WOOD" if (i // 4) % 2 == 0 else "WOOD_LIGHT"))
    for y0 in (-1, 23):                                      # the ledges, studded
        m.paint(0, y0, 0, e * d, y0 + 3, 0, "WOOD_DARK")
        for i in range(1, width - 2, 4):
            m.box(i * d, y0 + 1, 0, (i + 1) * d, y0 + 2, 0, "IRON")
            m.set(i * d, y0 + 2, 0, "IRON_LIGHT")
    for y0 in (4, 19):                                       # the hinges, long and pointed
        m.paint(0, y0, 0, 6 * d, y0 + 1, 0, "IRON_DARK")
        m.set(7 * d, y0 if y0 == 4 else y0 + 1, 0, "IRON_DARK")
    m.clear((e - 4) * d, 12, -1, e * d, 17, 0)               # the window
    for i in (e - 4, e - 2, e):
        m.box(i * d, 12, -1, i * d, 17, -1, "IRON_DARK")     # its bars
    m.paint((e - 5) * d, 11, 0, e * d, 11, 0, "WOOD_DARK"); m.paint((e - 5) * d, 18, 0, e * d, 18, 0, "WOOD_DARK")
    m.paint((e - 5) * d, 11, 0, (e - 5) * d, 18, 0, "WOOD_DARK")
    for (x, y) in ((e - 2, 6), (e - 2, 9), (e - 3, 7), (e - 3, 8), (e - 1, 7), (e - 1, 8)):   # a ring to pull
        m.set(x * d, y, 1, "IRON_DARK")
    m.set_pivot(0, 0, 0)
    return m


def gate_sturdy():
    """Proposal A: the same low gate made heavy. Thick capped posts bound with iron, a leaf of
    boards in a dark frame with a brace corner to corner, two broad hinges, a latch."""
    m = Model("gate_sturdy")
    for x0 in (-5, 3):
        m.box(x0, 0, -1, x0 + 1, 9, 0, "WOOD_DARK")
        m.box(x0, 10, -1, x0 + 1, 10, 0, "WOOD")
        m.paint(x0, 7, -1, x0 + 1, 7, 0, "IRON_DARK")
    for x in range(-3, 3):
        m.box(x, 1, -1, x, 8, -1, "WOOD" if ((x + 3) // 2) % 2 == 0 else "WOOD_LIGHT")   # the boards
    m.box(-3, 1, 0, 2, 1, 0, "WOOD_DARK"); m.box(-3, 8, 0, 2, 8, 0, "WOOD_DARK")         # the frame
    m.box(-3, 1, 0, -3, 8, 0, "WOOD_DARK"); m.box(2, 1, 0, 2, 8, 0, "WOOD_DARK")
    m.box(-3, 4, 0, 2, 5, 0, "WOOD_DARK")                    # and its middle rail
    for y in (1, 8):
        m.box(-3, y, 0, -2, y, 0, "IRON_DARK")               # hinges, flush
    m.set(2, 5, 0, "IRON"); m.set(2, 4, 0, "IRON_DARK")      # the latch
    m.set_pivot(0, 0, 0)
    return m


def gate_palisade():
    """Proposal B: a tall gate, two blocks high, for a wall that means to keep raiders out: posts
    with pointed heads, a leaf of stakes cut to points, two dark ledges and iron bands, a bar."""
    m = Model("gate_palisade")
    for x0 in (-5, 3):
        m.box(x0, 0, -1, x0 + 1, 19, 0, "WOOD_DARK")
        m.box(x0, 20, -1, x0 + 1, 20, 0, "WOOD")
        m.paint(x0, 3, -1, x0 + 1, 3, 0, "IRON_DARK"); m.paint(x0, 15, -1, x0 + 1, 15, 0, "IRON_DARK")
    for x in range(-3, 3):
        pair = (x + 3) // 2
        top = 17 if pair == 1 else 16
        m.box(x, 1, -1, x, top, -1, "WOOD" if pair % 2 == 0 else "WOOD_LIGHT")           # the stakes
        if (x + 3) % 2 == 0:
            m.set(x, top + 1, -1, "WOOD_LIGHT")              # cut to points
    for y in (4, 13):
        m.box(-3, y, 0, 2, y + 1, 0, "WOOD_DARK")            # the ledges
        m.box(-3, y, 0, -2, y, 0, "IRON_DARK")               # hinges, flush
    m.box(-3, 8, 0, 2, 9, 0, "WOOD_DEEP")                    # the bar
    m.set(2, 9, 0, "IRON"); m.set(2, 8, 0, "IRON_DARK")
    m.set_pivot(0, 0, 0)
    return m


def _joined(name, parts):
    m = Model(name)
    for (model, (dx, dy, dz)) in parts:
        for (x, y, z), col in model.v.items():
            m.v[(x + dx, y + dy, z + dz)] = col
    return m


def doorway(leaf):
    """A whole door as it stands in a wall, for looking at: jambs, beam and both leaves shut."""
    return _joined("doorway", [(things.door_jamb(-1), (0, 0, 0)), (things.door_jamb(1), (0, 0, 0)),
                               (things.door_beam(), (0, 0, 0)), (leaf(-1), (-13, 0, 3)), (leaf(1), (12, 0, 3))])


_WOODS = None


def smashed(leaf, tops):
    """A leaf smashed in: each upright voxel column, counted from the hinge, broken off at its
    height in `tops` (repeating), the break pale where it is wood."""
    global _WOODS
    if _WOODS is None:
        import voxlib
        _WOODS = {voxlib.c(n) for n in ("WOOD", "WOOD_DARK", "WOOD_DEEP", "WOOD_LIGHT")}
    m = Model(leaf.name + "_broken")
    for (x, y, z), col in leaf.v.items():
        if y <= tops[abs(x) % len(tops)]:
            m.v[(x, y, z)] = col
    for (x, y, z) in list(m.v):
        if (x, y + 1, z) not in m.v and y < things.DOOR_TOP and z <= 0:
            if (x, y + 1, z) in leaf.v and m.v[(x, y, z)] in _WOODS:
                m.set(x, y, z, "WOOD_LIGHT")
    m.pivot = leaf.pivot
    return m


T = things.DOOR_TOP
HACKED = (T, T, T, 24, 24, 13, 13, 8, 8, 5, 5, 10, 10)          # a leaf mostly gone, tallest by the hinge
HOLED = (T, T, T, T, 26, 26, 21, 21, 16, 16, 19, 19, 23)         # one with its free corner torn off
HACKED_WIDE = (T, T, T, 25, 25, 25, 14, 14, 14, 8, 8, 8, 4, 4, 4, 7, 7, 7, 11, 11, 5, 5, 9)
HOLED_WIDE = (T, T, T, T, T, T, T, 27, 27, 27, 22, 22, 22, 17, 17, 17, 20, 20, 20, 24, 24, 15, 15)


def doorway_broken(leaf):
    return _joined("doorway_broken", [(things.door_jamb(-1), (0, 0, 0)), (things.door_jamb(1), (0, 0, 0)),
                                      (things.door_beam(), (0, 0, 0)), (smashed(leaf(-1), HACKED), (-13, 0, 3)),
                                      (smashed(leaf(1), HOLED), (12, 0, 3))])


def great_door(leaf, broken=False):
    """Two doors side by side made one: five blocks wide, the jambs between them gone, the beam
    run on, one wide leaf each, hinged on the outer side."""
    l, r = leaf(-1, True), leaf(1, True)
    if broken:
        l, r = smashed(l, HACKED_WIDE), smashed(r, HOLED_WIDE)
    return _joined("great_door", [(things.door_jamb(-1), (0, 0, 0)), (things.door_beam(False, True), (0, 0, 0)),
                                  (l, (-13, 0, 3)), (things.door_jamb(1), (20, 0, 0)),
                                  (things.door_beam(True, False), (20, 0, 0)), (r, (32, 0, 3))])


WRECKS = [bed_broken, table_broken, chair_broken, gate_broken, lambda: door_leaf_broken(-1), lambda: door_leaf_broken(1)]
SHOTS = [ballista_bolt, catapult_stone]


if __name__ == "__main__":
    import sys, icons
    out = sys.argv[1] if len(sys.argv) > 1 else "wreck_sheet.png"
    doors = [("atual", doorway(things.door_leaf)), ("A: almofadada", doorway(door_leaf_framed)), ("B: tabuas e grade", doorway(door_leaf_grated)),
             ("atual arrombada", doorway_broken(things.door_leaf)), ("A arrombada", doorway_broken(door_leaf_framed)), ("B arrombada", doorway_broken(door_leaf_grated)),
             ("atual dupla", great_door(things.door_leaf)), ("A dupla", great_door(door_leaf_framed)), ("A dupla arrombada", great_door(door_leaf_framed, True))]
    icons.sheet([icons.icon(m, size=520) for _, m in doors], [l for l, _ in doors], out.replace(".png", "-portas.png"), per_row=3)
    pairs = [("portao atual", things.gate()), ("portao A: reforcado", gate_sturdy()),
             ("portao B: alto, de estacas", gate_palisade()), ("virote da balista", ballista_bolt()),
             ("cama", things.bed()), ("cama quebrada", bed_broken()),
             ("mesa", things.table()), ("mesa quebrada", table_broken())]
    images = [icons.icon(model, size=360) for _, model in pairs]
    icons.sheet(images, [label for label, _ in pairs], out, per_row=4)
    print("ok", out)
