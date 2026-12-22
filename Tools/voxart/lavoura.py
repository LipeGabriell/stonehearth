"""
A lavoura aprovada no lote 7 (Captures/Arte/lote7-aprovados.png, lote7-solo.png): a terra A
(sulcos contínuos ao longo de x, nos estados seco, normal e regado) e as culturas escolhidas
sobre ela, cada uma nas quatro fases (broto, jovem, desenvolvida, para colher): trigo C, milho B,
cenoura A, nabo A, abóbora C, linho C e flor de tinta A.

`study_bed` é o gerador do estudo (`preview_lote7.bed`, no pacote Captures/Arte/Modelos-Astra)
trazido para cá só com o que a escolha usa (terra A, um bloco), com as cores do estudo
conciliadas com a paleta do jogo (HEX abaixo). Do estudo saem os modelos do jogo:

- `furrow`, `furrow_dry`, `furrow_wet`: o monte de terra de uma célula lavrada (o que fica acima
  do chão; o chão é o bloco Farmland), normal, seco e regado;
- `<cultura>_<fase>`: a planta sozinha, de pé sobre o monte (a altura do monte já está nela: o
  jogo a desenha sem levantar).

Um bloco tem 10 voxels: a célula vai de -5 a 4 em x e z, y 0 é o primeiro voxel acima do chão.
"""
from random import Random

from voxlib import Model, c

# As culturas do estudo, na ordem dele (o sorteio de cada canteiro depende dela).
KEYS = ["wheat", "carrot", "turnip", "corn", "pumpkin", "flax", "dyeflower"]
# A variante aprovada de cada uma (A, B ou C do estudo).
CHOSEN = {"wheat": "C", "corn": "B", "carrot": "A", "turnip": "A", "pumpkin": "C", "flax": "C", "dyeflower": "A"}
STAGES = ("sprout", "young", "grown", "ripe")

# As cores do estudo na paleta do jogo: as que já têm vizinha a menos de 18 (em RGB) usam a da
# paleta; as outras entraram no fim de FIXED (voxlib, "lote 7").
HEX = {
    # a terra (as escuras ficam debaixo do monte ou no fundo do sulco)
    "784e34": "WOOD_DARK", "643822": "STRAP_DARK", "8c4d2c": "STRAP", "ad6438": "CRUST_DARK",
    "915837": "LEATHER_SHADE", "bb8051": "CLAY", "d69c64": "TERRACOTTA",
    "40291f": "BOOT_SHADE", "5d3829": "WOOD_DEEP", "75452e": "WOOD_DARK",
    # os verdes das folhas, do mais escuro ao mais claro
    "285439": "PINE_DARK", "458044": "ORANGE_LEAF", "76a544": "BIRCH_LEAF_DARK", "accb55": "CROP_LEAF_LIGHT",
    # trigo C
    "c48735": "CROP_WHEAT_STEM", "f1ab40": "CROP_WHEAT", "ffda68": "CROP_WHEAT_TIP",
    # milho B
    "ffba27": "CROP_CORN", "ffe477": "GOLD_ORE_LIGHT", "e5bc58": "BUCKLE", "ffda74": "GOLD_ORE_LIGHT",
    # cenoura A
    "e56019": "CROP_CARROT_DARK", "ff8e23": "CROP_CARROT", "ffaf36": "CROP_CARROT_LIGHT",
    # nabo A
    "f7eac8": "FUR_CREAM", "ac5088": "CROP_TURNIP", "d67ba0": "CROP_TURNIP_LIGHT",
    # abóbora C
    "83ae38": "CROP_PUMPKIN_GREEN", "a9c241": "CROP_PUMPKIN_GREEN_LIGHT", "ee8520": "CROP_PUMPKIN",
    "ffb32c": "CROP_PUMPKIN_LIGHT", "704422": "STRAP_DARK", "925021": "CROP_PUMPKIN_STEM",
    # linho C
    "426fde": "CROP_FLAX", "83bbff": "CROP_FLAX_LIGHT", "d0e8ff": "CROP_FLAX_PALE", "ffcf52": "CORN",
    # flor de tinta A
    "c22a60": "CROP_DYE", "f4608f": "CROP_DYE_LIGHT",
}

GREEN = ["285439", "458044", "76a544", "accb55"]


def study_bed(key, age=3, water=1):
    """O canteiro de um bloco do estudo, terra A, como {(x, y, z): cor da paleta}, x e z 0..9 (o
    jogo anda -5): a terra de y -10 a -1 debaixo do chão, o monte acima e a cultura `key` (None:
    só a terra) na fase `age` (0 broto .. 3 para colher), na umidade `water` (0 seca, 1 normal,
    2 regada). O desenho é o do estudo, linha a linha (só os ramos da terra A e da variante
    aprovada de cada cultura ficaram)."""
    k = "ABC".index(CHOSEN[key]) if key else 0
    w = h = 1
    cells = {}

    def b(col, x, y, z, u=1, v=1, d=1, cut=False):
        for a in range(u):
            for t in range(d):
                if cut and a in (0, u - 1) and t in (0, d - 1):
                    continue
                for j in range(v):
                    cells[x + a - u // 2, y + j, z + t - d // 2] = c(HEX[col])
    soil = [["915837", "bb8051", "d69c64"], ["643822", "8c4d2c", "ad6438"], ["40291f", "5d3829", "75452e"]][water]

    def top(x, z):
        t = abs(2 * (z % 10) - 9)
        return 3 if t < 5 else 2 if t < 9 else 0      # terra A: sulcos contínuos ao longo de x
    for x in range(w * 10):
        for z in range(h * 10):
            y = top(x, z)
            b("784e34", x, -10, z, 1, 8)
            b(soil[0], x, -2, z, 1, 2)
            if y:
                b(soil[1], x, 0, z, 1, y)
                b(soil[2], x, y - 1, z)
    for a in range(w):
        for t in range(h):
            x, z = 10 * a + 5, 10 * t + 5
            if water == 0:                                # a terra seca rachada em manchas
                for q in range(3):
                    u = x + q - 2; v = z + (a + t) % 2 + q - 2
                    b(soil[0], u, top(u, v) - 1, v, 2)
    if not key:
        return cells
    for a in range(w):
        for t in range(h):
            rng = Random(a * 43 + t * 17 + KEYS.index(key) * 103 + k * 5)
            x, z = 10 * a + 5, 10 * t + 5

            def leaf(x, y, z, dx, dz, length, col, up=1, width=2):
                for s in range(length):
                    b(col if s < length - 1 else GREEN[min(3, GREEN.index(col) + 1)], x + s * dx, y + min(s, up), z + s * dz,
                      width if dz else 1, 2, width if dx else 1)

            def sprout(x, y, z):
                b(GREEN[1], x, y, z, 1, 3)
                leaf(x, y + 1, z, 1, 0, 3, GREEN[2]); leaf(x, y, z, -1, 0, 2, GREEN[1])
            if key == "wheat":                            # C: feixes inclinados
                layout = [[(u, v) for u in (-3, 0, 3) for v in (-2, 2)], [(-2, -2), (2, 1), (-2, 2), (2, -2)], [(0, 0), (-2, -1), (2, 1), (-2, 2), (2, -2)]][k]
                for dx, dz in layout:
                    u, v = x + dx, z + dz; y = top(u, v)
                    if not age:
                        b(GREEN[2], u, y, v, 1, 2 + rng.randrange(2), 2); continue
                    ht = [0, 6, 11, 14][age] + rng.randrange(-1, 2) + (k == 1) * 2 - (k == 2) * 2
                    stem = ["a9a746", "d7a137", "c48735"][k] if age == 3 else GREEN[1]
                    grain = ["ffd450", "ffc13e", "f1ab40"][k] if age == 3 else GREEN[3]
                    tip = ["fff29b", "ffe480", "ffda68"][k] if age == 3 else GREEN[2]
                    b(stem, u, y, v, 1, ht, 2)
                    s = rng.choice([-1, 1])
                    for j in range(3):
                        b(stem if age == 3 else GREEN[2], u + s * (1 + j // 2), y + 2 + j, v, 1, 2, 2)
                    if age == 1:
                        continue
                    base = y + ht - 2
                    s = 1 if dx >= 0 else -1
                    b(grain, u, base, v, 2, 3, 2); b(grain, u + s, base + 2, v, 2, 3, 2); b(tip, u + 2 * s, base + 4, v, 2, 2, 2)
            if key == "corn":                             # B: alto, duas espigas
                y = top(x, z)
                if age == 0:
                    sprout(x, y, z); continue
                ht = [0, 9, 17, 21][age] + [0, 4, 1][k] + rng.randrange(-1, 2)
                b(GREEN[1], x, y, z, 2, ht, 2)
                for q in range(2 if age == 1 else 5):
                    dx, dz = [(1, 0), (-1, 0), (0, 1), (0, -1)][(q + a + t) % 4]
                    yy = y + 2 + q * (4 if k == 1 else 3)
                    leaf(x, yy, z, dx, dz, 5, GREEN[1 + q % 2], 2 if k != 1 else 3, 3)
                if age >= 2:
                    for j in range(2 if k == 1 else 1):
                        dx, dz = [(0, 1), (1, 0)][j]
                        u, v = x + dx * 2, z + dz * 2; yy = y + ht // 2 - 2 - j * 4 + (3 if k == 2 else 0)
                        b(GREEN[2], u, yy, v, 3, 4, 3)
                        b("ffba27" if age == 3 else GREEN[3], u, yy + 2, v, 3, 5, 3, True)
                        b("ffe477" if age == 3 else GREEN[3], u, yy + 6, v, 2, 2, 2)
                    b("e5bc58", x, y + ht, z, 1, 4)
                    for j in (-1, 1):
                        b("ffda74", x + j, y + ht + 1, z, 1, 2)
            if key in ("carrot", "turnip"):               # A: em dupla
                carrot = key == "carrot"
                layout = [[(-3, 0), (2, 0)], [(0, 0)], [(-3, -2), (2, -1), (-1, 2)]][k]
                for j, (dx, dz) in enumerate(layout):
                    u, v = x + dx, z + dz; y = top(u, v)
                    if age == 0:
                        sprout(u, y, v); continue
                    size = [4, 6, 3][k]; rise = ([2, 3 if carrot else 2, 2][k] if age == 3 else 1 if age == 2 else 0)
                    if rise:
                        if carrot:
                            b("e56019", u, y - 1, v, size - 1, rise + 1, size - 1)
                            b("ff8e23", u, y + rise - 2, v, size, 2, size, size > 3); b("ffaf36", u, y + rise - 1, v, size - 1, 1, size - 1)
                        else:
                            b("f7eac8", u, y - 1, v, size + 1, rise + 1, size + 1, True)
                            b("ac5088", u, y + rise - 1, v, size + 1, 2, size + 1, True)
                            b("d67ba0", u, y + rise, v, size - 1, 1, size - 1)
                    yy = y + rise + (not carrot)
                    ht = (3 if age == 1 else 5) + rng.randrange(2)
                    b(GREEN[1], u, yy, v, 2, ht, 2)
                    for q, (sx, sz) in enumerate([(1, 0), (-1, 0), (0, 1), (0, -1)]):
                        if k == 2 and q == 3:
                            continue
                        n = [3, 4, 2][k]
                        leaf(u, yy + 1 + q % 2, v, sx, sz, n, GREEN[1 + (j + q) % 2], n, 2 if carrot else 3)
                        b(GREEN[2 if q % 2 else 1], u + sx * (n - 1), yy + n, v + sz * (n - 1), 2, ht - 2 if carrot else 2, 2)
            if key == "pumpkin":                          # C: duas por rama
                y = top(x, z)
                if not age:
                    sprout(x, y, z); continue
                for j in range(-5, 5):
                    u, v = x + j, z + (-2 if j < 0 else 2)
                    b(GREEN[0], u, top(u, v), v, 2, 1, 2)
                for j, (u, v) in enumerate([(-4, 2), (3, -3), (-3, -3), (3, 3)]):
                    b(GREEN[1], x + u, top(x + u, z + v), z + v, 3, 2, 3); b(GREEN[2], x + u, top(x + u, z + v) + 2, z + v, 3, 1, 3, True)
                if age == 1:
                    continue
                for dx, dz, sz in [[(0, 0, 7)], [(0, 0, 8)], [(-2, 0, 5), (2, 2, 4)]][k]:
                    q = sz if age == 3 else max(3, sz - 2)
                    u, v = x + dx, z + dz
                    shell = ["da5813", "d55113", "ee8520"][k] if age == 3 else "83ae38"
                    face = ["ff8b17", "ff7621", "ffb32c"][k] if age == 3 else "a9c241"
                    b(shell, u, y, v, q, q - 1, q, True)
                    b(face, u, y + 1, v, q + 1, max(1, q - 3), max(1, q - 3)); b(face, u, y + 1, v, max(1, q - 3), max(1, q - 3), q + 1)
                    b(face, u, y + q - 1, v, q - 2, 1, q - 2)
                    if q >= 6:
                        b(shell, u, y + 1, v, 1, q - 2, q + 1)
                        b(shell, u, y + 1, v, q + 1, q - 2, 1)
                        b(GREEN[2], u - 1, y + q, v, 3, 1, 2)
                    b("704422", u, y + q, v, 2, 2, 2); b("925021", u + 1, y + q + 1, v)
            if key in ("flax", "dyeflower"):              # linho C (moita azul), flor de tinta A (cachos verticais)
                flax = key == "flax"
                for j, (dx, dz) in enumerate([[(-2, -1), (2, 1), (-2, 2)], [(0, 0)], [(-3, 1), (2, -2), (2, 2)]][k]):
                    u, v = x + dx, z + dz; y = top(u, v)
                    if not age:
                        sprout(u, y, v); continue
                    ht = (4 if age == 1 else [9, 12, 8][k] + flax * 3) + rng.randrange(-2, 2)
                    b(GREEN[1], u, y, v, 1 + int(k == 1), ht, 2)
                    for s in [-1, 1]:
                        leaf(u, y + ht // 3 + (s == 1), v, s, 0, 3, GREEN[1 + (s == 1)], 2, 2 if flax else 3)
                    if age == 1:
                        continue
                    hue, glow = ([("4479dc", "83bffa"), ("4853be", "809aff"), ("426fde", "83bbff")] if flax else [("c22a60", "f4608f"), ("be2449", "ff6071"), ("a62b73", "ec559b")])[k]
                    yy = y + ht
                    if age == 2:
                        b(hue, u, yy, v, 2, 2, 2); continue
                    q = [4, 7, 4][k]
                    if k == 2 and j == 0:
                        hue, glow = glow, "d0e8ff" if flax else "ff9aac"
                    if k == 0 and not flax:
                        b(hue, u, yy, v, 3, 4, 3, True); b(glow, u, yy + 3, v, 2, 2, 2)
                    else:
                        b(hue, u, yy, v, q, 2, q, True); b(glow, u, yy + 1, v, q - 2, 2, q); b(glow, u, yy + 1, v, q, 2, q - 2)
                        b("ffcf52", u, yy + 2, v, 2 if k == 1 else 1, 2, 2)
    return cells


def _to_game(name, cells):
    """Um modelo do jogo com as células do estudo acima do chão, a célula em -5..4."""
    m = Model(name)
    m.v = {(x - 5, y, z - 5): col for (x, y, z), col in cells.items() if y >= 0}
    m.set_pivot(0, 0, 0)
    return m


FURROWS = {0: "furrow_dry", 1: "furrow", 2: "furrow_wet"}


def furrow(water=1):
    """O monte de terra de uma célula lavrada (terra A): sulcos contínuos ao longo de x, a
    crista no meio (3 de altura, 4 de largura), os ombros (2) e o sulco nas bordas em z, onde
    aparece o bloco Farmland do chão. Seca, em tons claros com rachaduras escuras; regada,
    escura. Monta com a célula vizinha ao longo de x."""
    return _to_game(FURROWS[water], study_bed(None, 0, water))


def crop(key, stage):
    """A planta de uma cultura numa fase, sozinha (sem a terra), de pé sobre o monte."""
    age = STAGES.index(stage)
    soil = study_bed(None, 0, 1)
    full = study_bed(key, age, 1)
    return _to_game(key + "_" + stage, {p: col for p, col in full.items() if soil.get(p) != col})


def models():
    return [furrow(w) for w in (1, 0, 2)] + [crop(k, s) for k in ("wheat", "carrot", "turnip", "corn", "pumpkin", "flax", "dyeflower") for s in STAGES]
