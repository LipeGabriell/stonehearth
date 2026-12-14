"""
MagicaVoxel scenes (.vox with several objects): read and write the scene graph, so a model can
be edited beside references (a villager, a piece of house, a block grid) and taken back alone.

Coordinates here are MagicaVoxel's: z is up and models face -y. An object's voxels are stored
in its own box (0..size-1); its place in the scene is the translation of its transform node, which
MagicaVoxel applies to the box's centre (size // 2 on each axis). A rotation (the "_r" byte) turns
the box about that centre.

The game's own model files (one model, no scene) are written by voxlib.Model.save; read_scene also
reads those (as one object at the origin).
"""
import struct

# ---------------------------------------------------------------------------- rotation byte


def rot_matrix(r):
    """The 3x3 matrix (rows) of a MagicaVoxel rotation byte."""
    i0 = r & 3
    i1 = (r >> 2) & 3
    i2 = 3 - i0 - i1
    if i0 > 2 or i1 > 2 or i0 == i1 or i2 not in (0, 1, 2):
        raise ValueError(f"rotação inválida no arquivo: {r}")
    m = [[0, 0, 0], [0, 0, 0], [0, 0, 0]]
    m[0][i0] = -1 if r & 16 else 1
    m[1][i1] = -1 if r & 32 else 1
    m[2][i2] = -1 if r & 64 else 1
    return m


def rot_byte(m):
    """The rotation byte of a 3x3 signed permutation matrix (rows)."""
    i0 = next(i for i in range(3) if m[0][i])
    i1 = next(i for i in range(3) if m[1][i])
    i2 = next(i for i in range(3) if m[2][i])
    return i0 | (i1 << 2) | (16 if m[0][i0] < 0 else 0) | (32 if m[1][i1] < 0 else 0) | (64 if m[2][i2] < 0 else 0)


IDENTITY = ((1, 0, 0), (0, 1, 0), (0, 0, 1))


def mat_mul(a, b):
    return tuple(tuple(sum(a[i][k] * b[k][j] for k in range(3)) for j in range(3)) for i in range(3))


def mat_vec(m, v):
    return tuple(sum(m[i][k] * v[k] for k in range(3)) for i in range(3))


def transpose(m):
    return tuple(tuple(m[j][i] for j in range(3)) for i in range(3))


# ---------------------------------------------------------------------------- reading

def _read_string(d, p):
    n = struct.unpack_from("<i", d, p)[0]
    return d[p + 4:p + 4 + n].decode("utf-8", "replace"), p + 4 + n


def _read_dict(d, p):
    n = struct.unpack_from("<i", d, p)[0]
    p += 4
    out = {}
    for _ in range(n):
        k, p = _read_string(d, p)
        v, p = _read_string(d, p)
        out[k] = v
    return out, p


class Obj:
    """One placed object of a scene: a model (its voxels in its own box) and where it sits."""

    def __init__(self, model, size, voxels, name="", layer=0, hidden=False, rot=IDENTITY, trans=(0, 0, 0)):
        self.model = model        # index of the model in the file (instances share it)
        self.size = size
        self.voxels = voxels      # {(x, y, z): colour index}, in the model's box
        self.name = name
        self.layer = layer
        self.hidden = hidden
        self.rot = rot            # 3x3, applied about the box's centre
        self.trans = trans

    def world(self):
        """The voxels in scene coordinates: {(x, y, z): colour index}."""
        half = tuple(s // 2 for s in self.size)
        out = {}
        for p, col in self.voxels.items():
            q = mat_vec(self.rot, (p[0] - half[0], p[1] - half[1], p[2] - half[2]))
            out[(q[0] + self.trans[0], q[1] + self.trans[1], q[2] + self.trans[2])] = col
        return out


class Scene:
    def __init__(self):
        self.models = []          # [(size, {(x, y, z): index})]
        self.objects = []         # [Obj]
        self.layers = {}          # id -> {"name":, "hidden":}
        self.palette = None       # [(r, g, b, a)] for indices 1..255 (entry k is index k + 1), or None


def read_scene(path):
    with open(path, "rb") as f:
        d = f.read()
    if d[:4] != b"VOX ":
        raise ValueError(f"{path}: não é um arquivo .vox do MagicaVoxel")
    sc = Scene()
    nodes = {}
    size = None
    p = 8
    if d[p:p + 4] != b"MAIN":
        raise ValueError(f"{path}: arquivo .vox sem bloco MAIN")
    p += 12
    while p + 12 <= len(d):
        cid = d[p:p + 4]
        n, ch = struct.unpack_from("<ii", d, p + 4)
        b = p + 12
        if cid == b"SIZE":
            size = struct.unpack_from("<iii", d, b)
        elif cid == b"XYZI":
            k = struct.unpack_from("<i", d, b)[0]
            vox = {}
            for i in range(k):
                x, y, z, c = d[b + 4 + 4 * i:b + 8 + 4 * i]
                vox[(x, y, z)] = c
            sc.models.append((size, vox))
        elif cid == b"nTRN":
            nid = struct.unpack_from("<i", d, b)[0]
            attrs, q = _read_dict(d, b + 4)
            child, _reserved, layer, frames = struct.unpack_from("<iiii", d, q)
            q += 16
            frame = {}
            for i in range(frames):
                fr, q = _read_dict(d, q)
                if i == 0:
                    frame = fr
            nodes[nid] = ("T", attrs, child, layer, frame)
        elif cid == b"nGRP":
            nid = struct.unpack_from("<i", d, b)[0]
            attrs, q = _read_dict(d, b + 4)
            k = struct.unpack_from("<i", d, q)[0]
            kids = list(struct.unpack_from(f"<{k}i", d, q + 4)) if k else []
            nodes[nid] = ("G", attrs, kids)
        elif cid == b"nSHP":
            nid = struct.unpack_from("<i", d, b)[0]
            attrs, q = _read_dict(d, b + 4)
            k = struct.unpack_from("<i", d, q)[0]
            q += 4
            ids = []
            for _ in range(k):
                ids.append(struct.unpack_from("<i", d, q)[0])
                _m, q = _read_dict(d, q + 4)
            nodes[nid] = ("S", attrs, ids)
        elif cid == b"LAYR":
            lid = struct.unpack_from("<i", d, b)[0]
            attrs, _q = _read_dict(d, b + 4)
            sc.layers[lid] = {"name": attrs.get("_name", ""), "hidden": attrs.get("_hidden", "0") == "1"}
        elif cid == b"RGBA":
            sc.palette = [tuple(d[b + 4 * i:b + 4 * i + 4]) for i in range(255)]
        p = b + n + ch

    if not nodes:
        # A plain model file (as the game's): every model is an object at the origin.
        for i, (s, v) in enumerate(sc.models):
            sc.objects.append(Obj(i, s, v, trans=tuple(x // 2 for x in s)))
        return sc

    def walk(nid, rot, trans, name, layer, hidden):
        node = nodes.get(nid)
        if node is None:
            return
        if node[0] == "T":
            _k, attrs, child, lyr, frame = node
            r = rot_matrix(int(frame["_r"])) if "_r" in frame else IDENTITY
            t = tuple(int(v) for v in frame["_t"].split()) if "_t" in frame else (0, 0, 0)
            # parent ∘ this: x -> rot (r x + t) + trans
            nt = mat_vec(rot, t)
            walk(child, mat_mul(rot, r), (nt[0] + trans[0], nt[1] + trans[1], nt[2] + trans[2]),
                 attrs.get("_name", name), lyr if lyr >= 0 else layer,
                 hidden or attrs.get("_hidden", "0") == "1")
        elif node[0] == "G":
            for kid in node[2]:
                walk(kid, rot, trans, name, layer, hidden)
        else:
            for mid in node[2]:
                s, v = sc.models[mid]
                sc.objects.append(Obj(mid, s, v, name=name, layer=layer, hidden=hidden, rot=rot, trans=trans))

    walk(0, IDENTITY, (0, 0, 0), "", 0, False)
    return sc


# ---------------------------------------------------------------------------- writing

def _chunk(cid, content, children=b""):
    return cid + struct.pack("<ii", len(content), len(children)) + content + children


def _string(s):
    b = s.encode("utf-8")
    return struct.pack("<i", len(b)) + b


def _dict(d):
    out = struct.pack("<i", len(d))
    for k, v in d.items():
        out += _string(k) + _string(str(v))
    return out


def split(voxels, limit=256):
    """Pieces of at most limit voxels a side: [(min corner, {(x, y, z): index} from that corner)]."""
    pieces = {}
    lo = tuple(min(p[i] for p in voxels) for i in range(3))
    for (x, y, z), col in voxels.items():
        key = ((x - lo[0]) // limit, (y - lo[1]) // limit, (z - lo[2]) // limit)
        pieces.setdefault(key, {})[(x, y, z)] = col
    out = []
    for key in sorted(pieces):
        part = pieces[key]
        mn = tuple(min(p[i] for p in part) for i in range(3))
        out.append((mn, {(x - mn[0], y - mn[1], z - mn[2]): c for (x, y, z), c in part.items()}))
    return out


def write_scene(path, objects, layers, palette):
    """
    objects: [{"name", "layer", "voxels": {(x, y, z): index} in scene coordinates, "hidden": bool,
               "instances": [(dx, dy, dz), ...] extra copies of the same model, moved by these}]
             Objects larger than 256 voxels a side are cut into pieces.
    layers:  [(name, hidden)] by id.
    palette: {index: "RRGGBB"} for 1..255.
    """
    models = []      # (size, {local: index})
    placements = []  # (model index, name, layer, hidden, translation)
    for o in objects:
        if not o["voxels"]:
            continue
        pieces = split(o["voxels"])
        for k, (mn, local) in enumerate(pieces):
            size = tuple(max(p[i] for p in local) + 1 for i in range(3))
            mi = len(models)
            models.append((size, local))
            name = o["name"] if len(pieces) == 1 else f"{o['name']} ({k + 1})"
            t = tuple(mn[i] + size[i] // 2 for i in range(3))
            placements.append((mi, name, o.get("layer", 0), o.get("hidden", False), t))
            for j, (dx, dy, dz) in enumerate(o.get("instances", [])):
                placements.append((mi, f"{name} - copia {j + 1}", o.get("instance_layer", o.get("layer", 0)),
                                   o.get("hidden", False), (t[0] + dx, t[1] + dy, t[2] + dz)))

    body = b""
    for size, local in models:
        body += _chunk(b"SIZE", struct.pack("<iii", *size))
        xyzi = bytearray(struct.pack("<i", len(local)))
        for (x, y, z), col in local.items():
            xyzi += bytes((x, y, z, col))
        body += _chunk(b"XYZI", bytes(xyzi))

    # Scene graph: root transform 0 -> group 1 -> (transform, shape) per placement.
    kids = [2 + 2 * k for k in range(len(placements))]
    body += _chunk(b"nTRN", struct.pack("<i", 0) + _dict({}) + struct.pack("<iiii", 1, -1, -1, 1) + _dict({}))
    body += _chunk(b"nGRP", struct.pack("<i", 1) + _dict({}) + struct.pack("<i", len(kids)) + b"".join(struct.pack("<i", k) for k in kids))
    for k, (mi, name, layer, hidden, t) in enumerate(placements):
        tid, sid = 2 + 2 * k, 3 + 2 * k
        attrs = {"_name": name}
        if hidden:
            attrs["_hidden"] = "1"
        body += _chunk(b"nTRN", struct.pack("<i", tid) + _dict(attrs) + struct.pack("<iiii", sid, -1, layer, 1)
                       + _dict({"_t": f"{t[0]} {t[1]} {t[2]}"}))
        body += _chunk(b"nSHP", struct.pack("<i", sid) + _dict({}) + struct.pack("<i", 1) + struct.pack("<i", mi) + _dict({}))
    for lid, (name, hidden) in enumerate(layers):
        body += _chunk(b"LAYR", struct.pack("<i", lid) + _dict({"_name": name, "_hidden": "1" if hidden else "0"}) + struct.pack("<i", -1))
    rgba = bytearray()
    for i in range(1, 257):  # entry k is index k + 1; the 256th entry is unused
        h = palette.get(i, "000000")
        rgba += bytes((int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), 255))
    body += _chunk(b"RGBA", bytes(rgba))
    with open(path, "wb") as f:
        f.write(b"VOX " + struct.pack("<i", 150) + _chunk(b"MAIN", b"", body))
    return path
