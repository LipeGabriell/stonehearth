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


def plank():
    """A bundle of three thick boards, two below and one on top, a cord round them; the cut ends
    a tone lighter."""
    m = Model("plank")
    m.box(-4, 0, -4, -1, 1, 4, "WOOD_LIGHT")
    m.box(0, 0, -4, 3, 1, 4, "WOOD")
    m.box(-2, 2, -4, 1, 3, 4, "WOOD_LIGHT")
    m.paint(-2, 3, -4, -2, 3, 4, "WOOD")                 # a grain band down the top board
    for z in (-4, 4):
        m.paint(-4, 0, z, 3, 3, z, "CREAM_SHADE")
    m.paint(-4, 0, 1, 3, 3, 1, "STRAP")                  # the cord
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
    """A bale of wheat with chipped ends, tied twice, ears peeking from the top."""
    m = Model("grain")
    m.box(-4, 0, -3, 3, 4, 2, "WHEAT")
    for x in (-4, 3):
        _chip(m, x, x, -3, 2, 0, 4)                      # the ends rounded off
        m.clear(x, 4, -3, x, 4, 2)
        m.paint(x, 0, -3, x, 4, 2, "STRAW_LIGHT")        # the cut stalks, pale
    m.paint(-4, 0, -3, 3, 0, 2, "WHEAT_DARK")
    for x in (-2, 1):
        m.paint(x, 0, -3, x, 4, 2, "WOOD_DEEP")          # the ties
    m.box(-3, 5, -1, 2, 5, 0, "WHEAT")                   # ears on top
    m.box(-2, 6, -1, -1, 6, -1, "WHEAT_DARK")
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
    """A little clay bowl of dye, a dye flower laid on its rim."""
    m = Model("dye")
    m.box(-3, 0, -3, 2, 2, 2, "CLAY")
    _chip(m, -3, 2, -3, 2, 0, 2)
    m.clear(-2, 2, -2, 1, 2, 1)
    m.box(-2, 2, -2, 1, 2, 1, "DYE_FLOWER")
    m.paint(-3, 0, -3, 2, 0, 2, "CLAY_DARK")
    m.box(1, 3, 1, 2, 3, 2, "ROSE")                       # the flower
    m.set(0, 3, 2, "LEAF")
    m.set_pivot(0, 0, 0)
    return m


def sapling_item():
    """A sapling with its root ball in sacking, a chunky crown in two greens."""
    m = Model("sapling")
    m.box(-2, 0, -2, 1, 2, 1, "SACK")
    _chip(m, -2, 1, -2, 1, 0, 2)
    m.paint(-2, 2, -2, 1, 2, 1, "SACK_SHADE")
    m.box(-1, 3, -1, 0, 5, 0, "BARK")
    m.box(-3, 6, -3, 2, 8, 2, "OAK")
    _chip(m, -3, 2, -3, 2, 6, 8)
    m.paint(-3, 8, -3, 2, 8, 2, "OAK_LIGHT")
    m.box(-2, 9, -2, 1, 9, 1, "OAK_LIGHT")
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
    """A wide clay cup of herbal tea, a leaf floating in it, its handle on the side."""
    m = Model("herbaltea")
    m.box(-3, 0, -3, 2, 2, 2, "CLAY")
    _chip(m, -3, 2, -3, 2, 0, 2)
    m.paint(-3, 0, -3, 2, 0, 2, "CLAY_DARK")
    m.box(-2, 2, -2, 1, 2, 1, "WOOD")                       # the tea
    m.box(-1, 2, -1, 0, 2, -1, "SAGE")                      # a leaf in it
    m.box(3, 1, -1, 3, 2, 0, "CLAY_DARK")                   # the handle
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
    """Two cakes of beeswax, one on the other."""
    m = Model("wax")
    m.box(-3, 0, -3, 2, 1, 2, "STRAW_SHADE")
    _chip(m, -3, 2, -3, 2, 0, 1)
    m.paint(-3, 1, -3, 2, 1, 2, "STRAW_LIGHT")
    m.box(-2, 2, -2, 1, 3, 1, "STRAW_SHADE")
    _chip(m, -2, 1, -2, 1, 2, 3)
    m.paint(-2, 3, -2, 1, 3, 1, "STRAW_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def candle_item():
    """Two fat candles on a wooden board, their flames lit."""
    m = Model("candle")
    m.box(-3, 0, -2, 2, 0, 1, "WOOD_DARK")
    for (x, h) in ((-2, 4), (0, 3)):
        m.box(x, 1, -1, x + 1, h, 0, "WHITE")
        m.paint(x, h, -1, x + 1, h, 0, "CREAM_SHADE")
        m.set(x, h + 1, -1, "FLAME_2")
        m.set(x, h + 2, -1, "FLAME_1")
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
    """A fluffy bundle of wool: three soft blobs, their tops whiter."""
    m = Model("wool")
    for (x, z, s) in ((-3, -3, 4), (0, -1, 4), (-2, 0, 3)):
        m.box(x, 0, z, x + s - 1, s - 1, z + s - 1, "FUR_CREAM")
        _chip(m, x, x + s - 1, z, z + s - 1, s - 1)
    for p in [p for p in m.v if p[1] > 0 and (p[0], p[1] + 1, p[2]) not in m.v]:
        m.set(*p, "WHITE")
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
    """A rolled bandage, its loose end trailing."""
    m = Model("bandage")
    m.box(-2, 0, -2, 1, 3, 1, "WHITE")
    _chip(m, -2, 1, -2, 1, 0)
    _chip(m, -2, 1, -2, 1, 3)
    m.paint(-1, 3, -1, 0, 3, 0, "WHITE_SHADE")            # the roll's hole
    m.box(-1, 0, 2, 0, 0, 3, "WHITE_SHADE")               # the loose end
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
    """A padded leather vest, standing: arm holes cut, fleece on the shoulders, a belt, laced
    up the front."""
    m = Model("vest")
    m.box(-3, 0, -1, 2, 4, 1, "LEATHER")
    for x in (-3, 2):
        m.clear(x, 3, -1, x, 4, 1)                          # the arm holes
    m.box(-3, 5, -1, -2, 5, 1, "FUR_LIGHT"); m.box(1, 5, -1, 2, 5, 1, "FUR_LIGHT")
    m.paint(-2, 4, -1, -2, 4, 1, "FUR_LIGHT"); m.paint(1, 4, -1, 1, 4, 1, "FUR_LIGHT")
    m.paint(-3, 1, -1, 2, 1, 1, "STRAP_DARK")             # the belt
    m.paint(-1, 2, 1, 0, 4, 1, "LEATHER_SHADE")           # the lacing
    m.paint(-3, 0, -1, 2, 0, 1, "LEATHER_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def trophy_item():
    """The orc chief's war standard: a stout pole, a ragged red banner with a dark mark."""
    m = Model("trophy")
    m.box(-1, 0, -1, 0, 7, 0, "WOOD_DARK")
    m.box(-2, 8, -1, 1, 8, 0, "IRON_DARK")                # a spiked cap
    m.box(1, 3, -1, 4, 7, -1, "TERRACOTTA_DARK")
    m.clear(4, 3, -1, 4, 3, -1)                           # ragged
    m.box(2, 5, -1, 3, 6, -1, "CHARCOAL")                 # the mark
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
    """A bolt of cloth folded in thick layers, a ribbon round it."""
    m = Model("cloth")
    m.box(-4, 0, -2, 3, 3, 2, "CREAM")
    for y in (1, 3):
        m.paint(-4, y, -2, 3, y, 2, "CREAM_SHADE")
    m.paint(-1, 0, -2, 0, 3, 2, "TERRACOTTA")             # the ribbon
    m.box(-1, 4, -1, 0, 4, 0, "TERRACOTTA_DARK")          # its knot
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
    """A wooden bowl of stew: a narrow foot, the bowl widening to a light rim, the stew in it
    with chunks of carrot and meat."""
    m = Model("stew")
    m.box(-2, 0, -2, 1, 0, 1, "WOOD_DARK")                  # the foot
    m.box(-3, 1, -3, 2, 1, 2, "WOOD")
    _chip(m, -3, 2, -3, 2, 1)
    m.box(-4, 2, -4, 3, 3, 3, "WOOD")                       # widening to the rim
    _chip(m, -4, 3, -4, 3, 2, 3)
    m.paint(-4, 3, -4, 3, 3, 3, "WOOD_LIGHT")
    m.box(-3, 3, -3, 2, 3, 2, "CRUST")                      # the stew
    m.box(-2, 4, -2, -1, 4, -1, "CARROT")                   # chunks
    m.box(1, 4, 0, 1, 4, 1, "TERRACOTTA_DARK")
    m.set(-1, 4, 1, "SAGE")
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
    """A carpenter's bench two blocks long (along +x from its anchor) and its top a block up:
    chunky legs, a planked shelf with offcuts and a toolbox, a thick planked top with a worn
    edge, and an iron vice under the front corner."""
    m = Model("workbench")
    for x in (-4, 12):
        for z in (-4, 2):
            m.box(x, 0, z, x + 1, 7, z + 1, "WOOD_DARK")      # chunky legs
    m.box(-4, 2, -4, 13, 2, 3, "WOOD")                      # the shelf
    m.planks(-4, 2, -4, 13, 2, 3, along="x", edge=None)
    m.box(-5, 8, -5, 14, 9, 4, "WOOD")                      # the top, a block up, overhanging
    m.planks(-5, 8, -5, 14, 9, 4, along="x")
    _round_edges(m, -5, 8, -5, 14, 9, 4)                    # chipped corners
    m.box(-2, 3, -3, 1, 4, 0, "WOOD_LIGHT")                 # offcuts on the shelf
    m.box(3, 3, -2, 6, 3, 1, "WOOD_LIGHT")
    m.box(8, 3, -3, 11, 5, 1, "WOOD_DARK")                  # a toolbox
    m.strap(8, 4, -3, 11, 5, -3, "METAL_DARK")
    m.box(9, 6, -1, 10, 6, -1, "METAL")                     # its handle
    m.box(12, 5, 3, 14, 7, 4, "METAL_DARK")                 # the vice under the corner
    m.box(13, 6, 5, 14, 7, 5, "METAL")                      # its screw handle
    m.bevel(only={"WOOD_DARK"})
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
    """Over a sleeper: a thick blanket the bed's width, from the neck to the foot, rolled over at
    the neck; hollow, the sleeper lies inside it (the body hidden, the head on the mattress)."""
    m = Model("bed_blanket")
    m.box(19, 23, -4, 24, 24, 13, "BERRY")                # top
    for x in (21, 24):
        m.paint(x, 24, -4, x, 24, 13, "ROSE")
    m.box(16, 23, -4, 18, 25, 13, "WHITE")                # the sheet rolled over at the neck
    m.box(16, 25, -4, 18, 25, 13, "WHITE_SHADE")
    for z in (-4, 13):
        m.box(16, 8, z, 24, 22, z, "BERRY")               # sides, down to the mattress
    m.box(24, 8, -3, 24, 22, 12, "BERRY")                 # foot end, over the foot board
    m.set_pivot(0, 0, 0)
    return m


def table():
    """A dining table two blocks by two (along +x and +z from its anchor), its top a block up,
    just under a seated villager's hands: four chunky legs, an apron, a thick planked top with
    a worn edge and chipped corners, and a cloth runner down the middle."""
    m = Model("table")
    for x in (-4, 12):
        for z in (-4, 12):
            m.box(x, 0, z, x + 1, 7, z + 1, "WOOD_DARK")      # legs
    m.box(-4, 7, -4, 13, 7, 13, "WOOD_DARK")                # the apron, a frame under the top
    m.clear(-2, 7, -2, 11, 7, 11)
    m.box(-5, 8, -5, 14, 9, 14, "WOOD")                     # the top
    m.planks(-5, 8, -5, 14, 9, 14, along="x")
    _round_edges(m, -5, 8, -5, 14, 9, 14)
    m.paint(-4, 9, 3, 13, 9, 6, "CREAM")                    # the runner, over the ends
    m.paint(-5, 8, 3, -5, 9, 6, "CREAM"); m.paint(14, 8, 3, 14, 9, 6, "CREAM")
    m.bevel(only={"WOOD_DARK"})
    m.set_pivot(0, 0, 0)
    return _within_block(m)


# A chest's lid across it (z -4..3): rows (y, z0, z1), an arch in steps.
_LID = [(6, -4, 3), (7, -4, 3), (8, -3, 2), (9, -2, 1)]


def _framed_chest(name, band, bright, dark):
    """A chest on one block and a block tall, the classic shape: a barrel lid arched in steps over
    a body of boards lying in two tones, a metal frame along every edge of the body and round the
    lid's arched ends, a foot at each corner, and a hasp hanging from the lid in front (+z)."""
    m = Model(name)
    m.box(-4, 1, -3, 3, 5, 2, "WOOD")                       # the body, inset in its frame
    m.paint(-4, 3, -3, 3, 3, 2, "WOOD_LIGHT")
    for i, (y, z0, z1) in enumerate(_LID):                  # the lid's boards, along its length
        m.box(-4, y, z0, 3, y, z1, "WOOD_LIGHT" if i % 2 else "WOOD")
    for y in (1, 5):                                        # bottom bar and top rim
        for x in range(-5, 5):
            for z in range(-4, 4):
                if x in (-5, 4) or z in (-4, 3):
                    m.set(x, y, z, band)
    for x in (-5, 4):
        for z in (-4, 3):
            m.box(x, 1, z, x, 5, z, band)                   # corner posts
            m.box(x, 0, z, x + (1 if x < 0 else -1), 0, z + (1 if z < 0 else -1), dark)   # feet
        for i, (y, z0, z1) in enumerate(_LID):              # the lid's arched ends
            above = _LID[i + 1] if i + 1 < len(_LID) else None
            for z in range(z0, z1 + 1):
                edge = above is None or z in (z0, z1) or not (above[1] <= z <= above[2])
                m.set(x, y, z, band if edge else "WOOD_DARK")
    m.paint(-5, 9, -2, 4, 9, 1, bright, where=band)         # the arch's crown catches the light
    m.box(-2, 3, 4, 1, 6, 4, bright)                        # the hasp, a ring hanging from the lid
    m.clear(-1, 4, 4, 0, 5, 4)
    m.set_pivot(0, 0, 0)
    return m


def chest():
    """The chest: one block, iron-framed."""
    return _framed_chest("chest", "IRON", "IRON_LIGHT", "IRON_DARK")


def strongbox():
    """The village's strongbox: the chest's shape framed in gold; its coin piles sit on the arch
    of the lid (a block up)."""
    return _framed_chest("strongbox", "GOLD_ORE", "GOLD_ORE_LIGHT", "HONEY_DARK")


def coins():
    """A little pile of gold coins, square and chunky: a wide base and a smaller top."""
    m = Model("coins")
    m.box(-2, 0, -2, 2, 0, 2, "GOLD_ORE")
    m.box(-1, 1, -1, 1, 1, 1, "GOLD_ORE_LIGHT")
    m.box(0, 2, 0, 0, 2, 0, "GOLD_ORE")
    m.set_pivot(0, 0, 0)
    return m


def rug():
    """A woven straw rug, flat on the floor: a darker border and a simple square pattern."""
    m = Model("rug")
    m.box(-4, 0, -4, 4, 0, 4, "STRAW")
    m.paint(-4, 0, -4, 4, 0, -4, "STRAW_SHADE"); m.paint(-4, 0, 4, 4, 0, 4, "STRAW_SHADE")
    m.paint(-4, 0, -4, -4, 0, 4, "STRAW_SHADE"); m.paint(4, 0, -4, 4, 0, 4, "STRAW_SHADE")
    m.box(-2, 0, -2, 2, 0, 2, "CLAY")
    m.box(-1, 0, -1, 1, 0, 1, "STRAW_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def flowerpot():
    """A clay pot with a bushy plant and a few square flowers."""
    m = Model("flowerpot")
    m.box(-2, 0, -2, 2, 3, 2, "CLAY")
    m.box(-3, 3, -3, 3, 4, 3, "CLAY_DARK")                   # the rim
    m.box(-2, 5, -2, 2, 7, 2, "LEAF")                        # the plant
    m.box(-1, 8, -1, 1, 8, 1, "LEAF_LIGHT")
    m.box(-2, 7, -2, -1, 8, -1, "ROSE")                      # flowers
    m.box(1, 6, 1, 2, 7, 2, "HONEY")
    m.box(1, 8, -2, 1, 8, -2, "ROSE")
    m.set_pivot(0, 0, 0)
    return _within_block(m)


def lamp():
    """A small oil lamp on a wooden stand, its flame in a metal cage."""
    m = Model("lamp")
    m.box(-2, 0, -2, 2, 0, 2, "WOOD_DARK")                   # foot
    m.box(0, 1, 0, 0, 7, 0, "WOOD")                          # post
    m.box(-2, 8, -2, 2, 8, 2, "METAL_DARK")                  # base of the cage
    for x in (-2, 2):
        for z in (-2, 2):
            m.box(x, 9, z, x, 11, z, "METAL_DARK")
    m.box(-2, 12, -2, 2, 12, 2, "METAL")                     # its top
    m.box(-1, 9, -1, 1, 10, 1, "FLAME_2")                    # the flame
    m.box(0, 11, 0, 0, 11, 0, "FLAME_1")
    m.set_pivot(0, 0, 0)
    return _within_block(m)


def lamppost():
    """A lamp post two blocks tall: a stone foot, a thick dark pole and a caged candle lantern
    on top with a little roof (the game lights it from nine at night)."""
    m = Model("lamppost")
    m.box(-3, 0, -3, 2, 1, 2, "STONE")                       # foot
    m.bevel(only={"STONE"})
    m.box(-1, 2, -1, 0, 14, 0, "WOOD_DARK")                  # pole
    m.box(-3, 15, -3, 2, 15, 2, "METAL_DARK")                # the lantern's base
    for x in (-3, 2):
        for z in (-3, 2):
            m.box(x, 16, z, x, 18, z, "METAL_DARK")
    m.box(-2, 16, -2, 1, 17, 1, "FLAME_2")                   # the candle's glow
    m.box(-1, 18, -1, 0, 18, 0, "FLAME_1")
    m.box(-3, 19, -3, 2, 19, 2, "METAL")                     # its roof
    m.set_pivot(0, 0, 0)
    return m




def beehive():
    """A straw skep on a little wooden stand, a block tall: stacked straw rings narrowing to the
    top, a dark entrance at the front."""
    m = Model("beehive")
    m.box(-3, 0, -3, 2, 1, 2, "WOOD_DARK")                   # the stand
    for i, r in enumerate((4, 4, 3, 3, 2, 1)):
        y = 2 + i
        m.box(-r, y, -r, r - 1, y, r - 1, "STRAW" if i % 2 == 0 else "STRAW_SHADE")
    m.box(-1, 2, -4, 0, 2, -4, "INK")                        # the way in
    m.set_pivot(0, 0, 0)
    return _within_block(m)


def gate():
    """A gate a block wide in a fence: two posts and a plank door between them, a little taller
    than the fence, with a diagonal brace."""
    m = Model("gate")
    m.box(-5, 0, 0, -4, 5, 0, "WOOD_DARK")                   # posts
    m.box(3, 0, 0, 4, 5, 0, "WOOD_DARK")
    m.box(-3, 1, 0, 2, 1, 0, "WOOD")                         # rails
    m.box(-3, 4, 0, 2, 4, 0, "WOOD")
    for i in range(4):
        m.set(-3 + i + (1 if i > 1 else 0), 1 + i, 0, "WOOD_LIGHT")   # the brace
    m.set_pivot(0, 0, 0)
    return m


def watchtower():
    """A wooden watchtower four blocks tall in one cell: four thick log legs, cross braces, a
    plank lookout with a railing on top and a little pointed roof."""
    m = Model("watchtower")
    for x in (-4, 3):
        for z in (-4, 3):
            m.box(x, 0, z, x, 31, z, "WOOD_DARK")
    for y in (8, 18):
        m.box(-4, y, -4, 3, y, -4, "WOOD"); m.box(-4, y, 3, 3, y, 3, "WOOD")
        m.box(-4, y, -4, -4, y, 3, "WOOD"); m.box(3, y, -4, 3, y, 3, "WOOD")
    m.box(-5, 28, -5, 4, 28, 4, "WOOD_LIGHT")                # the lookout floor
    m.planks(-5, 28, -5, 4, 28, 4, along="x", edge=None)
    for x in (-5, 4):
        m.box(x, 29, -5, x, 31, 4, "WOOD")
    for z in (-5, 4):
        m.box(-5, 29, z, 4, 31, z, "WOOD")
    for i, r in enumerate((5, 4, 2, 1)):
        m.box(-r, 34 + i, -r, r - 1, 34 + i, r - 1, "TERRACOTTA_DARK" if i % 2 == 0 else "TERRACOTTA")
    for x in (-4, 3):
        for z in (-4, 3):
            m.box(x, 32, z, x, 33, z, "WOOD_DARK")
    m.set_pivot(0, 0, 0)
    return m


def trap():
    """A snare pit flush with the ground: a ring of sharpened stakes round a dark pit, some
    straw over it."""
    m = Model("trap")
    m.box(-3, 0, -3, 2, 0, 2, "CHARCOAL")
    for (x, z) in ((-4, -4), (3, -4), (-4, 3), (3, 3), (-1, -4), (0, 3), (-4, 0), (3, -1)):
        m.box(x, 0, z, x, 2, z, "WOOD")
        m.set(x, 3, z, "WOOD_LIGHT")
    m.box(-2, 1, -1, 1, 1, 0, "STRAW_SHADE")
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
    """A statue for the village square, two by two and three blocks tall: a stepped stone plinth
    and on it a stone settler holding a torch high, the flame in honey (the one warm colour)."""
    m = Model("statue")
    m.box(-5, 0, -5, 14, 2, 14, "STONE_DARK")                # the step
    m.box(-3, 3, -3, 12, 7, 12, "STONE")                     # the plinth
    m.bevel(only={"STONE", "STONE_DARK"})
    m.box(-2, 8, -2, 11, 8, 11, "STONE_LIGHT")               # its top
    # The figure, a settler with the villagers' own build (big head, short body), facing +z.
    m.box(1, 9, 2, 3, 11, 6, "STONE"); m.box(6, 9, 2, 8, 11, 6, "STONE")           # boots
    m.box(0, 12, 1, 9, 19, 7, "STONE_LIGHT")                                         # body
    m.box(0, 12, 0, 9, 18, 0, "STONE")                                               # cloak down the back
    m.box(0, 16, 1, 9, 16, 7, "STONE")                                               # belt
    m.box(-2, 13, 3, -1, 18, 5, "STONE_LIGHT")                                       # left arm, down
    m.box(10, 16, 3, 11, 25, 5, "STONE_LIGHT")                                       # right arm, raised
    m.box(-1, 20, -1, 10, 29, 9, "STONE_LIGHT")                                      # the big head
    m.box(-1, 26, -1, 10, 29, 9, "STONE")                                            # hair
    m.box(-1, 20, -1, 10, 25, 1, "STONE")
    m.box(2, 23, 9, 3, 24, 9, "STONE_DARK"); m.box(6, 23, 9, 7, 24, 9, "STONE_DARK")  # carved eyes
    m.box(10, 26, 3, 11, 27, 5, "WOOD_DARK")                                         # the torch
    m.box(10, 28, 3, 11, 29, 5, "HONEY")
    m.set(11, 29, 4, "HONEY_DARK")
    m.set_pivot(0, 0, 0)
    return m


def fountain():
    """A fountain for the square, three by three and under two blocks tall: a round stone basin
    of clear water and in the middle a column with a little bowl that spills into it."""
    m = Model("fountain")
    cx, cz = 9.5, 9.5
    for x in range(-5, 25):
        for z in range(-5, 25):
            d = ((x - cx) ** 2 + (z - cz) ** 2) ** 0.5
            if d > 15.2:
                continue
            if d > 12.2:                                     # the rim
                m.box(x, 0, z, x, 5, z, "STONE" if (x + z) % 5 else "STONE_LIGHT")
            else:                                            # the floor and the water
                m.box(x, 0, z, x, 1, z, "STONE_DARK")
                m.box(x, 2, z, x, 4, z, "SKY" if d > 4 else "SKY_DARK")
    m.box(7, 5, 7, 12, 13, 12, "STONE")                      # the column
    m.bevel(only={"STONE"})
    for x in range(4, 16):                                   # the little bowl on top
        for z in range(4, 16):
            if ((x - cx) ** 2 + (z - cz) ** 2) ** 0.5 <= 5.6:
                m.box(x, 14, z, x, 15, z, "STONE_LIGHT")
    m.box(8, 16, 8, 11, 17, 11, "SKY")                       # water brimming over
    m.set_pivot(0, 0, 0)
    return m


def loom():
    """The weaver's loom, two blocks wide and two tall: a wooden frame, the warp threads in
    cream, a length of finished cloth rolled at the front and a bench-high beam."""
    m = Model("loom")
    for x in (-5, 13):
        m.box(x, 0, -4, x + 1, 19, -3, "WOOD_DARK")          # back posts
        m.box(x, 0, 3, x + 1, 9, 4, "WOOD_DARK")             # front posts
        m.box(x, 9, -4, x + 1, 10, 4, "WOOD")                # side rails
    m.bevel(only={"WOOD_DARK"})
    m.box(-4, 18, -4, 13, 19, -3, "WOOD")                    # top beam
    for x in range(-3, 13, 2):
        m.box(x, 10, -2, x, 17, -2, "CREAM")                 # warp threads
    m.box(-3, 10, -1, 12, 12, 0, "CLOTH_LIGHT")              # woven cloth
    m.box(-4, 7, 3, 13, 9, 4, "CREAM")                       # the cloth rolled on the front beam
    m.box(-4, 8, 3, 13, 8, 4, "CREAM_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def kiln():
    """The potter's kiln, a block wide and two tall: a round clay dome with a fire mouth at the
    front and a short chimney, a few pots cooling on its shoulder."""
    m = Model("kiln")
    for y in range(0, 15):
        r = 5.2 if y < 9 else 5.2 - (y - 8) * 0.75
        for x in range(-5, 5):
            for z in range(-5, 5):
                if ((x + 0.5) ** 2 + (z + 0.5) ** 2) ** 0.5 <= r:
                    m.set(x, y, z, "CLAY_DARK" if y < 2 or y > 12 else "CLAY")  # flat bands, no speckle
    m.clear(-2, 1, 3, 1, 4, 4)                               # the fire mouth
    m.box(-2, 1, 3, 1, 1, 3, "FLAME_1")
    m.box(-1, 15, -1, 0, 18, 0, "CLAY_DARK")                 # chimney
    m.box(-4, 9, 2, -3, 10, 3, "TERRACOTTA")                 # a pot cooling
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


def clothbanner():
    """A cloth banner on a pole, two blocks tall: the village's colours from the weaver."""
    m = Model("clothbanner")
    m.box(-3, 0, -3, 2, 1, 2, "STONE")
    m.bevel(only={"STONE"})
    m.box(-1, 2, -1, 0, 19, 0, "WOOD_DARK")
    m.box(-3, 19, -1, 2, 19, 0, "WOOD")                      # the crossbar
    m.box(-3, 9, 1, 2, 18, 1, "CLOTH")                       # the cloth hanging in front
    m.box(-2, 12, 1, 1, 15, 1, "HONEY")                      # a honey emblem
    m.box(-3, 9, 1, -3, 9, 1, "CLOTH_SHADE"); m.box(2, 9, 1, 2, 9, 1, "CLOTH_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def stall():
    """A market stall a block wide: a planked counter, two chunky posts and a striped awning in
    two tones of the accent cloth up at two blocks (what is for sale sits on the counter)."""
    m = Model("stall")
    m.box(-5, 0, -2, 4, 7, 4, "WOOD")                       # the counter
    m.planks(-5, 0, -2, 4, 7, 4, along="z", edge=None)
    m.box(-5, 8, -3, 4, 9, 4, "WOOD_LIGHT")                 # its top, overhanging at the front
    m.planks(-5, 8, -3, 4, 9, 4, along="x", tones=("WOOD_LIGHT", "WOOD"), edge=None)
    for x in (-5, 3):
        m.box(x, 0, -5, x + 1, 17, -4, "WOOD_DARK")         # posts at the back
    for x in range(-6, 6):                                  # the awning, sloping to the front
        for z in range(-6, 6):
            y = 18 - max(0, z + 1) // 3
            m.box(x, y, z, x, y + 1, z, "CLOTH" if (x + 6) // 2 % 2 == 0 else "CREAM")
    m.bevel(only={"WOOD_DARK"})
    m.set_pivot(0, 0, 0)
    return m


def forge():
    """The smith's forge: a stone hearth with glowing coals under a stone hood and a short
    chimney, two blocks tall; a block of coal beside it."""
    m = Model("forge")
    m.box(-5, 0, -5, 4, 6, 4, "STONE")                      # the hearth
    m.bevel(only={"STONE"})
    m.box(-4, 7, -4, 3, 7, 3, "CHARCOAL")                   # its bed of coals
    m.box(-2, 7, -2, 1, 7, 1, "FLAME_3")
    m.box(-1, 7, -1, 0, 7, 0, "FLAME_2")
    for x in (-5, 3):
        m.box(x, 7, -5, x + 1, 12, -4, "STONE_DARK")        # hood posts at the back
    m.box(-5, 13, -5, 4, 15, 2, "STONE")                    # the hood
    m.box(-2, 16, -4, 1, 19, -1, "STONE_DARK")              # chimney
    m.set_pivot(0, 0, 0)
    return m


def anvil():
    """An iron anvil on a stump: a chunky block with a horn, the light catching its face."""
    m = Model("anvil")
    m.box(-3, 0, -3, 3, 4, 3, "WOOD_DARK")                  # the stump
    m.bevel(only={"WOOD_DARK"})
    m.box(-2, 5, -2, 2, 5, 2, "METAL_DARK")                 # waist
    m.box(-4, 6, -3, 2, 8, 2, "METAL_DARK")                 # body
    m.paint(-4, 8, -3, 2, 8, 2, "METAL")                    # its face, worn bright
    m.box(3, 7, -1, 4, 8, 0, "METAL_DARK")                  # the horn, within its block
    m.set_pivot(0, 0, 0)
    return _within_block(m)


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
    """A training dummy: a straw figure tied to a post, as tall as a villager, a sack for a head."""
    m = Model("dummy")
    m.box(-1, 0, -1, 0, 16, 0, "WOOD_DARK")                 # the post
    m.box(-3, 0, -3, 2, 0, 2, "WOOD_DARK")                  # its foot
    m.box(-3, 6, -2, 2, 13, 1, "STRAW")                     # the straw body
    m.paint(-3, 9, -2, 2, 9, 1, "TERRACOTTA")               # tied round the middle
    m.box(-5, 11, -1, 4, 12, 0, "STRAW_SHADE")              # arms out, within its block
    m.box(-2, 14, -2, 1, 17, 1, "SACK")                     # the sack head
    m.paint(-2, 17, -2, 1, 17, 1, "SACK_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def apprenticebench():
    """A small bench to practise at: a low planked top with a few offcuts and a practice piece."""
    m = Model("apprenticebench")
    for x in (-4, 2):
        for z in (-4, 2):
            m.box(x, 0, z, x + 1, 6, z + 1, "WOOD_DARK")
    m.box(-5, 7, -5, 4, 8, 4, "WOOD")
    m.planks(-5, 7, -5, 4, 8, 4, along="x")
    m.box(-3, 9, -2, -1, 9, 1, "WOOD_LIGHT")               # a practice piece
    m.set_pivot(0, 0, 0)
    return _within_block(m)


def villagehearth():
    """The village's stone hearth: a ring of big square stones round a log fire, the landmark of a hamlet."""
    m = Model("villagehearth")
    for (x0, z0) in ((-5, -5), (2, -5), (-5, 2), (2, 2), (-2, -5), (-2, 3), (-5, -1), (2, -1)):
        m.box(x0, 0, z0, x0 + 2, 2, z0 + 1 if z0 in (-5, 3) else z0 + 2, "STONE")
    m.bevel(only={"STONE"})
    m.box(-2, 0, -2, 1, 0, 1, "CHARCOAL")                   # the ash bed
    m.box(-2, 1, -1, 1, 1, 0, "WOOD_DARK")                  # logs
    m.box(-1, 1, -2, 0, 1, 1, "WOOD_DARK")
    m.box(-1, 2, -1, 0, 3, 0, "FLAME_2")                    # the fire
    m.box(0, 4, -1, 0, 4, -1, "FLAME_1")
    m.set_pivot(0, 0, 0)
    return _within_block(m)


def shrine():
    """A little shrine: a stone plinth, a brick niche with a honey-coloured lamp, a stepped
    tiled roof, two blocks tall."""
    m = Model("shrine")
    m.box(-5, 0, -5, 4, 2, 4, "STONE")                      # plinth
    m.bevel(only={"STONE"})
    m.box(-4, 3, -4, 3, 12, 3, "STONE_LIGHT")               # the body
    m.clear(-2, 5, 2, 1, 10, 3)                             # the niche, open at the front
    m.box(-1, 5, 1, 0, 6, 1, "HONEY")                       # a lamp in it
    m.box(-1, 7, 1, 0, 7, 1, "FLAME_1")
    for i, y in enumerate(range(13, 18)):                   # a stepped roof
        m.box(-5 + i, y, -5 + i, 4 - i, y, 4 - i, "TERRACOTTA_DARK" if i % 2 == 0 else "TERRACOTTA")
    m.box(-1, 18, -1, 0, 19, 0, "HONEY")                    # a finial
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


def chair():
    """A chair a block wide: the seat at a villager's hip (its cushion's top 0.9 up), a cushion in
    the accent colour, a slatted back up to 1.8 that the sitter's back keeps clear of."""
    m = Model("chair")
    for x in (-4, 3):
        for z in (-4, 3):
            m.box(x, 0, z, x + 1, 5, z + 1, "WOOD_DARK")      # legs
    m.box(-4, 6, -4, 4, 7, 4, "WOOD")                       # thick seat
    m.planks(-4, 6, -4, 4, 7, 4, along="z", edge="WOOD_LIGHT")
    for x in (-4, 3):                                       # back posts
        m.box(x, 8, -4, x + 1, 17, -4, "WOOD_DARK")
    for x in (-1, 0):
        m.box(x, 8, -4, x, 15, -4, "WOOD")                  # a centre slat, two wide
    m.box(-4, 16, -4, 4, 17, -4, "WOOD")                    # the top rail
    m.paint(-4, 17, -4, 4, 17, -4, "WOOD_LIGHT")
    m.box(-3, 8, -3, 3, 8, 3, "CLOTH")                      # the cushion (the accent colour)
    m.bevel(only={"WOOD_DARK"})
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








ITEMS = [log, plank, stone, grain, flour, bread, berries, apple, orange, coal, copperore, ironore, goldore, wheelbarrow, stew, applepie,
         axe_item, pickaxe_item, hoe_item, saw_item, ladle_item, herbs_item, herbaltea_item, clay_item,
         ironbar, copperbar, ironpickaxe, ironaxe, sword, stonebrick, hammer, chisel, tinore, silverore, bronzebar, darkstone, sandstone, mushroom_item, lantern_item, carrot_item, turnip_item, corn_item, pumpkin_item, flax_item, dye_item, sapling_item, fishingrod_item, fish_item, roastfish_item, honey_item, wax_item, candle_item, crook_item, wool_item, meat_item, snare_item, bow_item, shield_item, bandage_item, helmet_item, vest_item, trophy_item, compass_item,
         claybrick_item, vase_item, pot_item, cloth_item, spindle_item, spatula_item, smoker_item]
FURNITURE = [workbench, oven, oven_fire, bed, bed_pillow, bed_blanket, bed_cross, table, chair, chest, crate, strongbox, coins, rug, flowerpot, lamp, stall, forge, anvil, masonbench, dummy, apprenticebench, villagehearth, shrine, lamppost, beehive, gate, watchtower, trap, trophystand, statue, fountain, loom, kiln, vase_part, clothbanner,
             window_frame, lambda: window_shutter(-1), lambda: window_shutter(1),
             lambda: door_leaf(-1), lambda: door_leaf(1), lambda: door_jamb(-1), lambda: door_jamb(1), door_lintel]


# Metal on furniture is the items' blue-grey iron, never a neutral grey.
_IRON = {"METAL_LIGHT": "IRON_LIGHT", "METAL": "IRON", "METAL_DARK": "IRON_DARK"}


def _ironed(m):
    from voxlib import INDEX, NAME
    for p, col in m.v.items():
        if NAME.get(col) in _IRON:
            m.v[p] = INDEX[_IRON[NAME[col]]]
    return m


def groups():
    return [("items", [f() for f in ITEMS]), ("furniture", [_ironed(f()) for f in FURNITURE])]
