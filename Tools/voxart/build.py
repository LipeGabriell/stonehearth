"""
Build every voxel-art model of the game into .vox files under the Unity project, plus the
palette as text, and (with --preview DIR) a contact sheet PNG to look at them.

A model edited by hand (Tools/voxart/editados/<group>/<name>.vox, see voxedit.py) wins over the
generated one: its file is copied as it is, and the generator never overwrites it.

    python Tools/voxart/build.py [--animals] [--preview C:/some/folder]
"""
import os
import shutil
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import voxlib  # noqa: E402
import villager  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Game", "Client", "Resources", "Vox")


EDITED = os.path.join(HERE, "editados")


def edited(folder, name):
    """The hand-edited file of a model, if there is one."""
    path = os.path.join(EDITED, folder, name + ".vox")
    return path if os.path.exists(path) else None


def groups():
    """(folder, models) for every group of models."""
    import h4
    import combate
    import roupas
    v = villager.all_models() + combate.modelos() + roupas.modelos() + h4.modelos_aldeao()   # as peças de combate; o traje do Druida e do Mago (adendo H4)
    out = [("villager", v), ("fauna", h4.modelos_fauna())]   # as criaturas do adendo H4
    import things
    import world
    import animals
    import flora
    import frontier
    out += things.groups() + world.groups() + animals.groups() + flora.groups()
    out.append(("frontier", frontier.models() + things.cart_models()))  # o poço, as tocas, o acampamento orc e o marco do posto
    return out


def main():
    animals_only = "--animals" in sys.argv
    if animals_only:
        import animals
        selected = [("animals", animals.models())]
    else:
        voxlib.write_palette_text(os.path.join(OUT, "palette.txt"))
        selected = groups()
    written, kept = [], []
    for folder, models in selected:
        for m in models:
            target = os.path.join(OUT, folder, m.name + ".vox")
            mine = edited(folder, m.name)
            if mine:
                shutil.copyfile(mine, target)
                kept.append(f"{folder}/{m.name}")
            else:
                m.save(target)
            written.append(target)
    print(f"{len(written)} models written to {OUT}")
    if kept:
        print(f"{len(kept)} edited by hand, kept as they are: {', '.join(kept)}")
    if not animals_only:
        import rigs
        rigs.escreve(os.path.join(OUT, "rigs"))   # os corpos de juntas macias: o dragão e as formas do Druida
        import flora
        reach, height = flora.write_shapes(os.path.join(ROOT, "Assets", "Game", "Voxels", "TreeShapes.cs"))
        print(f"tree shapes written (reach {reach}, height {height})")
    if "--preview" in sys.argv:
        import preview
        target = sys.argv[sys.argv.index("--preview") + 1]
        os.makedirs(target, exist_ok=True)
        for folder, models in selected:
            for m in models:
                mine = edited(folder, m.name)
                if mine:  # show the hand-edited version
                    import voxedit
                    rel = voxedit.read_model(mine)
                    m.v = {p: i for p, i in rel.items() if i != voxlib.PIVOT}
            preview.sheet(models, os.path.join(target, f"sheet-{folder}.png"))
            if folder == "animals":
                preview.animals_assembled(models, os.path.join(target, "animals-assembled.png"))
        if not animals_only:
            preview.assembled(os.path.join(target, "villager-assembled.png"))
        print("previews in", target)


if __name__ == "__main__":
    main()
