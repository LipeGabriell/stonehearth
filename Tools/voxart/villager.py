"""
The villager in voxel art, in separate parts so the game can animate them freely: a big head
(and a closed-eyes head for blinking and sleep), layered hair styles, beard and hats on the
head; a torso per outfit; and floating mitten hands and boots, with no arms or legs between.

Body plan, in model voxels (a tenth of a block), feet at 0:
  boots 0..4 (5 wide, 7 long), floating under the body;
  torso 5..15 (11 wide, 8 deep), trousers at the bottom, sleeves capping the shoulders;
  hands 5x5x5, floating at the sides around 6..11;
  head 15..28 (15 wide, 13 tall, 14 deep), hair two voxels more: about 30, 3 blocks.

Pivots: the head and everything worn on it share the neck (bottom centre of the head); the
torso its bottom centre; hands and boots their centres; tools the grip, pointing forward (+z).
"""
from voxlib import Model

HX, HTOP, HBACK, HFRONT = 7, 12, -7, 6   # head box: x -7..7, y 0..12, z -7..6


# ---------------------------------------------------------------------------- head

def head(closed=False):
    m = Model("head_closed" if closed else "head")
    m.box(-HX, 0, HBACK, HX, HTOP, HFRONT, "SKIN")
    # Round it a little: bevel the vertical edges and the bottom ring.
    for x in (-HX, HX):
        for z in (HBACK, HFRONT):
            m.clear(x, 0, z, x, HTOP, z)
    m.clear(-HX, 0, HBACK, HX, 0, HBACK)
    m.clear(-HX, 0, HBACK, -HX, 0, HFRONT)
    m.clear(HX, 0, HBACK, HX, 0, HFRONT)
    m.paint(-HX, 0, HBACK, HX, 1, HFRONT, "SKIN_SHADE")   # under the chin
    for x in (-HX - 1, HX + 1):                           # ears
        m.box(x, 5, -2, x, 7, -1, "SKIN")
        m.set(x, 5, -2, "SKIN_SHADE")
    f = HFRONT
    for sx in (-1, 1):
        x0, x1 = (3, 4) if sx > 0 else (-4, -3)
        if closed:
            # Happy closed eyes: a little "^".
            m.set(sx * 2, 5, f, "EYE")
            m.box(x0, 6, f, x1, 6, f, "EYE")
            m.set(sx * 5, 5, f, "EYE")
        else:
            m.box(x0, 4, f, x1, 7, f, "EYE")
        m.set(sx * 5, 3, f, "SKIN_BLUSH")
    m.set_pivot(0, 0, 0)
    return m


# ---------------------------------------------------------------------------- hair

# The hair shell lies in the two layers around the head box.
SHELL = (-HX - 2, HX + 2, HBACK - 2, HFRONT + 1)


def _in_head(x, y, z):
    return -HX <= x <= HX and 0 <= y <= HTOP and HBACK <= z <= HFRONT


def _shell(m, back_from, side_from, front_from, top=2, thickness=1, hatted=False):
    """Hair around the head: down to back_from at the back, side_from at the sides, and a
    fringe whose bottom edge is front_from (a function of x) at the front."""
    x0, x1, z0, z1 = -HX - thickness, HX + thickness, HBACK - thickness, HFRONT + 1
    ymax = HTOP + top
    if hatted:
        ymax = HTOP - 1
    for x in range(x0, x1 + 1):
        for z in range(z0, z1 + 1):
            for y in range(-6, ymax + 1):
                if _in_head(x, y, z):
                    continue
                # Rounded: the shell is thinner where it would make square corners.
                dx = max(0, abs(x) - HX)
                dz = max(0, (HBACK - z) if z < HBACK else (z - HFRONT))
                dy = max(0, y - HTOP)
                if dx + dz + dy > thickness + (1 if dy == 0 else 0):
                    continue
                if dy >= 2 and (abs(x) > HX - 1 or z < HBACK + 1 or z > HFRONT - 1):
                    continue
                front = z > HFRONT
                side = abs(x) > HX
                back = z < HBACK
                if not (front or side or back) and y <= HTOP:
                    continue  # never under the head
                if front:
                    if y < front_from(x):
                        continue
                elif back:
                    if y < back_from:
                        continue
                elif side:
                    if y < side_from or (y < 8 and -3 <= z <= 0):  # keep the ears clear
                        continue
                m.set(x, y, z, "HAIR")


def _fringe_jagged(x):
    # A ragged fringe, longer at one side, with a parting.
    pattern = {-7: 8, -6: 8, -5: 9, -4: 9, -3: 8, -2: 9, -1: 10, 0: 11, 1: 9, 2: 9, 3: 10, 4: 9, 5: 9, 6: 8, 7: 9}
    return pattern.get(x, 9)


def _hair_texture(m, seed):
    # Strands as a painted pattern (the style guide: no specks): a darker strand every third
    # column down the back and sides, and the crown one tone lighter where the light falls.
    hair, shade, light = 4, 5, 6   # HAIR, HAIR_SHADE, HAIR_LIGHT slots
    for (x, y, z) in list(m.v):
        if m.v[(x, y, z)] != hair:
            continue
        if y >= HTOP + 1 and (x, y + 1, z) not in m.v:
            m.v[(x, y, z)] = light
        elif y <= HTOP and (x + z + seed) % 3 == 0:
            m.v[(x, y, z)] = shade
    return m


HAIR_NAMES = ["short", "long", "bun", "ponytail", "cropped"]


def hair(style, hatted=False):
    name = "hair_" + HAIR_NAMES[style] + ("_hat" if hatted else "")
    m = Model(name)
    if style == 0:
        _shell(m, back_from=3, side_from=7, front_from=_fringe_jagged, hatted=hatted)
    elif style == 1:
        _shell(m, back_from=-6, side_from=0, front_from=_fringe_jagged, hatted=hatted)
        # Locks falling past the shoulders at the back and sides.
        for x in range(-HX - 1, HX + 2):
            m.set(x, -6, HBACK - 2 + (abs(x) % 2), "HAIR")
    elif style == 2:
        _shell(m, back_from=2, side_from=7, front_from=lambda x: 10, hatted=hatted)
        if not hatted:
            m.box(-3, HTOP + 3, -6, 3, HTOP + 6, -1, "HAIR")
            m.box(-2, HTOP + 7, -5, 2, HTOP + 7, -2, "HAIR")
            m.box(-3, HTOP + 3, -1, 3, HTOP + 3, -1, "CLOTH")   # ribbon
    elif style == 3:
        _shell(m, back_from=3, side_from=7, front_from=_fringe_jagged, hatted=hatted)
        m.box(-1, -4, HBACK - 4, 1, 8, HBACK - 3, "HAIR")
        m.box(-2, 8, HBACK - 3, 2, 9, HBACK - 3, "CLOTH")       # the tie
        m.box(-1, -5, HBACK - 3, 1, -5, HBACK - 3, "HAIR")
    else:
        _shell(m, back_from=7, side_from=9, front_from=lambda x: 12, top=1, thickness=1, hatted=hatted)
    m.set_pivot(0, 0, 0)
    return _hair_texture(m, 3 + style)


def beard(name="beard"):
    m = Model(name)
    f = HFRONT + 1
    for x in range(-6, 7):
        bottom = -2 if abs(x) < 4 else -1 if abs(x) < 6 else 1
        m.box(x, bottom, f, x, 3, f, "HAIR")
    for x in (-HX - 1, HX + 1):
        m.box(x, 0, 0, x, 4, f - 1, "HAIR")
    m.box(-3, 3, f + 1, 3, 3, f + 1, "HAIR_SHADE")   # moustache
    m.set_pivot(0, 0, 0)
    return _hair_texture(m, 21)


# ---------------------------------------------------------------------------- hats

def _rounded_box(m, x0, y0, z0, x1, y1, z1, color):
    m.box(x0, y0, z0, x1, y1, z1, color)
    for x in (x0, x1):
        for z in (z0, z1):
            m.clear(x, y0, z, x, y1, z)
    return m


def hat(kind):
    m = Model("hat_" + kind)
    top = HTOP  # the hat sits on the head where the hair stops
    if kind == "farmer":
        # The brim two blocks wide: wide, but a farmer still stands in an open doorway clear of
        # its leaves (the doorway between them is 2.4 blocks).
        _rounded_box(m, -10, top, -10, 10, top, 9, "STRAW")
        m.clear(-10, top, -10, -9, top, -9); m.clear(9, top, -10, 10, top, -9)
        m.clear(-10, top, 8, -9, top, 9); m.clear(9, top, 8, 10, top, 9)
        _rounded_box(m, -6, top + 1, -6, 6, top + 4, 5, "STRAW")
        m.box(-6, top + 1, -6, 6, top + 1, 5, "TERRACOTTA")
        m.clear(-6, top + 1, -6, -6, top + 1, -6)
        for x in range(-10, 11, 3):                       # woven rings on the brim, painted
            m.paint(x, top, -10, x, top, 9, "STRAW_SHADE", where="STRAW")
    elif kind == "miner":
        _rounded_box(m, -9, top, -9, 9, top, 8, "METAL_DARK")
        _rounded_box(m, -8, top + 1, -8, 8, top + 3, 7, "METAL")
        _rounded_box(m, -6, top + 4, -6, 6, top + 4, 5, "METAL")
        m.box(-1, top + 1, 8, 1, top + 2, 8, "HONEY")
        m.box(-2, top + 1, 8, -2, top + 2, 8, "METAL_DARK")
        m.box(2, top + 1, 8, 2, top + 2, 8, "METAL_DARK")
        m.paint(-6, top + 4, -6, 6, top + 4, 5, "METAL_LIGHT", where="METAL")   # its worn crown
    elif kind == "woodcutter":
        _rounded_box(m, -8, top, -8, 8, top + 1, 7, "TERRACOTTA")
        _rounded_box(m, -8, top + 2, -8, 8, top + 4, 7, "TERRACOTTA_DARK")
        _rounded_box(m, -6, top + 5, -6, 6, top + 5, 5, "TERRACOTTA_DARK")
        m.box(-1, top + 6, -1, 1, top + 7, 1, "WHITE")
        for x in range(-8, 9, 2):
            m.paint(x, top + 2, -8, x, top + 4, 7, "BERRY_DARK", where="TERRACOTTA_DARK")
    elif kind == "carpenter":
        _rounded_box(m, -8, top, -8, 8, top + 2, 7, "LEATHER")
        _rounded_box(m, -7, top + 3, -7, 7, top + 3, 6, "LEATHER")
        m.box(-7, top, 8, 7, top, 11, "LEATHER_SHADE")
        m.set(0, top + 3, 0, "LEATHER_SHADE")
    elif kind == "cook":
        _rounded_box(m, -8, top, -8, 8, top + 1, 7, "WHITE")
        _rounded_box(m, -7, top + 2, -7, 7, top + 6, 6, "WHITE")
        _rounded_box(m, -8, top + 6, -8, 8, top + 8, 7, "WHITE")
        _rounded_box(m, -6, top + 9, -6, 6, top + 9, 5, "WHITE")
        m.paint(-8, top + 6, -8, 8, top + 6, 7, "WHITE_SHADE", where="WHITE")  # the band where it puffs out
    elif kind == "mayor":
        # A tall dark hat with a honey band and a little gold buckle: the village's mayor.
        _rounded_box(m, -9, top, -9, 9, top, 8, "CHARCOAL")
        _rounded_box(m, -6, top + 1, -6, 6, top + 6, 5, "CHARCOAL")
        m.box(-6, top + 1, -6, 6, top + 2, 5, "HONEY")
        m.box(-1, top + 1, 6, 1, top + 2, 6, "GOLD_ORE")
        m.clear(-6, top + 1, -6, -6, top + 2, -6)
    elif kind == "trader":
        _rounded_box(m, -11, top, -11, 11, top, 10, "PLUM_DARK")
        _rounded_box(m, -6, top + 1, -6, 6, top + 5, 5, "PLUM_DARK")
        m.box(-6, top + 1, -6, 6, top + 1, 5, "HONEY")
        m.clear(-6, top + 1, -6, -6, top + 1, -6)
        m.box(5, top + 2, 4, 7, top + 7, 4, "CLOTH")      # a feather
    m.set_pivot(0, 0, 0)
    return m


# ---------------------------------------------------------------------------- torso

TX, TTOP, TZ0, TZ1 = 5, 9, -4, 3   # x -5..5, y 0..9, z -4..3


def torso(outfit):
    m = Model("torso_" + outfit)
    _rounded_box(m, -TX, 0, TZ0, TX, TTOP, TZ1, "SHIRT")
    # Trousers at the bottom, then the belt.
    if outfit != "trader":
        _rounded_box(m, -TX, 0, TZ0, TX, 2, TZ1, "PANTS")
        m.paint(-TX, 0, TZ0, TX, 0, TZ1, "PANTS_SHADE")
        m.box(-1, 0, TZ1, 1, 1, TZ1, "PANTS_SHADE")   # the seam between the legs
        _rounded_box(m, -TX, 3, TZ0, TX, 3, TZ1, "BELT")
        m.box(-1, 3, TZ1, 1, 3, TZ1, "BUCKLE")
        m.set(0, 3, TZ1, "BELT")
    # Sleeves capping the shoulders.
    for sx in (-1, 1):
        m.box(sx * (TX + 1), 6, -2, sx * (TX + 1), TTOP, 1, "SHIRT")
        m.box(sx * (TX + 1), 6, -2, sx * (TX + 1), 6, 1, "SHIRT_SHADE")
    # Collar and the neck.
    m.box(-2, TTOP, TZ1, 2, TTOP, TZ1, "SHIRT_LIGHT")
    m.box(-1, TTOP, TZ1, 1, TTOP, TZ1, "SKIN")
    m.set(0, TTOP - 1, TZ1, "SKIN")
    if outfit == "worker":
        m.box(0, 4, TZ1, 0, 6, TZ1, "SHIRT_SHADE")      # buttons line
        m.box(2, 5, TZ1, 3, 6, TZ1, "CLOTH")            # a patch
    elif outfit == "farmer":
        m.box(-3, 3, TZ1, 3, 6, TZ1, "DENIM")
        for x in (-3, 3):
            m.box(x, 7, TZ1, x, TTOP, TZ1, "DENIM")
            m.box(x, 4, TZ0, x, TTOP, TZ0, "DENIM")
            m.set(x, 6, TZ1, "HONEY")
        m.box(-1, 4, TZ1, 1, 5, TZ1, "DENIM_SHADE")     # bib pocket
    elif outfit == "carpenter":
        m.box(-4, 0, TZ1 + 1, 4, 7, TZ1 + 1, "LEATHER")
        m.box(-3, 1, TZ1 + 1, -1, 3, TZ1 + 1, "LEATHER_SHADE")
        m.box(-4, 7, TZ1 + 1, 4, 7, TZ1 + 1, "LEATHER_SHADE")
        m.box(3, 0, TZ1 + 2, 3, 2, TZ1 + 2, "WOOD_DARK")
        m.box(2, 2, TZ1 + 2, 4, 2, TZ1 + 2, "METAL_DARK")
    elif outfit == "cook":
        m.box(-4, 0, TZ1 + 1, 4, 7, TZ1 + 1, "WHITE")
        m.box(-1, 8, TZ1 + 1, 1, 8, TZ1 + 1, "WHITE")
        m.box(-TX, 4, TZ0, TX, 4, TZ0, "WHITE")         # apron strings at the back
    elif outfit == "miner":
        for x0, x1 in ((-TX, -2), (2, TX)):
            m.paint(x0, 4, TZ0, x1, TTOP, TZ1, "STONE_DARK", where="SHIRT")
        m.paint(-TX, 4, TZ0, TX, TTOP, TZ0, "STONE_DARK", where="SHIRT")
        m.box(-TX, 6, TZ1, -2, 6, TZ1, "METAL")
    elif outfit == "woodcutter":
        for y in (5, 7):
            m.paint(-TX - 1, y, TZ0, TX + 1, y, TZ1, "SHIRT_SHADE", where="SHIRT")
        for x in (-4, -1, 2, 5):
            m.paint(x, 4, TZ0, x, TTOP, TZ1, "SHIRT_SHADE", where="SHIRT")
    elif outfit == "trader":
        m.box(-TX, 3, TZ0, TX, 4, TZ1, "CLOTH")         # sash
        m.box(-1, 0, TZ1, 1, 2, TZ1, "SHIRT_SHADE")     # the robe's opening
        m.box(-4, 1, TZ0 - 4, 4, 6, TZ0 - 1, "LEATHER")  # backpack
        m.box(-4, 5, TZ0 - 4, 4, 6, TZ0 - 4, "LEATHER_SHADE")
        m.box(-5, 7, TZ0 - 3, 5, 8, TZ0 - 1, "CLOTH")    # rolled blanket, clear of the head
    m.set_pivot(0, 0, 0)
    return m


# ---------------------------------------------------------------------------- hands and boots

def hand():
    """Right hand: a mitten with marked fingers and the thumb inwards (-x), palm facing in."""
    m = Model("hand")
    _rounded_box(m, -2, -2, -2, 2, 2, 2, "SKIN")
    for z in (-1, 1):                                    # finger lines on the front and top
        m.paint(-2, 2, z, 2, 2, z, "SKIN_SHADE")
        m.paint(-2, -1, z, -2, 2, z, "SKIN_SHADE", where="SKIN")
    m.box(-3, -1, 1, -3, 0, 2, "SKIN")                   # thumb
    m.paint(-2, -2, -2, 2, -2, 2, "SKIN_SHADE")
    m.set_pivot(0, 0, 0)
    return m


def boot():
    """Right boot: a chunky boot, toe forward."""
    m = Model("boot")
    _rounded_box(m, -2, -1, -3, 2, 2, 2, "BOOT")
    m.box(-2, -1, 3, 2, 0, 3, "BOOT")                    # toe
    m.box(-2, -1, -3, 2, -1, 3, "BOOT_SHADE")            # sole
    m.box(-2, 2, -3, 2, 2, 1, "LEATHER")                 # cuff
    m.clear(-2, 2, -3, -2, 2, -3); m.clear(2, 2, -3, 2, 2, -3)
    m.set(0, 1, 2, "BUCKLE")
    m.set_pivot(0, 0, 0)
    return m


# ---------------------------------------------------------------------------- tools

# Tools in the Stonehearth manner (Tools/voxart/GUIA-ESTILO-ITENS.md): a 2 x 2 handle through the
# mitten (x 0..1, y 0..1, so half a voxel off the grip), a lighter grain band along its top, a
# leather grip; a big head that is most of the silhouette, at most four voxels across (x -1..2,
# so it passes beside the hair in the swing) and nothing below y -7 (clear of the ground at the
# end of the stroke). The edge that bites is on -y: that side leads the downward swing.

STONE_HEAD = ("STONE_LIGHT", "STONE", "STONE_DARK")
IRON_HEAD = ("IRON_LIGHT", "IRON", "IRON_DARK")


def _handle(m, z0, z1, wood="WOOD_DARK", grain="WOOD", cap="WOOD_DEEP"):
    """A 2 x 2 handle along z: one tone, a lighter band of grain down its top, a dark butt."""
    m.box(0, 0, z0, 1, 1, z1, wood)
    m.box(0, 1, z0, 0, 1, z1, grain)
    m.box(0, 0, z0, 1, 1, z0, cap)


def _grip(m, z0, z1, leather="LEATHER", band="LEATHER_SHADE"):
    """A leather wrap over the handle, with a darker band at each end."""
    m.box(0, 0, z0, 1, 1, z1, leather)
    m.box(0, 0, z0, 1, 1, z0, band)
    m.box(0, 0, z1, 1, 1, z1, band)


def _profile(m, rows, colour, x0=0, x1=1):
    """Fill a profile in the y-z plane, two voxels thick: rows {y: (z0, z1)}."""
    for y, (z0, z1) in rows.items():
        m.box(x0, y, z0, x1, y, z1, colour)


def tool(kind, metal=None):
    """Held at the grip (the pivot, inside the hand), pointing forward (+z)."""
    m = Model("tool_" + kind)
    if kind == "axe":
        light, base, dark = metal or STONE_HEAD
        _handle(m, -3, 12)
        _grip(m, -2, 2)
        m.box(-1, -1, 9, 2, 2, 11, dark)                       # the eye round the handle
        m.box(-1, 2, 9, 2, 2, 11, base)
        _profile(m, {3: (9, 11), 4: (8, 12), 5: (7, 12), 6: (6, 13), 7: (5, 13), 8: (5, 13)}, base)
        m.box(0, 8, 5, 1, 8, 13, light)                        # the edge, the brightest
        m.box(0, 7, 5, 1, 7, 5, light)
        m.box(0, 7, 13, 1, 7, 13, light)
        m.box(0, -2, 9, 1, -2, 11, dark)                       # the poll
    elif kind == "pickaxe":
        light, base, dark = metal or STONE_HEAD
        _handle(m, -3, 11)
        _grip(m, -2, 2)
        m.box(-1, -1, 9, 2, 2, 11, dark)                       # the eye
        # A long curved point sweeping back towards the hand, a short adze below.
        _profile(m, {3: (9, 11), 4: (9, 11), 5: (8, 10), 6: (7, 9), 7: (6, 8), -2: (9, 12)}, base)
        m.box(0, 7, 6, 1, 7, 7, light)                         # the bright point
        m.box(0, -2, 12, 1, -2, 12, light)                     # and the adze's edge
        m.box(-1, 2, 9, 2, 2, 11, base)
    elif kind == "hoe":
        light, base, dark = metal or STONE_HEAD
        _handle(m, -3, 13)
        _grip(m, -2, 2)
        m.box(0, 2, 12, 1, 2, 13, dark)                        # the neck
        m.box(0, 3, 12, 3, 7, 13, base)                        # a wide flat blade, square to the handle,
        m.box(0, 7, 12, 3, 7, 13, light)                       # reaching out from the hat's brim
        m.box(0, 3, 12, 3, 3, 13, dark)                        # the socket band
    elif kind == "saw":
        light, base, dark = metal or STONE_HEAD
        # The D-shaped wooden handle round the hand, the blade reaching forward, teeth along it.
        m.box(0, -3, -3, 1, 2, 2, "WOOD")
        m.clear(0, -2, -2, 1, 1, 1)                            # the hand's hole
        m.box(0, 2, -3, 1, 2, 2, "WOOD_LIGHT")
        m.box(0, -3, -3, 1, -3, 2, "WOOD_DARK")
        _profile(m, {0: (3, 7), 1: (3, 11), 2: (3, 12), 3: (3, 12), 4: (3, 12), 5: (3, 12)}, base)
        m.box(0, 0, 3, 1, 0, 7, light)                         # the spine catches the light
        for z in range(3, 13):
            m.box(0, 6, z, 1, 6, z, dark if z % 2 else base)   # teeth
        for z in range(4, 13, 2):
            m.clear(0, 6, z, 1, 6, z)
        m.box(0, -2, 2, 1, 1, 2, dark)                         # rivets where blade meets handle
    elif kind == "ladle":
        _handle(m, -3, 6)
        m.box(0, 0, 7, 1, 1, 7, "IRON_DARK")                   # the collar
        m.box(-1, -2, 8, 2, 1, 12, "IRON")                     # the bowl, its mouth up
        m.clear(0, 0, 9, 1, 1, 11)
        m.box(0, -1, 9, 1, -1, 11, "IRON_DEEP")                # inside, the bottom
        m.box(-1, 1, 8, 2, 1, 12, "IRON_LIGHT")                # the rim
        m.clear(0, 1, 9, 1, 1, 11)
        for x in (-1, 2):                                      # rounded: chip the bowl's lower corners
            for z in (8, 12):
                m.clear(x, -2, z, x, -2, z)
    elif kind == "mallet":
        _handle(m, -3, 8)
        _grip(m, -2, 2)
        m.box(-1, -2, 8, 2, 4, 12, "WOOD")                     # a big wooden head
        m.box(-1, -2, 8, 2, -2, 12, "WOOD_LIGHT")              # its worn striking faces
        m.box(-1, 4, 8, 2, 4, 12, "WOOD_LIGHT")
        m.box(-1, -1, 8, 2, -1, 12, "IRON_DARK")               # iron hoops near each face
        m.box(-1, 3, 8, 2, 3, 12, "IRON_DARK")
        for x in (-1, 2):
            for y in (-2, 4):
                for z in (8, 12):
                    m.clear(x, y, z, x, y, z)                  # chipped corners
    elif kind == "rod":
        _grip(m, -3, 2, "LEATHER", "LEATHER_SHADE")            # a long cork-and-leather grip
        m.box(0, 0, -1, 1, 1, 0, "STRAW_SHADE")
        m.box(-1, -2, 1, 1, -1, 2, "IRON_DARK")                # the reel under the grip
        m.box(-1, -2, 1, 1, -2, 1, "IRON")
        m.box(0, 0, 3, 1, 1, 9, "WOOD")                        # the rod, thick near the hand
        m.box(0, 1, 3, 0, 1, 9, "WOOD_LIGHT")
        m.box(0, 1, 10, 0, 1, 16, "WOOD_LIGHT")                # then a thin tip
        m.box(0, 0, 10, 0, 0, 13, "WOOD")
        m.box(0, 2, 16, 0, 3, 16, "CREAM_SHADE")               # the line, caught up at the tip
        m.box(0, 4, 15, 1, 5, 16, "TERRACOTTA_DARK")           # and its float
        m.box(0, 5, 15, 1, 5, 16, "WHITE")
    elif kind == "crook":
        _handle(m, -3, 13, "WOOD", "WOOD_LIGHT", "WOOD_DARK")
        m.box(0, 0, 11, 1, 1, 12, "STRAP")                     # a leather binding under the hook
        # The hook: up, over and down, two thick.
        _profile(m, {0: (14, 14), 1: (14, 15), 2: (14, 15), 3: (14, 15), 4: (14, 15),
                     5: (11, 14), 6: (12, 13)}, "WOOD")
        m.box(0, 3, 11, 1, 4, 11, "WOOD")                      # its end, hanging down
        m.box(0, 6, 12, 1, 6, 13, "WOOD_LIGHT")
        m.box(0, 3, 11, 1, 3, 11, "WOOD_DARK")
    elif kind == "snare":
        _handle(m, -2, 6)                                      # a stake
        m.box(0, 0, -3, 1, 1, -3, "WOOD_LIGHT")                # its sharpened, pale end
        _profile(m, {2: (6, 11), -3: (6, 11)}, "STRAW")        # a loop of cord, wound
        m.box(0, -3, 6, 1, 2, 6, "STRAW")
        m.box(0, -3, 11, 1, 2, 11, "STRAW")
        m.box(0, -3, 6, 1, -3, 11, "STRAW_SHADE")
        m.box(0, 0, 4, 1, 1, 6, "STRAW_SHADE")                 # tied to the stake
    elif kind == "sword":
        light, base, dark = metal or IRON_HEAD
        _grip(m, -2, 1)
        m.box(-1, -1, -3, 2, 2, -3, "HONEY_DARK")              # the pommel
        m.box(0, -2, 2, 1, 3, 2, dark)                         # the cross-guard
        m.box(-1, 0, 2, 2, 1, 2, dark)
        m.box(0, -1, 3, 1, 2, 14, light)                       # the blade: bright edges
        m.box(0, 0, 3, 1, 1, 13, base)                         # its fuller
        m.box(0, 0, 15, 1, 1, 15, light)                       # the point
    elif kind == "bow":
        # A bow with a real bend: the limbs curve back towards the archer (-z) from the wrapped
        # grip and their tips flick forward again (a recurve); the string runs straight. Held a
        # little below the grip's middle, so the lower tip clears the ground in the swing.
        g = 2                                                  # the grip's middle, above the hand
        m.box(0, g - 2, -1, 1, g + 2, 1, "LEATHER")
        m.box(0, g, -1, 1, g, 1, "LEATHER_SHADE")
        for s in (1, -1):
            m.box(0, g + s * 3, -1, 1, g + s * 3, 1, "HONEY")  # brass bands either side
            for y, (z0, z1) in {4: (0, 1), 5: (-1, 0), 6: (-2, -1), 7: (-3, -2)}.items():
                m.box(0, g + s * y, z0, 1, g + s * y, z1, "WOOD_DARK")
                m.box(0, g + s * y, z1, 1, g + s * y, z1, "WOOD")   # the belly catches the light
            m.box(0, g + s * 8, -2, 1, g + s * 8, -2, "WOOD_DEEP")  # the tip, flicked forward
        m.box(0, g - 6, -3, 0, g + 6, -3, "CREAM_SHADE")       # the string
    elif kind == "spindle":                                    # the weaver's: a stick, a whorl, a fat cop of wool
        _handle(m, -3, 12, "WOOD_LIGHT", "CREAM_SHADE", "WOOD")
        m.box(-1, -1, 2, 2, 2, 3, "WOOD_DARK")                 # the whorl
        m.box(-1, -1, 5, 2, 2, 9, "FUR_CREAM")                 # wool wound on
        m.box(0, -1, 4, 1, 2, 4, "FUR_CREAM")
        m.box(0, -1, 10, 1, 2, 10, "FUR_CREAM")
        m.box(-1, 2, 5, 2, 2, 9, "WHITE")                      # its top catches the light
        m.box(-1, 0, 7, 2, 0, 7, "CREAM_SHADE")                # a strand round it
        m.box(0, 1, 13, 1, 1, 13, "IRON_DARK")                 # the hook
    elif kind == "spatula":                                    # the potter's wooden rib, clay on it
        _handle(m, -3, 4, "WOOD", "WOOD_LIGHT", "WOOD_DARK")
        _profile(m, {-2: (6, 10), -1: (5, 11), 0: (5, 11), 1: (5, 11), 2: (5, 11), 3: (6, 10)}, "WOOD_LIGHT")
        m.box(0, 3, 6, 1, 3, 10, "CREAM_SHADE")
        m.box(0, -1, 9, 1, 1, 11, "CLAY")                      # wet clay on the blade
        m.box(0, -1, 9, 1, -1, 9, "CLAY_DARK")
    elif kind == "smoker":                                     # the beekeeper's: bellows, a can, a spout
        _handle(m, -3, 2)
        _grip(m, -2, 1)
        m.box(-1, -1, 3, 2, 2, 5, "LEATHER")                   # the bellows
        m.box(-1, -1, 4, 2, 2, 4, "LEATHER_SHADE")
        m.box(-1, -2, 6, 2, 3, 10, "BRONZE")                   # the can
        m.box(-1, 3, 6, 2, 3, 10, "BRONZE_DARK")               # its lid
        m.box(-1, -2, 8, 2, -2, 8, "BRONZE_DARK")              # a band
        m.box(0, 4, 8, 1, 5, 10, "BRONZE_DARK")                # the spout, up
        m.box(0, 6, 9, 1, 6, 10, "ASH")                        # a puff of smoke
    elif kind == "hammer":                                     # the smith's: iron head, square faces
        light, base, dark = metal or IRON_HEAD
        _handle(m, -3, 10)
        _grip(m, -2, 2)
        m.box(-1, -4, 8, 2, 4, 11, base)
        m.box(-1, -4, 8, 2, -4, 11, light)                     # the striking face
        m.box(-1, 4, 8, 2, 4, 11, dark)                        # the peen
        m.box(-1, 0, 8, 2, 1, 8, dark)
    elif kind == "chisel":                                     # the mason's: a stout wooden grip, an iron blade
        light, base, dark = metal or IRON_HEAD
        m.box(-1, -1, -3, 2, 2, -3, "WOOD_DARK")               # a mushroomed striking end
        _handle(m, -2, 3, "WOOD", "WOOD_LIGHT", "WOOD")
        m.box(0, 0, 4, 1, 1, 4, dark)                          # the ferrule
        _profile(m, {0: (5, 9), 1: (5, 9)}, base)               # a narrow blade
        m.box(0, -1, 10, 1, 2, 10, light)                      # flaring to the cutting edge
        m.box(0, 0, 10, 1, 1, 10, base)
    m.set_pivot(0, 0, 0)
    return m


OUTFITS = ["worker", "farmer", "carpenter", "cook", "miner", "woodcutter", "trader"]
HATS = ["farmer", "miner", "woodcutter", "carpenter", "cook", "trader", "mayor"]
TOOLS = ["axe", "pickaxe", "hoe", "saw", "ladle", "mallet", "rod", "crook", "snare", "sword", "bow", "spindle", "spatula", "smoker"]


def _carve(model, *solids):
    """Drop the voxels another model drawn at the same place already fills: parts stacked on the
    head (hair, beard, hats) sit on it and never inside it."""
    for solid in solids:
        for p in solid.v:
            model.v.pop(p, None)
    return model


def all_models():
    the_head = head()
    # With long hair the locks cover the sideburns: a beard cut back to sit beside them.
    models = [the_head, head(closed=True), _carve(beard(), the_head),
              _carve(beard("beard_long"), the_head, hair(1), hair(1, hatted=True)), hand(), boot(),
              hand().mirrored("hand_left"), boot().mirrored("boot_left")]
    hats = [_carve(hat(k), the_head) for k in HATS]
    models += [_carve(hair(s), the_head) for s in range(5)]
    models += [_carve(hair(s, hatted=True), the_head, *hats) for s in range(5)]
    models += hats
    models += [torso(o) for o in OUTFITS]
    models += [tool(t) for t in TOOLS]
    return models
