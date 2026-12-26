"""
Items and furniture in voxel art (a tenth of a block per voxel).

Items are small enough to hold in two hands and to stack a few to a stockpile cell; they sit
on their bottom centre. Furniture and workshops stand on the bottom centre of the voxel they
are anchored to, facing +z; the bed reaches one block further along +x (its second cell).
"""
import math

from voxlib import INDEX, NAME, Model


def _round_edges(m, x0, y0, z0, x1, y1, z1):
    for x in (x0, x1):
        for z in (z0, z1):
            m.clear(x, y0, z, x, y1, z)


# ---------------------------------------------------------------------------- items
#
# In the Stonehearth manner (Tools/voxart/GUIA-ESTILO-ITENS.md): a few big shapes that read like a
# 16-bit sprite, chunky and soft (corners chipped once, never round), each material in two or
# three close tones (a lighter top or band, a darker foot; the game's light does the shading),
# wood grain in bands, a blue-grey iron. Things in a pile stay within 8 x 8 (four to a cell).

def _chip(m, x0, x1, z0, z1, y0, y1=None):
    """Chip the four vertical corners of a box from y0 to y1 (implied roundness)."""
    y1 = y0 if y1 is None else y1
    for x in (x0, x1):
        for z in (z0, z1):
            m.clear(x, y0, z, x, y1, z)


def _lump(m, x0, y0, z0, x1, y1, z1, colour, top=None):
    """A rounded lump: a block with its vertical edges chipped and its top a step in, the top
    a tone lighter if `top` is given."""
    m.box(x0, y0, z0, x1, y1, z1, colour)
    _chip(m, x0, x1, z0, z1, y0, y1)
    for x in range(x0, x1 + 1):
        for z in range(z0, z1 + 1):
            if x in (x0, x1) or z in (z0, z1):
                m.clear(x, y1, z, x, y1, z)
    if top:
        m.paint(x0, y1, z0, x1, y1, z1, top)
        m.paint(x0, y1 - 1, z0, x1, y1 - 1, z1, top, where=colour)
        m.paint(x0 + 1, y1 - 1, z0 + 1, x1 - 1, y1 - 1, z1 - 1, colour, where=top)


def _basket(m, x0, x1, z0, z1, h):
    """A woven basket: walls in bands of two straw tones, a light rim, rounded corners; open."""
    m.box(x0, 0, z0, x1, h, z1, "STRAW_SHADE")
    m.clear(x0 + 1, 1, z0 + 1, x1 - 1, h, z1 - 1)
    for y in range(1, h, 2):
        m.paint(x0, y, z0, x1, y, z1, "WOOD_LIGHT")
    m.paint(x0, h, z0, x1, h, z1, "STRAW")
    m.paint(x0, 0, z0, x1, 0, z1, "WOOD")
    _chip(m, x0, x1, z0, z1, 0, h)


def _heap(m, fruit, dark, leaf):
    """A woven basket heaped with big square fruit: four at the corners with gaps between, one
    on top in the middle, a leaf on it."""
    _basket(m, -4, 3, -4, 3, 3)
    m.box(-3, 1, -3, 2, 3, 2, dark)
    for (x, z) in ((-3, -3), (1, -3), (-3, 1), (1, 1)):
        m.box(x, 4, z, x + 1, 5, z + 1, fruit)
    m.box(-1, 5, -1, 0, 6, 0, fruit)
    if leaf:
        m.set(0, 7, 0, leaf)


def _lay(tool, name, length=None):
    """A tool lying on its side on the ground: the head's broad face flat, the grip where it was
    (so it is carried and piled from the hand's end), its lowest voxel on the ground."""
    m = Model(name)
    cells = {(y, -x, z): col for (x, y, z), col in tool.v.items()}
    low = min(p[1] for p in cells)
    m.v = {(x, y - low, z): col for (x, y, z), col in cells.items()}
    m.set_pivot(0, 0, 0)
    return m


def log():
    """A log: bark in bands of one brown (a lighter band along its top), the cut ends pale with
    square growth rings."""
    m = Model("log")
    m.box(-2, 0, -4, 2, 4, 4, "BARK")
    for x in (-2, 2):
        for y in (0, 4):
            m.clear(x, y, -4, x, y, 4)
    m.paint(-1, 4, -4, 1, 4, 4, "BARK_LIGHT")
    m.paint(-2, 3, -4, -2, 3, 4, "BARK_LIGHT"); m.paint(2, 3, -4, 2, 3, 4, "BARK_LIGHT")
    m.paint(-2, 1, -4, 2, 1, 4, "BARK_DARK")
    for z in (-4, 4):
        m.paint(-2, 0, z, 2, 4, z, "STRAW_LIGHT")
        m.paint(-1, 1, z, 1, 3, z, "STRAW_SHADE")
        m.paint(0, 2, z, 0, 2, z, "STRAW_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def stone():
    m = Model("stone")
    _lump(m, -3, 0, -3, 2, 4, 2, "STONE", top="STONE_LIGHT")
    m.paint(-3, 0, -3, 2, 0, 2, "STONE_DARK")
    m.set_pivot(0, 0, 0)
    return m


def coal():
    """A big rounded lump of coal, a lighter facet catching the light."""
    m = Model("coal")
    _lump(m, -3, 0, -3, 2, 4, 2, "COAL", top="COAL_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def _ore_lump(name, ore, shade):
    """A lump of rock broken from a vein: big chunks of ore stand out of it at the corners."""
    m = Model(name)
    _lump(m, -3, 0, -3, 2, 4, 2, "STONE", top="STONE_LIGHT")
    m.paint(-3, 0, -3, 2, 0, 2, "STONE_DARK")
    m.box(1, 1, 1, 3, 2, 3, ore)                         # a chunk at the front corner
    m.box(1, 1, 3, 3, 1, 3, shade)
    m.box(-4, 2, -1, -3, 3, 0, ore)                      # one on the left
    m.box(-1, 4, -2, 0, 5, -1, ore)                      # and one on top
    m.box(-1, 5, -2, 0, 5, -2, shade)
    m.set_pivot(0, 0, 0)
    return m


def copperore():
    return _ore_lump("copperore", "COPPER_ORE", "COPPER_ORE_DARK")


def ironore():
    return _ore_lump("ironore", "IRON_ORE", "IRON_ORE_DARK")


def goldore():
    return _ore_lump("goldore", "GOLD_ORE", "GOLD_ORE_LIGHT")


def tinore():
    return _ore_lump("tinore", "TIN_ORE", "TIN_ORE_DARK")


def silverore():
    return _ore_lump("silverore", "SILVER_ORE", "SILVER_ORE_DARK")


def darkstone():
    m = Model("darkstone")
    _lump(m, -3, 0, -3, 2, 4, 2, "COAL_LIGHT", top="STONE_DARK")
    m.set_pivot(0, 0, 0)
    return m


def sandstone():
    m = Model("sandstone")
    _lump(m, -3, 0, -3, 2, 4, 2, "STRAW_SHADE", top="STRAW")
    m.paint(-3, 1, -3, 2, 1, 2, "WHEAT_DARK")            # a layer in the stone
    m.set_pivot(0, 0, 0)
    return m


def clay_item():
    """A lump of wet river clay, rounded, a smaller lump pressed on top."""
    m = Model("clay")
    _lump(m, -3, 0, -3, 2, 3, 2, "CLAY_DARK", top="CLAY")
    _lump(m, -2, 3, -2, 1, 5, 1, "CLAY", top="TERRACOTTA")
    m.set_pivot(0, 0, 0)
    return m


def grain():
    """A sheaf of wheat lying down, all gold: the stalks tied in the middle, the ears fanned out
    at one end in segments of two golds."""
    m = Model("grain")
    m.box(-4, 0, -1, 0, 1, 0, "WHEAT_DARK")                 # the stalks
    m.paint(-4, 1, -1, 0, 1, 0, "STRAW")
    m.paint(-2, 0, -1, -2, 1, 0, "WOOD_DEEP")               # the tie
    for (z0, y0) in ((-3, 0), (-1, 1), (1, 0)):             # three ears, fanned
        m.box(1, y0, z0, 4, y0 + 1, z0 + 1, "WHEAT")
        for x in (2, 4):
            m.paint(x, y0, z0, x, y0 + 1, z0 + 1, "WHEAT_DARK")   # the ear's segments
    m.set_pivot(0, 0, 0)
    return m


def flour():
    """A sack of flour: a fat sack with its mouth rolled down, the flour heaped in it."""
    m = Model("flour")
    m.box(-3, 0, -3, 2, 4, 2, "SACK")
    _chip(m, -3, 2, -3, 2, 0, 4)
    m.paint(-3, 0, -3, 2, 0, 2, "SACK_SHADE")
    m.box(-3, 5, -3, 2, 5, 2, "SACK_SHADE")              # the rolled mouth, a tone darker
    m.clear(-2, 5, -2, 1, 5, 1)
    m.box(-2, 5, -2, 1, 5, 1, "FLOUR")
    m.box(-1, 6, -1, 0, 6, 0, "FLOUR")
    m.box(-1, 2, 3, 0, 3, 3, "SACK_SHADE")               # a patch
    m.set_pivot(0, 0, 0)
    return m


def bread():
    """A plump loaf: one golden crust (the light does the shading), its top edges chipped once,
    a darker foot and two scores of pale crumb across the crown."""
    m = Model("bread")
    m.box(-4, 0, -3, 3, 3, 2, "CRUST")
    m.box(-3, 4, -2, 2, 4, 1, "CRUST")
    _chip(m, -4, 3, -3, 2, 3)
    m.paint(-4, 0, -3, 3, 0, 2, "CRUST_DARK")
    for x in (-2, 1):
        m.paint(x, 4, -2, x, 4, 1, "BREAD")
        m.paint(x, 3, -3, x, 3, -3, "BREAD"); m.paint(x, 3, 2, x, 3, 2, "BREAD")
    m.set_pivot(0, 0, 0)
    return m


def berries():
    m = Model("berries")
    _heap(m, "BERRY", "BERRY_DARK", "LEAF")
    m.set_pivot(0, 0, 0)
    return m


def apple():
    m = Model("apple")
    _heap(m, "APPLE_RED", "APPLE_RED_DARK", "LEAF")
    m.set_pivot(0, 0, 0)
    return m


def orange():
    m = Model("orange")
    _heap(m, "ORANGE_FRUIT", "ORANGE_FRUIT_DARK", "LEAF_DARK")
    m.set_pivot(0, 0, 0)
    return m


def mushroom_item():
    """Two fat mushrooms: pale stems, rounded caps a step wider."""
    m = Model("mushroom")
    for (x, z, h) in ((-3, -2, 2), (1, 0, 1)):
        m.box(x, 0, z, x + 1, h, z + 1, "CREAM_SHADE")
        m.box(x - 1, h + 1, z - 1, x + 2, h + 2, z + 2, "TERRACOTTA_DARK")
        _chip(m, x - 1, x + 2, z - 1, z + 2, h + 2)
        m.paint(x, h + 2, z, x + 1, h + 2, z + 1, "TERRACOTTA")
    m.set_pivot(0, 0, 0)
    return m


def carrot_item():
    """Two carrots side by side: fat orange roots with rings, a tuft of green on each."""
    m = Model("carrot")
    for (z, dx) in ((-3, 0), (1, -1)):
        m.box(-2 + dx, 0, z, 1 + dx, 1, z + 1, "CARROT")
        m.box(2 + dx, 0, z, 3 + dx, 0, z + 1, "CARROT")          # the tapering tip
        m.paint(0 + dx, 0, z, 0 + dx, 1, z + 1, "PUMPKIN_DARK")   # a ring
        m.box(-4 + dx, 0, z, -3 + dx, 2, z + 1, "LEAF")           # the tops
        m.box(-4 + dx, 2, z, -4 + dx, 3, z + 1, "LEAF_DARK")
    m.set_pivot(0, 0, 0)
    return m


def turnip_item():
    """Two big turnips: white below, purple shoulders, green leaves."""
    m = Model("turnip")
    for (x, z) in ((-4, -3), (0, 0)):
        m.box(x, 0, z, x + 3, 3, z + 3, "TURNIP")
        _chip(m, x, x + 3, z, z + 3, 0)
        _chip(m, x, x + 3, z, z + 3, 3)
        m.paint(x, 2, z, x + 3, 3, z + 3, "TURNIP_TOP")
        m.box(x + 1, 4, z + 1, x + 2, 5, z + 2, "LEAF")
        m.box(x + 1, 6, z + 1, x + 1, 6, z + 2, "LEAF_DARK")
    m.set_pivot(0, 0, 0)
    return m


def corn_item():
    """Two cobs of corn: chunky yellow cobs in bands, the husk folded back."""
    m = Model("corn")
    for (z, dx) in ((-3, 0), (1, -1)):
        m.box(-2 + dx, 0, z, 3 + dx, 1, z + 1, "CORN")
        for x in (-1, 1, 3):
            m.paint(x + dx, 0, z, x + dx, 1, z + 1, "WHEAT_DARK")
        m.box(-4 + dx, 0, z, -3 + dx, 1, z + 1, "CORN_HUSK")
        m.box(-4 + dx, 2, z, -4 + dx, 2, z + 1, "SAGE")
    m.set_pivot(0, 0, 0)
    return m


def pumpkin_item():
    """A fat pumpkin with ribs, a stem and a leaf."""
    m = Model("pumpkin")
    m.box(-3, 0, -3, 2, 4, 2, "PUMPKIN")
    _chip(m, -3, 2, -3, 2, 0)
    _chip(m, -3, 2, -3, 2, 4)
    m.paint(-1, 0, -3, -1, 4, 2, "PUMPKIN_DARK")          # ribs, in bands
    m.paint(-3, 0, -1, 2, 4, -1, "PUMPKIN_DARK")
    m.paint(-3, 0, 0, 2, 0, 2, "PUMPKIN_DARK", where="PUMPKIN")
    m.box(-1, 5, -1, 0, 6, 0, "WOOD_DARK")                # the stem
    m.box(1, 5, -1, 2, 5, 0, "LEAF")
    m.set_pivot(0, 0, 0)
    return m


def flax_item():
    """A sheaf of flax: pale stalks tied in the middle, blue flowers at their heads."""
    m = Model("flax")
    m.box(-4, 0, -2, 2, 2, 1, "STRAW_SHADE")
    m.paint(-4, 2, -2, 2, 2, 1, "STRAW")
    m.paint(-1, 0, -2, -1, 2, 1, "STRAP")                 # the tie
    m.box(3, 0, -2, 3, 3, 1, "FLAX_FLOWER")               # the flowers
    m.box(3, 3, -1, 3, 3, 0, "SKY")
    m.box(-4, 0, -2, -4, 2, 1, "SAGE_DARK")               # cut stalk ends
    m.set_pivot(0, 0, 0)
    return m


def dye_item():
    """Dye, as it is picked: a bunch of the dye flower's magenta blooms on green stems, tied with
    a strip of leather."""
    m = Model("dye")
    m.box(-4, 0, -1, -1, 1, 0, "SAGE_DARK")                   # stems
    m.paint(-2, 0, -1, -2, 1, 0, "LEATHER")                   # the tie
    for (x0, y0, z0) in ((0, 0, -3), (1, 1, -1), (0, 0, 1), (2, 0, 0)):   # blooms, chunky
        m.box(x0, y0, z0, x0 + 1, y0 + 1, z0 + 1, "DYE_FLOWER")
        m.set(x0 + 1, y0 + 1, z0, "BERRY")
    m.box(-1, 0, -2, -1, 0, 1, "LEAF")                        # leaves under them
    m.set_pivot(0, 0, 0)
    return m


def _sapling_crown(m, y=0):
    """The young oak from the waist up: a slender trunk forking, leaf clumps at two heights."""
    m.box(-1, 3 + y, -1, -1, 7 + y, -1, "BARK")
    m.set(0, 6 + y, -1, "BARK"); m.set(1, 7 + y, -1, "BARK"); m.set(-2, 8 + y, -1, "BARK")
    m.box(-4, 8 + y, -3, -1, 10 + y, 0, "OAK"); m.box(-3, 11 + y, -2, -2, 11 + y, -1, "OAK_LIGHT")
    m.box(0, 7 + y, -2, 3, 9 + y, 1, "OAK"); m.box(1, 10 + y, -1, 2, 10 + y, 0, "OAK_LIGHT")
    m.paint(-4, 10 + y, -3, -1, 10 + y, 0, "OAK_LIGHT"); m.paint(0, 9 + y, -2, 3, 9 + y, 1, "OAK_LIGHT")
    _chip(m, -4, -1, -3, 0, 8 + y, 10 + y); _chip(m, 0, 3, -2, 1, 7 + y, 9 + y)


def sapling_item():
    """The young oak pulled up bare: its trunk spreads into four roots at the foot."""
    m = Model("sapling")
    m.box(-1, 0, -1, -1, 2, -1, "BARK")
    for (dx, dz) in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        m.set(-1 + dx, 1, -1 + dz, "BARK_DARK"); m.set(-1 + 2 * dx, 0, -1 + 2 * dz, "BARK_DARK")
        m.set(-1 + 3 * dx, 0, -1 + 3 * dz, "BARK_LIGHT")
    _sapling_crown(m, 0)
    m.set_pivot(0, 0, 0)
    return m


def herbs_item():
    """A bunch of herbs: a fan of green leaves, their stems tied with a strip of leather."""
    m = Model("herbs")
    m.box(-4, 0, -1, -1, 1, 0, "SAGE_DARK")               # stems
    m.paint(-2, 0, -1, -2, 1, 0, "STRAP")                 # the tie
    m.box(0, 0, -3, 3, 1, 2, "SAGE")                      # the leaves, fanned out
    m.box(1, 2, -2, 3, 2, 1, "LEAF_LIGHT")
    _chip(m, 0, 3, -3, 2, 0, 1)
    m.set_pivot(0, 0, 0)
    return m


def herbaltea_item():
    """A glass jar of herbal tea: green tea seen through it, a dark frame on its edges, a neck
    and a cork."""
    m = Model("herbaltea")
    m.box(-3, 0, -3, 2, 4, 2, "SAGE")                        # the tea, through the glass
    m.paint(-3, 4, -3, 2, 4, 2, "LEAF_LIGHT")
    for x in (-3, 2):
        for z in (-3, 2):
            m.paint(x, 0, z, x, 4, z, "SKY_DARK")             # the jar's edges
    m.paint(-3, 0, -3, 2, 0, 2, "SKY_DARK")
    m.box(-2, 5, -2, 1, 5, 1, "SKY_DARK")                     # the shoulder
    m.box(-1, 6, -1, 0, 6, 0, "SKY")                          # the neck
    m.box(-1, 7, -1, 0, 7, 0, "WOOD")                         # the cork
    m.box(-2, 2, 3, 1, 3, 3, "CREAM")                         # a label
    m.set_pivot(0, 0, 0)
    return m


def fish_item(name="fish", body="SKY", dark="SKY_DARK", belly="WHITE_SHADE", fins="SKY_DARK", eye="INK"):
    """A chunky fish lying on its side: a deep body, a lighter belly, a darker back, a fanned
    tail and an eye."""
    m = Model(name)
    m.box(-2, 0, -2, 3, 1, 1, body)
    m.box(-1, 0, 2, 2, 1, 2, dark)                        # the back
    m.box(-1, 0, -3, 2, 1, -3, belly)                     # the belly
    m.paint(-2, 0, -2, 3, 1, -2, belly)
    _chip(m, -2, 3, -2, 1, 0, 1)
    m.box(-4, 0, -2, -3, 1, 1, fins)                      # the tail, fanned
    m.clear(-4, 0, -1, -4, 1, 0)
    m.box(4, 0, -1, 4, 1, 0, body)                        # the snout
    m.set(3, 1, 0, eye)
    m.set_pivot(0, 0, 0)
    return m


def roastfish_item():
    m = fish_item("roastfish", "CRUST", "CRUST_DARK", "BREAD", "CRUST_DARK", "CHARCOAL")
    for x in (-1, 2):
        m.paint(x, 1, -3, x, 1, 2, "CRUST_DARK")          # grill bars
    return m


def meat_item():
    """A joint of meat: a red chunk with a pale fat cap and a bone out of one end."""
    m = Model("meat")
    m.box(-3, 0, -2, 1, 2, 1, "TERRACOTTA_DARK")
    _chip(m, -3, 1, -2, 1, 0, 2)
    m.paint(-3, 2, -2, 1, 2, 1, "TERRACOTTA")             # the fat cap, lighter
    m.box(2, 1, -1, 3, 1, 0, "WHITE")                     # the bone
    m.box(4, 0, -1, 4, 2, 0, "WHITE_SHADE")               # its knob
    m.set_pivot(0, 0, 0)
    return m


def honey_item():
    """A clay pot of honey: a fat pot, a step-in neck, honey brimming over the lip."""
    m = Model("honey")
    m.box(-3, 0, -3, 2, 3, 2, "CLAY")
    _chip(m, -3, 2, -3, 2, 0, 3)
    m.paint(-3, 0, -3, 2, 0, 2, "CLAY_DARK")
    m.box(-2, 4, -2, 1, 4, 1, "CLAY_DARK")                # the neck
    m.box(-2, 5, -2, 1, 5, 1, "HONEY")                    # brimming
    m.box(-2, 3, 2, -1, 4, 2, "HONEY")                    # a drip down the side
    m.box(1, 6, -1, 1, 7, -1, "WOOD")                     # the dipper
    m.set_pivot(0, 0, 0)
    return m


def wax_item():
    """A round cake of beeswax, rounded in steps, the bee's honeycomb pressed into its top."""
    m = Model("wax")
    m.box(-3, 0, -3, 2, 2, 2, "STRAW")
    _chip(m, -3, 2, -3, 2, 0, 2)
    m.box(-2, 3, -2, 1, 3, 1, "STRAW_LIGHT")
    m.paint(-3, 2, -3, 2, 2, 2, "STRAW_LIGHT")
    m.paint(-1, 3, -1, 0, 3, 0, "HONEY")                      # the pressed comb
    m.paint(-3, 0, -3, 2, 0, 2, "STRAW_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def _flame(m, x, y, z):
    m.set(x, y, z, "CHARCOAL")
    m.box(x, y + 1, z, x + 1, y + 2, z + 1, "FLAME_2")
    m.paint(x, y + 2, z, x + 1, y + 2, z + 1, "FLAME_1")
    m.set(x, y + 3, z, "FLAME_1")


def candle_item():
    """One fat candle, melted down a little: a cupped top, wax run down its sides, a pool of wax
    spread round its foot, the flame lit."""
    m = Model("candle")
    m.box(-3, 0, -3, 2, 0, 2, "WHITE_SHADE"); _chip(m, -3, 2, -3, 2, 0)       # the pool
    m.box(-2, 1, -2, 1, 7, 1, "WHITE"); _chip(m, -2, 1, -2, 1, 1, 7)
    m.clear(-1, 7, -1, 0, 7, 0)                                                 # cupped top
    for (x, z, y0) in ((-2, 0, 4), (1, -1, 5), (0, 1, 3)):                     # runs of wax
        m.paint(x, y0, z, x, 6, z, "WHITE_SHADE")
    m.set(-3, 1, 0, "WHITE_SHADE"); m.set(0, 1, 2, "WHITE_SHADE")
    _flame(m, -1, 6, -1)
    m.set_pivot(0, 0, 0)
    return m


def lantern_item():
    """An iron lantern: a square cage on a base, a flame in it, a ring to carry it by."""
    m = Model("lantern")
    m.box(-2, 0, -2, 1, 0, 1, "IRON_DARK")
    for x in (-2, 1):
        for z in (-2, 1):
            m.box(x, 1, z, x, 3, z, "IRON_DARK")
    m.box(-1, 1, -1, 0, 2, 0, "FLAME_2")
    m.box(-1, 3, -1, 0, 3, 0, "FLAME_1")
    m.box(-2, 4, -2, 1, 4, 1, "IRON")
    m.box(-1, 5, -1, 0, 5, 0, "IRON_DARK")
    m.box(-1, 6, 0, 0, 6, 0, "IRON_DARK")                 # the ring
    m.set_pivot(0, 0, 0)
    return m


def wool_item():
    """A big fluffy bundle of wool, rounded in steps, its tops whiter, tied round the middle."""
    m = Model("wool")
    m.box(-4, 0, -3, 3, 4, 2, "FUR_CREAM")
    _chip(m, -4, 3, -3, 2, 0, 4)
    m.box(-3, 5, -2, 2, 5, 1, "FUR_CREAM")                   # a fluffy crown
    for x in (-4, 3):
        m.clear(x, 4, -3, x, 4, 2)
    for p in [p for p in m.v if (p[0], p[1] + 1, p[2]) not in m.v]:
        m.set(*p, "WHITE")
    m.paint(-1, 0, -3, 0, 5, 2, "LEATHER")                   # the tie
    m.set_pivot(0, 0, 0)
    return m


def shield_item():
    """A round wooden shield lying face up: boards in two tones, an iron rim and a boss."""
    m = Model("shield")
    m.box(-4, 0, -4, 3, 1, 3, "WOOD")
    _chip(m, -4, 3, -4, 3, 0, 1)
    for x in range(-4, 4, 2):
        m.paint(x, 1, -4, x, 1, 3, "WOOD_LIGHT")
    rim = [(x, z) for x in range(-4, 4) for z in range(-4, 4) if (x, 1, z) in m.v and any(
        (x + dx, 1, z + dz) not in m.v for dx, dz in ((1, 0), (-1, 0), (0, 1), (0, -1)))]
    for x, z in rim:                                      # the iron rim
        m.set(x, 0, z, "IRON_DARK"); m.set(x, 1, z, "IRON_DARK")
    m.box(-1, 2, -1, 0, 2, 0, "IRON")                     # the boss
    m.box(-1, 1, -1, 0, 1, 0, "IRON_DARK")
    m.set_pivot(0, 0, 0)
    return m


def bandage_item():
    """A roll of bandage lying on its side: its long edges rounded once, the ends showing the
    roll as a square spiral."""
    m = Model("bandage")
    m.box(-3, 0, -3, 3, 6, 3, "SACK")
    for x in range(-3, 4):                                   # rounded along its length
        for (y, z) in ((0, -3), (0, 3), (6, -3), (6, 3)):
            m.clear(x, y, z, x, y, z)
    spiral = [(1, z) for z in range(1, 6)] + [(y, 5) for y in range(2, 6)] + \
             [(5, z) for z in range(4, 0, -1)] + [(y, 1) for y in (4, 3)] + [(3, 2), (3, 3)]
    for x in (-3, 3):                                        # the ends: the roll as a square spiral
        m.paint(x, 0, -3, x, 6, 3, "CREAM")
        for (row, col) in spiral:
            m.set(x, 6 - row, col - 3, "SACK_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def helmet_item():
    """An iron helmet: a stepped dome, a brim, a nose guard at the front."""
    m = Model("helmet")
    m.box(-4, 0, -4, 3, 0, 3, "IRON_DARK")                # the brim
    _chip(m, -4, 3, -4, 3, 0)
    m.box(-3, 1, -3, 2, 3, 2, "IRON")                     # the dome
    _chip(m, -3, 2, -3, 2, 1, 3)
    m.box(-2, 4, -2, 1, 4, 1, "IRON_LIGHT")
    m.box(-1, 5, -1, 0, 5, 0, "IRON_DARK")                # a knob
    m.box(-1, 0, 4, 0, 2, 4, "IRON_DARK")                 # nose guard
    m.set_pivot(0, 0, 0)
    return m


def vest_item():
    """A leather vest on a little stand like a body: rounded shoulder pads, the chest in two
    tones, a belt with a gold buckle, laced up the front."""
    m = Model("vest")
    m.box(-3, 1, -2, 2, 6, 1, "LEATHER")
    _chip(m, -3, 2, -2, 1, 1, 6)
    m.paint(-1, 3, 1, 0, 6, 1, "LEATHER_SHADE")               # the lacing
    for x in (-5, 3):                                         # shoulder pads
        m.box(x, 5, -2, x + 1, 7, 1, "STRAP")
        m.paint(x, 7, -2, x + 1, 7, 1, "TERRACOTTA")
    m.box(-3, 2, -2, 2, 2, 1, "STRAP_DARK")                   # the belt
    m.box(-1, 2, 2, 0, 2, 2, "HONEY")                         # its buckle
    m.box(-2, 7, -1, 1, 7, 0, "FUR_LIGHT")                    # a fleece collar
    m.box(-2, 0, -1, 1, 0, 0, "WOOD_DARK")                    # the stand
    m.set_pivot(0, 0, 0)
    return m


def trophy_item():
    """The orc chief's trophy: his horned iron helmet on a little wooden stand."""
    m = Model("trophy")
    m.box(-3, 0, -3, 2, 1, 2, "WOOD_DARK")                    # the stand
    m.paint(-3, 1, -3, 2, 1, 2, "WOOD")
    m.box(-2, 2, -2, 1, 5, 1, "CHARCOAL")                     # the helmet
    _chip(m, -2, 1, -2, 1, 5)
    m.box(-2, 2, 2, 1, 2, 2, "IRON_DARK")                     # its brow
    m.box(-1, 3, 2, 0, 3, 2, "TERRACOTTA_DARK")               # eye slit glow
    for sx in (-1, 1):                                        # the horns, curving up
        x = 2 if sx > 0 else -3
        m.box(x + sx, 4, -1, x + sx, 4, 0, "CREAM_SHADE")
        m.box(x + 2 * sx, 5, -1, x + 2 * sx, 7, 0, "CREAM")
        m.set(x + 2 * sx, 8, -1, "WHITE_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def compass_item():
    """A brass compass, octagonal: a cream face and a red needle."""
    m = Model("compass")
    m.box(-3, 0, -3, 2, 1, 2, "BRONZE")
    _chip(m, -3, 2, -3, 2, 0, 1)
    m.paint(-3, 0, -3, 2, 0, 2, "BRONZE_DARK")
    m.box(-2, 1, -2, 1, 1, 1, "CREAM")
    m.box(-1, 2, -2, 0, 2, -1, "TERRACOTTA_DARK")         # the needle
    m.box(-1, 2, 0, 0, 2, 1, "IRON_DARK")
    m.box(-1, 2, 3, 0, 2, 3, "BRONZE")                    # the loop
    m.set_pivot(0, 0, 0)
    return m


def claybrick_item():
    """Fired clay bricks, two below and one across them."""
    m = Model("claybrick")
    m.box(-4, 0, -3, 3, 1, -1, "TERRACOTTA"); m.box(-4, 0, 1, 3, 1, 3, "TERRACOTTA")
    m.box(-1, 2, -3, 1, 3, 3, "TERRACOTTA")
    m.paint(-4, 0, -3, 3, 0, 3, "TERRACOTTA_DARK", where="TERRACOTTA")
    m.paint(-1, 2, -3, 1, 2, 3, "TERRACOTTA_DARK")
    m.set_pivot(0, 0, 0)
    return m


def vase_item():
    """A fired vase: a foot, a fat belly, a narrow neck and a lip, a painted band."""
    m = Model("vase")
    m.box(-2, 0, -2, 1, 0, 1, "TERRACOTTA_DARK")
    m.box(-3, 1, -3, 2, 3, 2, "TERRACOTTA")
    _chip(m, -3, 2, -3, 2, 1, 3)
    m.paint(-3, 2, -3, 2, 2, 2, "SKY_DARK")               # the band
    m.box(-1, 4, -1, 0, 4, 0, "TERRACOTTA")
    m.box(-2, 5, -2, 1, 5, 1, "TERRACOTTA_DARK")
    m.set_pivot(0, 0, 0)
    return m


def pot_item():
    """A lidded clay pot for keeping food."""
    m = Model("pot")
    m.box(-3, 0, -3, 2, 3, 2, "CLAY")
    _chip(m, -3, 2, -3, 2, 0, 3)
    m.paint(-3, 0, -3, 2, 0, 2, "CLAY_DARK")
    m.box(-2, 4, -2, 1, 4, 1, "CLAY_DARK")                # the lid
    m.box(-1, 5, -1, 0, 5, 0, "CLAY")
    m.set_pivot(0, 0, 0)
    return m


def cloth_item():
    """A bolt of cloth folded in thick layers, each fold standing out a little at the front,
    a coloured stripe woven along it."""
    m = Model("cloth")
    for i, y in enumerate((0, 2, 4)):
        dx = (0, 1, 0)[i]
        m.box(-4 + dx, y, -3, 3 + dx - (1 if i == 1 else 0), y + 1, 2, "CREAM")
        m.paint(-4 + dx, y + 1, -3, 3, y + 1, 2, "WHITE")     # each fold's top catches the light
    m.paint(-4, 0, 0, 3, 5, 0, "SKY_DARK")                   # the woven stripe
    m.set_pivot(0, 0, 0)
    return m


def _ingot(name, base, light, dark):
    """A cast ingot: a wide bar, its top a step in, a darker foot."""
    m = Model(name)
    m.box(-4, 0, -2, 3, 1, 1, base)
    m.paint(-4, 0, -2, 3, 0, 1, dark)
    m.box(-3, 2, -1, 2, 2, 0, light)
    m.set_pivot(0, 0, 0)
    return m


def ironbar():
    return _ingot("ironbar", "IRON", "IRON_LIGHT", "IRON_DARK")


def copperbar():
    return _ingot("copperbar", "CLAY", "TERRACOTTA", "CLAY_DARK")


def bronzebar():
    return _ingot("bronzebar", "BRONZE", "HONEY_DARK", "BRONZE_DARK")


def stonebrick():
    """Dressed stone blocks: two below, one across them, seams a tone darker."""
    m = Model("stonebrick")
    m.box(-4, 0, -2, -1, 2, 2, "STONE"); m.box(0, 0, -2, 3, 2, 2, "STONE")
    m.box(-2, 3, -2, 1, 5, 2, "STONE")
    m.paint(-4, 2, -2, 3, 2, 2, "STONE_LIGHT"); m.paint(-2, 5, -2, 1, 5, 2, "STONE_LIGHT")
    m.paint(-1, 0, -2, -1, 2, 2, "STONE_DARK")
    m.paint(-4, 0, -2, 3, 0, 2, "STONE_DARK")
    m.set_pivot(0, 0, 0)
    return m


def wheelbarrow():
    """A wooden wheelbarrow at full size (a block and a half long): a planked tray on two legs,
    one wheel in front (+z) and two handles reaching back to where the hands hold them."""
    m = Model("wheelbarrow")
    m.box(-3, 3, -3, 3, 6, 4, "WOOD")                       # the tray
    m.clear(-2, 4, -2, 2, 6, 3)
    m.paint(-3, 6, -3, 3, 6, 4, "WOOD_LIGHT", where="WOOD")  # its rim
    m.paint(-3, 3, -3, 3, 3, 4, "WOOD_DARK")
    for x in (-3, 3):
        m.box(x, 0, -3, x, 2, -3, "WOOD_DARK")              # legs at the back
        m.box(x, 4, -9, x, 4, -4, "WOOD_DARK")              # handles
        m.box(x, 4, -9, x, 4, -8, "LEATHER_SHADE")          # grips
    m.box(-1, 2, 5, 0, 2, 7, "WOOD_DARK")                   # the wheel's fork
    m.box(-1, 0, 5, 0, 4, 8, "WOOD_DEEP")                   # the wheel, square and chunky
    m.box(-1, 1, 6, 0, 3, 7, "IRON_DARK")                   # its hub
    m.set_pivot(0, 0, 0)
    return m


def stew():
    """A grey stone pot of stew (the pot and the stew never the same colour): a creamy orange
    broth up to its rim, chunks standing out of it (green herbs, white potato, brown meat), a
    wooden spoon resting in it."""
    m = Model("stew")
    m.box(-3, 0, -3, 2, 3, 2, "STONE")
    _chip(m, -3, 2, -3, 2, 0, 3)
    m.paint(-3, 0, -3, 2, 0, 2, "STONE_DARK")
    m.box(-3, 4, -3, 2, 4, 2, "STONE_LIGHT")                # the rim
    _chip(m, -3, 2, -3, 2, 4)
    m.clear(-2, 4, -2, 1, 4, 1)
    m.box(-2, 4, -2, 1, 4, 1, "TERRACOTTA")                 # the broth
    m.set(-2, 5, -2, "LEAF_LIGHT"); m.set(1, 5, 1, "LEAF_LIGHT")
    m.set(0, 5, -1, "TURNIP")                               # potato
    m.set(-1, 5, 1, "WOOD_DARK")                            # meat
    m.box(1, 5, -2, 1, 8, -2, "WOOD_LIGHT")                 # the spoon, standing in it
    m.set_pivot(0, 0, 0)
    return m


def applepie():
    """An apple pie: a golden crust rim, red filling under a lattice of pastry strips."""
    m = Model("applepie")
    m.box(-4, 0, -4, 3, 2, 3, "CRUST")
    _chip(m, -4, 3, -4, 3, 0, 2)
    m.paint(-4, 0, -4, 3, 0, 3, "CRUST_DARK")
    m.box(-3, 2, -3, 2, 2, 2, "APPLE_RED_DARK")             # the filling
    for k in (-2, 1):
        m.box(k, 3, -3, k, 3, 2, "BREAD")                    # the lattice
        m.box(-3, 3, k, 2, 3, k, "BREAD")
    m.set_pivot(0, 0, 0)
    return m


# Tools as items: the villagers' own tools, laid down on their side (see villager.tool).

def _tool_item(kind, name=None, metal=None):
    import villager
    return _lay(villager.tool(kind, metal=metal), name or kind)


def axe_item():
    return _tool_item("axe")


def pickaxe_item():
    return _tool_item("pickaxe")


def hoe_item():
    return _tool_item("hoe")


def saw_item():
    return _tool_item("saw")


def ladle_item():
    return _tool_item("ladle")


def ironaxe():
    import villager
    return _tool_item("axe", "ironaxe", villager.IRON_HEAD)


def ironpickaxe():
    import villager
    return _tool_item("pickaxe", "ironpickaxe", villager.IRON_HEAD)


def sword():
    return _tool_item("sword")


def hammer():
    return _tool_item("hammer")


def chisel():
    return _tool_item("chisel")


def fishingrod_item():
    return _tool_item("rod", "fishingrod")


def crook_item():
    return _tool_item("crook")


def snare_item():
    return _tool_item("snare")


def bow_item():
    return _tool_item("bow")


def spindle_item():
    return _tool_item("spindle")


def spatula_item():
    return _tool_item("spatula")


def smoker_item():
    return _tool_item("smoker")


def lute_item():
    return _tool_item("lute")


def militiaspear_item():
    """A lança da milícia no chão: a lança B deitada de lado, centrada no comprimento (o jogo a
    reduz a um quinto para a pilha e a mão: são 41 voxels)."""
    m = _tool_item("spear", "militiaspear")
    zs = [p[2] for p in m.v]
    mid = (min(zs) + max(zs) + 1) // 2
    m.v = {(x, y, z - mid): col for (x, y, z), col in m.v.items()}
    return m


def sling_item():
    return _tool_item("sling")


# ---------------------------------------------------------------------------- furniture

def _crate(m, x0, x1, z0, z1, height):
    """A slatted wooden crate, open at the top."""
    m.box(x0, 0, z0, x1, height, z1, "WOOD")
    m.clear(x0 + 1, 1, z0 + 1, x1 - 1, height, z1 - 1)
    m.planks(x0, 0, z0, x1, height, z1, along="x", width=2, edge=None)
    for x in (x0, x1):
        for z in (z0, z1):
            m.box(x, 0, z, x, height, z, "WOOD_DARK")           # corner posts
    m.paint(x0, height, z0, x1, height, z1, "WOOD_LIGHT")       # top rim
    m.paint(x0, 0, z0, x1, 0, z1, "WOOD_DARK")
    mid = height // 2
    m.paint(x0, mid, z0, x1, mid, z1, "WOOD_DARK", where="WOOD")  # a slat gap line


def _within_block(m):
    """Keep a one-block object inside its block: nothing above its top (y 0..9)."""
    for p in [p for p in m.v if p[1] > 9]:
        del m.v[p]
    return m


def workbench():
    """A carpenter's bench two blocks long (along +x from its anchor), its top a block up: chunky
    legs joined by stretchers, a shelf with a stack of planks, a thick top of wide boards in two
    tones; on it an iron vice at one end, a saw lying across, a board being worked with curls of
    shavings, and a mallet."""
    m = Model("workbench")
    for x in (-4, 12):
        for z in (-4, 2):
            m.box(x, 0, z, x + 1, 7, z + 1, "WOOD_DARK")      # chunky legs
    for z in (-4, 2):
        m.box(-3, 2, z, 12, 2, z + 1, "WOOD_DARK")          # stretchers
    m.box(-4, 3, -4, 13, 3, 3, "WOOD")                      # the shelf
    m.box(-2, 4, -3, 4, 5, 1, "WOOD_LIGHT")                 # planks stacked on it
    m.paint(-2, 4, -3, 4, 4, 1, "WOOD")
    m.box(-5, 8, -5, 14, 9, 4, "WOOD")                      # the top, overhanging
    for x in range(-5, 15):
        if (x // 3) % 2 == 0:
            m.paint(x, 8, -5, x, 9, 4, "WOOD_LIGHT")        # wide boards in two tones
    m.paint(-5, 8, -5, 14, 8, 4, "WOOD_DARK")               # its underside
    _round_edges(m, -5, 8, -5, 14, 9, 4)
    m.box(11, 10, -4, 14, 12, 0, "IRON_DARK")               # the vice at the right end
    m.box(12, 11, 1, 13, 11, 3, "IRON")                     # its screw handle
    m.box(2, 10, -2, 8, 10, -1, "IRON")                     # a saw lying across,
    m.box(2, 10, -3, 8, 10, -3, "IRON_LIGHT")               # its teeth to the back
    m.box(-1, 10, -2, 1, 11, -1, "WOOD_DARK")               # and its handle
    m.box(-4, 10, 0, 3, 10, 3, "WOOD_LIGHT")                # a board being worked
    m.box(5, 10, 1, 6, 10, 2, "STRAW_LIGHT")                # curls of shavings
    m.set(7, 10, 3, "STRAW_LIGHT"); m.set(4, 10, 3, "STRAW_LIGHT")
    m.box(8, 10, 1, 10, 11, 2, "WOOD")                      # a mallet
    m.box(9, 10, 3, 9, 10, 3, "WOOD_DARK")
    m.set_pivot(0, 0, 0)
    return m


def oven():
    """The cook's oven, two blocks by two and nearly three tall, after the Stonehearth oven: a
    plain stone base, a pale ledge stepping out over it with a raised lip, and on it a big block of
    stone: its mouth dark on one side with the stone door set beside it, a square collar round the
    flue on top, two pegs on the other side and a few paler stones."""
    m = Model("oven")
    m.box(-4, 0, -4, 13, 5, 13, "STONE_WARM")                # the base
    m.paint(-4, 5, -4, 13, 5, 13, "STONE_WARM_DARK")         # in the ledge's shadow
    m.box(-5, 6, -5, 14, 8, 14, "STONE_WARM_PALE")           # the ledge
    for x in range(-5, 15):                                  # its raised lip, the outer ring
        for z in range(-5, 15):
            if x in (-5, 14) or z in (-5, 14):
                m.set(x, 9, z, "STONE_WARM_LIGHT")
    for t in (1, 8):                                         # little breaks in the lip
        for (x, z) in ((t + 1, -5), (t + 1, 14), (-5, t + 1), (14, t + 1)):
            m.clear(x, 9, z, x, 9, z)
    m.box(-3, 9, -3, 12, 19, 12, "STONE_WARM")               # the oven, a big block
    m.box(1, 20, 1, 8, 21, 8, "STONE_WARM_MID")              # the collar round the flue
    m.clear(3, 20, 3, 6, 21, 6)
    m.box(3, 19, 3, 6, 19, 6, "STONE_WARM_DARK")
    m.clear(9, 9, 5, 12, 15, 10)                             # the mouth, on the +x side, dark inside
    m.box(8, 9, 5, 8, 15, 10, "CHARCOAL")
    m.box(9, 8, 5, 12, 8, 10, "CHARCOAL")
    m.box(9, 16, 5, 11, 16, 10, "CHARCOAL")
    m.box(9, 9, 4, 11, 15, 4, "CHARCOAL"); m.box(9, 9, 11, 11, 15, 11, "CHARCOAL")
    m.box(13, 9, 1, 13, 16, 4, "STONE_WARM_MID")             # the stone door, set beside it
    m.paint(-2, 14, 12, 1, 18, 12, "STONE_WARM_MID")         # paler stones on the +z side
    m.paint(2, 10, 12, 5, 13, 12, "STONE_WARM_MID")
    m.paint(12, 16, 9, 12, 18, 11, "STONE_WARM_MID")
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
    m.box(x0, top + 2, z0, x0 + 1, top + 2, z0 + 1, cap)   # a knob, two by two


def bed():
    """A sturdy bed two blocks wide and three long (a sleeper shows only a head on the pillow and
    a blanket, the boots tucked away), along +x from the anchor; the head is the -x end. Voxels
    x -5..24, z -5..14; the mattress's top is 0.8 up. Chunky 3 x 3 posts with stepped knobs at
    the head, low ones at the foot (the blanket passes over them), deep rails in two bands, a tall
    head board of wide boards with an arched top in two steps, and a low foot board. Empty, it
    shows its pillow (bed_pillow); slept in, a thick blanket (bed_blanket) covers the sleeper."""
    m = Model("bed")
    for z0 in (-5, 12):
        _post(m, -5, z0, 13)                              # head posts, knobs to 1.5
        m.box(22, 0, z0, 24, 7, z0 + 2, "WOOD_DARK")      # foot posts, level with the mattress
        m.paint(22, 0, z0, 24, 1, z0 + 2, "WOOD_DEEP")
        m.paint(22, 7, z0, 24, 7, z0 + 2, "WOOD")
    for z in (-5, -4, 13, 14):                            # deep side rails in two bands
        m.box(-2, 2, z, 21, 5, z, "WOOD")
    for z in (-5, 14):
        m.paint(-2, 2, z, 21, 3, z, "WOOD_DARK")
        m.paint(-2, 5, z, 21, 5, z, "WOOD_LIGHT")
    m.box(-5, 2, -2, -4, 11, 11, "WOOD")                  # head board: wide boards
    m.planks(-5, 2, -2, -4, 11, 11, along="x", width=3, tones=("WOOD", "WOOD_LIGHT"), edge=None)
    m.box(-5, 12, 0, -4, 12, 9, "WOOD")                   # its arched top, in two steps
    m.box(-5, 13, 2, -4, 13, 7, "WOOD_LIGHT")
    m.paint(-5, 2, -2, -4, 2, 11, "WOOD_DARK")
    m.box(24, 2, -2, 24, 7, 11, "WOOD")                   # low foot board
    m.paint(24, 7, -2, 24, 7, 11, "WOOD_LIGHT")
    m.paint(24, 2, -2, 24, 2, 11, "WOOD_DARK")
    m.box(-3, 4, -3, 23, 4, 12, "WOOD_DARK")              # slats
    m.box(-3, 5, -3, 23, 7, 12, "CREAM")                  # mattress, top 0.8 up
    m.paint(-3, 5, -3, 23, 5, 12, "CREAM_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def bed_pillow():
    """The plumped pillow and the quilt folded at the foot, while the bed is empty."""
    m = Model("bed_pillow")
    m.box(-2, 8, -1, 3, 9, 10, "WHITE")
    m.box(-1, 10, 0, 2, 10, 9, "WHITE")
    m.paint(-2, 8, -1, 3, 8, 10, "WHITE_SHADE")
    m.box(14, 8, -3, 23, 8, 12, "BERRY")
    m.box(14, 9, -3, 16, 9, 12, "BERRY")
    m.paint(14, 9, -3, 14, 9, 12, "ROSE")
    m.set_pivot(0, 0, 0)
    return m


def bed_cross():
    """The infirmary's mark: a green cross standing on the head board's arched top."""
    m = Model("bed_cross")
    m.box(-5, 14, 4, -4, 18, 5, "SAGE_DARK")
    m.box(-5, 16, 2, -4, 17, 7, "SAGE_DARK")
    m.paint(-5, 18, 4, -4, 18, 5, "SAGE")
    m.set_pivot(0, 0, 0)
    return m


def bed_blanket():
    """Over a sleeper: a thick blanket the bed's width, from the chest to the foot, rolled over at
    its top (clear of a beard); hollow, the sleeper lies inside it (the body hidden, the head on
    the mattress)."""
    m = Model("bed_blanket")
    m.box(21, 23, -4, 24, 24, 13, "BERRY")                # top
    m.paint(23, 24, -4, 23, 24, 13, "ROSE")
    m.box(19, 23, -4, 20, 25, 13, "WHITE")                # the sheet rolled over
    m.box(19, 25, -4, 20, 25, 13, "WHITE_SHADE")
    for z in (-4, 13):
        m.box(19, 8, z, 24, 22, z, "BERRY")               # sides, down to the mattress
    m.box(24, 8, -3, 24, 22, 12, "BERRY")                 # foot end, over the foot board
    m.set_pivot(0, 0, 0)
    return m


def table():
    """A trestle table two blocks by two, its top a block up: at each end a heavy trestle, a slab
    of timber with an arch cut from its foot standing on a broad foot beam, a stretcher run low
    through both and wedged at the ends, and a thick top of boards bound across near each end by
    an iron strap with rivets."""
    m = Model("table")
    for x0 in (-4, 11):
        m.box(x0, 0, -4, x0 + 2, 0, 13, "WOOD_DARK")         # the foot beam
        m.box(x0, 1, -2, x0 + 2, 7, 11, "WOOD_DARK")         # the trestle
        m.clear(x0, 1, 2, x0 + 2, 3, 7)                      # an arch cut from its foot
        m.box(x0, 4, 3, x0 + 2, 4, 6, "WOOD_DARK")
    m.box(-5, 3, 4, 14, 4, 5, "WOOD")                        # the stretcher, through both
    for x in (-5, 14):
        m.box(x, 5, 4, x, 5, 5, "WOOD_LIGHT")                # wedged at the ends
    m.box(-5, 8, -5, 14, 9, 14, "WOOD")                      # the top
    m.planks(-5, 8, -5, 14, 9, 14, along="x", width=5, tones=("WOOD", "WOOD_LIGHT"), edge=None)
    for x in (-3, 12):                                       # iron straps across it,
        m.paint(x, 9, -5, x, 9, 14, "IRON_DARK")
        m.paint(x, 8, -5, x, 8, -5, "IRON_DARK"); m.paint(x, 8, 14, x, 8, 14, "IRON_DARK")
        for z in (-3, 2, 7, 12):
            m.set(x, 9, z, "IRON_LIGHT")                     # a rivet in each board
    m.set_pivot(0, 0, 0)
    return m


def _chest_parts(name, body, rim, panel, plate, keyhole):
    """A chest a block across (nine voxels, so the lock sits in the middle), after the Stonehearth
    chest, in two parts sharing one frame so the lid can swing open about its back edge (y 6,
    z -5). The base, carved: four feet at the corners, the lower body with a rail along its foot,
    a panel sunk between the corner posts on each side and the back, a notch stepped into the
    front below the lock, an inset neck, hollow inside. The lid: a band stepping out at its foot,
    an inset side, its top stepping out with a rim round a flat panel, and the lock plate on its
    front with a keyhole, hanging to a point over the notch."""
    base = Model(name)
    lid = Model(name + "_lid")
    lo, hi = -5, 3
    base.box(lo + 1, 0, lo + 1, hi - 1, 0, hi - 1, rim)      # the foot, set in
    for x0 in (lo, hi - 1):
        for z0 in (lo, hi - 1):
            base.box(x0, 0, z0, x0 + 1, 0, z0 + 1, rim)      # four feet at the corners
    base.box(lo, 1, lo, hi, 4, hi, body)                     # the lower body
    base.paint(lo, 1, lo, hi, 1, hi, rim)                    # a rail along its foot
    for x in (lo, hi):                                       # panels sunk in the sides,
        for zz in range(lo + 2, hi - 1):
            for y in (2, 3):
                base.clear(x, y, zz, x, y, zz)
                base.set(x + (-1 if x == hi else 1), y, zz, body)
    for xx in range(lo + 2, hi - 1):                         # and in the back
        for y in (2, 3):
            base.clear(xx, y, lo, xx, y, lo)
            base.set(xx, y, lo + 1, body)
    for (y, x0, x1) in ((4, -3, 1), (3, -2, 0), (2, -1, -1)):
        base.clear(x0, y, hi, x1, y, hi)                     # the notch stepped into the front
        base.paint(x0, y, hi - 1, x1, y, hi - 1, panel)
    base.box(lo + 1, 5, lo + 1, hi - 1, 5, hi - 1, body)     # the neck, inset
    base.clear(lo + 2, 3, lo + 2, hi - 2, 5, hi - 2)         # hollow inside, seen when it opens
    base.paint(lo + 2, 2, lo + 2, hi - 2, 2, hi - 2, panel)
    base.set_pivot(0, 0, 0)
    lid.box(lo, 6, lo, hi, 6, hi, rim)                       # the band at its foot
    lid.box(lo + 1, 7, lo + 1, hi - 1, 7, hi - 1, body)      # its side, inset
    lid.box(lo, 8, lo, hi, 8, hi, rim)                       # its top, stepping out,
    lid.paint(lo + 1, 8, lo + 1, hi - 1, 8, hi - 1, body)    # a rim round a flat panel
    lid.box(-2, 5, hi + 1, 0, 7, hi + 1, plate)              # the lock plate,
    lid.set(-1, 4, hi + 1, plate)                            # hanging to a point
    lid.set(-1, 6, hi + 1, keyhole)                          # its keyhole
    lid.set_pivot(0, 0, 0)
    return base, lid


def chest():
    """The chest's body: one block, carved wood (its lid is chest_lid)."""
    return _chest_parts("chest", "WOOD", "WOOD_DARK", "WOOD_DARK", "IRON", "CHARCOAL")[0]


def chest_lid():
    """The chest's lid, in the body's frame: the game swings it open about its back edge
    (y 0.55, z -0.55 blocks from the pivot) while someone puts things in or takes them out."""
    return _chest_parts("chest", "WOOD", "WOOD_DARK", "WOOD_DARK", "IRON", "CHARCOAL")[1]


def chest_whole():
    """The chest shut, body and lid in one: carried, and its picture."""
    base, lid = _chest_parts("chest", "WOOD", "WOOD_DARK", "WOOD_DARK", "IRON", "CHARCOAL")
    base.v.update(lid.v)
    base.name = "chest_whole"
    return base


def strongbox():
    """The village's strongbox: the chest in dark wood banded with gold (its lid is
    strongbox_lid); its coin piles sit on the lid."""
    return _chest_parts("strongbox", "WOOD_DARK", "GOLD_ORE", "WOOD_DEEP", "GOLD_ORE", "CHARCOAL")[0]


def strongbox_lid():
    return _chest_parts("strongbox", "WOOD_DARK", "GOLD_ORE", "WOOD_DEEP", "GOLD_ORE", "CHARCOAL")[1]


def chest_stone():
    """A stone chest, the same chest in slate, for when one comes into the game."""
    return _chest_parts("chest_stone", "SLATE", "SLATE_LIGHT", "SLATE_DARK", "SLATE_LIGHT", "CHARCOAL")[0]


def chest_stone_lid():
    return _chest_parts("chest_stone", "SLATE", "SLATE_LIGHT", "SLATE_DARK", "SLATE_LIGHT", "CHARCOAL")[1]


def coins():
    """A little pile of gold coins, square and chunky: a wide base and a smaller top."""
    m = Model("coins")
    m.box(-2, 0, -2, 2, 0, 2, "GOLD_ORE")
    m.box(-1, 1, -1, 1, 1, 1, "GOLD_ORE_LIGHT")
    m.box(0, 2, 0, 0, 2, 0, "GOLD_ORE")
    m.set_pivot(0, 0, 0)
    return m


# A rug's neighbours: another rug on that side (+x, +z, -x, -z).
RUG_PX, RUG_PZ, RUG_NX, RUG_NZ = 1, 2, 4, 8


def rug(mask=0):
    """A woven wool rug the whole block across, flat on the floor: a deep red field with a cream
    diamond and a honey heart in each block (so rugs side by side carry the pattern on), and a
    braided border, dark outside and cream stitched with honey inside, only on the sides with no
    rug next to it (mask: RUG_PX, RUG_NX, RUG_PZ, RUG_NZ for a rug on +x, -x, +z, -z); rugs together make one big
    rug of any shape."""
    m = Model("rug" if mask == 0 else f"rug_{mask}")
    for x in range(-5, 5):
        for z in range(-5, 5):
            d = abs(x + 0.5) + abs(z + 0.5)
            col = "HONEY" if d <= 1 else "CREAM" if d <= 3 else "TERRACOTTA_DARK"
            m.set(x, 0, z, col)
    edges = []
    if not mask & RUG_PX: edges.append(lambda x, z: 4 - x)
    if not mask & RUG_NX: edges.append(lambda x, z: x + 5)
    if not mask & RUG_PZ: edges.append(lambda x, z: 4 - z)
    if not mask & RUG_NZ: edges.append(lambda x, z: z + 5)
    for x in range(-5, 5):
        for z in range(-5, 5):
            depth = min((e(x, z) for e in edges), default=9)
            if depth == 0:
                m.set(x, 0, z, "STRAP_DARK")
            elif depth == 1:
                m.set(x, 0, z, "HONEY" if (x + z) % 2 == 0 else "CREAM")
    m.set_pivot(0, 0, 0)
    return m


def flowerpot():
    """A planter a block across: half a barrel of boards bound with two iron hoops, its corners
    rounded, dark earth in it and a full bush of leaves in three greens with flowers in it."""
    m = Model("flowerpot")
    for y in range(0, 6):
        for x in range(-4, 4):
            for z in range(-4, 4):
                if abs(x + 0.5) + abs(z + 0.5) <= 6.5:
                    m.set(x, y, z, "WOOD")
    for y in (1, 4):
        for (x, yy, z) in list(m.v):
            if yy == y and (abs(x + 0.5) == 3.5 or abs(z + 0.5) == 3.5 or abs(x + 0.5) + abs(z + 0.5) == 6.0):
                m.set(x, y, z, "IRON_DARK")
    m.paint(-3, 5, -3, 2, 5, 2, "FUR_DARK")                  # the earth in it
    for (x0, y0, z0, x1, y1, z1, col) in ((-3, 6, -3, 2, 8, 2, "LEAF"), (-2, 9, -2, 1, 10, 1, "LEAF"),
                                          (-3, 8, -3, -2, 9, -2, "LEAF_DARK"), (1, 8, 1, 2, 9, 2, "LEAF_DARK"),
                                          (-1, 11, -1, 0, 11, 0, "LEAF_LIGHT"), (-2, 10, 0, -1, 10, 1, "LEAF_LIGHT")):
        m.box(x0, y0, z0, x1, y1, z1, col)                   # the bush
    for (x, y, z, col) in ((-3, 9, 1, "ROSE"), (2, 10, -2, "HONEY"), (0, 12, 0, "ROSE"), (1, 9, 2, "WHITE"),
                           (-2, 11, -2, "WHITE"), (2, 7, 0, "HONEY")):
        m.set(x, y, z, col)                                  # flowers
    m.set_pivot(0, 0, 0)
    return m


def _lantern(m, x0, y0, z0):
    """An iron lantern five across: a base, four corner bars, a cap and a ring, its flame alight
    inside (a bright heart, warm round it)."""
    m.box(x0, y0, z0, x0 + 4, y0, z0 + 4, "IRON_DARK")
    for dx in (0, 4):
        for dz in (0, 4):
            m.box(x0 + dx, y0 + 1, z0 + dz, x0 + dx, y0 + 4, z0 + dz, "IRON_DARK")
    m.box(x0 + 1, y0 + 1, z0 + 1, x0 + 3, y0 + 3, z0 + 3, "FLAME_2")
    m.box(x0 + 2, y0 + 1, z0 + 2, x0 + 2, y0 + 4, z0 + 2, "FLAME_1")
    m.box(x0 + 1, y0 + 2, z0 + 1, x0 + 3, y0 + 2, z0 + 3, "FLAME_1")
    m.box(x0, y0 + 5, z0, x0 + 4, y0 + 5, z0 + 4, "IRON")
    m.box(x0 + 1, y0 + 6, z0 + 1, x0 + 3, y0 + 6, z0 + 3, "IRON_DARK")
    m.set(x0 + 2, y0 + 7, z0 + 2, "IRON_DARK")


def _small_lantern(m, x0, y0, z0):
    """A small iron lantern three across, hanging: base, corner bars, cap, its flame alight."""
    m.box(x0, y0, z0, x0 + 2, y0, z0 + 2, "IRON_DARK")
    for dx in (0, 2):
        for dz in (0, 2):
            m.box(x0 + dx, y0 + 1, z0 + dz, x0 + dx, y0 + 3, z0 + dz, "IRON_DARK")
    m.box(x0 + 1, y0 + 1, z0 + 1, x0 + 1, y0 + 3, z0 + 1, "FLAME_1")
    m.box(x0 + 1, y0 + 2, z0, x0 + 1, y0 + 2, z0 + 2, "FLAME_2"); m.box(x0, y0 + 2, z0 + 1, x0 + 2, y0 + 2, z0 + 1, "FLAME_2")
    m.box(x0, y0 + 4, z0, x0 + 2, y0 + 4, z0 + 2, "IRON")
    m.set(x0 + 1, y0 + 5, z0 + 1, "IRON_DARK")


def lamp():
    """A lamp for a table or the floor: a stout wooden stand on a foot and an iron lantern on it,
    lit."""
    m = Model("lamp")
    m.box(-2, 0, -2, 1, 0, 1, "WOOD_DARK")                   # foot
    m.box(-1, 1, -1, 0, 3, 0, "WOOD")                        # stand
    _lantern(m, -3, 4, -3)
    m.set_pivot(0, 0, 0)
    return m


def lamppost():
    """A lamppost two blocks tall: a stone foot, a square post and an iron lantern on top, lit."""
    m = Model("lamppost")
    m.box(-2, 0, -2, 1, 1, 1, "STONE")                       # foot
    m.box(-1, 2, -1, 0, 10, 0, "WOOD_DARK")                  # post
    m.box(-2, 11, -2, 1, 11, 1, "WOOD")                      # a cap under the lantern
    _lantern(m, -3, 12, -3)
    m.set_pivot(0, 0, 0)
    return m


def lamppost_2():
    """A tall lamppost, two storeys (four blocks): a stone foot, a tall post, a crossarm braced
    near the top with a lantern hanging from a chain at each end, lit, and a knob on top; even
    from side to side."""
    m = Model("lamppost_2")
    m.box(-3, 0, -3, 2, 1, 2, "STONE")                       # foot
    m.box(-2, 2, -2, 1, 2, 1, "STONE_LIGHT")
    m.box(-1, 3, -1, 0, 33, 0, "WOOD_DARK")                  # the post
    for y in (12, 22):
        m.box(-1, y, -1, 0, y, 0, "IRON_DARK")               # banded
    m.box(-5, 31, -1, 4, 31, 0, "WOOD_DARK")                 # the crossarm,
    m.box(-3, 30, -1, -2, 30, 0, "WOOD_DARK"); m.box(1, 30, -1, 2, 30, 0, "WOOD_DARK")   # braced
    m.box(-2, 29, -1, -2, 29, 0, "WOOD_DARK"); m.box(1, 29, -1, 1, 29, 0, "WOOD_DARK")
    for x in (-4, 3):
        m.box(x, 28, 0, x, 30, 0, "IRON_DARK")               # chains
    _small_lantern(m, -5, 22, -1)                            # the lanterns
    _small_lantern(m, 2, 22, -1)
    m.box(-1, 34, -1, 0, 34, 0, "WOOD")                      # a knob on top
    m.set_pivot(0, 0, 0)
    return m


def walllamp():
    """A lamp for a wall, facing out from the wall at -z: an iron plate on the wall, an arm out of
    it with a scroll under, and a small lantern hanging from it on a chain, lit."""
    m = Model("walllamp")
    m.box(-2, 3, -5, 1, 9, -5, "IRON_DARK")                  # the plate on the wall
    m.box(-1, 4, -5, 0, 8, -5, "IRON")
    m.box(-1, 9, -4, 0, 9, 0, "IRON_DARK")                   # the arm,
    m.box(-1, 8, -4, 0, 8, -4, "IRON_DARK"); m.box(-1, 7, -4, 0, 7, -4, "IRON_DARK")   # its scroll
    m.box(-1, 8, -1, 0, 8, -1, "IRON_DARK")                  # the chain
    _small_lantern(m, -2, 2, -2)
    m.box(-1, 2, -2, 0, 7, 0, "IRON_DARK") if False else None
    m.set_pivot(0, 0, 0)
    return m


def beehive():
    """A hive built by the beekeeper, filling its block: on four legs, two boxes of pale boards
    with dovetailed corners in two tones and oval handholds, a seam between them, a flat lid
    overhanging, and the entrance slit with a landing board in front."""
    m = Model("beehive")
    for x in (-5, 3):
        for z in (-5, 1):
            m.box(x, 0, z, x + 1, 1, z + 1, "WOOD_DARK")      # legs
    m.box(-5, 2, -5, 4, 2, 2, "WOOD_DARK")                   # the floor board
    m.box(-4, 3, -4, 3, 8, 1, "WOOD_LIGHT")                  # the two boxes
    m.paint(-4, 5, -4, 3, 5, 1, "WOOD")                      # the seam between them
    for x in (-4, 3):                                        # dovetails: the corners in two tones
        for z in (-4, 1):
            for y in range(3, 9):
                if y % 2:
                    m.set(x, y, z, "WOOD")
    for x in (-4, 3):                                        # oval handholds on the sides
        m.box(x, 4, -2, x, 4, -1, "WOOD_DEEP")
        m.box(x, 7, -2, x, 7, -1, "WOOD_DEEP")
    m.box(-2, 7, 1, 1, 7, 1, "WOOD_DEEP")                    # and on the front
    m.box(-5, 9, -5, 4, 9, 2, "WOOD")                        # the lid, overhanging
    m.paint(-5, 9, 2, 4, 9, 2, "WOOD_LIGHT")
    m.box(-2, 3, 1, 1, 3, 1, "INK")                          # the entrance slit
    m.box(-2, 2, 3, 1, 2, 3, "WOOD")                         # the landing board
    m.set_pivot(0, 0, 0)
    return _within_block(m)


def beehive_wild():
    """A wild beehive, the storybook kind, filling its block: a fat dome of golden comb in rings,
    widest in the middle, the rings in honey and orange with dark grooves between, a round dark
    hole at the front and honey dripping from it."""
    m = Model("beehive_wild")
    rings = (3, 4, 5, 5, 5, 4, 4, 3, 2)
    for y, r in enumerate(rings):
        for x in range(-r, r):
            for z in range(-r, r):
                if (x + 0.5) ** 2 + (z + 0.5) ** 2 > r * r + 0.5:
                    continue
                m.set(x, y, z, "HONEY" if (y // 2) % 2 == 0 else "ORANGE_FRUIT")
    for y in (2, 4, 6):                                      # grooves between the rings
        for (x, yy, z) in list(m.v):
            if yy == y and (x, y, z) in m.v and any((x + dx, y, z + dz) not in m.v for dx, dz in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                m.set(x, y, z, "HONEY_DARK")
    m.box(-1, 3, 3, 0, 4, 4, "INK")                          # the hole
    m.clear(-1, 3, 4, 0, 4, 4)
    m.box(-1, 2, 4, 0, 2, 4, "GOLD_ORE")                     # honey dripping from it
    m.set(0, 1, 4, "GOLD_ORE"); m.set(0, 0, 4, "GOLD_ORE_LIGHT")
    m.box(-2, 0, 4, 1, 0, 4, "GOLD_ORE")
    m.set_pivot(0, 0, 0)
    return _within_block(m)


def gate():
    """A gate a block wide in a fence line along x, waist high: a post at each side with a cap and a
    knob, and between them a leaf of upright boards, its top stepping up to the middle, braced in
    a Z, hung on two iron hinges with a ring latch; a block tall, even side to side but for its hinges."""
    m = Model("gate")
    for x0 in (-5, 3):
        m.box(x0, 0, -1, x0 + 1, 8, 0, "WOOD_DARK")          # the posts
        m.box(x0, 9, -1, x0 + 1, 9, 0, "WOOD_LIGHT")
    for x in range(-3, 3):                                   # the leaf, of upright boards
        top = 7 + (1 if -2 <= x <= 1 else 0) + (1 if -1 <= x <= 0 else 0)
        m.box(x, 1, 0, x, top, 0, "WOOD" if x % 2 else "WOOD_LIGHT")
    for y in (2, 7):
        m.box(-3, y, -1, 2, y, -1, "WOOD_DARK")              # its ledges behind
    for i in range(4):
        m.set(2 - i - (1 if i > 1 else 0), 3 + i, -1, "WOOD_DARK")   # the Z brace
    for y in (2, 7):
        m.box(-4, y, 0, -2, y, 0, "IRON_DARK")               # two hinges
    m.set(1, 5, 1, "IRON")                                   # the ring latch
    m.set_pivot(0, 0, 0)
    return m


def trap():
    """A set iron trap filling its block, flat on the ground: a thin ring of iron (an octagon)
    whose halves are the jaws, a row of big square teeth standing up along the left jaw and
    the right jaw only, the spring bar across and the pan in the middle."""
    m = Model("trap")
    for x in range(-5, 5):
        for z in range(-5, 5):
            d = min(x + 5, 4 - x) + min(z + 5, 4 - z)
            if d < 2 or (d > 2 and min(x + 5, 4 - x, z + 5, 4 - z) > 0):
                continue
            m.set(x, 0, z, "IRON")                           # the ring, one voxel thin
    for x in (-5, 4):                                        # teeth on the straight sides only
        for z in range(-3, 3, 2):
            m.set(x, 1, z, "IRON_LIGHT")
    m.box(-4, 0, -1, 3, 0, 0, "IRON_DARK")                   # the spring bar across
    m.box(-2, 0, -2, 1, 0, 1, "IRON_DARK")                   # the pan
    m.box(-1, 1, -1, 0, 1, 0, "IRON_LIGHT")
    m.set_pivot(0, 0, 0)
    return _within_block(m)


def trophystand():
    """The orc chief's banner on a pole, two blocks tall: a stone foot, the pole, a ragged red
    banner with a dark mark."""
    m = Model("trophystand")
    m.box(-3, 0, -3, 2, 1, 2, "STONE")
    m.bevel(only={"STONE"})
    m.box(-1, 2, -1, 0, 18, 0, "WOOD_DARK")
    m.box(1, 9, -1, 4, 17, 0, "TERRACOTTA_DARK")
    m.box(2, 12, -1, 3, 14, 0, "INK")
    m.set(4, 9, -1, "TERRACOTTA")
    m.set_pivot(0, 0, 0)
    return m


def statue():
    """A statue for the square, two blocks by two and four tall: a villager carved in stone after
    the villagers themselves (their big head and hair, their clothes, boots and hands), standing
    guard on a stepped plinth with a gold plaque in front, both hands on the pommel of a sword
    held point down before it; even from side to side."""
    m = Model("statue")
    m.box(-5, 0, -5, 14, 1, 14, "STONE_DARK")                # the pedestal: a broad foot,
    m.box(-4, 2, -4, 13, 2, 13, "STONE")
    m.box(-3, 3, -3, 12, 7, 12, "STONE")                     # a tall die,
    for (x, z) in ((-3, -3), (12, -3), (-3, 12), (12, 12)):
        m.box(x, 3, z, x, 7, z, "STONE_LIGHT")               # its corners picked out
    m.box(-4, 8, -4, 13, 8, 13, "STONE_LIGHT")               # and a cap stepping out
    m.box(1, 4, 12, 8, 6, 12, "GOLD_ORE")                    # a gold plaque on its front
    m.box(2, 5, 12, 7, 5, 12, "HONEY")
    import villager
    sword = Model("blade")                                   # a sword held point down before it
    sword.box(0, -9, 0, 0, 2, 0, "IRON")
    sword.box(-2, 3, 0, 2, 3, 0, "IRON_DARK")
    sword.box(0, 4, 0, 0, 6, 0, "LEATHER")
    sword.set(0, 7, 0, "GOLD_ORE")
    parts = [(villager.boot(), (3, 1, 0)), (villager.boot().mirrored("l"), (-3, 1, 0)), (villager.torso("worker"), (0, 5, 0)),
             (villager.hand(), (2, 10, 6)), (villager.hand().mirrored("l"), (-3, 10, 6)), (villager.head(), (0, 15, 0)),
             (villager.hair(0), (0, 15, 0)), (sword, (0, 7, 8))]
    fig = {}
    for part, (ox, oy, oz) in parts:
        for (x, y, z), col in part.v.items():
            if NAME.get(col) == "PIVOT" or col == 255:
                continue
            fig[(x + ox, y + oy, z + oz)] = col
    lo = min(p[1] for p in fig)
    carve = {"SKIN": "STONE_LIGHT", "SKIN_BLUSH": "STONE_LIGHT", "SKIN_SHADE": "STONE", "HAIR_LIGHT": "STONE",
             "HAIR": "STONE_DARK", "HAIR_SHADE": "STONE_DARK", "EYE": "COAL_LIGHT", "SHIRT_LIGHT": "STONE_LIGHT",
             "SHIRT": "STONE", "SHIRT_SHADE": "STONE_DARK", "PANTS": "STONE", "PANTS_SHADE": "STONE_DARK",
             "BELT": "STONE_DARK", "BUCKLE": "STONE_LIGHT", "BOOT": "STONE_DARK", "BOOT_SHADE": "STONE_DARK",
             "LEATHER": "STONE_DARK", "IRON": "STONE_LIGHT", "IRON_DARK": "STONE", "GOLD_ORE": "GOLD_ORE"}
    for (x, y, z), col in fig.items():                       # carved in stone, in three greys
        m.set(x + 5, y - lo + 9, z + 4, carve.get(NAME.get(col, ""), "STONE"))
    m.set_pivot(0, 0, 0)
    return m


def _octagon(m, cx, cz, r, y0, y1, colour, cut=None):
    """An octagonal slab round (cx, cz) (a voxel corner): a square of half-side r with its
    corners cut back by `cut` (no circles)."""
    cut = round(r * 0.6) if cut is None else cut
    for x in range(int(cx - r), int(cx + r)):
        for z in range(int(cz - r), int(cz + r)):
            dx = min(x - (cx - r), (cx + r) - 1 - x)
            dz = min(z - (cz - r), (cz + r) - 1 - z)
            if dx + dz < cut:
                continue
            m.box(x, y0, z, x, y1, z, colour)


def _round_slab(m, cx, cz, r, y0, y1, colour):
    """A round slab round (cx, cz) (a voxel corner), radius r: a circle drawn in voxel steps."""
    for x in range(int(cx - r) - 1, int(cx + r) + 1):
        for z in range(int(cz - r) - 1, int(cz + r) + 1):
            if (x + 0.5 - cx) ** 2 + (z + 0.5 - cz) ** 2 <= r * r:
                m.box(x, y0, z, x, y1, z, colour)


def _water(m, cx, cz, r, y, depth=1):
    """A round pool of water: the surface a clear blue, a light ring at its edge, deep below."""
    for x in range(int(cx - r) - 1, int(cx + r) + 1):
        for z in range(int(cz - r) - 1, int(cz + r) + 1):
            d = ((x + 0.5 - cx) ** 2 + (z + 0.5 - cz) ** 2) ** 0.5
            if d > r:
                continue
            m.box(x, y - depth, z, x, y, z, "WATER_DEEP")
            m.set(x, y, z, "WATER_LIGHT" if d > r - 1.2 else "WATER")


def _fall(m, x0, z0, y_top, y_bottom, w, along):
    """A fall of water w wide: the core blue, a light stripe down its edge, foam where it lands."""
    for y in range(y_bottom, y_top + 1):
        for i in range(w):
            x, z = (x0 + i, z0) if along == "x" else (x0, z0 + i)
            m.set(x, y, z, "WATER_LIGHT" if i == 0 else "WATER")
    mx, mz = (x0 + w // 2, z0) if along == "x" else (x0, z0 + w // 2)
    for dx, dz in ((0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)):
        m.set(mx + dx, y_bottom + 1, mz + dz, "WHITE")


def fountain(blocks=7, tall=1.0, low_bowl=True):
    """A monumental fountain for the square, seven blocks by seven and about eight
    tall, round in voxel steps, in three tiers of plain stone (texture only where it tells: a pale
    coping on every rim, a darker foot, mouldings round the column): a basin up to a villager's
    navel with a broad stepped coping, four stone spouts at the column's foot jetting into it, a
    thick column past a wide middle bowl to a smaller top bowl and a spout high above the roofs;
    water falls from bowl to bowl and foams where it lands."""
    m = Model("fountain")
    half = blocks * 5                                        # voxels -5 .. blocks * 10 - 6
    c = half - 5.0
    k = blocks / 5.0                                         # sizes grow with the fountain
    R = half - 0.2
    _round_slab(m, c, c, R, 0, 7, "STONE")                   # the basin, up to the navel
    rin = R - 3.3
    lo, hi = -5, blocks * 10 - 5
    for x in range(lo, hi):
        for z in range(lo, hi):
            if (x + 0.5 - c) ** 2 + (z + 0.5 - c) ** 2 <= rin ** 2:
                m.clear(x, 1, z, x, 7, z)
                m.set(x, 0, z, "STONE_DARK")
    _water(m, c, c, rin, 6, depth=5)
    for p in [p for p in m.v if p[1] == 0 and NAME.get(m.v[p]) == "STONE"]:
        m.set(*p, "STONE_DARK")                              # the foot a tone darker
    _round_slab(m, c, c, R + 0.7, 8, 8, "STONE_LIGHT")        # a broad coping, stepped out, at a villager's navel
    for p in [p for p in m.v if p[1] == 8 and (p[0] + 0.5 - c) ** 2 + (p[2] + 0.5 - c) ** 2 < rin ** 2]:
        del m.v[p]
    col = 6.2 * k
    _round_slab(m, c, c, col + 1.5, 1, 8, "STONE_LIGHT")     # the column's plinth
    y_mid = round(38 * k * 0.85 * tall)
    _round_slab(m, c, c, col, 9, y_mid - 1, "STONE")         # the column
    for y in (round(16 * k), round(26 * k)):
        _round_slab(m, c, c, col + 0.6, y, y + 1, "STONE_LIGHT")
    if low_bowl:                                             # a third, lower bowl on the column
        y_low = (8 + y_mid) // 2
        rlow = 13.5 * k * 1.3
        _round_slab(m, c, c, rlow, y_low, y_low + 2, "STONE")
        for p in [p for p in m.v if p[1] == y_low + 2 and NAME.get(m.v[p]) == "STONE"]:
            m.set(*p, "STONE_LIGHT")
        _water(m, c, c, rlow - 2, y_low + 2)
    rmid = 13.5 * k
    _round_slab(m, c, c, rmid, y_mid, y_mid + 3, "STONE")    # the middle bowl
    for p in [p for p in m.v if p[1] == y_mid + 3 and NAME.get(m.v[p]) == "STONE"]:
        m.set(*p, "STONE_LIGHT")
    _water(m, c, c, rmid - 2, y_mid + 3)
    y_top = round(y_mid + 20 * k * 0.8 * tall)
    _round_slab(m, c, c, 4.6 * k, y_mid + 4, y_top - 1, "STONE")   # the upper column
    _round_slab(m, c, c, 5.2 * k, (y_mid + y_top) // 2, (y_mid + y_top) // 2, "STONE_LIGHT")
    rtop = 8.5 * k
    _round_slab(m, c, c, rtop, y_top, y_top + 2, "STONE_LIGHT")    # the top bowl
    _water(m, c, c, rtop - 2, y_top + 2)
    _round_slab(m, c, c, 2.5 * k, y_top + 3, y_top + 6, "STONE_LIGHT")   # the spout
    ci = int(c)
    m.box(ci - 1, y_top + 7, ci - 1, ci, y_top + 9, ci, "WATER_LIGHT")
    m.box(ci - 1, y_top + 10, ci - 1, ci, y_top + 10, ci, "WHITE")
    d1 = round(rtop + 0.5)
    for (x0, z0, a) in ((ci - 1, ci - d1 - 1, "x"), (ci - 1, ci + d1, "x"), (ci - d1 - 1, ci - 1, "z"), (ci + d1, ci - 1, "z")):
        _fall(m, x0, z0, y_top, y_mid + 3, 2, a)             # from the top bowl
    d2 = round(rmid + 0.5)
    for (x0, z0, a) in ((ci - 1, ci - d2 - 1, "x"), (ci - 1, ci + d2, "x"), (ci - d2 - 1, ci - 1, "z"), (ci + d2, ci - 1, "z")):
        _fall(m, x0, z0, y_mid + 1, 6, 3, a)                 # from the middle bowl
    for (dx, dz) in ((1, 0), (-1, 0), (0, 1), (0, -1)):      # spouts at the column's foot
        x = round(c + dx * (col + 2)) - 1; z = round(c + dz * (col + 2)) - 1
        m.box(x, 8, z, x + 1, 10, z + 1, "STONE_LIGHT")
        for t in range(1, 8):
            xx = x + dx * (1 + t); zz = z + dz * (1 + t)
            yy = 9 - (t * t) // 5
            if yy < 6:
                break
            m.box(xx, yy, zz, xx + (0 if dx else 1), yy, zz + (0 if dz else 1), "WATER_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def loom(bx=2, bz=2, name="loom"):
    """The weaver's loom, after the Stonehearth loom, two blocks by two and a little over two tall: four stout legs with
    two pegs, a heavy frame on them with iron ends, a pair of posts at each side under a capping
    beam with a groove, the iron roller at the back, the warp sloping down to the front beam, the
    beater with its comb across it, and the woven cloth hanging over the front."""
    m = Model(name)
    X0, X1, Z0, Z1 = -5, bx * 10 - 6, -5, bz * 10 - 6
    for x0 in (X0, X1 - 2):
        for z0 in (Z0, Z1 - 2):
            m.box(x0, 0, z0, x0 + 2, 8, z0 + 2, "WOOD_DARK")  # the legs
        m.set(x0, 7, Z1, "WOOD_LIGHT"); m.set(x0 + 2, 7, Z1, "WOOD_LIGHT")  # two pegs each
    m.box(X0, 9, Z0, X1, 10, Z0 + 2, "WOOD")                  # the frame: back beam,
    m.box(X0, 9, Z1 - 1, X1, 10, Z1 - 1, "WOOD")              # front beam,
    for x0 in (X0, X1 - 2):
        m.box(x0, 9, Z0, x0 + 2, 10, Z1, "WOOD")              # and sides
        m.set(x0 + (0 if x0 == X0 else 2), 10, Z1 - 1, "IRON_DARK")
    depth = Z1 - Z0
    posts = (Z0 + 1 + depth // 6, Z1 - 2 - depth // 6)
    for x0 in (X0 + 1, X1 - 2):                               # the posts at each side
        for z0 in posts:
            m.box(x0, 11, z0, x0 + 1, 21, z0 + 1, "WOOD_DARK")
        m.box(x0 - (1 if x0 < 0 else 0), 22, Z0, x0 + 1 + (1 if x0 > 0 else 0), 23, Z1 - 1, "WOOD")  # capping beam
        m.box(x0, 23, Z0 + 1, x0 + 1, 23, Z1 - 2, "WOOD_DARK")  # its groove
    xa, xb = X0 + 3, X1 - 3
    zr = Z0 + 2
    m.box(xa, 20, zr, xb, 20, zr, "IRON_DARK")               # the roller at the back
    zf, yf, yt = Z1 - 1, 11, 19
    steps = max(1, zf - (zr + 1))
    for x in range(xa, xb + 1):                               # the warp, sloping down
        col = "CREAM" if x % 2 == 0 else "CREAM_SHADE"
        for i in range(steps + 1):
            z = zr + 1 + i
            y0 = round(yt - (yt - yf) * i / steps)
            y1 = round(yt - (yt - yf) * (i + 1) / steps) if i < steps else y0
            m.box(x, min(y0, y1 + 1) if i < steps else y0, z, x, y0, z, col)
        m.box(x, 5 + (x % 2), Z1, x, yf, Z1, col)              # the cloth hanging over the front
    zm = (zr + zf) // 2
    ym = round(yt - (yt - yf) * (zm - zr - 1) / steps) + 2
    m.box(xa - 1, ym, zm, xb + 1, ym + 1, zm, "WOOD_DARK")   # the beater across the middle,
    for x in range(xa, xb + 1, 2):
        m.set(x, ym - 1, zm, "WOOD_DARK")                    # its comb
    m.set_pivot(0, 0, 0)
    return m


def kiln():
    """The potter's kiln, two blocks by two, a beehive of red brick on a low stone base: the dome
    of one colour with an odd darker brick here and there, an arched firebox mouth low in front (+z)
    framed in pale stone, dark coals in it (its fire comes in glowing cubes while it is worked), a
    short round chimney on top, pots cooling on a plank beside it and a heap of clay."""
    m = Model("kiln")
    m.box(-4, 0, -4, 13, 1, 13, "STONE_DARK")                # the stone base
    c = 4.5
    for y in range(2, 22):                                   # the dome, in courses of brick
        r = 8.5 if y < 9 else 8.5 * math.sqrt(max(0.0, 1 - ((y - 9) / 13.0) ** 2))
        for x in range(-4, 14):
            for z in range(-4, 14):
                d = math.hypot(x - c, z - c)
                if d <= r:
                    odd = (x * 7 + y * 13 + z * 5) % 23 == 0 and y > 3
                    m.set(x, y, z, "CLAY_DARK" if y == 2 or odd else "CLAY")   # one colour, an odd brick here and there
    for y in range(18, 26):                                  # the chimney
        for x in range(2, 8):
            for z in range(2, 8):
                if math.hypot(x - c, z - c) <= 2.6:
                    m.set(x, y, z, "TERRACOTTA_DARK" if y == 25 else "CLAY_DARK")
    for x in range(3, 7):
        for z in range(3, 7):
            if math.hypot(x - c, z - c) <= 1.3:
                m.clear(x, 22, z, x, 25, z)
    for x in range(1, 9):                                    # the firebox mouth, arched, low in front
        for y in range(2, 9):
            if y <= 6 or abs(x + 0.5 - 5) <= 4 - (y - 6) * 1.6:
                m.clear(x, y, 9, x, y, 13)
    m.box(1, 2, 8, 8, 8, 8, "CHARCOAL")
    m.box(2, 2, 9, 7, 2, 11, "COAL_LIGHT")
    for x in range(0, 10):                                   # framed in pale stone
        for y in range(2, 10):
            inside = 1 <= x <= 8 and (y <= 6 or abs(x + 0.5 - 5) <= 4 - (y - 6) * 1.6)
            near = any((1 <= x + dx <= 8) and (y + dy <= 6 or abs(x + dx + 0.5 - 5) <= 4 - (y + dy - 6) * 1.6) for dx in (-1, 0, 1) for dy in (-1, 0, 1))
            if not inside and near:
                for z in range(10, 14):
                    if (x, y, z) in m.v:
                        m.set(x, y, z, "STONE_LIGHT")
    m.box(12, 2, -3, 14, 2, 3, "WOOD")                       # a plank beside it, pots cooling on it
    for (z, col) in ((-2, "TERRACOTTA"), (1, "CLAY_DARK")):
        m.box(12, 3, z, 13, 5, z + 1, col)
        m.box(12, 6, z, 13, 6, z + 1, "TERRACOTTA_DARK")
    m.box(-5, 0, -5, -2, 1, -2, "CLAY")                      # a heap of clay
    m.box(-5, 2, -5, -3, 2, -3, "CLAY_DARK")
    m.set_pivot(0, 0, 0)
    return m


def vase_part():
    """A tall painted vase to stand in a room or by the door: beauty from the potter."""
    m = Model("vase_big")
    for y in range(0, 14):
        r = [2.6, 3.4, 4.0, 4.3, 4.3, 4.0, 3.6, 3.0, 2.4, 2.0, 2.0, 2.4, 2.8, 2.8][y]
        for x in range(-5, 5):
            for z in range(-5, 5):
                if ((x + 0.5) ** 2 + (z + 0.5) ** 2) ** 0.5 <= r:
                    m.set(x, y, z, "DYE_FLOWER" if y in (4, 5) else "TERRACOTTA")
    m.clear(-1, 11, -1, 0, 13, 0)                            # its mouth
    m.set_pivot(0, 0, 0)
    return m


def clothbanner(half=5):
    """A showy banner: a stone foot, a pole banded in iron with a gold knob, a crossbar with gold
    tassels, and a deep red banner bordered and fringed in gold with a cream band down its middle
    and a gold sun, its foot cut in a swallowtail; even from side to side. With half=5 (clothbanner)
    the cloth fills its block and the pole is two blocks; with half=10 (clothbanner_2) the cloth is
    two blocks wide, reaching out over the blocks beside the pole's (which stay free to walk
    through), and the pole three blocks."""
    m = Model("clothbanner_2" if half > 5 else "clothbanner")
    lo, hi = -half, half - 1
    top = 17 if half <= 5 else 27
    m.box(-2, 0, -2, 1, 1, 1, "STONE")                       # the foot
    m.box(-1, 2, -1, 0, top + 1, 0, "WOOD_DARK")             # the pole,
    for y in range(4, top, 8):
        m.box(-1, y, -1, 0, y, 0, "IRON_DARK")               # banded
    m.box(-1, top + 2, -1, 0, top + 2, 0, "GOLD_ORE")        # a gold knob
    m.box(lo, top, 1, hi, top, 1, "WOOD_DARK")               # the crossbar
    for x in (lo, hi):
        m.set(x, top, 1, "GOLD_ORE")
        m.box(x, top - 5, 2 if half <= 5 else 1, x, top - 1, 2 if half <= 5 else 1, "GOLD_ORE")   # tassels
        m.set(x, top - 5, 2 if half <= 5 else 1, "HONEY")
    x0, x1 = (lo + 1, hi - 1) if half > 5 else (lo, hi)
    bottom = 4
    mid = (x0 + x1) / 2
    band = max(1, (x1 - x0 + 1) // 6)
    for y in range(bottom, top):                             # the banner
        for x in range(x0, x1 + 1):
            d = abs(x - mid)
            if y <= bottom + 2 and d < (bottom + 3 - y) * (x1 - x0 + 1) / 8:
                continue                                     # its swallowtail
            edge = x in (x0, x1) or y == top - 1 or y == bottom
            col = "GOLD_ORE" if edge else ("CREAM" if d < band else "TERRACOTTA_DARK")
            m.set(x, y, 2, col)
    m.box(x0, top - 1, 2, x1, top - 1, 2, "GOLD_ORE")        # a fringe along the top
    cy = (bottom + top) // 2 + 1
    r = 2 if half <= 5 else 4
    for dy in range(-r, r + 1):                              # the sun, even about the pole
        w = r - abs(dy)
        m.box(-1 - w, cy + dy, 2, w, cy + dy, 2, "GOLD_ORE")
    for y in (cy - r - 2, cy + r + 2):
        m.box(-1, y, 2, 0, y, 2, "HONEY")                    # its rays
    for x in (-1 - r - 2, r + 2):
        m.set(x, cy, 2, "HONEY")
    m.set_pivot(0, 0, 0)
    return m


def clothbanner_2():
    return clothbanner(10)


def clothbanner_part(half, cloth):
    """The banner in two, to let the cloth swing in the wind while the pole stands: the pole with
    its foot, crossbar and tassels, or only the cloth (everything in front of the crossbar, z >= 2).
    Both keep the whole banner's pivot, so drawn with one matrix they make it up exactly. The
    cloth hangs from the crossbar's front lower edge: (0, 1.65, 0.15) blocks from the pivot for
    clothbanner, (0, 2.65, 0.15) for clothbanner_2."""
    whole = clothbanner(half)
    name = whole.name + ("_cloth" if cloth else "_pole")
    m = Model(name)
    for (x, y, z), col in whole.v.items():
        if (z >= 2) == cloth:
            m.v[(x, y, z)] = col
    m.set_pivot(0, 0, 0)
    return m


def clothbanner_pole():
    return clothbanner_part(5, False)


def clothbanner_cloth():
    return clothbanner_part(5, True)


def clothbanner_2_pole():
    return clothbanner_part(10, False)


def clothbanner_2_cloth():
    return clothbanner_part(10, True)


def stall():
    """The market stall, three blocks by three: a counter across the front (+z) with goods on it,
    a crate and a barrel of stock in the back corners, four tall posts and a striped awning at
    about three and a half blocks, so a villager stands well under it. Its other three sides are
    open; a side the player closes gets a stall_shelf, drawn turned to that side."""
    m = Model("stall")
    m.box(-4, 0, 16, 23, 8, 23, "WOOD")                      # the front counter
    for (x, y, z) in list(m.v):
        if x % 2 == 0 and z == 23:
            m.set(x, y, z, "WOOD_LIGHT")
    m.paint(-4, 0, 16, 23, 0, 23, "WOOD_DARK", where="WOOD")
    m.box(-5, 9, 15, 24, 9, 24, "WOOD_DARK")
    for (x0, fruit) in ((-3, "APPLE_RED"), (2, "ORANGE_FRUIT"), (7, "BERRY")):
        m.box(x0, 10, 17, x0 + 3, 11, 20, "STRAW_SHADE")
        m.paint(x0, 11, 17, x0 + 3, 11, 20, "STRAW")
        m.box(x0 + 1, 12, 18, x0 + 2, 12, 19, fruit)
    m.box(12, 10, 18, 15, 11, 20, "CRUST"); m.paint(12, 11, 18, 15, 11, 20, "HONEY_DARK")
    m.box(18, 10, 18, 19, 12, 19, "CLAY"); m.box(18, 13, 18, 19, 13, 19, "HONEY")
    m.box(-3, 0, -3, 1, 4, 1, "WOOD")                        # a crate in a back corner
    m.paint(-3, 4, -3, 1, 4, 1, "WOOD_LIGHT")
    m.box(18, 0, -3, 22, 6, 1, "WOOD_DARK"); m.paint(18, 2, -3, 22, 2, 1, "IRON_DARK"); m.paint(18, 5, -3, 22, 5, 1, "IRON_DARK")
    for (x, z) in ((-5, -5), (23, -5), (-5, 23), (23, 23)):  # tall posts
        m.box(x, 0, z, x + 1, 34, z + 1, "WOOD_DARK")
    for x in range(-5, 25):                                  # the awning, to the block's edges
        for z in range(-5, 25):
            y = 36 - max(0, z + 1) // 5
            m.set(x, y, z, "TERRACOTTA" if (x + 6) // 4 % 2 == 0 else "CREAM")
    for x in range(-5, 25):                                  # its scalloped front edge
        if x % 4 != 3:
            m.set(x, 30, 24, "TERRACOTTA" if (x + 6) // 4 % 2 == 0 else "CREAM")
    m.box(5, 27, 24, 13, 29, 24, "WOOD_LIGHT")               # a little sign with a coin
    m.box(8, 28, 24, 10, 28, 24, "GOLD_ORE")
    m.set_pivot(0, 0, 0)
    return m


def stall_shelf():
    """A shelf closing one side of the market stall, drawn for its +x side and turned about the
    stall's middle (one block from the anchor along x and z) to the -x or -z side: a low counter
    across the middle of the side, and on it a rack with a back board, two uprights and a
    plank, jars and a bolt of cloth below, baskets above. It keeps clear of the corners, where the
    posts, the crate and the barrel stand."""
    m = Model("stall_shelf")
    m.box(19, 0, 5, 23, 8, 14, "WOOD")                       # the low counter
    for z in range(5, 15, 2):
        m.box(23, 0, z, 23, 8, z, "WOOD_LIGHT")
    m.paint(19, 0, 5, 23, 0, 14, "WOOD_DARK")
    m.box(19, 9, 5, 23, 9, 14, "WOOD_DARK")
    m.box(19, 10, 5, 19, 20, 14, "WOOD")                     # the rack: a back board,
    for z in (5, 14):
        m.box(20, 10, z, 23, 20, z, "WOOD_DARK")             # two uprights
    m.box(20, 15, 6, 23, 15, 13, "WOOD_DARK")                # and a plank
    m.box(20, 21, 5, 23, 21, 14, "WOOD_DARK")
    m.box(21, 10, 6, 22, 12, 7, "CLAY"); m.box(21, 13, 6, 22, 13, 7, "HONEY")   # jars
    m.box(21, 10, 9, 22, 11, 10, "TERRACOTTA")
    m.box(20, 10, 12, 23, 11, 13, "SKY_DARK"); m.paint(20, 11, 12, 23, 11, 13, "SKY")   # a bolt of cloth
    for (z0, fruit) in ((6, "APPLE_RED"), (10, "ORANGE_FRUIT")):
        m.box(20, 16, z0, 23, 17, z0 + 3, "STRAW_SHADE")     # baskets above
        m.paint(20, 17, z0, 23, 17, z0 + 3, "STRAW")
        m.box(21, 18, z0 + 1, 22, 18, z0 + 2, fruit)
    m.set_pivot(0, 0, 0)
    return m


def forge():
    """The smith's forge, three blocks by three and four tall (along +x and +z from its anchor),
    after the Stonehearth forge: a square base of stone with rounded edges and a few big darker
    stones, the pit of coals sunk in its top (dark: the game lights it in glowing cubes while the
    smith works); two dark pillars at the back holding a hood of red tiles in four slopes over an
    iron band with two rivets in front, and two dark chimneys on top."""
    m = Model("forge")
    lo, hi = -3, 22
    m.box(lo, 0, lo, hi, 11, hi, "STONE")                    # the base
    for x in (lo, hi):
        for z in (lo, hi):
            m.clear(x, 0, z, x, 11, z)
    for (x0, y0) in ((2, 3), (12, 6), (7, 1), (16, 2)):      # a few big darker stones
        m.box(x0, y0, hi, x0 + 2, y0 + 1, hi, "STONE_DARK")
    for (z0, y0) in ((3, 2), (13, 5), (8, 7)):
        m.box(hi, y0, z0, hi, y0 + 1, z0 + 2, "STONE_DARK")
    m.paint(lo, 11, lo, hi, 11, hi, "STONE_LIGHT")           # its top edge
    m.paint(lo, 0, lo, hi, 0, hi, "STONE_DARK")
    for x in range(1, 19):                                   # the pit, sunk in the top
        for z in range(1, 19):
            m.clear(x, 9, z, x, 11, z)
            m.set(x, 8, z, "CHARCOAL")
    for (x, z) in ((5, 6), (9, 10), (12, 5), (7, 13), (14, 12), (10, 3)):
        m.box(x, 8, z, x + 1, 8, z + 1, "ASH")               # ash among the coals
    for x0 in (2, 14):                                       # two dark pillars at the back
        m.box(x0, 9, 1, x0 + 3, 23, 4, "CHARCOAL")
        m.box(x0 - 1, 22, 0, x0 + 4, 23, 5, "CHARCOAL")      # flaring under the hood
    m.box(-4, 24, -4, 23, 25, 23, "IRON_DARK")               # the iron band
    m.box(6, 24, 24, 7, 25, 24, "IRON_DARK"); m.box(12, 24, 24, 13, 25, 24, "IRON_DARK")   # rivets in front
    m.set(7, 25, 24, "IRON_LIGHT"); m.set(12, 25, 24, "IRON_LIGHT")
    for i in range(9):                                       # the hood: red tiles in four slopes
        a, b = -3 + i, 22 - i
        if a > b:
            break
        m.box(a, 26 + i, a, b, 26 + i, b, "TERRACOTTA_DARK" if i % 2 == 0 else "APPLE_RED_DARK")
    for x0 in (4, 12):                                       # two dark chimneys on top
        m.box(x0, 31, 7, x0 + 3, 39, 10, "CHARCOAL")
        m.box(x0, 39, 7, x0 + 3, 39, 10, "COAL_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def anvil():
    """The smith's anvil alone, after the Stonehearth anvil, built to take a hammering, in the
    game's iron: a broad heavy foot stepping in, a thick dark waist, the body flaring out under a
    big head three thick, its broad flat face worn bright inside a darker edge at a villager's
    navel, the heel stepping in underneath and a stout horn stepping down to a point; even from
    side to side."""
    m = Model("anvil")
    m.box(-4, 0, -3, 3, 0, 2, "IRON_DEEP")                   # the foot, broad and heavy
    m.box(-4, 1, -3, 3, 1, 2, "IRON_DARK")
    for x in (-4, 3):
        for z in (-3, 2):
            m.clear(x, 1, z, x, 1, z)
    m.box(-3, 2, -2, 2, 2, 1, "IRON_DARK")                   # stepping in
    m.box(-2, 3, -2, 1, 3, 1, "IRON_DEEP")                   # the waist, thick
    m.box(-3, 4, -2, 2, 4, 1, "IRON_DARK")                   # the body flaring out
    m.box(-5, 5, -3, 3, 7, 2, "IRON_DARK")                   # the head, three thick
    m.clear(-5, 5, -3, -5, 5, 2)                             # its heel stepping in underneath
    m.clear(3, 5, -3, 3, 5, 2)
    m.paint(-5, 7, -3, 3, 7, 2, "IRON")                      # its face: a darker edge
    m.paint(-4, 7, -2, 2, 7, 1, "IRON_LIGHT")                # round the bright worn middle
    m.box(4, 6, -2, 4, 7, 1, "IRON_DARK")                    # the horn, stout,
    m.paint(4, 7, -2, 4, 7, 1, "IRON")
    m.clear(4, 6, -2, 4, 6, -2); m.clear(4, 6, 1, 4, 6, 1)   # stepping down to its point
    m.set_pivot(0, 0, 0)
    return m


def masonbench():
    """The mason's bench, two blocks long like the carpenter's: a stone-topped bench with a
    block being cut and a few finished bricks."""
    m = Model("masonbench")
    for x in (-4, 12):
        for z in (-4, 2):
            m.box(x, 0, z, x + 1, 7, z + 1, "WOOD_DARK")
    m.box(-5, 8, -5, 14, 9, 4, "STONE")                     # a stone slab for a top
    m.bevel(only={"STONE"})
    m.box(-4, 2, -4, 13, 2, 3, "WOOD")                      # shelf
    m.box(-2, 3, -3, 5, 5, 1, "STONE_DARK")                 # a block waiting on the shelf
    m.box(8, 3, -2, 9, 3, 1, "STONE_LIGHT")                 # bricks
    m.box(11, 3, -2, 12, 3, 1, "STONE_LIGHT")
    m.set_pivot(0, 0, 0)
    return _within_block(m)




















def dummy():
    """A training dummy filling its block, nearly a villager tall: a cross of beams for a foot with
    straw piled at it, a post, a stuffed sack body tied with rope at the waist and the neck, a
    target painted on its chest, a crossbar of arms ending in straw fists and a plain sack head."""
    m = Model("dummy")
    m.box(-5, 0, -1, 4, 1, 0, "WOOD_DARK")                   # the foot, a cross of beams
    m.box(-1, 0, -5, 0, 1, 4, "WOOD_DARK")
    for (x, z) in ((-3, -3), (2, -3), (-3, 2), (2, 2)):
        m.box(x, 0, z, x + 1, 1, z + 1, "STRAW")             # straw piled at it
    m.box(-1, 2, -1, 0, 5, 0, "WOOD")                        # the post
    m.box(-3, 6, -2, 2, 13, 1, "SACK")                       # the stuffed body
    m.paint(-3, 6, -2, 2, 6, 1, "SACK_SHADE")
    m.box(-3, 9, -2, 2, 9, 1, "STRAP")                       # tied at the waist
    m.box(-2, 11, 2, 1, 12, 2, "WHITE"); m.box(-1, 10, 2, 0, 13, 2, "WHITE")   # a target on its chest
    m.box(-1, 11, 2, 0, 12, 2, "APPLE_RED")
    m.box(-5, 12, -1, 4, 13, 0, "WOOD")                      # the arms,
    for x in (-5, 4):
        m.box(x, 11, -1, x, 14, 0, "STRAW")                  # straw fists
    m.box(-2, 14, -1, 1, 14, 0, "STRAP")                     # tied at the neck
    m.box(-2, 15, -2, 1, 18, 1, "SACK")                      # the sack head
    m.paint(-2, 18, -2, 1, 18, 1, "SACK_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def apprenticebench():
    """A small bench to practise at, a block wide: four sturdy legs, a top of boards in two tones,
    and on it a little box half built, a few offcuts and a hammer."""
    m = Model("apprenticebench")
    for x in (-4, 2):
        for z in (-4, 2):
            m.box(x, 0, z, x + 1, 6, z + 1, "WOOD_DARK")
    m.box(-3, 2, -4, 2, 2, -3, "WOOD_DARK"); m.box(-3, 2, 2, 2, 2, 3, "WOOD_DARK")
    m.box(-5, 7, -5, 4, 8, 4, "WOOD")
    for x in range(-5, 5):
        if (x // 3) % 2 == 0:
            m.paint(x, 7, -5, x, 8, 4, "WOOD_LIGHT")
    m.paint(-5, 7, -5, 4, 7, 4, "WOOD_DARK")
    _round_edges(m, -5, 7, -5, 4, 8, 4)
    m.box(-3, 9, -3, 0, 11, 0, "WOOD_LIGHT")                # a little box, half built
    m.clear(-2, 10, -2, -1, 11, -1)
    m.box(-3, 9, -3, 0, 9, 0, "WOOD")
    m.box(1, 9, -3, 3, 9, -2, "WOOD")                       # offcuts
    m.box(1, 9, 1, 3, 9, 1, "WOOD_DARK")                    # a hammer: its handle
    m.box(1, 9, 2, 2, 10, 3, "IRON")                        # and head
    m.set_pivot(0, 0, 0)
    return m


def hearth_pit(m, x0, z0):
    """A campfire in a square pit, two blocks by two from (x0, z0): one low wall of plain stone
    all round with a pale coping and its corners cut, a bed of ash and embers, and logs stacked
    crosswise like a little cabin. No flames: the game draws the fire in glowing cubes over it
    (CubeFx.Fire)."""
    x1, z1 = x0 + 17, z0 + 17
    for x in range(x0, x1 + 1):
        for z in range(z0, z1 + 1):
            if min(x - x0, x1 - x) + min(z - z0, z1 - z) < 2:
                continue
            wall = min(x - x0, x1 - x, z - z0, z1 - z) < 3
            if wall:
                m.box(x, 0, z, x, 3, z, "STONE")
                m.set(x, 3, z, "STONE_LIGHT")
                m.set(x, 0, z, "STONE_DARK")
    cx, cz = x0 + 9, z0 + 9
    e = 6
    for x in range(cx - e - 1, cx + e + 1):
        for z in range(cz - e - 1, cz + e + 1):
            d = ((x + 0.5 - cx) ** 2 + (z + 0.5 - cz) ** 2) ** 0.5
            if d <= e and (x, 0, z) not in m.v:
                m.set(x, 0, z, "FLAME_3" if d < e * 0.45 else "ASH" if d > e * 0.8 else "CHARCOAL")
    a0, a1 = cx - 4, cx + 3                                  # the cabin of logs
    for layer in range(3):
        y = 1 + layer * 2
        if layer % 2 == 0:
            for z in (a0, a1 - 1):
                m.box(a0 - 1, y, z, a1, y + 1, z + 1, "BARK")
                m.paint(a0 - 1, y + 1, z, a1, y + 1, z + 1, "BARK_LIGHT")
        else:
            for x in (a0, a1 - 1):
                m.box(x, y, a0 - 1, x + 1, y + 1, a1, "BARK_DARK")
                m.paint(x, y + 1, a0 - 1, x + 1, y + 1, a1, "BARK")


# EXTRA-10: a fogueira da vila em níveis. O primeiro é props/campfire (world.py). Todos têm o meio
# no pivô e cabem em 3 x 3 blocos com folga (27 voxels), para quem trabalha ao lado não encostar.
# O fogo nunca entra no modelo: o jogo o desenha em cubinhos por cima (Ambience.DrawCampfire).

def _slab(m, color, x, y, z, w, h, d, cut=0):
    """Um bloco com o meio em (x, z), os cantos cortados em `cut` passos (o Shape.b dos estudos)."""
    for a in range(w):
        for t in range(d):
            if min(a, w - 1 - a) + min(t, d - 1 - t) < cut:
                continue
            m.box(x + a - w // 2, y, z + t - d // 2, x + a - w // 2, y + h - 1, z + t - d // 2, color)


def _ember_logs(m, y, reach=13):
    """As brasas e a lenha cruzada da fogueira A aprovada."""
    for x in (-4, 0, 4):
        _slab(m, "APPLE_RED", x, y, 0, 3, 1, 8, 1)
    for s in (-1, 1):
        _slab(m, "BARK_DARK", s * 3, y, 0, 3, 3, reach)
        _slab(m, "CRUST", s * 3, y, reach // 2, 3, 3, 1)
        _slab(m, "STRAP", 0, y + 2, s * 3, reach, 3, 3)
        _slab(m, "CRUST_DARK", -(reach // 2), y + 2, s * 3, 1, 3, 3)
        _slab(m, "CRUST_DARK", reach // 2, y + 2, s * 3, 1, 3, 3)


def fire_stone():
    """Nível 2, Fogueira de pedra: a fogueira A aprovada (lote 13, 2a rodada, pedras baixas), de
    Captures/Arte/Modelos-Astra, preview_lote13_v2.hearth(0), sem as chamas."""
    m = Model("fire_stone")
    _slab(m, "SLATE", 0, 0, 0, 19, 1, 19, 5)
    _slab(m, "COAL", 0, 1, 0, 16, 2, 16, 5)
    ring = [(0, 8), (5, 7), (8, 4), (8, -1), (7, -6), (3, -8), (-2, -8), (-6, -7), (-8, -3), (-8, 2), (-6, 6), (-3, 8)]
    for j, (x, z) in enumerate(ring):
        h = 3 + j % 2
        _slab(m, "IRON_DARK", x, 0, z, 5, h, 5, 1)
        _slab(m, "STONE_SOFT_LIGHT", x, h - 1, z, 5, 1, 5, 1)
    _ember_logs(m, 3)
    m.set_pivot(0, 0, 0)
    return m


def fire_square():
    """Nível 3, Lareira da praça (provisório): um degrau largo de pedra, a mureta de tijolo com a
    borda clara e quatro pilares baixos de cabeça de bronze."""
    m = Model("fire_square")
    _slab(m, "STONE_DARK", 0, 0, 0, 27, 2, 27, 3)
    _slab(m, "STONE", 0, 1, 0, 25, 1, 25, 3)
    _slab(m, "TERRACOTTA_DARK", 0, 2, 0, 21, 4, 21, 2)       # a mureta de tijolo
    for y in (3, 5):                                         # fiadas largas de dois tons
        for x, z, w, d in ((0, 10, 17, 1), (0, -10, 17, 1), (10, 0, 1, 17), (-10, 0, 1, 17)):
            _slab(m, "CLAY_DARK", x, y, z, w, 1, d)
    _slab(m, "STONE_LIGHT", 0, 6, 0, 21, 1, 21, 2)
    m.clear(-7, 4, -7, 7, 6, 7)                              # o vão do fogo
    _slab(m, "COAL", 0, 3, 0, 15, 1, 15)
    for sx in (-1, 1):
        for sz in (-1, 1):
            _slab(m, "STONE", sx * 9, 2, sz * 9, 5, 7, 5)    # os pilares
            _slab(m, "BRONZE_DARK", sx * 9, 9, sz * 9, 5, 1, 5)
            _slab(m, "BRONZE", sx * 9, 10, sz * 9, 3, 2, 3)
    _ember_logs(m, 4, 11)
    m.set_pivot(0, 0, 0)
    return m


def fire_capital():
    """Nível 4, Chama da capital (provisório): dois degraus de pedra clara, um pedestal com faixa
    de ouro, a bacia de bronze com as brasas e um cristal em cada canto."""
    m = Model("fire_capital")
    _slab(m, "STONE", 0, 0, 0, 27, 2, 27, 3)
    _slab(m, "STONE_LIGHT", 0, 2, 0, 21, 2, 21, 2)
    _slab(m, "STONE", 0, 4, 0, 9, 7, 9, 1)                   # o pedestal
    _slab(m, "GOLD_ORE", 0, 6, 0, 11, 2, 11, 1)
    _slab(m, "BRONZE_DARK", 0, 11, 0, 13, 2, 13, 2)          # a bacia abre em degraus
    _slab(m, "BRONZE", 0, 13, 0, 17, 3, 17, 3)
    _slab(m, "GOLD_ORE", 0, 15, 0, 17, 1, 17, 3)
    m.clear(-5, 15, -5, 5, 15, 5)
    _slab(m, "COAL", 0, 14, 0, 11, 1, 11, 2)
    _slab(m, "APPLE_RED_DARK", 0, 15, 0, 9, 1, 9, 2)         # as brasas
    _slab(m, "APPLE_RED", 0, 15, 0, 5, 1, 5, 1)
    for sx in (-1, 1):
        for sz in (-1, 1):
            _slab(m, "BRONZE_DARK", sx * 9, 2, sz * 9, 5, 2, 5)
            _slab(m, "WATER_LIGHT", sx * 9, 4, sz * 9, 3, 5, 3)
            _slab(m, "SKY", sx * 9, 4, sz * 9, 3, 2, 3)
            _slab(m, "WATER_LIGHT", sx * 9, 9, sz * 9, 1, 2, 1)
    m.set_pivot(0, 0, 0)
    return m


def antlertrophy():
    """A galhada branca num escudo de madeira (provisório), 2 x 2 blocos na parede (atrás, no -z):
    o escudo de tábuas com moldura escura e os dois galhos abrindo para os lados e para cima."""
    m = Model("antlertrophy")
    m.box(-1, 3, -5, 10, 13, -5, "WOOD_DEEP")                # a moldura
    m.box(0, 2, -5, 9, 2, -5, "WOOD_DEEP"); m.box(2, 1, -5, 7, 1, -5, "WOOD_DEEP")
    m.box(0, 4, -4, 9, 12, -4, "WOOD"); m.box(1, 3, -4, 8, 3, -4, "WOOD")
    m.box(3, 2, -4, 6, 2, -4, "WOOD")
    m.paint(3, 2, -4, 6, 12, -4, "WOOD_LIGHT")               # a tábua do meio
    m.box(2, 7, -3, 7, 10, -2, "FUR_CREAM")                  # a base dos galhos
    m.box(3, 8, -1, 6, 9, -1, "WHITE_SHADE")
    def both(x0, y0, z0, x1, y1, z1, color):
        m.box(x0, y0, z0, x1, y1, z1, color)
        m.box(9 - x1, y0, z0, 9 - x0, y1, z1, color)
    both(8, 9, -3, 11, 10, -2, "WHITE_SHADE")                # o galho sai para o lado,
    both(11, 10, -3, 12, 17, -2, "WHITE")                    # sobe
    both(13, 13, -3, 14, 14, -2, "WHITE")                    # e abre em pontas largas
    both(13, 15, -3, 14, 18, -2, "WHITE")
    both(9, 13, -3, 10, 14, -2, "WHITE")
    both(9, 15, -3, 10, 19, -2, "WHITE")
    both(8, 11, -2, 9, 12, 0, "WHITE_SHADE")                 # a ponta que vem para a frente
    m.set_pivot(0, 0, 0)
    return m


def crate():
    """A slatted crate with a loose lid, a little smaller than a chest."""
    m = Model("crate")
    _crate(m, -4, 4, -4, 4, 6)
    m.box(-3, 1, -3, 3, 4, 3, "STRAW")                      # straw inside
    m.box(-4, 7, -4, 4, 7, 1, "WOOD_LIGHT")                 # the lid, pushed back
    m.paint(-4, 7, -1, 4, 7, -1, "WOOD_DARK")
    m.set_pivot(0, 0, 0)
    return _within_block(m)


def _chair_frame(name):
    """The heavy chair's frame, its seat at a villager's hip: square legs braced low, a seat of
    boards, back posts ending in turned knobs, a plain back board under a dark top rail."""
    m = Model(name)
    for x in (-4, 3):
        for z in (-4, 2):
            m.box(x, 0, z, x + 1, 5, z + 1, "WOOD_DARK")      # legs
    m.box(-3, 2, -4, 2, 2, -4, "WOOD_DARK"); m.box(-3, 2, 3, 2, 2, 3, "WOOD_DARK")   # braced low
    m.box(-4, 2, -3, -4, 2, 1, "WOOD_DARK"); m.box(4, 2, -3, 4, 2, 1, "WOOD_DARK")
    m.box(-4, 6, -4, 4, 7, 3, "WOOD")                        # the seat
    m.planks(-4, 6, -4, 4, 7, 3, along="z", width=3, tones=("WOOD", "WOOD_LIGHT"), edge=None)
    for x in (-4, 3):                                        # back posts,
        m.box(x, 8, -4, x + 1, 16, -3, "WOOD_DARK")
        m.box(x, 17, -4, x + 1, 17, -3, "WOOD")              # ending in turned knobs
        m.box(x, 18, -4, x + 1, 18, -3, "WOOD_LIGHT")
    m.box(-2, 9, -4, 2, 15, -4, "WOOD")                      # the back board
    m.box(-2, 16, -4, 2, 16, -4, "WOOD_DARK")                # the top rail
    return m


def chair():
    """The plain chair (the first of three): the frame alone, boards and posts."""
    m = _chair_frame("chair")
    m.set_pivot(0, 0, 0)
    return m


def chair_fur():
    """The better chair (chair_2): a sheepskin thrown over its seat and down its front."""
    m = _chair_frame("chair_2")
    m.box(-3, 8, -3, 3, 8, 3, "FUR_CREAM")
    m.box(-3, 6, 4, 3, 8, 4, "FUR_CREAM")
    m.paint(-3, 6, 4, 3, 6, 4, "FUR_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def chair_fine():
    """The finest chair (chair_3): the sheepskin on the seat and a padded back, a cushion in the accent
    colour buttoned to the back board, under a taller crest stepping up between the knobs."""
    m = _chair_frame("chair_3")
    m.box(-3, 8, -3, 3, 8, 3, "FUR_CREAM")
    m.box(-3, 6, 4, 3, 8, 4, "FUR_CREAM")
    m.paint(-3, 6, 4, 3, 6, 4, "FUR_LIGHT")
    m.box(-2, 9, -3, 2, 15, -3, "CLOTH")                     # the padded back
    m.paint(-2, 9, -3, 2, 9, -3, "CLOTH_SHADE")
    for (x, y) in ((-1, 11), (1, 11), (-1, 13), (1, 13)):
        m.set(x, y, -3, "CLOTH_SHADE")                       # its buttons
    m.box(-2, 17, -4, 2, 17, -4, "WOOD_DARK")                # a crest stepping up
    m.box(-1, 18, -4, 1, 18, -4, "WOOD")
    m.set_pivot(0, 0, 0)
    return m


# A window is placed at the centre of its lower left block (as it faces out, +z); its opening
# x -5..(10w-6), y -5..(10h-6); the wall's thickness z -5..4; the row outside (z 5..14) is where a
# two-by-two window's shutters swing open. Its frame stands proud of the wall all round.


def window_frame(w=2, h=2):
    """The window's frame, of a piece with the plain door, laid on both faces of the wall round the
    opening (never through the wall beside it): a post each side, a square capital at each top
    corner with a square sunk in its face, the beam between them flush with the posts, a deep sill
    below, and a cross of wood in the opening."""
    m = Model("window_frame" + ("" if (w, h) == (2, 2) else f"_{w}x{h}"))
    x1, y1 = 10 * w - 6, 10 * h - 6                          # the opening's far edges
    for (f0, f1, cap0, cap1, sill0, sill1, face) in ((5, 6, 5, 7, 5, 9, 7), (-7, -6, -8, -6, -7, -6, -8)):
        for (p0, p1, c0, c1) in ((-9, -6, -10, -5), (x1 + 1, x1 + 4, x1, x1 + 5)):
            m.box(p0, -5, f0, p1, y1, f1, "WOOD_DARK")        # a post each side, on the face
            m.box(c0, y1 + 1, cap0, c1, y1 + 6, cap1, "WOOD")  # a square capital at each top corner
            for x in range(c0 + 2, c1 - 1):
                for y in range(y1 + 3, y1 + 5):
                    m.set(x, y, face, "WOOD_DARK")            # a square sunk in its face
        m.box(-4, y1 + 1, f0, x1 - 1, y1 + 6, f1, "WOOD_DARK")  # the beam
        m.paint(-4, y1 + 6, f0, x1 - 1, y1 + 6, f1, "WOOD")
        m.box(-10, -8, sill0, x1 + 5, -6, sill1, "WOOD")      # the sill
        m.paint(-10, -6, sill0, x1 + 5, -6, sill1, "WOOD_LIGHT")
    for z in (-6, -5, 5):
        pass
    m.box(-5, -5, -5, x1, -5, 4, "WOOD")                     # the opening's own sill, in the wall
    mx, my = (x1 - 5) // 2, (y1 - 5) // 2                    # a cross of wood in the opening
    m.box(mx, -4, 0, mx + 1, y1, 0, "WOOD_DARK")
    if h > 1:
        m.box(-5, my, 0, x1, my + 1, 0, "WOOD_DARK")
    m.set_pivot(0, 0, 0)
    return m


def styled_window(stone):
    from voxlib import INDEX
    m = window_frame()
    m.name = "window_stone" if stone else "window_lattice"
    m.clear(-5, -4, 0, 14, 14, 0)
    if stone:
        colors = {INDEX["WOOD_DARK"]: INDEX["STONE_DARK"], INDEX["WOOD"]: INDEX["STONE"], INDEX["WOOD_LIGHT"]: INDEX["STONE_LIGHT"]}
        for pos, col in m.v.items():
            m.v[pos] = colors.get(col, col)
        for x in (0, 8):
            m.box(x, -4, 0, x + 1, 14, 0, "STONE")
        m.box(-5, 9, 0, 14, 10, 0, "STONE_LIGHT")
    else:
        for x in range(-5, 15):
            for y in range(-4, 15):
                if (x+y) % 8 == 0 or (x-y) % 8 == 0:
                    m.set(x, y, 0, "WOOD")
    return m


def window_shutter(side, w=2, h=2):
    """A shutter of dark upright boards, from its hinge (the pivot) across half the opening (+x for
    the left, side -1; -x for the right), the opening's whole height; black iron straps painted
    across its face (flush, so it folds back clear of everything)."""
    half = 5 * w
    y1 = 10 * h - 6
    m = Model("window_shutter_" + ("left" if side < 0 else "right") + ("" if (w, h) == (2, 2) else f"_{w}x{h}"))
    d = 1 if side < 0 else -1
    for i in range(half):
        m.box(i * d, -5, 0, i * d, y1, 0, "WOOD_DEEP" if i % 5 == 4 else "WOOD_DARK")
    for y0 in ((-2, y1 - 4) if h > 1 else (-3, y1 - 3)):
        for i in range(0, half - 1):
            for y in (y0, y0 + 1):
                m.set(i * d, y, 0, "CHARCOAL")
        m.set(3 * d, y0, 0, "COAL_LIGHT")
        if half > 6:
            m.set(6 * d, y0, 0, "COAL_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def window_small():
    """A small fixed window a block across, plain: a frame of dark wood round the opening, proud of
    the wall on both faces, a sill below, and a cross of wood in the opening; it does not open."""
    m = Model("window_small")
    m.box(-7, -5, -6, -6, 5, 5, "WOOD_DARK"); m.box(5, -5, -6, 6, 5, 5, "WOOD_DARK")   # the sides
    m.box(-7, 5, -6, 6, 6, 5, "WOOD_DARK")                   # the top
    m.paint(-7, 6, -6, 6, 6, 5, "WOOD")
    m.box(-8, -7, -6, 7, -6, 7, "WOOD")                      # the sill
    m.paint(-8, -6, -6, 7, -6, 7, "WOOD_LIGHT")
    m.box(-1, -5, 2, 0, 4, 3, "WOOD_DARK")                   # the cross, near the outer face
    m.box(-5, -1, 2, 4, 0, 3, "WOOD_DARK")
    m.set_pivot(0, 0, 0)
    return m


# A door, three blocks wide and four tall, after Stonehearth's: placed at the centre of its middle,
# lowest block, the wall's thickness z -5..4 (+z outside); its blocks x -15..14, y -5..34. The
# opening fills the middle block and most of the two beside it, three and a half blocks high (a cook's
# hat goes under); in each block beside it a jamb: a slim post through the wall and, on both faces,
# its broader face, foot and a big square capital, standing proud of the wall. A door two blocks along
# from another shares the block of its jamb: the two make one great door five blocks wide (the jambs
# between them go, the beam runs on, a single leaf each, hinged on the outer side). Villagers tuck
# their hands in as they go through.
DOOR_TOP, DOOR_CAP0, DOOR_CAP1 = 30, 31, 34


def door_jamb(side):
    """A jamb in the block beside the opening (side -1 left, 1 right): a slim dark post through the
    wall; on the outside face a broader post standing proud, its lighter foot and collar; on the
    inside face a slim one (clear of the leaf as it opens); over both, a big square capital at the
    door's top corner, a square sunk in its faces."""
    m = Model("door_jamb_" + ("left" if side < 0 else "right"))
    mx = lambda x: x if side < 0 else -1 - x
    def box(x0, y0, z0, x1, y1, z1, col):
        a, b = sorted((mx(x0), mx(x1)))
        m.box(a, y0, z0, b, y1, z1, col)
    box(-15, -5, -5, -14, DOOR_TOP, 4, "WOOD_DARK")           # the post through the wall
    box(-15, -5, 5, -12, DOOR_TOP, 6, "WOOD_DARK")            # its face outside, broad
    box(-15, -5, -7, -14, DOOR_TOP, -6, "WOOD_DARK")          # and inside, slim
    box(-15, -5, 5, -12, -3, 7, "WOOD"); box(-15, -5, -8, -14, -3, -6, "WOOD")    # the feet
    box(-15, DOOR_TOP - 1, 5, -12, DOOR_TOP, 7, "WOOD")       # the collars
    box(-15, DOOR_TOP - 1, -8, -14, DOOR_TOP, -6, "WOOD")
    box(-15, DOOR_CAP0, -9, -11, DOOR_CAP1, 8, "WOOD")        # the capital over both,
    for z, behind in ((8, 7), (-9, -8)):                      # a square sunk in its faces
        for x in range(-14, -11):
            for y in range(DOOR_CAP0 + 1, DOOR_CAP1):
                a = mx(x)
                m.clear(a, y, z, a, y, z)
                m.set(a, y, behind, "WOOD_DARK")
    m.set_pivot(0, 0, 0)
    return m


def door_beam(joined_left=False, joined_right=False):
    """The beam across the top between the capitals, set back a little from them, as tall as they
    are; run on to the block's edge on a side where the door joins the one beside it (the left
    door of the two draws it over the shared block)."""
    m = Model("door_beam" + ("_l" if joined_left else "") + ("_r" if joined_right else ""))
    x0 = -5 if joined_left else -10
    x1 = 14 if joined_right else 9
    m.box(x0, DOOR_CAP0, -6, x1, DOOR_CAP1, 5, "WOOD_DARK")
    m.paint(x0, DOOR_CAP1, -6, x1, DOOR_CAP1, 5, "WOOD")
    m.set_pivot(0, 0, 0)
    return m


def door_leaf(side=-1, wide=False):
    """A heavy leaf of dark upright boards, two thick, from its hinge (the pivot, at x 0) to its free
    edge (+x when hinged on the left, side -1; -x on the right): thirteen voxels, two to a door
    (door_leaf, door_leaf_r), or twenty-three, one to each door of a great door (door_leaf_wide,
    door_leaf_wide_r). Broad black iron straps across its outside, two big bolts in each, a ring to
    pull by its free edge; all flush but the ring, so it folds back clear of a passer-by."""
    width = 23 if wide else 13
    m = Model("door_leaf" + ("_wide" if wide else "") + ("" if side < 0 else "_r"))
    d = 1 if side < 0 else -1
    for i in range(width):
        m.box(i * d, -5, -1, i * d, DOOR_TOP, 0, "WOOD_DEEP" if i % 5 == 4 else "WOOD_DARK")   # boards
    for y0 in (2, 20):                                        # two broad iron straps
        for i in range(0, width - 2):
            for y in range(y0, y0 + 4):
                m.set(i * d, y, 0, "CHARCOAL")
        for i in (2, width - 6):                              # two big bolts in each
            for (dx, dy) in ((0, 1), (1, 1), (0, 2), (1, 2)):
                m.set((i + dx) * d, y0 + dy, 0, "COAL_LIGHT")
    rx = (width - 3) * d                                      # a ring to pull, outside
    for (x, y) in ((rx, 12), (rx, 15), (rx - d, 13), (rx - d, 14), (rx + d, 13), (rx + d, 14)):
        m.set(x, y, 1, "CHARCOAL")
    m.set_pivot(0, 0, 0)
    return m


def door_jamb_styled(side, style):
    """A jamb of the medieval door (a slim post through the wall, its broad face outside with its
    outer edge chamfered and a bracket under the head at the inside corner) or of the stone door
    (quoins long and short in turn on the faces, on a plinth): door_jamb_{style}_left/right. Slim
    inside, like the plain door's, so the leaves fold back clear."""
    m = Model("door_jamb_" + style + "_" + ("left" if side < 0 else "right"))
    mx = lambda x: x if side < 0 else -1 - x
    def box(x0, y0, z0, x1, y1, z1, col):
        a, b = sorted((mx(x0), mx(x1)))
        m.box(a, y0, z0, b, y1, z1, col)
    def clear(x, y, z):
        a = mx(x)
        m.clear(a, y, z, a, y, z)
    if style == "medieval":
        box(-15, -5, -5, -14, DOOR_TOP, 4, "WOOD_DARK")
        box(-15, -5, 5, -12, DOOR_TOP, 6, "WOOD_DARK"); box(-15, -5, -7, -14, DOOR_TOP, -6, "WOOD_DARK")
        box(-15, -5, 5, -12, -3, 7, "WOOD"); box(-15, -5, -8, -14, -3, -6, "WOOD")
        for y in range(-1, DOOR_TOP - 2):
            clear(-15, y, 6)
        for (y, w) in ((DOOR_TOP, 4), (DOOR_TOP - 1, 3), (DOOR_TOP - 2, 3), (DOOR_TOP - 3, 2), (DOOR_TOP - 4, 2), (DOOR_TOP - 5, 1)):
            box(-11, y, 5, -12 + w, y, 6, "WOOD")
    else:
        for y in range(-5, DOOR_TOP + 1):
            course = (y + 5) // 4
            tone = "STONE_SOFT_DARK" if course % 3 == 1 else "STONE"
            box(-15, y, -5, -14, y, 4, tone)
            box(-15, y, 5, -12 if course % 2 == 0 else -13, y, 6, tone)
            box(-15, y, -7, -14, y, -6, tone)
        box(-15, -5, 5, -12, -4, 7, "STONE_DARK"); box(-15, -5, -8, -14, -4, -6, "STONE_DARK")
    m.set_pivot(0, 0, 0)
    return m


def door_head_styled(style, joined_left=False, joined_right=False):
    """The head over the medieval door (a moulded beam the whole width resting on the posts) or the
    stone door (a flat arch of stones with a keystone over the leaf): door_head_{style}[_l][_r], run
    on where the door joins the one beside it."""
    m = Model("door_head_" + style + ("_l" if joined_left else "") + ("_r" if joined_right else ""))
    x0, x1 = (-5 if joined_left else -15), 14
    if style == "medieval":
        m.box(x0, DOOR_TOP + 1, -8, x1, DOOR_TOP + 4, 7, "WOOD_DARK")
        m.paint(x0, DOOR_TOP + 4, -8, x1, DOOR_TOP + 4, 7, "WOOD")
        for z, behind in ((7, 6), (-8, -7)):
            for x in range(x0, x1 + 1):
                m.clear(x, DOOR_TOP + 2, z, x, DOOR_TOP + 2, z)
                m.set(x, DOOR_TOP + 2, behind, "WOOD_DEEP")
        if not joined_left:
            m.box(x0, DOOR_TOP + 1, -8, x0, DOOR_TOP + 4, 7, "WOOD")
        if not joined_right:
            m.box(x1, DOOR_TOP + 1, -8, x1, DOOR_TOP + 4, 7, "WOOD")
    else:
        m.box(x0, DOOR_TOP + 1, -8, x1, DOOR_TOP + 4, 7, "STONE")
        for x in range(x0, x1 + 1):
            tone = "STONE_SOFT_DARK" if ((x + 15) // 4) % 2 else "STONE"
            m.box(x, DOOR_TOP + 1, -8, x, DOOR_TOP + 4, -8, tone)
            m.box(x, DOOR_TOP + 1, 7, x, DOOR_TOP + 4, 7, tone)
        m.paint(x0, DOOR_TOP + 4, -8, x1, DOOR_TOP + 4, 7, "STONE_LIGHT")
        m.box(-2, DOOR_TOP + 1, -9, 1, DOOR_TOP + 4, 8, "STONE_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def _styled_doors():
    out = []
    for style in ("medieval", "stone"):
        out += [lambda s=style: door_jamb_styled(-1, s), lambda s=style: door_jamb_styled(1, s)]
        for jl in (False, True):
            for jr in (False, True):
                out.append(lambda s=style, a=jl, b=jr: door_head_styled(s, a, b))
    return out


def smelter():
    """The smelter, two blocks by two and three tall, a bloomery of stone: a broad base, a body
    stepping in as it rises to a short chimney with a lip, iron bands round it; its mouth low in
    front (+z), an arch with dark coals inside (the fire comes in glowing cubes when it is worked);
    a leather bellows on its side on a wooden frame, and a heap of ore and a heap of coal by it."""
    m = Model("smelter")
    m.box(-4, 0, -4, 13, 1, 13, "STONE_DARK")                # the base
    for (y0, y1, lo, hi) in ((2, 9, -3, 12), (10, 15, -2, 11), (16, 19, 0, 9), (20, 22, 1, 8)):
        m.box(lo, y0, lo, hi, y1, hi, "STONE")               # the body, stepping in
        m.paint(lo, y1, lo, hi, y1, hi, "STONE_LIGHT")       # each step's ledge
    m.box(2, 23, 2, 7, 27, 7, "STONE_DARK")                  # the chimney
    m.box(1, 28, 1, 8, 28, 8, "STONE")                       # its lip
    m.clear(3, 23, 3, 6, 28, 6)
    m.box(3, 22, 3, 6, 22, 6, "CHARCOAL")
    for y in (5, 12):
        lo, hi = (-3, 12) if y < 10 else (-2, 11)
        for x in range(lo, hi + 1):
            for z in range(lo, hi + 1):
                if x in (lo, hi) or z in (lo, hi):
                    m.set(x, y, z, "IRON_DARK")              # iron bands round it
    for x in range(2, 8):                                    # the mouth, an arch low in front
        for y in range(2, 8):
            if y <= 5 or 3 <= x <= 6 and y <= 6 or 4 <= x <= 5:
                m.clear(x, y, 10, x, y, 12)
    m.box(2, 2, 9, 7, 7, 9, "CHARCOAL")
    m.box(3, 2, 10, 6, 2, 11, "COAL_LIGHT")
    for x in (1, 8):
        m.box(x, 2, 12, x, 7, 12, "STONE_LIGHT")             # the arch's stones
    m.box(2, 8, 12, 7, 8, 12, "STONE_LIGHT")
    m.box(13, 0, 2, 14, 3, 7, "WOOD_DARK")                   # the bellows' frame on its side
    m.box(13, 4, 2, 14, 6, 6, "LEATHER")                     # the bellows
    m.box(13, 7, 3, 14, 7, 5, "WOOD")
    m.box(12, 5, 4, 12, 5, 4, "IRON_DARK")                   # its nozzle into the wall
    m.box(-5, 0, 9, -3, 1, 13, "IRON_ORE")                   # a heap of ore
    m.box(-5, 2, 10, -4, 2, 12, "IRON_ORE_DARK")
    m.box(9, 0, 13, 13, 1, 14, "COAL")                       # and one of coal
    m.box(10, 2, 13, 12, 2, 14, "COAL_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def _oval(m, x, z, along_x, flat, y=0):
    """A big oval link five long and three across with a slot, lying flat or standing on edge."""
    for a in range(5):
        for b in range(3):
            if 1 <= a <= 3 and b == 1:
                continue
            if a in (0, 4) and b in (0, 2):
                continue
            lit = 1 <= a <= 3 and b == (0 if flat else 2)
            col = "IRON" if lit else "IRON_DARK"
            if flat:
                p = (x + a, y, z - 1 + b) if along_x else (x - 1 + b, y, z + a)
            else:
                p = (x + a, y + b, z) if along_x else (x, y + b, z + a)
            m.set(*p, col)


def chain():
    """A length of iron chain doubled back on itself on the ground: two runs of big oval links,
    flat and on edge in turn, joined at one end by a link turning the corner."""
    m = Model("chain")
    for i in range(3):
        _oval(m, -7 + i * 4, -3, True, i % 2 == 0)
        _oval(m, -7 + i * 4, 3, True, i % 2 == 1)
    _oval(m, 5, -4, False, False)
    _oval(m, 5, 0, False, True)
    m.set_pivot(0, 0, 0)
    return m


ITEMS = [log, stone, grain, flour, bread, berries, apple, orange, coal, copperore, ironore, goldore, wheelbarrow, stew, applepie,
         axe_item, pickaxe_item, hoe_item, saw_item, ladle_item, herbs_item, herbaltea_item, clay_item,
         ironbar, copperbar, ironpickaxe, ironaxe, sword, stonebrick, hammer, chisel, tinore, silverore, bronzebar, darkstone, sandstone, mushroom_item, lantern_item, carrot_item, turnip_item, corn_item, pumpkin_item, flax_item, dye_item, sapling_item, fishingrod_item, fish_item, roastfish_item, honey_item, wax_item, candle_item, crook_item, wool_item, meat_item, snare_item, bow_item, shield_item, bandage_item, helmet_item, vest_item, trophy_item, compass_item,
         claybrick_item, vase_item, pot_item, cloth_item, spindle_item, spatula_item, smoker_item, chain, lute_item, sling_item, militiaspear_item]
def ballista():
    """A ballista, two blocks by two and two tall: a low timber frame, a post with a swivel, and on
    it a great crossbow aimed along +z: its stock, two thick bow arms, the cord and a loaded bolt."""
    m = Model("ballista")
    for x in (-4, 12):
        m.box(x, 0, -4, x + 1, 2, 13, "WOOD_DARK")            # the frame's sides
    for z in (-4, 12):
        m.box(-3, 0, z, 11, 2, z + 1, "WOOD_DARK")            # its ends
    m.box(-2, 1, -2, 11, 1, 11, "WOOD")                       # the floor of boards
    m.box(3, 2, 3, 6, 8, 6, "WOOD_DEEP")                      # the post
    m.box(2, 8, 2, 7, 9, 7, "IRON_DARK")                      # the swivel
    m.box(3, 10, -4, 6, 11, 13, "WOOD")                       # the stock, along +z
    m.box(4, 12, -2, 5, 12, 13, "WOOD_DARK")                  # its groove
    m.box(-4, 10, 10, 13, 12, 11, "WOOD_DARK")                # the bow arms
    m.box(-4, 13, 10, -3, 14, 11, "WOOD_DARK")
    m.box(12, 13, 10, 13, 14, 11, "WOOD_DARK")
    m.box(-3, 12, 3, -3, 12, 9, "IRON_LIGHT")                 # the cord drawn back
    m.box(12, 12, 3, 12, 12, 9, "IRON_LIGHT")
    m.box(-2, 12, 3, 11, 12, 3, "IRON_LIGHT")
    m.box(4, 13, 0, 5, 13, 15, "WOOD_LIGHT")                  # the bolt
    m.box(4, 13, 15, 5, 14, 16, "IRON")                       # its iron head
    m.box(2, 10, -4, 7, 11, -3, "IRON_DARK")                  # the winch
    m.set_pivot(0, 0, 0)
    return m


def catapult():
    """A catapult, two blocks by two and two tall: a frame on four wheels, two uprights with the
    axle across them, the throwing arm leaning back with its bucket of stones, and its rope."""
    m = Model("catapult")
    for x in (-3, 11):
        m.box(x, 2, -4, x + 1, 3, 13, "WOOD_DARK")            # the frame's sides
    for z in (-3, 11):
        m.box(-2, 2, z, 10, 3, z + 1, "WOOD_DARK")
    for x in (-4, 12):
        for z in (-2, 10):
            m.box(x, 0, z - 1, x + 1, 4, z + 2, "WOOD_DEEP")  # the wheels
            m.box(x, 2, z, x + 1, 2, z, "IRON_DARK")          # their hubs
    for x in (-1, 9):
        m.box(x, 4, 3, x + 1, 12, 4, "WOOD")                  # the uprights
        m.box(x, 4, 1, x + 1, 9, 2, "WOOD_DARK")              # and their braces
    m.box(-1, 12, 3, 10, 13, 4, "IRON_DARK")                  # the axle
    for i in range(9):                                        # the arm, leaning back to -z
        m.box(4, 12 + i // 3, 3 - i, 5, 13 + i // 3, 4 - i, "WOOD")
    m.box(2, 14, -9, 7, 16, -5, "WOOD_DARK")                  # the bucket
    m.box(3, 16, -8, 6, 17, -6, "STONE")                      # stones in it
    m.box(4, 4, 8, 5, 11, 8, "STRAW_SHADE")                   # the rope to the winch
    m.box(2, 4, 8, 7, 5, 10, "WOOD_DARK")                     # the winch
    m.set_pivot(0, 0, 0)
    return m


# ---------------------------------------------------------------------------- lote 1 (aprovados)
# Suporte de armas B e poço 07A de madeira, aprovados nas revisões de arte (Captures/Arte/
# lote1-vila.png, lote1-milicia.png, poco-a-madeira.png). Geradores de origem no pacote
# Captures/Arte/Modelos-Astra: preview_lote1.rack(1, n) e preview_poco_madeira.wood_well().

# Onde cada lança fica no suporte, pela ordem em que chegam (o pé no degrau de baixo, y 4).
RACK_SPEARS = ((-7, 4, 1), (8, 4, 1), (-2, 4, 1), (3, 4, 1))


def weaponrack():
    """O suporte de armas B (ferro e madeira), vazio: dois montantes sobre sapatas de ferro, o
    degrau de baixo e a travessa de cima com cinco ganchos de ferro na frente (+z); as lanças
    guardadas são desenhadas à parte (weaponrack_spear), uma por arma, em RACK_SPEARS."""
    m = Model("weaponrack")
    b = m.box
    wood, trim = "WOOD_DARK", "IRON_DARK"
    for x in (-13, 11):
        b(x, 0, -4, x + 2, 2, 4, "WOOD_DEEP")
        b(x, 2, -2, x + 2, 21, 0, wood)
        b(x, 18, -2, x + 2, 19, 0, trim)
        b(x, 21, -2, x + 2, 21, 0, "WOOD_LIGHT")
        b(x, 0, -4, x + 2, 3, 4, "IRON_DEEP")                # a sapata de ferro
        b(x, 3, -4, x + 2, 3, 4, "IRON")
        b(x, 14, 0, x + 2, 17, 1, "IRON_DARK")               # a braçadeira
        m.set(x + 1, 16, 1, "SILVER_ORE")
    b(-11, 1, -2, 11, 3, 4, wood)                            # o degrau de baixo
    b(-11, 3, 4, 11, 4, 4, "WOOD_LIGHT")
    b(-11, 14, -2, 11, 17, 0, wood)                          # a travessa de cima
    b(-11, 7, -2, 11, 9, 0, "WOOD")                          # a travessa do meio
    for x in (-10, -5, 0, 5, 10):
        b(x - 1, 14, 1, x, 16, 3, trim)                      # os ganchos
        b(x - 1, 3, 1, x, 4, 3, wood)                        # os encaixes do pé
    m.set_pivot(0, 0, 0)
    return m


def weaponrack_spear():
    """Uma lança em pé no suporte: a lança B do estudo, o pé no voxel (0, 0, 0)."""
    import villager
    m = Model("weaponrack_spear")
    m.v = dict(villager.spear_study().v)
    m.set_pivot(0, 0, 0)
    return m


def well():
    """O poço 07A de madeira (2 x 2 no estudo; o jogo ainda o põe num bloco): anel de pedra em
    fiadas desencontradas com juntas recuadas, a água baixa, dois montantes com mãos-francesas,
    o sarilho com a corda enrolada e a manivela, o balde com aros de ferro e o telhado de duas
    águas de tábuas em dois tons com cumeeira."""
    m = Model("well")
    b = m.box
    dark, mid, light = "STONE_WARM", "STONE_WARM_MID", "STONE_WARM_PALE"

    def ring(r, y, depth, col, corner):
        for x in range(-r, r):
            for z in range(-r, r):
                if abs(x + .5) + abs(z + .5) > 2 * r - 1 - corner:
                    continue
                if -6 <= x < 6 and -6 <= z < 6:
                    continue
                b(x, y, z, x, y + depth - 1, z, col)
    ring(8, 0, 8, dark, 3)
    for y in (0, 3, 6):
        ring(9, y, 2, light if y == 6 else mid, 4)
        for s in (-9, 8):
            for x in ([-4, 3] if y != 3 else [-1]):
                m.clear(x, y, s, x, y + 1, s)
                m.clear(s, y, x, s, y + 1, x)
    ring(9, 8, 1, light, 4)
    b(-6, 3, -6, 5, 4, 5, "WATER_DEEP")
    b(-6, 5, -6, 5, 5, 5, "WATER")
    b(-5, 5, 1, -2, 5, 2, "WATER_LIGHT")
    timber = "WOOD_DARK"
    for x in (-9, 6):                                        # os montantes
        b(x, 6, -2, x + 2, 21, 1, timber)
        b(x, 9, 1, x + 1, 19, 1, "WOOD")
        b(x, 9, -2, x + 2, 10, 1, "IRON_DEEP")
        b(x, 19, -6, x + 2, 20, 5, "WOOD_DARK")
        for j in range(3):                                   # as mãos-francesas
            for z in (-3 - j, 2 + j):
                b(x, 16 + j, z, x + 2, 17 + j, z, timber)
        b(x, 21, -3, x + 2, 23, 2, timber)
    y = 17
    b(-10, y, -1, 9, y + 1, 0, "WOOD_LIGHT")                 # o sarilho
    b(-3, y - 1, -2, 2, y + 2, 1, "STRAW_SHADE")             # a corda enrolada
    for x in (-3, 0):
        b(x, y - 1, -2, x, y + 2, 1, "STRAW")
    b(-10, y - 3, -1, -10, y + 1, 0, "IRON_DEEP")            # a manivela
    b(-10, y - 3, 0, -10, y - 2, 3, "WOOD_LIGHT")
    b(-1, 12, 0, 0, y, 1, "STRAW")                           # a corda até o balde
    b(-3, 8, -2, 2, 11, 3, "WOOD")                           # o balde
    for x in (-2, 1):
        b(x, 8, 3, x, 11, 3, "WOOD_LIGHT")
    for h in (8, 11):
        b(-3, h, -2, 2, h, 3, "IRON_DARK")
    m.clear(-2, 10, -1, 1, 11, 2)
    for x in (-3, 2):
        b(x, 11, 0, x, 13, 1, "IRON_DEEP")                   # a alça
    b(-3, 13, 0, 2, 13, 1, "IRON_DARK")
    for j in range(4):                                       # o telhado, de tábuas
        for z in (-8 + j * 2, 6 - j * 2):
            h = 21 + 2 * j
            b(-10, h, z, 9, h + 1, z + 1, "TERRACOTTA_DARK")
            b(-10, h + 1, z, 9, h + 1, z + 1, "CLAY")
            for x in range(-8 + j % 2 * 2, 9, 5):
                b(x, h + 1, z, x, h + 1, z + 1, "TERRACOTTA_DARK")
            for x in (-10, 8):
                b(x, h - 1, z, x + 1, h, z + 1, timber)
    b(-10, 28, -1, 9, 29, 0, "CLAY_DARK")                    # a cumeeira
    for j in range(3):
        b(-8 + j * 2, 21 + j * 2, -1, 7 - j * 2, 22 + j * 2, 0, "WOOD")
    # A cobertura de madeira aprovada (preview_poco_madeira): as telhas viram tábuas em dois tons
    # com juntas desencontradas, a cumeeira e as beiradas em madeira escura.
    from voxlib import c
    for (x, yy, z), v in list(m.v.items()):
        if yy < 21:
            continue
        if v == c("CLAY_DARK"):
            m.v[(x, yy, z)] = c("WOOD_DARK" if yy == 28 else "WOOD")
        elif v in (c("CLAY"), c("TERRACOTTA_DARK")):
            row = (yy - 21) // 2
            seam = (x + 8 - row % 2 * 2) % 5
            if yy % 2:
                col = "WOOD_DEEP" if seam == 0 else "WOOD_DARK"
            elif seam == 0:
                col = "WOOD_DARK"
            else:
                col = "WOOD_LIGHT" if (x // 5 + row) % 2 == 0 else "WOOD"
                if abs(z + .5) % 2 < 1 and seam in (2, 3):
                    col = "WOOD"
            m.v[(x, yy, z)] = c(col)
    m.set_pivot(0, 0, 0)
    return m


FURNITURE = [workbench, oven, oven_fire, bed, bed_pillow, bed_blanket, bed_cross, table, chair, chair_fur, chair_fine, chest, chest_lid, chest_whole, chest_stone, chest_stone_lid, crate, strongbox, strongbox_lid, coins, rug, *[(lambda k: (lambda: rug(k)))(k) for k in range(1, 16)], flowerpot, lamp, walllamp, stall, stall_shelf, forge, anvil, masonbench, dummy, apprenticebench, fire_stone, fire_square, fire_capital, antlertrophy, lamppost, lamppost_2, beehive, beehive_wild, gate, trap, trophystand, ballista, catapult, weaponrack, weaponrack_spear, well, statue, fountain, loom, kiln, smelter, vase_part, clothbanner, clothbanner_2, clothbanner_pole, clothbanner_cloth, clothbanner_2_pole, clothbanner_2_cloth,
             window_frame, lambda: styled_window(False), lambda: styled_window(True), lambda: window_shutter(-1), lambda: window_shutter(1), window_small,
             lambda: door_leaf(-1), lambda: door_leaf(1), lambda: door_leaf(-1, True), lambda: door_leaf(1, True),
             lambda: door_jamb(-1), lambda: door_jamb(1),
             door_beam, lambda: door_beam(True, False), lambda: door_beam(False, True), lambda: door_beam(True, True),
             *_styled_doors()]


# Metal on furniture is the items' blue-grey iron, never a neutral grey.
_IRON = {"METAL_LIGHT": "IRON_LIGHT", "METAL": "IRON", "METAL_DARK": "IRON_DARK"}


def _ironed(m):
    from voxlib import INDEX, NAME
    for p, col in m.v.items():
        if NAME.get(col) in _IRON:
            m.v[p] = INDEX[_IRON[NAME[col]]]
    return m


def groups():
    import designs  # the carpenter's other designs and the wrecks (it imports this module)
    return [("items", [f() for f in ITEMS]), ("furniture", [_ironed(f()) for f in FURNITURE] + designs.models())]


def cart_models():
    # Pivô comum no chão, fora das peças. As duas carroças usam as mesmas rodas.
    body, left, right, load, harness = cart_study("campo", True, True)
    covered = cart_study("viagem")[0]
    left.name, right.name = "roda_esquerda", "roda_direita"
    parts = [body, covered, left, right, load, harness]
    for part in parts:
        assert (0, 0, 0) not in part.v
        part.set_pivot(0, 0, 0)
    return parts


def cart_study(style, loaded=False, harness=False):
    """Frente +z. Cada roda, a carga e o arreio são peças independentes."""
    body = Model("carroca_" + style)
    parts = [body]
    b = body.box
    heavy = style == "serra"
    canvas = style == "viagem"
    axle_z = (-9, 9) if heavy else (-2,)
    radius = 5 if heavy else 7
    for z in axle_z:
        b(-11, radius-1, z-1, 11, radius+1, z+1, "WOOD_DEEP")
        for s in (-1, 1):
            wheel = Model(f"roda_{s}_{z}")
            parts.append(wheel)
            for dy in range(-radius, radius+1):
                for dz in range(-radius, radius+1):
                    edge = max(abs(dy), abs(dz))
                    diagonal = abs(dy) + abs(dz)
                    if diagonal > 2*radius-3:
                        continue
                    if edge == radius or diagonal == 2*radius-3:
                        tone = "IRON_DARK" if heavy else "IRON_DEEP"
                    elif edge >= radius-2 or diagonal >= 2*radius-5:
                        tone = "WOOD_DARK" if heavy else "WOOD"
                    elif min(abs(dy), abs(dz)) <= 1:
                        tone = "WOOD_LIGHT"
                    else:
                        continue
                    wheel.box(12*s, radius+dy, z+dz, 14*s, radius+dy, z+dz, tone)
            wheel.box(14*s, radius-2, z-2, 15*s, radius+2, z+2, "WOOD_DEEP")
            wheel.box(16*s, radius-1, z-1, 16*s, radius+1, z+1, "BUCKLE" if heavy else "IRON")
    for s in (-1, 1):
        b(s*6, radius+2, -14, s*8, 9, 14, "WOOD_DARK")
        b(s*6, 8, 15, s*8, 9, 31, "WOOD_DARK")
        b(s*6, 10, 14, s*8, 10, 31, "WOOD_LIGHT")
        b(s*6, 8, 27, s*8, 10, 31, "STRAP")
        b(s*6, 8, 26, s*8, 10, 26, "BUCKLE")
    for x in range(-10, 11, 3):
        b(x, 9, -14, x+2, 10, 14, "WOOD" if x%2 else "WOOD_LIGHT")
    for s in (-1, 1):
        b(9*s, 8, -14, 10*s, 10, 14, "WOOD_DEEP")
        for t in (-1, 1):
            x, z = s*9, t*13
            b(x-1, 9, z-1, x+1, 20, z+1, "WOOD_DARK")
            b(x-1, 17, z-1, x+1, 18, z+1, "IRON_DARK" if heavy else "TERRACOTTA_DARK")
            b(x-1, 20, z-1, x+1, 20, z+1, "WOOD_LIGHT")
        for y, col in [(11, "WOOD"), (16, "WOOD_LIGHT")]:
            b(s*9, y, -11, s*10, y+2, 11, col)
            if s < 0 or y == 11:
                b(-7, y, 13*s, 7, y+2, 14*s, col)
        if heavy:
            b(s*9, 12, -11, s*10, 17, 11, "PINE")
            b(-7, 12, 13*s, 7, 17, 14*s, "PINE")
            b(s*9, 18, -11, s*10, 19, 11, "WOOD_DARK")
            b(-7, 18, 13*s, 7, 19, 14*s, "WOOD_DARK")
            for z in (-9, 9):
                b(11*s, 9, z-1, 11*s, 19, z+1, "IRON_DEEP")
                b(11*s, 16, z-1, 11*s, 17, z+1, "IRON")
            for y,w in enumerate((1, 2, 3, 2, 1), 13):
                b(s*11, y, -w, s*11, y, w, "BUCKLE")
            b(11*s, 14, -1, 11*s, 16, 1, "PINE")
        elif not canvas:
            b(s*10, 11, -1, s*11, 19, 1, "WOOD_DARK")
            b(s*10, 17, -1, s*11, 18, 1, "TERRACOTTA_DARK")
    if canvas:
        for z in range(-15, 12):
            band = z in (-14, -13, -3, -2, 9, 10)
            for s in (-1, 1):
                for x, y, high in [(10,19,24), (9,25,27), (7,27,28)]:
                    b(x*s, y, z, (x+1)*s, high, z, "TERRACOTTA_DARK" if band else "CREAM_SHADE")
                b(10*s, 19, z, 11*s, 20, z, "TERRACOTTA_DARK")
            b(-6, 28, z, 6, 29, z, "TERRACOTTA_DARK" if band else "CREAM")
    if loaded:
        cargo = Model("carga")
        parts.append(cargo)
        for x,z,h in [(-7,-11,12), (1,-11,14), (-7,1,10)]:
            cargo.box(x,11,z,x+6,10+h,z+9,"STRAW")
            for dz in (2,7):
                cargo.box(x,11,z+dz,x+6,10+h,z+dz,"STRAP")
        cargo.box(1,11,1,7,21,10,"SACK")
        _round_edges(cargo,1,11,1,7,21,10)
        cargo.box(2,22,2,6,23,9,"SACK")
        cargo.box(3,24,4,5,24,7,"STRAP")
        cargo.box(2,25,3,6,26,8,"SACK")
    if harness:
        yoke = Model("arreio")
        parts.append(yoke)
        yoke.box(-10,11,28,10,13,31,"STRAP")
        for s in (-1,1):
            yoke.box(6*s,11,28,8*s,13,31,"TERRACOTTA_DARK")
            yoke.box(6*s,11,32,8*s,13,32,"BUCKLE")
            yoke.set(7*s,12,32,"STRAP_DARK")
    return parts
