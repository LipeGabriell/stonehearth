"""
Trees and bushes. Oaks are built at one voxel per terrain block, as Stonehearth builds its trees,
from boxes the game also reads for its blocks (see the oaks section below). Pines (still the old
ones, authored at a quarter of a block per voxel, drawn 2.5 times a model voxel) are thick square
tiers. Bushes are at a fifth of a block per voxel. Shapes are blocky boxes in clean tones, no
speckle.
"""
import math
import random
import zlib

from voxlib import Model

Q = 4  # voxels per block


SIZES = {
    #          trunk  trunk   crown radius  crown extra
    #          cols   height  (cols)        height
    "small":   (1,    3,      1,            0),
    "medium":  (1,    5,      2,            0),
    "large":   (2,    7,      3,            1),
    "ancient": (3,    10,     4,            2),
}


def _cube(cells, x0, y0, z0, x1, y1, z1):
    for x in range(x0, x1 + 1):
        for y in range(y0, y1 + 1):
            for z in range(z0, z1 + 1):
                cells.add((x, y, z))


def _paint(m, cells, pal, under=2):
    """Colour a shape by where each voxel faces: open above is the light tone (the tops), within
    `under` rows of open air below is the dark tone (undersides, overhangs), the rest the middle
    tone. Three clean tones, no speckle: the look comes from the big blocks."""
    col, dark, light = pal
    for (x, y, z) in cells:
        if (x, y + 1, z) not in cells:
            c = light
        elif any((x, y - k, z) not in cells for k in range(1, under + 1)):
            c = dark
        else:
            c = col
        m.set(x, y, z, c)


def _trunk(m, w, h, root=0):
    """A square trunk w voxels across (odd, centred on the pivot), h tall, in one bark tone; big
    trees stand on one root block on each side (root voxels out and twice that tall), no steps."""
    r = w // 2
    m.box(-r, 0, -r, r, h - 1, r, "BARK")
    if root:
        t = 1 if w < 7 else 2
        for (dx, dz) in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            if dx:
                x0, x1 = sorted((dx * (r + 1), dx * (r + root)))
                m.box(x0, 0, -t, x1, 2 * root - 1, t, "BARK_DARK")
            else:
                z0, z1 = sorted((dz * (r + 1), dz * (r + root)))
                m.box(-t, 0, z0, t, 2 * root - 1, z1, "BARK_DARK")


BUSH_BERRIES = [
    [(2, 1, -1), (2, 2, 1), (-2, 1, 1), (-2, 2, -1), (1, 1, 2), (-1, 2, 2), (0, 1, -2), (1, 2, -2), (0, 3, 0), (-2, 3, 1)],
    [(2, 2, 0), (2, 1, -2), (-2, 1, 0), (-2, 2, 2), (0, 2, 2), (-1, 1, 2), (1, 1, -2), (-1, 2, -2), (1, 3, -1), (-1, 3, 0)],
]


def bush(variant):
    """A berry bush a block across, at a fifth of a block per voxel (the game draws it twice a
    model voxel): a wide low block and one on top shifted to a side, the berries big square dots
    on its faces. It is drawn while it bears (foraging takes the whole bush)."""
    m = Model(f"bush_{variant}")
    cells = set()
    _cube(cells, -2, 0, -2, 2, 2, 2)
    o = 1 if variant % 2 else -1
    _cube(cells, -1 + o, 3, -1, 1 + o if o < 0 else 2, 3, 1)
    _paint(m, cells, ("OAK", "OAK_DARK", "OAK_LIGHT"), under=1)
    for (x, y, z) in BUSH_BERRIES[variant % 2]:
        if (x, y, z) in cells:
            m.set(x, y, z, "PLUM" if y >= 2 else "PLUM_DARK")
    m.set_pivot(0, 0, 0)
    return m


def mushroom(variant):
    """A clump of cave mushrooms, a fifth of a block per voxel like the bushes: two or three
    stout stems in cream, rust-red caps in big blocks (lighter top, darker rim), no dots."""
    m = Model(f"mushroom_{variant}")
    stems = [(-1, 0, 3, 2), (2, 1, 2, 1)] if variant == 0 else [(0, -1, 3, 2), (-2, 1, 2, 1), (2, 2, 1, 1)]
    for (x, z, h, cap) in stems:
        m.box(x, 0, z, x, h - 1, z, "CREAM_SHADE")
        m.box(x - cap, h, z - cap, x + cap, h, z + cap, "TERRACOTTA_DARK")
        if cap > 1:
            m.box(x - cap + 1, h + 1, z - cap + 1, x + cap - 1, h + 1, z + cap - 1, "TERRACOTTA")
        else:
            m.set(x, h + 1, z, "TERRACOTTA")
    m.set_pivot(0, 0, 0)
    return m


def sapling():
    """A young tree just planted, a fifth of a block per voxel: a thin stem and two leaf blocks."""
    m = Model("sapling")
    m.box(0, 0, 0, 0, 5, 0, "BARK")
    m.box(-2, 4, -1, -1, 5, 0, "OAK_LIGHT")
    m.box(1, 6, 0, 2, 7, 1, "OAK")
    m.box(-1, 7, -1, 0, 8, 0, "OAK_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def groups():
    """Every tree in two halves (wood, crown: the crown sways in the wind), the bushes, the
    fruit and the ground cover."""
    parts = []
    for name, sizes, plan in KINDS:
        for size in sizes:
            for v in range(VARIANTS):
                t = plan(size, v)
                parts.append(t.model(f"{name}_{size}_{v}_wood", part="wood"))
                parts.append(t.model(f"{name}_{size}_{v}_crown", part="crown"))
    return [("flora", parts + [bush(v) for v in range(2)] + [mushroom(v) for v in range(2)] + [sapling()] + [fruit_model("apple"), fruit_model("orange")] + ground_cover())]


# ------------------------------------------------------------------ oaks at 1:1
# Stonehearth builds its trees at one voxel per terrain block, and so do these oaks: the model's
# voxels are the world's blocks. Each oak is a list of boxes, built in the order of the art
# direction: the trunk (prismatic, a wider lower part and a narrower upper one, root blocks at its
# foot), the branches (beams along the grid: straight out, then straight up; two blocks thick
# near the trunk on the big trees, one further out; secondary branches off the main ones), and
# the leaf masses (big boxes on the branch ends, overlapping into one crown, gaps that show the
# branches). The look chosen was "C, tall": a lower tier of masses on the low branches, the trunk
# showing above them, the main mass high on the trunk with a high branch's mass beside it, small
# masses on top. The game reads the same boxes (TreeShapes.cs, written by build.py) for the
# blocks: wood is log, masses are leaves. The pivot is the trunk's corner voxel; the trunk spans
# x, z 0..w-1.

# One green per mass (the game's light shades its top, sides and underside as planes): the low
# masses darkest, the main mass in the middle, the small masses on top the lightest.
LOWER, UPPER, CROWN = "OAK_DARK", "OAK", "OAK_LIGHT"
WOOD, LEAVES, FRUIT = 1, 2, 3
VARIANTS = 5                                    # models per kind and size
OAK_SIZES = ["small", "medium", "large", "ancient"]
OAK_TRUNK = {"small": 1, "medium": 2, "large": 3, "ancient": 4}


class Oak:
    """A tree being built from boxes (any kind of tree, despite the name): wood, leaf masses and
    fruit cells. bark: the wood's colours; bands: dark bands round the trunk (birch)."""
    def __init__(self, w, bark=("BARK", "BARK_DARK", "BARK_LIGHT"), bands=None):
        self.w = w
        self.bark = bark
        self.bands = bands
        self.boxes = []                         # (kind, part, x0, y0, z0, x1, y1, z1, colour)
        self.trunk_at = {}                      # y -> (x0, x1, z0, z1)

    def add(self, kind, part, x0, y0, z0, x1, y1, z1, colour=None):
        self.boxes.append((kind, part, min(x0, x1), min(y0, y1), min(z0, z1), max(x0, x1), max(y0, y1), max(z0, z1), colour))

    def trunk(self, split, top, upper=None):
        """The trunk: w x w up to `split`, then the upper part (x0, x1, z0, z1) up to `top`."""
        w = self.w
        self.add(WOOD, "trunk", 0, 0, 0, w - 1, split, w - 1)
        for y in range(0, split + 1):
            self.trunk_at[y] = (0, w - 1, 0, w - 1)
        u = upper or (0, w - 1, 0, w - 1)
        if top > split:
            self.add(WOOD, "trunk", u[0], split + 1, u[2], u[1], top, u[3])
        for y in range(split + 1, top + 1):
            self.trunk_at[y] = u

    def root(self, x0, z0, x1, z1, h):
        self.add(WOOD, "root", x0, 0, z0, x1, h - 1, z1)

    def branch(self, d, y, out, rise, thick=1, along=None):
        """A beam from the trunk's side at height y: `out` blocks straight out in direction d
        ('+x', '-x', '+z', '-z'), then `rise` blocks straight up; the first two blocks two thick
        when thick is 2. Returns its end (x, y, z)."""
        x0, x1, z0, z1 = self.trunk_at[y]
        sign = 1 if d[0] == "+" else -1
        if d[1] == "x":
            c = along if along is not None else (z0 + z1) // 2
            start = x1 + 1 if sign > 0 else x0 - 1
            def at(k):
                return start + sign * k
            end = at(out - 1)
            for k in range(out):
                big = thick == 2 and k < 2
                self.add(WOOD, "branch", at(k), y, c, at(k), y + (1 if big else 0), c + (1 if big else 0))
            if rise:
                self.add(WOOD, "branch", end, y + 1, c, end, y + rise, c)
            return end, y + rise, c
        c = along if along is not None else (x0 + x1) // 2
        start = z1 + 1 if sign > 0 else z0 - 1
        def at(k):
            return start + sign * k
        end = at(out - 1)
        for k in range(out):
            big = thick == 2 and k < 2
            self.add(WOOD, "branch", c, y, at(k), c + (1 if big else 0), y + (1 if big else 0), at(k))
        if rise:
            self.add(WOOD, "branch", c, y + 1, end, c, y + rise, end)
        return c, y + rise, end

    def twig(self, frm, d, out, rise):
        """A secondary branch off a main one at `frm`: one block thick, out then up."""
        x, y, z = frm
        dx = (1 if d == "+x" else -1 if d == "-x" else 0)
        dz = (1 if d == "+z" else -1 if d == "-z" else 0)
        ex, ez = x + dx * out, z + dz * out
        self.add(WOOD, "branch", x + dx, y, z + dz, ex, y, ez)
        if rise:
            self.add(WOOD, "branch", ex, y + 1, ez, ex, y + rise, ez)
        return ex, y + rise, ez

    def mass(self, x0, y0, z0, x1, y1, z1, colour=UPPER):
        self.add(LEAVES, "mass", x0, y0, z0, x1, y1, z1, colour)

    def mass_on(self, end, ax, az, h, colour=LOWER, push=(0, 0)):
        """A mass sitting on a branch end: (2ax+1) x h x (2az+1), shifted by push."""
        x, y, z = end
        x += push[0]
        z += push[1]
        self.mass(x - ax, y, z - az, x + ax, y + h - 1, z + az, colour)

    def fruit(self, x, y, z):
        """A cell where a fruit hangs (drawn apart from the tree: picked, it is gone)."""
        self.add(FRUIT, "fruit", x, y, z, x, y, z)

    def mirrored(self, axis):
        """The same tree mirrored across the trunk's middle (axis 'x' or 'z')."""
        w = self.w
        out = []
        for (kind, part, x0, y0, z0, x1, y1, z1, col) in self.boxes:
            if axis == "x":
                x0, x1 = w - 1 - x1, w - 1 - x0
            else:
                z0, z1 = w - 1 - z1, w - 1 - z0
            out.append((kind, part, x0, y0, z0, x1, y1, z1, col))
        self.boxes = out
        return self

    def model(self, name, part="all"):
        """The tree as a voxel model; part "wood" (trunk, roots, branches: it stands still) or
        "crown" (the leaves: the game sways it in the wind) for the two halves the game draws.
        The pivot is the block under the trunk's corner (empty, so it leaves no hole)."""
        m = Model(name)
        wood, leaves = {}, {}
        for (kind, part, x0, y0, z0, x1, y1, z1, col) in self.boxes:
            for x in range(x0, x1 + 1):
                for y in range(y0, y1 + 1):
                    for z in range(z0, z1 + 1):
                        if kind == WOOD:
                            wood[(x, y, z)] = part
                        elif kind == LEAVES:
                            leaves[(x, y, z)] = col
        solid = set(wood) | set(leaves)
        for p, kind_of in wood.items():
            if part == "crown" or (p in leaves and part == "all"):
                continue
            x, y, z = p
            bark, dark, light = self.bark
            if kind_of == "root":
                c = dark
            elif kind_of == "branch" and (x, y + 1, z) not in solid:
                c = light                           # a beam's lit top
            elif kind_of == "trunk" and self.bands and y % 3 == 1 and (x + z + y // 3) % 2 == 0:
                c = self.bands                      # a dark band, in a pattern up the trunk
            else:
                c = bark
            m.set(x, y, z, c)
        if part != "wood":
            for p, col in leaves.items():
                m.set(*p, col)
        m.set_pivot(0, -1, 0)
        return m


# How each size of oak is put together (one voxel per block), by the roles of its leaf masses:
# one primary mass (dominant, wider than tall, not square from above), secondary masses (lateral
# extensions, asymmetric, at different heights, each held up by a visible branch), smaller top
# masses (lighter, off the middle) and terminal masses (small, at the ends of short branches,
# breaking the outline). Bigger sizes add structure, not just scale.
OAK = {
    #          bare  primary (reach x, z; height)  secondaries tops terminals twigs  thick  split
    "small":   dict(bare=3, prim=(1, 1, 3), sec=0, tops=1, term=1, twigs=0, thick=1, split=None),
    "medium":  dict(bare=5, prim=(2, 2, 3), sec=1, tops=1, term=2, twigs=1, thick=1, split=None),
    "large":   dict(bare=7, prim=(3, 2, 4), sec=2, tops=2, term=3, twigs=2, thick=2, split=5),
    "ancient": dict(bare=11, prim=(4, 3, 5), sec=3, tops=2, term=4, twigs=2, thick=2, split=7),
}
AXES = ["+x", "+z", "-x", "-z"]
# Villagers are three blocks tall: past the trunk and its roots nothing hangs lower than this
# (blocks above the foot), so they can walk under any tree.
HEADROOM = 3
OAK_TONES = {"dark": LOWER, "mid": UPPER, "light": CROWN}


def _step(d):
    return {"+x": (1, 0), "-x": (-1, 0), "+z": (0, 1), "-z": (0, -1)}[d]


def _perp(d):
    return ["+z", "-z"] if d[1] == "x" else ["+x", "-x"]


def oak_plan(size, variant):
    """An oak composed of masses with roles (see OAK), varied by a seed per size and variant: a
    thick trunk (wider low down on the big ones, root blocks at its foot) up into the primary
    mass; lateral extensions to one side and round a corner (never all round: no square sphere),
    held by thick limbs that show under the crown; lighter top masses off the middle; small
    terminal masses at the ends of short branches under the crown's corners; on the bigger ones,
    small straight twigs low on the trunk, bare or with a 2 x 2 tuft."""
    P = OAK[size]
    w = OAK_TRUNK[size]
    rnd = random.Random(zlib.crc32(f"oak {size} {variant} v4".encode()))
    t = Oak(w)
    lo_c, hi_c = (w - 1) // 2, w // 2
    # The primary mass: wider one way than the other, nudged off the trunk.
    ax, az, ph = P["prim"]
    ax += rnd.choice([0, 1])
    if rnd.random() < 0.5:
        ax, az = az, ax
    ox, oz = rnd.choice([(0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)])
    py = P["bare"] + rnd.choice([0, 0, 1])
    px0, px1 = lo_c - ax + ox, hi_c + ax + ox
    pz0, pz1 = lo_c - az + oz, hi_c + az + oz
    t.main_y = py
    # The trunk, into the primary mass.
    if P["split"]:
        sx, sz = rnd.choice([(0, 0), (1, 0), (0, 1), (1, 1)])
        t.trunk(P["split"], py + 1, upper=(sx, sx + w - 2, sz, sz + w - 2))
    else:
        t.trunk(py + 1, py + 1)
    if w >= 2:
        r = 1 if w < 4 else 2
        for d in AXES:
            if rnd.random() < 0.7:
                dx, dz = _step(d)
                h = rnd.choice([1, 2] if w < 4 else [2, 3])
                if dx:
                    x = w if dx > 0 else -r
                    t.root(x, lo_c, x + r - 1, hi_c, h)
                else:
                    z = w if dz > 0 else -r
                    t.root(lo_c, z, hi_c, z + r - 1, h)
    t.mass(px0, py, pz0, px1, py + ph - 1, pz1, UPPER)

    # Secondary masses: one main direction, the next round the corner, the third (ancient) on the
    # far side and smaller. Each sticks out of the primary's face, off its middle, at its own height.
    d1 = rnd.choice(AXES)
    dirs = [d1, rnd.choice(_perp(d1)), {"+x": "-x", "-x": "+x", "+z": "-z", "-z": "+z"}[d1]][:P["sec"]]
    used = set()
    for k, d in enumerate(dirs):
        dx, dz = _step(d)
        length = {"medium": 2, "large": 3, "ancient": 4}[size] + rnd.choice([0, 1]) - (k == 2)
        width = max(3, (2 * (az if dx else ax) + w) * 2 // 3 + rnd.choice([-1, 0]))
        hs = max(2, ph - 1 - (k == 2) + rnd.choice([0, 0, 1]))
        dy = [rnd.choice([-1, 0]), rnd.choice([0, 1]), rnd.choice([-1, 1])][k]
        sy = max(HEADROOM + 1, py + dy)
        if dx:
            x0 = px1 if dx > 0 else px0 - length
            x1 = x0 + length
            z0 = rnd.randint(pz0, max(pz0, pz1 - width + 1))
            box = (x0, sy, z0, x1, sy + hs - 1, z0 + width - 1)
            mid = ((x0 + x1) // 2, (z0 + z0 + width - 1) // 2)
        else:
            z0 = pz1 if dz > 0 else pz0 - length
            z1 = z0 + length
            x0 = rnd.randint(px0, max(px0, px1 - width + 1))
            box = (x0, sy, z0, x0 + width - 1, sy + hs - 1, z1)
            mid = ((x0 + x0 + width - 1) // 2, (z0 + z1) // 2)
        t.mass(*box, LOWER if dy < 0 else UPPER)
        used.add(d)
        # Its limb: out of the trunk under the crown, straight out, then up into it.
        by = max(HEADROOM, sy - 2)
        reach = abs(mid[0] - (hi_c if dx > 0 else lo_c)) if dx else abs(mid[1] - (hi_c if dz > 0 else lo_c))
        t.branch(d, by, max(1, reach), sy - by, thick=P["thick"])

    # Top masses: smaller, lighter, off the middle (away from the main extension).
    for k in range(P["tops"]):
        ta = max(1, (ax + 1) // 2) if k == 0 else max(1, ax // 2)
        tz = max(1, (az + 1) // 2) if k == 0 else max(1, az // 2)
        sx, sz = rnd.choice([(-1, 0), (1, 0), (0, -1), (0, 1), (1, 1), (-1, -1)])
        cx = (px0 + px1) // 2 + sx * max(0, ax - ta)
        cz = (pz0 + pz1) // 2 + sz * max(0, az - tz)
        t.mass(cx - ta, py + ph + k, cz - tz, cx + ta, py + ph + k + (1 if k == 0 and size != "small" else 0), cz + tz, CROWN)

    # Terminal masses: 2 x 2 (3 x 3 on the giants) at the ends of short branches, out of the
    # crown's corners a row below it.
    corners = [(px0, pz0, -1, -1), (px1, pz0, 1, -1), (px0, pz1, -1, 1), (px1, pz1, 1, 1)]
    rnd.shuffle(corners)
    for (cx, cz, sx, sz) in corners[:P["term"]]:
        a = 2 if size == "ancient" else 1
        ty = max(HEADROOM + 1, py - 1)
        x0 = cx if sx > 0 else cx - a
        z0 = cz if sz > 0 else cz - a
        t.mass(x0, ty, z0, x0 + a, ty + 1, z0 + a, LOWER if rnd.random() < 0.5 else UPPER)
        # A short branch out to it along the longer side, under the crown.
        d = ("+x" if sx > 0 else "-x") if abs(cx - lo_c) >= abs(cz - lo_c) else ("+z" if sz > 0 else "-z")
        dx, dz = _step(d)
        reach = abs((x0 + a // 2) - (hi_c if dx > 0 else lo_c)) if dx else abs((z0 + a // 2) - (hi_c if dz > 0 else lo_c))
        t.branch(d, ty - 1 if ty - 1 >= HEADROOM else ty, max(1, reach), 1 if ty - 1 >= HEADROOM else 0,
                 along=(z0 + a // 2) if dx else (x0 + a // 2))

    # Twigs low on the trunk: straight, bare or with a small tuft, a row clear of the crown.
    lo_y, hi_y = max(HEADROOM, P["bare"] // 2), py - 4
    heights = list(range(lo_y, hi_y + 1))
    rnd.shuffle(heights)
    free = [d for d in AXES if d not in used] + [d for d in AXES if d in used]
    for k in range(min(P["twigs"], len(heights))):
        d = free[k % len(free)]
        y = heights[k]
        e = t.branch(d, y, rnd.choice({"medium": [1, 2], "large": [2, 2, 3], "ancient": [2, 3, 3]}[size]), 0)
        if rnd.random() < 0.7:
            sdx, sdz = _step(d)
            off = rnd.choice([0, 1])
            if sdx:
                x0 = e[0] if sdx > 0 else e[0] - 1
                t.mass(x0, y, e[2] - off, x0 + 1, y + 1, e[2] - off + 1, UPPER)
            else:
                z0 = e[2] if sdz > 0 else e[2] - 1
                t.mass(e[0] - off, y, z0, e[0] - off + 1, y + 1, z0 + 1, UPPER)
    _check_headroom(t, f"oak {size} {variant}")
    return t


def oak(size, variant):
    return oak_plan(size, variant).model(f"oak_{size}_{variant}")


# ------------------------------------------------------------------ pines at 1:1
# Pines like the oaks: one voxel per block, boxes the game also reads. A tall straight trunk; the
# crown in tiers, wider at the foot and narrower going up, each tier a square slab nudged a block
# off the one under it with a few branch tips poking out of its lower row (never a smooth cone or a
# neat stack of discs); a spire on top; on the big ones a bare stub or two under the lowest tier.
# Lower tiers darker, upper ones lighter. Nothing but the trunk below three blocks (headroom).
PINE = {
    #          trunk  bare  tiers bottom up: (reach past the trunk, height)          spire stubs
    "small":  dict(w=1, bare=3, tiers=[(2, 2), (1, 2)], spire=2, stubs=0),
    "medium": dict(w=1, bare=3, tiers=[(3, 2), (2, 2), (2, 1), (1, 2)], spire=2, stubs=0),
    "large":  dict(w=2, bare=5, tiers=[(4, 2), (4, 1), (3, 2), (2, 2), (2, 1), (1, 2)], spire=3, stubs=2),
}
PINE_SIZES = ["small", "medium", "large"]
PINE_TONES = ["PINE_DARK", "PINE", "PINE_LIGHT"]


def pine_plan(size, variant):
    """A pine: a tall straight trunk; the crown a cone of whorls, wide at the foot and narrow at
    the top, but no tier is concentric with the last or the same as it: each has two of its sides
    a block shorter, one or two branch ends reaching out of its lower rows to their own lengths,
    and between the big tiers a narrow neck row, so the whorls read; a spire on top. Lower tiers
    darker, upper lighter; bare stubs low on the big ones."""
    P = PINE[size]
    w = P["w"]
    rnd = random.Random(zlib.crc32(f"pine {size} {variant} v2".encode()))
    t = Oak(w)
    lo_c, hi_c = (w - 1) // 2, w // 2
    tiers = [(r, max(1, h + rnd.choice([0, 0, 1]))) for r, h in P["tiers"]]
    if variant in (1, 4) and len(tiers) > 2:
        tiers.insert(1, (tiers[1][0], 1))                       # one more whorl: a taller tree
    y0 = P["bare"] + (variant == 2)
    y = y0
    n = len(tiers)
    plan = []
    for k, (r, h) in enumerate(tiers):
        plan.append((y, r, h))
        y += h
        if k < n - 1 and r >= 3:
            y += 1                                              # a neck between the big whorls
    top = y
    t.trunk(top, top)
    if w >= 2:
        for d in rnd.sample(AXES, 2):
            dx, dz = _step(d)
            x = w if dx > 0 else -1 if dx < 0 else lo_c
            z = w if dz > 0 else -1 if dz < 0 else lo_c
            t.root(x, z, x, z, 1)
    # Two of the five variants a fairer green: neighbours part from above instead of merging.
    tones = PINE_TONES if variant % 5 not in (1, 3) else ["PINE_B_DARK", "PINE_B", "PINE_B_LIGHT"]
    for k, (ty, r, h) in enumerate(plan):
        tone = tones[min(2, k * 3 // n)]
        # Two sides a block shorter (which two, each tier anew): never concentric.
        reach = {d: r for d in AXES}
        if r >= 2:
            for d in rnd.sample(AXES, 2):
                reach[d] = r - 1
        x0, x1 = lo_c - reach["-x"], hi_c + reach["+x"]
        z0, z1 = lo_c - reach["-z"], hi_c + reach["+z"]
        t.mass(x0, ty, z0, x1, ty + h - 1, z1, tone)
        if k < n - 1 and r >= 3:                                # the neck over it
            nr = max(1, r - 2)
            t.mass(lo_c - nr, ty + h, lo_c - nr, hi_c + nr, ty + h, hi_c + nr, tone)
        # Branch ends out of its lower rows, 2 x 2 at least, each its own length.
        if r >= 2:
            for d in rnd.sample(AXES, 1 + (r >= 3)):
                dx, dz = _step(d)
                span = 2 if r < 4 else 3
                out = 1 + (r >= 3 and rnd.random() < 0.5)
                hh = min(2, max(1, h)) if h >= 2 else 1
                if dx:
                    x = x1 + 1 if dx > 0 else x0 - out
                    z = rnd.randint(z0, z1 - span + 1)
                    t.mass(x, ty, z, x + out - 1, ty + max(1, hh) - 1 + (hh < 2), z + span - 1, tone)
                else:
                    z = z1 + 1 if dz > 0 else z0 - out
                    x = rnd.randint(x0, x1 - span + 1)
                    t.mass(x, ty, z, x + span - 1, ty + max(1, hh) - 1 + (hh < 2), z + out - 1, tone)
    t.mass(lo_c, top, lo_c, hi_c, top + P["spire"] - 1, hi_c, tones[2])     # the spire
    t.main_y = y0
    for k in range(P["stubs"]):
        sy = HEADROOM + k % max(1, y0 - HEADROOM)
        if sy >= y0:
            break
        t.branch(rnd.choice(AXES), sy, rnd.choice([1, 2]), 0)
    _check_headroom(t, f"pine {size} {variant}")
    return t


def pine(size, variant):
    return pine_plan(size, variant).model(f"pine_{size}_{variant}")


# ------------------------------------------------------------------ birches and fruit trees at 1:1
BIRCH = {
    #          trunk height  extra stems  clumps per stem
    "small":  dict(w=1, h=9,  stems=0, clumps=2, lean=1),
    "medium": dict(w=1, h=13, stems=1, clumps=3, lean=1),
    "large":  dict(w=2, h=17, stems=2, clumps=3, lean=2),
}
BIRCH_SIZES = ["small", "medium", "large"]


def _hang_fruit(t, n, rnd, surface=False):
    """Fruit cells at the crown's extremities, where they show: at the sides of its outer masses
    (and, for hanging fruit, under their outer edge), spread round all four quarters of the tree,
    above head height, never two side by side."""
    leaves, solid = set(), set()
    for (kind, part, x0, y0, z0, x1, y1, z1, col) in t.boxes:
        cells = {(x, y, z) for x in range(x0, x1 + 1) for y in range(y0, y1 + 1) for z in range(z0, z1 + 1)}
        solid |= cells
        if kind == LEAVES:
            leaves |= cells
    c = (t.w - 1) / 2

    def quarter(x, z):
        return (x >= c, z >= c)

    far = {}
    for (x, y, z) in leaves:
        q = quarter(x, z)
        far[q] = max(far.get(q, 0), max(abs(x - c), abs(z - c)))
    ys = [p[1] for p in leaves]
    top = max(ys)
    spots = set()
    for (x, y, z) in leaves:
        if max(abs(x - c), abs(z - c)) < far[quarter(x, z)] - 1.5:
            continue                                             # only each quarter's outer masses
        if not surface and (x, y - 1, z) not in solid and y - 1 >= HEADROOM:
            spots.add((x, y - 1, z))                             # hanging under the outer edge
        if y < top:
            for dx, dz in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                p = (x + dx, y, z + dz)
                if p not in solid and y >= HEADROOM and max(abs(p[0] - c), abs(p[2] - c)) > max(abs(x - c), abs(z - c)):
                    spots.add(p)                                 # on the outside of the crown
    quarters = {}
    for p in sorted(spots):
        quarters.setdefault((p[0] >= c, p[2] >= c), []).append(p)
    for q in quarters.values():
        rnd.shuffle(q)
    order = sorted(quarters)
    rnd.shuffle(order)
    chosen = []
    while len(chosen) < n and any(quarters[q] for q in order):
        for q in order:
            while quarters[q]:
                p = quarters[q].pop()
                if all(max(abs(p[0] - o[0]), abs(p[1] - o[1]), abs(p[2] - o[2])) >= 2 for o in chosen):
                    chosen.append(p)
                    break
            if len(chosen) >= n:
                break
    for p in chosen:
        t.fruit(*p)


def _check_headroom(t, what):
    """As the game's test sees it: past the trunk's own columns, only boxes standing on the foot
    row (roots, extra stems) may start below head height."""
    for (kind, part, x0, y0, z0, x1, y1, z1, col) in t.boxes:
        inside = x0 >= 0 and z0 >= 0 and x1 < t.w and z1 < t.w
        if y0 > 0 and not (part == "trunk" and inside):
            assert y0 >= HEADROOM, f"{what}: a {part} at {(x0, y0, z0)} is too low to walk under"


def birch_plan(size, variant):
    """A birch as real ones grow: often several slim white trunks from one foot, leaning a block
    out from each other; an open crown of small clumps along their upper half with gaps between
    (the trunks show through), the lowest clumps trailing curtains of leaves (birch twigs droop),
    the topmost lighter; the bark white with black marks."""
    P = BIRCH[size]
    w = P["w"]
    rnd = random.Random(zlib.crc32(f"birch {size} {variant} v2".encode()))
    t = Oak(w, bark=("BIRCH_BARK", "BIRCH_DARK", "BIRCH_BARK"), bands="BIRCH_DARK")
    lo_c, hi_c = (w - 1) // 2, w // 2
    H = P["h"] + (variant == 1)
    t.trunk(H - 1, H - 1)
    stems = [((0, 0), lo_c, lo_c, H)]                          # (lean, x, z, top) of each stem
    for d in rnd.sample(AXES, P["stems"]):
        dx, dz = _step(d)
        # A stem from the foot beside the trunk, up a few blocks, then one block further out.
        bx = (w if dx > 0 else -1) if dx else lo_c
        bz = (w if dz > 0 else -1) if dz else lo_c
        bend = rnd.randint(HEADROOM, HEADROOM + 1)             # leaning out above head height
        top = H - rnd.randint(2, 4)
        lean = P["lean"]
        t.add(WOOD, "trunk", bx, 0, bz, bx, bend, bz)
        if lean > 1:
            t.add(WOOD, "branch", bx + dx, bend, bz + dz, bx + dx * (lean - 1), bend, bz + dz * (lean - 1))
        t.add(WOOD, "trunk", bx + dx * lean, bend, bz + dz * lean, bx + dx * lean, top - 1, bz + dz * lean)
        stems.append(((dx, dz), bx + dx * lean, bz + dz * lean, top))
    for k, ((lx, lz), sx, sz, top) in enumerate(stems):
        # Small clumps a row apart up the upper half (the trunk shows below and between them).
        levels = [top - 2 - 3 * j for j in range(P["clumps"])][::-1]
        levels = [y for y in levels if y >= max(HEADROOM + 2, top // 2)]
        side = rnd.choice(AXES)
        for j, y in enumerate(levels):
            # Clumps hug the stem, a block off it to alternating sides (the crown is open).
            dx, dz = _step(side)
            if j % 2:
                dx, dz = -dx, -dz
            ox, oz = dx + lx, dz + lz
            colour = "BIRCH_LEAF_LIGHT" if j == len(levels) - 1 else "BIRCH_LEAF"
            t.mass(sx - 1 + ox, y, sz - 1 + oz, sx + 1 + ox + (w - 1 if k == 0 else 0), y + 1, sz + 1 + oz + (w - 1 if k == 0 else 0), colour)
            if j < 2 and y - 2 >= HEADROOM:
                # A curtain of drooping twigs off the clump's outer side.
                cx, cz = sx + ox + dx, sz + oz + dz
                if dx:
                    t.mass(cx, y - 2, cz - 1, cx, y - 1, cz, "BIRCH_LEAF_DARK")
                else:
                    t.mass(cx - 1, y - 2, cz, cx, y - 1, cz, "BIRCH_LEAF_DARK")
        # The top of each stem: a small light clump.
        t.mass(sx - 1 + lx, top - 1, sz - 1 + lz, sx + lx + (w - 1 if k == 0 else 0), top, sz + lz + (w - 1 if k == 0 else 0), "BIRCH_LEAF_LIGHT")
    t.main_y = HEADROOM
    _check_headroom(t, f"birch {size} {variant}")
    return t


FRUIT_SIZES = ["small", "medium", "large"]
FRUIT_TREE = {
    #          trunk  crown reach  limbs  fruit
    "small":  dict(w=1, r=2, limbs=2, fruit=5),
    "medium": dict(w=1, r=3, limbs=3, fruit=8),
    "large":  dict(w=2, r=4, limbs=3, fruit=12),
}
FRUIT_LEAVES = {
    "apple": ("APPLE_LEAF_DARK", "APPLE_LEAF", "APPLE_LEAF_LIGHT"),
    "orange": ("ORANGE_LEAF_DARK", "ORANGE_LEAF", "ORANGE_LEAF_LIGHT"),
}


def fruit_plan(kind, size, variant):
    """A fruit tree as real ones grow. The apple: a short thick trunk splitting low into three or
    four limbs that spread wide and turn up, each holding a fat clump on the outside of a broad,
    globular crown, its middle a little lower (the open centre), the outer clumps drooping at
    their rims and the fruit hanging under them. The orange: a dense round globe, as tall as it is
    wide, in layers narrower at its foot and top, a few clumps bulging out of it, the oranges all
    over its outside, on a short trunk or two."""
    P = FRUIT_TREE[size]
    w, r = P["w"], P["r"]
    rnd = random.Random(zlib.crc32(f"{kind} {size} {variant} v2".encode()))
    dark, mid, light = FRUIT_LEAVES[kind]
    t = Oak(w)
    lo_c, hi_c = (w - 1) // 2, w // 2

    def mass(cx, cz, a, y0, hh, col, az=None):
        az = a if az is None else az
        t.mass(lo_c + cx - a, y0, lo_c + cz - az, hi_c + cx + a, y0 + hh - 1, hi_c + cz + az, col)

    if kind == "apple":
        # Wide and low: a broad primary mass, wider one way, on a short trunk; clumps on limbs
        # sticking out of it to two or three sides (never all round), each its own size and a
        # row higher than the middle (the open centre); light tops on some, drooping rims on
        # others; small clumps at the far ends.
        fork = HEADROOM
        py = fork + 2
        t.trunk(py, py)
        pa, pb = r, max(1, r - 1)
        if rnd.random() < 0.5:
            pa, pb = pb, pa
        pox, poz = rnd.choice([(0, 0), (1, 0), (0, 1), (-1, 0), (0, -1)])
        ph = 2 + (size == "large")
        t.mass(lo_c - pa + pox, py, lo_c - pb + poz, hi_c + pa + pox, py + ph - 1, hi_c + pb + poz, mid)
        sides = rnd.sample(AXES, min(3, P["limbs"]))
        clumps = []
        for d in sides:
            dx, dz = _step(d)
            reach = (pa if dx else pb) + 1
            e = t.branch(d, fork, reach, 1, thick=2 if w >= 2 else 1)
            a = max(1, (r + 1) // 2 + rnd.choice([-1, 0, 0]))
            hh = 2 + (size != "small")
            shift = rnd.choice([-1, 0, 1])
            ex, ey, ez = e
            cx, cz = ex + (shift if dz else 0), ez + (shift if dx else 0)
            y0 = py + rnd.choice([0, 1])
            t.mass(cx - a, y0, cz - a, cx + a, y0 + hh - 1, cz + a, mid)
            clumps.append((d, cx, cz, a, y0, hh))
        for k, (d, cx, cz, a, y0, hh) in enumerate(clumps):
            dx, dz = _step(d)
            if k % 2 == 0:
                t.mass(cx - a + (a > 1), y0 + hh, cz - a + (a > 1), cx + a - 1, y0 + hh, cz + a - 1, light)
            elif y0 - 1 >= HEADROOM:
                rx, rz = cx + dx * (a + 1), cz + dz * (a + 1)
                if dx:
                    t.mass(rx, y0 - 1, cz - a + 1, rx, y0, cz + a - 1, dark)
                else:
                    t.mass(cx - a + 1, y0 - 1, rz, cx + a - 1, y0, rz, dark)
        if size == "large":
            d, cx, cz, a, y0, hh = clumps[0]
            dx, dz = _step(d)
            sx = dx if dx else rnd.choice([-1, 1])
            sz = dz if dz else rnd.choice([-1, 1])
            tx = cx + sx * a + (1 if sx > 0 else -2)
            tz = cz + sz * a + (1 if sz > 0 else -2)
            t.mass(tx, y0, tz, tx + 1, y0 + 1, tz + 1, mid)
        _hang_fruit(t, P["fruit"], rnd)
    else:
        # Compact, dense and low: a wide primary mass, masses overlapping it round its corners at
        # their own heights (some lower, some higher), a cap off the middle; no limbs show.
        base = HEADROOM
        t.trunk(base + 2, base + 2)
        if size != "small":
            d = rnd.choice(AXES)                                 # a second short trunk
            dx, dz = _step(d)
            bx = (w if dx > 0 else -1) if dx else lo_c
            bz = (w if dz > 0 else -1) if dz else lo_c
            t.add(WOOD, "trunk", bx, 0, bz, bx, base, bz)
        ph = r
        mass(0, 0, max(1, r - 1), base + 1, ph, mid)            # the primary, smaller than the crown
        corners = [(1, 1), (1, -1), (-1, 1), (-1, -1)]
        rnd.shuffle(corners)
        a = max(1, r // 2 + rnd.choice([0, 0, 1]))
        for k, (sx, sz) in enumerate(corners[:2 + (size != "small") + (size == "large")]):
            # Each round a corner, sticking out of it: the outline is cut, not square.
            dy = [-1, 1, 0, 2][k]
            hh = max(2, ph - 1 + rnd.choice([-1, 0]))
            y0 = max(HEADROOM, base + 1 + dy)
            cx, cz = sx * (r - 1), sz * (r - 1)
            if k % 2:
                cx -= sx                                         # one a block in, the next out
            mass(cx, cz, a, y0, hh, dark if dy < 0 else mid if dy < 2 else light)
        ox, oz = rnd.choice([(1, 0), (-1, 0), (0, 1), (0, -1)])
        mass(ox, oz, max(1, r - 2), base + 1 + ph, 1 + (size != "small"), light)
        _hang_fruit(t, P["fruit"] + 2, rnd, surface=True)
    t.main_y = HEADROOM
    _check_headroom(t, f"{kind} {size} {variant}")
    return t


def birch(size, variant):
    return birch_plan(size, variant).model(f"birch_{size}_{variant}")


def apple_tree(size, variant):
    return fruit_plan("apple", size, variant).model(f"apple_{size}_{variant}")


def orange_tree(size, variant):
    return fruit_plan("orange", size, variant).model(f"orange_{size}_{variant}")


def fruit_model(kind):
    """One fruit, at a tenth of a block per voxel (drawn a little bigger), hung where the tree
    has a fruit cell: a chunky square fruit with a stem and a leaf."""
    col, dark = ("APPLE_RED", "APPLE_RED_DARK") if kind == "apple" else ("ORANGE_FRUIT", "ORANGE_FRUIT_DARK")
    m = Model(f"{kind}_fruit")
    m.box(-2, 0, -2, 2, 4, 2, col)
    m.box(-2, 0, -2, 2, 0, 2, dark)
    m.box(0, 5, 0, 0, 6, 0, "BARK")
    m.box(1, 6, 0, 2, 6, 0, "LEAF" if kind == "apple" else "LEAF_DARK")
    m.set_pivot(0, 0, 0)
    return m


# ------------------------------------------------------------------ ground cover
# Grass tufts, flowers and sprouts scattered over the grass, decoration only (not blocks), at a
# fifth of a block per voxel like the bushes: blocky little clumps, never single stray pixels.

def tuft(variant):
    """A tuft of grass: three or four blades of two greens, each a square column of its own
    height, the tallest towards the middle."""
    m = Model(f"tuft_{variant}")
    blades = [
        [(0, 0, 3), (1, 1, 2), (-1, 0, 2), (0, -1, 1)],
        [(0, 0, 2), (-1, 1, 3), (1, -1, 2)],
        [(0, 1, 3), (1, 0, 2), (-1, -1, 2), (0, -1, 1)],
    ][variant % 3]
    for k, (x, z, h) in enumerate(blades):
        m.box(x, 0, z, x, h - 1, z, "OAK_DARK" if k % 2 else "OAK")
        m.set(x, h - 1, z, "OAK_LIGHT" if k == 0 else "OAK")
    m.set_pivot(0, 0, 0)
    return m


FLOWERS = {"yellow": ("HONEY", "HONEY_DARK"), "white": ("WHITE", "WHITE_SHADE"), "pink": ("ROSE", "BERRY"),
           "blue": ("SKY", "SKY_DARK"), "purple": ("PLUM", "PLUM_DARK")}


def flower(colour):
    """A flower: a stem with a leaf, a 2 x 2 head of petals in its colour, a darker heart."""
    petal, heart = FLOWERS[colour]
    m = Model(f"flower_{colour}")
    m.box(0, 0, 0, 0, 2, 0, "OAK_DARK")                         # the stem
    m.set(1, 1, 0, "OAK")                                       # a leaf
    m.box(-1, 3, -1, 0, 3, 0, petal)                            # the head
    m.set(0, 3, 0, heart)
    m.set(-1, 4, -1, petal)
    m.set_pivot(0, 0, 0)
    return m


def sprout(variant):
    """A low leafy plant: a 3 x 3 clump, a lighter top, a leaf sticking out."""
    m = Model(f"sprout_{variant}")
    m.box(-1, 0, -1, 1, 1, 1, "OAK_DARK")
    m.box(-1, 1, -1, 0, 1, 0, "OAK")
    if variant % 2:
        m.box(1, 2, 0, 1, 2, 1, "OAK_LIGHT")
    else:
        m.box(-1, 2, 1, 0, 2, 1, "OAK_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


# By the water and in the shade: reeds and cattails at the edge, ferns on the shady floor, lily
# pads on still water (the same scale as the tufts).

def reed(variant):
    """Reeds at the water's edge: thin square stems of two greens, 7 to 10 tall (one and a half to
    two blocks), a cattail's brown spike on one or two of them; the last kind rushes only."""
    m = Model(f"reed_{variant}")
    stems = [
        [(0, 0, 10, True), (1, 1, 8, False), (-1, 1, 7, False), (1, -1, 9, False), (-1, -1, 6, False)],
        [(0, 1, 9, True), (1, -1, 10, True), (-1, 0, 8, False), (0, -1, 7, False)],
        [(0, 0, 9, False), (1, 0, 8, False), (-1, 1, 7, False), (0, -1, 8, False), (-1, -1, 6, False), (1, 1, 7, False)],
    ][variant % 3]
    rush = variant % 3 == 2
    for k, (x, z, h, spike) in enumerate(stems):
        col = ("PINE" if k % 2 else "PINE_LIGHT") if rush else ("LEAF_DARK" if k % 2 else "LEAF")
        m.box(x, 0, z, x, h - 1, z, col)
        if spike:
            m.box(x, h - 4, z, x, h - 2, z, "BARK")              # the cattail's spike, its tip on
            m.set(x, h - 1, z, "LEAF_LIGHT")
        elif not rush:
            m.set(x, h - 1, z, "LEAF_LIGHT")
    for (x, z, y, dx) in ((0, 0, 2, 1), (0, 0, 3, -1)) if not rush else ():   # a blade leaning out
        m.set(x + dx, y, z, "LEAF")
    m.set_pivot(0, 0, 0)
    return m


def fern(variant):
    """A fern on a shady floor: a dark heart and four broad fronds reaching out level from it,
    leaflets either side, each frond's tip bowing to the ground; the second turned on the diagonal
    with a fifth frond rising from the heart."""
    m = Model(f"fern_{variant}")
    m.box(0, 0, 0, 0, 1, 0, "PINE_DARK")
    for k, (dx, dz) in enumerate(((1, 0), (-1, 0), (0, 1), (0, -1))):
        col = "PINE" if k % 2 else "PINE_LIGHT"
        px, pz = -dz, dx
        for t in (1, 2):                                         # the frond, level
            m.set(t * dx, 2, t * dz, col)
        m.set(2 * dx + px, 2, 2 * dz + pz, col); m.set(2 * dx - px, 2, 2 * dz - pz, col)   # leaflets
        m.set(3 * dx, 2, 3 * dz, col); m.set(3 * dx, 1, 3 * dz, col)                     # the tip, bowing
    if variant % 2:
        m.box(0, 2, 0, 0, 3, 0, "PINE_LIGHT"); m.set(1, 4, 0, "PINE_LIGHT")              # a frond rising
    else:
        m.set(0, 2, 0, "PINE_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def lilypad(variant):
    """A lily pad flat on the water: a square leaf with a square notch cut to its middle, one green
    with a darker rim; the first with a small pad beside it, the second with a flower, white petals
    round a yellow heart."""
    m = Model(f"lilypad_{variant}")
    m.box(-2, 0, -2, 1, 0, 1, "LEAF")
    m.clear(-2, 0, -2, -2, 0, -2); m.clear(1, 0, 1, 1, 0, 1)    # its corners rounded
    m.clear(0, 0, -2, 0, 0, -1)                                  # the notch
    if variant % 2 == 0:
        m.box(2, 0, 0, 3, 0, 1, "LEAF_DARK")                     # a smaller pad beside it
    else:
        m.box(-1, 1, -1, 0, 1, 0, "WHITE")                       # the flower
        m.set(-1, 2, -1, "WHITE_SHADE"); m.set(0, 2, 0, "WHITE_SHADE")
        m.set(-1, 2, 0, "HONEY"); m.set(0, 2, -1, "HONEY")
    m.set_pivot(0, 0, 0)
    return m



def ground_cover():
    return ([tuft(v) for v in range(3)] + [flower(c) for c in FLOWERS] + [sprout(v) for v in range(2)]
            + [reed(v) for v in range(3)] + [fern(v) for v in range(2)] + [lilypad(v) for v in range(2)])


# Every kind of tree the game grows, in TreeKind order (Oak = 1 ...), with its sizes and builder.
KINDS = [
    ("oak", OAK_SIZES, oak_plan),
    ("pine", PINE_SIZES, pine_plan),
    ("birch", BIRCH_SIZES, birch_plan),
    ("apple", FRUIT_SIZES, lambda size, v: fruit_plan("apple", size, v)),
    ("orange", FRUIT_SIZES, lambda size, v: fruit_plan("orange", size, v)),
]


def tree_shapes():
    """Every tree's boxes, for the game, by kind then size then variant: [(trunk width, boxes)]."""
    out = []
    for name, sizes, plan in KINDS:
        for size in sizes:
            for v in range(VARIANTS):
                t = plan(size, v)
                out.append((t.w, [(b[0],) + tuple(b[2:8]) for b in t.boxes]))
    return out


def write_shapes(path):
    """Write the trees' boxes as C# for the game (Assets/Game/Voxels/TreeShapes.cs)."""
    header, boxes = [], []
    reach = height = 0
    for w, bs in tree_shapes():
        c2 = w - 1                                              # the trunk's middle, doubled
        xs = [b[1] for b in bs] + [b[4] for b in bs]
        ys = [b[2] for b in bs] + [b[5] for b in bs]
        zs = [b[3] for b in bs] + [b[6] for b in bs]
        far = max(max(abs(2 * x - c2) for x in xs), max(abs(2 * z - c2) for z in zs))
        reach = max(reach, (far + c2 + 1) // 2)
        height = max(height, max(ys) + 1)
        trunk_top = max(b[5] for b in bs if b[0] == WOOD and b[1] == 0 and b[3] == 0 and b[4] >= w - 1)
        wood = [b for b in bs if b[0] == WOOD]
        wreach = max(max(abs(2 * b[1] - c2 - 1), abs(2 * b[4] - c2 + 1), abs(2 * b[3] - c2 - 1), abs(2 * b[6] - c2 + 1)) for b in wood)
        header += [len(boxes) // 7, len(bs), w, trunk_top + 1, max(ys) + 1, min(xs), max(xs), min(zs), max(zs), wreach]
        for b in bs:
            boxes += [b[1], b[2], b[3], b[4], b[5], b[6], b[0]]
    first, n = [], 0
    for name, sizes, plan in KINDS:
        first.append(n)
        n += len(sizes) * VARIANTS
    sizes = [len(k[1]) for k in KINDS]

    def rows(vals, per):
        return "\n".join("            " + ", ".join(str(x) for x in vals[i:i + per]) + "," for i in range(0, len(vals), per))
    kinds = ", ".join(k[0] for k in KINDS)
    text = f"""// Generated by Tools/voxart/build.py from flora.py (the trees' boxes): do not edit by hand.
namespace Hearth.Voxels
{{
    /// <summary>The trees' shapes at one model voxel per block, as their voxel-art models are built:
    /// per model (First[kind - 1] + size * Variants + variant; kinds {kinds}) its boxes relative to the
    /// trunk's corner block, unturned: x0, y0, z0, x1, y1, z1 and kind (1 wood: log blocks, 2 leaves:
    /// the tree's leaf block, 3 a fruit).</summary>
    public static class TreeShapes
    {{
        public const int Models = {len(header) // 10};
        /// <summary>Farthest column any tree reaches from its trunk's corner, turned any way.</summary>
        public const int MaxReach = {reach};
        /// <summary>Tallest tree, its foot block to its top block.</summary>
        public const int MaxHeight = {height};
        public const int Stride = 10;
        /// <summary>Models (variants) per kind and size.</summary>
        public const int Variants = {VARIANTS};
        public const int Wood = 1, Leaves = 2, Fruit = 3;

        /// <summary>Per kind of tree (TreeKind - 1): its first model, and how many sizes it has.</summary>
        public static readonly int[] First = {{ {", ".join(map(str, first))} }};
        public static readonly int[] Sizes = {{ {", ".join(map(str, sizes))} }};

        /// <summary>Per model: first box, box count, trunk width, trunk height, height, min x,
        /// max x, min z, max z, and how far its wood reaches from the trunk's middle (doubled, to
        /// the blocks' outer faces).</summary>
        public static readonly int[] Header =
        {{
{rows(header, 10)}
        }};

        public static readonly sbyte[] Boxes =
        {{
{rows(boxes, 7)}
        }};
    }}
}}
"""
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    return reach, height
