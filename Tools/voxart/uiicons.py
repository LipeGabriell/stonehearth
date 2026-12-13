"""
The interface's icons (the command bar, the counters at the top, the windows' headings), drawn
as simple pixel art in the manner of Stonehearth's menu icons: a coarse square grid, big plain
shapes, each part in its own dark outline, one flat tone per part with a lighter top edge and a
darker bottom and right edge.

    python Tools/voxart/uiicons.py [--preview C:/some/folder/sheet.png]

Writes Assets/Game/Client/Resources/Sprites/uiicons/<name>.png (each art pixel a 5x5 block),
named after the white silhouette each replaces (icons/<name> or items/<name>): the interface
uses the coloured one in its place, as it is. The heart is drawn in light greys so the interface
can still colour it (the colony's mood).
"""
import os
import sys

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Game", "Client", "Resources", "Sprites", "uiicons")

N = 24        # art pixels a side
SCALE = 5     # file pixels per art pixel

OUTLINE = (40, 27, 20)

# Per material: (light top edge, body, dark bottom/right edge).
MAT = {
    "wood": ((196, 142, 88), (160, 110, 64), (116, 78, 46)),
    "darkwood": ((140, 96, 58), (110, 74, 44), (82, 54, 33)),
    "gold": ((255, 226, 128), (236, 178, 62), (184, 124, 38)),
    "red": ((232, 108, 84), (198, 68, 50), (146, 44, 36)),
    "green": ((156, 204, 100), (104, 160, 64), (66, 112, 44)),
    "stone": ((206, 201, 190), (164, 159, 150), (118, 114, 108)),
    "steel": ((232, 240, 246), (182, 196, 208), (120, 134, 150)),
    "plaster": ((255, 246, 224), (238, 222, 186), (204, 182, 140)),
    "plastershade": ((222, 204, 166), (206, 186, 146), (176, 154, 112)),
    "skin": ((250, 214, 176), (230, 178, 134), (196, 140, 100)),
    "blue": ((136, 176, 224), (84, 126, 182), (56, 88, 134)),
    "hair": ((140, 92, 56), (108, 68, 40), (80, 50, 30)),
    "hairlight": ((206, 150, 84), (176, 120, 62), (136, 88, 44)),
    "roof": ((224, 128, 82), (198, 96, 60), (150, 66, 42)),
    "lamp": ((255, 244, 170), (255, 220, 100), (232, 170, 60)),
    "sack": ((232, 208, 158), (208, 178, 124), (168, 136, 88)),
    "earth": ((150, 108, 72), (124, 88, 58), (94, 64, 42)),
    "paper": ((255, 250, 236), (242, 230, 204), (212, 194, 160)),
    "grey": ((255, 255, 255), (232, 232, 232), (190, 190, 190)),     # tinted by the interface
    "iron": ((150, 160, 172), (104, 114, 126), (72, 80, 92)),
    "bread": ((240, 190, 116), (208, 144, 76), (160, 100, 48)),
    "meat": ((214, 120, 92), (178, 86, 62), (130, 58, 42)),
    "wicker": ((226, 186, 120), (198, 152, 90), (150, 108, 60)),
    "grass": ((150, 198, 98), (112, 166, 70), (76, 122, 48)),
    "cheek": ((238, 150, 130), (230, 140, 120), (210, 120, 100)),
    "blueprint": ((126, 172, 222), (80, 128, 188), (54, 92, 146)),
    "orange": ((255, 188, 96), (240, 146, 52), (196, 104, 30)),
    "pencil": ((255, 224, 120), (240, 190, 60), (196, 140, 36)),
    "roast": ((226, 146, 84), (190, 108, 58), (142, 74, 40)),
    "wool": ((255, 255, 250), (236, 234, 226), (200, 196, 186)),
    "charcoal": ((110, 104, 104), (78, 74, 76), (56, 52, 54)),
    "tunic": ((150, 196, 140), (122, 170, 116), (90, 132, 88)),
    "berry": ((222, 138, 168), (183, 98, 130), (128, 60, 90)),
    "boot": ((140, 94, 58), (112, 72, 42), (84, 52, 30)),
    "water": ((150, 200, 236), (96, 156, 214), (62, 112, 170)),
    "moon": ((255, 246, 210), (240, 222, 160), (200, 178, 112)),
    "storm": ((130, 128, 140), (98, 96, 110), (70, 68, 80)),
    "terracotta": ((226, 140, 104), (206, 120, 88), (160, 84, 58)),
    "leaf": ((132, 196, 92), (90, 156, 62), (58, 110, 42)),
    "tin": ((222, 228, 234), (176, 186, 196), (124, 134, 146)),
    "brass": ((246, 208, 120), (206, 160, 76), (150, 108, 44)),
    "bingreen": ((120, 178, 120), (76, 134, 84), (48, 92, 58)),
    "ivory": ((255, 250, 236), (238, 228, 204), (200, 186, 156)),
    "snow": ((255, 255, 255), (228, 240, 252), (182, 204, 228)),
    "fur": ((214, 172, 124), (178, 136, 96), (132, 98, 66)),
    "cream": ((250, 244, 226), (232, 222, 196), (196, 182, 150)),
    "brick": ((222, 140, 104), (190, 108, 76), (140, 74, 52)),
}


class Icon:
    def __init__(self, name):
        self.name = name
        self.im = Image.new("RGBA", (N, N), (0, 0, 0, 0))

    def _mask(self, draw):
        m = Image.new("L", (N, N), 0)
        draw(ImageDraw.Draw(m))
        px = m.load()
        return {(x, y) for y in range(N) for x in range(N) if px[x, y]}

    def part(self, cells, mat, edges=True, outline=True):
        """One part: its outline, then its fill with a light top edge and a dark bottom and
        right edge. Later parts cover earlier ones, their outlines parting them."""
        light, body, dark = MAT[mat]
        cells = {(x, y) for (x, y) in cells if 0 <= x < N and 0 <= y < N}
        if outline:
            for (x, y) in cells:
                for dx in (-1, 0, 1):
                    for dy in (-1, 0, 1):
                        p = (x + dx, y + dy)
                        if p not in cells and 0 <= p[0] < N and 0 <= p[1] < N:
                            self.im.putpixel(p, OUTLINE + (255,))
        for (x, y) in cells:
            col = body
            if edges:
                if (x, y + 1) not in cells or (x + 1, y) not in cells:
                    col = dark
                elif (x, y - 1) not in cells:
                    col = light
            self.im.putpixel((x, y), col + (255,))
        return self

    def rect(self, x0, y0, x1, y1, mat, **kw):
        return self.part(self._mask(lambda d: d.rectangle([x0, y0, x1, y1], fill=255)), mat, **kw)

    def poly(self, pts, mat, **kw):
        return self.part(self._mask(lambda d: d.polygon(pts, fill=255)), mat, **kw)

    def ellipse(self, x0, y0, x1, y1, mat, **kw):
        return self.part(self._mask(lambda d: d.ellipse([x0, y0, x1, y1], fill=255)), mat, **kw)

    def cells(self, cells, mat, **kw):
        return self.part(set(cells), mat, **kw)

    def dot(self, x, y, col=OUTLINE):
        self.im.putpixel((x, y), col + (255,))
        return self

    def image(self):
        return self.im.resize((N * SCALE, N * SCALE), Image.NEAREST)


def band(x0, y0, n, w, step=(1, -1)):
    """A straight bar w pixels thick along a 45-degree step from (x0, y0)."""
    out = set()
    for k in range(n):
        for t in range(w):
            out.add((x0 + step[0] * k + t, y0 + step[1] * k))
    return out


# ------------------------------------------------------------------------------- the icons

def flag():
    """The colony's banner on its pole (Cidade)."""
    i = Icon("flag")
    i.rect(4, 3, 5, 21, "wood")
    i.poly([(7, 4), (20, 4), (17, 9), (20, 14), (7, 14)], "red")
    i.rect(11, 7, 14, 10, "gold")
    i.rect(3, 1, 6, 2, "gold", edges=False)
    i.rect(2, 20, 7, 21, "stone")
    return i


def people():
    """Three villagers, square heads like theirs, the one in front bigger (Moradores)."""
    i = Icon("people")
    for x, hair in ((1, "hair"), (16, "hairlight")):
        i.rect(x, 14, x + 6, 21, "blue" if x == 1 else "red")
        i.rect(x + 1, 8, x + 5, 13, "skin")
        i.rect(x + 1, 8, x + 5, 9, hair, edges=False)
        i.dot(x + 2, 11).dot(x + 4, 11)
    i.rect(6, 12, 17, 22, "green")
    i.rect(7, 4, 16, 11, "skin")
    i.rect(7, 4, 16, 5, "hair", edges=False)
    i.dot(9, 8).dot(14, 8)
    return i


def house():
    """A cottage at three quarters: plaster walls, a tiled roof, a lit window (Construir)."""
    i = Icon("house")
    i.rect(2, 12, 11, 21, "plastershade")
    i.poly([(12, 12), (16, 7), (21, 12), (21, 21), (12, 21)], "plaster")
    i.poly([(1, 13), (11, 13), (16, 5), (7, 5)], "roof")
    i.rect(4, 15, 7, 18, "lamp")
    i.rect(15, 15, 18, 21, "wood")
    return i


def chair():
    """A wooden chair seen from the side (Colocar)."""
    i = Icon("chair")
    i.rect(5, 2, 8, 21, "wood")                    # back post and back leg
    i.rect(16, 13, 19, 21, "wood")                 # front leg
    i.rect(5, 11, 19, 13, "wood")                  # the seat
    i.rect(8, 4, 9, 10, "darkwood", edges=False)   # the back's rail
    return i


def lumber():
    """A woodcutter's axe (Colher)."""
    i = Icon("lumber")
    i.cells(band(3, 21, 14, 3), "wood")            # the handle
    i.poly([(14, 11), (19, 6), (14, 0), (7, 5), (9, 8)], "steel")   # the head, its blade flaring up and out
    i.poly([(17, 12), (21, 8), (19, 6), (15, 10)], "darkwood", edges=False)   # its poll on the handle
    return i


def farm():
    """A tilled plot with sprouts (Zonas)."""
    i = Icon("farm")
    i.rect(1, 13, 22, 20, "earth")
    for x in (4, 11, 18):
        i.rect(x, 8, x + 1, 12, "green")
        i.rect(x - 2, 7, x - 1, 9, "green", edges=False)
        i.rect(x + 2, 6, x + 3, 8, "green", edges=False)
    return i


def hammer():
    """A smith's hammer (Ofícios)."""
    i = Icon("hammer")
    i.cells(band(3, 21, 12, 3), "wood")            # the handle
    i.poly([(13, 2), (22, 11), (18, 15), (9, 6)], "steel")   # the head, a block across it
    return i


def sword():
    """A sword, point up and to the right (Defesa)."""
    i = Icon("sword")
    i.cells(band(8, 15, 14, 3), "steel")           # the blade
    i.cells(band(6, 20, 4, 2), "darkwood")         # the grip
    i.cells(band(3, 13, 8, 2, step=(1, 1)), "gold")   # the guard, across
    i.rect(2, 20, 4, 22, "gold")                   # the pommel
    return i


def church():
    """A signpost with arrows to the towns around (Vizinhos)."""
    i = Icon("church")
    i.rect(10, 3, 12, 22, "wood")
    i.poly([(3, 4), (17, 4), (20, 7), (17, 10), (3, 10)], "wood")
    i.poly([(20, 12), (6, 12), (3, 15), (6, 18), (20, 18)], "darkwood")
    return i


def book():
    """The diary: a leather-bound book (Diário)."""
    i = Icon("book")
    i.rect(17, 3, 20, 21, "paper")                 # the pages' edge
    i.rect(4, 2, 18, 21, "red")                    # the cover
    i.rect(3, 2, 5, 21, "red", edges=False)        # the spine
    i.rect(9, 8, 13, 12, "gold")
    return i


def heart():
    """A heart in light greys, for the interface to colour (the colony's mood)."""
    i = Icon("heart")
    cells = i._mask(lambda d: (d.ellipse([2, 4, 12, 14], fill=255), d.ellipse([11, 4, 21, 14], fill=255),
                               d.polygon([(2, 10), (21, 10), (12, 20), (11, 20)], fill=255)))
    i.cells(cells, "grey")
    return i


def apple():
    """A red apple with its leaf (food)."""
    i = Icon("apple")
    i.ellipse(2, 6, 21, 22, "red")
    i.rect(11, 2, 12, 6, "darkwood", edges=False)
    i.poly([(14, 4), (17, 1), (21, 1), (18, 5)], "green")
    i.rect(6, 10, 7, 12, "paper", outline=False, edges=False)
    return i


def coins():
    """A stack of gold coins (the colony's wealth)."""
    i = Icon("coins")
    for y in (17, 13, 9, 5):
        i.ellipse(4, y, 19, y + 5, "gold")
    return i


def pouch():
    """A sack tied at the neck, its top flared (the stock)."""
    i = Icon("pouch")
    i.ellipse(2, 9, 21, 22, "sack")
    i.poly([(9, 10), (14, 10), (13, 6), (10, 6)], "sack")
    i.poly([(6, 2), (11, 4), (12, 4), (17, 2), (15, 6), (8, 6)], "sack")
    i.rect(8, 6, 15, 7, "darkwood", edges=False)
    return i



# --------------------------------------------------------------- second tries, two of each

def shield():
    """A heater shield: an iron rim, a red field, a gold band (Defesa)."""
    i = Icon("shield")
    i.poly([(3, 2), (20, 2), (20, 12), (16, 18), (12, 22), (11, 22), (7, 18), (3, 12)], "iron")
    i.poly([(5, 4), (18, 4), (18, 12), (15, 17), (12, 19), (11, 19), (8, 17), (5, 12)], "red", outline=False)
    i.rect(10, 4, 13, 18, "gold", outline=False)
    return i


def shield_sword():
    """A shield with a sword behind it (Defesa)."""
    i = Icon("shield_sword")
    i.cells(band(13, 10, 10, 3), "steel")          # the blade's point out at the top right
    i.cells(band(1, 22, 4, 2), "darkwood")         # the grip at the bottom left
    i.rect(0, 21, 1, 23, "gold", edges=False)
    i.poly([(4, 5), (17, 5), (17, 13), (14, 18), (11, 21), (10, 21), (7, 18), (4, 13)], "iron")
    i.poly([(6, 7), (15, 7), (15, 13), (13, 16), (11, 18), (10, 18), (8, 16), (6, 13)], "blue", outline=False)
    i.rect(9, 7, 12, 17, "gold", outline=False)
    return i


def face():
    """A villager's smiling face (humor)."""
    i = Icon("face")
    i.rect(3, 3, 20, 20, "skin")
    i.rect(3, 3, 20, 6, "hair")
    i.rect(3, 3, 4, 11, "hair", edges=False)
    i.rect(19, 3, 20, 11, "hair", edges=False)
    i.rect(8, 10, 8, 11, "skin", outline=False, edges=False)
    i.dot(8, 10).dot(8, 11).dot(15, 10).dot(15, 11)
    for x, y in ((7, 14), (8, 15), (9, 16), (10, 16), (11, 16), (12, 16), (13, 16), (14, 15), (15, 14)):
        i.dot(x, y)
    i.rect(5, 13, 6, 14, "cheek", outline=False, edges=False)
    i.rect(17, 13, 18, 14, "cheek", outline=False, edges=False)
    return i


def face_sun():
    """A little smiling sun, blocky (humor)."""
    i = Icon("face_sun")
    for x, y in ((11, 0), (11, 21), (0, 11), (21, 11), (3, 3), (19, 3), (3, 19), (19, 19)):
        i.rect(x, y, x + 1, y + 1, "gold", edges=False)
    i.rect(5, 5, 18, 18, "gold")
    i.dot(9, 10).dot(9, 11).dot(14, 10).dot(14, 11)
    for x, y in ((8, 14), (9, 15), (10, 15), (11, 15), (12, 15), (13, 15), (14, 14)):
        i.dot(x, y)
    return i


def anvil():
    """An anvil (Ofícios)."""
    i = Icon("anvil")
    i.rect(6, 17, 19, 21, "iron")                  # the foot
    i.rect(9, 12, 16, 17, "iron")                  # the waist
    i.poly([(1, 7), (6, 7), (6, 11), (4, 10)], "iron")   # the horn
    i.rect(6, 6, 22, 11, "iron")                   # the face
    i.rect(7, 6, 21, 6, "steel", outline=False, edges=False)
    return i


def hammer_saw():
    """A carpenter's saw, laid across (Ofícios)."""
    i = Icon("hammer_saw")
    i.poly([(4, 1), (15, 12), (11, 16), (1, 5)], "steel")       # the blade
    for k in range(0, 11, 2):                      # its teeth
        i.dot(1 + k, 6 + k).dot(0 + k, 6 + k)
    i.poly([(13, 10), (17, 6), (23, 13), (18, 19), (13, 15)], "wood")   # the handle
    i.rect(17, 11, 18, 13, "darkwood", outline=False, edges=False)
    i.dot(17, 11).dot(18, 11).dot(17, 12).dot(18, 12).dot(17, 13).dot(18, 13)
    return i


def stakes():
    """A plot marked out with stakes and a rope (Zonas)."""
    i = Icon("stakes")
    i.poly([(1, 15), (12, 9), (23, 15), (12, 21)], "grass")
    corners = [(3, 10), (11, 6), (20, 10), (12, 15)]
    for (x, y) in corners:
        i.rect(x, y, x + 1, y + 5, "wood")
    rope = [(4, 10), (12, 6), (21, 10), (13, 15)]
    d = ImageDraw.Draw(i.im)
    for k in range(4):
        a, b = rope[k], rope[(k + 1) % 4]
        d.line([a, b], fill=MAT["sack"][0] + (255,), width=1)
    return i


def plot_flag():
    """A marked plot of ground with a little flag (Zonas)."""
    i = Icon("plot_flag")
    i.poly([(1, 15), (12, 9), (23, 15), (12, 21)], "grass")
    d = ImageDraw.Draw(i.im)
    edge = [(3, 15), (12, 10), (21, 15), (12, 20)]
    for k in range(4):                             # a dashed gold border
        (x0, y0), (x1, y1) = edge[k], edge[(k + 1) % 4]
        n = max(abs(x1 - x0), abs(y1 - y0))
        for t in range(0, n, 3):
            x = round(x0 + (x1 - x0) * t / n)
            y = round(y0 + (y1 - y0) * t / n)
            d.point((x, y), fill=MAT["gold"][0] + (255,))
            d.point((x + (1 if x1 > x0 else -1), y), fill=MAT["gold"][0] + (255,))
    i.rect(11, 3, 12, 15, "wood")
    i.poly([(13, 3), (19, 5), (13, 8)], "red")
    return i


def basket():
    """A basket of gathered apples (Colher)."""
    i = Icon("basket")
    ring = i._mask(lambda d: d.ellipse([5, 1, 18, 16], fill=255)) - i._mask(lambda d: d.ellipse([7, 3, 16, 14], fill=255))
    i.cells({p for p in ring if p[1] <= 9}, "darkwood")   # the handle
    for x in (6, 11, 15):
        i.ellipse(x - 2, 7, x + 3, 12, "red")
    i.poly([(2, 11), (21, 11), (18, 22), (5, 22)], "wicker")
    for y in (14, 17, 20):
        i.cells({(x, y) for x in range(3 + (y - 11) // 4, 21 - (y - 11) // 4)}, "wood", outline=False, edges=False)
    return i


def sickle_wheat():
    """A sickle by a sheaf of wheat (Colher)."""
    i = Icon("sickle_wheat")
    d = ImageDraw.Draw(i.im)
    for (x0, y0) in ((12, 10), (16, 8), (20, 10)):   # the stalks, gathered at the tie
        i.cells({(round(x0 + (16 - x0) * t / 12), y0 + t) for t in range(23 - y0)}, "gold", edges=False)
    i.ellipse(14, 1, 18, 9, "gold")                # the ears
    i.ellipse(10, 4, 14, 11, "gold")
    i.ellipse(18, 4, 22, 11, "gold")
    i.rect(13, 16, 19, 17, "wood", edges=False)    # the tie
    arc = i._mask(lambda d: d.ellipse([1, 2, 13, 14], fill=255)) - i._mask(lambda d: d.ellipse([3, 4, 11, 12], fill=255))
    i.cells({p for p in arc if p[0] <= 8 or p[1] <= 5}, "steel")   # the blade's curve
    i.rect(2, 14, 4, 22, "wood")                   # its handle
    return i


def chair_front():
    """A sturdy chair at three quarters (Colocar)."""
    i = Icon("chair_front")
    i.rect(4, 2, 15, 11, "wood")                   # the back
    i.rect(7, 4, 12, 9, "darkwood", outline=False, edges=False)
    i.rect(5, 12, 6, 20, "wood")                   # back leg
    i.poly([(4, 11), (15, 11), (20, 15), (9, 15)], "wood")   # the seat
    i.rect(9, 15, 20, 16, "darkwood", edges=False)
    i.rect(9, 17, 10, 22, "wood")                  # front legs
    i.rect(19, 17, 20, 22, "wood")
    return i


def crate_arrow():
    """A crate being set down (Colocar)."""
    i = Icon("crate_arrow")
    i.poly([(2, 11), (13, 11), (17, 8), (6, 8)], "wood")       # its top
    i.rect(2, 11, 13, 22, "wood")                  # its front
    i.poly([(13, 11), (17, 8), (17, 19), (13, 22)], "darkwood")   # its side
    i.rect(2, 16, 13, 16, "darkwood", outline=False, edges=False)
    i.poly([(16, 0), (21, 0), (21, 3), (23, 3), (18, 7), (14, 3), (16, 3)], "gold")   # an arrow down
    return i


def bread():
    """A loaf of bread (comida)."""
    i = Icon("bread")
    i.ellipse(1, 7, 22, 20, "bread")
    for x in (6, 11, 16):
        for k in range(3):
            i.dot(x + k, 9 + k, MAT["bread"][0])
    return i


def drumstick():
    """A roast leg: a plump teardrop of meat, its bone out to the upper right (comida)."""
    i = Icon("drumstick")
    i.cells(band(12, 12, 8, 3), "paper")           # the bone
    i.rect(18, 1, 20, 3, "paper")                  # its knob, in two lobes
    i.rect(20, 3, 22, 5, "paper")
    import math
    cx, cy, a, b = 8.0, 14.5, 8.6, 6.2             # the meat: an oval along the diagonal
    meat = set()
    for y in range(N):
        for x in range(N):
            u = ((x - cx) - (y - cy)) / math.sqrt(2)
            v = ((x - cx) + (y - cy)) / math.sqrt(2)
            if (u / a) ** 2 + (v / b) ** 2 <= 1:
                meat.add((x, y))
    i.cells(meat, "roast")
    for (x, y) in ((5, 10), (6, 10), (4, 11), (5, 11), (7, 9)):   # a shine on the crisp skin
        i.dot(x, y, MAT["roast"][0])
    return i


EMPTY = (66, 48, 37)


def drumstick_state(fill):
    """The leg whole (1), half eaten (0.5, its left side gone dark) or gone (0): for a bar of them."""
    i = drumstick()
    i.name = {1: "drumstick", 0.5: "drumstick_half", 0: "drumstick_empty"}[fill]
    px = i.im.load()
    cut = N if fill == 0 else (12 if fill == 0.5 else -1)
    for y in range(N):
        for x in range(N):
            r, g, b, a = px[x, y]
            if a and (r, g, b) != OUTLINE and x < cut:
                px[x, y] = EMPTY + (255,)
    return i


VARIANTS_2 = [("Defesa", shield, shield_sword), ("humor", face, face_sun), ("Ofícios", anvil, hammer_saw),
            ("Zonas", stakes, plot_flag), ("Colher", basket, sickle_wheat), ("Colocar", chair_front, crate_arrow),
            ("comida", bread, drumstick)]


def preview_mood(sheet, x0, y0, font):
    d = ImageDraw.Draw(sheet)
    d.text((x0, y0), "humor (o jogo pinta conforme o humor)", fill=(246, 226, 180), font=font)
    for k, tint in enumerate(((210, 80, 70), (150, 110, 200), (90, 140, 210), (110, 190, 90), (240, 190, 60))):
        img = tinted(mood().image(), tint)
        sheet.alpha_composite(img, (x0 + k * 130, y0 + 24))
        small = tinted(mood().image().resize((20, 20), Image.LANCZOS), tint)
        sheet.alpha_composite(small, (x0 + k * 130 + 50, y0 + 152))


def preview_variants(path):
    from PIL import ImageFont
    font = ImageFont.truetype("arialbd.ttf", 15)
    cell = 140
    sheet = Image.new("RGBA", (len(VARIANTS) * cell, 2 * cell + 60), (74, 52, 38, 255))
    d = ImageDraw.Draw(sheet)
    for k, (label, a, b) in enumerate(VARIANTS):
        x = k * cell
        d.text((x + cell // 2 - d.textlength(label, font=font) / 2, 6), label, fill=(246, 226, 180), font=font)
        for r, f in enumerate((a, b)):
            img = f().image()
            sheet.alpha_composite(img, (x + (cell - img.width) // 2, 30 + r * cell))
            d.text((x + 8, 30 + r * cell + 4), "AB"[r], fill=(246, 226, 180), font=font)
        for r, f in enumerate((a, b)):
            small = f().image().resize((30, 30), Image.LANCZOS)
            sheet.alpha_composite(small, (x + 30 + r * 50, 2 * cell + 26))
    big = Image.new("RGBA", (max(sheet.width, 660), sheet.height + 190), (74, 52, 38, 255))
    big.alpha_composite(sheet, (0, 0))
    preview_mood(big, 10, sheet.height + 4, font)
    big.save(path)


# ------------------------------------------------------------- third tries, after Stonehearth's

def mood():
    """A square face, smiling, in greys for the interface to colour by the mood (humor)."""
    i = Icon("mood")
    face = {(x, y) for x in range(3, 21) for y in range(3, 21)} - {(3, 3), (20, 3), (3, 20), (20, 20)}
    i.cells(face, "grey")
    i.rect(7, 8, 9, 11, "grey", outline=False, edges=False)
    for (x0, y0) in ((7, 8), (14, 8)):             # eyes
        for x in range(x0, x0 + 3):
            for y in range(y0, y0 + 4):
                i.dot(x, y)
    for x, y in ((6, 14), (7, 15), (8, 16), (9, 16), (10, 16), (11, 16), (12, 16), (13, 16), (14, 16), (15, 15), (16, 14)):
        i.dot(x, y)                                # the smile
    return i


def workbench():
    """A workbench, a saw lying on it (Ofícios)."""
    i = Icon("workbench")
    i.poly([(1, 10), (15, 10), (22, 14), (8, 14)], "wood")        # the top
    i.rect(8, 14, 22, 16, "darkwood")                             # its front edge
    i.rect(2, 11, 3, 19, "darkwood")                              # legs
    i.rect(8, 17, 9, 22, "wood")
    i.rect(20, 17, 21, 22, "wood")
    i.poly([(5, 6), (14, 6), (14, 9), (5, 9)], "steel")           # a saw on it
    for x in range(5, 14, 2):
        i.dot(x, 10)
    i.rect(14, 5, 18, 10, "wood")
    return i


def hammer_saw2():
    """A saw and a hammer, crossed (Ofícios)."""
    i = Icon("hammer_saw2")
    i.poly([(3, 1), (16, 14), (13, 17), (0, 4)], "steel")    # the saw's blade
    for k in range(0, 13, 2):
        i.dot(0 + k, 5 + k)
    i.poly([(14, 12), (18, 8), (23, 13), (19, 21), (14, 17)], "wood")   # its handle
    i.rect(18, 13, 19, 15, "wood", outline=False, edges=False)
    for x in (18, 19):
        for y in (13, 14, 15):
            i.dot(x, y)
    i.cells(band(2, 22, 11, 3), "wood")            # the hammer across it
    i.poly([(11, 3), (19, 11), (16, 14), (8, 6)], "iron")
    return i


def wheat_sprig(i, cx, top, bottom):
    """A stalk of wheat: its ear of plump grains in pairs, leaning out, and a stem."""
    i.rect(cx, top + 7, cx, bottom, "gold", edges=False)
    for k in range(3):
        y = top + 2 + k * 3
        i.cells({(cx - 1, y + 1), (cx - 2, y), (cx - 2, y + 1), (cx - 1, y + 2)}, "gold")
        i.cells({(cx + 1, y + 1), (cx + 2, y), (cx + 2, y + 1), (cx + 1, y + 2)}, "gold")
    i.cells({(cx, top), (cx, top + 1), (cx - 1, top + 1), (cx + 1, top + 1)}, "gold")


def zone():
    """A plot marked out in a dashed square, wheat growing in it (Zonas)."""
    i = Icon("zone")
    sq = [(x, y) for x in range(1, 23) for y in (9, 22)] + [(x, y) for y in range(9, 23) for x in (1, 22)]
    i.cells({(x, y) for (x, y) in sq if ((x + y) // 2) % 2 == 0}, "grass", outline=False, edges=False)
    wheat_sprig(i, 8, 3, 18)
    wheat_sprig(i, 15, 5, 18)
    return i


def basket2():
    """A low wicker basket with a bow handle (Colher)."""
    i = Icon("basket2")
    arc = i._mask(lambda d: d.ellipse([4, 2, 19, 20], fill=255)) - i._mask(lambda d: d.ellipse([6, 4, 17, 18], fill=255))
    i.cells({p for p in arc if p[1] <= 10}, "wood")               # the handle
    i.poly([(1, 11), (22, 11), (19, 22), (4, 22)], "wicker")      # the basket
    i.rect(1, 11, 22, 12, "wood", edges=False)                    # its rim
    for y in (15, 18):
        i.cells({(x, y) for x in range(3 + (y - 11) // 4, 21 - (y - 11) // 4) if (x + y) % 3}, "wood", outline=False, edges=False)
    return i


def blueprint():
    """A table with a lit lantern on it (Colocar)."""
    i = Icon("blueprint")
    i.poly([(1, 13), (16, 13), (22, 16), (7, 16)], "wood")        # the table's top
    i.rect(7, 16, 22, 17, "darkwood", edges=False)
    i.rect(2, 14, 3, 20, "darkwood")                              # legs
    i.rect(7, 18, 8, 22, "wood")
    i.rect(20, 18, 21, 22, "wood")
    i.rect(9, 3, 14, 4, "iron")                                   # the lantern: cap, glass, base
    i.rect(8, 5, 15, 11, "lamp")
    i.rect(8, 12, 15, 13, "iron")
    i.rect(11, 1, 12, 2, "iron", edges=False)
    return i


def chair2():
    """A chair at three quarters, plainer (Colocar)."""
    i = Icon("chair2")
    i.rect(4, 1, 13, 12, "wood")                   # the back
    i.rect(6, 3, 11, 10, "darkwood", outline=False, edges=False)
    i.poly([(4, 12), (13, 12), (19, 16), (10, 16)], "wood")   # the seat
    i.rect(10, 16, 19, 17, "darkwood", edges=False)
    i.rect(4, 13, 5, 20, "wood")
    i.rect(10, 18, 11, 22, "wood")
    i.rect(18, 18, 19, 22, "wood")
    return i


def crate_fruit():
    """A crate heaped with fruit (comida)."""
    i = Icon("crate_fruit")
    for (x, y, m) in ((3, 6, "orange"), (8, 5, "red"), (13, 6, "orange"), (6, 9, "red"), (11, 9, "orange"), (15, 9, "red")):
        i.ellipse(x, y, x + 5, y + 5, m)
    i.poly([(18, 9), (22, 7), (22, 19), (18, 22)], "darkwood")  # its side
    i.rect(1, 12, 18, 22, "wood")                  # its front
    i.cells({(x, 17) for x in range(2, 18)}, "darkwood", outline=False, edges=False)
    return i


def bowl_stew():
    """A bowl of stew, steaming (comida)."""
    i = Icon("bowl_stew")
    i.ellipse(2, 9, 21, 15, "orange")              # the stew's top
    i.poly([(2, 12), (21, 12), (18, 20), (5, 20)], "wood")      # the bowl
    i.rect(7, 20, 16, 21, "darkwood")
    for x in (7, 12, 16):                          # steam
        i.cells({(x, 2), (x + 1, 3), (x, 4), (x + 1, 5), (x, 6)}, "paper", outline=False, edges=False)
    return i


VARIANTS = [("Ofícios", workbench, hammer_saw2), ("Zonas", zone, stakes), ("Colher", basket2, basket),
            ("Colocar", blueprint, chair2), ("comida", crate_fruit, bowl_stew)]


# ------------------------------------------------------------------ fourth round: the picks

def face_base(i):
    face = {(x, y) for x in range(3, 21) for y in range(3, 21)} - {(3, 3), (20, 3), (3, 20), (20, 20)}
    i.cells(face, "grey")


def dots(i, pts):
    for (x, y) in pts:
        i.dot(x, y)


def block(x0, y0, w, h):
    return [(x, y) for x in range(x0, x0 + w) for y in range(y0, y0 + h)]


def mood_face(level):
    """The mood's face, in greys for the interface to colour: 0 cross, 1 sad, 2 so-so, 3 glad,
    4 overjoyed (Stonehearth's mood faces, our own drawing)."""
    i = Icon(f"mood_{level}")
    face_base(i)
    if level == 0:
        dots(i, [(6, 6), (7, 6), (8, 7), (9, 7), (10, 8), (17, 6), (16, 6), (15, 7), (14, 7), (13, 8)])
        dots(i, block(7, 9, 3, 3) + block(14, 9, 3, 3))
        dots(i, [(x, 15) for x in range(8, 16)] + [(7, 16), (16, 16)])
    elif level == 1:
        dots(i, block(7, 9, 3, 3) + block(14, 9, 3, 3) + [(6, 8), (17, 8)])
        dots(i, [(x, 15) for x in range(9, 15)] + [(8, 16), (15, 16), (7, 17), (16, 17)])
    elif level == 2:
        dots(i, block(7, 8, 3, 4) + block(14, 8, 3, 4))
        dots(i, [(x, 15) for x in range(8, 16)])
    elif level == 3:
        dots(i, block(7, 8, 3, 4) + block(14, 8, 3, 4))
        dots(i, [(6, 14), (7, 15), (8, 16), (9, 16), (10, 16), (11, 16), (12, 16), (13, 16), (14, 16), (15, 15), (16, 14)])
    else:
        dots(i, [(6, 10), (7, 9), (8, 8), (9, 9), (10, 10), (13, 10), (14, 9), (15, 8), (16, 9), (17, 10)])
        dots(i, [(x, 13) for x in range(6, 18)] + [(x, 14) for x in range(6, 18)] + [(x, 15) for x in range(7, 17)]
             + [(x, 16) for x in range(8, 16)] + [(x, 17) for x in range(9, 15)])
    return i


def chair_front2():
    """A chair seen from the front, even from side to side (Colocar)."""
    i = Icon("chair")
    i.rect(5, 1, 18, 11, "wood")                   # the back
    i.rect(8, 3, 15, 9, "darkwood", outline=False, edges=False)
    i.rect(4, 15, 6, 22, "wood")                   # legs
    i.rect(17, 15, 19, 22, "wood")
    i.rect(3, 12, 20, 14, "wood")                  # the seat
    return i


def dashed_plot(i):
    """A zone's dashed square, in green."""
    sq = [(x, y) for x in range(1, 23) for y in (9, 22)] + [(x, y) for y in range(9, 23) for x in (1, 22)]
    i.cells({(x, y) for (x, y) in sq if ((x + y) // 2) % 2 == 0}, "grass", outline=False, edges=False)


def zones_menu():
    """The zones menu: a dashed square with a marker stake and pennant (Zonas)."""
    i = Icon("farm")
    dashed_plot(i)
    i.rect(11, 3, 12, 19, "wood")
    i.poly([(13, 3), (20, 6), (13, 9)], "red")
    return i


def zone_field():
    i = Icon("zone_field")
    dashed_plot(i)
    wheat_sprig(i, 8, 3, 18)
    wheat_sprig(i, 15, 5, 18)
    return i


def zone_stock():
    """A stockpile: a crate in a dashed square (Estoque)."""
    i = Icon("zone_stock")
    dashed_plot(i)
    i.poly([(5, 9), (15, 9), (19, 6), (9, 6)], "wood")     # its top
    i.rect(5, 9, 15, 19, "wood")                    # its front
    i.poly([(15, 9), (19, 6), (19, 16), (15, 19)], "darkwood")
    i.cells({(x, 14) for x in range(6, 15)}, "darkwood", outline=False, edges=False)
    return i


def zone_pasture():
    """A pasture: a sheep in a dashed square (Pasto)."""
    i = Icon("zone_pasture")
    dashed_plot(i)
    i.rect(6, 17, 7, 20, "charcoal")               # legs
    i.rect(14, 17, 15, 20, "charcoal")
    i.ellipse(2, 7, 17, 18, "wool")                # the fleece
    i.rect(14, 7, 20, 14, "charcoal")              # the head
    i.dot(16, 10, MAT["wool"][0]).dot(19, 10, MAT["wool"][0])
    return i


def zone_coop():
    """A coop: a hen in a dashed square (Galinheiro)."""
    i = Icon("zone_coop")
    dashed_plot(i)
    i.rect(8, 18, 8, 20, "gold", edges=False)       # legs
    i.rect(12, 18, 12, 20, "gold", edges=False)
    i.ellipse(3, 9, 16, 19, "wool")                # the body
    i.rect(12, 4, 17, 11, "wool")                  # the head
    i.rect(13, 2, 16, 3, "red", edges=False)       # the comb
    i.rect(18, 7, 19, 8, "gold", edges=False)      # the beak
    i.rect(16, 9, 16, 10, "red", outline=False, edges=False)
    i.dot(15, 6)
    return i


def zone_fence():
    """A run of fence (Cerca)."""
    i = Icon("zone_fence")
    for x in (2, 10, 18):
        i.rect(x, 6, x + 3, 21, "wood")
    i.rect(1, 10, 22, 12, "wood")
    i.rect(1, 16, 22, 18, "wood")
    for x in (2, 10, 18):                          # the posts in front of the rails
        i.rect(x, 6, x + 3, 9, "wood")
    return i




# ------------------------------------------------------------------- the food, again

def meat_teardrop(cx, cy, r, tip):
    """A round of meat at (cx, cy), radius r, drawn out into a point at tip."""
    import math
    cells = set()
    tx, ty = tip
    for y in range(N):
        for x in range(N):
            if (x - cx) ** 2 + (y - cy) ** 2 <= r * r:
                cells.add((x, y))
                continue
            # inside the cone from the circle to the tip
            vx, vy = tx - cx, ty - cy
            L = math.hypot(vx, vy)
            ux, uy = vx / L, vy / L
            px, py = x - cx, y - cy
            along = px * ux + py * uy
            if 0 <= along <= L:
                across = abs(px * uy - py * ux)
                if across <= r * (1 - along / L) + 0.3:
                    cells.add((x, y))
    return cells


def bone(x0, y0, n):
    """A bone along the down-left diagonal from (x0, y0), n long, its end in two round lobes."""
    cells = band(x0, y0, n, 3)
    ex, ey = x0, y0                                 # its lower-left end
    for (lx, ly) in ((ex - 3, ey - 2), (ex - 1, ey + 1)):
        cells |= {(lx + dx, ly + dy) for dx in range(3) for dy in range(3)}
    return cells


def leg_a():
    """A roast leg, the meat up to the right, the bone down to the left with its knob."""
    i = Icon("leg_a")
    i.cells(bone(4, 19, 9), "paper")
    i.cells(meat_teardrop(14.8, 8.7, 6.6, (8.2, 15.4)), "roast")
    for (x, y) in ((12, 4), (13, 4), (11, 5), (12, 5), (14, 3)):
        i.dot(x, y, MAT["roast"][0])
    return i


def leg_b():
    """A plump roast leg with a darker crust, the bone down to the left."""
    i = Icon("leg_b")
    i.cells(bone(4, 19, 8), "paper")
    meat = meat_teardrop(14.6, 8.8, 7.4, (9.5, 14.5))
    i.cells(meat, "roast")
    i.cells({(x, y) for (x, y) in meat if x + y >= 27 and (x + 1, y) in meat and (x, y + 1) in meat}, "roast", outline=False, edges=False)
    for (x, y) in meat:
        if x + y >= 27 and (x + 1, y) in meat and (x, y + 1) in meat:
            i.dot(x, y, MAT["roast"][2])
    for (x, y) in ((11, 4), (12, 4), (10, 5), (11, 5), (13, 3)):
        i.dot(x, y, MAT["roast"][0])
    return i


def leg_c():
    """A leg on a plate, ready to eat."""
    i = Icon("leg_c")
    i.ellipse(1, 15, 22, 22, "wool")               # the plate
    i.cells(band(5, 15, 5, 3), "paper")
    i.rect(2, 14, 4, 16, "paper")
    i.rect(4, 16, 6, 18, "paper")
    i.cells(meat_teardrop(14.5, 9.5, 6.5, (7, 15)), "roast")
    for (x, y) in ((12, 5), (13, 5), (11, 6)):
        i.dot(x, y, MAT["roast"][0])
    return i


def leg_chunky():
    """The food: a small fat roast leg in big pixels (each a 2 x 2 block of the grid), even about
    its diagonal: the meat up to the left going from red to roasted brown, a white bone coming
    straight out of its tip down to the right, its end in two knobs."""
    i = Icon("drumstick")
    shade = [(244, 150, 136), (214, 56, 50), (178, 36, 32), (206, 124, 40), (172, 104, 32), (124, 74, 26)]
    big = {}
    for y in range(12):                             # the meat: a round on the diagonal
        for x in range(12):
            if (x - 4.0) ** 2 + (y - 4.0) ** 2 <= 3.6 ** 2:
                t = x + y
                big[(x, y)] = shade[1] if t <= 5 else shade[2] if t <= 7 else shade[3] if t <= 9 else shade[4] if t <= 11 else shade[5]
    big[(2, 3)] = big[(3, 2)] = shade[0]            # a shine
    white, grey = (250, 246, 236), (214, 206, 190)
    for k in (7, 8):                                # the bone's shaft, on the same diagonal
        for c in ((k, k), (k + 1, k), (k, k + 1)):
            if c not in big:
                big[c] = white if c != (k, k + 1) else grey
    for c, col in (((9, 9), white), ((10, 8), white), ((10, 9), grey), ((8, 10), white), ((9, 10), grey)):
        big[c] = col                                # its knobby end
    cells = set()
    for (x, y), col in big.items():
        for dx in (0, 1):
            for dy in (0, 1):
                px, py = 2 * x + dx, 2 * y + dy
                cells.add((px, py))
                i.im.putpixel((px, py), col + (255,))
    for (x, y) in list(cells):                      # the outline round it all
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                q = (x + dx, y + dy)
                if q not in cells and 0 <= q[0] < N and 0 <= q[1] < N:
                    i.im.putpixel(q, OUTLINE + (255,))
    return i

# ----------------------------------------------------------- the smaller ones, inside the menus

def s_apple():
    i = Icon("apple")
    i.ellipse(2, 6, 21, 22, "red")
    i.rect(11, 2, 12, 6, "darkwood", edges=False)
    i.poly([(14, 4), (17, 1), (21, 1), (18, 5)], "green")
    i.rect(6, 10, 7, 12, "paper", outline=False, edges=False)
    return i


def s_hand():
    """An open hand (workers, a free pair of hands)."""
    i = Icon("hand")
    for k, (x, top) in enumerate(((6, 3), (10, 2), (14, 3), (18, 6))):   # fingers
        i.rect(x, top, x + 2, 13, "skin")
    i.poly([(2, 11), (5, 10), (8, 14), (6, 17)], "skin")                  # the thumb
    i.rect(6, 11, 20, 21, "skin")                                         # the palm
    return i


def s_ore():
    """A heap of rock (stone, digging)."""
    i = Icon("ore")
    i.poly([(1, 21), (4, 12), (10, 9), (14, 13), (12, 21)], "stone")
    i.poly([(9, 21), (12, 13), (18, 10), (22, 15), (22, 21)], "stone")
    i.poly([(6, 21), (8, 16), (14, 15), (16, 21)], "stone")
    i.rect(16, 14, 17, 15, "gold", outline=False, edges=False)
    return i


def s_axe():
    """A woodcutter's axe (felling trees)."""
    i = Icon("lumber")
    i.cells(band(3, 21, 14, 3), "wood")
    i.poly([(14, 11), (19, 6), (14, 0), (7, 5), (9, 8)], "steel")
    i.poly([(17, 12), (21, 8), (19, 6), (15, 10)], "darkwood", edges=False)
    return i


def s_planks():
    """Three planks, stacked."""
    i = Icon("planks")
    for k, y in enumerate((15, 10, 5)):
        x = 2 + (k % 2) * 2
        i.poly([(x, y + 3), (x + 15, y + 3), (x + 19, y), (x + 4, y)], "wood")
        i.rect(x, y + 3, x + 15, y + 5, "darkwood", edges=False)
    return i


def s_heart():
    """A heart in greys, for the interface to colour (a villager's health)."""
    i = Icon("heart")
    rows = {3: [(4, 9), (14, 19)], 4: [(3, 10), (13, 20)], 5: [(2, 21)], 6: [(2, 21)], 7: [(2, 21)], 8: [(2, 21)],
            9: [(2, 21)], 10: [(3, 20)], 11: [(4, 19)], 12: [(5, 18)], 13: [(6, 17)], 14: [(7, 16)], 15: [(8, 15)],
            16: [(9, 14)], 17: [(10, 13)], 18: [(11, 12)]}
    i.cells({(x, y) for y, spans in rows.items() for (a, b) in spans for x in range(a, b + 1)}, "grey")
    i.rect(5, 5, 6, 6, "grey", outline=False, edges=False)
    i.dot(5, 5, (255, 255, 255)).dot(6, 5, (255, 255, 255)).dot(5, 6, (255, 255, 255))
    return i


def s_wheat():
    """Two ears of wheat."""
    i = Icon("wheat")
    wheat_sprig(i, 8, 2, 22)
    wheat_sprig(i, 15, 4, 22)
    return i


def s_award():
    """A gold cup (goals reached)."""
    i = Icon("award")
    i.rect(7, 18, 16, 21, "darkwood")             # its foot
    i.rect(10, 13, 13, 17, "gold")                 # stem
    i.rect(2, 4, 5, 10, "gold")                    # handles
    i.rect(18, 4, 21, 10, "gold")
    i.poly([(4, 2), (19, 2), (17, 11), (12, 14), (11, 14), (6, 11)], "gold")   # the bowl
    i.rect(8, 4, 9, 8, "paper", outline=False, edges=False)
    return i


def s_campfire():
    """A campfire: two logs crossed under a flame."""
    i = Icon("campfire")
    i.cells(band(2, 22, 8, 3), "wood")                                         # logs, crossed
    i.cells({(23 - x, y) for (x, y) in band(2, 22, 8, 3)}, "darkwood")
    i.poly([(6, 16), (9, 8), (12, 1), (15, 8), (18, 16), (15, 19), (9, 19)], "orange")   # the flame over them
    i.poly([(9, 16), (12, 8), (15, 16), (12, 18)], "pencil", outline=False)
    return i


def s_person():
    """One villager."""
    i = Icon("person")
    i.rect(5, 13, 18, 22, "green")
    i.rect(6, 3, 17, 12, "skin")
    i.rect(6, 3, 17, 5, "hair", edges=False)
    i.rect(6, 3, 7, 8, "hair", edges=False)
    i.rect(16, 3, 17, 8, "hair", edges=False)
    i.dot(9, 8).dot(9, 9).dot(14, 8).dot(14, 9)
    return i


def s_notepad():
    """A sheet of notes."""
    i = Icon("notepad")
    i.poly([(4, 2), (15, 2), (20, 7), (20, 22), (4, 22)], "paper")
    i.poly([(15, 2), (20, 7), (15, 7)], "paper")
    for y in (10, 13, 16, 19):
        i.cells({(x, y) for x in range(7, 18 if y < 19 else 13)}, "darkwood", outline=False, edges=False)
    return i


def s_tower():
    """A stone watchtower."""
    i = Icon("tower")
    i.rect(5, 7, 18, 22, "stone")
    for x in (4, 9, 14):                           # crenels
        i.rect(x, 2, x + 5 if x < 14 else 19, 6, "stone")
    i.rect(10, 11, 13, 15, "darkwood")
    i.rect(9, 18, 14, 22, "wood")
    return i


def s_hourglass():
    """An hourglass (waiting)."""
    i = Icon("hourglass")
    i.poly([(6, 4), (17, 4), (13, 11), (13, 12), (17, 19), (6, 19), (10, 12), (10, 11)], "wool")   # the glass
    i.poly([(8, 6), (15, 6), (12, 10), (11, 10)], "sack", outline=False)                          # sand above
    i.poly([(11, 14), (12, 14), (15, 18), (8, 18)], "sack", outline=False)                        # and below
    i.rect(3, 1, 20, 3, "wood")                    # top and bottom
    i.rect(3, 20, 20, 22, "wood")
    return i


SMALL = [s_apple, s_hand, s_ore, s_axe, s_planks, s_heart, s_wheat, s_award, s_campfire, s_person, s_notepad, s_tower, s_hourglass]
SMALL_LABELS = ["frutinhas", "mão (trabalhador)", "pedra / escavar", "cortar árvores", "tábuas", "vida (pintado)", "trigo",
                "metas", "fogueira", "aldeão", "pedidos", "torre", "esperando"]


# ------------------------------------------------------------------ the controls, for windows

def c_close():
    i = Icon("x")
    bar = band(1, 21, 17, 6)
    i.cells(bar | {(N - 1 - x, y) for (x, y) in bar}, "red")
    return i


def c_plus():
    i = Icon("mais")
    i.cells({(x, y) for x in range(9, 15) for y in range(3, 21)} | {(x, y) for x in range(3, 21) for y in range(9, 15)}, "grass")
    return i


def c_minus():
    i = Icon("menos")
    i.rect(3, 9, 20, 14, "red")
    return i


def c_check():
    i = Icon("check")
    i.cells(band(3, 13, 6, 4, step=(1, 1)) | band(8, 18, 13, 4), "grass")
    return i


def c_arrow(name, turn):
    """A chunky gold arrow pointing up, turned a quarter `turn` times clockwise."""
    i = Icon(name)
    cells = {(x, y) for x in range(9, 15) for y in range(10, 22)}              # the shaft
    cells |= {(x, y) for y in range(2, 12) for x in range(12 - (y - 1), 12 + (y - 1))}   # the head
    for _ in range(turn):
        cells = {(N - 1 - y, x) for (x, y) in cells}
    i.cells(cells, "gold")
    return i


def c_play():
    i = Icon("play")
    i.poly([(5, 2), (21, 12), (5, 22)], "grass")
    return i


def c_pause():
    i = Icon("pausa")
    i.rect(4, 3, 9, 20, "gold")
    i.rect(14, 3, 19, 20, "gold")
    return i


def c_reload():
    """Two bent arrows chasing each other round a square (do it again)."""
    i = Icon("recarregar")
    i.cells({(x, y) for x in range(3, 18) for y in (3, 4, 5)} | {(x, y) for x in (3, 4, 5) for y in range(3, 14)}, "gold")
    i.poly([(17, 0), (22, 4), (17, 9)], "gold")
    i.cells({(x, y) for x in range(6, 21) for y in (18, 19, 20)} | {(x, y) for x in (18, 19, 20) for y in range(10, 21)}, "gold")
    i.poly([(6, 14), (1, 19), (6, 23)], "gold")
    return i


def c_magnifier():
    i = Icon("lupa")
    i.cells(band(12, 15, 0, 1), "wood")
    i.cells(band(2, 21, 7, 4), "wood")             # the handle
    ring = i._mask(lambda d: d.ellipse([7, 1, 22, 16], fill=255))
    i.cells(ring, "iron")
    i.cells(i._mask(lambda d: d.ellipse([10, 4, 19, 13], fill=255)), "blueprint", outline=False)
    i.rect(12, 6, 13, 7, "paper", outline=False, edges=False)
    return i


def c_eye():
    i = Icon("olho")
    i.poly([(1, 12), (6, 6), (12, 4), (18, 6), (22, 12), (18, 17), (12, 19), (6, 17)], "wool")
    i.rect(9, 8, 14, 15, "blue")
    i.rect(11, 10, 12, 13, "charcoal", outline=False, edges=False)
    i.dot(10, 9, (255, 255, 255))
    return i


def c_trash():
    i = Icon("lixeira")
    i.poly([(4, 7), (19, 7), (17, 22), (6, 22)], "iron")
    for x in (8, 11, 14):
        i.rect(x, 10, x, 19, "charcoal", outline=False, edges=False)
    i.rect(2, 4, 21, 6, "iron")
    i.rect(9, 1, 14, 3, "iron")
    return i


def c_pin():
    i = Icon("alfinete")
    i.rect(11, 14, 12, 22, "steel", edges=False)
    i.rect(6, 10, 17, 13, "red")
    i.rect(8, 2, 15, 10, "red")
    i.rect(9, 3, 10, 6, "cheek", outline=False, edges=False)
    return i


def c_lock():
    i = Icon("cadeado")
    shackle = i._mask(lambda d: d.rectangle([6, 1, 17, 12], fill=255)) - i._mask(lambda d: d.rectangle([9, 4, 14, 12], fill=255))
    i.cells(shackle, "iron")
    i.rect(3, 10, 20, 22, "gold")
    i.rect(11, 14, 12, 18, "charcoal", outline=False, edges=False)
    return i


def c_save():
    """A rolled scroll sealed with red wax (save)."""
    i = Icon("disquete")
    i.rect(3, 5, 20, 18, "paper")
    i.rect(1, 3, 22, 6, "sack")                    # the rolls at top and bottom
    i.rect(1, 17, 22, 20, "sack")
    for y in (9, 12):
        i.cells({(x, y) for x in range(6, 18)}, "darkwood", outline=False, edges=False)
    i.rect(13, 13, 18, 22, "red")                  # the seal
    i.rect(14, 15, 17, 18, "cheek", outline=False, edges=False)
    return i


def c_gear():
    i = Icon("engrenagem")
    cells = {(x, y) for x in range(5, 19) for y in range(5, 19)} - {(5, 5), (18, 5), (5, 18), (18, 18)}
    for (x0, y0, x1, y1) in ((10, 1, 13, 4), (10, 19, 13, 22), (1, 10, 4, 13), (19, 10, 22, 13),
                             (3, 3, 5, 5), (18, 3, 20, 5), (3, 18, 5, 20), (18, 18, 20, 20)):
        cells |= {(x, y) for x in range(x0, x1 + 1) for y in range(y0, y1 + 1)}
    i.cells(cells, "iron")
    i.rect(9, 9, 14, 14, "charcoal", outline=False, edges=False)
    return i


def c_keyboard():
    """A row of carved key blocks (the shortcuts)."""
    i = Icon("teclado")
    for (x, y) in ((2, 5), (9, 5), (16, 5), (5, 13), (12, 13)):
        i.rect(x, y, x + 5, y + 6, "wood")
        i.rect(x + 1, y + 1, x + 4, y + 3, "wood", outline=False, edges=False)
    i.rect(19, 13, 21, 19, "wood")
    return i


def c_question():
    i = Icon("pergunta")
    cells = {(x, y) for x in range(6, 18) for y in range(2, 6)} | {(x, y) for x in range(14, 18) for y in range(2, 11)}
    cells |= {(x, y) for x in range(10, 18) for y in range(9, 12)} | {(x, y) for x in range(10, 14) for y in range(9, 16)}
    cells |= {(x, y) for x in range(6, 10) for y in range(4, 8)}
    i.cells(cells, "gold")
    i.rect(10, 18, 13, 21, "gold")
    return i


def c_warning():
    i = Icon("aviso")
    i.poly([(12, 1), (22, 21), (1, 21)], "gold")
    i.rect(11, 7, 12, 15, "charcoal", outline=False, edges=False)
    i.rect(11, 17, 12, 18, "charcoal", outline=False, edges=False)
    return i


def c_urgent():
    i = Icon("urgente")
    i.poly([(12, 0), (23, 12), (12, 23), (0, 12)], "red")
    i.rect(10, 5, 13, 14, "paper", outline=False, edges=False)
    i.rect(10, 16, 13, 18, "paper", outline=False, edges=False)
    return i


def c_bell():
    i = Icon("sino")
    i.poly([(7, 4), (16, 4), (18, 14), (21, 18), (2, 18), (5, 14)], "gold")
    i.rect(10, 1, 13, 3, "gold")
    i.rect(10, 19, 13, 22, "iron")
    return i


CONTROLS = [c_close, c_plus, c_minus, c_check, lambda: c_arrow("cima", 0), lambda: c_arrow("dir", 1), lambda: c_arrow("baixo", 2),
            lambda: c_arrow("esq", 3), c_play, c_pause, c_reload, c_magnifier, c_eye, c_trash, c_pin, c_lock, c_save, c_gear,
            c_keyboard, c_question, c_warning, c_urgent, c_bell]
CONTROL_LABELS = ["fechar", "mais", "menos", "confirmar", "cima", "direita", "baixo", "esquerda", "play", "pausa", "de novo",
                  "procurar", "ver", "jogar fora", "fixar", "trancado", "salvar", "opções", "atalhos", "ajuda", "aviso",
                  "urgente", "avisar"]


# -------------------------------------------------------------- our villager, and second tries

HAIR = MAT["hair"]
SKIN = MAT["skin"]


def villager_head(i, x0, y0, w, h, hair=HAIR, eyes=True):
    """Our villager's head: a wide block, a mop of hair over the top and sides with a ragged
    fringe, two tall dark eyes far apart and pink cheeks."""
    head = {(x, y) for x in range(x0, x0 + w) for y in range(y0, y0 + h)}
    i.cells(head, "skin", edges=False)
    hair_cells = {(x, y) for x in range(x0, x0 + w) for y in range(y0, y0 + h * 2 // 5)}
    sides = (x0, x0 + 1, x0 + w - 2, x0 + w - 1) if w >= 10 else (x0, x0 + w - 1)
    hair_cells |= {(x, y) for x in sides for y in range(y0, y0 + h * 3 // 4)}
    for x in range(x0 + 2, x0 + w - 2, 3):          # the fringe
        hair_cells.add((x, y0 + h * 2 // 5))
    for (x, y) in hair_cells:
        i.dot(x, y, hair[1] if y > y0 else hair[0])
    for x in range(x0, x0 + w):
        if (x, y0 + h * 2 // 5) in hair_cells:
            i.dot(x, y0 + h * 2 // 5, hair[2])
    if eyes:
        ey = y0 + h * 2 // 5 + 2
        d = max(1, w // 5)
        ex = (x0 + w // 2 - 1 - d, x0 + w // 2 + d)
        for x in ex:
            for y in range(ey, ey + max(2, h // 4)):
                i.dot(x, y)
        for x in (ex[0] - 2, ex[1] + 2):
            i.dot(x, ey + max(2, h // 4), MAT["cheek"][1])


def s_villager():
    """One villager, as ours look (aldeão)."""
    i = Icon("person")
    i.rect(8, 20, 10, 22, "boot")                  # boots
    i.rect(13, 20, 15, 22, "boot")
    i.rect(7, 13, 16, 19, "tunic")                 # the tunic
    i.rect(7, 17, 16, 17, "boot", outline=False, edges=False)    # its belt
    i.rect(11, 17, 12, 17, "gold", outline=False, edges=False)
    i.rect(2, 14, 4, 17, "skin")                   # hands, apart from the body
    i.rect(19, 14, 21, 17, "skin")
    villager_head(i, 3, 1, 18, 11)
    return i


def s_villagers():
    """Three of ours: two smaller at the sides, one bigger in front (Moradores)."""
    i = Icon("people")
    for (x0, shirt, hair) in ((1, "blue", MAT["hairlight"]), (16, "red", HAIR)):
        i.rect(x0, 14, x0 + 6, 22, shirt)
        villager_head(i, x0, 7, 7, 7, hair=hair)
    i.rect(7, 13, 15, 22, "tunic")
    i.rect(7, 19, 15, 19, "boot", outline=False, edges=False)
    i.rect(11, 19, 11, 19, "gold", outline=False, edges=False)
    villager_head(i, 6, 2, 11, 10)
    return i


def s_axe2():
    """A woodcutter's axe, upright: its blade to the left, a poll to the right (cortar árvores)."""
    i = Icon("lumber")
    i.rect(11, 3, 13, 22, "wood")                  # the handle
    i.poly([(11, 4), (11, 11), (7, 14), (3, 12), (3, 3), (7, 1)], "steel")   # the blade
    i.rect(13, 5, 16, 9, "iron")                   # the poll
    return i


def s_planks2():
    """Three thick boards in a stack, their ends to the right (tábuas)."""
    i = Icon("planks")
    for k, y in enumerate((16, 10, 4)):
        x = 1 + (k % 2) * 2
        i.poly([(x, y + 2), (x + 15, y + 2), (x + 18, y), (x + 3, y)], "wood")   # top face
        i.rect(x, y + 2, x + 15, y + 5, "wood")                                   # front
        i.poly([(x + 15, y + 2), (x + 18, y), (x + 18, y + 3), (x + 15, y + 5)], "darkwood")   # the end
        i.cells({(xx, y + 4) for xx in range(x + 2, x + 13, 1) if xx % 4}, "darkwood", outline=False, edges=False)
    return i


def s_berries():
    """A bunch of berries with two leaves (frutinhas)."""
    i = Icon("apple")
    i.poly([(11, 6), (5, 1), (2, 3), (7, 7)], "green")      # leaves
    i.poly([(12, 6), (18, 1), (21, 3), (16, 7)], "green")
    for (cx, cy) in ((7, 10), (15, 10), (4, 16), (11, 15), (18, 16), (11, 20)):
        cells = {(x, y) for x in range(cx - 3, cx + 3) for y in range(cy - 3, cy + 3)} - {(cx - 3, cy - 3), (cx + 2, cy - 3), (cx - 3, cy + 2), (cx + 2, cy + 2)}
        i.cells(cells, "berry")
        i.dot(cx - 1, cy - 1, MAT["berry"][0])
    return i


def s_pickaxe():
    """A pickaxe (escavar)."""
    i = Icon("mine")
    handle = i._mask(lambda d: d.line([(4, 22), (12, 8)], fill=255, width=3))
    i.cells(handle, "wood")
    head = set()
    for x in range(2, 23):                         # a shallow arch, pointed at both ends
        y = 4 + round(((x - 12) / 9.5) ** 2 * 5)
        thick = 3 if 5 <= x <= 19 else 2
        head |= {(x, y + t) for t in range(thick)}
    i.cells(head, "steel")
    return i


SMALL2 = [s_villager, s_villagers, s_axe2, s_planks2, s_berries, s_pickaxe]
SMALL2_LABELS = ["aldeão", "Moradores", "cortar árvores", "tábuas", "frutinhas", "escavar"]


# ----------------------------------------------------- tools laid along the diagonal, like the saw

import math as _m
_D = (1 / _m.sqrt(2), -1 / _m.sqrt(2))      # along the handle: up and to the right
_NRM = (-1 / _m.sqrt(2), -1 / _m.sqrt(2))   # across it: up and to the left


def _at(origin, u, v):
    return (origin[0] + u * _D[0] + v * _NRM[0], origin[1] + u * _D[1] + v * _NRM[1])


def tool_poly(i, origin, pts, mat, **kw):
    """A part given in the tool's own frame (u along the handle, v across it)."""
    i.poly([_at(origin, u, v) for (u, v) in pts], mat, **kw)


def tool_cells(origin, inside):
    """The pixels whose centre lies inside a shape given in the tool's frame."""
    out = set()
    for y in range(N):
        for x in range(N):
            dx, dy = x - origin[0], y - origin[1]
            u = dx * _D[0] + dy * _D[1]
            v = dx * _NRM[0] + dy * _NRM[1]
            if inside(u, v):
                out.add((x, y))
    return out


def s_axe3():
    """A woodcutter's axe along the diagonal, a broad blade to the upper left (cortar árvores)."""
    i = Icon("lumber")
    o = (3.5, 21.5)
    i.cells(tool_cells(o, lambda u, v: 0 <= u <= 26 and abs(v) <= 1.6), "wood")
    i.cells(tool_cells(o, lambda u, v: 15.5 <= u <= 24.5 and -4 <= v <= 1.6), "iron")       # the eye and poll
    blade = tool_cells(o, lambda u, v: 1.6 < v <= 10 and (16 - (v - 1.6) * 0.35) <= u <= (24 + (v - 1.6) * 0.3))
    i.cells(blade, "steel")
    return i


def s_pickaxe2():
    """A pickaxe along the diagonal, its head a long arch across the handle (escavar)."""
    i = Icon("mine")
    o = (3.5, 21.5)
    i.cells(tool_cells(o, lambda u, v: 0 <= u <= 22 and abs(v) <= 1.6), "wood")
    def head(u, v):
        if abs(v) > 12.5:
            return False
        c = 19 + 3.2 * (1 - (v / 12.5) ** 2)
        t = 3.4 * (1 - 0.65 * abs(v) / 12.5)
        return abs(u - c) <= t / 2
    i.cells(tool_cells(o, head), "steel")
    return i


def s_villager2():
    """One villager, as the ones in Moradores: a smaller head, hands at the body's sides (aldeão)."""
    i = Icon("person")
    i.rect(8, 20, 10, 22, "boot")
    i.rect(13, 20, 15, 22, "boot")
    i.rect(7, 12, 16, 20, "tunic")
    i.rect(7, 18, 16, 18, "boot", outline=False, edges=False)
    i.rect(11, 18, 12, 18, "gold", outline=False, edges=False)
    i.rect(4, 13, 6, 16, "skin")                   # hands, right against the body
    i.rect(17, 13, 19, 16, "skin")
    villager_head(i, 5, 1, 14, 10)
    return i


SMALL3 = [s_villager2, s_villagers, s_axe3, s_pickaxe2]
SMALL3_LABELS = ["aldeão", "Moradores", "cortar árvores", "escavar"]


# --------------------------------------------------------------------- the weather and the world

def cloud_cells(x0, y0, dark=False):
    """A blocky cloud, three lumps on a flat base, x0..x0+19 wide."""
    cells = {(x, y) for x in range(x0, x0 + 20) for y in range(y0 + 5, y0 + 10)}
    cells |= {(x, y) for x in range(x0 + 2, x0 + 9) for y in range(y0 + 2, y0 + 5)}
    cells |= {(x, y) for x in range(x0 + 7, x0 + 16) for y in range(y0, y0 + 5)}
    cells |= {(x, y) for x in range(x0 + 14, x0 + 19) for y in range(y0 + 3, y0 + 5)}
    return cells


def w_sun():
    i = Icon("sol")
    for (x, y, w, h) in ((10, 0, 4, 3), (10, 21, 4, 3), (0, 10, 3, 4), (21, 10, 3, 4),
                         (3, 3, 3, 3), (18, 3, 3, 3), (3, 18, 3, 3), (18, 18, 3, 3)):
        i.rect(x, y, x + w - 1, y + h - 1, "gold", edges=False)
    i.rect(6, 6, 17, 17, "gold")
    i.rect(8, 8, 10, 9, "moon", outline=False, edges=False)
    return i


def w_moon():
    i = Icon("lua")
    disc = i._mask(lambda d: d.ellipse([2, 2, 21, 21], fill=255))
    bite = i._mask(lambda d: d.ellipse([8, -1, 25, 16], fill=255))
    i.cells(disc - bite, "moon")
    return i


def w_cloud():
    i = Icon("nuvem")
    i.cells(cloud_cells(2, 6), "wool")
    return i


def w_rain():
    i = Icon("chuva")
    for (x, y) in ((5, 15), (11, 17), (17, 15), (8, 20), (14, 21)):
        i.cells({(x, y), (x, y + 1), (x - 1, y + 2)}, "water", edges=False)
    i.cells(cloud_cells(2, 2), "wool")
    return i


def w_snow():
    i = Icon("neve")
    c = 11
    cells = {(x, c) for x in range(2, 22)} | {(x, c + 1) for x in range(2, 22)}
    cells |= {(c, y) for y in range(2, 22)} | {(c + 1, y) for y in range(2, 22)}
    cells |= {(c - k, c - k) for k in range(1, 8)} | {(c + 1 + k, c - k) for k in range(1, 8)}
    cells |= {(c - k, c + 1 + k) for k in range(1, 8)} | {(c + 1 + k, c + 1 + k) for k in range(1, 8)}
    for (x, y) in ((4, 9), (4, 14), (19, 9), (19, 14), (9, 4), (14, 4), (9, 19), (14, 19)):
        cells.add((x, y))
    i.cells(cells, "wool", edges=False)
    return i


def bolt_cells(x0, y0):
    pts = [(x0 + 6, y0), (x0 + 12, y0), (x0 + 8, y0 + 7), (x0 + 13, y0 + 7), (x0 + 3, y0 + 19), (x0 + 6, y0 + 10), (x0 + 1, y0 + 10)]
    return pts


def w_storm():
    i = Icon("tempestade")
    i.poly(bolt_cells(5, 4), "gold")
    i.cells(cloud_cells(2, 0), "storm")
    return i


def w_bolt():
    i = Icon("raio")
    i.poly([(11, 1), (19, 1), (14, 9), (20, 9), (7, 23), (10, 12), (4, 12)], "gold")
    return i


def w_star():
    i = Icon("estrela")
    i.poly([(12, 1), (15, 8), (22, 8), (17, 13), (19, 21), (12, 17), (5, 21), (7, 13), (2, 8), (9, 8)], "gold")
    return i


def w_gift():
    i = Icon("presente")
    i.rect(2, 9, 21, 12, "red")                    # the lid
    i.rect(4, 13, 19, 22, "red")                   # the box
    i.rect(10, 9, 13, 22, "gold", outline=False)   # the ribbon
    i.poly([(11, 8), (5, 2), (3, 6), (8, 8)], "gold")    # the bow
    i.poly([(12, 8), (18, 2), (20, 6), (15, 8)], "gold")
    return i


def w_die():
    i = Icon("dado")
    i.poly([(3, 7), (14, 7), (20, 2), (9, 2)], "wool")      # top
    i.rect(3, 7, 14, 21, "wool")                    # front
    i.poly([(14, 7), (20, 2), (20, 16), (14, 21)], "storm")  # side
    for (x, y) in ((5, 9), (11, 9), (8, 13), (5, 18), (11, 18)):
        i.rect(x, y, x + 1, y + 1, "charcoal", outline=False, edges=False)
    return i


def w_map():
    i = Icon("mapa")
    i.poly([(1, 4), (8, 2), (15, 4), (22, 2), (22, 20), (15, 22), (8, 20), (1, 22)], "paper")
    i.cells({(x, y) for x in range(3, 10) for y in range(6, 12)}, "leaf", outline=False, edges=False)
    i.cells({(x, y) for x in range(12, 20) for y in range(13, 18)}, "water", outline=False, edges=False)
    for k in range(-2, 3):
        i.dot(16 + k, 7 + k, MAT["red"][1]).dot(16 + k, 7 - k, MAT["red"][1])
    i.cells({(8, y) for y in range(3, 21)} | {(15, y) for y in range(4, 22)}, "sack", outline=False, edges=False)
    return i


def w_compass():
    i = Icon("bussola")
    i.ellipse(1, 1, 22, 22, "gold")
    i.ellipse(4, 4, 19, 19, "paper", outline=False)
    i.poly([(12, 5), (14, 11), (12, 12), (10, 11)], "red", outline=False, edges=False)
    i.poly([(12, 18), (10, 12), (12, 11), (14, 12)], "storm", outline=False, edges=False)
    return i


def w_layers():
    i = Icon("camadas")
    for k, mat in enumerate(("stone", "earth", "grass")):
        y = 13 - k * 5
        i.poly([(1, y + 4), (12, y), (22, y + 4), (12, y + 8)], mat)
    return i


def w_brush():
    i = Icon("pincel")
    o = (3.5, 21.5)
    i.cells(tool_cells(o, lambda u, v: 0 <= u <= 14 and abs(v) <= 1.6), "wood")
    i.cells(tool_cells(o, lambda u, v: 14 < u <= 18 and abs(v) <= 2.2), "iron")
    i.cells(tool_cells(o, lambda u, v: 18 < u <= 26 and abs(v) <= 2.6 - (u - 18) * 0.25), "red")
    return i


def w_potted():
    i = Icon("planta")
    i.poly([(12, 12), (5, 4), (3, 9), (9, 13)], "leaf")
    i.poly([(12, 12), (19, 3), (21, 8), (15, 13)], "leaf")
    i.poly([(11, 13), (10, 2), (14, 2), (13, 13)], "leaf")
    i.rect(4, 13, 19, 15, "terracotta")            # the pot's rim
    i.poly([(6, 16), (17, 16), (15, 22), (8, 22)], "terracotta")
    return i


def w_sapling():
    i = Icon("muda")
    i.poly([(2, 22), (6, 17), (17, 17), (21, 22)], "earth")
    i.rect(11, 8, 12, 17, "leaf", edges=False)
    i.poly([(11, 10), (4, 5), (2, 9), (8, 12)], "leaf")
    i.poly([(12, 8), (18, 2), (21, 6), (15, 10)], "leaf")
    return i


def w_tree():
    i = Icon("arvore")
    i.rect(9, 15, 14, 22, "wood")
    crown = {(x, y) for x in range(2, 22) for y in range(2, 16)} - {(2, 2), (21, 2), (2, 15), (21, 15), (3, 2), (2, 3), (20, 2), (21, 3)}
    i.cells(crown, "leaf")
    return i


def w_leaf():
    i = Icon("folha")
    i.poly([(3, 21), (4, 11), (10, 4), (21, 2), (19, 13), (12, 20)], "leaf")
    for k in range(13):
        i.dot(5 + k, 19 - k, MAT["leaf"][2])
    return i


def w_drop():
    i = Icon("gota")
    drop = i._mask(lambda d: (d.ellipse([4, 8, 19, 22], fill=255), d.polygon([(12, 0), (19, 13), (4, 13)], fill=255)))
    i.cells(drop, "water")
    i.rect(8, 13, 9, 16, "paper", outline=False, edges=False)
    return i


def w_candle():
    i = Icon("vela")
    i.rect(8, 9, 15, 22, "paper")
    i.rect(5, 20, 18, 22, "iron")                  # a little dish
    i.poly([(12, 0), (15, 5), (12, 8), (9, 5)], "orange")
    i.rect(11, 4, 12, 6, "pencil", outline=False, edges=False)
    return i


def w_crown():
    i = Icon("coroa")
    i.poly([(2, 6), (7, 11), (12, 3), (17, 11), (22, 6), (20, 19), (4, 19)], "gold")
    i.rect(4, 17, 20, 20, "gold")
    for x in (7, 12, 17):
        i.rect(x - 1, 13, x, 14, "red", outline=False, edges=False)
    return i


WORLD = [w_sun, w_moon, w_cloud, w_rain, w_snow, w_storm, w_bolt, w_star, w_gift, w_die, w_map, w_compass, w_layers,
         w_brush, w_potted, w_sapling, w_tree, w_leaf, w_drop, w_candle, w_crown]
WORLD_LABELS = ["sol", "lua", "nuvem", "chuva", "neve", "tempestade", "raio / energia", "estrela", "presente", "dado",
                "mapa", "bússola", "camadas", "pincel", "planta", "muda", "árvore", "folha / ervas", "gota", "vela (luto)", "coroa"]


# --------------------------------------------------------------------- the controls, second tries

def c_eye2():
    """An eye: an almond of white under a heavy lid, a round blue iris with a glint (ver)."""
    i = Icon("olho")
    import math
    almond = set()
    for y in range(N):
        for x in range(N):
            t = (x - 11.5) / 11
            if abs(t) <= 1:
                h = 7 * (1 - t * t)
                if -h * 0.9 <= y - 12 <= h * 0.75:
                    almond.add((x, y))
    i.cells(almond, "wool")
    iris = {(x, y) for y in range(N) for x in range(N) if (x - 11.5) ** 2 + (y - 11.5) ** 2 <= 4.2 ** 2}
    i.cells(iris & almond, "blue", outline=False)
    i.rect(10, 10, 13, 13, "charcoal", outline=False, edges=False)
    i.rect(9, 9, 10, 9, "wool", outline=False, edges=False)
    lid = {(x, y) for (x, y) in almond if (x, y - 1) not in almond}
    for (x, y) in lid:
        i.dot(x, y)
    return i


def c_trash2():
    """A wooden bin bound in iron, its lid tipped open (jogar fora)."""
    i = Icon("lixeira")
    i.poly([(4, 8), (19, 8), (17, 22), (6, 22)], "wood")
    i.cells({(x, y) for y in (11, 18) for x in range(5, 19) if (x, y) in i._mask(lambda d: d.polygon([(4, 8), (19, 8), (17, 22), (6, 22)], fill=255))}, "iron", outline=False, edges=False)
    i.poly([(3, 6), (6, 1), (21, 3), (19, 7)], "darkwood")   # the lid, tipped up
    i.rect(10, 1, 13, 2, "iron", edges=False)
    return i


def c_save_disk():
    """A floppy disk (salvar)."""
    i = Icon("disquete")
    i.poly([(2, 2), (18, 2), (21, 5), (21, 21), (2, 21)], "blue")
    i.rect(6, 2, 16, 8, "steel")                   # the shutter
    i.rect(12, 3, 14, 7, "blue", outline=False, edges=False)
    i.rect(5, 12, 18, 21, "paper")                 # the label
    for y in (15, 18):
        i.cells({(x, y) for x in range(7, 17)}, "sack", outline=False, edges=False)
    return i


def c_save_quill():
    """A quill writing in an open book (salvar)."""
    i = Icon("disquete_pena")
    i.poly([(1, 13), (11, 15), (11, 22), (1, 20)], "paper")      # the book, open
    i.poly([(12, 15), (22, 13), (22, 20), (12, 22)], "paper")
    i.cells({(x, 17) for x in range(3, 9)} | {(x, 19) for x in range(3, 8)}, "darkwood", outline=False, edges=False)
    o = (11.5, 15.5)                                            # the quill, its nib on the page
    i.cells(tool_cells(o, lambda u, v: 0 <= u <= 4 and abs(v) <= 0.9), "charcoal")
    i.cells(tool_cells(o, lambda u, v: 4 < u <= 20 and abs(v) <= 3.0 * (1 - abs(u - 12) / 9) + 0.6), "wool")
    return i


def c_gear2():
    """A cog wheel: a round body, eight square teeth, a hole in the middle (opções)."""
    i = Icon("engrenagem")
    import math
    cells = set()
    for y in range(N):
        for x in range(N):
            dx, dy = x - 11.5, y - 11.5
            r = math.hypot(dx, dy)
            a = math.atan2(dy, dx)
            tooth = (math.cos(8 * a) > -0.15)
            if r <= 8.0 or (tooth and r <= 10.8):
                cells.add((x, y))
    i.cells(cells, "iron")
    hole = {(x, y) for y in range(N) for x in range(N) if (x - 11.5) ** 2 + (y - 11.5) ** 2 <= 2.6 ** 2}
    i.cells(hole, "charcoal", outline=False, edges=False)
    return i


def c_keyboard2():
    """A keyboard: a wooden case with rows of light keys and a long space bar (atalhos)."""
    i = Icon("teclado")
    i.rect(1, 5, 22, 19, "wood")
    for row, (y, n, x0) in enumerate(((7, 6, 3), (10, 6, 4), (13, 5, 5))):
        for k in range(n):
            i.rect(x0 + k * 3, y, x0 + k * 3 + 1, y + 1, "paper", outline=False)
    i.rect(6, 16, 17, 17, "paper", outline=False)
    return i


CONTROLS2 = [c_eye2, c_trash2, c_save_disk, c_save_quill, c_gear2, c_keyboard2]
CONTROLS2_LABELS = ["ver", "jogar fora", "salvar A (disquete)", "salvar B (pena e livro)", "opções", "atalhos"]


def c_trash3():
    """A metal trash can: a ribbed body, a rim, a lid with its handle (jogar fora)."""
    i = Icon("lixeira")
    i.poly([(4, 8), (19, 8), (17, 22), (6, 22)], "tin")
    for x in (8, 11, 15):                          # the ribs
        i.cells({(x, y) for y in range(10, 21)}, "tin", outline=False, edges=False)
        for y in range(10, 21):
            i.dot(x, y, MAT["tin"][2])
            i.dot(x - 1, y, MAT["tin"][0])
    i.rect(3, 6, 20, 8, "tin")                     # the rim
    i.rect(5, 3, 18, 5, "tin")                     # the lid
    i.rect(10, 1, 13, 2, "iron", edges=False)      # its handle
    return i


def gear(name, mat):
    """A round cog: eight broad square teeth round a round body, a hole through the middle."""
    i = Icon(name)
    import math
    cells = {(x, y) for y in range(N) for x in range(N) if (x - 11.5) ** 2 + (y - 11.5) ** 2 <= 7.8 ** 2}
    for k in range(8):
        a = k * math.pi / 4
        ca, sa = math.cos(a), math.sin(a)
        for y in range(N):
            for x in range(N):
                dx, dy = x - 11.5, y - 11.5
                u = dx * ca + dy * sa
                v = -dx * sa + dy * ca
                if 6 <= u <= 11.2 and abs(v) <= 2.3:
                    cells.add((x, y))
    i.cells(cells, mat)
    hole = {(x, y) for y in range(N) for x in range(N) if (x - 11.5) ** 2 + (y - 11.5) ** 2 <= 3.0 ** 2}
    ring = {(x, y) for y in range(N) for x in range(N) if 3.0 ** 2 < (x - 11.5) ** 2 + (y - 11.5) ** 2 <= 4.4 ** 2}
    for (x, y) in ring:
        i.dot(x, y, MAT[mat][2])
    for (x, y) in hole:
        i.dot(x, y)
    return i


CONTROLS3 = [c_trash3, lambda: gear("engrenagem", "iron"), lambda: gear("engrenagem_latao", "brass")]
CONTROLS3_LABELS = ["jogar fora", "opções A (ferro)", "opções B (latão)"]


def can_body(i):
    body = i._mask(lambda d: d.polygon([(4, 9), (19, 9), (17, 22), (6, 22)], fill=255))
    i.cells(body, "tin")
    for x in (9, 14):                              # two thin grooves
        for y in range(11, 21):
            if (x, y) in body:
                i.dot(x, y, MAT["tin"][2])
    for y in (11, 20):                             # rings round it
        for x in range(N):
            if (x, y) in body and (x - 1, y) in body and (x + 1, y) in body:
                i.dot(x, y, MAT["tin"][2])
    return body


def c_trash4():
    """A galvanised can, narrower at the foot, a domed lid with its handle (jogar fora)."""
    i = Icon("lixeira")
    can_body(i)
    i.rect(3, 7, 20, 8, "tin")                     # the lid's rim
    i.poly([(5, 7), (7, 4), (16, 4), (18, 7)], "tin")   # its dome
    i.rect(10, 1, 13, 3, "iron")                   # the handle
    return i


def c_trash5():
    """The same can, its lid tipped up and a crumpled paper poking out (jogar fora)."""
    i = Icon("lixeira_aberta")
    can_body(i)
    i.poly([(3, 5), (5, 1), (20, 4), (19, 7)], "tin")       # the lid, tipped up at the back
    i.rect(11, 1, 13, 2, "iron", edges=False)
    i.poly([(6, 10), (7, 5), (12, 6), (12, 10)], "paper")   # rubbish poking out at the front
    return i


CONTROLS4 = [c_trash4, c_trash5]
CONTROLS4_LABELS = ["jogar fora A", "jogar fora B"]


def cylinder(i, x0, x1, y0, y1, mat, taper=0):
    """A metal body lit like a cylinder: a bright stripe left of the middle, dark at the right."""
    light, body, dark = MAT[mat]
    cells = set()
    for y in range(y0, y1 + 1):
        t = (y - y0) / max(1, y1 - y0)
        a = x0 + round(taper * t)
        b = x1 - round(taper * t)
        for x in range(a, b + 1):
            cells.add((x, y))
    i.cells(cells, mat, edges=False)
    for (x, y) in cells:
        t = (y - y0) / max(1, y1 - y0)
        a = x0 + round(taper * t)
        b = x1 - round(taper * t)
        f = (x - a) / max(1, b - a)
        col = light if 0.18 <= f <= 0.36 else dark if f >= 0.78 else body
        i.dot(x, y, col)
    return cells


def c_trash_a():
    """The delete icon: a straight can with three grooves, its lid lifted clear above it."""
    i = Icon("lixeira_a")
    body = cylinder(i, 5, 18, 10, 22, "iron", taper=1)
    for x in (8, 11, 15):
        for y in range(11, 21):
            if (x, y) in body:
                i.dot(x, y, MAT["iron"][2])
    i.rect(3, 3, 20, 5, "iron")                    # the lid, floating clear of it
    i.rect(9, 0, 14, 2, "iron")                    # its handle
    return i


def c_trash_b():
    """A round iron dustbin: bands round it, a lid with a handle."""
    i = Icon("lixeira_b")
    body = cylinder(i, 4, 19, 8, 22, "storm")
    for y in (11, 16, 21):
        for x in range(N):
            if (x, y) in body:
                i.dot(x, y, MAT["storm"][2] if y != 11 else MAT["storm"][0])
    i.rect(3, 5, 20, 7, "storm")
    i.rect(9, 2, 14, 4, "storm")
    return i


def c_trash_c():
    """A green painted metal bin, a lid with a knob (jogar fora)."""
    i = Icon("lixeira_c")
    body = cylinder(i, 4, 19, 8, 22, "bingreen", taper=2)
    for x in (9, 14):
        for y in range(10, 21):
            if (x, y) in body:
                i.dot(x, y, MAT["bingreen"][2])
    i.rect(3, 5, 20, 7, "bingreen")
    i.rect(10, 2, 13, 4, "iron")
    return i


TRASH = [c_trash_a, c_trash_b, c_trash_c]
TRASH_LABELS = ["A (tampa solta)", "B (latão de ferro)", "C (verde, de parque)"]


def c_trash_final():
    """A metal trash can in plain galvanised grey: a straight body with three grooves, its lid on
    it with a handle (jogar fora)."""
    i = Icon("lixeira")
    body = cylinder(i, 5, 18, 8, 22, "tin", taper=1)
    for x in (8, 11, 15):
        for y in range(10, 21):
            if (x, y) in body:
                i.dot(x, y, MAT["tin"][2])
    i.rect(3, 5, 20, 7, "tin")
    i.rect(9, 2, 14, 4, "tin")
    return i


# --------------------------------------------------------------- buildings, animals and the log

def b_wall():
    """A stretch of stone wall, its blocks staggered (parede)."""
    i = Icon("parede")
    for row in range(4):
        y = 3 + row * 5
        off = 0 if row % 2 == 0 else -4
        for k in range(4):
            x = 1 + off + k * 8
            if min(22, x + 7) >= max(1, x) + 1:
                i.rect(max(1, x), y, min(22, x + 7), y + 4, "stone")
    return i


def b_door():
    """A plank door in its frame, a ring handle (porta)."""
    i = Icon("porta")
    i.rect(3, 1, 20, 22, "darkwood")               # the frame
    i.rect(6, 4, 17, 22, "wood")                   # the door
    for x in (9, 13):
        i.cells({(x, y) for y in range(5, 22)}, "wood", outline=False, edges=False)
        for y in range(5, 22):
            i.dot(x, y, MAT["wood"][2])
    i.rect(14, 12, 15, 13, "iron", edges=False)
    return i


def b_exit():
    """A door standing open, light beyond it, an arrow going out (porta de saída)."""
    i = Icon("porta-saida")
    i.rect(2, 1, 15, 22, "darkwood")
    i.rect(5, 4, 12, 22, "lamp", outline=False)    # light through the opening
    i.poly([(5, 4), (9, 6), (9, 22), (5, 22)], "wood")   # the door, swung in
    i.poly([(14, 9), (19, 9), (19, 6), (23, 11), (19, 16), (19, 13), (14, 13)], "gold")
    return i


def b_window():
    """A window: a wooden frame, four lit panes (janela)."""
    i = Icon("janela")
    i.rect(3, 2, 20, 21, "wood")
    for (x, y) in ((6, 5), (13, 5), (6, 13), (13, 13)):
        i.rect(x, y, x + 4, y + 5, "lamp", outline=False)
    i.rect(2, 21, 21, 22, "darkwood")              # the sill
    return i


def b_roof():
    """A gable roof of tiles (telhado)."""
    i = Icon("telhado")
    i.poly([(1, 18), (12, 4), (22, 18)], "roof")
    for y in (10, 14):
        for x in range(N):
            if (x, y) in i._mask(lambda d: d.polygon([(1, 18), (12, 4), (22, 18)], fill=255)) and x % 4 != 1:
                i.dot(x, y, MAT["roof"][2])
    i.rect(1, 18, 22, 20, "darkwood")              # the eaves
    return i


def b_stairs():
    """Steps going up to the right (escada)."""
    i = Icon("escada")
    cells = set()
    for k in range(5):
        cells |= {(x, y) for x in range(2 + k * 4, 22) for y in range(18 - k * 4, 22 - k * 4 + 1)}
    i.cells(cells, "wood")
    for k in range(5):
        for x in range(2 + k * 4, 22):
            i.dot(x, 18 - k * 4, MAT["wood"][0])
    return i


def b_road():
    """A cobbled road running away (estrada)."""
    i = Icon("estrada")
    i.poly([(9, 1), (14, 1), (22, 22), (1, 22)], "stone")
    for (x, y) in ((11, 4), (9, 9), (13, 9), (7, 15), (12, 15), (16, 15), (5, 20), (10, 20), (15, 20)):
        i.rect(x, y, x + 1, y + 1, "stone", outline=False, edges=False)
        i.dot(x, y + 1, MAT["stone"][2]).dot(x + 1, y + 1, MAT["stone"][2])
    return i


def b_top():
    """A block with an arrow over it: the top of the land (topo)."""
    i = Icon("topo")
    i.poly([(2, 15), (12, 10), (22, 15), (12, 20)], "grass")
    i.poly([(2, 15), (12, 20), (12, 23), (2, 18)], "earth")
    i.poly([(12, 20), (22, 15), (22, 18), (12, 23)], "earth")
    i.poly([(12, 0), (18, 6), (14, 6), (14, 11), (10, 11), (10, 6), (6, 6)], "gold")
    return i


def b_block():
    """A cut stone block (bloco)."""
    i = Icon("bloco")
    i.poly([(2, 7), (12, 2), (22, 7), (12, 12)], "stone")
    i.poly([(2, 7), (12, 12), (12, 23), (2, 18)], "stone")
    i.poly([(12, 12), (22, 7), (22, 18), (12, 23)], "storm")
    return i


def b_oven():
    """A clay oven, a fire glowing in its mouth (forno)."""
    i = Icon("forno")
    dome = i._mask(lambda d: (d.ellipse([2, 3, 21, 26], fill=255),))
    i.cells({(x, y) for (x, y) in dome if y <= 21}, "terracotta")
    i.poly([(8, 21), (8, 15), (10, 12), (13, 12), (15, 15), (15, 21)], "charcoal")
    i.poly([(9, 21), (10, 16), (12, 14), (14, 17), (14, 21)], "orange", outline=False)
    i.rect(16, 1, 18, 6, "stone")                  # the flue
    return i


def b_tent():
    """A canvas tent (barraca)."""
    i = Icon("barraca")
    i.poly([(1, 21), (12, 3), (22, 21)], "sack")
    i.poly([(9, 21), (12, 12), (15, 21)], "darkwood", outline=False)
    i.rect(11, 1, 12, 4, "wood", edges=False)
    i.poly([(13, 1), (18, 2), (13, 4)], "red")
    return i


def b_safe():
    """An iron-bound strongbox (cofre)."""
    i = Icon("cofre")
    i.rect(2, 9, 21, 21, "darkwood")
    i.rect(2, 5, 21, 9, "wood")                    # the lid
    for x in (5, 18):
        i.rect(x, 5, x + 1, 21, "iron", outline=False, edges=False)
    i.rect(10, 10, 13, 14, "gold")                 # the lock
    i.dot(11, 12).dot(12, 12)
    return i


def b_fence():
    """A run of wooden fence (cerca)."""
    i = Icon("cerca")
    i.rect(1, 9, 22, 11, "wood")
    i.rect(1, 15, 22, 17, "wood")
    for x in (2, 10, 18):
        i.poly([(x, 6), (x + 2, 4), (x + 4, 6), (x + 4, 21), (x, 21)], "wood")
    return i


def b_swords():
    """Two swords crossed (combate)."""
    i = Icon("espadas")
    blade = band(5, 18, 15, 3)
    i.cells(blade, "steel")
    i.cells({(N - 1 - x, y) for (x, y) in blade}, "steel")
    for (x, y) in ((3, 18), (18, 18)):
        i.rect(x, y, x + 3, y + 1, "gold")
    i.rect(1, 20, 3, 22, "darkwood")
    i.rect(20, 20, 22, 22, "darkwood")
    return i


def b_rabbit():
    """A rabbit sitting (coelho)."""
    i = Icon("coelho")
    i.rect(13, 1, 15, 9, "sack")                   # ears
    i.rect(17, 2, 19, 9, "sack")
    i.ellipse(2, 10, 17, 22, "sack")               # the body
    i.rect(12, 7, 21, 15, "sack")                  # the head
    i.dot(18, 10)
    i.rect(1, 13, 3, 15, "wool")                   # the tail
    return i


def b_hen():
    i = Icon("galinha")
    i.rect(8, 19, 8, 22, "gold", edges=False)
    i.rect(12, 19, 12, 22, "gold", edges=False)
    i.ellipse(2, 8, 17, 20, "wool")
    i.rect(12, 3, 18, 11, "wool")
    i.rect(13, 1, 16, 2, "red", edges=False)
    i.rect(19, 6, 21, 7, "gold", edges=False)
    i.rect(17, 9, 17, 10, "red", outline=False, edges=False)
    i.dot(16, 5)
    return i


def b_sheep():
    i = Icon("ovelha")
    i.rect(5, 17, 6, 21, "charcoal")
    i.rect(13, 17, 14, 21, "charcoal")
    i.ellipse(1, 6, 18, 18, "wool")
    i.rect(14, 6, 21, 13, "charcoal")
    i.dot(16, 9, MAT["wool"][0]).dot(19, 9, MAT["wool"][0])
    return i


def b_log():
    """A log, its cut end showing the rings (madeira, tora)."""
    i = Icon("wood")
    i.rect(6, 7, 22, 18, "wood")
    for x in (10, 15, 19):
        i.cells({(x, 10), (x + 1, 10), (x - 1, 15), (x, 15)}, "wood", outline=False, edges=False)
        i.dot(x, 10, MAT["wood"][2]).dot(x + 1, 10, MAT["wood"][2]).dot(x - 1, 15, MAT["wood"][2]).dot(x, 15, MAT["wood"][2])
    i.ellipse(1, 6, 11, 19, "paper")
    i.ellipse(3, 9, 8, 16, "sack", outline=False, edges=False)
    i.rect(5, 12, 6, 13, "wood", outline=False, edges=False)
    return i


BUILD = [b_wall, b_door, b_exit, b_window, b_roof, b_stairs, b_road, b_top, b_block, b_oven, b_tent, b_safe,
         b_fence, b_swords, b_rabbit, b_hen, b_sheep, b_log]
BUILD_LABELS = ["parede", "porta", "porta de saída", "janela", "telhado", "escada", "estrada", "topo", "bloco",
                "forno", "barraca", "cofre", "cerca", "combate", "coelho", "galinha", "ovelha", "madeira (tora)"]


# ----------------------------------------------------------------- the weather, second tries

def w_snow2():
    """A cloud letting fall square flakes (neve)."""
    i = Icon("neve")
    for (x, y) in ((5, 15), (11, 18), (17, 15), (8, 21), (15, 21)):
        i.rect(x, y, x + 1, y + 1, "snow")
    i.cells(cloud_cells(2, 2), "wool")
    return i


def w_star2():
    """A five-pointed star, even about its middle, a brighter facet on its upper left (estrela)."""
    i = Icon("estrela")
    import math
    cx, cy, R, r = 11.5, 12.5, 11.2, 4.6
    pts = []
    for k in range(10):
        a = -math.pi / 2 + k * math.pi / 5
        rad = R if k % 2 == 0 else r
        pts.append((cx + rad * math.cos(a), cy + rad * math.sin(a)))
    i.poly(pts, "gold")
    inner = [(cx + 0.55 * (x - cx), cy + 0.55 * (y - cy)) for (x, y) in pts]
    face = i._mask(lambda d: d.polygon(inner, fill=255))
    for (x, y) in face:
        if x <= cx and y <= cy + 1:
            i.dot(x, y, MAT["gold"][0])
    return i


def w_die2():
    """A die seen from a corner: three faces, red pips (dado)."""
    i = Icon("dado")
    top = [(2, 7), (12, 2), (22, 7), (12, 12)]
    left = [(2, 7), (12, 12), (12, 23), (2, 18)]
    right = [(12, 12), (22, 7), (22, 18), (12, 23)]
    i.poly(left, "ivory", edges=False)
    i.poly(right, "ivory", edges=False)
    i.poly(top, "ivory", edges=False)
    for (x, y) in i._mask(lambda d: d.polygon(left, fill=255)):
        if (x, y) not in i._mask(lambda d: d.polygon(top, fill=255)):
            i.dot(x, y, MAT["ivory"][1])
    for (x, y) in i._mask(lambda d: d.polygon(right, fill=255)):
        if (x, y) not in i._mask(lambda d: d.polygon(top, fill=255)):
            i.dot(x, y, MAT["ivory"][2])
    i.line_top = None
    d = ImageDraw.Draw(i.im)
    d.line([(2, 7), (12, 12), (22, 7)], fill=OUTLINE + (255,))
    d.line([(12, 12), (12, 22)], fill=OUTLINE + (255,))
    red = MAT["red"][1]
    for (x, y) in ((11, 6),):                      # one on the top
        i.dot(x, y, red).dot(x + 1, y, red).dot(x, y + 1, red).dot(x + 1, y + 1, red)
    for (x, y) in ((4, 11), (7, 15), (9, 18)):     # three down the left face
        i.dot(x, y, red).dot(x + 1, y, red).dot(x, y + 1, red).dot(x + 1, y + 1, red)
    for (x, y) in ((15, 13), (19, 16)):            # two on the right
        i.dot(x, y, red).dot(x + 1, y, red).dot(x, y + 1, red).dot(x + 1, y + 1, red)
    return i


def w_leaf2():
    """A leaf, even about its midrib, the veins branching off it, a little stem (folha)."""
    i = Icon("folha")
    import math
    o = (3.5, 20.5)
    blade = tool_cells(o, lambda u, v: 2.5 <= u <= 26 and abs(v) <= 6.3 * math.sin(math.pi * (u - 2.5) / 23.5) ** 0.75)
    i.cells(blade, "leaf")
    for (x, y) in blade:                           # the half towards the light a shade brighter
        dx, dy = x - o[0], y - o[1]
        v = dx * _NRM[0] + dy * _NRM[1]
        if v > 0.8:
            i.dot(x, y, MAT["leaf"][0])
    rib = tool_cells(o, lambda u, v: 1 <= u <= 22 and abs(v) <= 0.55)
    for (x, y) in rib:
        i.dot(x, y, MAT["leaf"][2])
    for u0 in (8, 12.5, 17):                       # veins
        for side in (-1, 1):
            vein = tool_cells(o, lambda u, v, u0=u0, side=side: 0 < side * v <= 4 and abs((u - u0) - side * v * 0.0 - abs(v) * 0.8) <= 0.5)
            for (x, y) in vein & blade:
                i.dot(x, y, MAT["leaf"][2])
    i.cells(tool_cells(o, lambda u, v: -1 <= u <= 2.5 and abs(v) <= 0.9), "wood", outline=True)
    return i


def w_drop2():
    """A drop of water: a point at the top swelling into a round bottom, a glint on its left (gota)."""
    i = Icon("gota")
    cells = set()
    for y in range(N):
        for x in range(N):
            if (x - 11.5) ** 2 + (y - 14.5) ** 2 <= 7.4 ** 2:
                cells.add((x, y))
            elif 1 <= y <= 14:
                w = 7.2 * ((y - 1) / 13.5) ** 0.8
                if abs(x - 11.5) <= w:
                    cells.add((x, y))
    i.cells(cells, "water")
    for (x, y) in ((7, 12), (7, 13), (7, 14), (8, 11), (8, 15)):
        i.dot(x, y, (232, 244, 252))
    return i


WORLD2 = [w_snow2, w_star2, w_die2, w_leaf2, w_drop2]
WORLD2_LABELS = ["neve", "estrela", "dado", "folha", "gota"]


# ------------------------------------------------------------- buildings and animals, second tries

def b_exit2():
    """A door standing open, light beyond it, its handle on it, an arrow going out (porta de saída)."""
    i = b_exit()
    i.rect(7, 12, 8, 13, "iron", outline=False, edges=False)
    i.dot(7, 12).dot(8, 13)
    return i


def b_wall2():
    """A stretch of stone wall at three quarters: big blocks, a lighter top (parede)."""
    i = Icon("parede")
    i.poly([(1, 7), (16, 7), (22, 3), (7, 3)], "stone")            # top
    i.rect(1, 7, 16, 22, "stone", edges=False)                       # front
    i.poly([(16, 7), (22, 3), (22, 18), (16, 22)], "storm")          # side
    d = ImageDraw.Draw(i.im)
    for y in (12, 17):                                               # courses
        d.line([(2, y), (15, y)], fill=MAT["stone"][2] + (255,))
    for (x, y0, y1) in ((8, 8, 11), (5, 13, 16), (12, 13, 16), (9, 18, 21)):
        d.line([(x, y0), (x, y1)], fill=MAT["stone"][2] + (255,))
    for y in range(8, 22):
        i.dot(1, y, MAT["stone"][0])
    return i


def b_roof2():
    """A roof at three quarters: its gable end and a tiled slope with a ridge (telhado)."""
    i = Icon("telhado")
    i.poly([(13, 19), (18, 9), (23, 19)], "plaster")                 # the gable's wall
    slope = [(0, 19), (13, 19), (18, 8), (6, 8)]
    i.poly(slope, "roof")
    m = i._mask(lambda d: d.polygon(slope, fill=255))
    for y in (11, 14, 17):                                           # rows of tiles
        for x in range(N):
            if (x, y) in m and (x, y + 1) in m:
                i.dot(x, y, MAT["roof"][2])
    for x in range(6, 19):
        i.dot(x, 8, MAT["roof"][0])
    d = ImageDraw.Draw(i.im)
    d.line([(13, 19), (18, 8), (23, 19)], fill=OUTLINE + (255,))
    i.rect(0, 20, 23, 21, "darkwood", edges=False)
    return i


def b_stairs2():
    """Stone stairs at three quarters, each step a block down to the ground: light treads,
    the fronts in stone, the sides in shade (escada)."""
    i = Icon("escada")
    for k in (3, 2, 1, 0):                          # the back steps first, the front ones over them
        x0, yt = 1 + 3 * k, 18 - 4 * k
        i.poly([(x0, yt), (x0 + 11, yt), (x0 + 14, yt - 2), (x0 + 3, yt - 2)], "stone")
        i.rect(x0, yt, x0 + 11, 22, "stone", edges=False)
        i.poly([(x0 + 11, yt), (x0 + 14, yt - 2), (x0 + 14, 20), (x0 + 11, 22)], "storm")
    return i


def b_road2():
    """A cobbled road crossing a square of grass (estrada)."""
    i = Icon("estrada")
    i.poly([(1, 12), (12, 6), (23, 12), (12, 18)], "grass")
    i.poly([(1, 12), (12, 18), (12, 21), (1, 15)], "earth")
    i.poly([(12, 18), (23, 12), (23, 15), (12, 21)], "earth")
    road = [(5, 10), (9, 8), (19, 14), (15, 16)]
    i.poly(road, "stone", outline=False)
    m = i._mask(lambda d: d.polygon(road, fill=255))
    for (x, y) in m:
        if (x + 2 * y) % 4 == 0:
            i.dot(x, y, MAT["stone"][2])
    return i


def b_top2():
    """A mountain, snow at its peak and a flag on it (topo)."""
    i = Icon("topo")
    i.poly([(0, 22), (10, 6), (14, 11), (17, 8), (23, 22)], "stone")
    i.poly([(7, 11), (10, 6), (13, 10), (11, 12), (9, 11)], "snow", outline=False)
    i.rect(10, 0, 10, 6, "wood", edges=False)
    i.poly([(11, 0), (16, 2), (11, 4)], "red")
    return i


def b_oven2():
    """A brick oven, round on top, an arched mouth with the fire in it, a chimney (forno)."""
    i = Icon("forno")
    i.rect(16, 1, 19, 7, "stone")                                    # chimney
    dome = {(x, y) for y in range(N) for x in range(N) if (x - 11.5) ** 2 + ((y - 13) * 1.15) ** 2 <= 10 ** 2 and y <= 19}
    i.cells(dome, "brick")
    for y in (8, 12, 16):
        for x in range(N):
            if (x, y) in dome and (x - 1, y) in dome and (x + 1, y) in dome:
                i.dot(x, y, MAT["brick"][2])
    mouth = {(x, y) for y in range(N) for x in range(N) if ((x - 11.5) ** 2 + (y - 15) ** 2 <= 4.2 ** 2 and y <= 15) or (7.5 <= x <= 15.5 and 15 <= y <= 19)}
    i.cells(mouth, "charcoal", outline=False)
    i.poly([(9, 19), (11, 14), (12, 16), (13, 13), (15, 19)], "orange", outline=False)
    i.rect(0, 20, 23, 22, "stone")                                   # its base
    return i


def b_tent2():
    """A canvas tent at three quarters, its door flap open (barraca)."""
    i = Icon("barraca")
    i.poly([(10, 4), (22, 8), (22, 21), (14, 21)], "sack")          # the long side
    for (x, y) in i._mask(lambda d: d.polygon([(10, 4), (22, 8), (22, 21), (14, 21)], fill=255)):
        if (x, y) not in i._mask(lambda d: d.polygon([(10, 4), (16, 21), (14, 21)], fill=255)):
            i.dot(x, y, MAT["sack"][2])
    i.poly([(1, 21), (10, 4), (17, 21)], "sack")                    # the front
    i.poly([(6, 21), (10, 11), (13, 21)], "charcoal", outline=False)  # the doorway
    i.poly([(10, 11), (13, 21), (15, 21)], "cream", outline=False)  # the flap, folded back
    i.rect(10, 1, 10, 4, "wood", edges=False)
    return i


def b_safe2():
    """An iron-bound strongbox at three quarters, a big lock plate (cofre)."""
    i = Icon("cofre")
    i.poly([(2, 8), (16, 8), (21, 4), (7, 4)], "darkwood")           # top
    i.rect(2, 8, 16, 21, "wood")                                     # front
    i.poly([(16, 8), (21, 4), (21, 17), (16, 21)], "darkwood")       # side
    for x in (4, 13):
        i.rect(x, 8, x + 1, 21, "iron", outline=False, edges=False)
    i.rect(2, 11, 16, 12, "iron", outline=False, edges=False)
    i.rect(7, 13, 11, 18, "gold")                                    # the lock plate
    i.dot(9, 15).dot(9, 16)
    return i


def sword_cells(o, flip=False):
    """A sword in the tool frame: grip, guard, a blade to a point."""
    def fl(f):
        return (lambda u, v: f(u, -v)) if flip else f
    grip = tool_cells(o, fl(lambda u, v: 1.5 <= u <= 6 and abs(v) <= 1.1))
    pommel = tool_cells(o, fl(lambda u, v: -0.5 <= u < 1.5 and abs(v) <= 1.6))
    guard = tool_cells(o, fl(lambda u, v: 6 < u <= 7.8 and abs(v) <= 4.2))
    blade = tool_cells(o, fl(lambda u, v: 7.8 < u <= 25 and abs(v) <= 1.7 * min(1, (25 - u) / 4)))
    return grip, pommel, guard, blade


def b_swords2():
    """Two swords crossed (combate)."""
    i = Icon("espadas")
    for o in ((2.5, 21.5), (21.5, 21.5)):
        if o[0] > 12:
            mirror = lambda cells: {(N - 1 - x, y) for (x, y) in cells}
            g, p, gd, b = (mirror(c) for c in sword_cells((2.5, 21.5)))
        else:
            g, p, gd, b = sword_cells(o)
        i.cells(b, "steel")
        i.cells(gd, "gold")
        i.cells(g, "darkwood")
        i.cells(p, "gold")
    return i


def b_rabbit2():
    """Our rabbit, side on: a boxy body, a block of a head, tall ears, a white tail (coelho)."""
    i = Icon("coelho")
    i.rect(19, 10, 22, 14, "wool")                                   # the tail
    i.rect(6, 10, 19, 20, "fur")                                     # the body
    i.rect(4, 1, 6, 9, "fur")                                        # the ears
    i.rect(8, 2, 10, 9, "fur")
    for (x0, y0, y1) in ((5, 2, 8), (9, 3, 8)):
        for y in range(y0, y1 + 1):
            i.dot(x0, y, MAT["cheek"][1])
    i.rect(1, 9, 9, 17, "fur")                                       # the head
    i.dot(4, 11).dot(4, 12)
    i.rect(0, 14, 1, 15, "cheek", edges=False)                       # the nose
    return i


def b_hen2():
    """Our hen, side on: a boxy white body, a head block with comb, beak and wattle, the tail up (galinha)."""
    i = Icon("galinha")
    i.rect(11, 19, 12, 22, "gold", edges=False)                      # her leg
    i.rect(17, 5, 21, 12, "wool")                                    # the tail
    i.rect(6, 10, 18, 18, "wool")                                    # the body
    i.rect(3, 3, 10, 11, "wool")                                     # the head
    i.rect(4, 1, 8, 2, "red", edges=False)                           # comb
    i.rect(0, 6, 2, 7, "orange", edges=False)                        # beak
    i.rect(2, 8, 3, 10, "red", edges=False)                          # wattle
    i.dot(5, 5).dot(5, 6)
    return i


def b_sheep2():
    """Our sheep, side on: a lumpy fleece, a black head with white ears, dark legs (ovelha)."""
    i = Icon("ovelha")
    i.rect(8, 17, 10, 22, "charcoal")
    i.rect(17, 17, 19, 22, "charcoal")
    fleece = {(x, y) for x in range(6, 22) for y in range(6, 18)}
    fleece |= {(x, y) for x in range(8, 12) for y in range(4, 6)} | {(x, y) for x in range(14, 19) for y in range(3, 6)}
    i.cells(fleece, "cream")
    i.rect(1, 7, 7, 15, "charcoal")                                  # the head
    i.rect(6, 6, 8, 7, "wool", edges=False)                          # an ear
    i.dot(3, 10, MAT["wool"][0]).dot(3, 9, MAT["wool"][0])
    return i


def b_logs2():
    """A pile of three logs, end on: bark round, rings in the cut ends (madeira)."""
    i = Icon("wood")
    for (cx, cy) in ((6.5, 16.5), (17.5, 16.5), (12, 7.5)):
        end = {(x, y) for y in range(N) for x in range(N) if (x - cx) ** 2 + (y - cy) ** 2 <= 5.6 ** 2}
        i.cells(end, "boot", edges=False)
        inner = {(x, y) for (x, y) in end if (x - cx) ** 2 + (y - cy) ** 2 <= 4.3 ** 2}
        for (x, y) in inner:
            i.dot(x, y, MAT["sack"][1])
        ring = {(x, y) for (x, y) in inner if 1.6 ** 2 <= (x - cx) ** 2 + (y - cy) ** 2 <= 2.6 ** 2}
        for (x, y) in ring:
            i.dot(x, y, MAT["sack"][2])
    return i


BUILD2 = [b_exit2, b_wall2, b_roof2, b_stairs2, b_road2, b_top2, b_oven2, b_tent2, b_safe2, b_swords2, b_rabbit2, b_hen2, b_sheep2, b_logs2]
BUILD2_LABELS = ["porta de saída", "parede", "telhado", "escada", "estrada", "topo", "forno", "barraca", "cofre", "combate",
                 "coelho", "galinha", "ovelha", "madeira"]


# ------------------------------------------------------------ chunky ones, in big pixels like the leg

def chunky(name, big):
    """An icon in big pixels (each a 2 x 2 block of the grid) from {(x, y): colour} on a 12 x 12
    grid, outlined all round."""
    i = Icon(name)
    cells = set()
    for (x, y), col in big.items():
        for dx in (0, 1):
            for dy in (0, 1):
                p = (2 * x + dx, 2 * y + dy)
                cells.add(p)
                i.im.putpixel(p, col + (255,))
    for (x, y) in list(cells):
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                q = (x + dx, y + dy)
                if q not in cells and 0 <= q[0] < N and 0 <= q[1] < N:
                    i.im.putpixel(q, OUTLINE + (255,))
    return i


def w_die3():
    """A die face on, showing five red pips, its lower and right edges in shade (dado)."""
    L, B, D = MAT["ivory"]
    red = MAT["red"][1]
    big = {}
    for y in range(1, 11):
        for x in range(1, 11):
            if (x, y) in ((1, 1), (10, 1), (1, 10), (10, 10)):
                continue
            big[(x, y)] = D if (x == 10 or y == 10) else L if (x == 1 or y == 1) else B
    for (x, y) in ((2, 2), (8, 2), (5, 5), (2, 8), (8, 8)):
        for dx in (0, 1):
            for dy in (0, 1):
                big[(x + dx, y + dy)] = red
    return chunky("dado", big)


def w_leaf3():
    """A broad leaf in big pixels, pointed at the upper right, a stem at the lower left, a dark
    midrib and the upper half lighter (folha)."""
    import math
    L, B, D = MAT["leaf"]
    cx, cy = 6.0, 5.5
    big = {}
    for y in range(12):
        for x in range(12):
            u = ((x - cx) - (y - cy)) / math.sqrt(2)      # along the leaf, towards its tip
            v = ((x - cx) + (y - cy)) / math.sqrt(2)      # across it
            a = 5.6
            b = 3.6 * (1 - max(0.0, u / a) ** 2 * 0.55)
            if (u / a) ** 2 + (v / b) ** 2 <= 1:
                big[(x, y)] = L if v < -0.3 else B
    for (x, y) in list(big):
        u = ((x - cx) - (y - cy)) / math.sqrt(2)
        v = ((x - cx) + (y - cy)) / math.sqrt(2)
        if abs(v) < 0.5 and u < 4.5:
            big[(x, y)] = D
    big[(1, 10)] = MAT["wood"][1]                   # the stem
    big[(0, 11)] = MAT["wood"][1]
    return chunky("folha", big)


def w_drop3():
    """A drop of water in big pixels, a glint at its upper left (gota)."""
    L, B, D = MAT["water"]
    rows = {0: (5, 6), 1: (4, 7), 2: (4, 7), 3: (3, 8), 4: (3, 8), 5: (2, 9), 6: (2, 9), 7: (2, 9), 8: (2, 9), 9: (3, 8), 10: (4, 7)}
    big = {}
    for y, (a, b) in rows.items():
        for x in range(a, b + 1):
            big[(x, y)] = D if (x == b or y == 10 or (y == 9 and x == b - 1)) else B
    big[(4, 5)] = (236, 246, 252)
    big[(4, 6)] = (236, 246, 252)
    big[(5, 4)] = L
    return chunky("gota", big)


WORLD3 = [w_die3, w_leaf3, w_drop3]
WORLD3_LABELS = ["dado", "folha", "gota"]


# ---------------------------------------------------------- the build tools, in big pixels

def _grid(rows, palette):
    """{(x, y): colour} from a list of 12 strings, one letter per big pixel ('.' empty)."""
    big = {}
    for y, row in enumerate(rows):
        for x, ch in enumerate(row):
            if ch != ".":
                big[(x, y)] = palette[ch]
    return big


def bt_wall():
    """A stretch of house wall: plaster panels in a clean frame of dark beams (parede)."""
    W, Dk = MAT["darkwood"][1], MAT["darkwood"][2]
    L, C, Sh = MAT["plaster"][0], MAT["plaster"][1], MAT["plaster"][2]
    big = {}
    for y in range(1, 12):
        for x in range(12):
            post = x in (0, 4, 8, 11)
            beam = y in (1, 6, 11)
            if post or beam:
                big[(x, y)] = Dk if y == 11 else W
            else:
                left = x - 1 in (0, 4, 8)
                top = y - 1 in (1, 6)
                right = x + 1 in (4, 8, 11)
                big[(x, y)] = L if (top or left) and not right else Sh if right else C
    return chunky("parede", big)


def bt_ladder():
    """A wooden ladder (escada)."""
    P = {"w": MAT["wood"][1], "l": MAT["wood"][0], "d": MAT["wood"][2]}
    rows = [".l.......l..",
            ".wd......wd.",
            ".wlllllllwd.",
            ".wdddddddwd.",
            ".wd......wd.",
            ".wlllllllwd.",
            ".wdddddddwd.",
            ".wd......wd.",
            ".wlllllllwd.",
            ".wdddddddwd.",
            ".wd......wd.",
            ".wd......wd."]
    return chunky("escada", _grid(rows, P))


def bt_road():
    """A cobbled road running away across the grass (estrada)."""
    big = {}
    for y in range(1, 12):
        x0 = 4 - (y - 1) * 0.32
        x1 = 7 + (y - 1) * 0.32
        for x in range(12):
            if x0 - 0.5 <= x <= x1 + 0.5:
                brick = (x + (y % 2)) % 2 == 0
                big[(x, y)] = MAT["stone"][0] if brick else MAT["stone"][1]
                if x >= x1 - 0.5:
                    big[(x, y)] = MAT["stone"][2]
            else:
                big[(x, y)] = MAT["grass"][0] if (x + y) % 5 == 0 else MAT["grass"][1]
    return chunky("estrada", big)


def bt_oven():
    """A stone oven: a squat block with an arched mouth, the fire in it, a chimney (forno)."""
    P = {"s": MAT["stone"][1], "S": MAT["stone"][0], "k": MAT["stone"][2], "o": (40, 30, 26), "f": MAT["orange"][1], "y": MAT["pencil"][0]}
    rows = ["........ss..",
            "........Sk..",
            "..SSSSSSSkS.",
            ".SssssssssSk",
            ".sssooooossk",
            ".ssoooooossk",
            ".ssoofyfosk.",
            ".ssofyyffsk.",
            ".ssffyyffsk.",
            ".kkkkkkkkkk.",
            "............",
            "............"]
    big = _grid(rows, P)
    return chunky("forno", big)


BUILD3 = [bt_wall, bt_ladder, bt_road, bt_oven]
BUILD3_LABELS = ["parede", "escada", "estrada", "forno"]


def bt_wall_stone():
    """A stretch of stone wall in big blocks, laid staggered (parede, de pedra)."""
    L, B, D = MAT["stone"]
    mortar = MAT["stone"][2]
    big = {}
    for y in range(1, 12):
        course = (y - 1) // 3
        for x in range(12):
            off = 0 if course % 2 == 0 else 2
            joint_v = (x + off) % 4 == 3
            joint_h = (y - 1) % 3 == 2
            if joint_v or joint_h:
                big[(x, y)] = (92, 88, 84)
            else:
                top = (y - 1) % 3 == 0
                big[(x, y)] = L if top else B
    return chunky("parede_pedra", big)


BUILD4 = [bt_wall, bt_wall_stone, bt_ladder, bt_road, bt_oven]
BUILD4_LABELS = ["parede A (enxaimel)", "parede B (pedra)", "escada", "estrada", "forno"]


PIP = (40, 34, 32)


def w_die_flat_black():
    """The die face on, its five pips black (dado)."""
    i = w_die3()
    i.name = "dado"
    px = i.im.load()
    red = MAT["red"][1]
    for y in range(N):
        for x in range(N):
            if px[x, y][:3] == red:
                px[x, y] = PIP + (255,)
    return i


def w_die_corner_black():
    """The die seen from a corner and a little above: three faces, black pips (dado)."""
    i = Icon("dado")
    top = [(2, 7), (12, 2), (22, 7), (12, 12)]
    left = [(2, 7), (12, 12), (12, 23), (2, 18)]
    right = [(12, 12), (22, 7), (22, 18), (12, 23)]
    i.poly(left + [], "ivory", edges=False)
    i.poly(right, "ivory", edges=False)
    i.poly(top, "ivory", edges=False)
    mt = i._mask(lambda d: d.polygon(top, fill=255))
    for (x, y) in i._mask(lambda d: d.polygon(left, fill=255)) - mt:
        i.dot(x, y, MAT["ivory"][1])
    for (x, y) in i._mask(lambda d: d.polygon(right, fill=255)) - mt:
        i.dot(x, y, MAT["ivory"][2])
    for (x, y) in mt:
        i.dot(x, y, MAT["ivory"][0])
    d = ImageDraw.Draw(i.im)
    d.line([(2, 7), (12, 12), (22, 7)], fill=OUTLINE + (255,))
    d.line([(12, 12), (12, 22)], fill=OUTLINE + (255,))

    def pip(x, y):
        for (a, b) in ((x, y), (x + 1, y), (x, y + 1), (x + 1, y + 1)):
            i.dot(a, b, PIP)
    pip(11, 6)                                     # one on top
    for (x, y) in ((4, 10), (7, 14), (9, 18)):     # three on the left face
        pip(x, y)
    for (x, y) in ((15, 12), (18, 16)):            # two on the right face
        pip(x, y)
    return i


DICE = [w_die_flat_black, w_die_corner_black]
DICE_LABELS = ["dado de frente", "dado 3D (de cima, do canto)"]


def c_sheet():
    """A villager's sheet: a parchment card with a little portrait and lines of notes (ficha)."""
    i = Icon("ficha")
    i.rect(3, 2, 20, 21, "paper")
    i.rect(5, 4, 11, 11, "tunic")                  # the portrait's backing
    i.rect(6, 6, 10, 10, "skin", outline=False, edges=False)
    i.rect(6, 5, 10, 6, "hair", outline=False, edges=False)
    i.dot(7, 8).dot(9, 8)
    for y in (5, 8, 11):
        i.cells({(x, y) for x in range(13, 19)}, "darkwood", outline=False, edges=False)
    for y in (14, 17):
        i.cells({(x, y) for x in range(5, 19)}, "darkwood", outline=False, edges=False)
    i.cells({(x, 19) for x in range(5, 14)}, "darkwood", outline=False, edges=False)
    return i


# ------------------------------------------------------------------ the last ones, in big pixels

BRICK = ((226, 146, 110), (190, 108, 76), (140, 74, 52))
MORTAR = (232, 216, 186)


def _brick_wall():
    big = {}
    for x in range(1, 12):                          # the top, seen a little from above
        big[(x, 1)] = BRICK[0]
    for x in range(0, 11):
        big[(x, 2)] = BRICK[0]
    for y in range(3, 12):
        course = (y - 3) // 3
        for x in range(0, 11):
            off = 0 if course % 2 == 0 else 2
            if (y - 3) % 3 == 2 or (x + off) % 4 == 3:
                big[(x, y)] = MORTAR
            else:
                big[(x, y)] = BRICK[0] if (y - 3) % 3 == 0 else BRICK[1]
        if y <= 10:
            big[(11, y - 1 if y > 3 else 2)] = BRICK[2]
    for y in range(2, 11):
        big[(11, y)] = BRICK[2]
    return big


def bt_wall_brick():
    """A stretch of red brick wall, its top showing (parede)."""
    return chunky("parede", _brick_wall())


def bt_wall_trowel():
    """The brick wall with a mason's trowel laid against it (parede)."""
    big = _brick_wall()
    steel = MAT["steel"]
    for (x, y) in ((5, 6), (6, 5), (6, 6), (7, 5), (7, 6), (7, 7), (6, 7), (8, 6), (5, 7), (8, 7), (6, 8), (7, 8)):
        big[(x, y)] = steel[0] if x + y < 12 else steel[1]
    for (x, y) in ((8, 4), (9, 3), (10, 2), (9, 4), (10, 3), (11, 2)):
        big[(x, y)] = MAT["wood"][1] if (x + y) % 2 else MAT["wood"][2]
    return chunky("parede_colher", big)


def bt_road_stones():
    """Stepping stones across the grass (estrada)."""
    big = {}
    for y in range(1, 12):
        for x in range(12):
            big[(x, y)] = MAT["grass"][0] if (x * 7 + y * 3) % 9 == 0 else MAT["grass"][1]
    for (x0, y0) in ((1, 8), (4, 5), (7, 3), (9, 0)):
        for (dx, dy) in ((0, 0), (1, 0), (2, 0), (0, 1), (1, 1), (2, 1)):
            if 0 <= y0 + dy <= 11:
                big[(x0 + dx, y0 + dy)] = MAT["stone"][0] if dy == 0 else MAT["stone"][1]
        if y0 + 2 <= 11:
            for dx in range(3):
                big[(x0 + dx, y0 + 2)] = MAT["stone"][2]
    return chunky("estrada", {k: v for k, v in big.items() if k[1] >= 0})


def bt_road_dirt():
    """A dirt road curving off through the grass, a few stones in it (estrada)."""
    import math
    big = {}
    for y in range(1, 12):
        c = 6 + 2.6 * math.sin((y - 1) / 10 * math.pi * 1.1)
        w = 1.2 + (y - 1) * 0.22
        for x in range(12):
            if abs(x - c) <= w:
                big[(x, y)] = MAT["earth"][0] if abs(x - c) < w - 0.8 else MAT["earth"][2]
            else:
                big[(x, y)] = MAT["grass"][0] if (x * 7 + y * 3) % 9 == 0 else MAT["grass"][1]
    for (x, y) in ((7, 3), (6, 7), (5, 10)):
        big[(x, y)] = MAT["stone"][0]
    return chunky("estrada_terra", big)


def bt_oven_dome():
    """A clay beehive oven, round, its mouth glowing with fire (forno)."""
    T = MAT["terracotta"]
    big = {}
    for y in range(2, 11):
        for x in range(12):
            if (x - 5.5) ** 2 + ((y - 9) * 1.15) ** 2 <= 6.2 ** 2:
                big[(x, y)] = T[0] if (x + y < 9) else T[2] if x >= 9 else T[1]
    for (x, y) in ((4, 7), (5, 6), (6, 6), (7, 7), (4, 8), (5, 8), (6, 8), (7, 8), (4, 9), (5, 9), (6, 9), (7, 9), (5, 7), (6, 7)):
        big[(x, y)] = (40, 30, 26)
    for (x, y) in ((5, 9), (6, 9), (5, 8), (6, 8)):
        big[(x, y)] = MAT["orange"][1]
    big[(6, 8)] = MAT["pencil"][0]
    for x in range(0, 12):
        big[(x, 10)] = MAT["stone"][1]
        big[(x, 11)] = MAT["stone"][2]
    return chunky("forno", big)


def bt_cauldron():
    """A cauldron of stew over a fire (forno)."""
    P = {"k": MAT["charcoal"][1], "K": MAT["charcoal"][0], "d": MAT["charcoal"][2], "s": MAT["orange"][1], "S": MAT["orange"][0],
         "f": MAT["orange"][1], "y": MAT["pencil"][0], "w": MAT["wood"][1], "v": (240, 236, 226)}
    rows = ["...v....v...",
            "....v..v....",
            ".kKKKKKKKKk.",
            "kKSSSSSSSSKk",
            "kKKKKKKKKKdk",
            ".kKkkkkkkdk.",
            ".kkkkkkkkdk.",
            "..kkkkkkdk..",
            "...f.yf.f...",
            "..fyffyyf...",
            ".wwwwwwwwww.",
            "............"]
    return chunky("forno_caldeirao", _grid(rows, P))


def hand_barrow():
    """A wheelbarrow (Trabalhador)."""
    P = {"w": MAT["wood"][1], "l": MAT["wood"][0], "d": MAT["wood"][2], "k": MAT["charcoal"][1], "K": MAT["charcoal"][0], "i": MAT["iron"][1]}
    rows = ["............",
            ".llllllllll.",
            ".lwwwwwwwwd.",
            "..wwwwwwwwd.",
            "..dwwwwwwd..",
            "...dddddddll",
            "..kkk..d....",
            ".kKKKk.d....",
            ".kKiKk.d....",
            ".kKKKk......",
            "..kkk.......",
            "............"]
    return chunky("mao_carrinho", _grid(rows, P))


def hand_glove():
    """A leather work glove (Trabalhador)."""
    G = ((222, 176, 116), (190, 140, 84), (140, 98, 56))
    P = {"l": G[0], "g": G[1], "d": G[2], "c": MAT["darkwood"][1]}
    rows = ["...l.l.l....",
            "..lglglgl...",
            "..ggggggg...",
            "..gggggggd..",
            "l.gggggggd..",
            "gggggggggd..",
            ".gggggggdd..",
            "..ggggggd...",
            "..ggggggd...",
            "..cccccccc..",
            "..cccccccc..",
            "............"]
    return chunky("mao_luva", _grid(rows, P))


def bp_house():
    """A house drawn as on a blueprint: pale lines over a see-through blue (pedidos: plantas)."""
    i = Icon("notepad")
    fill = (90, 140, 210, 110)
    line = (214, 234, 255, 255)
    shape = i._mask(lambda d: d.polygon([(2, 11), (12, 2), (21, 11), (21, 21), (2, 21)], fill=255))
    for (x, y) in shape:
        i.im.putpixel((x, y), fill)
    d = ImageDraw.Draw(i.im)
    d.line([(2, 11), (12, 2), (21, 11)], fill=line)            # the roof
    d.line([(2, 11), (2, 21), (21, 21), (21, 11)], fill=line)  # the walls
    d.line([(4, 11), (19, 11)], fill=line)                     # the eaves
    d.rectangle([5, 14, 9, 18], outline=line)                  # a window
    d.line([(7, 14), (7, 18)], fill=line)
    d.rectangle([13, 14, 17, 21], outline=line)                # the door
    for x in range(1, 23, 2):                                  # a dashed ground line
        d.point((x, 23), fill=line)
    return i


LAST = [("Parede", bt_wall_brick, bt_wall_trowel), ("Estrada", bt_road_stones, bt_road_dirt), ("Forno", bt_oven_dome, bt_cauldron),
        ("Mão (Trabalhador)", hand_barrow, hand_glove)]


def bp_house_iso():
    """A house as on a blueprint, seen from above at three quarters: its gable end to the left,
    its long wall to the right, the roof over them, each face a see-through blue with pale lines
    on every edge, a window and a door (pedidos: plantas)."""
    i = Icon("notepad")
    A, B, C = (3, 17), (11, 21), (20, 16)
    A2, B2, C2 = (3, 10), (11, 14), (20, 9)
    R1, R2 = (7, 6), (16, 1)
    faces = [([A, B, B2, A2], 100), ([B, C, C2, B2], 70), ([A2, B2, R1], 125), ([B2, C2, R2, R1], 155)]
    for pts, alpha in faces:
        layer = Image.new("RGBA", (N, N), (0, 0, 0, 0))
        ImageDraw.Draw(layer).polygon(pts, fill=(84, 136, 206, alpha))
        i.im.alpha_composite(layer)
    line = (220, 238, 255, 255)
    d = ImageDraw.Draw(i.im)
    for a, b in ((A, B), (B, C), (A, A2), (B, B2), (C, C2), (A2, B2), (B2, C2), (A2, R1), (R1, B2), (R1, R2), (R2, C2)):
        d.line([a, b], fill=line)
    d.line([(5, 14), (8, 16), (8, 13), (5, 11), (5, 14)], fill=line)      # a window in the gable wall
    d.line([(14, 20), (14, 16), (17, 14), (17, 18)], fill=line)          # the door in the side wall
    return i


def bt_cauldron2():
    """A round iron cauldron on its legs over a log fire, stew bubbling in it, steam rising (forno)."""
    P = {"k": MAT["charcoal"][1], "K": MAT["charcoal"][0], "d": MAT["charcoal"][2], "s": (186, 112, 58), "S": (222, 150, 84),
         "f": MAT["orange"][1], "y": MAT["pencil"][0], "w": MAT["wood"][1], "W": MAT["darkwood"][1], "v": (236, 232, 224)}
    rows = ["..v...v.....",
            "...v...v....",
            "..v...v.....",
            ".KKKKKKKKKK.",
            "KkSsSSsSSskK",
            "dKKKKKKKKKKd",
            ".kKkkkkkkkd.",
            ".kkkkkkkkkd.",
            "..kdkkkkdd..",
            "..k.yfyf.d..",
            ".WwfyyfwwW..",
            "..WwwwwwW..."]
    return chunky("forno", _grid(rows, P))


# --------------------------------------------------- walls and roads as little 3D pieces, like the block

def _iso_wall(i, front_mat, top_mat, end_mat):
    F, L, R = (8, 21), (4, 19), (21, 13)
    F2, L2, R2 = (8, 9), (4, 7), (21, 1)
    B2 = (L2[0] + R2[0] - F2[0], L2[1] + R2[1] - F2[1])
    i.poly([L, F, F2, L2], end_mat)
    i.poly([F, R, R2, F2], front_mat, edges=False)
    i.poly([L2, F2, R2, B2], top_mat)
    return F, R, F2, R2


def wall_planks():
    """A stretch of plank wall, standing, seen from above at three quarters (parede)."""
    i = Icon("parede_tabuas")
    F, R, F2, R2 = _iso_wall(i, "wood", "wood", "darkwood")
    d = ImageDraw.Draw(i.im)
    for k in (1, 2, 3, 4):                          # the boards' joints, upright
        t = k / 5
        x = round(F[0] + (R[0] - F[0]) * t)
        y0 = round(F2[1] + (R2[1] - F2[1]) * t)
        y1 = round(F[1] + (R[1] - F[1]) * t)
        d.line([(x, y0 + 1), (x, y1 - 1)], fill=MAT["wood"][2] + (255,))
    return i


def wall_bricks():
    """A stretch of stone-brick wall at three quarters (parede)."""
    i = Icon("parede_pedra")
    F, R, F2, R2 = _iso_wall(i, "stone", "stone", "storm")
    d = ImageDraw.Draw(i.im)
    for k in (1, 2, 3):                             # courses, sloping with the wall
        t = k / 4
        y0 = F2[1] + (F[1] - F2[1]) * t
        y1 = R2[1] + (R[1] - R2[1]) * t
        d.line([(F[0] + 1, round(y0)), (R[0] - 1, round(y1))], fill=MAT["stone"][2] + (255,))
    return i


def wall_house():
    """A stretch of house wall at three quarters: plaster between dark beams (parede)."""
    i = Icon("parede_casa")
    F, R, F2, R2 = _iso_wall(i, "plaster", "darkwood", "darkwood")
    d = ImageDraw.Draw(i.im)
    beam = MAT["darkwood"][1] + (255,)
    for t in (0.0, 0.5, 1.0):
        x = round(F[0] + (R[0] - F[0]) * t)
        y0 = round(F2[1] + (R2[1] - F2[1]) * t)
        y1 = round(F[1] + (R[1] - F[1]) * t)
        d.line([(x, y0), (x, y1)], fill=beam)
    mid = 0.5
    d.line([(F[0], round(F2[1] + (F[1] - F2[1]) * mid)), (R[0], round(R2[1] + (R[1] - R2[1]) * mid))], fill=beam)
    return i


def _iso_slab(i, top_pts_mat, side_mat):
    top = [(1, 12), (12, 6), (23, 12), (12, 18)]
    i.poly([(1, 12), (12, 18), (12, 22), (1, 16)], side_mat)
    i.poly([(12, 18), (23, 12), (23, 16), (12, 22)], side_mat)
    i.poly(top, top_pts_mat, edges=False)
    return top


def road_cobbles():
    """A slab of ground paved with cobbles, at three quarters (estrada)."""
    i = Icon("estrada_pedras")
    top = _iso_slab(i, "stone", "earth")
    m = i._mask(lambda d: d.polygon(top, fill=255))
    for (x, y) in m:
        if (x // 2 + y) % 3 == 0:
            i.dot(x, y, MAT["stone"][2])
        elif (x // 2 + y) % 3 == 1:
            i.dot(x, y, MAT["stone"][0])
    return i


def road_path():
    """A slab of grass with a paved path across it, at three quarters (estrada)."""
    i = Icon("estrada_caminho")
    top = _iso_slab(i, "grass", "earth")
    path = [(6, 9), (9, 7.5), (18, 15), (15, 16.5)]
    i.poly(path, "stone", outline=False, edges=False)
    m = i._mask(lambda d: d.polygon(path, fill=255))
    for (x, y) in m:
        if (x + 2 * y) % 4 == 0:
            i.dot(x, y, MAT["stone"][2])
    return i


def road_wheel():
    """A cart wheel (estrada: the way carts go)."""
    i = Icon("estrada_roda")
    rim = {(x, y) for y in range(N) for x in range(N) if 8.0 ** 2 <= (x - 11.5) ** 2 + (y - 11.5) ** 2 <= 10.6 ** 2}
    i.cells(rim, "wood")
    spokes = set()
    for (dx, dy) in ((1, 0), (0, 1), (1, 1), (1, -1)):
        for t in range(-8, 9):
            spokes.add((round(11.5 + dx * t * (0.72 if dx and dy else 1)), round(11.5 + dy * t * (0.72 if dx and dy else 1))))
    i.cells({p for p in spokes if (p[0] - 11.5) ** 2 + (p[1] - 11.5) ** 2 < 8.0 ** 2}, "darkwood", outline=False, edges=False)
    i.cells({(x, y) for y in range(N) for x in range(N) if (x - 11.5) ** 2 + (y - 11.5) ** 2 <= 2.4 ** 2}, "iron")
    return i


def worker_bindle():
    """Our villager with a bundle on a stick over the shoulder (Trabalhador)."""
    i = s_villager2()
    i.name = "mao_fardo"
    i.cells(band(15, 13, 8, 1), "wood", outline=True)
    i.ellipse(17, 1, 23, 7, "sack")
    i.rect(19, 2, 20, 3, "darkwood", outline=False, edges=False)
    return i


def worker_hat():
    """Our villager in a straw hat (Trabalhador)."""
    i = s_villager2()
    i.name = "mao_chapeu"
    i.rect(2, 2, 21, 3, "gold")                    # the brim
    i.rect(7, 0, 16, 2, "gold")                    # the crown
    i.rect(7, 2, 16, 2, "red", outline=False, edges=False)
    return i


def worker_crate():
    """Our villager carrying a crate (Trabalhador)."""
    i = Icon("mao_caixa")
    i.rect(8, 20, 10, 22, "boot")
    i.rect(13, 20, 15, 22, "boot")
    i.rect(7, 12, 16, 20, "tunic")
    villager_head(i, 5, 1, 14, 10)
    i.rect(5, 12, 18, 19, "wood")                  # the crate held in front
    i.rect(5, 15, 18, 15, "darkwood", outline=False, edges=False)
    i.rect(3, 13, 5, 16, "skin")                   # hands at its sides
    i.rect(18, 13, 20, 16, "skin")
    return i


WALLS = [wall_planks, wall_bricks, wall_house]
ROADS = [road_cobbles, road_path, road_wheel]
WORKERS = [worker_bindle, worker_hat, worker_crate]


# ----------------------------------------------- after Stonehearth's own: plain pieces, little detail

def sh_wall():
    """A plain wall standing on a floor plate, at three quarters, no texture (parede)."""
    i = Icon("parede")
    i.poly([(1, 17), (12, 11), (23, 17), (12, 23)], "gold")               # the floor plate
    i.poly([(1, 17), (12, 23), (12, 24), (1, 18)], "gold")
    F, L, R = (9, 18), (6, 16.5), (19, 13)
    h = 11
    F2, L2, R2 = (F[0], F[1] - h), (L[0], L[1] - h), (R[0], R[1] - h)
    B2 = (L2[0] + R2[0] - F2[0], L2[1] + R2[1] - F2[1])
    i.poly([L, F, F2, L2], "plastershade")
    i.poly([F, R, R2, F2], "plaster")
    i.poly([L2, F2, R2, B2], "paper")
    return i


def sh_wall_stone():
    """A plain stone wall piece standing, at three quarters (parede)."""
    i = Icon("parede_pedra2")
    F, L, R = (9, 21), (4, 18.5), (20, 15.5)
    h = 12
    F2, L2, R2 = (F[0], F[1] - h), (L[0], L[1] - h), (R[0], R[1] - h)
    B2 = (L2[0] + R2[0] - F2[0], L2[1] + R2[1] - F2[1])
    i.poly([L, F, F2, L2], "storm")
    i.poly([F, R, R2, F2], "stone")
    i.poly([L2, F2, R2, B2], "stone")
    return i


def sh_road():
    """A thin slab of ground: grass along its edges, a pale road down its middle (estrada)."""
    i = Icon("estrada")
    top = [(1, 12), (12, 6.5), (23, 12), (12, 17.5)]
    i.poly([(1, 12), (12, 17.5), (12, 20), (1, 14.5)], "earth")
    i.poly([(12, 17.5), (23, 12), (23, 14.5), (12, 20)], "earth")
    i.poly(top, "grass", edges=False)
    band_ = [(5.5, 9.75), (8.5, 8.25), (19.5, 13.75), (16.5, 15.25)]
    i.poly(band_, "paper", outline=False, edges=False)
    for (x, y) in i._mask(lambda d: d.polygon(band_, fill=255)):
        if (x, y + 1) not in i._mask(lambda d: d.polygon(band_, fill=255)):
            i.dot(x, y, MAT["paper"][2])
    return i


def sh_claw_hammer():
    """A claw hammer, its handle down to the left (Trabalhador)."""
    i = Icon("hand")
    o = (3.5, 21.5)
    i.cells(tool_cells(o, lambda u, v: 0 <= u <= 19 and abs(v) <= 1.7), "wood")
    i.cells(tool_cells(o, lambda u, v: 17 <= u <= 22.5 and -2.5 <= v <= 6.5), "steel")       # the head: the face side
    claw = tool_cells(o, lambda u, v: -8.5 <= v < -2.5 and (17.5 + (-2.5 - v) * 0.45) <= u <= (21.5 - (-2.5 - v) * 0.15))
    i.cells(claw, "steel")
    return i


SH = [sh_wall, sh_wall_stone, sh_road, sh_claw_hammer]
SH_LABELS = ["parede A (sobre a base)", "parede B (pedra lisa)", "estrada", "trabalhador (martelo de unha)"]


# --------------------------------------------- closer to Stonehearth's building editor: wall and road

def sh2_wall():
    """A pale wall standing on a golden floor plate, at three quarters (parede)."""
    i = Icon("parede")
    top = [(1, 16), (11, 11), (22, 16), (12, 21)]
    i.poly([(1, 16), (12, 21), (12, 23), (1, 18)], "gold")
    i.poly([(12, 21), (22, 16), (22, 18), (12, 23)], "gold")
    i.poly(top, "gold")
    F, L, R = (9, 17.5), (7, 16.5), (16, 14)
    h = 11
    F2, L2, R2 = (F[0], F[1] - h), (L[0], L[1] - h), (R[0], R[1] - h)
    B2 = (L2[0] + R2[0] - F2[0], L2[1] + R2[1] - F2[1])
    i.poly([L, F, F2, L2], "plastershade")
    i.poly([F, R, R2, F2], "plaster")
    i.poly([L2, F2, R2, B2], "paper")
    return i


def sh2_road():
    """A thin slab of road: grass along both long edges, a pale road down its middle, earth under
    it (estrada)."""
    i = Icon("estrada")
    P0, P1, P2, P3 = (1, 12), (12, 6.5), (23, 12), (12, 17.5)
    i.poly([P0, P3, (P3[0], P3[1] + 3), (P0[0], P0[1] + 3)], "earth")
    i.poly([P3, P2, (P2[0], P2[1] + 3), (P3[0], P3[1] + 3)], "earth")
    top = i._mask(lambda d: d.polygon([P0, P1, P2, P3], fill=255))
    i.poly([P0, P1, P2, P3], "grass", edges=False)
    import math
    ux, uy = P1[0] - P0[0], P1[1] - P0[1]
    L = math.hypot(ux, uy)
    nx, ny = -uy / L, ux / L                        # across the slab
    W = abs((P3[0] - P0[0]) * nx + (P3[1] - P0[1]) * ny)
    for (x, y) in top:
        t = abs((x - P0[0]) * nx + (y - P0[1]) * ny) / W
        if 0.28 <= t <= 0.72:
            col = MAT["paper"][1] if 0.34 <= t <= 0.66 else MAT["paper"][2]
            i.dot(x, y, col)
        elif t < 0.12 or t > 0.9:
            i.dot(x, y, MAT["grass"][0] if t < 0.12 else MAT["grass"][2])
    return i


# ---------------------------------------------------------------- category rims, as Stonehearth's

RIMS = {"build": (130, 208, 242), "combat": (236, 100, 84), "nature": (146, 214, 112)}
CATEGORY = {
    # building and decoration: a pale blue rim
    **{n: "build" for n in ("house", "chair", "notepad", "parede", "estrada", "escada", "porta", "porta_saida",
                            "janela", "telhado", "bloco", "cerca", "forno", "planks")},
    # combat: red
    **{n: "combat" for n in ("sword", "espadas", "tower")},
    # gathering and the fields: green
    **{n: "nature" for n in ("harvest", "lumber", "ore", "berries", "sapling", "wheat", "farm", "zone_field", "zone_stock")},
}


def finished(name, icon):
    """The icon as the game gets it: on a canvas a pixel wider all round (so a rim fits), with its
    category's rim outside the outline when it has one, at 5 x 5 file pixels per art pixel."""
    M = N + 2
    im = Image.new("RGBA", (M, M), (0, 0, 0, 0))
    im.alpha_composite(icon.im, (1, 1))
    cat = CATEGORY.get(name)
    if cat:
        px = im.load()
        solid = {(x, y) for y in range(M) for x in range(M) if px[x, y][3] > 0}
        for y in range(M):
            for x in range(M):
                if (x, y) in solid:
                    continue
                if any((x + dx, y + dy) in solid for (dx, dy) in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                    px[x, y] = RIMS[cat] + (255,)
    return im.resize((M * SCALE, M * SCALE), Image.NEAREST)


def saw2():
    """A carpenter's saw, one piece: a broad blade up to the left with teeth notched along its
    lower edge, running into the wooden handle with its hand hole at the lower right, one
    outline round the whole (Ofícios)."""
    import math
    i = Icon("hammer")
    o = (18.5, 18.5)
    du = (-1 / math.sqrt(2), -1 / math.sqrt(2))     # along the saw, up to the left
    dv = (1 / math.sqrt(2), -1 / math.sqrt(2))      # across it: + the back, - the teeth

    def cells(inside):
        out = set()
        for y in range(N):
            for x in range(N):
                dx, dy = x - o[0], y - o[1]
                u = dx * du[0] + dy * du[1]
                v = dx * dv[0] + dy * dv[1]
                if inside(u, v):
                    out.add((x, y))
        return out

    def lower(u):
        return -(5.8 - (u - 5) * 0.16)

    def upper(u):
        return 2.6 - (u - 5) * 0.04

    blade = cells(lambda u, v: 5 <= u <= 21.5 and lower(u) <= v <= upper(u))
    teeth = cells(lambda u, v: 6.5 <= u <= 21 and lower(u) <= v <= lower(u) + 1.0 and int(u * 0.8) % 2 == 0)
    handle = cells(lambda u, v: -3 <= u <= 6.5 and -4.6 <= v <= 3.8)
    whole = (blade - teeth) | handle
    i.cells(whole, "steel")                         # one outline round blade and handle together
    L, B, D = MAT["wood"]
    for (x, y) in handle:
        col = B
        if (x + 1, y) not in whole or (x, y + 1) not in whole:
            col = D
        elif (x, y - 1) not in whole or (x - 1, y) not in whole:
            col = L
        i.dot(x, y, col)
    for (x, y) in cells(lambda u, v: 0 <= u <= 4 and -2.2 <= v <= 1.4):
        i.dot(x, y)                                 # the hand hole
    return i


# ---------------------------------------------------------------------------- the set the game uses
# File name (Sprites/uiicons/<name>.png) -> the drawing. A name that matches an interface path's
# last part (icons/flag, items/chair ...) replaces that white silhouette there; the others are
# there for the paths that ask for them by name. Earlier tries above are kept for reference.

EXPORT = {
    # the command bar
    "flag": flag, "people": s_villagers, "house": house, "chair": chair_front2, "harvest": basket2,
    "farm": zones_menu, "hammer": saw2, "sword": shield, "church": church, "book": book,
    # the counters at the top, the mood by level (greys, tinted), the health heart (greys, tinted)
    "apple": leg_chunky, "coins": coins, "pouch": pouch, "heart": s_heart,
    **{f"mood_{k}": (lambda k=k: mood_face(k)) for k in range(5)},
    # the menus and windows
    "person": s_villager2, "lumber": s_axe3, "ore": s_pickaxe2, "planks": s_planks2, "wheat": s_wheat,
    "award": s_award, "campfire": s_campfire, "notepad": bp_house_iso, "tower": s_tower,
    "hourglass": s_hourglass, "crown": w_crown, "wood": b_logs2, "arrow_rotate": c_reload,
    "berries": s_berries, "fruta": s_apple, "sapling": w_sapling, "layers": w_layers,
    "zone_field": zone_field, "zone_stock": zone_stock,
    # window controls
    "x": c_close, "mais": c_plus, "menos": c_minus, "check": c_check,
    "cima": lambda: c_arrow("cima", 0), "dir": lambda: c_arrow("dir", 1), "baixo": lambda: c_arrow("baixo", 2),
    "esq": lambda: c_arrow("esq", 3), "play": c_play, "pausa": c_pause, "lupa": c_magnifier, "olho": c_eye2,
    "lixeira": c_trash_final, "alfinete": c_pin, "cadeado": c_lock, "disquete": c_save_disk,
    "engrenagem": lambda: gear("engrenagem", "iron"), "teclado": c_keyboard2, "pergunta": c_question,
    "aviso": c_warning, "urgente": c_urgent, "sino": c_bell, "ficha": c_sheet,
    # weather and world
    "sol": w_sun, "lua": w_moon, "nuvem": w_cloud, "chuva": w_rain, "neve": w_snow2, "tempestade": w_storm,
    "raio": w_bolt, "estrela": w_star2, "presente": w_gift, "dado": w_die_flat_black, "mapa": w_map,
    "bussola": w_compass, "pincel": w_brush, "planta": w_potted, "arvore": w_tree, "folha": w_leaf3,
    "gota": w_drop3, "vela": w_candle,
    # buildings, objects and animals
    "porta": b_door, "porta_saida": b_exit2, "janela": b_window, "telhado": b_roof2, "escada": bt_ladder,
    "parede": sh2_wall, "estrada": sh2_road, "hand": sh_claw_hammer,
    "bloco": b_block, "cerca": b_fence, "espadas": b_swords2, "coelho": b_rabbit2, "galinha": b_hen2,
    "ovelha": b_sheep2, "forno": bt_cauldron2,
}
TINTED = {"heart"} | {f"mood_{k}" for k in range(5)}


def tinted(img, tint):
    px = img.load()
    for y in range(img.height):
        for x in range(img.width):
            r, g, b, a = px[x, y]
            px[x, y] = (r * tint[0] // 255, g * tint[1] // 255, b * tint[2] // 255, a)
    return img


def preview(path):
    """A contact sheet of the whole set, each with its file name; the tinted ones shown green."""
    from PIL import ImageFont
    small = ImageFont.truetype("arial.ttf", 12)
    cell, cols = 132, 10
    names = list(EXPORT)
    rows = (len(names) + cols - 1) // cols
    sheet = Image.new("RGBA", (cols * cell, rows * (cell + 16)), (74, 52, 38, 255))
    d = ImageDraw.Draw(sheet)
    for k, name in enumerate(names):
        img = finished(name, EXPORT[name]())
        if name in TINTED:
            img = tinted(img, (110, 190, 90))
        x, y = (k % cols) * cell, (k // cols) * (cell + 16)
        sheet.alpha_composite(img, (x + (cell - img.width) // 2, y + 4))
        d.text((x + cell // 2 - d.textlength(name, font=small) / 2, y + 128), name, fill=(246, 226, 180), font=small)
    sheet.save(path)


def main():
    if "--variants" in sys.argv:
        preview_variants(sys.argv[sys.argv.index("--variants") + 1])
        return
    if "--preview" in sys.argv:
        preview(sys.argv[sys.argv.index("--preview") + 1])
        return
    out = OUT
    if "--out" in sys.argv:
        out = sys.argv[sys.argv.index("--out") + 1]
    os.makedirs(out, exist_ok=True)
    for name, f in EXPORT.items():
        finished(name, f()).save(os.path.join(out, name + ".png"))
    print(f"{len(EXPORT)} icons written to {out}")


if __name__ == "__main__":
    main()
