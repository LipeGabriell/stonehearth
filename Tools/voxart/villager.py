"""
The villager in voxel art, in separate parts so the game can animate them freely: a big head
(and a closed-eyes head for blinking and sleep), layered hair styles, beard and hats on the
head; a torso per outfit; and floating mitten hands and boots, with no arms or legs between.

Body plan, in model voxels (a tenth of a block), feet at 0, in hearthling proportions (about
two heads tall, the head and hands big, the body and feet small):
  boots 0..4 (5 wide, 7 long), floating under the body;
  torso 5..14 (9 wide, 7 deep): short trousers, a tunic's hem flaring over them, the belt, the
  chest with shoulder caps and a collar standing out; the outfit's layer over it;
  hands 5x5x5, floating at the hips;
  head 14..25 (13 wide, 11 tall, 12 deep), hair three voxels more in a domed crown: about 2.8
  blocks.
Gear in sockets (VillagerModel.Gear): a helmet instead of the hat (the hair hidden), the vest
as a torso of its own, a shield in the left hand, a quiver on the back.

Pivots: the head and everything worn on it share the neck (bottom centre of the head); the
torso its bottom centre; hands and boots their centres; tools the grip, pointing forward (+z).
"""
from voxlib import Model

HX, HTOP, HBACK, HFRONT = 6, 10, -6, 5   # head box: x -6..6, y 0..10, z -6..5 (a face 13 wide)


# ---------------------------------------------------------------------------- head

def head(closed=False, happy=False):
    """The head in hearthling proportions: a box 13 wide with its vertical edges, the jaw and the
    crown chipped once; big eyes low on the face, a blush below them, ears at the sides. Happy
    (cheering): eyes shut in wide arches (^ ^), an open smile and more blush."""
    m = Model("head_happy" if happy else "head_closed" if closed else "head")
    m.box(-HX, 0, HBACK, HX, HTOP, HFRONT, "SKIN")
    for x in (-HX, HX):
        for z in (HBACK, HFRONT):
            m.clear(x, 0, z, x, HTOP, z)                  # rounded vertical edges
    for y in (0, HTOP):                                   # the jaw and the crown, a step in
        m.clear(-HX, y, HBACK, HX, y, HBACK)
        m.clear(-HX, y, HFRONT, HX, y, HFRONT)
        m.clear(-HX, y, HBACK, -HX, y, HFRONT)
        m.clear(HX, y, HBACK, HX, y, HFRONT)
    m.clear(-HX, 0, HFRONT - 1, HX, 0, HFRONT - 1)       # a rounder chin, clear of the collar in a nod
    m.paint(-HX, 0, HBACK, HX, 1, HFRONT, "SKIN_SHADE")   # under the chin
    for x in (-HX - 1, HX + 1):                           # ears
        m.box(x, 3, -2, x, 5, -1, "SKIN")
        m.set(x, 3, -2, "SKIN_SHADE")
    f = HFRONT
    for sx in (-1, 1):
        x0, x1 = (2, 3) if sx > 0 else (-3, -2)
        if happy:
            # Eyes shut tight with joy: a wider arch, its peak in the middle.
            xa, xb = (1, 4) if sx > 0 else (-4, -1)
            m.set(xa, 4, f, "EYE")
            m.box(xa + 1, 5, f, xb - 1, 5, f, "EYE")
            m.set(xb, 4, f, "EYE")
        elif closed:
            # Happy closed eyes: a little arch.
            m.box(x0, 4, f, x1, 4, f, "EYE")
            m.set(x0, 3, f, "EYE")
            m.set(x1, 3, f, "EYE")
        else:
            m.box(x0, 2, f, x1, 5, f, "EYE")
        bx = 4 if sx > 0 else -5
        m.box(bx, 1, f, bx + 1, 1, f, "SKIN_BLUSH")
        if happy:
            m.box(bx, 2, f, bx + 1, 2, f, "SKIN_BLUSH")
    if happy:
        # An open smile: a wide dark mouth, the inside of it warm.
        m.box(-2, 2, f, 2, 2, f, "EYE")
        m.box(-1, 1, f, 1, 1, f, "MOUTH")
    m.set_pivot(0, 0, 0)
    return m


# ---------------------------------------------------------------------------- hair

def _in_head(x, y, z):
    return -HX <= x <= HX and 0 <= y <= HTOP and HBACK <= z <= HFRONT


def _hair_volume(m, side, top, fringe, sides_to, back_to, hatted=False, ears=True):
    """Hair with volume round the head: `top` voxels over it in a domed crown (each layer up a
    step in), `side` voxels at the sides and back (rounded at the corners), down to sides_to and
    back_to there (in two-wide locks of two lengths), and at the front a fringe of chunky locks,
    fringe(x) its bottom. Under a hat it stops below the hat's brim."""
    ymax = HTOP - 1 if hatted else HTOP + top
    for x in range(-HX - side, HX + side + 1):
        for z in range(HBACK - side, HFRONT + 2):
            for y in range(-6, ymax + 1):
                if _in_head(x, y, z):
                    continue
                dx = max(0, abs(x) - HX)
                dzb = max(0, HBACK - z)
                dzf = max(0, z - HFRONT)
                dy = max(0, y - HTOP)
                if dx + dzb > side + (0 if dy else 1):    # round the back corners
                    continue
                if y < 3 and (dx > 1 or dzb > 1):         # locks hang thinner below the ears
                    continue
                if dy and (dx + dzb + dzf + dy > top + 1 or (dx or dzb or dzf) and dy >= top):
                    continue
                if dy >= 2 and (abs(x) > HX - dy + 1 or z < HBACK + dy - 1 or z > HFRONT - dy + 1):
                    continue                              # the dome, in steps
                if y <= HTOP:
                    if not (dx or dzb or dzf):
                        continue                          # never under the head
                    if dzf:
                        if y < fringe(x):
                            continue
                    elif dzb:
                        if y < back_to + (x // 2) % 2:
                            continue
                    else:
                        if y < sides_to + (z // 2) % 2:
                            continue
                        if ears and 2 <= y <= 6 and -3 <= z <= 0:
                            continue                      # the ear shows
                m.set(x, y, z, "HAIR")


def _hair_shade(m):
    """The crown a tone lighter, the tips of the locks a tone darker (painted, no specks)."""
    hair, shade, light = 4, 5, 6   # HAIR, HAIR_SHADE, HAIR_LIGHT slots
    for p in list(m.v):
        x, y, z = p
        if m.v[p] != hair:
            continue
        if y > HTOP and (x, y + 1, z) not in m.v:
            m.v[p] = light
        elif y <= HTOP and (x, y - 1, z) not in m.v:
            m.v[p] = shade
    return m


def _locks(pairs, default):
    def f(x):
        for a, b, y in pairs:
            if a <= x <= b:
                return y
        return default
    return f


FRINGE_PARTED = _locks([(-8, -7, 5), (-6, -5, 7), (-4, -3, 8), (-2, -1, 7), (0, 0, 9), (1, 2, 8), (3, 4, 7), (5, 6, 8), (7, 8, 5)], 7)
FRINGE_SWEPT = _locks([(-8, -7, 5), (-6, -3, 8), (-2, 1, 9), (2, 5, 8), (6, 8, 6)], 8)

HAIR_NAMES = ["short", "long", "bun", "ponytail", "cropped"]


def hair(style, hatted=False):
    name = "hair_" + HAIR_NAMES[style] + ("_hat" if hatted else "")
    m = Model(name)
    if style == 0:      # short, a parted fringe of chunky locks
        _hair_volume(m, 2, 3, FRINGE_PARTED, sides_to=3, back_to=1, hatted=hatted)
    elif style == 1:    # long: down past the shoulders at the back and sides
        _hair_volume(m, 2, 3, _locks([(-8, -7, 0), (7, 8, 0)], 7), sides_to=-1, back_to=-5,
                     hatted=hatted, ears=False)                 # down to the shoulders, above the hands
    elif style == 2:    # a bun on top, the sides swept up
        _hair_volume(m, 1, 2, FRINGE_SWEPT, sides_to=5, back_to=4, hatted=hatted)
        if not hatted:
            m.box(-2, HTOP + 2, -6, 1, HTOP + 5, -3, "HAIR")
            m.box(-1, HTOP + 6, -5, 0, HTOP + 6, -4, "HAIR")
            m.box(-2, HTOP + 2, -2, 1, HTOP + 2, -2, "CLOTH")   # ribbon
    elif style == 3:    # a ponytail down the back
        _hair_volume(m, 2, 3, FRINGE_PARTED, sides_to=3, back_to=2, hatted=hatted)
        m.box(-1, -4, HBACK - 3, 0, 6, HBACK - 3, "HAIR")       # close to the head: it lies flat in bed
        m.box(-2, 6, HBACK - 3, 1, 7, HBACK - 3, "CLOTH")       # the tie
    else:               # cropped short all round
        _hair_volume(m, 1, 1, _locks([], 9), sides_to=6, back_to=5, hatted=hatted)
    m.set_pivot(0, 0, 0)
    return _hair_shade(m)


def beard(name="beard"):
    """A full beard on the chin, sideburns up to the hair, a moustache standing out."""
    m = Model(name)
    f = HFRONT + 1
    for x in range(-5, 6):
        bottom = -3 if abs(x) < 3 else -2 if abs(x) < 5 else 0
        m.box(x, bottom, f, x, 2, f, "HAIR")
    for x in (-HX - 1, HX + 1):
        m.box(x, -1, 1, x, 2, f - 1, "HAIR")
    m.box(-3, 2, f + 1, 2, 2, f + 1, "HAIR_SHADE")       # moustache
    m.set_pivot(0, 0, 0)
    return _hair_shade(m)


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
        # A wide straw brim (a farmer still stands in an open doorway clear of its leaves).
        _rounded_box(m, -9, top, -10, 9, top, 8, "STRAW")
        m.clear(-9, top, -10, -8, top, -9); m.clear(8, top, -10, 9, top, -9)
        m.clear(-9, top, 7, -8, top, 8); m.clear(8, top, 7, 9, top, 8)
        _rounded_box(m, -6, top + 1, -7, 6, top + 4, 5, "STRAW")
        _rounded_box(m, -5, top + 5, -6, 5, top + 5, 4, "STRAW_LIGHT")
        m.box(-6, top + 1, -7, 6, top + 1, 5, "TERRACOTTA")
        m.clear(-6, top + 1, -7, -6, top + 1, -7); m.clear(6, top + 1, -7, 6, top + 1, -7)
        m.clear(-6, top + 1, 5, -6, top + 1, 5); m.clear(6, top + 1, 5, 6, top + 1, 5)
        for x in range(-9, 10, 3):                        # woven rings on the brim, painted
            m.paint(x, top, -10, x, top, 8, "STRAW_SHADE", where="STRAW")
    elif kind == "miner":
        _rounded_box(m, -8, top, -9, 8, top, 7, "IRON_DARK")
        _rounded_box(m, -7, top + 1, -8, 7, top + 3, 6, "IRON")
        _rounded_box(m, -5, top + 4, -6, 5, top + 4, 4, "IRON_LIGHT")
        m.box(-1, top + 1, 7, 1, top + 3, 7, "HONEY")    # the lamp
        m.box(-1, top + 1, 8, 1, top + 1, 8, "IRON_DARK")
    elif kind == "woodcutter":
        _rounded_box(m, -8, top, -8, 8, top + 1, 6, "TERRACOTTA")        # the folded band
        _rounded_box(m, -7, top + 2, -7, 7, top + 4, 5, "TERRACOTTA_DARK")
        _rounded_box(m, -5, top + 5, -5, 5, top + 5, 3, "TERRACOTTA_DARK")
        m.box(-1, top + 6, -2, 1, top + 7, 0, "WHITE")                   # pompom
        for x in range(-7, 8, 3):
            m.paint(x, top + 2, -7, x + 1, top + 4, 5, "BERRY_DARK", where="TERRACOTTA_DARK")
    elif kind == "carpenter":
        _rounded_box(m, -8, top, -8, 8, top + 2, 6, "LEATHER")
        _rounded_box(m, -6, top + 3, -6, 6, top + 3, 4, "LEATHER")
        m.box(-6, top, 7, 6, top, 10, "LEATHER_SHADE")   # the visor
        m.paint(-8, top, -8, 8, top, 6, "LEATHER_SHADE")
    elif kind == "cook":
        _rounded_box(m, -7, top, -7, 7, top + 1, 5, "WHITE_SHADE")       # the band
        _rounded_box(m, -6, top + 2, -6, 6, top + 5, 4, "WHITE")
        _rounded_box(m, -8, top + 6, -8, 8, top + 8, 6, "WHITE")         # the puff
        _rounded_box(m, -6, top + 9, -6, 6, top + 9, 4, "WHITE")
        m.paint(-8, top + 6, -8, 8, top + 6, 6, "WHITE_SHADE", where="WHITE")
    elif kind == "mayor":
        # A tall dark hat with a honey band and a little gold buckle: the village's mayor.
        _rounded_box(m, -9, top, -9, 9, top, 7, "CHARCOAL")
        _rounded_box(m, -6, top + 1, -6, 6, top + 7, 4, "CHARCOAL")
        m.box(-6, top + 1, -6, 6, top + 2, 4, "HONEY")
        m.box(-1, top + 1, 5, 1, top + 2, 5, "GOLD_ORE")
        for x in (-6, 6):
            for z in (-6, 4):
                m.clear(x, top + 1, z, x, top + 2, z)
    elif kind == "helmet":
        # A warrior's iron helmet (the hair is hidden under it): a dome in steps over the whole
        # head, a ridge crest, a brow band with a nose guard and cheek guards, the face open.
        for y in range(6, top + 1):
            for x in range(-HX - 1, HX + 2):
                for z in range(HBACK - 1, HFRONT + 2):
                    edge = abs(x) == HX + 1 or z == HBACK - 1 or z == HFRONT + 1
                    if not edge:
                        continue
                    if z == HFRONT + 1 and y < 8:
                        continue                                  # the face stays open
                    if (abs(x) == HX + 1) and (z in (HBACK - 1, HFRONT + 1)):
                        continue                                  # rounded corners
                    m.set(x, y, z, "IRON")
        _rounded_box(m, -HX, top + 1, HBACK, HX, top + 1, HFRONT, "IRON")
        _rounded_box(m, -HX + 2, top + 2, HBACK + 2, HX - 2, top + 2, HFRONT - 2, "IRON_LIGHT")
        m.box(-1, top + 2, HBACK, 0, top + 3, HFRONT, "BRONZE")   # the crest
        m.box(-HX - 1, 7, HFRONT + 1, HX + 1, 8, HFRONT + 1, "IRON_DARK")   # the brow band
        m.clear(-HX - 1, 7, HFRONT + 1, -HX - 1, 8, HFRONT + 1); m.clear(HX + 1, 7, HFRONT + 1, HX + 1, 8, HFRONT + 1)
        m.box(-1, 3, HFRONT + 1, 0, 6, HFRONT + 1, "IRON_DARK")   # the nose guard
        for x in (-HX - 1, HX + 1):
            m.box(x, 3, 2, x, 5, HFRONT, "IRON")                    # cheek guards, clear of the ears
        m.paint(-HX - 1, 6, HBACK - 1, HX + 1, 6, HFRONT + 1, "IRON_DARK")  # the rim
    elif kind == "trader":
        _rounded_box(m, -10, top, -10, 10, top, 8, "PLUM_DARK")
        _rounded_box(m, -6, top + 1, -6, 6, top + 5, 4, "PLUM_DARK")
        m.box(-6, top + 1, -6, 6, top + 1, 4, "HONEY")
        for x in (-6, 6):
            for z in (-6, 4):
                m.clear(x, top + 1, z, x, top + 1, z)
        m.box(5, top + 2, 3, 6, top + 8, 3, "CLOTH")     # a feather
    m.set_pivot(0, 0, 0)
    return m


# ---------------------------------------------------------------------------- torso

TX, TTOP, TZ0, TZ1 = 4, 8, -3, 3   # x -4..4, y 0..8, z -3..3


def torso(outfit):
    """The body in layers that show in the silhouette: short trousers narrower than the tunic,
    whose hem flares a voxel over them, a belt with its buckle standing out, the chest with its
    vertical edges rounded, light shoulder caps and a collar standing proud; the outfit's own
    layer (bib, apron, vest, robe) goes over it."""
    m = Model("torso_" + outfit)
    # Trousers: two short legs under the tunic.
    m.box(-3, 0, -2, 3, 1, 2, "PANTS")
    m.paint(-3, 0, -2, 3, 0, 2, "PANTS_SHADE")
    m.clear(0, 0, -2, 0, 0, 2)                            # between the legs
    # The tunic's hem flares a voxel wider than the trousers, a tone darker.
    _rounded_box(m, -TX, 2, TZ0, TX, 2, TZ1, "SHIRT_SHADE")
    # The belt, its buckle standing out.
    _rounded_box(m, -TX, 3, TZ0, TX, 3, TZ1, "BELT")
    m.box(-1, 3, TZ1 + 1, 0, 3, TZ1 + 1, "BUCKLE")
    # The chest.
    _rounded_box(m, -TX, 4, TZ0, TX, TTOP, TZ1, "SHIRT")
    m.paint(-TX, TTOP, TZ0, TX, TTOP, TZ1, "SHIRT_LIGHT")  # the shoulders catch the light
    for sx in (-1, 1):                                    # shoulder caps, standing out
        m.box(sx * (TX + 1), 5, -2, sx * (TX + 1), TTOP, 1, "SHIRT_LIGHT")
        m.box(sx * (TX + 1), 5, -2, sx * (TX + 1), 5, 1, "SHIRT_SHADE")
    m.box(-2, TTOP, TZ1 + 1, 1, TTOP, TZ1 + 1, "SHIRT_LIGHT")  # the collar, proud
    m.box(-1, TTOP - 1, TZ1, 0, TTOP, TZ1, "SKIN")             # the neck's opening
    m.box(-1, TTOP, TZ1 + 1, 0, TTOP, TZ1 + 1, "SKIN")
    if outfit == "worker":
        m.box(-1, 4, TZ1, -1, TTOP - 2, TZ1, "SHIRT_SHADE")     # the placket
        m.box(1, 5, TZ1 + 1, 3, 6, TZ1 + 1, "CLOTH")           # a patch pocket, standing out
        m.paint(1, 6, TZ1 + 1, 3, 6, TZ1 + 1, "CLOTH_LIGHT")
    elif outfit == "farmer":
        m.paint(-3, 0, -2, 3, 1, 2, "DENIM")                    # overalls: denim legs
        m.paint(-3, 0, -2, 3, 0, 2, "DENIM_SHADE")
        m.box(-3, 3, TZ1 + 1, 2, 6, TZ1 + 1, "DENIM")           # the bib, over the shirt
        m.box(-2, 4, TZ1 + 1, 1, 5, TZ1 + 1, "DENIM_SHADE")     # its pocket
        for x in (-3, 2):
            m.box(x, 6, TZ1 + 1, x, TTOP - 1, TZ1 + 1, "DENIM") # straps up to the shoulders
            m.box(x, TTOP, TZ0, x, TTOP, TZ1, "DENIM")
            m.box(x, 4, TZ0, x, TTOP, TZ0, "DENIM")
            m.set(x, 6, TZ1 + 1, "HONEY")                       # buttons
    elif outfit == "carpenter":
        m.box(-3, 0, TZ1 + 1, 3, 7, TZ1 + 1, "LEATHER")         # a leather apron
        m.box(-3, 7, TZ1 + 1, 3, 7, TZ1 + 1, "LEATHER_SHADE")
        m.box(-3, 1, TZ1 + 2, -1, 3, TZ1 + 2, "LEATHER_SHADE")  # its pocket, standing out
        m.box(2, 0, TZ1 + 2, 2, 3, TZ1 + 2, "WOOD_DARK")        # a hammer in the loop
        m.box(1, 3, TZ1 + 2, 3, 3, TZ1 + 2, "IRON_DARK")
    elif outfit == "cook":
        m.box(-3, 0, TZ1 + 1, 3, 7, TZ1 + 1, "WHITE")           # a white apron
        m.box(-3, 0, TZ1 + 1, 3, 0, TZ1 + 1, "WHITE_SHADE")
        m.box(-1, 2, TZ1 + 2, 0, 3, TZ1 + 2, "WHITE_SHADE")     # its pocket
        m.box(-TX, 3, TZ0 - 1, TX, 3, TZ0 - 1, "WHITE")         # the strings, tied behind
        m.box(-1, 2, TZ0 - 2, 0, 3, TZ0 - 2, "WHITE")
        m.box(-2, TTOP, TZ1 + 1, 1, TTOP, TZ1 + 1, "CLOTH")     # a neckerchief
    elif outfit == "miner":
        for x0, x1 in ((-TX, -2), (1, TX)):                      # a dark vest over the shirt
            m.paint(x0, 4, TZ0, x1, TTOP - 1, TZ1, "STONE_DARK", where="SHIRT")
        m.paint(-TX, 4, TZ0, TX, TTOP - 1, TZ0, "STONE_DARK", where="SHIRT")
        m.box(-3, 5, TZ1 + 1, -2, 6, TZ1 + 1, "STONE")           # a pocket on it
        m.box(2, 4, TZ1 + 1, 3, 7, TZ1 + 1, "STRAP")            # the lamp's strap
    elif outfit == "woodcutter":
        for y in (5, 6):                                         # flannel checks, in wide bands
            m.paint(-TX - 1, y, TZ0, TX + 1, y, TZ1, "SHIRT_SHADE", where="SHIRT")
        for x in (-3, -2, 2, 3):
            m.paint(x, 4, TZ0, x, TTOP - 1, TZ1, "SHIRT_SHADE", where="SHIRT")
        m.box(-TX, 7, TZ1 + 1, -2, 8, TZ1 + 1, "LEATHER")        # a strap across the chest
    elif outfit == "vest":
        # Armour over the plain shirt: a padded leather vest, shoulder pads standing out, a broad
        # belt with a gold buckle, laced up the front.
        m.paint(-TX, 4, TZ0, TX, TTOP - 1, TZ1, "LEATHER", where="SHIRT")
        m.paint(-TX, 4, TZ0, TX, 4, TZ1, "LEATHER_SHADE", where="LEATHER")
        m.box(-1, 5, TZ1, 0, TTOP - 1, TZ1, "LEATHER_SHADE")      # the lacing
        for sx in (-1, 1):                                       # shoulder pads over the caps
            m.box(sx * (TX + 1), 6, -2, sx * (TX + 1), TTOP, 1, "STRAP")
            m.box(sx * (TX + 1), TTOP, -2, sx * (TX + 1), TTOP, 1, "TERRACOTTA")
        m.paint(-TX, 3, TZ0, TX, 3, TZ1, "STRAP_DARK", where="BELT")   # a broad belt
        m.box(-1, 3, TZ1 + 1, 0, 3, TZ1 + 1, "HONEY")
    elif outfit == "trader":
        _rounded_box(m, -TX, 0, TZ0, TX, 2, TZ1, "SHIRT")       # the robe, down over the legs
        m.paint(-TX, 0, TZ0, TX, 0, TZ1, "SHIRT_SHADE")
        m.paint(-1, 0, TZ1, 0, 2, TZ1, "SHIRT_SHADE")           # its opening
        _rounded_box(m, -TX, 3, TZ0, TX, 3, TZ1, "CLOTH")       # a sash for a belt
        m.clear(-1, 3, TZ1 + 1, 0, 3, TZ1 + 1)
        m.box(-1, 2, TZ1 + 1, 0, 3, TZ1 + 1, "CLOTH_SHADE")     # its knot
        m.box(-3, 1, TZ0 - 4, 3, 6, TZ0 - 1, "LEATHER")         # backpack
        m.box(-3, 5, TZ0 - 4, 3, 6, TZ0 - 4, "LEATHER_SHADE")
        m.box(-4, 7, TZ0 - 3, 4, 8, TZ0 - 1, "CLOTH")           # rolled blanket, clear of the head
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


def cart_hand():
    grip = hand()
    grip.name = "hand_cart"
    grip.clear(-1, -1, -2, 1, 1, 2)
    grip.clear(-3, -1, 2, -3, -1, 2)  # canto junto ao avental do cozinheiro
    return grip


def boot():
    """Right boot: chunky, toe forward, a folded leather cuff standing out at the top."""
    m = Model("boot")
    _rounded_box(m, -2, -1, -3, 2, 1, 2, "BOOT")
    m.box(-2, -1, 3, 2, 0, 3, "BOOT")                    # toe
    m.box(-2, -1, -3, 2, -1, 3, "BOOT_SHADE")            # sole
    _rounded_box(m, -2, 2, -3, 2, 2, 2, "LEATHER")       # the cuff
    m.box(-1, 0, 3, 1, 0, 3, "BOOT_SHADE")
    m.set_pivot(0, 0, 0)
    return m


# ---------------------------------------------------------------------------- gear

def shield():
    """A round wooden shield held in the left hand, its face out (-x): boards in two tones, a
    band in the villager's colour across it, an iron rim and a boss. Named a tool, as the hand
    grips it."""
    m = Model("tool_shield")
    m.box(-4, -5, -4, -3, 4, 5, "WOOD")
    for z in range(-4, 6, 2):
        m.paint(-4, -5, z, -4, 4, z, "WOOD_LIGHT")              # the boards
    m.paint(-4, -1, -4, -4, 0, 5, "CLOTH")                      # a band in the villager's colour
    for y in (-5, 4):                                           # chipped twice: an octagon
        for z in (-4, 5):
            m.clear(-4, y, z, -3, y, z)
    for (y, z) in ((-5, -3), (-4, -4), (-5, 4), (-4, 5), (4, -3), (3, -4), (4, 4), (3, 5)):
        m.clear(-4, y, z, -3, y, z)
    rim = [(y, z) for y in range(-5, 5) for z in range(-4, 6) if (-4, y, z) in m.v and any(
        (-4, y + dy, z + dz) not in m.v for dy, dz in ((1, 0), (-1, 0), (0, 1), (0, -1)))]
    for y, z in rim:
        m.set(-4, y, z, "IRON_DARK")
    m.box(-5, -1, 0, -5, 0, 1, "IRON")                           # the boss
    m.set_pivot(0, 0, 0)
    return m


def quiver():
    """A leather quiver slung across the back (behind the torso, its frame), the arrows'
    fletching standing out at the right shoulder, below the head."""
    m = Model("back_quiver")
    for i in range(7):
        x = -2 + (i * 5) // 6
        y = 1 + i
        m.box(x, y, -5, x + 1, y, -4, "LEATHER")
        if i % 3 == 1:
            m.box(x, y, -5, x + 1, y, -4, "STRAP")
    m.box(3, 7, -5, 4, 7, -4, "LEATHER_SHADE")                  # its mouth
    m.box(4, 8, -5, 5, 8, -5, "WHITE")                          # fletching
    m.box(3, 8, -4, 4, 8, -4, "TERRACOTTA")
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


def spear_study():
    """A lança da milícia B (lâmina larga), aprovada no lote 1 (`Captures/Arte/lote1-vila.png`,
    gerador `preview_lote1.spear(1)`), nas coordenadas do estudo: em pé ao longo de y, do pé (0)
    à ponta (40), a lâmina larga em x -2..1, dois de espessura em z 0..1."""
    m = Model("lanca")
    b = m.box
    b(-1, 0, 0, 0, 30, 1, "WOOD_DARK")                         # a haste
    b(-1, 0, 0, 0, 1, 1, "IRON_DEEP")                          # a ponteira do pé
    b(-1, 8, 0, 0, 14, 1, "STRAP_DARK")                        # a empunhadura
    b(-1, 9, 0, 0, 10, 1, "LEATHER")
    b(-1, 27, 0, 0, 29, 1, "BRONZE")                           # o anel de bronze
    b(-1, 30, 0, 0, 33, 1, "IRON_DARK")                        # o alvado
    b(-2, 30, 0, 1, 31, 1, "IRON_DEEP")
    b(-2, 32, 0, 1, 37, 1, "IRON")                             # a lâmina larga
    b(-1, 37, 0, 0, 40, 1, "IRON_LIGHT")                       # a ponta
    b(-1, 32, 1, -1, 36, 1, "SILVER_ORE")                      # o fio da lâmina
    return m


SPEAR_GRIP = 9   # a altura da empunhadura no estudo (o couro, y 9..10): é onde a mão segura


def tool(kind, metal=None):
    """Held at the grip (the pivot, inside the hand), pointing forward (+z)."""
    m = Model("tool_" + kind)
    if kind == "spear":
        # A lança do estudo deitada para a frente: a haste 2 x 2 em x 0..1, y 0..1 (o estudo
        # andado +1 em x), a lâmina em x -1..2, o couro da empunhadura na mão (z 0..1); o pé
        # fica 9 atrás da mão e a ponta 31 à frente. Golpe próprio: a estocada (VillagerModel).
        m.v = {(x + 1, z, y - SPEAR_GRIP): c for (x, y, z), c in spear_study().v.items()}
        m.set_pivot(0, 0, 0)
        return m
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
        _handle(m, -3, 10)
        _grip(m, -2, 2)
        m.box(0, -1, 11, 1, 2, 11, dark)                       # the socket on the handle's end
        m.box(0, -2, 12, 2, 4, 12, base)                       # a thin wide blade straight across it
        m.box(0, -2, 12, 2, -2, 12, light)                     # its edges
        m.box(0, 4, 12, 2, 4, 12, light)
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
    elif kind == "sling":                                      # the slinger's: a leather pouch on two cords
        _grip(m, -2, 1)
        m.box(0, 0, 2, 1, 1, 9, "STRAW")                       # the cords, side by side
        m.box(0, 2, 2, 1, 2, 9, "STRAW_SHADE")
        m.box(-1, -1, 10, 2, 3, 12, "LEATHER")                 # the pouch
        m.box(-1, -1, 11, 2, 3, 11, "LEATHER_SHADE")
        m.box(0, 0, 13, 1, 1, 13, "STONE")                     # a stone in it
    elif kind == "lute":                                       # the bard's: a round body, a long neck
        _handle(m, -3, 4, "WOOD_DARK", "WOOD", "WOOD_DEEP")    # the neck, where the hand holds it
        m.box(0, 0, -4, 1, 1, -4, "WOOD_DEEP")                 # the pegbox
        _profile(m, {-2: (7, 11), -1: (6, 12), 0: (5, 13), 1: (5, 13), 2: (5, 13), 3: (6, 12), 4: (7, 11)}, "WOOD")
        m.box(0, 0, 8, 1, 1, 10, "WOOD_DEEP")                  # the sound hole
        m.box(0, 1, -3, 1, 1, 12, "CREAM_SHADE")               # the strings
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


OUTFITS = ["worker", "farmer", "carpenter", "cook", "miner", "woodcutter", "trader", "vest"]
HATS = ["farmer", "miner", "woodcutter", "carpenter", "cook", "trader", "mayor"]
TOOLS = ["axe", "pickaxe", "hoe", "saw", "ladle", "mallet", "rod", "crook", "snare", "sword", "bow", "spindle", "spatula", "smoker", "sling", "lute", "spear"]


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
    models = [the_head, head(closed=True), head(happy=True), _carve(beard(), the_head),
              _carve(beard("beard_long"), the_head, hair(1), hair(1, hatted=True)), hand(), boot(),
              hand().mirrored("hand_left"), cart_hand(), cart_hand().mirrored("hand_cart_left"), boot().mirrored("boot_left")]
    hats = [_carve(hat(k), the_head) for k in HATS]
    models += [_carve(hair(s), the_head) for s in range(5)]
    models += [_carve(hair(s, hatted=True), the_head, *hats) for s in range(5)]
    models += hats
    models.append(_carve(hat("helmet"), the_head))      # the hair is not drawn under it
    models += [torso(o) for o in OUTFITS]
    models += [tool(t) for t in TOOLS]
    models += [shield(), quiver()]
    return models
