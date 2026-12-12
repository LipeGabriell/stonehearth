"""
Animals in voxel art, in parts for animation. They face +z.

Rabbit: body (with feet and a cotton tail) and head (with long ears); the head dips to graze.
Deer: body, neck-and-head (dips to graze), and a leg used four times (swings when walking).
"""
from voxlib import Model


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
    """A woolly sheep, a block long: a big cream fleece, dark face and legs. Faces +z."""
    m = Model("sheep")
    m.box(-3, 3, -5, 3, 8, 4, "FUR_CREAM")                     # fleece
    m.paint(-3, 3, -5, 3, 3, 4, "SACK_SHADE", where="FUR_CREAM")
    m.box(-1, 6, 5, 1, 9, 7, "CHARCOAL")                       # face
    m.box(-2, 9, 5, 2, 9, 5, "FUR_CREAM")                      # wool on the head
    m.set(-1, 8, 7, "WHITE"); m.set(1, 8, 7, "WHITE")          # eyes
    for x in (-2, 2):
        for z in (-4, 3):
            m.box(x, 0, z, x, 2, z, "CHARCOAL")                # legs
    m.set_pivot(0, 0, 0)
    return m


def egg_item():
    m = Model("egg")
    for (x, z) in ((-1, 0), (1, 1), (0, -1)):
        m.box(x, 0, z, x, 1, z, "CREAM")
    m.set_pivot(0, 0, 0)
    return m


def deer_body():
    m = Model("deer_body")
    m.box(-3, 0, -6, 3, 5, 6, "FUR")
    m.box(-2, 0, -5, 2, 0, 5, "FUR_CREAM")                     # pale belly
    m.paint(-3, 5, -6, 3, 5, 6, "FUR_DARK")                    # darker back
    for x, z in ((-2, 2), (2, -2), (-1, -3), (1, 4), (2, 1), (-2, -4)):
        m.set(x, 5, z, "FUR_CREAM")                            # spots
    m.box(-1, 3, -8, 1, 5, -7, "FUR_CREAM")                    # tail
    m.set(0, 5, -8, "FUR_DARK")
    m.set_pivot(0, 0, 0)
    return m


def deer_neck():
    """Neck and head, from the shoulders (pivot at the neck's base)."""
    m = Model("deer_neck")
    m.box(-1, 0, 0, 1, 6, 2, "FUR")                            # neck
    m.box(-2, 6, 0, 2, 9, 5, "FUR")                            # head
    m.box(-1, 6, 5, 1, 7, 6, "FUR_CREAM")                      # muzzle
    m.set(0, 7, 7, "INK")                                      # nose
    m.set(-2, 8, 3, "INK")                                     # eyes
    m.set(2, 8, 3, "INK")
    for x in (-3, 3):                                          # ears
        m.box(x, 9, 1, x, 10, 2, "FUR_DARK")
    for x in (-1, 1):                                          # little antlers
        m.box(x, 10, 1, x, 12, 1, "WOOD_LIGHT")
        m.set(x * 2, 12, 1, "WOOD_LIGHT")
        m.set(x, 13, 2, "WOOD_LIGHT")
    m.set_pivot(0, 0, 0)
    return m


def deer_leg():
    """A thin leg with a dark hoof, hanging from its top (the pivot)."""
    m = Model("deer_leg")
    m.box(0, -8, 0, 1, 0, 1, "FUR")
    m.box(0, -9, 0, 1, -9, 1, "INK")
    m.set_pivot(0, 0, 0)
    return m


def groups():
    return [("animals", [rabbit_body(), rabbit_head(), deer_body(), deer_neck(), deer_leg(), chicken(), sheep()]), ("items", [egg_item()])]
