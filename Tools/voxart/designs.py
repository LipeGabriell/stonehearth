"""Proposals: more designs for the carpenter. Carved doors, small tables, tiers of table, bed and
chair. Nothing here is built into the game yet; run it to draw the sheets."""
from voxlib import Model
import things, wreck

T = things.DOOR_TOP


def _relief(m, d, cells, col="WOOD_DARK"):
    for (i, y) in cells:
        m.set(i * d, y, 0, col)


def _framed(name, side, wide):
    m = wreck.door_leaf_framed(side, wide)
    m.name = name + ("_wide" if wide else "") + ("" if side < 0 else "_r")
    return m, (1 if side < 0 else -1), (11 if wide else 6)


def door_leaf_diamond(side=-1, wide=False):
    """The framed leaf, carved: a diamond standing out of each panel, a stud at its heart."""
    m, d, c = _framed("door_leaf_diamond", side, wide)
    for cy in (5, 21):
        _relief(m, d, [(c + dx, cy + dy) for dx in range(-4, 5) for dy in range(-5, 6)
                       if abs(dx) + (abs(dy) * 4 + 2) // 5 == 4])
        _relief(m, d, [(c + dx, cy + dy) for dx in (-1, 0, 1) for dy in (-1, 0, 1) if abs(dx) + abs(dy) < 2], "WOOD_LIGHT")
    return m


def door_leaf_arched(side=-1, wide=False):
    """The framed leaf, carved: the upper panel cut as an arch, a saltire across the lower."""
    m, d, c = _framed("door_leaf_arched", side, wide)
    lo, hi = 2, (20 if wide else 10)
    inside = lambda i, y: (abs(i - c) <= 2 and y <= 23) or (abs(i - c) <= 1 and y == 24) or (i == c and y == 25)
    _relief(m, d, [(i, y) for i in range(lo, hi + 1) for y in range(15, T - 2) if not inside(i, y)])
    _relief(m, d, [(c, y) for y in range(15, 24)], "WOOD")                      # a mullion in the arch
    _relief(m, d, [(i, y) for i in range(c - 4, c + 5) for y in range(-2, 12)
                   if abs(i - c) == (abs(2 * y - 9) * 4 + 6) // 13])
    return m


_SPIRAL = ("#########", "........#", "#######.#", "#.....#.#", "#.###.#.#", "#.#...#.#", "#.#####.#", "#.......#", "#########")


def door_leaf_knot(side=-1, wide=False):
    """The framed leaf, carved in the old way: a square knot in each panel, the frame notched."""
    m, d, c = _framed("door_leaf_knot", side, wide)
    for y0 in (0, 17):
        _relief(m, d, [(c - 4 + k, y0 + 8 - r) for r, row in enumerate(_SPIRAL) for k, ch in enumerate(row) if ch == "#"], "WOOD_DARK")
    for y in range(-4, T, 4):                                                   # the frame notched
        for i in (0, 22 if wide else 12):
            m.set(i * d, y, 0, "WOOD"); m.set(i * d, y + 1, 0, "WOOD")
    return m


def doorway(leaf, frieze=True):
    m = wreck.doorway(leaf)
    if frieze:                                               # a zigzag cut along the beam
        for x in range(-10, 10):
            k = (x + 10) % 4
            m.set(x, 32 + (0 if k in (0, 3) else 1), 5, "WOOD_LIGHT")
    return m


# ------------------------------------------------------------------ the door's surround, detailed

def _jamb_tools(m, side):
    mx = lambda x: x if side < 0 else -1 - x
    def box(x0, y0, z0, x1, y1, z1, col):
        a, b = sorted((mx(x0), mx(x1)))
        m.box(a, y0, z0, b, y1, z1, col)
    def clear(x0, y0, z0, x1, y1, z1):
        a, b = sorted((mx(x0), mx(x1)))
        m.clear(a, y0, z0, b, y1, z1)
    return box, clear


def door_jamb_carved(side, iron=False):
    """The plain jamb, worked: a plinth in two steps under a pale moulding, the post's face sunk
    in a long panel with studs standing in it, a ring above and below, a collar stepping out to
    the capital, and the capital with a cornice and a boss in its sunk square.
    With iron, the post is bound by a riveted band and the capital's corners are plated."""
    m = things.door_jamb(side); m.name = "door_jamb_carved" + ("_iron" if iron else "") + ("_left" if side < 0 else "_right")
    box, clear = _jamb_tools(m, side)
    box(-15, -5, 5, -12, -4, 8, "WOOD_DEEP")                 # the plinth, two steps
    box(-15, -3, 5, -12, -2, 7, "WOOD")
    box(-15, -1, 5, -12, -1, 7, "WOOD_LIGHT")                # its moulding
    box(-15, 1, 5, -12, 1, 7, "WOOD"); box(-15, 26, 5, -12, 26, 7, "WOOD")       # the rings
    clear(-14, 3, 6, -13, 24, 6)                             # the sunk panel
    box(-14, 3, 5, -13, 24, 5, "WOOD_DEEP")
    for y in range(5, 23, 6):                                # studs standing in it
        box(-14, y, 6, -13, y + 1, 6, "WOOD_LIGHT")
    box(-15, 28, 5, -12, 29, 7, "WOOD"); box(-15, 30, 5, -12, 30, 8, "WOOD_LIGHT")   # the collar
    box(-15, 34, -9, -11, 34, 8, "WOOD_LIGHT")               # the capital's cornice
    for z in (8, -9):
        box(-13, 32, z, -13, 33, z, "WOOD_LIGHT")            # the boss
    if iron:
        for y in (14,):
            box(-15, y, 5, -12, y + 2, 7, "IRON_DARK")
            for x in (-15, -12):
                box(x, y + 1, 7, x, y + 1, 7, "IRON_LIGHT")
        for x in (-15, -11):
            for y in (31, 34):
                box(x, y, 8, x, y, 8, "IRON_DARK")
    return m


def door_head_carved(iron=False, joined_left=False, joined_right=False):
    """The beam, worked: a pale cornice, a zigzag cut along it, teeth under, and (on a door that
    stands alone) a keystone proud in the middle with a diamond on it. With iron, straps at its ends."""
    m = things.door_beam(joined_left, joined_right)
    m.name = "door_head_carved" + ("_iron" if iron else "") + ("_l" if joined_left else "") + ("_r" if joined_right else "")
    x0 = -5 if joined_left else -10
    x1 = 14 if joined_right else 9
    m.paint(x0, 34, -6, x1, 34, 5, "WOOD_LIGHT")
    for x in range(x0, x1 + 1):
        k = (x + 10) % 4
        m.set(x, 32 + (0 if k in (0, 3) else 1), 5, "WOOD")
        if x % 2 == 0:
            m.set(x, 31, 5, "WOOD_DEEP")
    if not (joined_left or joined_right):
        m.box(-3, 31, 5, 2, 34, 6, "WOOD")                   # the keystone
        m.paint(-3, 34, 5, 2, 34, 6, "WOOD_LIGHT")
        for (x, y) in ((-1, 32), (0, 32), (-1, 33), (0, 33)):
            m.set(x, y, 6, "CLOTH" if not iron else "IRON")
    if iron:
        for x in ([] if joined_left else [-9]) + ([] if joined_right else [7]):
            m.box(x, 31, 5, x + 1, 34, 5, "IRON_DARK"); m.set(x, 33, 5, "IRON_LIGHT")
    return m


def doorway_carved(leaf, iron=False):
    return wreck._joined("doorway", [(door_jamb_carved(-1, iron), (0, 0, 0)), (door_jamb_carved(1, iron), (0, 0, 0)),
                                     (door_head_carved(iron), (0, 0, 0)), (leaf(-1), (-13, 0, 3)), (leaf(1), (12, 0, 3))])


# ------------------------------------------------------------------ tables, one block

def _top(m, x0, z0, x1, z1, band=3):
    m.box(x0, 8, z0, x1, 9, z1, "WOOD")
    for z in range(z0, z1 + 1):
        if ((z - z0) // band) % 2:
            m.paint(x0, 8, z, x1, 9, z, "WOOD_LIGHT")


def small_table_rough():
    """Tier 1: four square legs braced low, a top of three boards."""
    m = Model("small_table_1")
    for x in (-4, 2):
        for z in (-4, 2):
            m.box(x, 0, z, x + 1, 7, z + 1, "WOOD_DARK")
    m.box(-2, 2, -4, 1, 2, -4, "WOOD_DARK"); m.box(-2, 2, 3, 1, 2, 3, "WOOD_DARK")
    _top(m, -5, -5, 4, 4, 4)
    return m.set_pivot(0, 0, 0)


def small_table():
    """Tier 2: a thick post on a cross foot, a bracket under the top, an iron strap across it."""
    m = Model("small_table_2")
    m.box(-4, 0, -1, 3, 0, 0, "WOOD_DARK"); m.box(-1, 0, -4, 0, 0, 3, "WOOD_DARK")
    m.box(-2, 1, -2, 1, 6, 1, "WOOD_DARK"); m.paint(-2, 3, -2, 1, 3, 1, "WOOD_DEEP")
    m.box(-3, 7, -3, 2, 7, 2, "WOOD_DARK")
    _top(m, -5, -5, 4, 4, 5)
    m.paint(-1, 9, -5, 0, 9, 4, "IRON_DARK"); m.paint(-1, 8, -5, 0, 8, -5, "IRON_DARK"); m.paint(-1, 8, 4, 0, 8, 4, "IRON_DARK")
    for z in (-3, 2):
        m.set(-1, 9, z, "IRON_LIGHT"); m.set(0, 9, z, "IRON_LIGHT")
    return m.set_pivot(0, 0, 0)


def small_table_fine():
    """Tier 3: legs with pale feet and an apron, a top bordered dark, a runner of cloth across it."""
    m = Model("small_table_3")
    for x in (-4, 2):
        for z in (-4, 2):
            m.box(x, 0, z, x + 1, 5, z + 1, "WOOD_DARK"); m.box(x, 0, z, x + 1, 0, z + 1, "WOOD_LIGHT")
    m.box(-4, 6, -4, 3, 7, 3, "WOOD_DARK"); m.clear(-3, 6, -3, 2, 7, 2)
    for x in (-1, 0):
        m.set(x, 6, 3, "WOOD_LIGHT"); m.set(x, 6, -4, "WOOD_LIGHT")
    m.box(-5, 8, -5, 4, 9, 4, "WOOD_DARK"); m.box(-4, 9, -4, 3, 9, 3, "WOOD_LIGHT"); m.box(-3, 9, -3, 2, 9, 2, "WOOD")
    m.box(-5, 9, -2, 4, 9, 1, "CLOTH"); m.paint(-5, 9, -2, 4, 9, -2, "CLOTH_SHADE"); m.paint(-5, 9, 1, 4, 9, 1, "CLOTH_SHADE")
    for x in (-5, 4):
        m.box(x, 7, -2, x, 8, 1, "CLOTH"); m.paint(x, 7, -2, x, 7, 1, "CLOTH_SHADE")
    return m.set_pivot(0, 0, 0)


# ------------------------------------------------------------------ tables, two by two

def table_rough():
    """Tier 1: four heavy legs, a top of rough boards of uneven length, no iron."""
    m = Model("table_1")
    for x in (-4, 11):
        for z in (-4, 11):
            m.box(x, 0, z, x + 2, 7, z + 2, "WOOD_DARK"); m.paint(x, 0, z, x + 2, 0, z + 2, "WOOD_DEEP")
    m.box(-3, 3, 4, 12, 4, 5, "WOOD_DARK")
    m.box(-5, 8, -5, 14, 9, 14, "WOOD")
    for k, z in enumerate(range(-5, 15, 4)):
        if k % 2:
            m.paint(-5, 8, z, 14, 9, z + 3, "WOOD_LIGHT")
        m.clear(-5 if k % 2 else 14, 8, z, -5 if k % 2 else 14, 9, z + 3)          # uneven ends
    return m.set_pivot(0, 0, 0)


def table_fine():
    """Tier 3: the trestle table with its top bordered dark and a long runner of cloth down it."""
    m = things.table(); m.name = "table_3"
    for x in (-5, 14):
        m.paint(x, 8, -5, x, 9, 14, "WOOD_DARK")
    for z in (-5, 14):
        m.paint(-5, 8, z, 14, 9, z, "WOOD_DARK")
    m.box(-5, 9, 2, 14, 9, 7, "CLOTH"); m.paint(-5, 9, 2, 14, 9, 2, "CLOTH_SHADE"); m.paint(-5, 9, 7, 14, 9, 7, "CLOTH_SHADE")
    for x in (-5, 14):
        m.box(x, 6, 2, x, 8, 7, "CLOTH"); m.paint(x, 6, 2, x, 6, 7, "CLOTH_SHADE")
    for x in range(-3, 14, 4):
        m.box(x, 9, 4, x, 9, 5, "CLOTH_SHADE")
    return m.set_pivot(0, 0, 0)


# ------------------------------------------------------------------ beds

def bed_cot():
    """Tier 1: a cot. Four short legs, plain rails, a low plank at the head, a sack of straw."""
    m = Model("bed_1")
    for x in (-5, 23):
        for z in (-5, 13):
            m.box(x, 0, z, x + 1, 5, z + 1, "WOOD_DARK")
    for z in (-5, 14):
        m.box(-3, 3, z, 22, 4, z, "WOOD_DARK")
    m.box(-5, 3, -3, -5, 10, 12, "WOOD"); m.paint(-5, 10, -3, -5, 10, 12, "WOOD_LIGHT")
    m.box(-5, 6, 3, -5, 10, 5, "WOOD_LIGHT")
    m.box(-3, 4, -3, 23, 4, 12, "WOOD_DARK")
    m.box(-3, 5, -3, 23, 7, 12, "SACK"); m.paint(-3, 5, -3, 23, 5, 12, "SACK_SHADE")
    for x in (3, 12, 20):                                    # its seams
        m.paint(x, 7, -3, x, 7, 12, "SACK_SHADE")
    m.box(22, 6, 2, 23, 7, 4, "STRAW")                       # straw at a burst corner
    return m.set_pivot(0, 0, 0)


def bed_fine():
    """Tier 3: the bed made grand. Taller head posts capped in bronze, a high head board crowned
    in steps with a diamond of cloth set in it, the rails carved, the foot board inlaid."""
    m = things.bed(); m.name = "bed_3"
    for z0 in (-5, 12):
        m.clear(-5, 14, z0, -3, 16, z0 + 2)
        m.box(-5, 14, z0, -3, 18, z0 + 2, "WOOD_DARK"); m.paint(-5, 15, z0, -3, 15, z0 + 2, "WOOD_DEEP")
        m.box(-5, 19, z0, -3, 19, z0 + 2, "WOOD")
        m.box(-5, 20, z0, -3, 20, z0 + 2, "BRONZE"); m.box(-4, 21, z0 + 1, -4, 21, z0 + 1, "BRONZE_DARK")
    m.box(-5, 12, -2, -4, 16, 11, "WOOD")
    m.planks(-5, 12, -2, -4, 16, 11, along="x", width=3, tones=("WOOD", "WOOD_LIGHT"), edge=None)
    m.box(-5, 17, 0, -4, 17, 9, "WOOD_DARK"); m.box(-5, 18, 2, -4, 18, 7, "WOOD"); m.box(-5, 19, 4, -4, 19, 5, "WOOD_LIGHT")
    for dz in range(-3, 4):                                  # the diamond set in the head board
        for dy in range(-3, 4):
            if abs(dz) + abs(dy) <= 3:
                m.set(-4, 12 + dy, 4 + dz + (1 if dz >= 0 else 0), "CLOTH" if abs(dz) + abs(dy) < 3 else "WOOD_DARK")
    for z in (-5, 14):                                       # the rails carved
        for x in range(0, 21, 4):
            m.box(x, 3, z, x + 1, 4, z, "WOOD_LIGHT")
    for z in range(0, 10, 3):
        m.box(24, 4, z, 24, 5, z + 1, "CLOTH")               # the foot board inlaid
    return m.set_pivot(0, 0, 0)


# ------------------------------------------------------------------ chairs

def stool():
    """Tier 1: a stool. Four legs braced low and a thick seat."""
    m = Model("chair_0")
    for x in (-4, 2):
        for z in (-4, 2):
            m.box(x, 0, z, x + 1, 5, z + 1, "WOOD_DARK")
    m.box(-2, 2, -4, 1, 2, -4, "WOOD_DARK"); m.box(-2, 2, 3, 1, 2, 3, "WOOD_DARK")
    m.box(-4, 2, -2, -4, 2, 1, "WOOD_DARK"); m.box(3, 2, -2, 3, 2, 1, "WOOD_DARK")
    m.box(-4, 6, -4, 3, 7, 3, "WOOD")
    for z in range(-4, 4):
        if ((z + 4) // 3) % 2:
            m.paint(-4, 6, z, 3, 7, z, "WOOD_LIGHT")
    return m.set_pivot(0, 0, 0)


def chair_inlaid():
    """Tier 3: the chair made fine without taking any room from who sits: a diamond of cloth let
    into the back board, a pale line along the seat's front, a crest stepping up between the knobs."""
    m = things.chair(); m.name = "chair_fine"
    for (x, y) in ((0, 14), (-1, 13), (0, 13), (1, 13), (-2, 12), (-1, 12), (0, 12), (1, 12), (2, 12), (-1, 11), (0, 11), (1, 11), (0, 10)):
        m.set(x, y, -4, "CLOTH" if abs(x) + abs(y - 12) < 2 else "CLOTH_SHADE")
    m.paint(-4, 7, 3, 4, 7, 3, "WOOD_LIGHT")
    m.box(-2, 17, -4, 2, 17, -4, "WOOD_DARK"); m.box(-1, 18, -4, 1, 18, -4, "WOOD")
    return m.set_pivot(0, 0, 0)


LEAVES = [things.door_leaf, wreck.door_leaf_framed, door_leaf_knot, door_leaf_diamond, door_leaf_arched, wreck.door_leaf_grated]


def models():
    """Every model here that the game draws (furniture/...)."""
    out = []
    for leaf in LEAVES:
        for wide in (False, True):
            for side in (-1, 1):
                whole = leaf(side, wide)
                if leaf is not things.door_leaf:
                    out.append(whole)
                tops = (wreck.HACKED_WIDE if side < 0 else wreck.HOLED_WIDE) if wide else (wreck.HACKED if side < 0 else wreck.HOLED)
                out.append(wreck.smashed(whole, tops))
    for iron in (False, True):
        out += [door_jamb_carved(-1, iron), door_jamb_carved(1, iron)]
        out += [door_head_carved(iron, jl, jr) for jl in (False, True) for jr in (False, True)]
    out += [small_table_rough(), small_table(), small_table_fine(), table_rough(), table_fine(), bed_cot(), bed_fine(), stool(), chair_inlaid(),
            wreck.bed_broken(), wreck.table_broken(), wreck.chair_broken(), wreck.gate_broken(), wreck.ballista_bolt(), wreck.catapult_stone()]
    return out


if __name__ == "__main__":
    import sys, icons
    out = sys.argv[1]
    def page(name, pairs, size, per_row):
        icons.sheet([icons.icon(m, size=size) for _, m in pairs], [l for l, _ in pairs], out + name, per_row=per_row)
    page("portas-entalhadas.png", [("A lisa (da rodada anterior)", wreck.doorway(wreck.door_leaf_framed)),
                                   ("entalhe: losangos", doorway(door_leaf_diamond)),
                                   ("entalhe: arco e cruz", doorway(door_leaf_arched)),
                                   ("entalhe: no quadrado", doorway(door_leaf_knot))], 520, 4)
    page("moveis.png", [("mesinha 1: tosca", small_table_rough()), ("mesinha 2: comum", small_table()), ("mesinha 3: fina", small_table_fine()), ("banco", stool()),
                        ("mesa 1: tosca", table_rough()), ("mesa 2: atual", things.table()), ("mesa 3: fina", table_fine()), ("cadeira atual", things.chair()),
                        ("cama 1: catre", bed_cot()), ("cama 2: atual", things.bed()), ("cama 3: fina", bed_fine())], 360, 4)
    page("batentes.png", [("batente atual", wreck.doorway(door_leaf_knot)), ("batente trabalhado", doorway_carved(door_leaf_knot)),
                          ("trabalhado, porta lisa", doorway_carved(wreck.door_leaf_framed)),
                          ("com ferro, porta reforcada", doorway_carved(wreck.door_leaf_grated, True))], 620, 4)
    print("ok")
