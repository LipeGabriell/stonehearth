"""
Trees and bushes. The trees are built in trees.py at half a block per voxel (rounded lumps on a
trunk with character) and reduced to blocks for the game's TreeShapes.cs. Bushes are at a fifth of
a block per voxel. Shapes are blocky boxes in clean tones, no speckle.
"""
import math
import random
import zlib

from voxlib import Model
import trees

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
    return [("flora", parts + [bush(v) for v in range(2)] + [mushroom(v) for v in range(2)] + [sapling()] + [fruit_model("apple"), fruit_model("orange")] + [fruit_stage(k, st) for k in ("apple", "orange") for st in (0, 1, "fallen")] + ground_cover())]


# ------------------------------------------------------------------ trees
# The trees themselves are built in trees.py, at half a block per voxel, and reduced to blocks
# for the game's TreeShapes.cs (see there).
WOOD, LEAVES, FRUIT = trees.WOOD, trees.LEAVES, trees.FRUIT
VARIANTS = trees.VARIANTS
HEADROOM = trees.HEADROOM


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


def fruit_stage(kind, stage):
    """The fruit as it grows (same scale as fruit_model, hung at a fruit cell): 0 a blossom (white
    petals round a yellow heart, pink-tipped on the apple), 1 a small green fruit; and "fallen", a
    ripe fruit lying on the ground, a little darker, its leaf gone."""
    col, dark = ("APPLE_RED", "APPLE_RED_DARK") if kind == "apple" else ("ORANGE_FRUIT", "ORANGE_FRUIT_DARK")
    m = Model(f"{kind}_fruit_{stage}")
    if stage == 0:
        for (dx, dz) in ((0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)):
            m.box(dx * 2 - 1 if dx else -1, 2, dz * 2 - 1 if dz else -1, dx * 2 if dx else 0, 2, dz * 2 if dz else 0, "WHITE")
        if kind == "apple":
            for (x, z) in ((2, -1), (-3, 0), (0, 2), (-1, -3)):
                m.set(x, 2, z, "ROSE")
        m.box(-1, 3, -1, 0, 3, 0, "HONEY")
        m.box(0, 0, 0, 0, 1, 0, "BARK")
        m.box(1, 1, 0, 2, 1, 1, "LEAF" if kind == "apple" else "LEAF_DARK")
    elif stage == 1:
        green = "LEAF_LIGHT" if kind == "apple" else "LEAF"
        m.box(-1, 0, -1, 1, 2, 1, green)
        m.box(-1, 0, -1, 1, 0, 1, "LEAF" if kind == "apple" else "LEAF_DARK")
        m.box(0, 3, 0, 0, 4, 0, "BARK")
        m.box(1, 4, 0, 2, 4, 0, "LEAF")
    else:
        m.box(-2, 0, -2, 2, 3, 2, col)
        m.box(-2, 0, -2, 2, 0, 2, dark)
        m.paint(-2, 3, -2, 2, 3, 2, dark)
        m.box(0, 4, 0, 1, 4, 0, "BARK_DARK")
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
KINDS = trees.KINDS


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
    /// <summary>The trees' shapes in blocks, reduced from their voxel-art models (half a block per voxel):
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
