"""
Animals in voxel art, in parts for animation. They face +z.

Rabbit: body (with feet and a cotton tail) and head (with long ears); the head dips to graze.
Orcs: built from the villager's own parts, recoloured; the captor carries a big basket.
Deer: body, neck-and-head (dips to graze), and a leg used four times (swings when walking).
"""
from voxlib import INDEX, Model
import villager
from things import _chip


def rabbit_body():
    m = Model("rabbit_body")
    m.box(-2, 1, -3, 2, 4, 2, "FUR_LIGHT")
    m.box(-1, 1, -2, 1, 2, 2, "FUR_CREAM")                     # belly
    m.box(-2, 0, 1, -1, 0, 2, "FUR")                           # front paws
    m.box(1, 0, 1, 2, 0, 2, "FUR")
    m.box(-2, 0, -3, -1, 1, -1, "FUR")                         # hind legs
    m.box(1, 0, -3, 2, 1, -1, "FUR")
    m.box(-1, 3, -5, 1, 4, -4, "FUR_CREAM")                    # cotton tail
    m.paint(-2, 4, -3, 2, 4, 2, "FUR", where="FUR_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def rabbit_head():
    """Pivot at the neck (the head's bottom back)."""
    m = Model("rabbit_head")
    m.box(-2, 0, 0, 2, 3, 3, "FUR_LIGHT")
    m.set(-1, 2, 3, "INK")                                     # eyes
    m.set(1, 2, 3, "INK")
    m.set(0, 1, 4, "ROSE")                                     # nose
    m.box(-1, 0, 3, 1, 0, 3, "FUR_CREAM")                      # muzzle
    for x in (-1, 1):                                          # long ears
        m.box(x, 4, 0, x, 8, 1, "FUR_LIGHT")
        m.box(x, 5, 1, x, 7, 1, "ROSE")
    m.set_pivot(0, 0, 0)
    return m


def chicken():
    """A plump hen, about half a block tall (drawn at the animals' scale): white body, a red comb
    and wattle, a yellow beak and legs, a tail lifted at the back. Faces +z."""
    m = Model("chicken")
    m.box(-2, 2, -3, 2, 5, 2, "WHITE")                         # body
    m.paint(-2, 2, -3, 2, 2, 2, "WHITE_SHADE")
    m.box(-1, 5, -4, 1, 7, -3, "WHITE")                        # tail
    m.box(-1, 6, 1, 1, 8, 3, "WHITE")                          # head
    m.box(0, 9, 1, 0, 9, 2, "TERRACOTTA_DARK")                 # comb
    m.set(0, 6, 4, "TERRACOTTA_DARK")                          # wattle
    m.box(0, 7, 4, 0, 7, 5, "HONEY")                           # beak
    m.set(-1, 7, 3, "INK"); m.set(1, 7, 3, "INK")              # eyes
    m.box(-1, 0, 0, -1, 1, 0, "HONEY"); m.box(1, 0, 0, 1, 1, 0, "HONEY")   # legs
    m.set_pivot(0, 0, 0)
    return m


def sheep():
    """A round fluffy sheep: a cloud of fleece puffing out at its sides and top, a dark face with
    pale eyes under a woolly cap, ears drooping out to the sides, short dark legs."""
    m = Model("sheep")
    m.box(-4, 3, -5, 4, 9, 4, "FUR_CREAM"); _chip(m, -4, 4, -5, 4, 3, 9)
    for s in (-1, 1):                                          # puffs on the sides
        for (z0, z1, y0, y1) in ((-4, -2, 5, 8), (0, 2, 4, 7)):
            m.box(5 * s, y0, z0, 5 * s, y1, z1, "FUR_CREAM")
    for (x0, x1, z0, z1) in ((-3, -1, -4, -1), (0, 2, -3, 0), (-2, 0, 0, 3), (1, 3, 1, 3)):
        m.box(x0, 10, z0, x1, 10, z1, "FUR_CREAM")            # puffs on top
    m.paint(-4, 3, -5, 4, 3, 4, "SACK_SHADE")
    m.box(-1, 7, -6, 1, 9, -6, "FUR_CREAM")                   # the tail
    m.box(-2, 4, 5, 2, 9, 8, "CHARCOAL"); _chip(m, -2, 2, 5, 8, 4)     # face
    m.box(-2, 10, 5, 2, 10, 7, "FUR_CREAM"); m.box(-1, 11, 5, 1, 11, 6, "FUR_CREAM")   # a tuft of wool on its crown
    for x in (-2, 2):
        m.box(x, 7, 9, x, 8, 9, "WHITE"); m.set(x, 7, 9, "INK")   # eyes
        s = 1 if x > 0 else -1
        m.box(x + s, 7, 6, x + 2 * s, 8, 7, "CHARCOAL"); m.set(x + 2 * s, 6, 7, "CHARCOAL")   # ears
    m.box(-1, 5, 9, 1, 5, 9, "COAL_LIGHT")                    # the nose
    for x in (-3, 2):
        for z in (-4, 2):
            m.box(x, 0, z, x + 1, 2, z + 1, "CHARCOAL")
    m.set_pivot(0, 0, 0)
    return m


ORC_SKIN = {"SKIN": "SAGE_DARK", "SKIN_SHADE": "LEAF_DARK", "SKIN_BLUSH": "LEAF_DARK",
            "SHIRT": "LEATHER", "SHIRT_SHADE": "LEATHER_SHADE", "SHIRT_LIGHT": "FUR_DARK",
            "CLOTH": "FUR_DARK", "CLOTH_LIGHT": "FUR_DARK", "BUCKLE": "IRON", "HAIR": "WOOD_DEEP",
            "HAIR_SHADE": "CHARCOAL", "HAIR_LIGHT": "WOOD_DEEP"}
NAMES = {v: k for k, v in INDEX.items()}


def _merge(m, part, off, recolour=ORC_SKIN):
    ox, oy, oz = off
    for (x, y, z), col in part.v.items():
        name = NAMES.get(col, None)
        if name in recolour:
            col = INDEX[recolour[name]]
        m.v[(x + ox, y + oy, z + oz)] = col


def _basket(m, full):
    """A big wicker basket carried on the back, wide and deep enough to sit a villager in: woven
    sides in one straw colour with a darker band now and then, a rim of bent withies; full, the
    villager's head and hands show over the rim."""
    z1 = villager.TZ0 - 1                       # against the back
    z0, x0, x1, y0, y1 = z1 - 14, -8, 8, 5, 22
    for y in range(y0, y1 + 1):
        k = 2 if y < y0 + 2 else (1 if y < y0 + 5 else 0)   # narrower towards the foot
        a0, a1, b0 = x0 + k, x1 - k, z0 + k
        for x in range(a0, a1 + 1):
            for z in range(b0, z1 + 1):
                edge = x in (a0, a1) or z in (b0, z1) or y == y0
                corner = x in (a0, a1) and z in (b0, z1)
                if edge and not corner:
                    m.set(x, y, z, "STRAW_SHADE" if y in (y0, 12, 18) else "STRAW")
    for x in range(x0, x1 + 1):                 # the rim
        for z in range(z0, z1 + 1):
            if (x in (x0, x1) or z in (z0, z1)) and not (x in (x0, x1) and z in (z0, z1)):
                m.set(x, y1 + 1, z, "WOOD")
    if full:                                    # shut: a woven lid tied down over someone
        for x in range(x0, x1 + 1):
            for z in range(z0, z1 + 1):
                if not (x in (x0, x1) and z in (z0, z1)):
                    m.set(x, y1 + 2, z, "STRAW_SHADE" if x in (x0, x1) or z in (z0, z1) else "STRAW")
        for x in range(x0 + 2, x1 - 1):
            for z in range(z0 + 2, z1 - 1):
                m.set(x, y1 + 3, z, "STRAW")                       # a domed top
        m.box(-1, y1 + 4, (z0 + z1) // 2 - 1, 0, y1 + 4, (z0 + z1) // 2, "WOOD")   # its handle
        for x in (-1, 0):                                          # a rope tied over it
            for y in range(y1 - 3, y1 + 2):
                if (x, y, z0) in m.v:
                    m.set(x, y, z0, "SACK")       # down the basket's back
            for z in range(z0, z1 + 1):
                if m.v.get((x, y1 + 3, z)) is not None:
                    m.set(x, y1 + 3, z, "SACK")
                elif m.v.get((x, y1 + 2, z)) is not None:
                    m.set(x, y1 + 2, z, "SACK")


def orc(name="orc", hair=True):
    """A raider built like a villager: the same big head, body, mitten hands and boots, with green
    skin, a hide tunic with a fur collar, two tusks up from the jaw, pointed ears, a dark brow and
    a black topknot."""
    m = Model(name)
    _merge(m, villager.boot(), (3, 1, 0)); _merge(m, villager.boot().mirrored("l"), (-3, 1, 0))
    _merge(m, villager.torso("worker"), (0, 5, 0))
    _merge(m, villager.hand(), (9, 8, 1)); _merge(m, villager.hand().mirrored("l"), (-9, 8, 1))
    _merge(m, villager.head(), (0, 15, 0))
    HX, HF = villager.HX, villager.HFRONT
    y0 = 15
    for sx in (-1, 1):
        x = sx * (HX + 1)
        m.box(x, y0 + 3, -2, x, y0 + 6, -1, "SAGE_DARK")              # pointed ears, up and out
        m.box(x + sx, y0 + 5, -2, x + sx, y0 + 7, -2, "SAGE_DARK")
        m.set(x + 2 * sx, y0 + 7, -2, "SAGE_DARK")
        tx = 4 if sx > 0 else -5
        m.box(tx, y0 + 1, HF + 1, tx, y0 + 2, HF + 1, "WHITE")         # tusks, out of the jaw
        bx = (1, 4) if sx > 0 else (-5, -2)
        m.box(bx[0], y0 + 6, HF, bx[1], y0 + 6, HF, "PINE_DARK")       # a heavy brow
    if hair:
        _merge(m, villager.hair(villager.HAIR_NAMES.index("cropped")), (0, 15, 0))
        top = max(y for (x, y, z) in m.v if abs(x) <= 1 and -2 <= z <= 1)
        m.box(-1, top + 1, -2, 0, top + 3, 1, "CHARCOAL")             # a topknot
        m.box(-1, top + 4, -1, 0, top + 4, 0, "CHARCOAL")
    m.set_pivot(0, 0, 0)
    return m


def orc_captor(full=False):
    """The captor: the orc under a dark hood, a rope across its chest and a sack on its back,
    folded flat, or bulging with someone carried off."""
    m = orc("orc_captor_full" if full else "orc_captor", hair=False)
    HX, HB, HF, HT = villager.HX, villager.HBACK, villager.HFRONT, villager.HTOP
    y0 = 15
    for (x, y, z) in [(x, y, z) for x in range(-HX - 1, HX + 2) for y in range(y0 + 3, y0 + HT + 2)
                      for z in range(HB - 1, HF + 1)]:
        inside = -HX <= x <= HX and y <= y0 + HT and HB <= z <= HF
        if not inside and (x, y, z) not in m.v and z < HF:
            m.set(x, y, z, "WOOD_DEEP")                                # the hood round the head
    m.box(-HX, y0 + HT - 1, HF, HX, y0 + HT + 1, HF + 1, "WOOD_DEEP")   # its brim over the face
    for x in (-3, 2):                                                     # the basket's straps
        m.box(x, 6, villager.TZ1 + 1, x + 1, 13, villager.TZ1 + 1, "LEATHER_SHADE")
    _basket(m, full)
    m.set_pivot(0, 0, 0)
    return m


def egg_item():
    """Two big eggs, their tops chipped round, a pale shadow at the foot."""
    m = Model("egg")
    for (x, z) in ((-3, -2), (0, 0)):
        m.box(x, 0, z, x + 2, 3, z + 2, "CREAM")
        for cx in (x, x + 2):
            for cz in (z, z + 2):
                m.clear(cx, 3, cz, cx, 3, cz)
                m.clear(cx, 0, cz, cx, 0, cz)
        m.paint(x, 0, z, x + 2, 0, z + 2, "CREAM_SHADE")
        m.box(x + 1, 4, z + 1, x + 1, 4, z + 1, "WHITE")
    m.set_pivot(0, 0, 0)
    return m


def deer_body():
    """The deer as it was, rounded: a fawn's two neat rows of pale spots along its back, a cream
    belly, a white flag of a tail."""
    m = Model("deer_body")
    m.box(-3, 0, -6, 3, 5, 6, "FUR"); _chip(m, -3, 3, -6, 6, 0, 5)
    m.box(-2, 0, -5, 2, 0, 5, "FUR_CREAM")
    m.paint(-3, 5, -6, 3, 5, 6, "FUR_DARK")
    for z in (-4, -1, 2):                                      # two rows of spots, either side
        m.set(-2, 5, z, "FUR_CREAM"); m.set(2, 5, z, "FUR_CREAM")
        m.set(-3, 4, z + 1, "FUR_CREAM"); m.set(3, 4, z + 1, "FUR_CREAM")
    m.box(-1, 3, -8, 1, 5, -7, "FUR_CREAM")                    # tail
    m.set(0, 5, -8, "FUR_DARK")
    m.set_pivot(0, 0, 0)
    return m


def deer_neck():
    """Neck and a rounder head: big dark eyes with a glint, a cream muzzle and a dark nose, ears
    out to the sides, small branching antlers."""
    m = Model("deer_neck")
    m.box(-1, 0, 0, 1, 6, 2, "FUR")
    m.box(-2, 6, -1, 2, 10, 5, "FUR"); _chip(m, -2, 2, -1, 5, 6, 10)
    m.box(-1, 6, 5, 1, 8, 6, "FUR_CREAM")                     # muzzle
    m.box(-1, 7, 7, 0, 7, 7, "INK")                            # nose
    for x in (-2, 2):
        m.box(x, 8, 3, x, 9, 4, "INK"); m.set(x, 9, 4, "WHITE")  # eyes
        s = 1 if x > 0 else -1
        m.box(x + s, 9, 1, x + 2 * s, 10, 2, "FUR_DARK")         # ears
    for s in (-1, 1):
        m.box(s, 11, 1, s, 13, 1, "WOOD_LIGHT")
        m.set(2 * s, 13, 1, "WOOD_LIGHT"); m.set(2 * s, 14, 1, "WOOD_LIGHT")
        m.set(s, 14, 2, "WOOD_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def deer_leg():
    m = Model("deer_leg")
    m.box(0, -8, 0, 1, 0, 1, "FUR")
    m.box(0, -9, 0, 1, -9, 1, "INK")
    m.set_pivot(0, 0, 0)
    return m


FISH = [("STONE_SOFT_LIGHT", "STONE_SOFT_DARK", "WHITE_SHADE"),       # a silvery minnow
        ("SAGE", "SAGE_DARK", "STRAW_LIGHT"),                         # a grey-green one
        ("HONEY", "PUMPKIN", "STRAW_LIGHT")]                          # a golden one


def fish(variant):
    """A river fish seen from the side, facing +x, six long and three wide: a darker back, a pale
    belly, a fin on its back, a tail spread like a fan, an eye on either side."""
    body, back, belly = FISH[variant % 3]
    m = Model(f"fish_{variant}")
    m.box(0, 0, -1, 2, 1, 1, body)                               # body and head
    m.box(0, 1, -1, 1, 1, 1, back)
    m.box(0, 0, -1, 2, 0, 1, belly)
    m.box(3, 0, 0, 3, 1, 0, body)                                # the snout
    m.set(2, 1, -1, "INK"); m.set(2, 1, 1, "INK")                # the eyes, either side
    m.set(1, 2, 0, back)                                         # the back fin
    m.box(-1, 0, 0, -1, 1, 0, back)                              # the tail's stalk
    m.box(-2, -1, 0, -2, 2, 0, back)                             # the tail, spread
    m.set_pivot(0, 0, 0)
    return m


def groups():
    return [("animals", [rabbit_body(), rabbit_head(), deer_body(), deer_neck(), deer_leg(), chicken(), sheep(), orc(), orc_captor(), orc_captor(True)]), ("items", [egg_item()]), ("fauna", [fish(v) for v in range(3)])]
