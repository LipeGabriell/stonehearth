"""Confere as funções portadas do adendo H4 (`h4.py`) contra os VOX do pacote de arte aprovada:
mesma geometria e mesmas cores do estudo, peça a peça, nas coordenadas do estudo (a conversão do
LEIA-ME: X = xVOX + minX, Y = zVOX + minY, Z = maxZ - yVOX). Diz também a que distância da cor do
estudo ficou cada cor na paleta do jogo (a até 9 em cada canal).

    python Tools/voxart/confere_h4.py D:/Projetos/stonehearth/Captures/Arte/Modelos-Astra/H4
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import h4  # noqa: E402
import voxfile  # noqa: E402
import voxlib  # noqa: E402

PECAS = [
    ("", "vox/druida-A2-parte7.vox", h4.traje_druida),
    ("", "vox/mago-C2-parte7.vox", h4.traje_mago),
    ("", "vox/rubro-terra.vox", lambda: h4.dragao(False)),
    ("", "vox/rubro-asas.vox", lambda: h4.dragao(True)),
    ("Fauna/", "vox/fadas-A.vox", lambda: h4.fauna(0, 0)),
    ("Fauna/", "vox/fadas-B.vox", lambda: h4.fauna(0, 1)),
    ("Fauna/", "vox/fadas-C.vox", lambda: h4.fauna(0, 2)),
    ("Fauna/", "vox/coruja-A.vox", lambda: h4.fauna(1, 0)),
    ("Fauna/", "vox/coruja-B.vox", lambda: h4.fauna(1, 1)),
    ("Fauna/", "vox/coruja-C.vox", lambda: h4.fauna(1, 2)),
    ("Fauna/", "vox/cervo-branco-C.vox", lambda: h4.fauna(2, 2)),
    ("Fauna/", "vox/espirito-A.vox", lambda: h4.fauna(4, 0)),
    ("Fauna/", "vox/espirito-B.vox", lambda: h4.fauna(4, 1)),
    ("Fauna/", "vox/espirito-C.vox", lambda: h4.fauna(4, 2)),
    ("Fauna/", "vox/abutre-B.vox", lambda: h4.fauna(5, 1)),
    ("Fauna/", "vox/escaravelho-C.vox", lambda: h4.fauna(6, 2)),
    ("Fauna/", "vox/salamandra-A.vox", lambda: h4.fauna(7, 0)),
    ("Fauna/", "vox/salamandra-B.vox", lambda: h4.fauna(7, 1)),
    ("Fauna/", "vox/salamandra-C.vox", lambda: h4.fauna(7, 2)),
    ("Elemental-B3/", "vox/elemental-B3.vox", h4.elemental),
    ("Guardiao-B8/", "vox/guardiao-B8.vox", h4.guardiao),
    ("Druida-Bosque-A/", "vox/lobo-A.vox", lambda: h4.forma(0)),
    ("Druida-Bosque-A/", "vox/urso-A.vox", lambda: h4.forma(1)),
    ("Druida-Bosque-A/", "vox/cervo-A.vox", lambda: h4.forma(2)),
    ("Druida-Bosque-A/", "vox/coruja-pousada-A.vox", lambda: h4.forma(3)),
    ("Druida-Bosque-A/", "vox/coruja-asas-A.vox", lambda: h4.forma(3, True)),
]


def pacote(raiz, pasta, rel):
    meta = {e["arquivo"]: e for e in json.load(open(os.path.join(raiz, pasta, "modelos.json"), encoding="utf-8"))}[rel]
    sc = voxfile.read_scene(os.path.join(raiz, pasta, rel))
    _size, vox = sc.models[0]
    mn, mx = meta["minXYZ"], meta["maxXYZ"]
    return {(x + mn[0], z + mn[1], mx[2] - y): "%02x%02x%02x" % tuple(sc.palette[i - 1][:3]) for (x, y, z), i in vox.items()}, meta


def main(raiz):
    tudo = True
    pior = 0
    for pasta, rel, fn in PECAS:
        a, meta = pacote(raiz, pasta, rel)
        est = fn()
        b = {p: (c if isinstance(c, str) else voxlib.COLORS[c]).lower() for p, c in est.items()}
        geo = set(a) == set(b)
        cores = a == b
        for c in set(b.values()):
            g = voxlib.COLORS[h4.cor(c.upper())]
            pior = max(pior, max(abs(x - y) for x, y in zip(h4._rgb(c.upper()), h4._rgb(g))))
        print(f"{pasta + rel:42s} geometria {'IGUAL' if geo else 'DIFERENTE'}  cores {'IGUAIS' if cores else 'DIFERENTES'}  escala {meta['matriz'][0][0]}")
        tudo &= geo and cores
    print(f"cor da paleta mais longe da do estudo: {pior} (em um canal, de 0 a 255)")
    print("TUDO IGUAL" if tudo else "HÁ DIFERENÇAS")
    return tudo


if __name__ == "__main__":
    sys.exit(0 if main(sys.argv[1] if len(sys.argv) > 1 else "D:/Projetos/stonehearth/Captures/Arte/Modelos-Astra/H4") else 1)
