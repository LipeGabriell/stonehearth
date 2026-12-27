"""
Os acessórios das poses de combate do lote 3 (`item` de preview_combate3.py, aprovados em 26/12): a corda do
arco separada, a flecha, o tambor, a baqueta, a atadura, o frasco e as ervas. Ficam no grupo `villager` porque
andam na mão do aldeão. O pivô de cada um é o (0, 0, 0) do estudo.

O arco é o do jogo sem os voxels da corda (CREAM_SHADE): a corda é uma peça que estica até o encaixe da flecha.
As cores são as do estudo na paleta do jogo (a mais perto; nenhuma cor nova).
"""
import voxlib

# As cores do estudo e o nome da mais perto na paleta.
MADEIRA, CARVALHO, OURO, CREME, VERMELHO, VERDE = "WOOD_DEEP", "H4_9F5130", "H4_E3A744", "H4_FFE8BC", "H4_BD4428", "H4_508333"
CORDA = 10         # voxels: CombatPose.CordLength


def _novo(nome):
    m = voxlib.Model("combat_" + nome)

    def b(cor, x, y, z, w=1, h=1, d=1):
        """A caixa do estudo: centrada em x e z, subindo de y."""
        for u in range(x - w // 2, x - w // 2 + w):
            for k in range(y, y + h):
                for r in range(z - d // 2, z - d // 2 + d):
                    m.v[u, k, r] = voxlib.c(cor)
    return m, b


def tambor():
    m, b = _novo("drum")
    b(MADEIRA, 0, -5, 0, 12, 10, 10); b(VERMELHO, 0, -4, 0, 12, 8, 10)
    for z in (-5, 4):
        for x in (-5, -1, 3):
            b(OURO, x, -4, z, 2, 8)
    for y in (-5, 3):
        b(MADEIRA, 0, y, 0, 14, 2, 12); b(OURO, 0, y + 1, 0, 14, 1, 12)
    b(CREME, 0, 5, 0, 12, 1, 10)
    return m


def baqueta():
    m, b = _novo("stick")
    b(MADEIRA, 0, 0, 3, 2, 2, 11); b(OURO, 0, 0, 5, 2, 2, 2); b(CREME, 0, -1, 9, 3, 3, 3)
    return m


def atadura():
    m, b = _novo("wrap")
    b(CREME, 0, 0, 0, 6, 3, 4); b("SACK", 0, 0, 0, 2, 3, 4); b(VERMELHO, 0, 1, 2, 2, 1)
    return m


def frasco():
    m, b = _novo("bottle")
    b("H4_1A6651", 0, -2, 0, 4, 5, 4); b("H4_75B5A3", 0, -1, 0, 4, 3, 4); b(OURO, 0, 3, 0, 2, 2, 2)
    b(CREME, 0, 1, 2, 2, 1)
    return m


def ervas():
    m, b = _novo("herbs")
    b(MADEIRA, 0, -2, 0, 2, 5, 2); b(VERDE, 1, 1, 0, 3, 4, 3); b("BIRCH_LEAF", -2, 2, 0, 3, 2, 2); b(OURO, 0, 0, 0, 3, 1, 3)
    return m


def flecha():
    m, b = _novo("arrow")
    b(CARVALHO, 0, 0, 8, 1, 1, 18); b("IRON_DARK", 0, -1, 17, 1, 3, 3); b("IRON_LIGHT", 0, 0, 19)
    b(VERMELHO, 0, 0, 0, 1, 2, 3)
    return m


def corda():
    """Uma linha de um voxel ao longo de z, logo depois do pivô: o jogo a estica entre dois pontos."""
    m, b = _novo("cord")
    for z in range(1, CORDA + 1):
        m.v[0, 0, z] = voxlib.c("CREAM_SHADE")
    return m


def arco():
    """O arco do jogo, sem a corda."""
    import villager
    inteiro = villager.tool("bow")
    m = voxlib.Model("combat_bow")
    m.v = {p: c for p, c in inteiro.v.items() if c != voxlib.c("CREAM_SHADE")}
    return m


def modelos():
    out = [arco(), corda(), flecha(), tambor(), baqueta(), atadura(), frasco(), ervas()]
    for m in out:
        m.set_pivot(0, 0, 0)
    return out
