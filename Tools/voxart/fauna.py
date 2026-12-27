"""
A fauna selvagem aprovada (lote G): cervos v3, lobos A e C, o ártico A (Neve), ursos A, B e C, coelhos com a
passada revisada, filhotes, o lobo de guarda (medalhão, coleira reforçada, peitoral), os portes do lote 14 e os
nove peixes. Copiados sem mudança de forma dos estudos do Astra (animals.py, preview_arctic.py, preview_kits.py,
preview_guard_wolf.py, preview_portes14.py, preview_rabbit_stride.py e preview_fish.py, na pasta de arte fora do
Git). Cervo, lobo e urso já estavam em estudos_fauna.py.

Cada bicho é um corpo só com juntas macias (rigs.py). `corpos()` dá os corpos; `peixes()`, os peixes, que são
modelos comuns. Os ossos são os das formas do Druida (rigs.FORMA), para as mesmas poses servirem.
"""
import estudos_fauna as E
import rigs
from things import _chip
from voxlib import Model

# ------------------------------------------------------------------------------------------------ os modelos


def artico(filhote=False):
    """O lobo ártico A (Neve) de preview_arctic.py: `arctic(0, p)`."""
    m = Model("artico")
    b = m.box
    white, shade, deep = "WHITE", "WHITE_SHADE", "SILVER_ORE"
    rear, front, high, w = (-6, 5, 10, 3) if filhote else (-10, 9, 16, 4)
    for (x, y, z), v in E.wolf_study("a", filhote).v.items():
        if rear <= z < front and y <= high:
            m.set(x, y, z, shade if 2 < y < high - 2 else white)
    for j in range(8 if filhote else 14):
        y = high - 2 - (j * 7 // 10)
        r = (2 if filhote else 3) - int(j < 2 or j >= (6 if filhote else 11)) - int(j == (7 if filhote else 13))
        for a in range(-r, r + 1):
            t = r - int(abs(a) == r and r > 1)
            b(a, y - t, rear - j, a, y + t, rear - j, white if j >= (5 if filhote else 9) else shade)
    h = 4 if filhote else 5
    chin = 7 if filhote else 13
    top = chin + (6 if filhote else 8)
    f = front + (6 if filhote else 8)
    for j in range(4):
        r = w - int(j == 3)
        b(-r, high - 6, front - 5 + j * 2, r, high + 1 + min(j, 2), front - 2 + j * 2, shade if j < 2 else white)
    for j in range(3):
        r = w - j
        b(-r, high - 6 - j, front, r, chin + 2, front + 2 + j, white)
    b(1 - h, chin, front, h - 1, top, f, white)
    b(-h, chin + 1, front, h, top - 1, f - 1, white)
    for s in (-1, 1):
        def side(x, y, z, u, v, t, c):
            b(s * x, y, z, s * u, v, t, c)
        for j in range(3):
            r = w + 1 - j
            side(w - 1, high - 4 + j, front - 4 + j * 2, r, high + j, front - 1 + j * 2, white if j != 1 else shade)
        side(h - 1, chin + 1, front + 1, h + 1, chin + 3, f - 2, white)
        side(h, chin + 3, front + 1, h, chin + 4, f - 3, shade)
        side(h - 1, chin + 2, f - 2, h, chin + 3, f, white)
        for j in range(4):
            side(h - 3 + (j + 1) // 2, top + j, front + 1, h - int(j == 0), top + j, front + 4 - j // 3, white)
        side(h, top + 4, front + 1, h, top + 4, front + 2, white)
        side(h - 2, top + 1, front + 4, h - 1, top + 2, front + 4, "FUR_LIGHT")
        side(h - 1, top + 3, front + 4, h - 1, top + 3, front + 4, shade)
        side(h - 2, chin + 3, f, h - 1, chin + 4, f, "COAL")
        m.set(s * (h - 2), chin + 4, f, white if filhote else "HONEY")
    n = f + (2 if filhote else 4)
    b(-2, chin, f, 2, chin + 2, n, white)
    b(-1, chin + 3, f, 1, chin + 3, n - 1, shade)
    b(-1, chin + 2, n, 1, chin + 3, n + 1, "COAL")
    m.set(0, chin + 1, n, "INK")
    return m


def guarda(m, nivel):
    """O equipamento do lobo de guarda de preview_guard_wolf.py sobre um lobo adulto: 1 medalhão, 2 coleira
    reforçada, 3 peitoral."""
    b = m.box
    dark, leather = "STRAP_DARK", "STRAP"
    gold, glint = "GOLD_ORE", "GOLD_ORE_LIGHT"
    if nivel == 2:
        dark, leather = "BOOT_SHADE", "LEATHER_SHADE"
    width = 3 if nivel == 1 else 4
    b(-5, 17, 6, 5, 18, 5 + width, dark)
    b(-4, 18, 6, 4, 18, 5 + width, leather)
    for s in (-1, 1):
        def side(x, y, z, u, v, t, color):
            b(s * x, y, z, s * u, v, t, color)
        for y, z, x in [(17, 6, 6), (16, 6, 6), (15, 6, 7), (14, 7, 7), (13, 7, 7), (12, 8, 7), (11, 8, 6), (10, 9, 6), (9, 10, 5)]:
            side(x - 1, y, z, x, y, z + width - 1, dark)
            side(x, y, z + 1, x, y, z + width - 1, leather)
        side(2, 9, 11, 5, 10, 12, dark)
        side(2, 10, 12, 5, 10, 12, leather)
        if nivel == 1:
            side(7, 13, 8, 7, 14, 9, "BRONZE")
            m.set(7 * s, 14, 9, glint)
        elif nivel == 2:
            side(6, 16, 6, 7, 17, 9, "IRON_DEEP")
            side(7, 16, 7, 7, 17, 8, "SILVER_ORE")
            side(7, 12, 7, 7, 15, 10, "IRON_DEEP")
            side(8, 13, 7, 8, 15, 9, "IRON_LIGHT")
            side(8, 15, 7, 8, 15, 9, "SILVER_ORE")
            m.set(8 * s, 14, 8, "IRON_DEEP")
            side(6, 10, 10, 7, 11, 12, "IRON_DEEP")
            side(7, 11, 10, 7, 11, 12, "SILVER_ORE")
            side(3, 9, 13, 4, 10, 13, "IRON_LIGHT")
        else:
            side(4, 8, -1, 5, 16, 1, dark)
            side(5, 9, 0, 5, 15, 1, leather)
            side(5, 10, 1, 5, 11, 6, dark)
            side(5, 11, 2, 5, 11, 6, "LEATHER")
            side(5, 12, -2, 5, 16, 4, "OAK_DEEP")
            side(5, 12, -1, 5, 12, 3, gold)
            side(5, 13, -1, 5, 16, 3, "COPPER_ORE_DARK")
            side(5, 14, 0, 5, 14, 2, "CREAM")
            m.set(5 * s, 15, 1, "CREAM")
            side(6, 13, 5, 6, 16, 6, dark)
            side(7, 13, 6, 7, 15, 9, "BRONZE")
            side(7, 14, 7, 7, 15, 8, gold)
            side(7, 14, 7, 7, 14, 8, dark)
    b(-2, 9, 11, 2, 10, 12, leather)
    if nivel == 1:
        b(0, 8, 12, 0, 10, 13, "BRONZE")
        b(-1, 6, 12, 1, 8, 13, gold)
        m.set(0, 7, 13, "BRONZE")
        b(-1, 8, 13, 1, 8, 13, glint)
    elif nivel == 2:
        b(-2, 8, 12, 2, 10, 13, "IRON_DEEP")
        b(-1, 8, 13, 1, 10, 13, "SILVER_ORE")
        m.set(0, 9, 13, "IRON_DEEP")
    else:
        b(-4, 16, -2, 4, 17, 4, "COPPER_ORE_DARK")
        b(-4, 17, -2, 4, 17, -2, "OAK_DEEP")
        b(-4, 16, 4, 4, 17, 5, dark)
        b(-3, 7, -1, 3, 8, 1, dark)
        b(-3, 7, 11, 3, 10, 13, dark)
        b(-2, 6, 12, 2, 10, 13, "COPPER_ORE_DARK")
        b(-1, 5, 12, 1, 6, 13, gold)
        b(-1, 8, 13, 1, 8, 13, glint)
        b(0, 7, 13, 0, 9, 13, glint)
    return m


def medalhao(m):
    """O filhote de guarda C de preview_portes14.py: coleira de couro com o medalhão."""
    for z, y in [(3, 11), (4, 10), (5, 9), (6, 8), (7, 7), (8, 6)]:
        for s in (-1, 1):
            m.box(3 * s, y - 1, z, 4 * s, y, z + 1, "STRAP_DARK")
    m.box(-3, 10, 3, 3, 11, 4, "STRAP")
    m.box(-3, 5, 8, 3, 6, 9, "STRAP")
    m.box(-1, 4, 9, 1, 6, 10, "BRONZE")
    m.set(0, 5, 11, "GOLD_ORE_LIGHT")
    return m


def filhote_coelho(style):
    """`kit` de preview_kits.py."""
    coat, shade, bib, chin, face, length = {
        "a": ("FUR_LIGHT", "FUR", "FUR_CREAM", 4, 4, 5),
        "b": ("WHITE", "STONE_LIGHT", "WHITE_SHADE", 2, 5, 4),
        "c": ("CHARCOAL", "COAL_LIGHT", "CREAM", 3, 5, 5),
    }[style]
    m = Model("filhote_" + style)
    b = m.box
    b(-2, 1, -3, 2, 4, 1, coat)
    b(-1, 2, -4, 1, 3, -4, bib)
    b(-2, 1, 1, 2, chin + 1, face - 2, bib)
    for s in (-1, 1):
        b(2 * s, 1, -2, 3 * s, 3, 0, coat)
        b(2 * s, 0, -2, 3 * s, 0, 1, shade)
        b(2 * s, 0, 2, 3 * s, 0, 2, bib)
        y = 2 if style == "a" else 0
        b(s, y, face - 3, 2 * s, chin, face - 2, coat)
        b(s, y, face - 2, 2 * s, y + 1, face - 1, bib)
    top = chin + 5
    b(-3, chin, face - 5, 3, top, face, coat)
    b(-2, top + 1, face - 4, 2, top + 1, face - 1, coat)
    if style == "c":
        b(0, chin + 1, face, 0, top, face, bib)
        b(-1, top, face - 3, 1, top + 1, face - 1, bib)
    for s in (-1, 1):
        b(3 * s, chin + 1, face - 3, 4 * s, chin + 2, face - 1, coat)
        b(2 * s, chin + 2, face, 2 * s, chin + 3, face, "COAL")
        if style == "c":
            m.set(2 * s, chin + 3, face, "WHITE")
        for j in range(length):
            x = 1 + int(j >= 2 and (style != "a" or s == 1))
            z = face - 2
            b(x * s, top + 1 + j, z - 1, (x + 2) * s, top + 1 + j, z, shade if j == length - 1 else coat)
            if j == 2 and x == 2:
                m.set(2 * s, top + 1 + j, z, "ROSE")
            if 0 < j < length - 1:
                m.set((x + 1) * s, top + 1 + j, z, "ROSE")
    b(-1, chin, face, 1, chin + 1, face + 1, bib)
    m.set(0, chin + 1, face + 1, "ROSE")
    return m


def _cabeca_coelho(style):
    """A cabeça e as orelhas do coelho aprovado: `hopping_rabbit(style, 0, 0, 0, 0)` do estudo, só esses pedaços,
    com o queixo em y 0 e a cabeça a partir de z -3."""
    coat, shade, bib = _COELHO[style]
    m = Model("cabeca")
    b = m.box
    top, face = 6, 3
    b(-4, 0, -3, 4, top, face, coat)
    _chip(m, -4, 4, -3, face, 0, top)
    b(-3, top + 1, -2, 3, top + 1, 2, coat)
    if style == "c":
        b(-1, 2, face, 1, top, face, bib)
        b(-1, top, -1, 1, top + 1, 2, bib)
    for s in (-1, 1):
        b(4 * s, 1, -1, 5 * s, 3, 2, coat)
        b(3 * s, 2, face, 3 * s, 3, face, "COAL")
        if style == "c":
            m.set(3 * s, 3, face, "WHITE")
    b(-2, 0, face, 2, 1, face + 1, bib)
    m.set(0, 1, face + 1, "ROSE")
    orelhas = Model("orelhas")
    for s in (-1, 1):
        for y in range(9):
            x = 1 + int(y >= 3)
            orelhas.box(x * s, y, -1, (x + 2) * s, y, 1, shade if y == 8 else coat)
            if 1 <= y <= 7:
                orelhas.set((x + 1) * s, y, 1, "ROSE")
            if y == 3:
                orelhas.set(2 * s, y, 1, "ROSE")
    return m, orelhas


_COELHO = {"a": ("FUR_LIGHT", "FUR", "FUR_CREAM"), "b": ("WHITE", "STONE_LIGHT", "WHITE_SHADE"), "c": ("CHARCOAL", "COAL_LIGHT", "CREAM")}


def coelho(style):
    """O coelho adulto de preview_rabbit_stride.py (`parts`) no começo da passada: quadril em z 0, base da cabeça em
    z 6, patas de trás com a ponta em z 5. Os pedaços da prévia, na grade; `parte` diz a que osso cada um vai."""
    coat, shade, bib = _COELHO[style]
    m = Model("coelho_" + style)
    m.parte = {}

    def poe(peca, y, z, osso):
        for (a, b, c), k in peca.v.items():
            m.v[a, b + y, c + z] = k
            m.parte[a, b + y, c + z] = osso
    corpo = Model("corpo")
    corpo.box(-2, -2, -3, 2, 2, 1, coat)
    corpo.box(-2, 3, -2, 2, 3, 0, coat)
    corpo.box(-1, 0, -6, 1, 2, -4, bib)
    for j in range(1, 7):
        chao = -2 if j < 4 else -1        # sob o queixo, uma fileira a menos: ali as mãos se recolhem no salto
        corpo.box(-2, chao, j, 2, 3 if j < 5 else 1, j, bib if style == "c" and j == 2 else coat)
        corpo.box(-2, chao, j, 2, chao, j, bib)
    poe(corpo, 3, 0, "corpo")
    cabeca, orelhas = _cabeca_coelho(style)
    for s in (-1, 1):
        pata = Model("pata")
        pata.box(3 * s, 0, 0, 5 * s, 1, 3, shade)
        pata.box(3 * s, 0, 4, 5 * s, 1, 5, bib)
        coxa = Model("coxa")
        coxa.box(3 * s, -1, -2, 5 * s, 1, 2, coat)
        coxa.box(3 * s, -2, -1, 5 * s, -1, 2, coat)
        coxa.box(3 * s, 2, -1, 4 * s, 2, 1, coat)
        poe(coxa, 4, 0, "coxa")
        poe(pata, 0, 0, "pe")
        braco = Model("braco")
        for j in range(12):
            u = j / 11
            z, y = round(4.5 * u), round(1.5 * u)
            braco.box(s, y, z - 1, 2 * s, y, z, bib if u < .45 else coat)
        mao = Model("mao")
        mao.box(s, 0, -2, 2 * s, 1, 0, bib)
        poe(braco, 2, 0, "braco")
        poe(mao, 0, 1, "mao")
    poe(cabeca, 4, 6, "cabeca")
    poe(orelhas, 10, 6, "orelhas")
    return m


PEIXES = [
    ("lambari", "011110", "011111", "SKY_DARK SILVER_ORE WHITE CORN"),
    ("acara", "01233321", "01111111", "COPPER_ORE_DARK COPPER_ORE STRAW_LIGHT FLAME_3"),
    ("peixe-dourado", "0122221", "0112221", "PUMPKIN_DARK ORANGE_FRUIT FLAME_1 CARROT"),
    ("truta", "01122222211", "01111222211", "SAGE_DARK TIN_ORE CREAM ROSE"),
    ("carpa", "01122222221", "01112222221", "WHITE WHITE WHITE_SHADE FLAME_3"),
    ("tucunare", "012233333221", "011122222221", "OAK SAGE CORN ORANGE_FRUIT"),
    ("bagre", "0111112222111", "0111122222333", "IRON_DEEP IRON_DARK WHITE_SHADE IRON"),
    ("dourado", "011122222222211", "011112222222221", "BRONZE GOLD_ORE STRAW_LIGHT TERRACOTTA_DARK"),
    ("pirarucu", "011122222222222111", "011112222222222211", "OAK_DEEP COPPER_ORE_DARK SAGE TERRACOTTA_DARK"),
]


def peixe(k):
    """`fish(k)` de preview_fish.py: de lado, a boca em +x."""
    _, heights, widths, colors = PEIXES[k]
    back, side, belly, fin = colors.split()
    m = Model(f"fish_{k}")
    b = m.box
    n = len(heights) - 1
    for x, (r, w) in enumerate(zip(map(int, heights), map(int, widths))):
        for y in range(-r, r + 1):
            t = w - int(w > 1 and abs(y) == r and r > 1)
            c = back if y == r else belly if y == -r else side
            if k == 0 and y == 0 and x < 4: c = "DENIM"
            if k == 1 and x in (2, 4) and y >= -1: c = "OAK_DEEP"
            if k == 2 and x in (3, 4) and y > 0: c = "WHITE"
            if k == 3:
                if y == 0 and x < 8: c = "ROSE"
                if y == 1 and x in (3, 5, 7): c = "OAK_DEEP"
            if k == 4:
                if (x in (2, 3, 7, 8) and y >= 0) or (x >= 9 and y >= 1): c = "FLAME_3"
                if x in (5, 6) and y >= 1 or x == 3 and y == -1: c = "COAL_LIGHT"
            if k == 5 and x in (3, 5, 7) and y >= 0: c = "OAK_DEEP"
            if k == 6 and x >= 9 and y == 0: c = "IRON_LIGHT"
            if k == 7 and y == 0 and x < 11: c = "HONEY_DARK"
            if k == 8:
                if x < 8 and y <= 1 and (x < 3 or (x + y) % 3 == 0): c = fin
                if x >= 13: c = "OAK_DEEP" if y >= 0 else "SAGE_DARK"
            b(x, y, -t, x, y, t, c)
    length = [2, 2, 4, 3, 3, 3, 3, 4, 3][k]
    for j in range(1, length + 1):
        r = min(j, 2) if k != 2 else min(j, 3)
        c = fin if k not in (3, 6) else back
        if k == 4 and j == 3: c = "WHITE"
        if k == 8 and j == 3: r = 1
        b(-j, -r, 0, -j, r, 0, c)
        if j == length and k in (0, 2, 3, 4, 7): m.v.pop((-j, 0, 0))
    a, e = [(2, 3), (2, 4), (2, 3), (4, 6), (3, 6), (3, 8), (7, 8), (6, 8), (1, 6)][k]
    for x in range(a, e + 1):
        h = int(heights[x])
        b(x, h, 0, x, h + 1 + int(x == a and k in (1, 2, 5, 6, 7)), 0, fin if k in (1, 2, 5, 8) else back)
    if k == 1: b(2, -4, 0, 4, -3, 0, fin)
    if k == 8: b(2, -2, 0, 6, -2, 0, fin)
    if k == 6: b(9, -1, -3, 12, -1, 3, belly)
    eye = n - 1 if k < 3 else n - 2
    for s in (-1, 1):
        m.set(eye, int(k >= 3 and k != 6), int(widths[eye]) * s, "COAL")
        x = max(2, eye - 3)
        z = int(widths[x]) * s if k else 0
        b(x, -1, z + s, x + int(k > 1), -1, z + s, fin if k != 3 else "SAGE_DARK")
        if k == 6:
            b(n, 0, 3 * s, n, 0, 5 * s, "CHARCOAL")
            b(n, -1, 5 * s, n, -1, 6 * s, "CHARCOAL")
            b(n - 2, -1, 6 * s, n, -1, 6 * s, "CHARCOAL")
        if k == 5: m.set(1, 0, s, "COAL")
    # Meio do comprimento no eixo: é em volta dele que o peixe vira e salta.
    meio = (n - length) // 2
    m.v = {(x - meio, y, z): c for (x, y, z), c in m.v.items()}
    m.set_pivot(0, 0, 0)
    return m


def peixes():
    return [peixe(k) for k in range(len(PEIXES))]


# ------------------------------------------------------------------------------------------------ os corpos

class Medidas:
    """Onde ficam as juntas de cada quadrúpede (voxels do modelo). `canela`: até que altura vai a perna fina;
    `cabeca`, `pescoco`: (y, z) a partir dos quais; `cauda`: z antes do qual; `boca`: (y até, z de), se abre;
    `coxa`: (y até, |x| de, |z| de); `anca`: x, y, z da frente, z de trás e alcance em z do quadril, e quanto acima
    dele a pele acompanha a perna. Os mesmos pivôs estão em BeastFrame (BeastPose.cs)."""

    def __init__(self, canela, cabeca, coxa, anca, voltas, pescoco=None, cauda=None, boca=None, pe=99):
        self.canela, self.cabeca, self.coxa, self.anca, self.voltas = canela, cabeca, coxa, anca, voltas
        self.pescoco, self.cauda, self.boca, self.pe = pescoco, cauda, boca, pe

    def fina(self, p):
        """Uma célula da perna fina (abaixo da barriga; `pe`: o alcance em z, onde o peito desce entre as patas)."""
        return p[1] <= self.canela and abs(p[2] - self.anca[2 if p[2] > 0 else 3]) <= self.pe

    def parte(self, p):
        x, y, z = p
        lado = ("f" if z > 0 else "b") + ("l" if x < 0 else "r")
        if self.fina(p):
            return lado + ("3" if y <= 1 else "2")
        if self.boca and y <= self.boca[0] and z >= self.boca[1]:
            return "jaw"
        if y >= self.cabeca[0] and z >= self.cabeca[1]:
            return "head"
        if self.cauda and z < self.cauda:
            return "tail"
        if self.pescoco and y >= self.pescoco[0] and z >= self.pescoco[1]:
            return "neck"
        if y <= self.coxa[0] and abs(x) >= self.coxa[1] and abs(z) >= self.coxa[2]:
            return lado
        return "body"

    def pesos(self, p):
        x0, alto, frente, atras, vao, sobe = self.anca
        x, y, z = p
        meio = frente if z > 0 else atras
        fina = self.fina(p)
        if not fina and (abs(z - meio) > vao or y > alto + sobe):
            return None
        lado = ("f" if z > 0 else "b") + ("l" if x < 0 else "r")
        rampa = lambda de, ate: min(1, max(0, (de - y) / (de - ate)))
        leva = rampa(alto + sobe, self.canela + 1)
        if not fina:
            leva *= min(1, abs(x) / x0)
        pe = 0.7 * min(1, self.canela / 5)
        canela, pata = rampa(self.canela + 2.5, self.canela - 1.5), rampa(1.6 + pe, 0.5)
        return {"body": 1 - leva, lado: leva * (1 - canela), lado + "2": leva * canela * (1 - pata), lado + "3": leva * canela * pata}


LOBO = Medidas(5, (11, 10), (9, 2, 5), (3, 9, 7, -7, 4, 6), 24, cauda=-11, boca=(12, 17), pe=5)
ARTICO = Medidas(5, (13, 10), (9, 2, 5), (3, 9, 7, -7, 4, 6), 24, cauda=-11, boca=(14, 17), pe=5)
LOBINHO = Medidas(2, (6, 6), (5, 1, 2), (2, 5, 3, -3, 3, 4), 14, cauda=-7, pe=1.6)
LOBINHO_NEVE = Medidas(2, (7, 6), (5, 2, 2), (2, 5, 2.5, -3.5, 2, 4), 20, cauda=-7, pe=1.6)
URSO = Medidas(5, (14, 16), (12, 4, 7), (8, 12, 12, -10, 6, 11), 40, boca=(14, 20))
POLAR = Medidas(5, (14, 19), (12, 4, 7), (7.5, 12, 14, -10, 6, 11), 40, boca=(14, 23))
URSINHO = Medidas(3, (7, 8), (6, 2, 3), (4, 6, 4.5, -4.5, 3, 5), 16)
CERVO = Medidas(7, (21, 9), (12, 2, 5), (3.5, 12, 9, -8, 4, 6), 26, pescoco=(16, 8))
CORCA = Medidas(7, (18, 7), (12, 2, 4), (2.8, 12, 7, -6, 4, 4), 24, pescoco=(14, 6))
CERVINHO = Medidas(4, (12, 5), (8, 1, 2), (2.4, 8, 3.5, -3.5, 3, 3), 14, pescoco=(9, 4))


def quadrupede(m, med, outro=None):
    """Um corpo com os ossos das formas do Druida; `outro`: o mesmo modelo noutra pelagem (a segunda tinta)."""
    cel = {p: k for p, k in m.v.items()}
    tinta = {}
    if outro is not None:
        assert set(outro.v) == set(cel), f"{m.name}: a outra pelagem não tem a mesma forma"
        tinta = outro.v
    return rigs.montar(cel, med.parte, rigs.FORMA, corte=lambda q: q == "jaw", voltas=med.voltas, tinta=tinta,
                       preso=lambda p: p[1] == 0, inicio=med.pesos)


SALTADOR = ("hip", "head", "ears", "foot", "paw", "thigh", "arm")


def saltador(m, partes, cabeca_z, voltas, outro=None):
    """O coelho: quadril, cabeça (com o peito), orelhas, patas de trás e da frente. O tronco se estica entre os dois.
    As pernas são cortadas do tronco: no salto as de trás passam por fora das mãos."""
    osso = {"corpo": "hip", "coxa": "thigh", "pe": "foot", "cabeca": "head", "orelhas": "ears", "braco": "arm", "mao": "paw"}
    grupo = {"thigh": 1, "foot": 1, "arm": 2, "paw": 2}

    def parte(p):
        return osso[partes(p)]

    def inicio(p):
        x, y, z = p
        q = partes(p)
        if q == "corpo":
            u = min(1, max(0, (z - 0.5) / (cabeca_z - 1)))
            return {"hip": 1 - u, "head": u}
        if q == "coxa":
            u = min(1, max(0, (4.5 - y) / 3))
            return {"thigh": 1 - u, "foot": u}
        if q == "braco":
            u = min(1, max(0, (4 - y) / 2.5))
            return {"arm": 1 - u, "paw": u}
        return None
    return rigs.montar(dict(m.v), parte, SALTADOR, voltas=voltas, tinta=outro.v if outro is not None else {}, inicio=inicio,
                       corte=lambda q: grupo.get(q, 0), preso=lambda p: p[1] == 0 or partes(p) in ("cabeca", "orelhas", "mao", "pe"))


def _coelhinho(style):
    m = filhote_coelho(style)
    queixo, cara, _ = {"a": (4, 4, 5), "b": (2, 5, 4), "c": (3, 5, 5)}[style]
    topo = queixo + 5

    def partes(p):
        x, y, z = p
        if y > topo and z in (cara - 3, cara - 2) and (y > topo + 1 or abs(x) >= 1):
            return "orelhas"
        if y >= queixo and z >= cara - 5 and not (y <= 4 and z <= 1 and abs(x) <= 2):
            return "cabeca"
        if y <= 1 and z >= cara - 3 and abs(x) <= 2:
            return "mao"
        if y == 0:
            return "pe"
        if z >= cara - 3 and abs(x) <= 2:
            return "braco"
        return "coxa" if abs(x) == 3 else "corpo"
    return m, partes, max(2, cara - 2)


def corpos():
    """(nome, corpo) de cada bicho. Onde a forma é a mesma, duas pelagens numa malha (a segunda é `other`)."""
    S = lambda s, k: E.forest_deer(s, k)
    for s in "abc":
        yield "stag_" + s, quadrupede(S(s, "cervo"), CERVO)
    for nome, tipo, med in (("doe", "corca", CORCA), ("fawn", "filhote", CERVINHO)):
        yield nome + "_ab", quadrupede(S("a", tipo), med, S("b", tipo))
        yield nome + "_c", quadrupede(S("c", tipo), med)
    W = E.wolf_study
    yield "wolf", quadrupede(W("a"), LOBO, W("c"))
    yield "wolf_pup", quadrupede(W("a", True), LOBINHO, W("c", True))
    yield "wolf_pup_guard", quadrupede(medalhao(W("a", True)), LOBINHO, medalhao(W("c", True)))
    yield "wolf_snow", quadrupede(artico(), ARTICO)
    yield "wolf_snow_pup", quadrupede(artico(True), LOBINHO_NEVE)
    yield "wolf_snow_pup_guard", quadrupede(medalhao(artico(True)), LOBINHO_NEVE)
    for n in (1, 2, 3):
        yield f"wolf_guard_{n}", quadrupede(guarda(W("a"), n), LOBO, guarda(W("c"), n))
        yield f"wolf_snow_guard_{n}", quadrupede(guarda(artico(), n), ARTICO)
    B = E.bear_study
    yield "bear_a", quadrupede(B("a"), URSO)
    yield "bear_b", quadrupede(B("b"), URSO)
    yield "bear_c", quadrupede(B("c"), POLAR)
    yield "bear_cub_ab", quadrupede(B("a", True), URSINHO, B("b", True))
    yield "bear_cub_c", quadrupede(B("c", True), URSINHO)
    a, b, c = coelho("a"), coelho("b"), coelho("c")
    yield "rabbit_ab", saltador(a, a.parte.get, 6, 3, b)
    yield "rabbit_c", saltador(c, c.parte.get, 6, 3)
    for s in "abc":
        m, partes, z = _coelhinho(s)
        yield "rabbit_kit_" + s, saltador(m, partes, z, 2)
