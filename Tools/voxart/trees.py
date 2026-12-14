"""
Trees at half a block per voxel (two voxels to a block), after the user's references: a trunk with
character (flared at its foot, roots on the big ones, limbs that show on their way to the crown)
and a crown of rounded lumps clustered like a head of broccoli, each lump lit on its top and dark
underneath. Pines are cones of rounded tiers with drooping rims, birches slim white stems with a
column of small lumps, apple trees wide and low, orange trees a compact globe.

The game draws these models at half a block per voxel (FloraRenderSystem.TreeMatrix). For the
world (log and leaf blocks, felling, the forest's spacing) each tree is also reduced to blocks and
written as boxes in TreeShapes.cs, in the same format as before: wood blocks where any of a block's
eight voxels is wood, leaf blocks where three or more are leaves, fruit cells just outside the
crown. The trunk spans blocks x, z 0..w-1; voxels 0..2w-1.
"""
import random
import zlib

from voxlib import Model

HEADROOM = 3            # blocks: nothing but the trunk and its roots below this
V = 2                   # voxels per block
WOOD, LEAVES, FRUIT = 1, 2, 3
VARIANTS = 5

TONES = {
    "oak": ("OAK_DARK", "OAK", "OAK_LIGHT"),
    "pine": ("PINE_DARK", "PINE", "PINE_LIGHT"),
    "pine_b": ("PINE_B_DARK", "PINE_B", "PINE_B_LIGHT"),
    "birch": ("BIRCH_LEAF_DARK", "BIRCH_LEAF", "BIRCH_LEAF_LIGHT"),
    "apple": ("APPLE_LEAF_DARK", "APPLE_LEAF", "APPLE_LEAF_LIGHT"),
    "orange": ("ORANGE_LEAF_DARK", "ORANGE_LEAF", "ORANGE_LEAF_LIGHT"),
    "cactus": ("BERRY_DARK", "DYE_FLOWER", "ROSE"),           # its flowers
}
CACTUS_SKIN = ("SAGE", "SAGE_DARK", "LEAF_LIGHT")
BARK = ("BARK", "BARK_DARK", "BARK_LIGHT")
BIRCH_BARK = ("BIRCH_BARK", "BIRCH_DARK", "BIRCH_BARK")
DIRS8 = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1)]


class HalfTree:
    """A tree built in voxels (half a block each): wood voxels (trunk, roots, limbs) and leaf
    voxels grouped in lumps; reduced to block boxes for the game."""

    def __init__(self, w, tones, bark=BARK):
        self.w = w                                  # trunk width in blocks
        self.t = 2 * w                              # in voxels
        self.c = (2 * w - 1) / 2                    # the trunk's middle, in voxels
        self.tones, self.bark = tones, bark
        self.wood = {}                              # voxel -> "trunk" | "root" | "limb" | "mark"
        self.leaf = {}                              # voxel -> lump index
        self.lumps = []                             # (y0, y1)
        self.fruit_n = 0
        self.rnd = None
        self._boxes = None

    # -- building, in voxels -------------------------------------------------------------
    def wbox(self, x0, y0, z0, x1, y1, z1, kind="trunk"):
        for x in range(min(x0, x1), max(x0, x1) + 1):
            for y in range(min(y0, y1), max(y0, y1) + 1):
                for z in range(min(z0, z1), max(z0, z1) + 1):
                    if self.wood.get((x, y, z)) != "trunk":
                        self.wood[(x, y, z)] = kind

    def lump(self, x0, y0, z0, x1, y1, z1, cut=2):
        """A rounded lump: a box with its edges and corners chamfered `cut` voxels."""
        x0, x1 = sorted((x0, x1)); y0, y1 = sorted((y0, y1)); z0, z1 = sorted((z0, z1))
        k = len(self.lumps)
        self.lumps.append((y0, y1))
        for x in range(x0, x1 + 1):
            for y in range(y0, y1 + 1):
                for z in range(z0, z1 + 1):
                    ex, ey, ez = min(x - x0, x1 - x), min(y - y0, y1 - y), min(z - z0, z1 - z)
                    # a box with rounded edges and corners of radius `cut` (in voxels)
                    sx, sy, sz = max(0, cut - ex), max(0, cut - ey), max(0, cut - ez)
                    if sx * sx + sy * sy + sz * sz > cut * cut:
                        continue
                    if (x, y, z) not in self.leaf:
                        self.leaf[(x, y, z)] = k

    def lump_at(self, cx, cz, half_x, half_z, y0, h, cut=2):
        """A lump centred on (cx, cz) (half voxels allowed: rounded to the grid), h tall."""
        x0, z0 = int(round(cx - half_x)), int(round(cz - half_z))
        self.lump(x0, y0, z0, x0 + 2 * half_x, y0 + h - 1, z0 + 2 * half_z, cut)

    def limb(self, frm, to, thick):
        """A limb from a point on the trunk to a lump: out along the longer way, rising a voxel
        for each two out, then up into the lump; `thick` voxels square."""
        x, y, z = frm
        tx, ty, tz = to
        n = 0
        while (x, z) != (tx, tz):
            if abs(tx - x) >= abs(tz - z):
                x += 1 if tx > x else -1
            else:
                z += 1 if tz > z else -1
            n += 1
            if n % 2 == 0 and y < ty:
                y += 1
            self.wbox(x, y, z, x + thick - 1, y + thick - 1, z + thick - 1, "limb")
        self.wbox(x, y, z, x + thick - 1, ty, z + thick - 1, "limb")

    def trunk(self, top, flare=0, lean=None):
        """The trunk up to voxel `top`, flared `flare` voxels round its foot (a step in, a voxel
        up per step), optionally stepped a voxel aside at `lean` = (y, dx, dz)."""
        t = self.t
        dx = dz = 0
        for y in range(0, top + 1):
            if lean and y == lean[0]:
                dx, dz = lean[1], lean[2]
            f = max(0, flare - y // 2)
            self.wbox(dx - f, y, dz - f, dx + t - 1 + f, y, dz + t - 1 + f, "trunk")
        self.trunk_lean = (dx, dz)

    def root(self, d, out, h):
        """A root out of the trunk's foot on side d (dx, dz): `out` voxels, h tall at the trunk,
        a voxel lower every two out."""
        dx, dz = d
        t = self.t
        mid0, mid1 = t // 2 - 1, t // 2
        for k in range(out):
            hh = max(0, h - 1 - k // 2)
            if dx:
                x = (t + k) if dx > 0 else (-1 - k)
                self.wbox(x, 0, mid0, x, hh, mid1, "root")
            else:
                z = (t + k) if dz > 0 else (-1 - k)
                self.wbox(mid0, 0, z, mid1, hh, z, "root")

    # -- the game's blocks ---------------------------------------------------------------
    @property
    def boxes(self):
        if self._boxes is None:
            self._boxes = self._reduce()
        return self._boxes

    def _reduce(self):
        count_w, count_l = {}, {}
        for (x, y, z) in self.wood:
            b = (x // V, y // V, z // V)
            count_w[b] = count_w.get(b, 0) + 1
        for (x, y, z) in self.leaf:
            if (x, y, z) in self.wood:
                continue
            b = (x // V, y // V, z // V)
            count_l[b] = count_l.get(b, 0) + 1
        wood = set(count_w)
        leaves = {b for b, n in count_l.items() if n >= 3 and b not in wood and b[1] >= HEADROOM}
        # Wood below head height outside the trunk's columns only where it stands on the foot row
        # (roots): anything else low is dropped from the blocks (still drawn).
        w = self.w
        inside = lambda b: 0 <= b[0] < w and 0 <= b[2] < w
        wood = {b for b in wood if inside(b) or b[1] >= HEADROOM or self._grounded(b, wood)}
        boxes = []
        # The trunk first: its columns up from the foot while every one is wood.
        top = -1
        while all((x, top + 1, z) in wood for x in range(w) for z in range(w)):
            top += 1
        if top >= 0:
            boxes.append((WOOD, "trunk", 0, 0, 0, w - 1, top, w - 1, None))
            wood -= {(x, y, z) for x in range(w) for y in range(top + 1) for z in range(w)}
        # Low wood outside the trunk (roots, the flare, extra stems) as columns up from the foot
        # row, so no box of it starts above the ground below head height.
        low = {b for b in wood if b[1] < HEADROOM}
        cols = {}
        for (x, y, z) in low:
            cols[(x, z)] = max(cols.get((x, z), -1), y)
        for (x, z), ytop in sorted(cols.items()):
            boxes.append((WOOD, "root", x, 0, z, x, ytop, z, None))
        boxes += [(WOOD, "branch", *b, None) for b in _merge(wood - low)]
        boxes += [(LEAVES, "mass", *b, None) for b in _merge(leaves)]
        boxes += [(FRUIT, "fruit", x, y, z, x, y, z, None) for (x, y, z) in self._fruit(count_l, set(count_w))]
        return boxes

    def _grounded(self, b, wood):
        x, y, z = b
        return all((x, yy, z) in wood for yy in range(0, y + 1))

    def _fruit(self, count_l, wood):
        """Fruit cells where a fruit hangs touching the crown, never floating: an empty block
        right under a leaf block whose whole bottom row of voxels is leaves (the game hangs the
        fruit's top into it), above head height, out at the crown's rim where it shows; spread
        round the four quarters, never two close."""
        if not self.fruit_n:
            return []
        leafy = {b for b, n in count_l.items() if n >= 3}
        c = (self.w - 1) / 2
        far = {}
        for (x, y, z) in leafy:
            q = (x >= c, z >= c)
            far[q] = max(far.get(q, 0), max(abs(x - c), abs(z - c)))
        spots = set()
        # Nestled in the crown's surface: a block with a leaf voxel or two in it (not enough to be
        # a leaf block): the fruit, drawn across most of the block, sits against them.
        for b, n in count_l.items():
            if n <= 2 and b not in wood and b[1] >= HEADROOM:
                x, y, z = b
                # it hangs: leaves at its upper row or right over it, never only under it (a fruit
                # sitting on top of the crown)
                upper = any((V * x + i, V * y + 1, V * z + j) in self.leaf for i in range(V) for j in range(V))
                over = any((V * x + i, V * y + 2, V * z + j) in self.leaf for i in range(V) for j in range(V))
                if upper or over:
                    spots.add(b)
        # Hanging under the crown's rim: an empty block under a leaf block with leaves in its
        # bottom row (the fruit's top reaches into that row).
        for (x, y, z) in leafy:
            p = (x, y - 1, z)
            if p in count_l or p in wood or p[1] < HEADROOM:
                continue
            if not any((V * x + i, V * y, V * z + j) in self.leaf for i in range(V) for j in range(V)):
                continue
            if max(abs(x - c), abs(z - c)) < far[(x >= c, z >= c)] - 1.5:
                continue                                        # deep under the crown: unseen
            spots.add(p)
        spots = {p for p in spots if not any((V * p[0] + i, V * p[1] + k, V * p[2] + j) in self.wood
                                             for i in range(V) for j in range(V) for k in range(V))}
        # Only on the crown's lower half, at its sides and under it: never up on its top.
        ys = [b[1] for b in leafy]
        low = min(ys) + (max(ys) - min(ys)) // 2
        spots = {p for p in spots if p[1] <= low}
        quarters = {}
        for p in sorted(spots):
            quarters.setdefault((p[0] >= c, p[2] >= c), []).append(p)
        for q in quarters.values():
            self.rnd.shuffle(q)
        order = sorted(quarters)
        self.rnd.shuffle(order)
        chosen = []
        while len(chosen) < self.fruit_n and any(quarters[q] for q in order):
            for q in order:
                while quarters[q]:
                    p = quarters[q].pop()
                    if all(max(abs(p[i] - o[i]) for i in range(3)) >= 2 for o in chosen):
                        chosen.append(p)
                        break
                if len(chosen) >= self.fruit_n:
                    break
        return chosen

    # -- the models ------------------------------------------------------------------------
    def model(self, name, part="all"):
        """part "wood" (trunk, roots, limbs: it stands still) or "crown" (the leaves: the game
        sways it). The pivot is the voxel under the trunk's corner."""
        m = Model(name)
        solid = set(self.wood) | set(self.leaf)
        bark, dark_b, light_b = self.bark
        if part in ("all", "wood"):
            for (x, y, z), kind in self.wood.items():
                if kind == "mark":
                    col = dark_b
                elif kind == "root" or (kind == "trunk" and y <= 1 and self.bark is BARK):
                    col = dark_b
                elif kind == "limb" and (x, y + 1, z) not in solid:
                    col = light_b
                else:
                    col = bark
                m.set(x, y, z, col)
        if part in ("all", "crown"):
            dark, mid, light = self.tones
            # One green, the light only on each lump's crown (its top row) and the dark only on its
            # underside (its bottom row): the rounded steps between stay the same green.
            for (x, y, z), k in self.leaf.items():
                if (x, y, z) in self.wood:
                    continue
                y0, y1 = self.lumps[k]
                if y >= y1 - 0 and (x, y + 1, z) not in solid:
                    col = light
                elif y <= y0 and (x, y - 1, z) not in solid:
                    col = dark
                else:
                    col = mid
                m.set(x, y, z, col)
        m.set_pivot(0, -1, 0)
        return m


def _merge(cells):
    """Block cells as few boxes: grow along x, then z, then y."""
    cells = set(cells)
    out = []
    while cells:
        x0, y0, z0 = min(cells, key=lambda p: (p[1], p[2], p[0]))
        x1 = x0
        while (x1 + 1, y0, z0) in cells:
            x1 += 1
        z1 = z0
        while all((x, y0, z1 + 1) in cells for x in range(x0, x1 + 1)):
            z1 += 1
        y1 = y0
        while all((x, y1 + 1, z) in cells for x in range(x0, x1 + 1) for z in range(z0, z1 + 1)):
            y1 += 1
        out.append((x0, y0, z0, x1, y1, z1))
        cells -= {(x, y, z) for x in range(x0, x1 + 1) for y in range(y0, y1 + 1) for z in range(z0, z1 + 1)}
    return out


def _rnd(kind, size, variant):
    return random.Random(zlib.crc32(f"{kind} {size} {variant} half v1".encode()))


# ------------------------------------------------------------------ the species
# After Stonehearth's own trees and the modders' advice (as few voxels as will do, no clutter where
# the trunk meets the crown, nothing curvy): one big rounded crown, now and then a smaller one
# beside it, on a plain straight trunk that shows below; one green.

def _crown(t, cx, cz, a, b, y0, h, cut):
    t.lump_at(cx, cz, a, b, y0, h, cut=cut)


OAK = {
    #          trunk  flare  bare  crown (half width, height, rounding)  side lump (half, height)
    "small":   dict(w=1, flare=0, bare=7,  crown=(4, 8, 2),   side=None),
    "medium":  dict(w=2, flare=1, bare=8,  crown=(6, 11, 3),  side=(3, 6)),
    "large":   dict(w=3, flare=1, bare=9,  crown=(8, 14, 4),  side=(4, 8)),
    "ancient": dict(w=4, flare=2, bare=10, crown=(10, 17, 5), side=(5, 9)),
}
OAK_SIZES = ["small", "medium", "large", "ancient"]


def oak(size, variant):
    """An oak: a plain trunk, a little wider at its foot, up into one big rounded crown a little
    wider than it is tall; on the bigger ones a smaller rounded crown low on one side, joined to
    the big one."""
    P = OAK[size]
    rnd = _rnd("oak", size, variant)
    t = HalfTree(P["w"], TONES["oak"])
    t.rnd = rnd
    c = t.c
    a, h, cut = P["crown"]
    a += rnd.choice([0, 0, 1])
    b = a - rnd.choice([0, 1])
    if rnd.random() < 0.5:
        a, b = b, a
    y0 = P["bare"] + rnd.choice([0, 1])
    t.trunk(y0 + h // 2)
    if P["flare"]:
        for d in rnd.sample([(1, 0), (-1, 0), (0, 1), (0, -1)], 2 + (P["flare"] > 1)):
            t.root(d, P["flare"] + 1, P["flare"] + 1)
    ox, oz = rnd.choice([(0, 0), (1, 0), (0, 1), (-1, 0), (0, -1)])
    _crown(t, c + ox, c + oz, a, b, y0, h, cut)
    if P["side"] and variant % 5 != 4:
        sa, sh = P["side"]
        dx, dz = rnd.choice([(1, 0), (-1, 0), (0, 1), (0, -1)])
        sx, sz = c + ox + dx * (a if dx else 0), c + oz + dz * (b if dz else 0)
        _crown(t, sx, sz, sa, sa, y0 - 1 + rnd.choice([0, 1, 2]), sh, max(1, cut - 2))
    return t


PINE = {
    #          trunk  bare  tiers bottom up: (half width, height)                 gap  spire
    "small":  dict(w=1, bare=6, tiers=[(4, 4), (3, 4), (2, 3)], gap=1, spire=3),
    "medium": dict(w=1, bare=6, tiers=[(5, 4), (4, 4), (3, 4), (2, 3)], gap=1, spire=3),
    "large":  dict(w=2, bare=7, tiers=[(7, 5), (6, 5), (5, 4), (4, 4), (2, 3)], gap=1, spire=3),
}
PINE_SIZES = ["small", "medium", "large"]


def pine(size, variant):
    """A pine like the highland pines: a tall straight trunk with rounded tiers spaced up it,
    each a little narrower than the one under it, the trunk showing in the gaps; a small spire on
    top."""
    P = PINE[size]
    rnd = _rnd("pine", size, variant)
    t = HalfTree(P["w"], TONES["pine_b"] if variant % 5 in (1, 3) else TONES["pine"])
    t.rnd = rnd
    c = t.c
    y = P["bare"] + (variant == 2)
    tiers = list(P["tiers"])
    if variant in (1, 4):
        tiers.insert(1, tiers[1])
    top = y
    for k, (r, h) in enumerate(tiers):
        nx, nz = (0, 0) if k in (0, len(tiers) - 1) or rnd.random() < 0.6 else rnd.choice([(1, 0), (-1, 0), (0, 1), (0, -1)])
        _crown(t, c + nx, c + nz, r, r, y, h, min(2, r - 1, (h - 1) // 2))
        top = y + h
        y += h + P["gap"]
    t.trunk(top - 2)
    _crown(t, c, c, 1, 1, top, P["spire"], 0)
    return t


BIRCH = {
    #          trunk  stem height  crown (half width, height)  side lump
    "small":  dict(w=1, h=16, crown=(3, 8), side=None),
    "medium": dict(w=1, h=21, crown=(4, 10), side=(2, 5)),
    "large":  dict(w=2, h=26, crown=(5, 13), side=(3, 6)),
}
BIRCH_SIZES = ["small", "medium", "large"]


def birch(size, variant):
    """A birch: a slim white stem with black bars, standing clear, and high on it a tall rounded
    crown of light green; on the bigger ones a small lump lower down the stem."""
    P = BIRCH[size]
    rnd = _rnd("birch", size, variant)
    t = HalfTree(P["w"], TONES["birch"], bark=BIRCH_BARK)
    t.rnd = rnd
    m0 = t.t // 2 - 1
    H = P["h"] + 2 * (variant == 1)
    t.wbox(m0, 0, m0, m0 + 1, H - 3, m0 + 1, "trunk")
    for k, y in enumerate(range(2 + rnd.randint(0, 1), H - 6, 3)):    # black bars round the stem
        face = (k + rnd.randint(0, 1)) % 4
        bar = [((m0 + 1, y, m0), (m0 + 1, y, m0 + 1)), ((m0, y, m0), (m0 + 1, y, m0)),
               ((m0, y, m0), (m0, y, m0 + 1)), ((m0, y, m0 + 1), (m0 + 1, y, m0 + 1))][face]
        for p in bar:
            t.wood[p] = "mark"
    a, h = P["crown"]
    cx = cz = m0 + 0.5
    _crown(t, cx, cz, a, a - (variant % 2), H - h, h, min(3, a - 1))
    if P["side"] and variant % 5 != 3:
        sa, sh = P["side"]
        dx, dz = rnd.choice([(1, 0), (-1, 0), (0, 1), (0, -1)])
        _crown(t, cx + dx * (sa + 1), cz + dz * (sa + 1), sa, sa, H - h - sh + 2, sh, 1)
        t.wbox(m0 + (dx > 0), H - h - sh // 2, m0 + (dz > 0), m0 + (dx > 0) + dx * (sa), H - h - sh // 2, m0 + (dz > 0) + dz * (sa), "limb")
    return t


FRUIT_TREE = {
    #          trunk  fork  lumps (half width, height)  around  fruit
    "small":  dict(w=1, fork=6, lump=(3, 6), around=2, fruit=5),
    "medium": dict(w=1, fork=6, lump=(3, 7), around=3, fruit=8),
    "large":  dict(w=2, fork=7, lump=(4, 8), around=3, fruit=12),
}
FRUIT_SIZES = ["small", "medium", "large"]


def fruit(kind, size, variant):
    """An orchard tree. The apple: a short trunk forking at head height into two or three limbs
    that show, each holding a rounded lump of light green, a lump on top in the middle, so the
    crown is a low wide cloud; the apples at its rim. The orange: a short trunk, a dense round
    crown a little taller than wide with a smaller lump on its crown, darker; the oranges all over
    it."""
    P = FRUIT_TREE[size]
    rnd = _rnd(kind, size, variant)
    t = HalfTree(P["w"], TONES[kind])
    t.rnd = rnd
    c = t.c
    ha, h = P["lump"]
    fork = P["fork"]
    if kind == "apple":
        t.trunk(fork + 1)
        start = rnd.randrange(4)
        dirs = [DIRS8[(2 * start + k * 8 // P["around"]) % 8] for k in range(P["around"])]
        reach = ha + 1
        for (dx, dz) in dirs:
            sx, sz = c + dx * reach, c + dz * reach
            ly = fork + 1 + rnd.choice([0, 1])
            t.lump_at(sx, sz, ha, ha, ly, h, cut=2)
            th = 2 if P["w"] >= 2 else 1
            fx = int(round(c)) + (dx > 0) - (dx < 0)
            fz = int(round(c)) + (dz > 0) - (dz < 0)
            t.limb((fx, fork - 1, fz), (int(round(sx)), ly + 1, int(round(sz))), th)
        t.lump_at(c, c, ha, ha, fork + h - 2, h - 1, cut=2)      # the lump on top, in the middle
        t.fruit_n = P["fruit"]
    else:
        # A low round bush of a crown, a little wider than tall, on a short trunk: a big rounded
        # dome and two smaller lumps bulging low at its sides, a dark glossy green.
        t.trunk(fork + 3)
        a = ha + 2
        t.lump_at(c, c, a, a, fork, 2 * a - 1, cut=4)          # its foot above head height
        start = rnd.randrange(4)
        for k in (0, 2):
            dx, dz = [(1, 0), (0, 1), (-1, 0), (0, -1)][(start + k) % 4]
            t.lump_at(c + dx * (a - 1), c + dz * (a - 1), ha - 1, ha - 1, fork, 2 * ha - 1, cut=2)
        t.fruit_n = P["fruit"] + 2
    return t


CACTUS = {
    #          height (voxels)  arms
    "small":  dict(h=6, arms=0),
    "medium": dict(h=9, arms=1),
    "large":  dict(h=12, arms=2),
}
CACTUS_SIZES = ["small", "medium", "large"]


def cactus(size, variant):
    """A desert cactus: a ribbed green column, on the bigger ones arms that go out a little and
    turn up (a saguaro), a few pink flowers on its top."""
    P = CACTUS[size]
    rnd = _rnd("cactus", size, variant)
    t = HalfTree(1, TONES["cactus"], bark=CACTUS_SKIN)
    t.rnd = rnd
    H = P["h"] + rnd.randint(0, 2)
    t.trunk(H)
    for y in range(1, H, 3):                                   # ribs: darker stripes up the column
        t.wood[(0, y, 0)] = "mark"
        t.wood[(1, y + 1, 1)] = "mark"
    sides = [(1, 0), (-1, 0), (0, 1), (0, -1)]
    rnd.shuffle(sides)
    for k in range(P["arms"]):
        dx, dz = sides[k]
        y = 6 + 2 * k + rnd.randint(0, 1)                      # above head height
        x0 = 2 if dx > 0 else -2 if dx < 0 else 0
        z0 = 2 if dz > 0 else -2 if dz < 0 else 0
        x1, z1 = x0 + (1 if dx == 0 else 1), z0 + (1 if dz == 0 else 1)
        t.wbox(x0, y, z0, x1, y + 1, z1, "limb")               # out from the column
        top = min(H - 1, y + 3 + rnd.randint(0, 1))
        t.wbox(x0, y, z0, x1, top, z1, "limb")                 # and up
    t.lump(0, H + 1, 0, 1, H + 1, 1, cut=0)                    # flowers on its top
    return t


# Every kind of tree the game grows, in TreeKind order (Oak = 1 ...), with its sizes and builder.
KINDS = [
    ("oak", OAK_SIZES, oak),
    ("pine", PINE_SIZES, pine),
    ("birch", BIRCH_SIZES, birch),
    ("apple", FRUIT_SIZES, lambda size, v: fruit("apple", size, v)),
    ("orange", FRUIT_SIZES, lambda size, v: fruit("orange", size, v)),
    ("cactus", CACTUS_SIZES, cactus),
]


def check(t, what):
    """As the game's test sees it: past the trunk's own columns, only boxes standing on the foot
    row (roots, extra stems) may start below head height."""
    for (kind, part, x0, y0, z0, x1, y1, z1, col) in t.boxes:
        inside = x0 >= 0 and z0 >= 0 and x1 < t.w and z1 < t.w
        if y0 > 0 and not (part == "trunk" and inside):
            assert y0 >= HEADROOM, f"{what}: a {part} at {(x0, y0, z0)} is too low to walk under"
