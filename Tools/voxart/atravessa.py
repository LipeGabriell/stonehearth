"""
O que as roupas do lote 3 atravessam, sem abrir o Unity: refaz a conta do ClipProbe (Assets/Game/Client/Vox) sobre
as poses que os testes gravam em HEARTH_CAPTURE_DIR (AnimationClipTests: poses-combate.txt e poses-vila.txt), com os
modelos que roupas.py e villager.py dão agora. Serve para ajustar um recorte e ver na hora o que ainda encosta; quem
decide continua sendo o teste no Unity.

    python atravessa.py <pasta das capturas> [--celulas torso_dragon]
"""
import collections
import os
import sys

import numpy as np

V = 0.1   # VoxMesher.VoxelSize: um voxel em blocos


def poses(caminho):
    """[(quando, [(modelo, matriz 3x4)])] de um arquivo gravado por ClipProbe.Dump."""
    out = []
    with open(caminho, encoding="utf-8") as f:
        for linha in f:
            if linha.startswith("# "):
                out.append((linha[2:].strip(), []))
                continue
            p = linha.split(" ")
            out[-1][1].append((p[0], np.array([float(x) for x in p[1:13]]).reshape(3, 4)))
    return out


def modelos():
    import combate
    import roupas
    import villager
    out = {}
    for m in villager.all_models() + combate.modelos() + roupas.modelos():
        pivo = np.array(m.pivot or (0, 0, 0))
        out["villager/" + m.name] = np.array([p for p in m.v if p != m.pivot]) - pivo   # o pivô não é voxel
    return out


class Forma:
    def __init__(self, celulas):
        self.c = celulas.astype(float)
        self.menor = celulas.min(0) - 1
        self.cheio = np.zeros(celulas.max(0) - self.menor + 2, bool)
        self.cheio[tuple((celulas - self.menor).T)] = True
        self.raio = np.sqrt((self.c ** 2).sum(1)).max() + 1

    def dentro(self, pontos):
        """Quais destes pontos (em voxels, a partir do pivô) caem num voxel cheio."""
        i = np.rint(pontos).astype(int) - self.menor
        ok = ((i >= 0) & (i < self.cheio.shape)).all(1)
        out = np.zeros(len(pontos), bool)
        out[ok] = self.cheio[tuple(i[ok].T)]
        return out, i + self.menor


def encontros(formas, quadro):
    """(a, b, voxels, células de a, células de b) de cada par de peças que se atravessa."""
    tem = [(nome, m) for nome, m in quadro if nome in formas]
    for i, (na, ma) in enumerate(tem):
        for nb, mb in tem[i + 1:]:
            if "torso" not in na and "torso" not in nb:
                continue
            a, b = formas[na], formas[nb]
            escala = max(np.linalg.norm(ma[:, 0]), np.linalg.norm(mb[:, 0]), 1)
            if np.linalg.norm(ma[:, 3] - mb[:, 3]) > (a.raio + b.raio) * V * escala:
                continue
            inv = np.linalg.inv(mb[:, :3])
            pa = ((a.c * V) @ ma[:, :3].T + ma[:, 3] - mb[:, 3]) @ inv.T / V
            ab, onde_b = b.dentro(pa)
            inv = np.linalg.inv(ma[:, :3])
            pb = ((b.c * V) @ mb[:, :3].T + mb[:, 3] - ma[:, 3]) @ inv.T / V
            ba, onde_a = a.dentro(pb)
            n = max(ab.sum(), ba.sum())
            if n:
                yield na, nb, int(n), np.vstack([a.c[ab], onde_a[ba]]), np.vstack([b.c[ba], onde_b[ab]])


def main():
    pasta = sys.argv[1]
    alvo = sys.argv[sys.argv.index("--celulas") + 1] if "--celulas" in sys.argv else None
    formas = {n: Forma(c) for n, c in modelos().items()}
    pares, celulas = {}, collections.defaultdict(collections.Counter)
    for arquivo in ("poses-combate.txt", "poses-vila.txt"):
        caminho = os.path.join(pasta, arquivo)
        if not os.path.exists(caminho):
            continue
        lidas = poses(caminho)
        for quando, quadro in lidas:
            for a, b, n, ca, cb in encontros(formas, quadro):
                chave = (arquivo[6:-4], *sorted((a[9:], b[9:])))
                pior, vezes, ex = pares.get(chave, (0, 0, quando))
                pares[chave] = (max(pior, n), vezes + 1, quando if n > pior else ex)
                for nome, outro, cs in ((a, b, ca), (b, a, cb)):
                    if alvo and nome == "villager/" + alvo:
                        for p in {tuple(int(x) for x in c) for c in cs}:
                            celulas[outro[9:]][p] += 1
        print(f"{arquivo}: {len(lidas)} poses")
    for chave, (pior, vezes, ex) in sorted(pares.items(), key=lambda kv: -kv[1][0]):
        print(f"{pior:4d} vx em {vezes:4d} poses  {chave[0]:8s} {chave[1]} x {chave[2]}  ({ex})")
    for outro, conta in celulas.items():
        print(f"\n{alvo} encosta em {outro}: {len(conta)} células")
        for p, n in sorted(conta.items()):
            print("  ", p, n)


if __name__ == "__main__":
    main()
