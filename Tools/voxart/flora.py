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


def groups():
    trees = []
    for size in ("small", "medium", "large", "ancient"):
        for v in range(3):
            trees.append(oak(size, v))
            if size != "ancient":
                trees.append(pine(size, v))
    return [("flora", trees + [bush(v) for v in range(2)])]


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
WOOD, LEAVES = 1, 2
OAK_SIZES = ["small", "medium", "large", "ancient"]
OAK_TRUNK = {"small": 1, "medium": 2, "large": 3, "ancient": 4}


class Oak:
    def __init__(self, w):
        self.w = w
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

    def model(self, name):
        m = Model(name)
        wood, leaves = {}, {}
        for (kind, part, x0, y0, z0, x1, y1, z1, col) in self.boxes:
            for x in range(x0, x1 + 1):
                for y in range(y0, y1 + 1):
                    for z in range(z0, z1 + 1):
                        if kind == WOOD:
                            wood[(x, y, z)] = part
                        else:
                            leaves[(x, y, z)] = col
        solid = set(wood) | set(leaves)
        for p, part in wood.items():
            if p in leaves:
                continue
            x, y, z = p
            if part == "root":
                c = "BARK_DARK"
            elif part == "branch" and (x, y + 1, z) not in solid:
                c = "BARK_LIGHT"                    # a beam's lit top
            else:
                c = "BARK"
            m.set(x, y, z, c)
        for p, col in leaves.items():
            m.set(*p, col)
        m.set_pivot(0, 0, 0)
        return m


# How each size of oak is put together (one voxel per block). The crown is a cluster of cube-ish
# masses rounded overall (widest a little below its middle, narrower on top and underneath):
# R: its reach past the trunk's middle; core: the tall middle mass's half-width and height;
# ring: masses round its lower half (count, half-width, height); tufts on top; hang: smaller
# masses hanging a little lower. bare: trunk showing under the crown. Branches leave the trunk
# just under the crown and go out and up into the ring masses; twigs: small straight branches
# lower on the trunk, bare or with a small tuft (2 x 2 at least) that never reaches the crown.
OAK = {
    "small":   dict(bare=3,  core=(1, 3), ring=(2, 1, 2), tufts=1, hang=0, thick=1, split=None, twigs=0),
    "medium":  dict(bare=5,  core=(2, 4), ring=(3, 1, 3), tufts=1, hang=1, thick=1, split=None, twigs=1),
    "large":   dict(bare=7,  core=(3, 5), ring=(4, 2, 4), tufts=2, hang=1, thick=2, split=5, twigs=2),
    "ancient": dict(bare=10, core=(4, 7), ring=(5, 3, 5), tufts=3, hang=2, thick=2, split=7, twigs=3),
}
AXES = ["+x", "+z", "-x", "-z"]
# Villagers are three blocks tall: past the trunk and its roots nothing hangs lower than this
# (blocks above the foot), so they can walk under any oak.
HEADROOM = 3
COMPASS8 = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1)]


def _step(d):
    return {"+x": (1, 0), "-x": (-1, 0), "+z": (0, 1), "-z": (0, -1)}[d]


def oak_plan(size, variant):
    """An oak grown by rules, varied by a seed per size and variant. The trunk (a wider lower
    part and a narrower upper one on the big trees, roots at its foot) goes up into the crown.
    The crown is a cluster of cube-ish masses, rounded overall: a tall core over the trunk,
    masses round its lower half pushed out (the crown's widest part), smaller light ones on top,
    one or two hanging a little lower; they overlap freely. Short stout branches leave the trunk
    just under the crown and go out, then up into the masses round it, showing beneath it."""
    P = OAK[size]
    w = OAK_TRUNK[size]
    rnd = random.Random(zlib.crc32(f"oak {size} {variant} v3".encode()))
    t = Oak(w)
    lo_c, hi_c = (w - 1) // 2, w // 2                          # the trunk's middle column(s)
    bare = P["bare"] + rnd.choice([0, 0, 1])
    ca, ch = P["core"]
    rn, ra, rh = P["ring"]
    ring_y = bare + 1                                           # the ring masses' foot
    core_y = ring_y + 1                                         # the core starts a row higher
    t.main_y = core_y
    top_y = core_y + ch                                         # the core's top + 1
    # Trunk: into the core.
    if P["split"]:
        sx, sz = rnd.choice([(0, 0), (1, 0), (0, 1), (1, 1)])
        t.trunk(P["split"], core_y + 1, upper=(sx, sx + w - 2, sz, sz + w - 2))
    else:
        t.trunk(core_y + 1, core_y + 1)
    if w >= 2:
        r = 1 if w < 4 else 2
        for d in AXES:
            if rnd.random() < 0.75:
                dx, dz = _step(d)
                h = rnd.choice([1, 2] if w < 4 else [2, 3])
                if dx:
                    x = w if dx > 0 else -r
                    t.root(x, lo_c, x + r - 1, hi_c, h)
                else:
                    z = w if dz > 0 else -r
                    t.root(lo_c, z, hi_c, z + r - 1, h)

    def cube(cx, cz, a, y0, h, colour):
        """A mass centred on column (cx, cz) of the trunk's middle (offsets), a blocks each way."""
        t.mass(lo_c + cx - a, y0, lo_c + cz - a, hi_c + cx + a, y0 + h - 1, hi_c + cz + a, colour)

    # The core: tall, over the trunk, nudged a block off centre.
    nx, nz = rnd.choice([(0, 0), (1, 0), (0, 1), (-1, 0), (0, -1)])
    cube(nx, nz, ca, core_y, ch, UPPER)
    # The ring: spread round the compass from a random start, every other point for few masses.
    start = rnd.randrange(8)
    stepk = 8 // rn if rn <= 4 else 1
    points = [COMPASS8[(start + k * stepk + (k * 3 if rn > 4 else 0)) % 8] for k in range(rn)]
    seen = set()
    ring = []
    for (dx, dz) in points:
        if (dx, dz) in seen:
            continue
        seen.add((dx, dz))
        diag = dx != 0 and dz != 0
        dist = ca + (0 if diag else 1) - (1 if diag and ca > 2 else 0)
        a2 = ra + rnd.choice([0, 0, 1]) if ra > 1 else ra
        h2 = rh + rnd.choice([0, -1]) if rh > 2 else rh
        y = ring_y + rnd.choice([0, 0, 1, -1 if rh > 2 else 0])
        cx, cz = dx * dist, dz * dist
        cube(cx, cz, a2, y, h2, LOWER)
        ring.append((dx, dz, cx, cz, y, a2))
    # Branches: out of the trunk two rows under the ring, along the axis nearest each ring mass,
    # then up into it.
    branch_y = max(HEADROOM, ring_y - 2)
    used = set()
    for (dx, dz, cx, cz, y, a2) in ring:
        d = ("+x" if dx > 0 else "-x") if dx != 0 else ("+z" if dz > 0 else "-z")
        if dx != 0 and dz != 0 and rnd.random() < 0.5:                  # a diagonal mass: either axis
            d = "+z" if dz > 0 else "-z"
        if d in used:
            continue
        used.add(d)
        sdx, sdz = _step(d)
        reach = abs(cx) if sdx else abs(cz)
        out = max(1, reach - (w - 1 - lo_c if (sdx > 0 or sdz > 0) else lo_c))
        by = max(HEADROOM, branch_y + rnd.choice([0, 0, -1]))
        t.branch(d, by, out, max(1, y - by), thick=P["thick"])
    # Twigs: straight, out of the trunk below the crown, on sides the branches did not take
    # first; a small tuft at the end of most, kept a row clear of the crown, or none.
    free = [d for d in AXES if d not in used] + [d for d in AXES if d in used]
    lo_y, hi_y = max(HEADROOM, bare // 2), ring_y - 4
    heights = list(range(lo_y, hi_y + 1))
    rnd.shuffle(heights)
    for k in range(min(P["twigs"], len(heights))):
        d = free[k % len(free)]
        y = heights[k]
        out = rnd.choice({"medium": [1, 2], "large": [2, 2, 3], "ancient": [2, 3, 4]}[size])
        e = t.branch(d, y, out, 0)
        if rnd.random() < 0.7:
            sdx, sdz = _step(d)
            r = 1 if size != "ancient" or rnd.random() < 0.5 else 2   # 2 x 2, or 3 x 3 on the giants
            side = rnd.choice([0, -1]) if r == 1 else -1
            if sdx:
                x0 = e[0] if sdx > 0 else e[0] - r
                t.mass(x0, y, e[2] + side, x0 + r, y + 1, e[2] + side + r, UPPER)
            else:
                z0 = e[2] if sdz > 0 else e[2] - r
                t.mass(e[0] + side, y, z0, e[0] + side + r, y + 1, z0 + r, UPPER)
    # Hanging masses: smaller, a row or two lower, between ring masses.
    for k in range(P["hang"]):
        dx, dz = COMPASS8[(start + 1 + k * 4) % 8]
        a3 = max(1, ra - 1)
        dist = ca + 1
        cube(dx * dist, dz * dist, a3, ring_y - 1, max(2, rh - 1), LOWER)
    # Tufts on top: small, light, off the middle.
    spots = [(1, 1), (-1, -1), (1, -1), (-1, 1)]
    rnd.shuffle(spots)
    for k in range(P["tufts"]):
        sx, sz = spots[k]
        a4 = max(1, ca // 2)
        off = max(0, ca - a4)
        cube(nx + sx * off, nz + sz * off, a4, top_y, 1 + (k == 0 and size != "small"), CROWN)
    for (kind, part, x0, y0, z0, x1, y1, z1, col) in t.boxes:
        if part not in ("trunk", "root"):
            assert y0 >= HEADROOM, f"oak {size} {variant}: a {part} at {(x0, y0, z0)} is too low to walk under"
    return t


def oak(size, variant):
    return oak_plan(size, variant).model(f"oak_{size}_{variant}")


def oak_shapes():
    """Every tree's boxes, for the game, oaks then pines: [(size, variant, trunk width, boxes)]."""
    out = []
    for size in OAK_SIZES:
        for v in range(3):
            t = oak_plan(size, v)
            out.append((size, v, t.w, [(b[0],) + tuple(b[2:8]) for b in t.boxes]))
    for size in PINE_SIZES:
        for v in range(3):
            t = pine_plan(size, v)
            out.append((size, v, t.w, [(b[0],) + tuple(b[2:8]) for b in t.boxes]))
    return out


def write_shapes(path):
    """Write the oaks' boxes as C# for the game (Assets/Game/Voxels/TreeShapes.cs)."""
    header, boxes = [], []
    reach = height = 0
    for size, v, w, bs in oak_shapes():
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
    def rows(vals, per):
        return "\n".join("            " + ", ".join(str(x) for x in vals[i:i + per]) + "," for i in range(0, len(vals), per))
    text = f"""// Generated by Tools/voxart/build.py from flora.py (the trees' boxes): do not edit by hand.
namespace Hearth.Voxels
{{
    /// <summary>The trees' shapes at one model voxel per block, as their voxel-art models are built:
    /// per model (oaks: size * 3 + variant; pines after them, Pines + size * 3 + variant) its boxes
    /// relative to the trunk's corner block, unturned: x0, y0, z0, x1, y1, z1 and kind (1 wood:
    /// log blocks, 2 leaves: the tree's own leaf block).</summary>
    public static class TreeShapes
    {{
        public const int Models = {len(header) // 10};
        public const int Pines = {len(OAK_SIZES) * 3};
        /// <summary>Farthest column any tree reaches from its trunk's corner, turned any way.</summary>
        public const int MaxReach = {reach};
        /// <summary>Tallest tree, its foot block to its top block.</summary>
        public const int MaxHeight = {height};
        public const int Stride = 10;
        public const int Wood = 1, Leaves = 2;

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


# ------------------------------------------------------------------ pines at 1:1
# Pines like the oaks: one voxel per block, boxes the game also reads. A tall straight trunk; the
# crown in tiers, wider at the foot and narrower going up, each tier a square slab nudged a block
# off the one under it with a few branch tips poking out of its lower row (never a smooth cone or a
# neat stack of discs); a spire on top; on the big ones a bare stub or two under the lowest tier.
# Lower tiers darker, upper ones lighter. Nothing but the trunk below three blocks (headroom).
PINE = {
    #          trunk  bare  tiers (reach past the trunk, height), bottom up        spire stubs
    "small":  dict(w=1, bare=3, tiers=[(2, 2), (1, 2)], spire=2, stubs=0),
    "medium": dict(w=1, bare=3, tiers=[(3, 2), (2, 2), (2, 2), (1, 2)], spire=2, stubs=0),
    "large":  dict(w=2, bare=5, tiers=[(4, 3), (3, 2), (3, 2), (2, 2), (2, 2), (1, 2)], spire=3, stubs=2),
}
PINE_SIZES = ["small", "medium", "large"]
PINE_TONES = ["PINE_DARK", "PINE", "PINE_LIGHT"]


def pine_plan(size, variant):
    P = PINE[size]
    w = P["w"]
    rnd = random.Random(zlib.crc32(f"pine {size} {variant}".encode()))
    t = Oak(w)
    lo_c, hi_c = (w - 1) // 2, w // 2
    tiers = list(P["tiers"])
    if variant == 1 and len(tiers) > 2:
        tiers.insert(1, tiers[1])                               # one more tier: a taller tree
    y = P["bare"] + (variant == 2)
    total = y + sum(h for _, h in tiers)
    t.trunk(total, total)
    if w >= 2:
        for d in rnd.sample(AXES, 2):
            dx, dz = _step(d)
            x = w if dx > 0 else -1 if dx < 0 else lo_c
            z = w if dz > 0 else -1 if dz < 0 else lo_c
            t.root(x, z, x, z, 1)
    ox = oz = 0
    n = len(tiers)
    for k, (r, h) in enumerate(tiers):
        if k:                                                   # nudged off the tier under it
            ox, oz = rnd.choice([(0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)])
            if r <= 1:
                ox = oz = 0
        tone = PINE_TONES[min(2, k * 3 // n)]
        x0, x1 = lo_c - r + ox, hi_c + r + ox
        z0, z1 = lo_c - r + oz, hi_c + r + oz
        t.mass(x0, y, z0, x1, y + h - 1, z1, tone)
        if r >= 2 and h >= 2:                                   # branch tips out of its side, 2 x 2 at least
            for d in rnd.sample(AXES, 2):
                dx, dz = _step(d)
                span = 2 if r < 3 else 3
                if dx:
                    x = x1 + 1 if dx > 0 else x0 - 1
                    z = rnd.randint(z0, z1 - span + 1)
                    t.mass(x, y, z, x, y + 1, z + span - 1, tone)
                else:
                    z = z1 + 1 if dz > 0 else z0 - 1
                    x = rnd.randint(x0, x1 - span + 1)
                    t.mass(x, y, z, x + span - 1, y + 1, z, tone)
        y += h
    t.mass(lo_c, y, lo_c, hi_c, y + P["spire"] - 1, hi_c, "PINE_LIGHT")   # the spire
    t.main_y = P["bare"]
    # Bare stubs under the lowest tier (straight, short, no needles), above head height.
    for k in range(P["stubs"]):
        sy = HEADROOM + k % max(1, P["bare"] - HEADROOM)
        if sy >= P["bare"] + (variant == 2):
            break
        t.branch(rnd.choice(AXES), sy, rnd.choice([1, 2]), 0)
    for (kind, part, x0, y0, z0, x1, y1, z1, col) in t.boxes:
        if part not in ("trunk", "root"):
            assert y0 >= HEADROOM, f"pine {size} {variant}: a {part} at {(x0, y0, z0)} is too low to walk under"
    return t


def pine(size, variant):
    return pine_plan(size, variant).model(f"pine_{size}_{variant}")
