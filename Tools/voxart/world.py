"""
Machines and village props in voxel art (a tenth of a block per voxel).

Machines are placed at the centre of their anchor voxel (as the game's mechanics do), so their
pivot is that centre; their turning part is a separate model whose pivot is on its axle.
Props (banner, campfire, crops, berries, fence) stand on their bottom centre.
"""
import math

from voxlib import INDEX, Model


def _disc(m, axis, radius, a0, a1, color, inner=0.0, centre=(0, 0, 0)):
    """A disc (or ring) of the given radius, around an axis ('x', 'y' or 'z'), from a0 to a1 along it."""
    r = int(math.ceil(radius))
    cx, cy, cz = centre
    for u in range(-r, r + 1):
        for v in range(-r, r + 1):
            d = math.sqrt(u * u + v * v)
            if d > radius or d < inner:
                continue
            for a in range(a0, a1 + 1):
                if axis == "x":
                    m.set(cx + a, cy + u, cz + v, color)
                elif axis == "y":
                    m.set(cx + u, cy + a, cz + v, color)
                else:
                    m.set(cx + u, cy + v, cz + a, color)


# ---------------------------------------------------------------------------- machines
#
# Clean forms, two or three tones per material, light top edges and dark bottom edges
# (bevel) rather than noise. Turning parts are separate models pivoting on their axle.

def _ring(m, axis, r_in, r_out, a0, a1, color, centre=(0, 0, 0)):
    """Voxels whose distance from the axis lies in [r_in, r_out], from a0 to a1 along it."""
    r = int(math.ceil(r_out))
    cx, cy, cz = centre
    for u in range(-r, r + 1):
        for v in range(-r, r + 1):
            d = math.sqrt(u * u + v * v)
            if d < r_in or d > r_out:
                continue
            for a in range(a0, a1 + 1):
                p = {"x": (cx + a, cy + u, cz + v), "y": (cx + u, cy + a, cz + v), "z": (cx + u, cy + v, cz + a)}[axis]
                m.set(*p, color)


def _spoke(m, axis, angle, r0, r1, width, a0, a1, color, centre=(0, 0, 0)):
    """A straight spoke from radius r0 to r1 at an angle, width voxels wide."""
    ca, sa = math.cos(angle), math.sin(angle)
    cx, cy, cz = centre
    steps = int((r1 - r0) * 3) + 1
    for i in range(steps):
        r = r0 + (r1 - r0) * i / max(1, steps - 1)
        for w in [k - (width - 1) / 2 for k in range(width)]:
            u, v = round(ca * r - sa * w), round(sa * r + ca * w)
            for a in range(a0, a1 + 1):
                p = {"x": (cx + a, cy + u, cz + v), "y": (cx + u, cy + a, cz + v), "z": (cx + u, cy + v, cz + a)}[axis]
                m.set(*p, color)


def shaft(vertical=False):
    """A straight axle, 3 voxels thick, with a groove along it (so it shows turning) and an
    iron collar at one end: in a row they read as one long pole with joints."""
    m = Model("vshaft" if vertical else "shaft")
    for t in range(-5, 5):
        for u in (-1, 0, 1):
            for v in (-1, 0, 1):
                col = "METAL_DARK" if t == -5 else "WOOD"
                if col == "WOOD" and v == 1 and u == 0:
                    col = "WOOD_DARK"               # the groove
                elif col == "WOOD" and v == -1:
                    col = "WOOD_DARK"               # underside
                elif col == "WOOD" and v == 1:
                    col = "WOOD_LIGHT"              # lit top
                m.set(*( (u, t, v) if vertical else (t, v, u) ), col)
    m.set_pivot(0, 0, 0)
    return m


def gearbox():
    """An open timber cage (dark beams on its twelve edges, iron on the corners, a plank floor):
    the gears inside stay in sight. Where an axle meets a side, the game adds that side's
    bearing bar (gear_bearing) and a wooden gear turning on it (gear_crown); gears on sides at
    right angles meet at their pegs, as real crown wheels do."""
    m = Model("gearbox")
    r = 4
    for (x, z) in ((-r, -r), (r, -r), (-r, r), (r, r)):                # vertical edges
        m.box(x, -r, z, x, r, z, "WOOD_DARK")
    for y in (-r, r):                                                  # horizontal edges
        m.box(-r, y, -r, r, y, -r, "WOOD_DARK"); m.box(-r, y, r, r, y, r, "WOOD_DARK")
        m.box(-r, y, -r, -r, y, r, "WOOD_DARK"); m.box(r, y, -r, r, y, r, "WOOD_DARK")
    m.box(-r + 1, -r, -r + 1, r - 1, -r, r - 1, "WOOD")                # plank floor
    for z in (-2, 1):
        m.paint(-r + 1, -r, z, r - 1, -r, z, "WOOD_DARK")
    for x in (-r, r):                                                  # iron corner caps
        for z in (-r, r):
            for y in (-r, r):
                m.set(x, y, z, "METAL")
    m.set_pivot(0, 0, 0)
    return m


def gear_bearing():
    """A connected side's bearing: a bar across the face with an iron bush for the axle.
    Fixed; drawn on the +x face and turned to face each connected side."""
    m = Model("gear_bearing")
    m.box(4, -3, 0, 4, 3, 0, "WOOD_DARK")
    m.box(4, -1, -1, 4, 1, 1, "METAL_DARK")
    m.set(4, 0, 0, "CHARCOAL")
    m.set_pivot(0, 0, 0)
    return m


def gear_panel():
    """A closed side: planks nailed across the face, so it plainly takes no axle. Fixed; drawn
    on the +x face and turned to face each closed side."""
    m = Model("gear_panel")
    m.box(4, -3, -3, 4, 3, 3, "WOOD")
    for z in (-2, 1):
        m.paint(4, -3, z, 4, 3, z, "WOOD_DARK")
    m.box(4, -2, -3, 4, -2, 3, "WOOD_DARK"); m.box(4, 2, -3, 4, 2, 3, "WOOD_DARK")   # battens
    for z in (-3, 3):
        m.set(4, -2, z, "METAL_DARK"); m.set(4, 2, z, "METAL_DARK")                   # nails
    m.set_pivot(0, 0, 0)
    return m


def gear_crown():
    """A wooden crown wheel just inside a connected side, its pegs pointing into the cage;
    turns about x with the axle (the game turns it to face each connected side)."""
    m = Model("gear_crown")
    _ring(m, "x", 0, 2.8, 3, 3, "WOOD_LIGHT")
    _ring(m, "x", 2.0, 2.8, 3, 3, "WOOD")                   # rim
    for k in range(8):                                      # pegs, pointing inwards
        a = k * 2 * math.pi / 8
        m.set(2, round(math.cos(a) * 2.2), round(math.sin(a) * 2.2), "HONEY")
    for k in range(4):                                      # spokes, to see it turn
        _spoke(m, "x", k * math.pi / 2 + math.pi / 4, 0.8, 1.8, 1, 3, 3, "WOOD_DARK")
    m.set(3, 0, 0, "METAL_DARK")                            # hub
    m.set(2, 0, 0, "METAL_DARK")
    m.set_pivot(0, 0, 0)
    return m


def crank_base():
    """A windlass frame: two little A-trestles on a sill, holding the drum's axle. The axle
    leaves by +x (where the shaft joins); the crank is on the -x side."""
    m = Model("crank_base")
    m.box(-4, -5, -4, 4, -5, 4, "WOOD_DARK")                # sill
    for x in (-1, 4):                                       # A-trestles
        for k in range(0, 5):
            m.box(x, -4 + k, -3 + k // 2, x, -4 + k, -3 + k // 2, "WOOD")
            m.box(x, -4 + k, 3 - k // 2, x, -4 + k, 3 - k // 2, "WOOD")
        m.box(x, 0, -1, x, 1, 1, "WOOD")
        m.set(x, 0, 0, "METAL_DARK")                        # bearing
    m.bevel(only={"WOOD", "WOOD_DARK"})
    m.set_pivot(0, 0, 0)
    return m


def crank_arm():
    """The turning part: a rope drum between the trestles, the axle out to the +x side, and on
    the -x end an iron crank with a wooden grip, all inside the crank's block; turns about x."""
    m = Model("crank_arm")
    _ring(m, "x", 0, 2.4, 0, 3, "WOOD")                     # drum
    _ring(m, "x", 1.4, 2.6, 1, 2, "SACK")                    # rope wound on it
    _ring(m, "x", 1.4, 2.6, 1, 1, "SACK_SHADE")
    _ring(m, "x", 2.4, 3.2, 0, 0, "WOOD_DARK")               # rims
    _ring(m, "x", 2.4, 3.2, 3, 3, "WOOD_DARK")
    # (the axle runs on through the trestles' iron bearings, which the base draws)
    m.box(-2, 0, 0, -2, 4, 0, "METAL")                       # crank web
    m.box(-5, 4, 0, -3, 4, 0, "WOOD_LIGHT")                  # grip
    m.set_pivot(0, 0, 0)
    return m


WHEEL_R = 23


def _wheel_paddles(m, x0, x1):
    """Twelve flat paddles from x0 to x1, out to 24 (inside the wheel's 5 x 5 blocks)."""
    R = WHEEL_R
    for k in range(12):
        a = k * math.pi / 6 + math.pi / 12
        ca, sa = math.cos(a), math.sin(a)
        for r in range(R - 5, R + 2):
            y, z = round(ca * r), round(sa * r)
            m.box(x0, y, z, x1, y, z, "WOOD_LIGHT" if r < R + 1 else "WOOD")


def _wheel_drum(m, x0, x1):
    _ring(m, "x", 1.6, 4.4, x0, x1, "WOOD_DARK")          # hub
    _ring(m, "x", 0, 1.6, x0, x1, "METAL")                # axle


def waterwheel():
    """The middle of a water wheel (x -3..2 of its block): hub, axle and paddles. Turns about x.
    At each end the game adds waterwheel_end_* (rim and spokes) or, where another wheel turns
    beside it on the same axle, waterwheel_join_* (the paddles carry on): wheels in a row read
    as one wide wheel, each block of it catching its own water."""
    m = Model("waterwheel")
    _wheel_paddles(m, -3, 2)
    _wheel_drum(m, -3, 2)
    m.set_pivot(0, 0, 0)
    return m


def waterwheel_end(side):
    """An open end: a plank rim on eight spokes, an iron band on the hub. side +1: x 3..4, -1: x -5..-4."""
    m = Model("waterwheel_end_" + ("pos" if side > 0 else "neg"))
    R = WHEEL_R
    x0, x1 = (3, 4) if side > 0 else (-5, -4)
    _ring(m, "x", R - 3.2, R - 0.6, x0, x1, "WOOD")
    _ring(m, "x", R - 0.6, R + 0.3, x0, x1, "WOOD_DARK")
    for k in range(8):
        _spoke(m, "x", k * math.pi / 4, 4.5, R - 3, 2, x0, x1, "WOOD_DARK")
    _wheel_drum(m, x0, x1)
    _ring(m, "x", 3.4, 4.4, x1 if side > 0 else x0, x1 if side > 0 else x0, "METAL_DARK")
    m.set_pivot(0, 0, 0)
    return m


def waterwheel_join(side):
    """Where another wheel turns beside it: the paddles and drum carry on to the block's edge."""
    m = Model("waterwheel_join_" + ("pos" if side > 0 else "neg"))
    x0, x1 = (3, 4) if side > 0 else (-5, -4)
    _wheel_paddles(m, x0, x1)
    _wheel_drum(m, x0, x1)
    m.set_pivot(0, 0, 0)
    return m


# The millstone (3 x 2 x 3 blocks; voxels x -15..14, y -5..14, z -15..14). The drive axle comes
# in at the middle of the -x side, low (y 0), and ends in a crown wheel (mill_crown) whose
# pegs drive the cogs round the runner stone's collar: a big wheel driven by a small one, so the
# stone turns slowly and strongly (3/8 of the axle's speed). Grain trickles from a hanging shoe
# into the runner's eye; flour comes out between the stones and down a spout into a sack.

MILL_RATIO = 0.375


def millstone():
    m = Model("millstone")
    _ring(m, "y", 0, 8.9, -5, -3, "STONE")                # bed stone
    _ring(m, "y", 8.9, 9.9, -5, -2, "WOOD")               # low curb round it
    _ring(m, "y", 9.0, 9.8, -4, -4, "METAL_DARK")         # its hoop (clear of the crown's pegs)
    _ring(m, "y", 7.8, 8.9, -2, -2, "FLOUR")              # flour driven out round the edge
    for z in (-14, 12):                                   # frame: two posts and a beam over the eye
        m.box(-1, -5, z, 0, 12, z + 1, "WOOD_DARK")
    m.box(-1, 13, -14, 0, 14, 13, "WOOD")
    m.box(-1, 12, -1, 0, 12, 0, "METAL_DARK")             # the spindle's top bearing
    for z in (-14, 12):                                   # feet
        m.box(-3, -5, z, 2, -5, z + 1, "WOOD_DARK")
    # The hanging shoe feeding grain into the eye, on two cords from the beam.
    m.box(-1, 8, 2, 0, 8, 7, "WOOD")
    m.box(-2, 9, 2, -2, 9, 7, "WOOD_DARK"); m.box(1, 9, 2, 1, 9, 7, "WOOD_DARK")
    m.box(-1, 9, 3, 0, 9, 7, "WHEAT")
    m.set(-1, 9, 6, "WHEAT_DARK"); m.set(0, 9, 4, "WHEAT_DARK")
    for z in (3, 7):
        m.box(-1, 10, z, -1, 12, z, "SACK_SHADE")
    # Bearing for the drive axle where it comes in (its post clear of the turning axle's corners).
    m.box(-15, -5, -1, -14, -3, 1, "WOOD_DARK")
    _ring(m, "x", 2.2, 2.9, -15, -15, "METAL_DARK")   # bearing ring, clear of the square axle's corners as it turns
    # Flour spout on the +x side and the sack under it.
    m.box(10, -1, -1, 11, -1, 1, "WOOD_DARK")
    m.box(10, 0, -1, 11, 0, -1, "WOOD_DARK"); m.box(10, 0, 1, 11, 0, 1, "WOOD_DARK")
    m.set(11, -2, 0, "FLOUR")
    m.box(11, -5, -3, 14, -3, 3, "SACK")
    m.paint(11, -5, -3, 14, -5, 3, "SACK_SHADE")
    m.box(12, -2, -2, 14, -2, 2, "SACK")
    m.box(12, -2, -1, 13, -2, 1, "FLOUR")
    m.bevel(only={"WOOD", "WOOD_DARK", "STONE"})
    m.set_pivot(0, 0, 0)
    return m


def millstone_runner():
    """The upper stone with a cogged wooden collar, its grooves, the iron rynd in its eye and
    the spindle up to the beam; turns about y. Eight-fold, so the turn reads the same each lap."""
    m = Model("millstone_runner")
    _ring(m, "y", 1.6, 7.6, -1, 2, "STONE")
    for k in range(8):                                    # grooves on top
        _spoke(m, "y", k * math.pi / 4, 2.5, 7, 1, 2, 2, "STONE_DARK")
    _ring(m, "y", 7.6, 8.6, -1, 1, "WOOD")                # collar
    _ring(m, "y", 8.0, 8.6, 0, 0, "METAL_DARK")           # its iron band
    for k in range(16):                                   # cogs standing up from the collar
        a = k * 2 * math.pi / 16
        x, z = round(math.cos(a) * 8.7), round(math.sin(a) * 8.7)
        m.box(x, 2, z, x, 3, z, "WOOD_DARK")
    _ring(m, "y", 0.6, 1.6, 2, 2, "METAL_DARK")           # rynd round the eye
    _ring(m, "y", 0, 0.6, -1, 11, "METAL_DARK")           # spindle
    m.bevel(only={"STONE"})
    m.set_pivot(0, 0, 0)
    return m


def mill_crown():
    """The drive axle's end: a wooden crown wheel whose pegs catch the runner's cogs; turns about x."""
    m = Model("mill_crown")
    for x in range(-15, -12):                              # the axle, like the shafts
        for u in (-1, 0, 1):
            for v in (-1, 0, 1):
                m.set(x, u, v, "WOOD_DARK" if v == 1 and u == 0 else "WOOD")
    _ring(m, "x", 0, 4.2, -12, -11, "WOOD")
    _ring(m, "x", 3.2, 4.2, -12, -11, "WOOD_DARK")         # rim
    for k in range(4):
        _spoke(m, "x", k * math.pi / 2, 1, 3, 1, -11, -11, "WOOD_LIGHT")
    for k in range(10):                                    # pegs, pointing at the stone
        a = k * 2 * math.pi / 10
        m.set(-10, round(math.cos(a) * 3.4), round(math.sin(a) * 3.4), "HONEY")
    _ring(m, "x", 0, 1.2, -12, -10, "METAL_DARK")          # hub
    m.set_pivot(0, 0, 0)
    return m


# The sawmill: a water-powered frame saw (3 x 3 x 5 blocks; voxels x -15..14, y -5..24,
# z -25..24). The drive axle comes in at the middle of the -x side (y 0) and turns a crank
# wheel (saw_crank). Its pin drives a pitman rod (saw_pitman) that lifts and drops the sash
# (saw_sash), a wooden frame holding a straight blade, sliding between four guide posts. The log
# rides on a carriage (saw_carriage) along the track and through the blade a little each stroke.

SAW_R = 3        # crank radius, voxels
SAW_L = 9        # pitman length, voxels
SAW_PIN_X = -12  # the pitman's plane
SAW_LOG_Y = 11   # the log's axis


def sawmill():
    m = Model("sawmill")
    # The track: two rails along z on posts with feet turned outwards, wide enough apart for
    # the sawyer to walk between them, behind the log.
    for x in (-7, 6):
        out = -1 if x < 0 else 1
        for z in (-23, -12, 11, 22):
            m.box(x, -4, z, x + 1, 2, z + 1, "WOOD")
            m.box(x + (1 if out > 0 else -1), -5, z - 1, x + (2 if out > 0 else 0), -5, z + 2, "WOOD_DARK")
        m.box(x, 3, -25, x + 1, 4, 24, "WOOD_DARK")
        for z in (-24, 23):
            m.box(x, 3, z, x + 1, 4, z, "METAL_DARK")
    # Guide frame: four posts in pairs either side of the sash, a head beam over each pair,
    # and a cross beam over all.
    for x in (-9, 8):
        for z in (-3, 2):
            m.box(x, -5, z, x + 1, 22, z + 1, "WOOD_DARK")
            out = -1 if z < 0 else 1                               # foot, spread away from the sash's path
            m.box(x - 1, -5, z if out > 0 else z - 1, x + 2, -4, z + 2 if out > 0 else z + 1, "WOOD")
        m.box(x, 23, -3, x + 1, 24, 3, "WOOD")                     # head beam
        for y in (2, 12, 20):                                      # iron straps on the guides
            m.box(x, y, -3, x + 1, y, -3, "METAL_DARK"); m.box(x, y, 3, x + 1, y, 3, "METAL_DARK")
    for z in (-3, 2):
        m.box(-9, 23, z, 9, 24, z + 1, "WOOD_DARK")                # cross beams
    # Drive axle bearing on the -x side.
    m.box(-15, -5, -1, -15, -3, 1, "WOOD_DARK")
    _ring(m, "x", 2.2, 2.9, -15, -15, "METAL_DARK")   # bearing ring, clear of the square axle's corners as it turns
    # Logs waiting on the -x side, planks stacked on the +x side, sawdust under the blade's exit.
    for (y, x) in ((-3, -13), (1, -13)):
        _ring(m, "z", 0, 2.2, 8, 22, "WOOD_DARK", centre=(x, y, 0))
        _ring(m, "z", 0, 2.2, 22, 22, "WOOD_LIGHT", centre=(x, y, 0))
        _ring(m, "z", 0, 0.9, 22, 22, "WOOD", centre=(x, y, 0))
    for i in range(4):
        m.box(10, -5 + i, 8 - i % 2, 14, -5 + i, 20 - i % 2, "WOOD_LIGHT" if i % 2 == 0 else "WOOD")
    for x, z, h in ((-2, -6, 0), (-1, -5, 1), (0, -6, 2), (1, -4, 1), (2, -7, 0), (0, -9, 0),
                    (-3, -8, 0), (1, -10, 0), (3, -5, 0), (-1, -7, 1)):
        m.box(x, -5, z, x, -5 + h, z, "STRAW_LIGHT")
    m.bevel(only={"WOOD", "WOOD_DARK"})
    m.set_pivot(0, 0, 0)
    return m


def saw_crank():
    """The iron crank on the end of the drive axle: a web out to the pin the pitman hangs on,
    and a counterweight opposite; turns about x."""
    m = Model("saw_crank")
    for x in range(-15, -13):
        for u in (-1, 0, 1):
            for v in (-1, 0, 1):
                m.set(x, u, v, "WOOD_DARK" if v == 1 and u == 0 else "WOOD")
    m.box(-13, -1, -1, -13, SAW_R, 1, "METAL")              # the web
    m.box(-13, -3, -2, -13, -2, 2, "METAL_DARK")            # counterweight
    m.box(-13, SAW_R, -1, -13, SAW_R, 1, "METAL_DARK")
    m.set(SAW_PIN_X, SAW_R, 0, "METAL_DARK")                # the pin
    m.set_pivot(0, 0, 0)
    return m


def saw_pitman():
    """The pitman rod, hanging from its top eye (the pivot) down to the crank pin."""
    m = Model("saw_pitman")
    m.box(0, -SAW_L + 1, -1, 0, -1, 0, "WOOD")
    m.box(0, -SAW_L + 2, -1, 0, -2, -1, "WOOD_DARK")
    for y in (0, -SAW_L):
        m.set(0, y, 0, "METAL_DARK")
    m.set_pivot(0, 0, 0)
    return m


def saw_sash():
    """The sash at mid-stroke: rails and stiles of timber, the straight blade strained between
    iron buckles, and the arm the pitman lifts it by."""
    m = Model("saw_sash")
    for x in (-9, 8):                                       # stiles, between the guide posts
        m.box(x, -2, -1, x + 1, 19, 1, "WOOD")
    m.box(-9, -2, -1, 9, -1, 1, "WOOD")                     # bottom rail
    m.box(-9, 18, -1, 9, 19, 1, "WOOD")                     # top rail
    m.box(0, 0, 0, 0, 17, 0, "METAL_LIGHT")                 # the blade
    for y in range(3, 16, 2):                               # its teeth, facing the log
        m.set(0, y, 1, "METAL")
    m.box(-1, 0, -1, 1, 1, 1, "METAL_DARK")                 # buckle on the bottom rail
    m.box(-1, 18, -1, 1, 18, 1, "METAL_DARK")               # and its mate set in the top rail
    m.box(-11, SAW_L, 0, -10, SAW_L + 1, 0, "WOOD_DARK")    # arm out to the pitman
    m.box(SAW_PIN_X, SAW_L, 0, SAW_PIN_X, SAW_L + 1, 0, "METAL_DARK")
    m.bevel(only={"WOOD"})
    m.set_pivot(0, 0, 0)
    return m


def saw_carriage():
    """The log carriage: two timbers on the rails with iron wheels, a little shorter than the
    log so the sawyer's hands meet the log, not the carriage. The middle is open, so the blade
    passes between the timbers."""
    m = Model("saw_carriage")
    for x in (-7, 5):
        m.box(x, 5, -10, x + 2, 6, 10, "WOOD")
        for z in (-8, 0, 8):
            m.box(x, 5, z - 1, x + 2, 5, z + 1, "METAL_DARK")
    m.bevel(only={"WOOD"})
    m.set_pivot(0, 0, 0)
    return m


def saw_log():
    """The log on the carriage, held by two iron dogs."""
    m = Model("saw_log")
    y = SAW_LOG_Y
    _ring(m, "z", 0, 3.6, -11, 11, "WOOD_DARK", centre=(0, y, 0))
    for z in (-11, 11):
        _ring(m, "z", 0, 3.6, z, z, "WOOD_LIGHT", centre=(0, y, 0))
        _ring(m, "z", 0, 1.5, z, z, "WOOD", centre=(0, y, 0))
    for z in (-8, 8):                                       # dogs clamping it, standing on the timbers
        for x in (-4, 4):
            m.box(x, 8, z, x, y, z, "METAL_DARK")
            m.box(x + (-1 if x < 0 else 1), 7, z, x + (-1 if x < 0 else 1), 8, z, "METAL_DARK")
    m.bevel(only={"WOOD_DARK"})
    m.set_pivot(0, 0, 0)
    return m


# ---------------------------------------------------------------------------- props

def banner_pole():
    m = Model("banner_pole")
    m.box(-1, 0, -1, 0, 43, 0, "WOOD_DARK")
    m.box(-2, 0, -2, 1, 1, 1, "STONE")                            # a stone foot
    m.box(-2, 44, -2, 1, 46, 1, "HONEY")                          # finial
    m.set(-1, 47, -1, "HONEY_DARK")
    m.box(-1, 36, -1, 0, 36, 0, "HONEY")                          # the ring holding the flag
    m.set_pivot(0, 0, 0)
    return m


def banner_flag(part):
    """One of three strips of the flag (they wave as a chain). Strip 0 is by the pole."""
    m = Model(f"banner_flag_{part}")
    w = 5
    m.box(0, -12, 0, w - 1, 0, 0, "TERRACOTTA")
    m.box(0, -13, 0, w - 1, -13, 0, "HONEY")                      # a fringe
    m.box(0, 0, 0, w - 1, 0, 0, "TERRACOTTA_DARK")
    # A little house emblem, spread over the three strips (x from 0 to 14 overall).
    emblem = {(6, -4), (7, -4), (8, -4), (5, -5), (6, -5), (7, -5), (8, -5), (9, -5),
              (6, -6), (8, -6), (6, -7), (8, -7), (6, -8), (7, -8), (8, -8), (7, -3)}
    for (x, y) in emblem:
        lx = x - part * w
        if 0 <= lx < w:
            m.set(lx, y, 0, "HONEY")
    if part == 2:
        for y in range(-12, 1, 3):
            m.set(w - 1, y, 0, "TERRACOTTA_DARK")                # a notched edge
    m.set_pivot(0, 0, 0)
    return m


def campfire():
    """The colony's campfire by the banner: the village hearth's square pit with its cabin of
    logs, centred on its spot (the fire itself is drawn in glowing cubes, CubeFx.Fire)."""
    import things
    m = Model("campfire")
    things.hearth_pit(m, -9, -9)
    m.set_pivot(0, 0, 0)
    return m


def flame(size):
    m = Model(f"flame_{size}")
    if size == "big":
        layers = [(3, "FLAME_3"), (3, "FLAME_3"), (2, "FLAME_2"), (2, "FLAME_2"), (1, "FLAME_2"), (1, "FLAME_1"), (0, "FLAME_1")]
    else:
        layers = [(2, "FLAME_2"), (1, "FLAME_2"), (1, "FLAME_1"), (0, "FLAME_1")]
    for y, (r, col) in enumerate(layers):
        m.box(-r, y, -r, r, y, r, col)
        if r >= 2:
            m.clear(-r, y, -r, -r, y, -r); m.clear(r, y, r, r, y, r)
    m.set_pivot(0, 0, 0)
    return m


def wheat(stage):
    """A cell of wheat: sprout, young, grown or ripe."""
    m = Model("wheat_" + stage)
    spots = [(-3, -3), (1, -4), (4, -1), (-4, 1), (0, 0), (3, 3), (-1, 4), (-3, 4)]
    height = {"sprout": 2, "young": 5, "grown": 8, "ripe": 9}[stage]
    for i, (x, z) in enumerate(spots):
        h = height - (i % 3 == 0)
        stalk = {"sprout": "LEAF_LIGHT", "young": "LEAF", "grown": "LEAF", "ripe": "STRAW"}[stage]
        m.box(x, 0, z, x, h - 1, z, stalk)
        if stage in ("young", "grown"):
            m.set(x + 1, h // 2, z, "LEAF_LIGHT")                 # a leaf
        if stage == "grown":
            m.box(x, h, z, x, h + 1, z, "SAGE")
        if stage == "ripe":
            m.box(x, h, z, x, h + 2, z, "WHEAT")
            m.set(x + 1, h + 1, z, "WHEAT_DARK")
            m.set(x - 1, h + 2, z, "WHEAT")
    m.set_pivot(0, 0, 0)
    return m


CROP_SPOTS = [(-3, -3), (2, -3), (-3, 2), (2, 2)]


def crop(kind, stage):
    """A cell of one of the field crops at a stage (sprout, young, grown, ripe): big leaves in
    two greens, the crop itself in flat blocks when ripe (no dots)."""
    m = Model(f"{kind}_{stage}")
    grow = {"sprout": 0, "young": 1, "grown": 2, "ripe": 3}[stage]
    for i, (x, z) in enumerate(CROP_SPOTS):
        if kind in ("carrot", "turnip"):
            h = 1 + grow
            m.box(x, 0, z, x + 1, h - 1, z, "LEAF" if i % 2 else "LEAF_LIGHT")       # tufts
            if grow >= 2:
                m.box(x, h, z, x, h, z, "LEAF_LIGHT")
            if stage == "ripe":
                col = "CARROT" if kind == "carrot" else "TURNIP"
                m.box(x, 0, z + 1, x + 1, 1, z + 1, col)                              # the root shows
                if kind == "turnip":
                    m.box(x, 2, z + 1, x + 1, 2, z + 1, "TURNIP_TOP")
        elif kind == "corn":
            if i % 2:                                                                 # two tall stalks
                continue
            h = [2, 6, 11, 12][grow]
            m.box(x, 0, z, x, h - 1, z, "LEAF")
            if grow >= 1:
                m.set(x + 1, h // 2, z, "LEAF_LIGHT"); m.set(x - 1, h // 2 + 2, z, "LEAF_LIGHT")
            if grow >= 2:
                m.box(x, h, z, x, h + 1, z, "STRAW")                                 # tassel
            if stage == "ripe":
                m.box(x + 1, h // 2 - 1, z, x + 1, h // 2 + 1, z, "CORN")
                m.set(x + 1, h // 2 + 2, z, "CORN_HUSK")
        elif kind == "pumpkin":
            if i > 0:
                m.box(x, 0, z, x + 1, 0, z, "LEAF" if i % 2 else "LEAF_LIGHT")       # the vine's leaves
                continue
            m.box(-1, 0, -1, 0, 0, 0, "LEAF")
            if grow >= 1:
                r = [0, 1, 2, 2][grow]
                col = "LEAF_LIGHT" if grow < 3 else "PUMPKIN"
                m.box(-r, 0, -r, r, r + (grow >= 3), r, col)
                if grow >= 3:
                    m.paint(-r, 0, -r, r, 0, r, "PUMPKIN_DARK", where="PUMPKIN")
                    m.set(0, r + 2, 0, "WOOD_DARK")                                   # stem
        else:  # flax and the dye flower: thin stalks, flowers on top when ripe
            h = [2, 4, 7, 8][grow]
            for dx in (0, 1):
                m.box(x + dx, 0, z, x + dx, h - 1 - dx, z, "LEAF")
            if grow >= 2:
                m.set(x, h, z, "SAGE")
            if stage == "ripe":
                col = "FLAX_FLOWER" if kind == "flax" else "DYE_FLOWER"
                m.box(x, h, z, x + 1, h, z, col)
                m.set(x, h + 1, z, col)
    m.set_pivot(0, 0, 0)
    return m


def seed_stake():
    """A little stake marking a field cell not tilled yet."""
    m = Model("seed_stake")
    m.box(0, 0, 0, 0, 3, 0, "WOOD")
    m.box(-1, 3, 0, 1, 4, 0, "SACK")
    m.set_pivot(0, 0, 0)
    return m


# A fence's neighbours, fences or gates on that side (+x, +z, -x, -z).
FENCE_PX, FENCE_PZ, FENCE_NX, FENCE_NZ = 1, 2, 4, 8
FENCE_NAMES = {"rail": "fence", "picket": "fence_2", "lattice": "fence_3", "stone": "fence_4"}


# The low stone wall, laid in four courses two voxels high (long stones lying down, their joints
# staggered from course to course) so that blocks side by
# side meet course for course; in each block its stones (lengths along the wall, summing to the
# block's ten voxels), the pairs of voxels sunk into its faces and the dips broken from its top
# (u0, u1 along it, across both faces with 0 or one face with 1 or -1) vary with one of three
# layouts, which the game picks by the block's place, so no stretch of wall repeats.
_WALL_COURSES = ((0, 2), (2, 4), (4, 6), (6, 8))
_WALL_LAYOUTS = [
    {"stones": ([6, 4], [3, 4, 3], [5, 5], [4, 6]),
     "tones": ("STONE", "STONE", "STONE_SOFT_LIGHT", "STONE", "STONE_SOFT_DARK", "STONE", "STONE", "STONE", "STONE"),
     "sunk": ((-3, 1, 1), (-2, 1, 1), (2, 5, 1), (3, 5, 1), (2, 3, -1), (3, 3, -1), (-5, 6, -1), (-4, 6, -1)),
     "dips": ((-1, 0, 0), (3, 3, 1), (-4, -4, -1))},
    {"stones": ([4, 6], [6, 4], [3, 4, 3], [5, 5]),
     "tones": ("STONE_SOFT_DARK", "STONE", "STONE", "STONE", "STONE", "STONE", "STONE_SOFT_LIGHT", "STONE", "STONE"),
     "sunk": ((1, 4, 1), (2, 4, 1), (-4, 7, 1), (-3, 7, 1), (-4, 1, -1), (-3, 1, -1), (0, 6, -1), (1, 6, -1)),
     "dips": ((2, 3, 0), (-3, -3, 1), (-1, -1, -1))},
    {"stones": ([5, 5], [3, 7], [6, 4], [4, 3, 3]),
     "tones": ("STONE", "STONE_SOFT_DARK", "STONE", "STONE", "STONE", "STONE_SOFT_LIGHT", "STONE", "STONE", "STONE"),
     "sunk": ((-1, 6, 1), (0, 6, 1), (3, 2, 1), (4, 2, 1), (0, 1, -1), (1, 1, -1), (-4, 4, -1), (-3, 4, -1)),
     "dips": ((-4, -4, 0), (1, 1, -1), (2, 3, 1))},
]


def _wall_shade(layout, u, y):
    """The shade of the wall at u along it (-5..4 in its block) and height y, in a layout."""
    L = _WALL_LAYOUTS[layout]
    k = 0
    for c, (y0, y1) in enumerate(_WALL_COURSES):
        start = -5
        for n in L["stones"][c]:
            if y0 <= y < y1 and start <= u < start + n:
                return L["tones"][k % len(L["tones"])]
            start += n
            k += 1
    return "STONE"


def _wall(m, layout, along_x, u0, u1):
    """A stretch of the low wall, u0..u1 along it, four voxels thick (-2..1 across), its stones in
    the layout, its sunk voxels and the stones broken from its top where they fall in the stretch."""
    def put(u, y, w, col):
        m.set(u, y, w, col) if along_x else m.set(w, y, u, col)
    def clear(u, y, w):
        m.clear(u, y, w, u, y, w) if along_x else m.clear(w, y, u, w, y, u)
    for u in range(u0, u1 + 1):
        for y in range(0, 8):
            for w in (-2, -1, 0, 1):
                put(u, y, w, _wall_shade(layout, u, y))
        for w in (-2, -1, 0, 1):
            put(u, 8, w, "STONE_LIGHT")
    for (u, y, face) in _WALL_LAYOUTS[layout]["sunk"]:   # pairs of voxels sunk into its faces
        if u0 <= u <= u1:
            clear(u, y, 1 if face > 0 else -2)
            put(u, y, 0 if face > 0 else -1, "STONE_DARK")
    for (a, b, face) in _WALL_LAYOUTS[layout]["dips"]:   # stones broken from its top
        for u in range(max(a, u0), min(b, u1) + 1):
            for w in ((-2, -1, 0, 1) if face == 0 else ((1,) if face > 0 else (-2,))):
                clear(u, 8, w)
                put(u, 7, w, "STONE_LIGHT") if face == 0 else None


def _stone_pillar(m):
    """The stone fence's pillar in the middle of its block, above a villager's waist: square and
    straight, plain stone, its top cut flat."""
    m.box(-2, 0, -2, 1, 10, 1, "STONE")
    m.box(-2, 10, -2, 1, 10, 1, "STONE_LIGHT")


def _fence_post(m):
    """The fence's post in the middle of its block, waist high: a square shaft from the ground, its
    top cut flat."""
    m.box(-1, 0, -1, 0, 9, 0, "WOOD_DARK")
    m.box(-1, 9, -1, 0, 9, 0, "WOOD")


def _fence_arm(m, side, style):
    """The fence's infill from its post to the block's edge on one side (0 +x, 1 +z, 2 -x, 3 -z),
    drawn along +x and turned."""
    cells = {}
    def put(x, y, z, col):
        cells[(x, y, z)] = col
    if style == "picket":
        for y in (3, 7):
            for x in range(1, 5):
                for z in (-1, 0):
                    put(x, y, z, "WOOD")
        for i, x in enumerate((2, 4)):
            top = 8 if i == 0 else 9
            for y in range(1, top + 1):
                put(x, y, 0, "WOOD_LIGHT")
    elif style == "rail":
        for y in (2, 5, 8):
            for x in range(1, 5):
                for z in (-1, 0):
                    put(x, y, z, "WOOD" if y != 8 else "WOOD_LIGHT")
    else:   # lattice
        for x in range(1, 5):
            for y in range(1, 9):
                if y in (1, 8) or x % 2 == 0 or y % 2 == 0 and x in (1, 3) and False:
                    put(x, y, 0, "WOOD")
        for x in range(1, 5):
            for y in range(1, 9):
                if (x + y) % 2 == 0 and 1 < y < 8:
                    put(x, y, 0, "WOOD_LIGHT")
    for (x, y, z), col in cells.items():
        for _ in range(side):
            x, z = -z - 1, x                                 # a quarter turn about the post's middle
        m.set(x, y, z, col)


def fence(style="rail", mask=0, layout=0):
    """A fence waist high in one of four styles (rails, pickets between two rails, a lattice, a low
    wall of big stones, a stone pillar only at its corners, Ts, crosses and ends): its post in the
    middle of its block and its infill reaching to each side with a fence or gate next to it (mask:
    FENCE_PX, FENCE_PZ, FENCE_NX, FENCE_NZ; the model {name}_j{mask}); alone, it runs along x. The
    stone wall comes in three layouts of its stones (_v{layout}) so that a long wall never repeats."""
    name = FENCE_NAMES[style]
    if mask:
        name += f"_j{mask}"
    if style == "stone":
        name += f"_v{layout}"
    m = Model(name)
    sides = [i for i, b in enumerate((FENCE_PX, FENCE_PZ, FENCE_NX, FENCE_NZ)) if mask & b] if mask else [0, 2]
    straight = sorted(sides) in ([0, 2], [1, 3])
    if style == "stone":
        if straight:
            _wall(m, layout, sides[0] in (0, 2), -5, 4)      # a straight run: the wall runs on through
        else:
            for side in sides:                               # a corner, a T, a cross or an end:
                along_x = side in (0, 2)
                _wall(m, layout, along_x, 2, 4) if side in (0, 1) else _wall(m, layout, along_x, -5, -3)
            _stone_pillar(m)                                 # a pillar in the middle
        m.set_pivot(0, 0, 0)
        return m
    _fence_post(m)
    for side in sides:
        _fence_arm(m, side, style)
    m.set_pivot(0, 0, 0)
    return m


def groups():
    machines = [shaft(), shaft(vertical=True), gearbox(), gear_bearing(), gear_panel(), gear_crown(), crank_base(), crank_arm(),
                waterwheel(), waterwheel_end(1), waterwheel_end(-1), waterwheel_join(1), waterwheel_join(-1), millstone(), millstone_runner(), mill_crown(),
                sawmill(), saw_crank(), saw_pitman(), saw_sash(), saw_carriage(), saw_log()]
    props = [banner_pole()] + [banner_flag(i) for i in range(3)] + [campfire(), flame("big"), flame("small")]
    props += [wheat(s) for s in ("sprout", "young", "grown", "ripe")] + [seed_stake()]
    props += [fence(style, mask) for style in ("rail", "picket", "lattice") for mask in range(16)]
    props += [fence("stone", mask, layout) for mask in range(16) for layout in range(len(_WALL_LAYOUTS))]
    props += [crop(k, s) for k in ("carrot", "turnip", "corn", "pumpkin", "flax", "dyeflower") for s in ("sprout", "young", "grown", "ripe")]
    return [("machines", machines), ("props", props)]
