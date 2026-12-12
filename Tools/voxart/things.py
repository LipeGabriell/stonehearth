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
    m.bevel(only={"WOOD_DARK"})            # worn top edges, no specks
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
    m.box(-3, 0, -1, -3, 1, 1, "STONE")
    m.box(3, 0, -1, 3, 1, 0, "STONE")
    m.clear(2, 2, 2, 2, 2, 2)
    m.bevel(only={"STONE"})                # one stone colour, its top edges worn lighter
    m.set_pivot(0, 0, 0)
    return m


def coal():
    """Lumps of coal in a little heap: big square lumps, a lighter one catching the light."""
    m = Model("coal")
    m.box(-2, 0, -2, 2, 1, 2, "COAL")
    m.box(-1, 2, -2, 2, 3, 0, "COAL")
    m.box(-2, 2, 1, 0, 2, 2, "COAL_LIGHT")
    m.box(3, 0, -1, 3, 1, 1, "COAL_LIGHT")
    m.box(-3, 0, 0, -3, 0, 1, "COAL")
    m.set_pivot(0, 0, 0)
    return m


def _ore_lump(name, ore, shade):
    """A lump broken out of a vein: grey rock with big square chunks of ore showing on it."""
    m = Model(name)
    m.box(-2, 0, -2, 2, 2, 2, "STONE")
    m.box(-1, 3, -1, 1, 3, 1, "STONE")
    m.box(-3, 0, -1, -3, 1, 1, "STONE_DARK")
    m.box(3, 0, 0, 3, 1, 1, "STONE")
    m.box(0, 1, -2, 1, 2, -2, ore)        # front
    m.box(-2, 0, 1, -2, 1, 2, shade)      # side
    m.box(0, 2, 0, 1, 3, 1, ore)          # top
    m.box(2, 0, 1, 2, 1, 2, shade)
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
    m.box(-2, 0, -2, 2, 2, 2, "COAL_LIGHT")
    m.box(-1, 3, -1, 1, 3, 1, "COAL_LIGHT")
    m.box(-3, 0, -1, -3, 1, 1, "COAL_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def sandstone():
    m = Model("sandstone")
    m.box(-2, 0, -2, 2, 2, 2, "STRAW_SHADE")
    m.box(-1, 3, -1, 1, 3, 1, "STRAW_SHADE")
    m.box(3, 0, -1, 3, 1, 0, "STRAW_SHADE")
    m.bevel(only={"STRAW_SHADE"})
    m.set_pivot(0, 0, 0)
    return m


def mushroom_item():
    m = Model("mushroom")
    for (x, z) in ((-1, 0), (1, 1), (0, -1)):
        m.box(x, 0, z, x, 1, z, "CREAM_SHADE")
        m.box(x - 1, 2, z - 1, x + 1, 2, z + 1, "TERRACOTTA_DARK")
        m.set(x, 3, z, "TERRACOTTA")
    m.set_pivot(0, 0, 0)
    return m


def carrot_item():
    m = Model("carrot")
    for i, (x, z) in enumerate(((-1, -1), (1, 0), (-1, 1))):
        m.box(x, 0, z, x + 1, 0, z, "CARROT")
        m.set(x + 2 if i != 1 else x - 1, 0, z, "LEAF")
    m.set_pivot(0, 0, 0)
    return m


def turnip_item():
    m = Model("turnip")
    for (x, z) in ((-1, -1), (1, 1)):
        m.box(x, 0, z, x + 1, 1, z + 1, "TURNIP")
        m.box(x, 2, z, x + 1, 2, z + 1, "TURNIP_TOP")
        m.set(x, 3, z, "LEAF")
    m.set_pivot(0, 0, 0)
    return m


def corn_item():
    m = Model("corn")
    for (x, z) in ((-2, -1), (-2, 1), (1, 0)):
        m.box(x, 0, z, x + 2, 0, z, "CORN")
        m.set(x + 3, 0, z, "CORN_HUSK")
    m.set_pivot(0, 0, 0)
    return m


def pumpkin_item():
    m = Model("pumpkin")
    m.box(-2, 0, -2, 2, 2, 2, "PUMPKIN")
    m.paint(-2, 0, -2, 2, 0, 2, "PUMPKIN_DARK", where="PUMPKIN")
    m.set(0, 3, 0, "WOOD_DARK")
    m.set_pivot(0, 0, 0)
    return m


def flax_item():
    m = Model("flax")
    m.box(-2, 0, -1, 2, 1, 1, "STRAW")
    m.box(-1, 0, -1, -1, 1, 1, "SACK")
    m.box(3, 1, -1, 3, 1, 1, "FLAX_FLOWER")
    m.set_pivot(0, 0, 0)
    return m


def dye_item():
    m = Model("dye")
    m.box(-1, 0, -1, 1, 2, 1, "CLAY")
    m.box(-1, 3, -1, 1, 3, 1, "DYE_FLOWER")
    m.set_pivot(0, 0, 0)
    return m


def sapling_item():
    m = Model("sapling")
    m.box(-1, 0, -1, 1, 1, 1, "SACK")                          # root ball in sacking
    m.box(0, 2, 0, 0, 5, 0, "BARK")
    m.box(-1, 4, -1, 1, 5, 0, "OAK_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def fishingrod_item():
    m = Model("fishingrod")
    m.box(-6, 0, 0, -4, 0, 0, "WOOD_DARK")
    m.box(-3, 0, 0, 6, 0, 0, "WOOD_LIGHT")
    m.box(6, 0, 1, 6, 0, 2, "WHITE_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def fish_item(name="fish", body="SKY", dark="SKY_DARK"):
    m = Model(name)
    for i, (x, z) in enumerate(((-1, -1), (0, 1))):
        m.box(x - 2, 0, z, x + 1, 1, z, body)
        m.box(x - 2, 0, z, x + 1, 0, z, dark)
        m.box(x + 2, 0, z, x + 2, 1, z, dark)                 # tail
        m.set(x - 2, 1, z, "INK")                             # eye
    m.set_pivot(0, 0, 0)
    return m


def roastfish_item():
    return fish_item("roastfish", "CRUST", "CLAY_DARK")


def honey_item():
    m = Model("honey")
    m.box(-2, 0, -2, 1, 3, 1, "CLAY")                         # a clay pot
    m.box(-2, 4, -2, 1, 4, 1, "HONEY")
    m.box(-1, 5, -1, 0, 5, 0, "SACK")
    m.set_pivot(0, 0, 0)
    return m


def wax_item():
    m = Model("wax")
    m.box(-2, 0, -2, 1, 1, 1, "STRAW_LIGHT")
    m.box(-1, 2, -1, 0, 2, 0, "STRAW_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def candle_item():
    m = Model("candle")
    for x in (-1, 1):
        m.box(x, 0, 0, x, 3, 0, "WHITE")
        m.set(x, 4, 0, "FLAME_1")
    m.set_pivot(0, 0, 0)
    return m


def crook_item():
    m = Model("crook")
    m.box(-6, 0, 0, 4, 0, 0, "WOOD")
    m.box(5, 0, 0, 5, 0, 2, "WOOD")
    m.set(4, 0, 2, "WOOD_DARK")
    m.set_pivot(0, 0, 0)
    return m


def wool_item():
    m = Model("wool")
    m.box(-2, 0, -2, 1, 2, 1, "FUR_CREAM")
    m.box(-1, 3, -1, 0, 3, 0, "FUR_CREAM")
    m.set_pivot(0, 0, 0)
    return m


def meat_item():
    m = Model("meat")
    m.box(-2, 0, -1, 1, 1, 1, "TERRACOTTA")
    m.box(2, 0, 0, 3, 0, 0, "WHITE")                         # the bone
    m.set_pivot(0, 0, 0)
    return m


def snare_item():
    m = Model("snare")
    m.box(-2, 0, -2, 1, 0, 1, "STRAW")
    m.box(-1, 0, -1, 0, 0, 0, "STRAW_SHADE")
    m.box(2, 0, -1, 2, 3, -1, "WOOD_DARK")
    m.set_pivot(0, 0, 0)
    return m


def bow_item():
    m = Model("bow")
    m.box(-1, 0, 0, 1, 0, 0, "LEATHER")
    m.box(2, 0, 0, 5, 0, 0, "WOOD"); m.box(-5, 0, 0, -2, 0, 0, "WOOD")
    m.box(-5, 0, 1, 5, 0, 1, "WHITE_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def shield_item():
    m = Model("shield")
    m.box(-3, 0, -3, 2, 0, 2, "WOOD")
    m.box(-3, 0, -3, 2, 0, -3, "METAL"); m.box(-3, 0, 2, 2, 0, 2, "METAL")
    m.box(-1, 1, -1, 0, 1, 0, "METAL_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def bandage_item():
    m = Model("bandage")
    m.box(-2, 0, -1, 1, 1, 1, "WHITE")
    m.box(-1, 2, 0, 0, 2, 0, "WHITE_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def helmet_item():
    m = Model("helmet")
    m.box(-3, 0, -3, 2, 2, 2, "METAL")
    m.box(-2, 3, -2, 1, 3, 1, "METAL_LIGHT")
    m.box(-3, 0, 2, 2, 0, 2, "METAL_DARK")
    m.set_pivot(0, 0, 0)
    return m


def vest_item():
    m = Model("vest")
    m.box(-3, 0, -1, 2, 1, 1, "FUR_LIGHT")
    m.box(-3, 2, -1, -2, 2, 1, "FUR_LIGHT"); m.box(1, 2, -1, 2, 2, 1, "FUR_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def trophy_item():
    m = Model("trophy")
    m.box(0, 0, 0, 0, 6, 0, "WOOD_DARK")
    m.box(1, 3, 0, 4, 6, 0, "TERRACOTTA_DARK")
    m.box(2, 4, 0, 3, 5, 0, "INK")
    m.set_pivot(0, 0, 0)
    return m


def compass_item():
    m = Model("compass")
    m.box(-2, 0, -2, 1, 0, 1, "BRONZE" if False else "HONEY_DARK")
    m.box(-1, 1, -1, 0, 1, 0, "CREAM")
    m.set(0, 1, -1, "TERRACOTTA_DARK")
    m.set_pivot(0, 0, 0)
    return m


def clay_item():
    """A lump of river clay, reddish and wet."""
    m = Model("clay")
    m.box(-2, 0, -2, 1, 1, 1, "CLAY")
    m.box(-1, 2, -1, 1, 2, 0, "CLAY_DARK")
    m.set_pivot(0, 0, 0)
    return m


def claybrick_item():
    """Three fired clay bricks, stacked crosswise."""
    m = Model("claybrick")
    m.box(-3, 0, -2, 2, 1, -1, "TERRACOTTA"); m.box(-3, 0, 1, 2, 1, 2, "TERRACOTTA")
    m.box(-1, 2, -3, 0, 3, 2, "TERRACOTTA_DARK")
    m.set_pivot(0, 0, 0)
    return m


def vase_item():
    """A small fired vase with a painted band."""
    m = Model("vase")
    m.box(-2, 0, -2, 1, 3, 1, "TERRACOTTA")
    m.box(-2, 2, -2, 1, 2, 1, "DYE_FLOWER")
    m.box(-1, 4, -1, 0, 5, 0, "TERRACOTTA_DARK")
    m.set_pivot(0, 0, 0)
    return m


def pot_item():
    """A lidded clay pot for keeping food."""
    m = Model("pot")
    m.box(-2, 0, -2, 1, 3, 1, "CLAY")
    m.box(-2, 4, -2, 1, 4, 1, "CLAY_DARK")
    m.set(0, 5, 0, "CLAY_DARK")
    m.set_pivot(0, 0, 0)
    return m


def cloth_item():
    """A folded bolt of cloth."""
    m = Model("cloth")
    m.box(-3, 0, -2, 2, 2, 1, "CREAM")
    m.box(-3, 1, -2, 2, 1, 1, "CREAM_SHADE")
    m.box(-3, 0, 1, 2, 2, 1, "CLOTH_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def spindle_item():
    """The weaver's spindle (their talisman), lying down."""
    m = Model("spindle")
    m.box(-3, 0, 0, 3, 0, 0, "WOOD_LIGHT")
    m.box(-2, 0, -1, -2, 1, 1, "WOOD_DARK")
    m.box(0, 0, -1, 2, 1, 1, "FUR_CREAM")
    m.set_pivot(0, 0, 0)
    return m


def spatula_item():
    """The potter's wooden rib (their talisman)."""
    m = Model("spatula")
    m.box(-3, 0, 0, 1, 0, 0, "WOOD")
    m.box(2, 0, -1, 3, 0, 1, "WOOD_LIGHT")
    m.set(3, 1, 0, "CLAY")
    m.set_pivot(0, 0, 0)
    return m


def smoker_item():
    """The beekeeper's smoker (their talisman): a tin can with a spout and leather bellows."""
    m = Model("smoker")
    m.box(-1, 0, -1, 1, 3, 1, "METAL")
    m.box(0, 4, 0, 0, 5, 0, "METAL_DARK")
    m.box(-3, 0, -1, -2, 2, 1, "LEATHER")
    m.set_pivot(0, 0, 0)
    return m


def bronzebar():
    m = Model("bronzebar")
    m.box(-3, 0, -2, 3, 1, -1, "BRONZE_DARK")
    m.box(-3, 0, 1, 3, 1, 2, "BRONZE_DARK")
    m.box(-2, 2, -1, 2, 3, 1, "BRONZE")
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
    m.box(-1, 1, 6, 0, 3, 7, "METAL_DARK")                  # its hub
    m.set_pivot(0, 0, 0)
    return m


def stew():
    """A wooden bowl of stew: a square bowl, the stew in it with chunks of apple and grain."""
    m = Model("stew")
    m.box(-3, 0, -3, 3, 2, 3, "WOOD")
    m.clear(-2, 1, -2, 2, 2, 2)
    m.paint(-3, 2, -3, 3, 2, 3, "WOOD_LIGHT", where="WOOD")
    m.box(-2, 1, -2, 2, 1, 2, "CRUST")                       # the stew
    m.box(-1, 2, -1, 0, 2, 0, "APPLE_RED")                    # chunks
    m.box(1, 2, 0, 1, 2, 1, "WHEAT")
    m.set_pivot(0, 0, 0)
    return m


def applepie():
    """An apple pie: a thick golden crust with a lattice on top and red filling showing."""
    m = Model("applepie")
    m.box(-3, 0, -3, 3, 2, 3, "CRUST")
    m.box(-2, 2, -2, 2, 2, 2, "APPLE_RED_DARK")              # the filling
    for x in (-2, 0, 2):
        m.box(x, 3, -2, x, 3, 2, "BREAD")                     # the lattice
    m.box(-2, 3, 0, 2, 3, 0, "BREAD")
    m.set_pivot(0, 0, 0)
    return m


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


def grain():
    """A bale of wheat, tied twice."""
    m = Model("grain")
    m.box(-3, 0, -2, 3, 4, 2, "WHEAT")
    m.box(-3, 0, -2, 3, 0, 2, "WHEAT_DARK")
    for x in (-3, 3):
        m.paint(x, 0, -2, x, 4, 2, "STRAW_LIGHT")              # cut ends
    for x in (-1, 1):
        m.paint(x, 0, -2, x, 4, 2, "TERRACOTTA")               # the ties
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


def bed_cross():
    """The infirmary's mark: a green cross painted on the outer face of the foot board."""
    m = Model("bed_cross")
    m.box(34, 3, 4, 34, 7, 5, "SAGE_DARK")
    m.box(34, 4, 2, 34, 5, 7, "SAGE_DARK")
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


def chest():
    """A wooden chest two blocks wide (along +x from its anchor) and a block and a half tall:
    upright boards in two tones, darker corner posts, two iron straps over the body and the lid,
    a lid with a worn lip, and a clasp on the front (+z)."""
    m = Model("chest")
    m.box(-4, 0, -4, 13, 10, 3, "WOOD")
    m.planks(-4, 0, -4, 13, 10, 3, along="z", edge=None)    # upright boards
    for x in (-4, 13):
        for z in (-4, 3):
            m.box(x, 0, z, x, 10, z, "WOOD_DARK")           # corner posts
    m.box(-5, 11, -5, 14, 13, 4, "WOOD_LIGHT")              # the lid, overhanging
    m.planks(-5, 11, -5, 14, 13, 4, along="x", tones=("WOOD_LIGHT", "WOOD"), edge=None)
    _round_edges(m, -5, 13, -5, 14, 13, 4)
    for x0 in (-1, 9):                                      # iron straps, two voxels wide
        m.strap(x0, 0, -5, x0 + 1, 13, 4, "METAL_DARK")
    m.box(3, 8, 5, 6, 11, 5, "METAL")                       # the clasp
    m.box(4, 8, 5, 5, 9, 5, "METAL_DARK")
    m.set_pivot(0, 0, 0)
    return m


def strongbox():
    """The village's strongbox: a squat iron-banded box, its lid flat to carry coin piles."""
    m = Model("strongbox")
    m.box(-4, 0, -3, 4, 5, 3, "WOOD_DARK")
    m.box(-4, 5, -3, 4, 5, 3, "WOOD_DEEP")
    for x in (-4, 4):
        m.box(x, 0, -3, x, 5, 3, "METAL_DARK")               # iron sides
    m.strap(-3, 2, -3, 3, 3, 3, "METAL_DARK")               # one band round it, two voxels wide
    m.box(-1, 2, 4, 1, 3, 4, "METAL")                        # the lock
    m.box(0, 2, 4, 0, 2, 4, "CHARCOAL")
    m.set_pivot(0, 0, 0)
    return _within_block(m)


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


def lantern_item():
    m = Model("lantern")
    m.box(-1, 0, -1, 1, 0, 1, "METAL_DARK")
    for x in (-1, 1):
        for z in (-1, 1):
            m.box(x, 1, z, x, 2, z, "METAL_DARK")
    m.box(0, 1, 0, 0, 2, 0, "FLAME_2")
    m.box(-1, 3, -1, 1, 3, 1, "METAL")
    m.set(0, 4, 0, "METAL_DARK")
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


def ironbar():
    m = Model("ironbar")
    m.box(-3, 0, -2, 3, 1, -1, "METAL_DARK")
    m.box(-3, 0, 1, 3, 1, 2, "METAL_DARK")
    m.box(-2, 2, -1, 2, 3, 1, "METAL")
    m.set_pivot(0, 0, 0)
    return m


def copperbar():
    m = Model("copperbar")
    m.box(-3, 0, -2, 3, 1, -1, "TERRACOTTA_DARK")
    m.box(-3, 0, 1, 3, 1, 2, "TERRACOTTA_DARK")
    m.box(-2, 2, -1, 2, 3, 1, "TERRACOTTA")
    m.set_pivot(0, 0, 0)
    return m


def stonebrick():
    m = Model("stonebrick")
    m.box(-3, 0, -2, 0, 1, 2, "STONE")
    m.box(1, 0, -2, 3, 1, 2, "STONE_LIGHT")
    m.box(-2, 2, -2, 2, 3, 2, "STONE")
    m.set_pivot(0, 0, 0)
    return m


def _tool_bundle(name, head):
    """An iron tool lying on the ground: a wooden handle and a chunky iron head."""
    m = Model(name)
    m.box(-4, 0, -1, 4, 1, 0, "WOOD")
    for (x0, y0, z0, x1, y1, z1) in head:
        m.box(x0, y0, z0, x1, y1, z1, "METAL")
    m.set_pivot(0, 0, 0)
    return m


def ironpickaxe():
    return _tool_bundle("ironpickaxe", [(3, 0, -4, 4, 1, 3)])


def ironaxe():
    return _tool_bundle("ironaxe", [(3, 0, -1, 5, 1, 3)])


def sword():
    m = Model("sword")
    m.box(-5, 0, -1, 2, 1, 0, "METAL_LIGHT")                # blade
    m.box(3, 0, -3, 3, 1, 2, "METAL_DARK")                   # guard
    m.box(4, 0, -1, 6, 1, 0, "LEATHER")                      # grip
    m.set_pivot(0, 0, 0)
    return m


def hammer():
    return _tool_bundle("hammer", [(3, 0, -2, 5, 2, 1)])


def chisel():
    m = Model("chisel")
    m.box(-3, 0, -1, 1, 1, 0, "WOOD")
    m.box(2, 0, -1, 4, 1, 0, "METAL")
    m.set_pivot(0, 0, 0)
    return m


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


ITEMS = [log, plank, stone, grain, flour, bread, berries, apple, orange, coal, copperore, ironore, goldore, wheelbarrow, stew, applepie,
         ironbar, copperbar, ironpickaxe, ironaxe, sword, stonebrick, hammer, chisel, tinore, silverore, bronzebar, darkstone, sandstone, mushroom_item, lantern_item, carrot_item, turnip_item, corn_item, pumpkin_item, flax_item, dye_item, sapling_item, fishingrod_item, fish_item, roastfish_item, honey_item, wax_item, candle_item, crook_item, wool_item, meat_item, snare_item, bow_item, shield_item, bandage_item, helmet_item, vest_item, trophy_item, compass_item,
         clay_item, claybrick_item, vase_item, pot_item, cloth_item, spindle_item, spatula_item, smoker_item]
FURNITURE = [workbench, oven, oven_fire, bed, bed_pillow, bed_blanket, bed_cross, table, chair, chest, crate, strongbox, coins, rug, flowerpot, lamp, stall, forge, anvil, masonbench, dummy, apprenticebench, villagehearth, shrine, lamppost, beehive, gate, watchtower, trap, trophystand, statue, fountain, loom, kiln, vase_part, clothbanner,
             window_frame, lambda: window_shutter(-1), lambda: window_shutter(1),
             lambda: door_leaf(-1), lambda: door_leaf(1), lambda: door_jamb(-1), lambda: door_jamb(1), door_lintel]


def groups():
    return [("items", [f() for f in ITEMS]), ("furniture", [f() for f in FURNITURE])]
