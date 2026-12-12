"""
Build every voxel-art model of the game into .vox files under the Unity project, plus the
palette as text, and (with --preview DIR) a contact sheet PNG to look at them.

    python Tools/voxart/build.py [--preview C:/some/folder]
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import voxlib  # noqa: E402
import villager  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Game", "Client", "Resources", "Vox")


def groups():
    """(folder, models) for every group of models."""
    v = villager.all_models()
    out = [("villager", v)]
    import things
    import world
    import animals
    import flora
    out += things.groups() + world.groups() + animals.groups() + flora.groups()
    return out


def main():
    voxlib.write_palette_text(os.path.join(OUT, "palette.txt"))
    written = []
    for folder, models in groups():
        for m in models:
            written.append(m.save(os.path.join(OUT, folder, m.name + ".vox")))
    print(f"{len(written)} models written to {OUT}")
    import flora
    reach, height = flora.write_shapes(os.path.join(ROOT, "Assets", "Game", "Voxels", "TreeShapes.cs"))
    print(f"tree shapes written (reach {reach}, height {height})")
    if "--preview" in sys.argv:
        import preview
        target = sys.argv[sys.argv.index("--preview") + 1]
        os.makedirs(target, exist_ok=True)
        for folder, models in groups():
            preview.sheet(models, os.path.join(target, f"sheet-{folder}.png"))
        preview.assembled(os.path.join(target, "villager-assembled.png"))
        print("previews in", target)


if __name__ == "__main__":
    main()
