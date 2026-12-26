"""
Arte aprovada do Horizonte 4 (adendo H4 do pacote Captures/Arte/Modelos-Astra/H4): o traje do
Druida (A2, galhada e folhas), o do Mago de fogo (C2: marfim e cobre, sem coroa, ombreiras
menores) e o dragão Rubro nas duas poses (em terra e de asas abertas).

As funções `traje_druida`, `traje_mago` e `dragao` são as do estudo (`preview_h4_magia_v2.traje(0)`,
`preview_h4_mago_c2.mago_c2()` e `preview_h4_magia.dragon(0, fly)`), portadas sem mudar nada: cada
caixa `b(cor, x, y, z, w, h, d)` é centrada em x e z (de x - w//2 a x - w//2 + w - 1) e sobe de y a
y + h - 1, a última caixa por cima das anteriores. Elas desenham no referencial do estudo: o
aldeão de pé com os pés em y 0 (o torso começa em 5, o pescoço em 14), x à direita, z à frente.
Cada caixa leva o nome do pedaço a que pertence (tronco, cabeça, cajado, manga do cajado), para
o jogo separar o traje nas partes que ele anima (`partes`).

O dragão vem na escala do estudo; o +55 % aprovado (matriz 1,55 de `modelos.json`) é aplicado uma
vez só, no desenho do jogo (`VolcanoRenderSystem.DragonScale`), não aqui.

`python Tools/voxart/confere_astra.py . <pacote> h4` confere estas funções contra os VOX do pacote.
"""
import voxlib

WOOD, IVORY, BLACK = "633827", "ffe8bc", "312929"   # do estudo (preview_lote5)


class Estudo(dict):
    """O V() do estudo: células -> cor em hex, e o pedaço de cada célula em `parte`."""

    def __init__(self):
        super().__init__()
        self.parte = {}
        self.agora = "tronco"

    def b(self, c, x, y, z, w=1, h=1, d=1):
        for a in range(x - w // 2, x - w // 2 + w):
            for t in range(z - d // 2, z - d // 2 + d):
                for u in range(y, y + h):
                    self[a, u, t] = c
                    self.parte[a, u, t] = self.agora

    def apaga(self, p):
        del self[p]
        self.parte.pop(p, None)


# ---------------------------------------------------------------------------- Druida e Mago

def _traje(j):
    """`preview_h4_magia_v2.traje(j)`, só a camada do traje (a parte 7 do pacote): j 0 é o Druida
    A2, j 3 o marfim e cobre de onde sai o Mago C2."""
    m = Estudo()
    b = m.b
    base, cloth, edge, plate, light, gem = [
        '243e35 36705a b99453 508333 96bb49 7dfac4',
        '291e24 8f2631 dc9442 55232a ffc864 ff6025',
        '171c27 323545 c47438 242430 ff9e2f ffee86',
        '532420 bd4428 f5c46a e8d8b6 fff1cc ff7726'][j].split()
    b(base, 0, 3, 0, 13, 11, 10); b(cloth, 0, 4, 5, 13, 9, 3); b(edge, 0, 4, 7, 13, 1)
    b(cloth, 0, 3, -6, 16, 13, 3); b(base, 0, 3, -8, 12, 12, 1)
    b(WOOD, 0, 8, 7, 13, 2, 2); b(edge, 0, 8, 8, 3, 2)
    for s in (-1, 1):
        b(base, s * 5, 5, 7, 2, 9); b(edge, s * 4, 5, 7, 1, 8)
        b(cloth, s * 8, 9, 1, 5, 6, 8)
        for k in range(3):
            b(edge, s * (6 - k * 2), 14 - k, 7, 3, 2, 2)
        if not j:
            m.agora = "cabeca"                       # a galhada
            for k in range(4):
                b(WOOD, s * (7 + 2 * k), 25 + k * 2, 0, 3, 3, 3); b('bd8c54', s * (7 + 2 * k), 26 + k * 2, 1, 2, 2)
            for x, y in [(9, 30), (14, 33), (16, 29)]:
                b('be905d', s * x, y - 1, 0, 2, 4, 2); b(IVORY, s * x, y + 2, 0, 2, 2, 2)
            b(WOOD, s * 14, 29, 0, 5, 2, 2)
            for k in range(4):
                m.agora = "cabeca"                   # a coroa de folhas na testa
                b(plate, s * (8 - 2 * k), 24 - k % 2, 7, 4, 3, 3); b(light, s * (8 - 2 * k), 26 - k % 2, 8, 3, 2, 2)
                m.agora = "tronco"                   # as folhas nos ombros
                b(plate, s * (6 + 2 * k), 14 - k, 2, 4, 3, 10 - k); b(light, s * (6 + 2 * k), 16 - k, 5, 3, 2, 4)
            m.agora = "cabeca"
            b('d54c30', s * 7, 24, 9, 2, 2, 2)
            m.agora = "tronco"
        else:
            for k in range(3):
                x = s * (9 + 2 * k); y = 12 + k * (2 if j == 2 else 1)
                b(base, x, y, 0, 6, 4, 12 - k)
                b(edge, x, y + 1, 0, 6, 1, 13 - k)
                b(plate, x, y + 2, 0, 6, 3, 12 - k)
                b(light if j == 2 else edge, x, y + 4, 0, 6, 1, 12 - k)
            if j == 2:
                b(base, 15 * s, 19, -1, 3, 4, 7); b(gem, 15 * s, 20, 3, 2, 2)
            if j == 3:
                for k in range(3):
                    b(edge, s * (12 + k), 18 + k, -2 - k * 2, 3, 3, 3)
            if j == 1:
                b(light, s * 12, 15, 6, 3, 2, 2)
    b(edge, 0, 11, 8, 5, 3, 2); b(gem, 0, 11, 9, 3, 3, 2)
    if j == 3:
        m.agora = "cabeca"                           # a coroa solar (o Mago C2 a tira)
        b(edge, 0, 24, 7, 18, 2, 2)
        for x in [-6, 0, 6]:
            b(edge, x, 26, 7, 3, 3, 2)
    m.agora = "cabeca"
    b(edge, 0, 24, 8, 5, 3, 2); b(gem, 0, 24, 9, 2, 2)
    m.agora = "tronco"
    if not j:
        for s in [-1, 1]:
            b(edge, 6 * s, 3, -9, 1, 12)
            for k in range(4):
                b(plate, s * (4 - k), 13 - k, -9, 2, 2)
        b(light, 0, 8, -9, 3, 3); b(edge, 0, 6, -9, 1, 2)
        b(edge, 0, 3, -9, 13, 1)
    m.agora = "manga"                                # a manga até a mão no cajado (13, 9, 7)
    b(cloth, 11, 10, 5, 5, 4, 7)
    m.agora = "cajado"
    x = 15
    b(WOOD if j != 2 else "503232", x, 0, 9, 3, 29, 3)
    b(edge, x, 24, 9, 3, 5, 3)
    for y in (1, 7, 13, 24, 27):
        b(edge, x, y, 9, 4, 1, 4)
    for s in (-1, 1):
        for k in range(3):
            b(edge if j else WOOD, x + s * (2 + k), 27 + 2 * k, 9, 2, 3, 3)
        if not j:
            b(plate, x + 5 * s, 31 + s, 9, 4, 2, 3); b(light, x + 6 * s, 33 + s, 9, 3, 1, 3)
    b(edge if j else WOOD, x, 28, 9, 5, 2, 3)
    b(gem, x, 30, 9, 5, 5, 5); b('fff5b9', x, 31, 11, 3, 3, 2)
    if j:
        b('ff7322', x + 1, 35, 9, 3, 3, 3); b(light, x + 2, 38, 9, 2, 2, 2)
    else:
        b(gem, x, 35, 9, 3, 1, 3)
    return m


def traje_druida():
    """Druida A2 (galhada e folhas): `traje(0)`."""
    return _traje(0)


def traje_mago():
    """Mago de fogo C2: o marfim e cobre (`traje(3)`), sem a coroa (`mago(2)`) e com as ombreiras
    menores (`mago_c2`)."""
    m = _traje(3)
    b = m.b
    for x, y, z in list(m):                           # mago(2): sem a coroa e sem as ombreiras de B
        if (24 <= y and abs(x) <= 10 and z >= 6) or (abs(x) >= 6 and -7 <= z <= 6 and y >= 12):
            m.apaga((x, y, z))
    cobre, marfim, vinho = 'ab572d', 'e8d8b6', '762d20'
    m.agora = "tronco"
    for s in (-1, 1):
        b(vinho, 8 * s, 11, 0, 5, 4, 10)
        b(cobre, 9 * s, 13, 0, 6, 2, 11)
        b(vinho, 9 * s, 14, 0, 6, 2, 10); b(marfim, 10 * s, 15, 0, 5, 2, 9); b(cobre, 12 * s, 15, 0, 1, 2, 9)
    for x, y, z in list(m):                           # mago_c2: as ombreiras menores
        if abs(x) >= 6 and -7 <= z <= 6 and 12 <= y <= 17:
            m.apaga((x, y, z))
    for s in (-1, 1):
        b('762d20', s * 8, 11, 0, 5, 3, 9)
        b('ab572d', s * 8, 13, 0, 5, 1, 9)
        b('e8d8b6', s * 8, 14, 0, 5, 1, 8)
        b('ab572d', s * 10, 14, 0, 1, 1, 8)
    return m


# ---------------------------------------------------------------------------- o traje no aldeão do jogo
#
# O estudo põe o traje sobre o aldeão parado (as mãos e a cabeça dentro dele, o que na prancha não
# aparece). No jogo o corpo anda, trabalha, senta e olha em volta; para nada entrar em nada, o
# tronco do traje vira o torso do ofício (desenhado no lugar do torso, com o pivô no pé do torso,
# y 5 do estudo) e perde só o que fica onde o resto do corpo passa:
#   - abaixo do torso (y < 5 do estudo): as botas sobem ao andar;
#   - mangas e ombreiras (|x| >= 7) até a altura 7 do torso: as mãos, um pouco mais afastadas do
#     corpo nesses trajes (VillagerModel.RobeHands), passam embaixo delas;
#   - o que sobressai na frente (z >= 6) abaixo da altura 4 do torso: as botas de quem senta no chão;
#   - o que passa de z 8 (a pedra do broche): as mãos na janela;
#   - em volta do pescoço (o giro da cabeça e do cabelo): altura >= 9 a até 9 do eixo (até 11,5 nas
#     costas, z <= -4), >= 11 a até 10,5, >= 12 a até 11;
#   - com barba: o peito a até 9,5 do eixo, da altura 6 para cima (a barba cobre o broche e a gola);
#   - com rabo de cavalo (o cabelo comprido vai preso nele): uma fenda nas costas (z <= -8, |x| <= 5,
#     altura >= 3);
#   - sentado na cadeira (variantes _seat): o que passa de z -3 nas costas (o encosto);
#   - na porta (variantes _door, enquanto passa): o manto só até |x| 5 (4 na altura dos polegares) e a
#     galhada até |x| 9 (10,5 do eixo), com as
#     mãos recolhidas como as de todo aldeão na porta: não atravessa os batentes mais que ele.
# O resto do encaixe fica com o jogo: confere_traje.py roda as poses do VillagerModel e conta voxel
# dentro de voxel.

ROBE_HANDS = 2   # VillagerModel.RobeHands: as mãos 2 voxels mais para fora (cada lado) nesses trajes


def torso_traje(estudo, nome, barba=False, rabo=False, sentado=False, porta=False):
    """O tronco do traje como torso do jogo (pivô no pé do torso); `sentado`: sem o que passa de
    z -3 nas costas (o encosto da cadeira), como o torso de sempre; `porta`: só até |x| 5 (a largura
    do torso de sempre com os ombros), para passar entre os batentes como qualquer aldeão."""
    m = voxlib.Model(nome)
    for (x, y, z), hx in estudo.items():
        if estudo.parte[(x, y, z)] != "tronco":
            continue
        a = y - 5
        r2 = x * x + z * z
        if a < 0:
            continue
        if abs(x) >= 7 and a <= 7:
            continue
        if z >= 6 and a <= 3:
            continue
        if z >= 9:
            continue
        if (a >= 9 and r2 <= 81) or (a >= 9 and z <= -4 and r2 <= 132.25) or (a >= 11 and r2 <= 110.25) or (a >= 12 and r2 <= 121):
            continue
        if barba and a >= 6 and r2 <= 90.25 and z >= -3:
            continue
        if rabo and z <= -8 and abs(x) <= 5 and a >= 3:
            continue
        if sentado and z <= -4:
            continue
        if porta and (abs(x) >= 6 or (abs(x) == 5 and a <= 5)):
            continue
        m.v[(x, a, z)] = cor(hx)
    m.set_pivot(0, 0, 0)
    return m


def cajado(estudo, nome):
    """O cajado como ferramenta na mão: a empunhadura (y 9 do estudo, onde a mão o segura) no pivô,
    apontando para a frente (+z), o pé 9 atrás, como a lança."""
    m = voxlib.Model(nome)
    for (x, y, z), hx in estudo.items():
        if estudo.parte[(x, y, z)] == "cajado":
            m.v[(x - 15, z - 9, y - 9)] = cor(hx)
    m.set_pivot(0, 0, 0)
    return m


def coroa(estudo, nome, cabelos=()):
    """A galhada e a coroa de folhas do Druida na cabeça (pivô no pescoço, y 14 do estudo), sem o que
    cairia dentro da cabeça ou de algum dos cabelos (`cabelos`: os modelos de cabelo do jogo)."""
    m = voxlib.Model(nome)
    for (x, y, z), hx in estudo.items():
        if estudo.parte[(x, y, z)] == "cabeca":
            p = (x, y - 14, z)
            if any(p in h.v for h in cabelos):
                continue
            m.v[p] = cor(hx)
    m.set_pivot(0, 0, 0)
    return m


def modelos_aldeao():
    """Os modelos do aldeão que este adendo acrescenta (grupo villager)."""
    import villager
    head = villager.head()
    cabelos = [head] + [villager.hair(s) for s in range(5)]
    druida, mago = traje_druida(), traje_mago()
    out = []
    for est, prof in ((druida, "druid"), (mago, "firemage")):
        for barba in (False, True):
            for rabo in (False, True):
                for jeito in ("", "_seat", "_door"):
                    nome = "torso_" + prof + ("_beard" if barba else "") + ("_tail" if rabo else "") + jeito
                    out.append(torso_traje(est, nome, barba, rabo, jeito == "_seat", jeito == "_door"))
    out.append(cajado(druida, "tool_druidstaff"))
    out.append(cajado(mago, "tool_firestaff"))
    out.append(coroa(druida, "crown_druid", cabelos))
    # Na porta: a galhada até |x| 9 e, contando que a cabeça vira, a até 10,5 do eixo (como o cabelo).
    porta = coroa(druida, "crown_druid_door", cabelos)
    porta.v = {p: c for p, c in porta.v.items() if abs(p[0]) <= 9 and p[0] ** 2 + p[2] ** 2 <= 110.25}
    out.append(porta)
    return out


# ---------------------------------------------------------------------------- dragão

def dragao(fly, j=0):
    """`preview_h4_magia.dragon(j, fly)`: j 0 é o Rubro. Em terra as asas dobradas para cima e para
    trás; de asas abertas (fly) elas saem para os lados. As asas ficam em `parte` como "asa_e" e
    "asa_d" (lado -x e +x), o resto como "corpo"."""
    sh, c, h, bel, web, rim, eye = ['542433 a03632 d65432 eca258 872534 ff8737 ffea72',
                                    '241f30 3e394b 62546a 99818a 972d32 ff5722 ffa438',
                                    '784128 bc6733 eaa54a ffda87 873845 f6bb51 92ffe0'][j].split()
    m = Estudo()
    b = m.b
    m.agora = "corpo"
    for k in range(19):
        z = 13 - k * 4; w = max(3, 26 - max(0, k - 5) * 2); y = 19 if k < 7 else 18 - min(11, k - 7)
        x = round(max(0, k - 9) ** 2 * .32)
        if k > 9:
            for t in range(5):
                q = k - 1 + t / 4
                b(c, round((q - 9) ** 2 * .32), round(18 - min(11, q - 7)), 13 - round(q * 4), max(4, w), max(3, w * 2 // 3), 3)
        b(c, x, y - w // 3, z, w, w * 2 // 3, 6); b(bel, x, y - w // 3 - 1, z, w // 2, 3, 6)
        b(h, x, y + w // 3 - 2, z, w * 2 // 3, 3, 5)
        if k % 2 == 0 and k < 17:
            b(rim, x, y + w // 3 + 1, z, 4, 6 if j == 1 else 4, 4)
    for k in range(6):
        y = 18 + k * (3 if j != 2 else 4); z = 13 + k * 3
        b(c, 0, y - 5, z, 15, 14, 9); b(bel, 0, y - 5, z + 4, 10, 9, 3)
    y += 2
    b(c, 0, y - 4, 31, 23, 15, 19); b(h, 0, y + 9, 31, 19, 3, 15)
    b(sh, 0, y - 5, 42, 16, 5, 13); b(bel, 0, y - 6, 42, 14, 2, 12)
    b(c, 0, y, 43, 18, 7, 15); b(h, 0, y + 5, 44, 16, 3, 13)
    for s in [-1, 1]:
        m.agora = "corpo"
        b(sh, 5 * s, y + 7, 48, 3, 2, 3); b(sh, 10 * s, y + 2, 38, 4, 6, 7); b(eye, 11 * s, y + 3, 39, 3, 4, 4); b(BLACK, 12 * s, y + 3, 39, 2, 4, 2)
        b(h, s * 10, y + 7, 36, 6, 4, 10); b(h, s * 10, y + 6, 41, 5, 3, 4)
        for z in [42, 47]:
            b(IVORY, s * 8, y - 2, z, 2, 3, 2)
        for k in range(5 + j):
            b(IVORY if j != 1 else rim, s * (8 + k), y + 8 + k * (1 + j % 2), 26 - k * 3, 6 - k // 2, 5 - k // 2, 5)
        for k in range(j + 1):
            b(rim, s * (12 + k * 2), y + k * 3, 27 - k * 2, 5, 5, 6)
        for z in [-10, 12]:
            b(c, s * 11, 9, z, 10, 15, 11); b(h, s * 13, 14, z, 7, 9, 9); b(sh, s * 12, 3, z + 2, 7, 9, 8); b(c, s * 12, 0, z + 4, 9, 5, 11)
            for a in [-3, 0, 3]:
                b(IVORY, s * 12 + a, 0, z + 10, 2, 3, 4)
        m.agora = "asa_d" if s > 0 else "asa_e"
        for k in range(30):
            x = 10 + (k * 2 if fly else min(k, 11)); z = 7 - k * (1 if fly else 2)
            top = 26 + min(k, 10) * 2 - max(0, k - 10)
            length = max(2, int((1 - abs(k - 12) / 22) * 32) - k % 9 - (max(0, k - 24) if fly else 0))
            for t in range(length):
                u = z - t if fly else z
                v = top + t // 5 if fly else top - t
                b(rim if t == length - 1 else (c if k % 9 == 0 else web), x * s, v, u, 3, 2, 3)
            b(sh, x * s, top, z, 5, 4, 5); b(h, x * s, top + 3, z, 4, 1, 4)
        b(IVORY, s * (30 if fly else 20), 49, -3 if fly else -13, 4, 5, 4)
    return m


# ---------------------------------------------------------------------------- fauna (Fauna/preview_h4_fauna.py)

INK, SUN, SNOW, MINT, FLAME, COAL, OAK = '292432', 'ffbf49', 'fffae6', '84ffcf', 'ff5421', '373043', 'a06036'


def fauna(n, j):
    """`preview_h4_fauna.model(n, j)` (n: 0 fadas, 1 coruja, 2 cervo-branco, 4 espírito, 5 abutre,
    6 escaravelho, 7 salamandra; j: a variante A, B, C), com os pedaços em `parte`: nas fadas
    "fada0".."fada2" (o grupo da prévia, uma fada por pedaço), na coruja e no abutre "asa_e" e
    "asa_d", no cervo-branco "perna" (as quatro canelas) e "pescoco" (pescoço, cabeça e galhada).
    O guardião (n 3) e o elemental antigo (n 8) foram rejeitados e não estão aqui."""
    import voxlib as V
    import estudos_fauna as E
    m = Estudo()
    b = m.b
    S = (-1, 1)
    a, c, d = [('774533', 'ba7844', 'f0d29c'), ('39445a', '7d91aa', 'e8eef4'), ('613731', '9f5130', 'eaa950')][j]
    if n == 0:
        c = [MINT, 'ffd44a', 'a2bbff'][j]
        for k, (x, y, z) in enumerate([(0, 0, 0), (10, 6, -2), (-9, 4, 2)]):
            m.agora = "fada%d" % k
            b(c, x, y, z, 4, 4, 4); b(SNOW, x, y + 1, z + 2, 2, 2)
            for s in S:
                b(c, x + 3 * s, y + 3, z, 2, 2 + j, 2); b(SNOW, x + 4 * s, y + 4 + j, z, 2, 2, 2)
                b(c, x + s * 2, y - 3, z + j)
                if j == 2:
                    b(c, x + s * 3, y, z, 2, 2)
    elif n == 1:
        b(c, 0, 2, 0, 11, 10, 9); b(d, 0, 3, 4, 7, 8, 2); b(a, 0, 10, 0, 15, 9, 11)
        for s in S:
            b(SUN, 3 * s, 0, 2, 3, 2, 5)
            m.agora = "asa_d" if s > 0 else "asa_e"
            b(a, 6 * s, 3, -1, 3, 8, 8)
            m.agora = "corpo"
            b(d, s * 4, 11, 5, 7, 7, 2); b(SUN if j != 1 else '7edcdc', s * 4, 12, 6, 5, 5, 2); b(INK, s * 4, 13, 7, 3, 4); b(SNOW, s * 4 + 1, 16, 7)
            if j != 1:
                b(a, s * 6, 18, 0, 3, 2 + j, 6)
            for y in (5, 8):
                b(c, 2 * s, y, 5, 2, 1)
            if j == 2:
                b(c, 4 * s, 17, 6, 7, 2, 2)
        b(SUN, 0, 11, 7, 2, 3, 2)
    elif n in (2, 4):
        animal = E.forest_deer('a', 'cervo') if n == 2 or j == 0 else (E.bear_study('a') if j == 1 else E.wolf_study('a'))
        for pt, k in animal.v.items():
            if n == 2:
                q = {70: 'f5f2e5', 25: ['cdbda5', 'a2b9cc', 'b4cabb'][j], 33: ['d3b888', 'a0c6d6', '75b5a3'][j], 31: SNOW, 79: 'ffffff'}.get(k, k)
            else:
                r = int(V.COLORS[k][:2], 16)
                q = SNOW if k in (76, 116) else ['154b48', '287351', '5ca451', '98d979', MINT][min(4, r // 52)]
            m[pt] = q
            m.parte[pt] = "corpo"
            if n == 2 and pt[1] <= 7:
                m.parte[pt] = "perna"
            elif n == 2 and pt[1] >= 10 and pt[2] >= 11:
                m.parte[pt] = "pescoco"
        if n == 4:
            for s in S:
                for t in range(7):
                    b([MINT, 'b4e456', SNOW][t % 3], s * (10 + t % 3 * 3), 7 + t * 4, 10 - 4 * t, 2, 2, 2)
            top = {}
            for x, y, z in animal.v:
                top[x, z] = max(y, top.get((x, z), 0))
            for (x, z), y in top.items():
                if (x + z * 3) % 11 == 0 and z < 5 and y > 7:
                    b("207957", x, y, z, 4, 3, 4); b("a5df54" if x % 2 else MINT, x, y + 2, z, 3, 2, 3)
    elif n == 5:
        b(a, 0, 5, 0, 14, 12, 15); b(d, 0, 14, 4, 15, 4, 12); b("b76148" if j != 1 else d, 0, 16, 8, 6, 7, 6); b("b76148" if j != 1 else d, 0, 19, 12, 8, 7, 9); b(INK, 0, 8, -10, 11, 5, 9)
        b(INK, 0, 20, 17, 6, 4, 5); b(SUN, 0, 18, 20, 5, 5, 3); b(OAK, 0, 17, 20, 4, 2, 2)
        for s in S:
            b(SUN, s * 4, 0, 2, 3, 6, 3); b(OAK, s * 4, 0, 5, 4, 2, 6)
            m.agora = "asa_d" if s > 0 else "asa_e"
            b(INK, s * 7, 6, -3, 4, 10, 17); b(c, s * 7, 10, -1, 5, 6, 13)
            m.agora = "corpo"
            b(INK, s * 4, 22, 14, 2, 2, 2)
            if j == 2:
                b(a, s * 3, 25, 10, 4, 3, 8)
    elif n == 6:
        c = ['49385d', '264557', '4d2936'][j]; d = ['b088df', '64d3da', 'ff7937'][j]
        b(INK, 0, 3, 0, 16, 6, 22); b(c, 0, 8, -2, 14, 4, 16); b(INK, 0, 4, 11, 11, 6, 6)
        for s in S:
            for z in (-7, 0, 7):
                b(INK, 9 * s, 3, z, 5, 3, 3); b(COAL, 11 * s, 0, z, 2, 5, 3)
            b(c, 4 * s, 10, -3, 7, 3, 13); b(d, s * 6, 12, -4, 2, 1, 7)
            b(d, 3 * s, 7, 14, 2, 1, 1)
            if j == 1:
                b(INK, 5 * s, 6, 16, 2, 3, 6)
        b(INK, 0, 11, -3, 1, 2, 14)
        if j != 1:
            b(INK, 0, 8, 14, 3, 6 + j, 3); b(c, 0, 12 + j, 13, 3, 3, 4)
    elif n == 7:
        c = [COAL, 'a13025', '242031'][j]; d = [FLAME, SUN, 'ff8e24'][j]
        b(c, 0, 3, 0, 12, 7, 19); b(c, 0, 4, 12, 16, 7, 11); b(d, 0, 4, 15, 14, 2, 6)
        for t in range(8):
            b(c, t * t // 8, 3, -9 - 2 * t, 9 - t, 6 - t // 2, 4); b(d, t * t // 8, 8 - t // 2, -9 - 2 * t, 3, 1, 3)
        for s in S:
            for z in [-6, 6]:
                b(c, 7 * s, 1, z, 6, 5, 4); b(d, 9 * s, 0, z + 1, 5, 2, 5)
            b(SUN, 6 * s, 9, 14, 3, 4, 3); b(INK, 6 * s, 10, 15, 1, 3)
            for t in range(4):
                b(d, s * 4, 9, 6 - t * 4, 3, 1 + j, 2)
            if j == 2:
                for t in range(3):
                    b(FLAME, s * (8 + t), 6 + t, 10 - t * 2, 3, 4, 3)
    return m


# Os modelos de fauna que o pacote aprovou: (n, j) de `fauna` -> nome no jogo.
FAUNA = {(0, 0): "fairy_a", (0, 1): "fairy_b", (0, 2): "fairy_c",
         (1, 0): "owl_a", (1, 1): "owl_b", (1, 2): "owl_c",
         (2, 2): "whitedeer",
         (4, 0): "spirit_deer", (4, 1): "spirit_bear", (4, 2): "spirit_wolf",
         (5, 1): "vulture", (6, 2): "beetle",
         (7, 0): "salamander_a", (7, 1): "salamander_b", (7, 2): "salamander_c"}
SPIRIT_SCALE = 1.32   # a matriz dos espíritos em modelos.json: aplicada só no jogo (ForestRenderSystem)


# ---------------------------------------------------------------------------- elemental de fogo B3

def elemental():
    """`preview_h4_salgueiro.magma()` (o elemental B3) em pedaços: "corpo" (o núcleo e as pedras do
    quadril), "cabeca", "ombro_e"/"ombro_d" (as pedras dos ombros com o braço) e "punho_e"/"punho_d".
    As labaredas, a coluna de fogo da base e as fagulhas ficam em "fogo": o jogo as faz com
    partículas em cubinhos (fogo não entra no modelo)."""
    m = Estudo()
    b = m.b
    rock, lit, rim, red, fire, amber, core = '241e30 47384a 684a4d c72d19 ff6017 ffa623 fff5a4'.split()

    def stone(x, y, z, w):
        b(rock, x, y, z, w, w - 1, w); b(lit, x, y + w - 2, z, w - 1, 3, w - 1)
        b(rim, x, y + w, z, w - 3, 1, w - 3)
        b(red, x, y + 1, z + w // 2, 2, w - 3); b(fire, x, y + 2, z + w // 2, 1, w // 2)

    def flare(x, y, z, w, h, d):
        antes = m.agora
        m.agora = "fogo"
        for i in range(h):
            r = max(1, round(w * (1 - i / h))); u = x + round(d * (i / h) ** 2)
            b(fire if i > h // 2 else red, u, y + i, z, r, 1, r)
            if r > 2:
                b(amber, u, y + i, z + r // 2, r - 2, 1, 2)
            if r > 5:
                b(core, u, y + i, z + r // 2 + 1, r - 5, 1, 2)
        m.agora = antes

    m.agora = "fogo"
    for k in range(4):
        w = 3 + k * 2; b(fire, k - 2, 3 * k, 0, w, 4, w); b(amber, k - 2, 3 * k, w // 2, 3, 3)
    for s in [-1, 1]:
        lado = "_d" if s > 0 else "_e"
        m.agora = "corpo"
        stone(6 * s, 9, 1, 6)
        m.agora = "ombro" + lado
        stone(s * 14, 23, 0, 10)
        m.agora = "punho" + lado
        stone(20 * s, 11, 5, 8)
        m.agora = "ombro" + lado
        flare(s * 14, 33, 0, 7, 10, s * 3)
        m.agora = "punho" + lado
        for k in range(3):
            b(rock, (18 + k * 2) * s, 9, 9, 2, 5, 3); b(rim, (18 + k * 2) * s, 13, 9, 2, 1, 3)
        m.agora = "ombro" + lado
        b(rock, 8 * s, 17, 2, 5, 10, 9); b(lit, 7 * s, 24, 4, 6, 4, 7)
        m.agora = "fogo"
        b(fire, s * 6, 18, 7, 2, 7, 2)
        m.agora = "corpo"
        flare(s * 5, 30, 1, 6, 13, s * 4)
        stone(12 * s, 5, 0, 4)
    m.agora = "corpo"
    b(red, 0, 14, 4, 9, 13, 8); b(amber, 0, 16, 8, 8, 10, 3); b(core, 0, 18, 10, 6, 6, 3)
    for y in [16, 24]:
        b(core, 0, y, 10, 3, 2, 2)
    m.agora = "cabeca"
    b(rock, 0, 29, 2, 14, 9, 11); b(lit, 0, 36, 2, 12, 3, 10)
    for s in [-1, 1]:
        b(fire, s * 4, 32, 8, 5, 3, 2); b(core, s * 4, 33, 9, 3, 2)
        b(lit, s * 5, 35, 8, 5, 2, 3)
    flare(0, 38, 2, 10, 14, 3)
    m.agora = "fogo"
    for x, y, z in [(9, 46, 2), (-19, 39, 1), (22, 26, 5), (-12, 42, 6), (4, 6, 6), (-7, 2, 3)]:
        b(amber, x, y, z, 2, 2, 2)
    return m


# ---------------------------------------------------------------------------- paleta

def _rgb(hex_):
    return tuple(int(hex_[k:k + 2], 16) for k in (0, 2, 4))


_COR = {}


def cor(hex_):
    """O índice da paleta do jogo para uma cor do estudo (em hex, ou já um índice da paleta): a
    própria cor quando ela está na paleta (as do adendo no fim de `voxlib.FIXED`, H4_<hex>), senão
    a vizinha mais perto, a até 9 em cada canal."""
    if isinstance(hex_, int):
        return hex_
    h = hex_.upper()
    if h not in _COR:
        alvo = _rgb(h)
        melhor = min((max(abs(a - b) for a, b in zip(alvo, _rgb(c))), i)
                     for i, c in voxlib.COLORS.items() if 16 <= i < voxlib.PIVOT)
        assert melhor[0] <= 9, f"{h}: sem cor perto na paleta ({melhor})"
        _COR[h] = melhor[1]
    return _COR[h]


def para_modelo(estudo, nome, pivo=(0, 0, 0), so=None, sem=()):
    """Um `voxlib.Model` com as células do estudo (as do pedaço `so`, ou todas menos `sem`),
    deslocadas para o pivô dado (pivo passa a ser a origem)."""
    m = voxlib.Model(nome)
    px, py, pz = pivo
    for p, hx in estudo.items():
        parte = estudo.parte.get(p)
        if so is not None and parte not in so:
            continue
        if parte in sem:
            continue
        m.v[(p[0] - px, p[1] - py, p[2] - pz)] = cor(hx)
    m.set_pivot(0, 0, 0)
    return m


# ---------------------------------------------------------------------------- grande guardião B8 (Guardiao-B8)

GUARDIAN_SCALE = 1.32   # a matriz do B8 em modelos.json: aplicada só no jogo, uma vez


def guardiao():
    """`preview_h4_guardiao8.ancient(2)` (B8, casca espessa), sem mudança, com os pedaços em
    `parte`: "braco_e"/"braco_d" (os braços grossos da frente, da junta do ombro às mãos de raiz),
    "perna_e"/"perna_d" (as pernas de trás com os dedos de raiz), "cabeca" (o rosto e a barba de
    raiz) e "corpo" (o resto: tronco, galhos, copa, musgo)."""
    from math import sin, cos, pi
    j, style = 0, 2
    m = Estudo()
    b = m.b
    dark, mid, lit, bone, fern, leaf, tip, eye = '32201c 64402b 946039 c69253 193e31 437134 98b745 cdffe1'.split()

    def limb(p, q, w, e, col=mid, edge=lit):
        l = max(abs(a - c) for a, c in zip(p, q))
        for k in range(l + 1):
            t = k / l; x, y, z = [round(a + (c - a) * t) for a, c in zip(p, q)]
            r = round(w + (e - w) * t)
            b(col, x, y, z, r, r, r)
            if r >= 3:
                b(edge, x, y + r - 1, z, r - 2, 1, r - 2)
            if r >= 6:
                b(edge, x - r // 4, y + 1, z + (r - 1) // 2, 2, r - 2)

    def leaves(x, y, z, w):
        b(fern, x, y, z, w, 4, w - 4); b(leaf, x - 1, y + 2, z, w + 2, 4, w - 3); b(tip, x - 2, y + 5, z, w - 4, 2, w - 6)
        b(leaf, x + w // 2, y + 1, z + 2, 7, 4, 6)

    width = [31, 36, 32][j]
    m.agora = "corpo"
    limb((0, 16, -18), (0, 21, 7), 17, 19, dark, mid)
    limb((0, 28, -16), (0, 29, 5), 12, 12)
    for s in [-1, 1]:
        lado = "_d" if s > 0 else "_e"
        m.agora = "corpo"
        limb((s * 6, 22, -9), (s * 13, 12, -22), 14, 11)
        m.agora = "perna" + lado
        limb((s * 13, 15, -22), (s * 19, 0, -16), 10, 10, dark, mid)
        for k in [-1, 0, 1]:
            limb((19 * s, 3, -16), ((24 + 4 * k) * s, 0, -24 + k * 10), 6, 1)
        m.agora = "corpo"
        limb((s * 8, 26, 9), (s * 21, 28, 5), 19, 14)
        limb((s * 18, 29, 8), (s * width, 18, 9), 13, 11, dark, mid)
        barkcol = "aa7540"
        fat = style == 2
        m.agora = "braco" + lado
        limb((s * 31, 19, 10), (s * 28, 4, 27), 13 if fat else 8, 10, dark, mid)
        for k in range(5):
            for n in range(21):
                t = n / 20; ang = 2 * pi * k / 5 + t * 1.8
                r = (6 + 3 * sin(pi * t)) if fat else 5
                x = round(31 - 3 * t + r * cos(ang)); y = round(19 - 15 * t + 3 * sin(ang)); z = round(10 + 18 * t + 3 * sin(ang))
                size = (8 if fat else 5) if n < 15 else 5
                b([mid, dark, mid, lit, mid][k], s * x, y, z, size, size, size)
                b(lit if k % 2 else barkcol, s * x, y + size - 1, z, 3, 2, 3)
        for k in [-1, 0, 1]:
            p = (s * (28 + k * 4), 6, 27); q = (s * (28 + k * 6), 3, 34 - abs(k) * 2); r = (s * (27 + k * 8), 0, 41 - abs(k) * 3)
            limb(p, q, 6, 5, mid, lit); limb(q, r, 5, 3, dark, mid)
            limb((r[0], 2, r[2] - 1), (r[0] - s, 0, r[2] + 3), 3, 1, lit, bone)
        limb((s * 24, 7, 25), (s * 18, 2, 31), 5, 3); limb((s * 18, 2, 31), (s * 17, 0, 35), 3, 1, lit, bone)
        if fat:
            for k in range(3):
                limb((s * (35 + k), 13 + k * 3, 21 - 3 * k), (s * (42 + k), 19 + k * 4, 14 - 3 * k), 5, 1, mid, bone)
        m.agora = "corpo"
        limb((s * width, 17, 11), (s * (width + 9), 34, 3), 7, 1)
        limb((s * (width + 3), 23, 9), (s * (width + 12), 26, 9), 4, 1)
        for k in range(4):
            limb((s * (4 + k * 3), 27, 18 - k * 2), (s * (15 + k * 4), 44 + k % 2 * 5, -7 - k * 3), 8, 2, mid if k % 2 else lit, lit)
        limb((s * 9, 36, 0), (s * 23, 48, -17), 8, 4)
        limb((s * 23, 48, -17), (s * 34, 54, -24), 4, 2)
        limb((s * 23, 48, -17), (s * 22, 58, -20), 4, 1)
        leaves(s * 33, 54, -24, 14 if j != 1 else 10)
        if j != 1:
            leaves(s * 22, 57, -20, 12)
        if j == 2:
            leaves(s * 17, 42, 4, 15); leaves(s * 29, 29, 11, 11)
        limb((s * 7, 30, -13), (s * 12, 53, -26), 9, 2)
        limb((s * 10, 43, -21), (s * 18, 56, -31), 4, 1)
        if j == 2:
            leaves(s * 11, 54, -28, 17)
        limb((s * 8, 21, -17), (s * 20, 29, -37), 8, 1)
        limb((s * 14, 17, -20), (s * 24, 7, -37), 6, 1, dark, fern)
    for x, h, z in [(-11, 57, -9), (-5, 51, 3), (1, 64, -8), (7, 54, -4), (12, 61, -13)]:
        limb((x, 32, 9), (x * 2, h, z), 7, 1, mid if x % 2 else lit, bone)
        limb((x, 33, 11), (x * 2 + 3, h - 6, z + 4), 4, 1, lit, bone)
    limb((0, 37, 3), (3, 61, -12), 9, 1)
    limb((0, 40, 2), (-8, 57, -5), 6, 1, lit, bone)
    if j == 2:
        leaves(0, 60, -12, 16)
    sap = '57edbd'; black = '20171a'; gold = 'efbc71'

    def moss(x, y, z, w):
        b(fern, x, y, z, w, 3, w - 2); b(leaf, x - 1, y + 2, z, w - 1, 2, w - 2); b(tip, x - 1, y + 4, z, w - 4, 1, w - 4)
        for k in range(-2, 3):
            h = 2 + (k * 7 + x) % 5
            b(leaf if k % 2 else fern, x + k * 2, y - h + 2, z + w // 2 - 1, 2, h + 1, 2)

    def fungus(x, y, z):
        b('ffcb81', x, y, z, 5, 1, 4); b('c85922', x, y + 1, z, 5, 1, 4); b('f39638', x, y + 2, z - 1, 3, 1, 3)

    m.agora = "cabeca"
    b(dark, 0, 22, 23, 21, 16, 17)
    b(black, 0, 25, 32, 19, 9, 3)
    for s in [-1, 1]:
        lado = "_d" if s > 0 else "_e"
        m.agora = "cabeca"
        for k in range(3):
            limb((s * (8 + 4 * k), 24, 17 - k), (s * (18 + 4 * k), 38 - k, 7), 6, 3, mid, lit)
            limb((s * (8 + 4 * k), 24, 20 - k), (s * (18 + 4 * k), 38 - k, 10), 2, 1, lit, bone)
        m.agora = "braco" + lado
        for k in range(16):
            x = round(32 + 5 * sin(k / 4)); b(fern, s * x, 21 - k, 16 + k, 3, 3, 3); b(leaf, s * x, 23 - k, 17 + k, 2, 2, 2)
        m.agora = "cabeca"
        limb((s * 12, 26, 16), (s * 16, 17, 14), 2, 1, fern, leaf)
        limb((s * 16, 17, 14), (s * 20, 26, 12), 2, 1, fern, leaf)
        m.agora = "corpo"
        moss(s * 20, 39, 9, 13); moss(s * 30, 25, 14, 10)
        moss(s * 10, 45, -4, 11)
        m.agora = "cabeca"
        limb((s * 7, 30, 28), (s * 14, 38, 30), 6, 4, lit, bone)
        limb((s * 14, 38, 30), (s * 16, 47, 31), 4, 1, bone, gold)
        limb((s * 9, 27, 31), (s * 4, 18, 34), 4, 1, lit, bone)
        limb((s * 10, 28, 29), (s * 10, 21, 32), 3, 1, mid, lit)
        limb((s * 9, 32, 23), (s * 4, 41, 15), 8, 4, mid, lit)
        limb((s * 2, 31, 34), (s * 11, 36, 29), 4, 4, lit, bone)
        limb((s * 2, 30, 34), (s * 9, 33, 33), 2, 2, bone, gold)
        b('1a6651', s * 5, 26, 34, 6, 4, 2); b(sap, s * 5, 27, 35, 5, 3, 2); b('f1fff0', s * 5, 28, 36, 3, 2)
        limb((s * 2, 24, 35), (s * 8, 26, 34), 2, 2, mid, lit)
        limb((s * 3, 26, 35), (s * 2, 17, 35), 2, 1, lit, bone)
        limb((s * 3, 32, 32), (s * 7, 44, 23), 4, 1, mid, bone)
        limb((s * 6, 42, 23), (s * 10, 46, 21), 2, 1, lit, bone)
        m.agora = "corpo"
        limb((s * 18, 48, -14), (s * 31, 58 + s * 3, -9), 3, 1, lit, bone)
        limb((s * 26, 54, -11), (s * 26, 61, -13), 2, 1, mid, lit)
        for k in range(4):
            m.agora = "cabeca"
            limb((s * (4 + k * 2), 15 + k, 19 - k), (s * (12 + k * 2), 24 + k, 15 - k), 3, 2, mid, lit)
            m.agora = "corpo"
            limb((s * (9 + k * 2), 34, 21 - k), (s * (15 + k * 2), 44 + k % 2 * 3, 11 - k), 4, 1, mid, lit)
        m.agora = "cabeca"
        limb((10 * s, 30, 20), (12 * s, 14, 24), 3, 1, fern, leaf)
        limb((13 * s, 30, 18), (16 * s, 19, 21), 2, 1, fern, leaf)
        m.agora = "corpo"
        limb((s * 12, 37, 16), (s * 19, 42, 6), 5, 3, leaf, tip)
        limb((s * 5, 40, 18), (s * 10, 51, 9), 4, 1, lit, bone)
    m.agora = "cabeca"
    limb((0, 34, 31), (0, 15, 37), 5, 1, lit, bone)
    limb((0, 34, 33), (0, 41, 26), 6, 2, lit, bone)
    b(fern, 0, 34, 35, 4, 5, 2); b(sap, 0, 35, 36, 2, 3, 2)
    m.agora = "corpo"
    moss(-14, 40, 17, 10); moss(27, 14, 24, 8); moss(-26, 10, 28, 8)
    fungus(21, 37, 16); fungus(25, 34, 14); fungus(-33, 21, 21)
    for x, y, z, w in [(-32, 56, -22, 10), (-23, 59, -19, 11), (35, 55, -21, 12), (21, 59, -18, 10), (-14, 51, -6, 9)]:
        moss(x, y, z, w)
    for (x, y, z), c in list(m.items()):
        if c not in [mid, dark, lit] or ((x, y, z + 1) in m and (x + 1, y, z) in m and (x - 1, y, z) in m):
            continue
        h = (x * 31 + z * 59 + (y // 7) * 17) % 23
        if h in (0, 1, 5):
            m[x, y, z] = {mid: dark, dark: black, lit: mid}[c]
        elif h in (7, 10):
            m[x, y, z] = {mid: lit, dark: mid, lit: bone}[c]
    return m


# ---------------------------------------------------------------------------- os modelos do jogo

def _sem_choque(estudo, partes, pivo, angulos, eixo="z"):
    """As células de `partes` (que o jogo gira em volta de `pivo` no eixo dado, entre o menor e o
    maior dos `angulos`, em graus) que nunca se cruzam com o resto do estudo, nos dois sentidos que o
    ClipProbe olha: o centro de uma célula que gira dentro de uma do resto, ou o de uma do resto dentro
    de uma que gira. As que se cruzariam saem do pedaço que gira."""
    from math import radians, sin, cos
    angulos = list(angulos)
    passo = [a / 2 for a in range(2 * min(angulos), 2 * max(angulos) + 1)]
    resto = {p for p, q in estudo.parte.items() if q not in partes}
    gira = {p for p, q in estudo.parte.items() if q in partes}
    raio = max(sum((a - b) ** 2 for a, b in zip(p, pivo)) for p in gira) ** 0.5 + 2
    perto = [p for p in resto if sum((a - b) ** 2 for a, b in zip(p, pivo)) <= raio * raio]

    def roda(p, a):
        x, y, z = (p[0] - pivo[0], p[1] - pivo[1], p[2] - pivo[2])
        c, s = cos(radians(a)), sin(radians(a))
        r = (x * c - y * s, x * s + y * c, z) if eixo == "z" else (x, y * c - z * s, y * s + z * c)
        return tuple(int(round(v + o)) for v, o in zip(r, pivo))

    fora = set()
    for a in passo:
        for p in gira:
            if p not in fora and roda(p, a) in resto:
                fora.add(p)
        for p in perto:
            q = roda(p, -a)
            if q in gira:
                fora.add(q)
    return gira - fora


def _modelo(estudo, nome, celulas, pivo=(0, 0, 0)):
    m = voxlib.Model(nome)
    for p in celulas:
        m.v[(p[0] - pivo[0], p[1] - pivo[1], p[2] - pivo[2])] = cor(estudo[p])
    m.set_pivot(0, 0, 0)
    return m


def _de(estudo, *partes):
    return [p for p, q in estudo.parte.items() if q in partes]


# Onde o jogo prende cada pedaço que se mexe (o pivô, no referencial do estudo): VolcanoRenderSystem,
# ForestRenderSystem e WildFaunaRenderSystem usam os mesmos números.
DRAGON_WING = (11, 27, 5)        # a raiz da asa direita (a esquerda em -x), girando em z
DRAGON_FLAP = 25                 # graus da batida de asa que o jogo já usa
VULTURE_WING = (5, 15, -3)
VULTURE_FLAP = 15
DEER_LEG_TOP = 7                 # as canelas do cervo-branco giram no alto (y 7)
DEER_STEP = 28
ELEMENTAL = {"cabeca": (0, 29, 2), "ombro_d": (8, 22, 2), "ombro_e": (-8, 22, 2), "punho_d": (20, 14, 5), "punho_e": (-20, 14, 5)}
GUARDIAN = {"cabeca": (0, 24, 18), "braco_d": (31, 19, 10), "braco_e": (-31, 19, 10), "perna_d": (13, 15, -22), "perna_e": (-13, 15, -22)}


# A tinta do dragão errante: cada cor do Rubro trocada por um tom de ferro e ardósia da paleta
# (os olhos, os chifres e as pontas acesas ficam).
_ERRANTE_HEX = {"542433": "SLATE_DARK", "a03632": "SLATE", "d65432": "IRON_DARK", "eca258": "STONE_LIGHT",
                "872534": "IRON_DEEP", "312929": "CHARCOAL"}
_ERRANTE = {}


def modelos_fauna():
    """O dragão nas duas poses, a fauna aprovada, o elemental B3 e o grande guardião B8 (grupo
    fauna). Escalas do pacote (1,55 do dragão, 1,32 dos espíritos e do guardião): só no jogo."""
    out = []
    _ERRANTE.update({cor(h.upper()): voxlib.INDEX[n] for h, n in _ERRANTE_HEX.items()})
    terra, ar = dragao(False), dragao(True)
    out.append(_modelo(terra, "dragon_ground", list(terra)))
    out.append(_modelo(ar, "dragon_air", _de(ar, "corpo")))
    for lado, s in (("asa_d", 1), ("asa_e", -1)):
        piv = (DRAGON_WING[0] * s, DRAGON_WING[1], DRAGON_WING[2])
        fica = _sem_choque(ar, {lado}, piv, range(-DRAGON_FLAP, DRAGON_FLAP + 1, 5))
        out.append(_modelo(ar, "dragon_wing_" + ("r" if s > 0 else "l"), fica, piv))
    # O dragão errante dos eventos (H4-7): o mesmo Rubro nas mesmas poses, em azul-cinza.
    for m in list(out[:4]):
        w = voxlib.Model(m.name.replace("dragon_", "wanderer_"))
        w.v = {p: _ERRANTE.get(c, c) for p, c in m.v.items()}
        w.pivot = m.pivot
        out.append(w)
    for (n, j), nome in FAUNA.items():
        est = fauna(n, j)
        if n == 0:
            out.append(_modelo(est, nome, _de(est, "fada0")))
        elif n == 5:
            out.append(_modelo(est, nome, _de(est, "corpo", "tronco")))
            for lado, s in (("asa_d", 1), ("asa_e", -1)):
                piv = (VULTURE_WING[0] * s, VULTURE_WING[1], VULTURE_WING[2])
                flap = VULTURE_FLAP
                fica = _sem_choque(est, {lado}, piv, range(-flap, flap + 1, 5))
                out.append(_modelo(est, nome + "_wing_" + ("r" if s > 0 else "l"), fica, piv))
        elif n == 2:
            out.append(_modelo(est, nome, _de(est, "corpo", "pescoco")))
            pernas = _de(est, "perna")
            for frente in (False, True):
                for s in (-1, 1):
                    cel = [p for p in pernas if (p[0] > 0) == (s > 0) and (p[2] > 0) == frente]
                    xs = sorted({p[0] for p in cel}); zs = sorted({p[2] for p in cel})
                    piv = (xs[len(xs) // 2], DEER_LEG_TOP, zs[len(zs) // 2])
                    est.parte.update({p: "perna_x" for p in cel})
                    fica = _sem_choque(est, {"perna_x"}, piv, range(-DEER_STEP, DEER_STEP + 1, 4), eixo="x")
                    est.parte.update({p: "perna" for p in cel})
                    out.append(_modelo(est, nome + "_leg_" + ("f" if frente else "b") + ("r" if s > 0 else "l"), fica, piv))
        else:
            out.append(_modelo(est, nome, list(est)))
    el = elemental()
    out.append(_modelo(el, "elemental", _de(el, "corpo")))
    for parte, piv in ELEMENTAL.items():
        nome = {"cabeca": "head", "ombro_d": "shoulder_r", "ombro_e": "shoulder_l", "punho_d": "fist_r", "punho_e": "fist_l"}[parte]
        out.append(_modelo(el, "elemental_" + nome, _de(el, parte), piv))
    gu = guardiao()
    out.append(_modelo(gu, "guardian", _de(gu, "corpo", "tronco")))
    for parte, piv in GUARDIAN.items():
        nome = {"cabeca": "head", "braco_d": "arm_r", "braco_e": "arm_l", "perna_d": "leg_r", "perna_e": "leg_l"}[parte]
        out.append(_modelo(gu, "guardian_" + nome, _de(gu, parte), piv))
    return out


# ---------------------------------------------------------------------------- as formas do Druida (Druida-Bosque-A)

def forma(n, asas=False, j=0):
    """`preview_h4_formas.shape(n, j, asas)`: as formas do Druida A2 no Bosque A (j 0): n 0 lobo,
    1 urso, 2 cervo, 3 coruja (pousada, ou de asas abertas com `asas`). Os pedaços em `parte`:
    "perna" nas canelas do lobo, do urso e do cervo; "asa_e"/"asa_d" nas asas abertas da coruja."""
    import voxlib as V
    import estudos_fauna as E
    m = Estudo()
    b = m.b
    dark, fur, soft, pale, trim, glow = ['263833 535744 948260 ead5a2 729c42 83ffcb', '23314a 506489 91a6bd fff3d9 58bec5 b9ffff', '502c26 98512d cd8945 ffe4aa b84a21 ffd254'][j].split()
    if n < 3:
        src = [lambda: E.wolf_study('a'), lambda: E.bear_study('a'), lambda: E.forest_deer('a', 'cervo')][n]().v
        colors = [{131: fur, 132: dark, 127: soft, 79: pale, 38: glow}, {80: fur, 77: soft, 78: pale, 34: dark}, {70: soft, 25: fur, 33: dark, 31: glow, 79: pale}][n]
        for pos, k in src.items():
            m[pos] = colors.get(k, k)
            m.parte[pos] = "perna" if pos[1] <= FORM_LEG_TOP[n] else "corpo"
        y, z = [(18, 19), (23, 26), (29, 23)][n]
        b(dark, 0, y - 1, z, 3, 3); b(glow, 0, y - 1, z + 1, 2, 3); b(glow, 0, y, z + 1, 3)
        for s in [-1, 1]:
            if n == 0:
                b(glow, s * 3, 15, 19, 2, 1)
                for k in range(3):
                    b(trim, s * (5 + k), 14 - k, 11 - k, 2, 3, 4)
                    b(pale, s * (5 + k), 16 - k, 12 - k, 2, 1, 2)
                b(glow, s * 6, 13, 6, 1, 2, 3)
                b(trim, s * 5, 19, 13, 2, 2, 3)
            if n == 1:
                b(glow, s * 5, 20, 26, 2, 1)
                for k in range(4):
                    b(trim, s * (8 + k), 21 + k, 16 - k * 3, 4, 4, 5)
                    b(pale, s * (8 + k), 24 + k, 17 - k * 3, 3, 1, 3)
                for k in range(3):
                    b(pale, s * 12, 18 - k * 2, 8 - k * 2, 2, 2, 4)
                    b(glow, s * 12, 16 - k * 2, 8 - k * 2, 2, 2, 2)
            if n == 2:
                b(glow, s * 3, 26, 23, 1, 1)
                for k in range(3):
                    b(trim, s * (4 + k), 18 - k, 14 - k, 2, 2, 4)
                    b(pale, s * (4 + k), 20 - k, 14 - k, 2, 1, 3)
                for x, u, v in [(7, 13, 5), (7, 14, -2), (6, 13, -7)]:
                    if any((s * q, u, v) in m for q in range(1, x + 1)):
                        X = max(q for q in range(1, x + 1) if (s * q, u, v) in m)
                        b(glow, s * (X + 1), u, v, 1, 2, 2)
                if j == 0:
                    for x, u, v in [(7, 34, 17), (10, 37, 14)]:
                        b(trim, x * s, u, v, 5, 2, 3); b('adc850', x * s, u + 2, v, 3, 1, 2)
    else:
        base = fauna(1, 0)
        for pos, k in base.items():
            if asas and pos[1] < 2:
                continue
            c = {'774533': dark, 'ba7844': fur, 'f0d29c': pale, 'ffbf49': glow}.get(k, k)
            if pos[1] < 2:
                c = "ba7b32"
            m[pos] = c
            m.parte[pos] = "corpo"
        for s in [-1, 1]:
            for k in range(3):
                b(trim, s * (2 + 2 * k), 17 + k, 7 - k, 3, 2, 3)
                b(soft, s * (2 + 2 * k), 18 + k, 7 - k, 2, 1, 2)
            b(trim, s * 6, 7, 3, 3, 3, 3)
            if asas:
                m.agora = "asa_d" if s > 0 else "asa_e"
                for k in range(10):
                    u = 11 + min(k, 4) - max(0, k - 5)
                    x = s * (7 + 2 * k)
                    b(dark, x, u - 2, -2, 3, 4, 10)
                    b(fur, x, u, -1, 3, 2, 10)
                    b(trim, x, u + 1, 3, 3, 2, 3)
                    d = 14 - k // 2
                    b(soft if k % 2 else pale, x, u - 3, -4, 2, 2, d)
                    b(dark, x, u - 3, -4 - d // 2, 2, 2, 4)
                    b(glow, x, u - 3, -4 - d // 2 + 2, 2, 2, 1)
                m.agora = "tronco"
        b(glow, 0, 18, 8, 2, 3, 2); b('e3a744', 0, 11, 8, 2, 3, 2)
        b(trim, 0, 5, 6, 3, 4); b(glow, 0, 6, 7, 1, 2)
    return m


FORM_LEG_TOP = (5, 5, 7)          # lobo, urso, cervo: as canelas vão até esta altura e giram no alto dela
FORM_STEP = (30, 18, 28)          # o balanço das patas que o jogo já dá a cada bicho
FORM_NAMES = ("wolf", "bear", "deer")
DRUID_OWL_WING = (7, 11, 0)       # a raiz da asa aberta da coruja (a esquerda em -x)
DRUID_OWL_FLAP = 35


def _patas(est, nome, n):
    """As quatro canelas de uma forma, cada uma com o pivô no alto dela (no meio), sem o que entraria
    no corpo no balanço do passo."""
    out = []
    pernas = _de(est, "perna")
    for frente in (False, True):
        for s in (-1, 1):
            cel = [p for p in pernas if (p[0] > 0) == (s > 0) and (p[2] > 0) == frente]
            xs = sorted({p[0] for p in cel}); zs = sorted({p[2] for p in cel})
            piv = (xs[len(xs) // 2], FORM_LEG_TOP[n], zs[len(zs) // 2])
            est.parte.update({p: "perna_x" for p in cel})
            fica = _sem_choque(est, {"perna_x"}, piv, range(-FORM_STEP[n], FORM_STEP[n] + 1, 3), eixo="x")
            est.parte.update({p: "perna" for p in cel})
            out.append((_modelo(est, nome + "_leg_" + ("f" if frente else "b") + ("r" if s > 0 else "l"), fica, piv), piv))
    return out


def modelos_formas():
    """As formas do Druida (grupo fauna, arquivos próprios: a fauna comum não é tocada)."""
    out = []
    for n in range(3):
        est = forma(n)
        nome = "druid_" + FORM_NAMES[n]
        out.append(_modelo(est, nome, _de(est, "corpo", "tronco")))
        out += [m for m, _ in _patas(est, nome, n)]
    out.append(_modelo(forma(3), "druid_owl", list(forma(3))))
    voo = forma(3, True)
    out.append(_modelo(voo, "druid_owl_flying", _de(voo, "corpo", "tronco")))
    for lado, s in (("asa_d", 1), ("asa_e", -1)):
        piv = (DRUID_OWL_WING[0] * s, DRUID_OWL_WING[1], DRUID_OWL_WING[2])
        fica = _sem_choque(voo, {lado}, piv, range(-DRUID_OWL_FLAP, DRUID_OWL_FLAP + 1, 5))
        out.append(_modelo(voo, "druid_owl_wing_" + ("r" if s > 0 else "l"), fica, piv))
    return out
