"""
As roupas e peças aprovadas do lote 3 (pacote `lote3/`: casaco C3, colete de escamas A, salamandra B2, dragão C1,
lâmina C2 e máscara B) encaixadas no corpo do aldeão.

O pacote é a arte aprovada, intocada; aqui só se tira o que entraria na cabeça que vira, na barba, no rabo de
cavalo, nas mãos, no encosto da cadeira ou nos batentes (as mesmas folgas do traje do Druida, `h4.torso_traje`).
Os ombros fazem parte do torso. O cachecol do casaco usa a cor de detalhe de cada pessoa (CLOTH).
"""
import json
import math
import os
import struct

import voxlib

LOTE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "lote3")
GIROS = (-24, -16, -8, 0, 8, 16, 24)   # a cabeça olha em volta até uns 22 graus


def _ler(caminho):
    """(x, y, z) do .vox -> índice da paleta (os do pacote são os do jogo)."""
    with open(caminho, "rb") as f:
        b = f.read()
    i, out = 20, {}
    while i < len(b):
        nome, n = b[i:i + 4], struct.unpack("<i", b[i + 4:i + 8])[0]
        if nome == b"XYZI":
            for k in range(struct.unpack("<i", b[i + 12:i + 16])[0]):
                x, y, z, cor = b[i + 16 + 4 * k:i + 20 + 4 * k]
                out[x, y, z] = cor
        i += 12 + n
    return out


def peca(pacote, *partes):
    """As células (x, y, z) -> cor do pacote, no espaço do aldeão (y 0 no chão)."""
    with open(os.path.join(LOTE, pacote, "partes.json"), encoding="utf-8") as f:
        info = json.load(f)
    out = {}
    for parte in partes:
        p = info[parte]
        menor, maior = p["minimo"], p["maximo"]
        for (a, b, c), cor in _ler(os.path.join(LOTE, pacote, p["vox"])).items():
            out[menor[0] + a, menor[1] + c, maior[2] - b] = cor
    return out


def _cachecol(celulas):
    with open(os.path.join(LOTE, "cachecol.json"), encoding="utf-8") as f:
        grupos = json.load(f)["celulasXYZ"]
    for nome, slot in (("APPLE_RED_DARK", "CLOTH_SHADE"), ("TERRACOTTA_DARK", "CLOTH")):
        for p in grupos[nome]:
            assert tuple(p) in celulas, f"cachecol fora do casaco: {p}"
            celulas[tuple(p)] = voxlib.INDEX[slot]
    return celulas


def _varrido(celulas):
    """O que a peça da cabeça ocupa ao virar para os lados (no espaço do torso, a = y - 5)."""
    out = set()
    for g in GIROS:
        c, s = math.cos(math.radians(g)), math.sin(math.radians(g))
        for x, y, z in celulas:
            u, v = x * c + z * s, -x * s + z * c
            for du in (math.floor(u), math.ceil(u)):
                for dv in (math.floor(v), math.ceil(v)):
                    for dy in (0, -1):
                        out.add((du, y - 5 + dy, dv))
    return out


def _ombros_para_dentro(celulas, n):
    """As ombreiras inteiras, `n` voxels mais perto do corpo de cada lado: a mão e a arma passam por fora."""
    return {(x - n if x > 0 else x + n, y, z): cor for (x, y, z), cor in celulas.items()}


def torso(celulas, nome, cabeca, barba=False, rabo=False, jeito=""):
    m = voxlib.Model(nome)
    # A fivela e a ponta do cachecol, que passariam pelos joelhos e pelo que se carrega, ficam rentes ao corpo.
    frente = {}
    for (x, y, z), cor in celulas.items():
        if z >= 6 and 0 <= y - 5 <= 3 and z > frente.get((x, y - 5), (0, 0))[0]:
            frente[x, y - 5] = (z, cor)
    for (x, y, z), cor in celulas.items():
        a = y - 5
        r2 = x * x + z * z
        if a < 0 or (x, a, z) in cabeca:
            continue
        if abs(x) >= 7 and a <= 7:
            continue
        # Nas poses de luta: o joelho que sobe, a mão que cruza na frente do ombro e o fio que passa rente à cintura.
        if a == 0 and ((abs(x) >= 5 and z >= -1) or z >= 5):
            continue
        if 1 <= a <= 4 and ((abs(x) >= 5 and z >= 4) or (abs(x) >= 4 and z >= 5)):
            continue
        if a >= 8 and ((abs(x) >= 9 and z >= 4) or (abs(x) >= 8 and z >= 6)):
            continue
        if (z >= 6 and a <= 3) or z >= 9:
            continue
        if (a >= 9 and r2 <= 81) or (a >= 9 and z <= -4 and r2 <= 132.25) or (a >= 11 and r2 <= 110.25) or (a >= 12 and r2 <= 121):
            continue
        if nome.startswith("torso_dragon") and a >= 10 and abs(x) >= 11 and z >= 2:   # o chifre do elmo, com a cabeça virada no golpe
            continue
        if barba and a >= 6 and r2 <= 90.25 and z >= -3:
            continue
        if rabo and ((z <= -8 and abs(x) <= 5) or (z <= -7 and abs(x) <= 6)) and a >= 3:
            continue
        if jeito == "_seat" and z <= -4:
            continue
        if jeito == "_door" and (abs(x) >= 6 or (abs(x) == 5 and a <= 5)):
            continue
        m.v[x, a, z] = frente[x, a][1] if z == 5 and (x, a) in frente else cor
    m.set_pivot(0, 0, 0)
    return m


def na_cabeca(celulas, nome, ocupado):
    """Uma peça da cabeça (pivô no pescoço, y 14 do estudo), sem o que já é cabeça, cabelo ou chapéu."""
    m = voxlib.Model(nome)
    for (x, y, z), cor in celulas.items():
        p = (x, y - 14, z)
        if not any(p in o.v for o in ocupado):
            m.v[p] = cor
    m.set_pivot(0, 0, 0)
    return m


def lamina(mao):
    """A lâmina estelar na mão: o fio para a frente (+z), a guarda de pé, a pedra para fora; o punho dentro da mão não."""
    m = voxlib.Model("tool_starblade")
    for (x, y, z), cor in peca("lamina-C2", "lamina").items():
        p = (z, x, y)
        if p not in mao.v:
            m.v[p] = cor
    m.set_pivot(0, 0, 0)
    return m


def modelos():
    import villager
    cabeca, barbas = villager.head(), [villager.beard(), villager.beard("beard_long")]
    cabelos = [villager.hair(s) for s in range(5)]
    capuz = na_cabeca(peca("salamandra-B2", "capuz"), "hood_salamander", [cabeca] + barbas)
    elmo = na_cabeca(peca("dragao-C1", "elmo"), "hat_dragon", [cabeca] + barbas)
    # Na porta o elmo de dragão recolhe os chifres e o capuz de salamandra afina: só o que cabe onde cabe o elmo de ferro
    # (o respirador, na frente, fica).
    ferro = villager.hat("helmet").v
    limite = [(min(p[i] for p in ferro), max(p[i] for p in ferro)) for i in range(3)]
    portas = []
    for peca_cabeca in (elmo, capuz):
        porta = voxlib.Model(peca_cabeca.name + "_door")
        for p, c in peca_cabeca.v.items():
            if p == peca_cabeca.pivot or all(m <= k <= n for k, (m, n) in zip(p, limite)) or (peca_cabeca is capuz and p[2] > limite[2][1] and abs(p[0]) <= 6):
                porta.v[p] = c
        porta.pivot = peca_cabeca.pivot
        portas.append(porta)
    out = [capuz, elmo, *portas, lamina(villager.hand())]
    nada = set()
    roupas = (
        ("torso_furcoat", _cachecol(peca("casaco-C3", "tronco", "ombro-1", "ombro1")), nada, True),
        ("torso_scalevest", peca("colete-A", "tronco", "ombro-1", "ombro1"), nada, True),
        ("torso_salamander", _ombros_para_dentro(peca("salamandra-B2", "ombro-1", "ombro1"), 1) | peca("salamandra-B2", "tronco"), _varrido([(x, y + 14, z) for x, y, z in capuz.v]), False),
        ("torso_dragon", peca("dragao-C1", "tronco", "ombro-1", "ombro1"),
         _varrido([(x, y + 14, z) for x, y, z in elmo.v]), False),
    )
    for nome, celulas, varrido, cabelo in roupas:
        for barba in (False, True):
            for rabo in ((False, True) if cabelo else (False,)):   # debaixo do capuz e do elmo não há rabo de cavalo
                for jeito in ("", "_seat", "_door"):
                    out.append(torso(celulas, nome + ("_beard" if barba else "") + ("_tail" if rabo else "") + jeito, varrido, barba, rabo, jeito))
    mascara = peca("mascara-B", "mascara")
    out.append(na_cabeca(mascara, "mask_herbs", [cabeca] + cabelos))
    # Com o elmo de ferro ou o de dragão (o capuz de salamandra já tem o respirador dele), só a frente.
    frente = {p: c for p, c in mascara.items() if p[2] >= 6}
    out.append(na_cabeca(frente, "mask_herbs_helmet", [cabeca, villager.hat("helmet")]))
    out.append(na_cabeca(frente, "mask_herbs_dragon", [cabeca, elmo]))
    return out
