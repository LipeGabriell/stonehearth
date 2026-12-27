"""
Corpos inteiros com juntas macias (Resources/Vox/rigs/<nome>.bytes): o Rubro e as quatro formas do Druida,
animados pelo Astra em 26/12, e a fauna selvagem (fauna.py). As prévias aprovadas (preview_rubro_*, preview_queda,
preview_druida_bosque_v2) giram pedaços rígidos do mesmo modelo, e no jogo um pedaço rígido que gira
entra no vizinho. Aqui o corpo é uma malha só: cada voxel tem até quatro ossos com pesos, que passam
de um pedaço ao outro ao longo de alguns voxels. Na junta os voxels se apertam ou se esticam, e nenhum
entra no outro.

Os pedaços são os da prévia (a mesma regra por coordenada). A boca é o único corte de verdade: o queixo
não recebe peso da cabeça, e as faces de dentro da boca existem na malha.

Arquivo (little-endian): "RIG1", ossos u8, faces u32, células u32;
por face: 4 cantos (x, y, z em meios voxels, i8), direção u8 (0 +x, 1 -x, 2 +y, 3 -y, 4 +z, 5 -z), cor u8,
cor do errante u8, sombra u8 (2 bits por canto), e por canto 4 ossos u8 e 4 pesos u8 (somam 255);
por célula (só nas formas do Druida, para a transformação): x, y, z i8, cor u8.
"""
import os
import struct
import sys

import numpy as np

import h4

DIRS = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]
MORNO = 4          # ossos por canto

RUBRO = ("body", "neck", "head", "jaw", "tail", "tip", "left", "right", "hind")


def _rubro(p):
    """`split` de preview_asas_pisadas.py (as patas da frente separadas)."""
    x, y, z = p
    if y < 14 and abs(x) >= 7 and -16 <= z <= 25:
        return "hind" if z < 5 else "left" if x < 0 else "right"
    if z < -36 and abs(x) < 30 and y < 21:
        return "tip"
    if z >= 36 and y < 35:
        return "jaw"
    if (z >= 23 and y >= 29) or (y >= 43 and z >= 11 and abs(x) <= 14) or z >= 33:
        return "head"
    if z >= 17 and abs(x) <= 7 and y >= 21:
        return "neck"
    if z < -18 and abs(x) < 16:
        return "tail"
    return "body"


FORMA = ("body", "neck", "head", "jaw", "tail",
         "fl", "fr", "bl", "br", "fl2", "fr2", "bl2", "br2", "fl3", "fr3", "bl3", "br3")


def _rubro_ancas(p):
    """As patas se recolhem até 60 graus no voo e sobem 11 voxels nas pisadas: a anca inteira acompanha, da
    sola (toda da pata) ao dorso dela (todo do corpo)."""
    x, y, z = p
    if not -17 <= z <= 25 or y >= ANCA[1]:
        return None
    u = min(1, max(0, (ANCA[1] - y) / (ANCA[1] - ANCA[0])))
    u *= min(1, abs(x) / 7)       # para dentro da barriga, menos: ela fica com o peito
    return {"hind" if z < 2 else "left" if x < 0 else "right": u, "body": 1 - u}


ANCA = (2, 23)


def _forma(n, perna):
    """`model` de preview_druida_bosque_v2.py: coxa (do corpo), canela e pata (o arquivo da perna)."""
    def parte(p):
        x, y, z = p
        lado = ("f" if z > 0 else "b") + ("l" if x < 0 else "r")
        if p in perna:
            return lado + ("3" if y <= 1 else "2")
        if n == 1 and y <= 14 and z >= 20:
            return "jaw"
        if y >= (11, 14, 21)[n] and z >= (10, 16, 9)[n]:
            if n == 0 and y <= 12 and z >= 17:
                return "jaw"
            return "head"
        if n == 0 and z < -11:
            return "tail"
        if n == 2 and y >= 16 and z >= 8:
            return "neck"
        if y <= (9, 12, 12)[n] and abs(x) >= (2, 4, 2)[n] and abs(z) >= (5, 7, 5)[n]:
            return lado
        return "body"
    return parte


QUADRIL = ((3, 9, 7, -7, 4), (8, 12, 12, -10, 6), (3.5, 12, 9, -8, 4))   # lobo, urso, cervo: x, y, z da frente, z de trás, alcance em z


def _coxas(n, perna):
    """A perna inteira de um bicho: do dorso (todo do corpo) à coxa, ao joelho, à canela e à pata (a sola é toda dela)."""
    x0, alto, frente, atras, vao = QUADRIL[n]
    topo = h4.FORM_LEG_TOP[n]

    def inicio(p):
        x, y, z = p
        meio = frente if z > 0 else atras
        if p not in perna and (abs(z - meio) > vao or y > alto + SOBE[n]):
            return None
        lado = ("f" if z > 0 else "b") + ("l" if x < 0 else "r")
        rampa = lambda de, ate: min(1, max(0, (de - y) / (de - ate)))
        leva = rampa(alto + SOBE[n], topo + 1)
        if y > topo:
            leva *= min(1, abs(x) / x0)
        canela, pata = rampa(topo + 2.5, topo - 1.5), rampa((2.5, 4, 2.5)[n], 0.5)
        return {"body": 1 - leva, lado: leva * (1 - canela), lado + "2": leva * canela * (1 - pata), lado + "3": leva * canela * pata}
    return inicio


SOBE = (6, 11, 6)          # até quanto acima do quadril a pele acompanha a coxa


CORUJA = ("body", "head", "feet", "r0", "r1", "r2", "l0", "l1", "l2")


def _coruja(asa):
    def parte(p):
        x, y, z = p
        if p in asa:
            return ("r" if x > 0 else "l") + str(min(2, max(0, (abs(x) - 7) // 7)))
        if y <= 3 and z >= 0:
            return "feet"
        return "head" if y >= 10 else "body"
    return parte


def _asas(p, asa):
    """Os três ossos da asa da coruja, de 7 em 7 voxels: o peso passa de um ao outro aos poucos."""
    if p not in asa:
        return None
    lado, u = ("r" if p[0] > 0 else "l"), abs(p[0]) - 7
    um, dois = min(1, max(0, (u - 3) / 7)), min(1, max(0, (u - 10) / 7))
    return {lado + "0": 1 - um, lado + "1": um - dois, lado + "2": dois}


def pesos(celulas, parte, ossos, corte, voltas, inicio=None, preso=None):
    """Os pesos de cada célula: um pedaço só, espalhado `voltas` vezes pelas vizinhas (as do corte não se falam)."""
    lista = list(celulas)
    indice = {p: i for i, p in enumerate(lista)}
    parede = np.array([corte(parte(p)) for p in lista])
    w = np.zeros((len(lista), len(ossos)), np.float32)
    w[np.arange(len(lista)), [ossos.index(parte(p)) for p in lista]] = 1
    for i, p in enumerate(lista):
        dado = inicio(p) if inicio else None
        if dado:
            w[i] = 0
            for q, k in dado.items():
                w[i, ossos.index(q)] = k
    viz = np.tile(np.arange(len(lista))[:, None], (1, 7))
    for i, (x, y, z) in enumerate(lista):
        for j, (a, b, c) in enumerate(DIRS):
            k = indice.get((x + a, y + b, z + c))
            if k is not None and parede[k] == parede[i]:
                viz[i, j + 1] = k
    fixas = [i for i, p in enumerate(lista) if preso and preso(p)]   # as solas: não cedem nada
    firmes = w[fixas]
    for _ in range(voltas):
        w = w[viz].mean(1)
        w[fixas] = firmes
    return indice, parede, w


def montar(celulas, parte, ossos, corte=lambda q: 0, voltas=14, outra=None, inicio=None, preso=None, tinta=None):
    """Os bytes do corpo. `celulas`: (x, y, z) -> índice da paleta; `corte(pedaço)`: o lado do corte. A segunda
    tinta sai de `outra(cor)` ou, célula por célula, de `tinta`."""
    celulas = dict(sorted(celulas.items()))
    indice, parede, w = pesos(celulas, parte, ossos, corte, voltas, inicio, preso)
    faces = bytearray()
    conta = 0
    memo = {}

    def canto(v2, lado):
        """Os ossos de um canto: a média das células que o tocam, do mesmo lado do corte."""
        chave = (v2, lado)
        if chave not in memo:
            perto = []
            for a in (-1, 1):
                for b in (-1, 1):
                    for c in (-1, 1):
                        k = indice.get(((v2[0] + a) // 2, (v2[1] + b) // 2, (v2[2] + c) // 2))
                        if k is not None and parede[k] == lado:
                            perto.append(k)
            soma = w[perto].mean(0)
            ordem = np.argsort(-soma, kind="stable")[:MORNO]
            q = soma[ordem] / soma[ordem].sum()
            u = np.floor(q * 255 + 0.5).astype(int)
            u[0] += 255 - u.sum()
            memo[chave] = bytes(int(o) for o in ordem) + bytes(int(o) for o in u)
        return memo[chave]

    for p, cor in celulas.items():
        lado = parede[indice[p]]
        for d in range(3):
            a, b = (d + 1) % 3, (d + 2) % 3
            for s in (1, -1):
                n = list(p)
                n[d] += s
                k = indice.get(tuple(n))
                if k is not None and parede[k] == lado:
                    continue
                pos, osso, sombra = b"", b"", 0
                for j, (ca, cb) in enumerate(((0, 0), (1, 0), (1, 1), (0, 1))):
                    v2 = [2 * q for q in p]
                    v2[d] += s
                    v2[a] += 1 if ca else -1
                    v2[b] += 1 if cb else -1
                    pos += struct.pack("3b", *v2)
                    osso += canto(tuple(v2), lado)
                    if k is not None:
                        ao = 1            # dentro da boca
                    else:
                        def cheio(da, db):
                            q = list(n)
                            q[a] += da
                            q[b] += db
                            return tuple(q) in indice
                        sa, sb = (1 if ca else -1), (1 if cb else -1)
                        s1, s2, s3 = cheio(sa, 0), cheio(0, sb), cheio(sa, sb)
                        ao = 0 if s1 and s2 else 3 - (s1 + s2 + s3)
                    sombra |= ao << (2 * j)
                faces += pos + bytes((d * 2 + (0 if s > 0 else 1), cor, tinta.get(p, cor) if tinta else outra(cor) if outra else cor, sombra)) + osso
                conta += 1
    return ossos, conta, bytes(faces), celulas


def grava(caminho, corpo, com_celulas):
    ossos, conta, faces, celulas = corpo
    solto = b"".join(struct.pack("3bB", *p, c) for p, c in celulas.items()) if com_celulas else b""
    with open(caminho, "wb") as f:
        f.write(b"RIG1" + struct.pack("<BII", len(ossos), conta, len(solto) // 4) + faces + solto)
    return conta


def corpos(so=None):
    """(nome, corpo, leva as células?); `so`: só os de nome que começa assim."""
    errante = h4.tinta_errante()
    ar = h4.dragao(True)
    cel = {p: h4.cor(ar[p]) for p in h4._de(ar, "corpo")}
    if not so or "dragon".startswith(so):
        yield "dragon", montar(cel, _rubro, RUBRO, corte=lambda q: q == "jaw", voltas=70, preso=lambda p: p[1] <= 1, inicio=_rubro_ancas, outra=lambda c: errante.get(c, c)), False
    if not so or not "dragon".startswith(so) and not so.startswith("druid"):
        import fauna
        for nome, corpo in fauna.corpos():
            if not so or nome.startswith(so):
                yield nome, corpo, False
    if so and not so.startswith("druid"):
        return
    for n in range(3):
        est = h4.forma(n)
        perna = set(h4._de(est, "perna"))
        yield "druid_" + h4.FORM_NAMES[n], montar({p: h4.cor(c) for p, c in est.items()}, _forma(n, perna), FORMA, corte=lambda q: q == "jaw", voltas=(24, 40, 26)[n],
                                                       preso=lambda p: p[1] == 0, inicio=_coxas(n, perna)), True
    est = h4.forma(3)
    yield "druid_owl", montar({p: h4.cor(c) for p, c in est.items()}, _coruja(set()), CORUJA, corte=lambda q: q == "head", voltas=3), True
    voo = h4.forma(3, True)
    asa = set(h4._de(voo, "asa_e", "asa_d"))
    yield "druid_owl_flying", montar({p: h4.cor(c) for p, c in voo.items()}, _coruja(asa), CORUJA,
                                     corte=lambda q: 1 if q == "head" else 2 if q[0] == "r" else 3 if q[0] == "l" else 0, voltas=10,
                                     inicio=lambda p: _asas(p, asa)), False


def escreve(pasta, so=None):
    os.makedirs(pasta, exist_ok=True)
    for nome, corpo, com in corpos(so):
        print(f"rigs/{nome}: {grava(os.path.join(pasta, nome + '.bytes'), corpo, com)} faces")


if __name__ == "__main__":
    import voxlib  # noqa: F401
    escreve(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Game", "Client", "Resources", "Vox", "rigs"), *sys.argv[1:2])
