"""
Editar os modelos do Aconchego no MagicaVoxel, com referências de escala ao lado.

    python Tools/voxart/voxedit.py abrir furniture/chest     cena com o baú, um aldeão, casa e grade
    python Tools/voxart/voxedit.py abrir --todos             uma cena para cada modelo
    python Tools/voxart/voxedit.py voltar furniture/chest    só o baú volta para o jogo
    python Tools/voxart/voxedit.py vigiar                    volta sozinho a cada Ctrl+S no MagicaVoxel
    python Tools/voxart/voxedit.py estado                    o que você já editou, e quando
    python Tools/voxart/voxedit.py desfazer furniture/chest  volta ao modelo feito pelo gerador

As cenas ficam em Tools/voxart/cenas/<grupo>/<nome>.vox (o jogo também grava ali, ver
ModelSceneExport.cs). Um modelo que voltou fica em Tools/voxart/editados/<grupo>/<nome>.vox e
vale mais que o gerado em Python: build.py copia esse arquivo em vez de gerar o modelo. O guia
está em Tools/voxart/README.md.
"""
import argparse
import datetime
import difflib
import hashlib
import json
import os
import shutil
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import voxfile  # noqa: E402
import voxlib  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
GAME_VOX = os.path.join(ROOT, "Assets", "Game", "Client", "Resources", "Vox")
EDITED = os.path.join(HERE, "editados")
SCENES = os.path.join(HERE, "cenas")
REGISTRY = os.path.join(EDITED, "registro.json")

PIVOT = voxlib.PIVOT
GAME_COLORS = {i: h for i, h in voxlib.COLORS.items() if i != PIVOT}

# Colours only the references use (floor, walls, ruler): above the game's palette, below the pivot.
REF = {
    "FLOOR_A": (240, "BE9260"), "FLOOR_B": (241, "A87D50"),     # the game's planks, top and a shade
    "WALL_A": (242, "AC8052"), "WALL_B": (243, "9C7248"),       # plank walls, a tone per block
    "RULER_A": (244, "F5ECDA"), "RULER_B": (245, "4B3B2C"),     # the ruler, a colour per block
    "RULER_HALF": (246, "C99A4E"),                              # half-block marks
}
assert max(GAME_COLORS) < 240

LAYERS = [
    ("MODELO (edite este)", False),
    ("aldeao", False),
    ("casa (parede, porta, chao)", False),
    ("grade de blocos e regua", False),
    ("copias do modelo (mudam junto)", False),
    ("pecas que vao junto", False),
    ("mundo do jogo", False),
]
L_MODEL, L_VILLAGER, L_HOUSE, L_GRID, L_COPIES, L_COMPANIONS, L_WORLD = range(7)

# Model voxels (game cells) per block, and the villager's measures (see README).
BLOCK = 10


# ============================================================================ models

def game_file(path):
    return os.path.join(GAME_VOX, *path.split("/")) + ".vox"


def edited_file(path):
    return os.path.join(EDITED, *path.split("/")) + ".vox"


def scene_file(path):
    return os.path.join(SCENES, *path.split("/")) + ".vox"


def sidecar_file(path):
    return os.path.join(SCENES, *path.split("/")) + ".json"


def vox_to_game(p):
    """MagicaVoxel (x, y, z; z up, facing -y) to the game's (x, y up, z forward)."""
    return (p[0], p[2], -p[1])


def game_to_vox(p):
    return (p[0], -p[2], p[1])


def read_model(file):
    """A game model file as {cell relative to the pivot: index}, game axes; the pivot is (0, 0, 0)
    and holds PIVOT."""
    sc = voxfile.read_scene(file)
    if not sc.models:
        raise ValueError(f"{file}: sem modelo")
    _size, vox = sc.models[0]
    cells = {vox_to_game(p): i for p, i in vox.items()}
    piv = [p for p, i in cells.items() if i == PIVOT]
    if piv:
        pv = piv[0]
    else:  # no pivot: the game takes the bottom centre; keep the nearest voxel to it
        xs = [p[0] for p in cells]; ys = [p[1] for p in cells]; zs = [p[2] for p in cells]
        pv = ((min(xs) + max(xs)) // 2, min(ys), (min(zs) + max(zs)) // 2)
    return {(p[0] - pv[0], p[1] - pv[1], p[2] - pv[2]): i for p, i in cells.items()}


def from_generator(m):
    cells = {(x - m.pivot[0], y - m.pivot[1], z - m.pivot[2]): i for (x, y, z), i in m.v.items()} if m.pivot else dict(m.v)
    cells[(0, 0, 0)] = PIVOT
    return cells


def write_model(rel, name, file):
    """Write {cell: index} (pivot at the origin) as a game model file."""
    m = voxlib.Model(name)
    m.v = {p: i for p, i in rel.items() if i != PIVOT}
    m.set_pivot(0, 0, 0)
    return m.save(file)


def model_hash(rel):
    h = hashlib.sha1()
    for p in sorted(rel):
        h.update(f"{p[0]},{p[1]},{p[2]},{rel[p]};".encode())
    return h.hexdigest()[:16]


_generated = None


def generated():
    """{path: Model} for every model the Python generator makes."""
    global _generated
    if _generated is None:
        import build
        _generated = {}
        for folder, models in build.groups():
            for m in models:
                _generated[f"{folder}/{m.name}"] = m
    return _generated


def generated_rel(path):
    m = generated().get(path)
    return from_generator(m) if m is not None else None


def current(path):
    """The model as the game has it now: your edited version, else the game's file, else the generator's."""
    for f in (edited_file(path), game_file(path)):
        if os.path.exists(f):
            return read_model(f)
    rel = generated_rel(path)
    if rel is None:
        raise KeyError(path)
    return rel


def all_paths():
    paths = set(generated())
    for base in (GAME_VOX, EDITED):
        for d, _dirs, files in os.walk(base):
            rel_dir = os.path.relpath(d, base).replace("\\", "/")
            if rel_dir.startswith("_"):
                continue
            for f in files:
                if f.endswith(".vox") and rel_dir != ".":
                    paths.add(f"{rel_dir}/{f[:-4]}")
    return sorted(paths)


def resolve(name):
    name = name.replace("\\", "/").strip("/")
    if name.endswith(".vox"):
        name = name[:-4]
    for prefix in ("Tools/voxart/cenas/", "cenas/", "editados/"):
        if name.startswith(prefix):
            name = name[len(prefix):]
    paths = all_paths()
    if name in paths:
        return name
    ends = [p for p in paths if p.split("/", 1)[1] == name]
    if len(ends) == 1:
        return ends[0]
    if len(ends) > 1:
        raise SystemExit(f"'{name}' existe em mais de um grupo: {', '.join(ends)}. Diga qual.")
    near = difflib.get_close_matches(name, paths + [p.split("/", 1)[1] for p in paths], n=6, cutoff=0.5)
    hint = f" Parecidos: {', '.join(near)}" if near else ""
    raise SystemExit(f"Não achei o modelo '{name}'.{hint}")


# ============================================================================ placement in the scene

def scale_of(path):
    """Game cells (a tenth of a block) per model voxel, as the game draws the model."""
    group, name = path.split("/", 1)
    if group == "flora":
        if name.endswith(("_wood", "_crown")):
            return 10          # trees: a voxel per block
        if name in ("apple_fruit", "orange_fruit"):
            return 1.5
        return 2               # bushes, mushrooms, sapling, flowers, tufts
    if path == "animals/chicken":
        return 0.5
    return 1


def floor_height(path, rel):
    """How many model voxels the pivot's voxel sits above the floor."""
    group, name = path.split("/", 1)
    lowest = min(p[1] for p in rel)
    if group == "machines":
        return 5               # placed at the centre of their block
    if group == "furniture":
        return 0               # standing on the floor of their block
    if group == "flora" and name.endswith(("_wood", "_crown")):
        return -1              # the pivot is the ground block under the trunk
    return -lowest             # the rest: its lowest voxel on the floor


# Parts drawn together with a model, at offsets from its pivot (model voxels).
COMPANIONS = {
    "furniture/bed": [("furniture/bed_pillow", (0, 0, 0))],
    "furniture/bed_pillow": [("furniture/bed", (0, 0, 0))],
    "furniture/bed_blanket": [("furniture/bed", (0, 0, 0))],
    "furniture/bed_cross": [("furniture/bed", (0, 0, 0)), ("furniture/bed_pillow", (0, 0, 0))],
    "furniture/oven": [("furniture/oven_fire", (0, 3, 4))],
    "furniture/oven_fire": [("furniture/oven", (0, -3, -4))],
    "furniture/strongbox": [("furniture/coins", (0, 6, 0))],
    "furniture/coins": [("furniture/strongbox", (0, -6, 0))],
}

# The villager standing, as VillagerModel draws it (offsets of each part's pivot from the feet).
VILLAGER = [
    ("boot", "villager/boot", (3, 1, 0)),
    ("boot_left", "villager/boot_left", (-3, 1, 0)),
    ("torso", "villager/torso_worker", (0, 5, 0)),
    ("hand", "villager/hand", (9, 8, 1)),
    ("hand_left", "villager/hand_left", (-9, 8, 1)),
    ("head", "villager/head", (0, 15, 0)),
    ("hair", "villager/hair_short", (0, 15, 0)),
]
CARRY = (0, 7, 9)   # an item carried in front of the body


def villager_slot(name):
    """Which part of the standing villager a villager model replaces, and where its pivot goes."""
    if name.startswith("torso_"):
        return "torso", (0, 5, 0)
    if name in ("head", "head_closed"):
        return "head", (0, 15, 0)
    if name.startswith("hair_"):
        return "hair", (0, 15, 0)
    if name.startswith(("hat_", "beard")):
        return None, (0, 15, 0)
    if name == "hand":
        return "hand", (9, 8, 1)
    if name == "hand_left":
        return "hand_left", (-9, 8, 1)
    if name == "boot":
        return "boot", (3, 1, 0)
    if name == "boot_left":
        return "boot_left", (-3, 1, 0)
    if name.startswith("tool_"):
        return None, (9, 8, 1)
    return None, (0, 0, 0)


def place(target, rel, at, skip_pivot=True):
    for p, i in rel.items():
        if skip_pivot and i == PIVOT:
            continue
        target[(p[0] + at[0], p[1] + at[1], p[2] + at[2])] = i


def villager_cells(at, without=(), hat=None):
    cells = {}
    for slot, path, off in VILLAGER:
        if slot in without:
            continue
        if slot == "hair" and hat:
            path = "villager/hair_short_hat"
        place(cells, current(path), (at[0] + off[0], at[1] + off[1], at[2] + off[2]))
    if hat:
        place(cells, current(hat), (at[0], at[1] + 15, at[2]))
    return cells


def door_cells(dx, wz, skip=None):
    """A shut door as the game draws it, its pivot at the middle of the doorway's bottom cell."""
    cells = {}
    parts = [("furniture/door_lintel", (0, 0, 0)), ("furniture/door_jamb_left", (0, 0, 0)),
             ("furniture/door_jamb_right", (0, 0, 0)), ("furniture/door_leaf_left", (-14, 0, -1)),
             ("furniture/door_leaf_right", (13, 0, -1))]
    for path, off in parts:
        if path != skip:
            place(cells, current(path), (dx + off[0], 5 + off[1], wz + off[2]))
    return cells


def window_cells(wx, wz, skip=None):
    cells = {}
    for path, off in (("furniture/window_frame", (0, 0, 0)), ("furniture/window_shutter_left", (-5, 0, 5)),
                      ("furniture/window_shutter_right", (14, 0, 5))):
        if path != skip:
            place(cells, current(path), (wx + off[0], 15 + off[1], wz + off[2]))
    return cells


def snap_down(v):
    return BLOCK * ((v + 5) // BLOCK) - 5


def snap_up(v):
    return BLOCK * ((v + 5) // BLOCK + 1) - 6


def house_cells(x0, x1, wz, door_x=None, window_x=None, floor_z1=None, wall_height=6):
    """A plank wall a block thick along x (cells x0..x1, its blocks centred on z = wz), six blocks
    tall, with a doorway (three blocks wide, four tall) and/or a window opening; and a floor of
    planks in two tones, one per block, so the blocks can be counted."""
    wall, floor = {}, {}
    x0, x1 = snap_down(x0), snap_up(x1)
    for x in range(x0, x1 + 1):
        bx = (x + 5) // BLOCK
        for y in range(0, wall_height * BLOCK):
            by = y // BLOCK
            if door_x is not None and door_x - 15 <= x <= door_x + 14 and y < 40:
                continue
            if window_x is not None and window_x - 5 <= x <= window_x + 14 and 10 <= y < 30:
                continue
            for z in range(wz - 5, wz + 5):
                wall[(x, y, z)] = REF["WALL_A" if (bx + by) % 2 == 0 else "WALL_B"][0]
    z0 = wz - 15
    z1 = floor_z1 if floor_z1 is not None else wz + 40
    z1 = snap_up(z1)
    for x in range(x0, x1 + 1):
        for z in range(z0, z1 + 1):
            tone = ((x + 5) // BLOCK + (z + 5) // BLOCK) % 2
            for y in range(-4, 0):
                floor[(x, y, z)] = REF["FLOOR_A" if tone == 0 else "FLOOR_B"][0]
    return wall, floor


def ruler_cells(x, z, height):
    """A post two voxels square, a colour per block, with a mark at each half block."""
    cells = {}
    for y in range(0, height):
        col = REF["RULER_A" if (y // BLOCK) % 2 == 0 else "RULER_B"][0]
        for dx in (0, 1):
            for dz in (0, 1):
                cells[(x + dx, y, z + dz)] = col
        if y % BLOCK == 5:
            cells[(x + 2, y, z)] = REF["RULER_HALF"][0]
    return cells


def resample(cells, s):
    """Game cells to model voxels of s game cells each (nearest sample)."""
    if s == 1 or not cells:
        return dict(cells)
    xs = [p[0] for p in cells]; ys = [p[1] for p in cells]; zs = [p[2] for p in cells]
    out = {}
    for i in range(int(min(xs) / s) - 1, int(max(xs) / s) + 2):
        gx = round(i * s)
        for j in range(int(min(ys) // s) - 1, int(max(ys) // s) + 2):
            gy = int((j + 0.5) * s // 1)
            for k in range(int(min(zs) / s) - 1, int(max(zs) / s) + 2):
                gz = round(k * s)
                c = cells.get((gx, gy, gz))
                if c is not None:
                    out[(i, j, k)] = c
    return out


def companions(path):
    """Models drawn with this one, at offsets from its pivot (in its own voxels)."""
    group, name = path.split("/", 1)
    if group == "flora" and name.endswith(("_wood", "_crown")):
        other = name[:-5] + "_crown" if name.endswith("_wood") else name[:-6] + "_wood"
        return [(f"flora/{other}", (0, 0, 0))]
    return COMPANIONS.get(path, [])


def build_scene(path):
    """The objects of the reference scene for a model: (objects, pivot cell in scene coordinates)."""
    group, name = path.split("/", 1)
    rel = current(path)
    s = scale_of(path)
    refs = {L_VILLAGER: {}, L_HOUSE: {}, L_GRID: {}}   # in game cells, resampled to the model's voxel
    comp = {}                                           # in the model's own voxels
    copies = []                                         # more places of the model (its voxels)
    xs = [p[0] for p in rel]; ys = [p[1] for p in rel]; zs = [p[2] for p in rel]

    if group == "villager":
        # On the villager, where the game draws it; the rest of the villager around it.
        slot, pivot = villager_slot(name)
        without = {slot} if slot else set()
        if name.startswith("hat_"):
            refs[L_VILLAGER] = villager_cells((0, 0, 0), without=without | {"hair"})
            place(refs[L_VILLAGER], current("villager/hair_short_hat"), (0, 15, 0))
        elif name.startswith("hair_") and name.endswith("_hat"):
            refs[L_VILLAGER] = villager_cells((0, 0, 0), without=without, hat="villager/hat_farmer")
        else:
            refs[L_VILLAGER] = villager_cells((0, 0, 0), without=without)
        wz, door_x, window_x, x0, x1, ruler_x = -40, 40, None, -45, 60, -40
    elif path.startswith("furniture/door_"):
        # In a wall, with the rest of the door; a villager beside the doorway.
        pivot = {"furniture/door_leaf_left": (-14, 5, -1), "furniture/door_leaf_right": (13, 5, -1)}.get(path, (0, 5, 0))
        comp = door_cells(0, 0, skip=path)
        refs[L_VILLAGER] = villager_cells((30, 0, 12))
        wz, door_x, window_x, x0, x1, ruler_x = 0, 0, None, -45, 55, -40
    elif path.startswith("furniture/window_"):
        pivot = {"furniture/window_shutter_left": (-5, 15, 5), "furniture/window_shutter_right": (14, 15, 5)}.get(path, (0, 15, 0))
        comp = window_cells(0, 0, skip=path)
        refs[L_VILLAGER] = villager_cells((40, 0, 15))
        wz, door_x, window_x, x0, x1, ruler_x = 0, None, 0, -35, 55, -30
    else:
        # On the floor (or where the game puts it over its block), a villager beside it and
        # a wall with a door behind; items also in the hands of a second villager.
        parts = companions(path)
        h = max([floor_height(path, rel)] + [-off[1] for _p, off in parts])
        piv_m = (0, h, 0)
        for other, off in parts:
            place(comp, current(other), (off[0], h + off[1], off[2]))
        pivot = (0, round(h * s), 0)
        right = round(max(xs) * s)
        back = round(min(zs) * s)
        vx = BLOCK * -(-(right + 25) // BLOCK)
        refs[L_VILLAGER] = villager_cells((vx, 0, 0))
        last = vx
        if group == "items" and s == 1:
            vx2 = vx + 30
            refs[L_VILLAGER].update(villager_cells((vx2, 0, 0)))
            copies.append((vx2 + CARRY[0] - piv_m[0], CARRY[1] - piv_m[1], CARRY[2] - piv_m[2]))
            last = vx2
        wz = BLOCK * ((back - 15) // BLOCK)
        door_x, window_x = vx, None
        x0, x1 = min(round(min(xs) * s), -10) - 25, last + 25
        ruler_x = x0 + 4

    top = max(60, round(max(ys) * s) + pivot[1] + 20)
    wall, floor = house_cells(x0, x1, wz, door_x=door_x, window_x=window_x,
                              floor_z1=max(round(max(zs) * s) + pivot[2] + 20, 40))
    if door_x is not None and not path.startswith("furniture/door_"):
        wall.update(door_cells(door_x, wz))
    refs[L_HOUSE] = wall
    refs[L_GRID] = floor
    refs[L_GRID].update(ruler_cells(ruler_x, 15, top))

    # Everything in the model's voxels: the model at its pivot, the references resampled.
    piv = (round(pivot[0] / s), round(pivot[1] / s), round(pivot[2] / s))
    model = {}
    place(model, rel, piv, skip_pivot=False)
    taken = set(model)
    for dx, dy, dz in copies:
        taken.update((p[0] + piv[0] + dx, p[1] + piv[1] + dy, p[2] + piv[2] + dz) for p in rel)
    comp = {p: i for p, i in comp.items() if p not in taken}
    taken.update(comp)
    objects = [{"name": f"MODELO {path}", "layer": L_MODEL,
                "voxels": {game_to_vox(p): i for p, i in model.items()},
                "instances": [game_to_vox(c) for c in copies], "instance_layer": L_COPIES}]
    if comp:
        objects.append({"name": "pecas que vao junto", "layer": L_COMPANIONS,
                        "voxels": {game_to_vox(p): i for p, i in comp.items()}})
    names = {L_VILLAGER: "aldeao", L_HOUSE: "parede e porta", L_GRID: "chao (um tom por bloco) e regua"}
    for layer in (L_VILLAGER, L_HOUSE, L_GRID):
        cells = resample(refs[layer], s)
        # Nothing of a reference where the model is (overlapping voxels flicker in the editor).
        cells = {p: i for p, i in cells.items() if p not in taken}
        if cells:
            objects.append({"name": names[layer], "layer": layer, "voxels": {game_to_vox(p): i for p, i in cells.items()}})
    return objects, game_to_vox(piv)


def scene_palette():
    pal = dict(voxlib.COLORS)
    for _name, (i, h) in REF.items():
        pal[i] = h
    return pal


# ============================================================================ registry

def shown(path):
    """A path as the user reads it: from the project's folder when it is inside it."""
    try:
        rel = os.path.relpath(path, ROOT)
    except ValueError:
        return path
    return path if rel.startswith("..") else rel


def now():
    return datetime.datetime.now().replace(microsecond=0).isoformat()


def show_date(iso):
    try:
        return datetime.datetime.fromisoformat(iso).strftime("%d/%m/%Y %H:%M")
    except (TypeError, ValueError):
        return "?"


def load_registry():
    if os.path.exists(REGISTRY):
        with open(REGISTRY, encoding="utf-8") as f:
            reg = json.load(f)
    else:
        reg = {}
    reg.setdefault("modelos", {})
    reg.setdefault("historico", [])
    return reg


def save_registry(reg):
    os.makedirs(EDITED, exist_ok=True)
    with open(REGISTRY, "w", encoding="utf-8", newline="\n") as f:
        json.dump(reg, f, ensure_ascii=False, indent=2, sort_keys=True)
        f.write("\n")


# ============================================================================ scenes: read back

def scene_model(path, file=None):
    """The model object of a scene, as {cell: index} relative to its pivot (game axes, the
    model's own turn), plus notes for the user. Raises SystemExit with a clear message."""
    file = file or scene_file(path)
    if not os.path.exists(file):
        raise SystemExit(f"Não há cena para {path} ({file}). Use: voxedit.py abrir {path}")
    side = {}
    if os.path.exists(sidecar_file(path)):
        with open(sidecar_file(path), encoding="utf-8") as f:
            side = json.load(f)
    sc = voxfile.read_scene(file)
    notes = []
    named = [o for o in sc.objects if o.name.startswith("MODELO") and "copia" not in o.name]
    if not named:
        layer = [lid for lid, l in sc.layers.items() if l["name"].startswith("MODELO")]
        named = [o for o in sc.objects if o.layer in layer]
    models = {o.model for o in named}
    if not named:
        raise SystemExit(f"{file}: não achei o objeto MODELO (o nome do objeto começa com 'MODELO', "
                         "ou ele fica na camada 'MODELO'). Renomeou ou apagou?")
    if len(models) > 1:
        raise SystemExit(f"{file}: há {len(models)} objetos chamados MODELO; deixe só um "
                         f"({', '.join(o.name for o in named)}).")
    obj = named[0]
    world = obj.world()
    pinks = [p for p, i in world.items() if i == PIVOT]
    if len(pinks) > 1:
        raise SystemExit(f"{file}: o modelo tem {len(pinks)} voxels rosa (pivô); deixe só um. "
                         f"Onde estão: {sorted(pinks)[:6]}")
    if pinks:
        pv = pinks[0]
    elif "pivo_cena" in side:
        pv = tuple(side["pivo_cena"])
        notes.append("o voxel rosa (pivô) sumiu; usei o lugar onde ele estava na cena")
        world[pv] = PIVOT
    else:
        raise SystemExit(f"{file}: o modelo não tem o voxel rosa (pivô). Pinte um voxel com a última cor da paleta.")
    rel = {}
    turn = side.get("giro")  # the model's turn in the scene (game axes), when the game exported it
    back = voxfile.transpose(turn) if turn else None
    for p, i in world.items():
        g = vox_to_game((p[0] - pv[0], p[1] - pv[1], p[2] - pv[2]))
        if back:
            g = voxfile.mat_vec(back, g)
        rel[g] = i
    if not world or all(i == PIVOT for i in world.values()):
        raise SystemExit(f"{file}: o modelo está vazio.")
    rel, swaps = map_colors(rel, sc.palette)
    for (i, rgb), j in sorted(swaps.items()):
        if i in GAME_COLORS:
            notes.append(f"a cor {i} foi mudada para #{rgb} na paleta; no jogo ela usa {voxlib.NAME.get(j, j)} (#{GAME_COLORS[j]})")
        else:
            notes.append(f"a cor {i} (#{rgb}) não é da paleta do jogo; troquei pela mais parecida, {voxlib.NAME.get(j, j)} (#{GAME_COLORS[j]})")
    return rel, notes


def _rgb(h):
    return tuple(int(h[k:k + 2], 16) for k in (0, 2, 4))


def nearest(rgb):
    r, g, b = _rgb(rgb)
    best, bd = None, None
    for i, h in sorted(GAME_COLORS.items(), key=lambda kv: (kv[0] < 16, kv[0])):  # fixed colours first
        r2, g2, b2 = _rgb(h)
        d = 2 * (r - r2) ** 2 + 4 * (g - g2) ** 2 + 3 * (b - b2) ** 2
        if bd is None or d < bd:
            best, bd = i, d
    return best


def map_colors(rel, palette):
    """Keep each voxel on a colour of the game's palette (the game paints by index)."""
    out, swaps = {}, {}
    for p, i in rel.items():
        if i == PIVOT:
            out[p] = PIVOT
            continue
        if palette is None:
            rgb = GAME_COLORS.get(i, "000000")
        else:
            r, g, b, _a = palette[i - 1]
            rgb = f"{r:02X}{g:02X}{b:02X}"
        if GAME_COLORS.get(i) == rgb:
            out[p] = i
            continue
        same = [j for j, h in GAME_COLORS.items() if h == rgb]
        j = (sorted(same, key=lambda j: (j < 16, j))[0]) if same else nearest(rgb)
        swaps[(i, rgb)] = j
        out[p] = j
    return out, swaps


def import_scene(path, file=None, quiet=False):
    """Take the model of a scene back to the game. Returns True if it changed."""
    rel, notes = scene_model(path, file)
    xs = [p[0] for p in rel]; ys = [p[1] for p in rel]; zs = [p[2] for p in rel]
    span = max(max(xs) - min(xs), max(ys) - min(ys), max(zs) - min(zs)) + 1
    if span > 256:
        raise SystemExit(f"{path}: o modelo passou de 256 voxels de um lado ({span}); o jogo não lê.")
    before = current(path)
    for n in notes:
        print(f"  aviso: {n}")
    if rel == before:
        if not quiet:
            print(f"{path}: nada mudou em relação ao que o jogo tem.")
        return False
    name = path.split("/", 1)[1]
    write_model(rel, name, edited_file(path))
    write_model(rel, name, game_file(path))
    reg = load_registry()
    entry = reg["modelos"].get(path, {})
    stamp = now()
    entry.setdefault("primeira_edicao", stamp)
    entry["editado_em"] = stamp
    entry["edicoes"] = entry.get("edicoes", 0) + 1
    entry["voxels"] = sum(1 for i in rel.values() if i != PIVOT)
    gen = generated_rel(path)
    entry["gerado_hash"] = model_hash(gen) if gen is not None else None
    reg["modelos"][path] = entry
    reg["historico"].append({"quando": stamp, "modelo": path, "acao": "editado"})
    save_registry(reg)
    added = sum(1 for p in rel if p not in before)
    removed = sum(1 for p in before if p not in rel)
    recolored = sum(1 for p in rel if p in before and before[p] != rel[p])
    print(f"{path}: voltou para o jogo ({added} voxels novos, {removed} tirados, {recolored} repintados).")
    print(f"  jogo: {shown(game_file(path))}")
    print(f"  sua versão (vale mais que a do gerador): {shown(edited_file(path))}")
    return True


def scene_pending(path):
    """True if the scene's model differs from what the game has (an edit not taken back yet)."""
    if not os.path.exists(scene_file(path)):
        return False
    try:
        rel, _notes = scene_model(path)
    except SystemExit:
        return True
    return rel != current(path)


# ============================================================================ commands

def cmd_abrir(args):
    paths = []
    if args.todos:
        paths = all_paths()
    elif args.grupo:
        paths = [p for p in all_paths() if p.split("/")[0] == args.grupo]
        if not paths:
            raise SystemExit(f"Não há modelos no grupo '{args.grupo}'.")
    for n in args.modelos:
        paths.append(resolve(n))
    if not paths:
        raise SystemExit("Diga qual modelo abrir (ex.: furniture/chest), ou --todos, ou --grupo furniture.")
    pal = scene_palette()
    made, kept = 0, []
    for path in paths:
        if os.path.exists(scene_file(path)) and not args.descartar and scene_pending(path):
            kept.append(path)
            continue
        objects, piv = build_scene(path)
        os.makedirs(os.path.dirname(scene_file(path)), exist_ok=True)
        voxfile.write_scene(scene_file(path), objects, LAYERS, pal)
        with open(sidecar_file(path), "w", encoding="utf-8", newline="\n") as f:
            json.dump({"modelo": path, "feita_em": now(), "origem": "referencias", "pivo_cena": list(piv),
                       "escala": scale_of(path)}, f, ensure_ascii=False, indent=2)
        made += 1
    if len(paths) == 1 and made:
        f = scene_file(paths[0])
        print(f"Cena pronta: {f}")
        print("Abra no MagicaVoxel, edite o objeto MODELO, salve (Ctrl+S) e rode:")
        print(f"  python Tools/voxart/voxedit.py voltar {paths[0]}")
        if args.magica:
            open_magica(f)
    elif made:
        print(f"{made} cenas em {SCENES}")
    for path in kept:
        print(f"{path}: a cena tem mudanças que ainda não voltaram para o jogo; deixei como está. "
              f"Rode 'voltar {path}' ou 'abrir {path} --descartar'.")


def magica_exe():
    env = os.environ.get("MAGICAVOXEL")
    if env and os.path.exists(env):
        return env
    cfg = os.path.join(HERE, "magicavoxel.txt")
    if os.path.exists(cfg):
        with open(cfg, encoding="utf-8") as f:
            p = f.read().strip().strip('"')
        if os.path.exists(p):
            return p
    return None


def open_magica(file):
    exe = magica_exe()
    if not exe:
        print("(Não sei onde está o MagicaVoxel: ponha o caminho do MagicaVoxel.exe em "
              "Tools/voxart/magicavoxel.txt para eu abrir a cena sozinho.)")
        return
    subprocess.Popen([exe, file], cwd=os.path.dirname(exe))


def cmd_voltar(args):
    paths = [resolve(n) for n in args.modelos]
    if args.todos:
        paths += [p for p in scene_paths() if scene_pending(p)]
        if not paths:
            print("Nenhuma cena tem mudanças para voltar.")
    if not paths:
        raise SystemExit("Diga qual modelo voltar (ex.: furniture/chest), ou --todos.")
    for path in paths:
        import_scene(path)


def scene_paths():
    out = []
    for d, _dirs, files in os.walk(SCENES):
        rel_dir = os.path.relpath(d, SCENES).replace("\\", "/")
        if rel_dir.startswith("_"):      # _anteriores: older scenes kept aside
            continue
        for f in files:
            if f.endswith(".vox") and rel_dir != ".":
                out.append(f"{rel_dir}/{f[:-4]}")
    return sorted(out)


def cmd_vigiar(args):
    print(f"Vigiando {SCENES}: cada vez que você salvar uma cena no MagicaVoxel, o modelo volta para o jogo.")
    print("(No Unity, o modelo novo aparece quando a janela do Unity volta ao foco. Ctrl+C para parar.)")
    seen = {}
    for path in scene_paths():
        seen[path] = os.path.getmtime(scene_file(path))
    while True:
        time.sleep(args.intervalo)
        for path in scene_paths():
            f = scene_file(path)
            try:
                m = os.path.getmtime(f)
            except OSError:
                continue
            if seen.get(path) == m:
                continue
            time.sleep(0.4)  # let the editor finish writing
            seen[path] = os.path.getmtime(f)
            try:
                import_scene(path, quiet=True)
            except SystemExit as e:
                print(f"{path}: {e}")
            except Exception as e:  # keep watching whatever happens to one file
                print(f"{path}: não consegui ler a cena ({e})")


def cmd_estado(args):
    reg = load_registry()
    paths = all_paths()
    if args.filtro:
        paths = [p for p in paths if args.filtro in p]
    rows = []
    for path in paths:
        entry = reg["modelos"].get(path)
        edited = os.path.exists(edited_file(path))
        flags = []
        if edited:
            state = f"editado por você em {show_date(entry.get('editado_em')) if entry else '?'}"
            if entry and entry.get("edicoes", 1) > 1:
                state += f" ({entry['edicoes']} vezes)"
            gen = generated_rel(path)
            if gen is not None and entry and entry.get("gerado_hash") and model_hash(gen) != entry["gerado_hash"]:
                flags.append("o gerador (Claude) mudou este modelo depois da sua edição; a sua versão continua valendo")
            if os.path.exists(game_file(path)) and read_model(game_file(path)) != read_model(edited_file(path)):
                flags.append("o jogo está com outra versão; rode 'voltar' ou o build.py")
        else:
            state = "feito pelo Claude (gerador), você ainda não mexeu" if path in generated() else "só o arquivo do jogo"
        if scene_pending(path):
            flags.append("a cena tem mudanças que ainda não voltaram para o jogo")
        rows.append((path, edited, state, flags, entry.get("editado_em") if entry else ""))
    shown = rows if args.todos or args.filtro else [r for r in rows if r[1] or r[3]]
    shown.sort(key=lambda r: (not r[1], -datetime.datetime.fromisoformat(r[4]).timestamp() if r[4] else 0, r[0]))
    for path, _e, state, flags, _d in shown:
        print(f"{path:44} {state}")
        for fl in flags:
            print(f"{'':44}   ! {fl}")
    n_edit = sum(1 for r in rows if r[1])
    print()
    print(f"{len(rows)} modelo{'s' if len(rows) != 1 else ''}: {n_edit} editado{'s' if n_edit != 1 else ''} por você, "
          f"{len(rows) - n_edit} como o Claude fez.")
    last = [h for h in reg["historico"] if h["acao"] == "editado"]
    if last:
        h = last[-1]
        print(f"Sua última edição: {h['modelo']} em {show_date(h['quando'])}.")
    if not (args.todos or args.filtro):
        print("('estado --todos' lista todos; 'estado furniture' filtra pelo nome.)")


def cmd_desfazer(args):
    path = resolve(args.modelo)
    if not os.path.exists(edited_file(path)):
        raise SystemExit(f"{path} não tem edição sua para desfazer.")
    gen = generated().get(path)
    stamp = datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
    keep = os.path.join(EDITED, "_desfeitos", *path.split("/")) + f"-{stamp}.vox"
    os.makedirs(os.path.dirname(keep), exist_ok=True)
    shutil.move(edited_file(path), keep)
    if gen is not None:
        gen.save(game_file(path))
    for f in (scene_file(path), sidecar_file(path)):   # the scene held the edit undone
        if os.path.exists(f):
            os.remove(f)
    reg = load_registry()
    reg["modelos"].pop(path, None)
    reg["historico"].append({"quando": now(), "modelo": path, "acao": "desfeito"})
    save_registry(reg)
    print(f"{path}: voltou a ser o modelo do gerador. Sua versão ficou guardada em {shown(keep)}.")


def main(argv=None):
    ap = argparse.ArgumentParser(prog="voxedit.py", description="Editar modelos do Aconchego no MagicaVoxel, com referências de escala.")
    sub = ap.add_subparsers(dest="cmd", required=True)
    a = sub.add_parser("abrir", help="monta a cena de um modelo com as referências")
    a.add_argument("modelos", nargs="*", help="ex.: furniture/chest (ou só chest)")
    a.add_argument("--todos", action="store_true", help="uma cena para cada modelo do jogo")
    a.add_argument("--grupo", help="todos de um grupo (furniture, items, villager, ...)")
    a.add_argument("--descartar", action="store_true", help="refaz a cena mesmo se ela tiver mudanças que não voltaram")
    a.add_argument("--magica", action="store_true", help="abre a cena no MagicaVoxel")
    a.set_defaults(func=cmd_abrir)
    v = sub.add_parser("voltar", help="leva o modelo editado de volta para o jogo")
    v.add_argument("modelos", nargs="*")
    v.add_argument("--todos", action="store_true", help="todas as cenas com mudanças")
    v.set_defaults(func=cmd_voltar)
    w = sub.add_parser("vigiar", help="volta os modelos sozinho a cada vez que você salva uma cena")
    w.add_argument("--intervalo", type=float, default=1.0)
    w.set_defaults(func=cmd_vigiar)
    e = sub.add_parser("estado", help="quais modelos você editou e quando")
    e.add_argument("filtro", nargs="?")
    e.add_argument("--todos", action="store_true")
    e.set_defaults(func=cmd_estado)
    d = sub.add_parser("desfazer", help="joga fora sua edição e volta ao modelo do gerador")
    d.add_argument("modelo")
    d.set_defaults(func=cmd_desfazer)
    args = ap.parse_args(argv)
    try:
        sys.stdout.reconfigure(encoding="utf-8")
    except AttributeError:
        pass
    args.func(args)


if __name__ == "__main__":
    main()
