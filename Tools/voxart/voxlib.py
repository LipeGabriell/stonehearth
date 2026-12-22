"""
Tiny voxel-art toolkit for Aconchego: a shared cozy palette, a Model you paint with boxes,
and a MagicaVoxel .vox writer. Models are authored in the game's axes (x right, y up,
z forward = the way the model faces) in model voxels of a tenth of a block.

Files open in MagicaVoxel: there the model faces -y (towards the default camera), z is up.
The pivot (the point the game rotates and places the model by) is a voxel painted with the
PIVOT colour (palette index 255); the importer removes it and fills its place from the
neighbours, so it can sit inside the model.
"""
import os
import struct

# ---------------------------------------------------------------------------- palette
#
# Indices 1..15 are swappable slots: the game repaints them per villager (skin, hair,
# clothes). Their colours here are only defaults so files look right in an editor.
# From 16 on the colours are fixed, all from the game's cozy palette.

SLOTS = [
    ("SKIN", "E3B48C"), ("SKIN_SHADE", "C99A74"), ("SKIN_BLUSH", "E39A8C"),
    ("HAIR", "6B4426"), ("HAIR_SHADE", "553520"), ("HAIR_LIGHT", "8A5A34"),
    ("SHIRT", "93AF7F"), ("SHIRT_SHADE", "7A9668"), ("SHIRT_LIGHT", "A9C295"),
    ("PANTS", "5E5446"), ("PANTS_SHADE", "4C4438"),
    ("CLOTH", "D38B6A"), ("CLOTH_SHADE", "B8735A"), ("CLOTH_LIGHT", "E0A486"),
    ("EYE", "4B3B2C"),
]

FIXED = [
    ("INK", "4B3B2C"), ("PAPER", "FBF6EC"), ("CREAM", "F5ECDA"), ("CREAM_SHADE", "E9DCC2"),
    ("MOUTH", "B86E5E"),
    ("BOOT", "5A4230"), ("BOOT_SHADE", "463324"), ("BELT", "7A5A3E"), ("BUCKLE", "E6B867"),
    ("LEATHER", "9C6B48"), ("LEATHER_SHADE", "835838"),
    ("DENIM", "5B7393"), ("DENIM_SHADE", "4A5F7B"),
    ("WHITE", "FAF6EE"), ("WHITE_SHADE", "E6DED0"),
    ("WOOD_LIGHT", "AC8152"), ("WOOD", "8F6942"), ("WOOD_DARK", "6E4F33"), ("WOOD_DEEP", "553B27"),
    ("METAL_LIGHT", "D6D9DC"), ("METAL", "B4B8BD"), ("METAL_DARK", "8C9196"),
    ("HONEY", "E6B867"), ("HONEY_DARK", "C99A4E"),
    ("TERRACOTTA", "D38B6A"), ("TERRACOTTA_DARK", "B2483C"),
    ("SAGE", "93AF7F"), ("SAGE_DARK", "6E8C5C"),
    ("BERRY", "B76E86"), ("BERRY_DARK", "8E4E66"),
    # Crops: carrot, turnip, corn, pumpkin, flax and the dye flower.
    ("CARROT", "E58A3E"), ("TURNIP", "EFE6D6"), ("TURNIP_TOP", "A86AA0"),
    ("CORN", "F0C850"), ("CORN_HUSK", "B8C27A"), ("PUMPKIN", "E08A34"), ("PUMPKIN_DARK", "C06E24"),
    ("FLAX_FLOWER", "8AA6D8"), ("DYE_FLOWER", "C0466E"),
    ("SKY", "8DB4C8"), ("SKY_DARK", "6E94A8"),
    ("STRAW", "E3C77E"), ("STRAW_SHADE", "C9AC62"), ("STRAW_LIGHT", "F0DA9C"),
    ("PLUM", "7E5E9C"), ("PLUM_DARK", "5C4474"),
    ("STONE_LIGHT", "B0B6BF"), ("STONE", "969CA3"), ("STONE_DARK", "7A7E85"),
    ("LEAF", "7EB05C"), ("LEAF_DARK", "5E8C46"), ("LEAF_LIGHT", "9CC77A"),
    ("WHEAT", "E8C770"), ("WHEAT_DARK", "C9A54E"),
    ("CRUST", "C98A4E"), ("BREAD", "EBC58C"),
    ("FLAME_1", "FFE7A0"), ("FLAME_2", "F7B65A"), ("FLAME_3", "E5793F"),
    ("ASH", "6B625A"), ("CHARCOAL", "3F3934"),
    ("FUR", "A9825A"), ("FUR_LIGHT", "C9A47E"), ("FUR_CREAM", "EFE2CC"), ("FUR_DARK", "7A5A3E"),
    ("ROSE", "E39AA8"), ("NOSE", "4B3B2C"),
    ("CLAY", "C47A5A"), ("CLAY_DARK", "A0604A"),
    ("FLOUR", "F6EFE2"), ("SACK", "D8C39C"), ("SACK_SHADE", "BBA67E"),
    # Flora: oak greens in steps, pine blue-greens, bark.
    ("OAK", "4E8646"), ("OAK_DARK", "365F35"), ("OAK_DEEP", "2E5230"), ("OAK_LIGHT", "75A95B"),
    ("PINE", "47755B"), ("PINE_DARK", "294C3E"), ("PINE_LIGHT", "659477"),
    ("PINE_B", "4F8268"), ("PINE_B_DARK", "2F5848"), ("PINE_B_LIGHT", "6FA088"),   # a fairer pine
    ("BARK", "6E5038"), ("BARK_DARK", "543C2A"), ("BARK_LIGHT", "8A6848"),
    # Birch (white bark with dark bands, light airy leaves), apple and orange trees and fruit.
    ("BIRCH_BARK", "E4DDCD"), ("BIRCH_DARK", "403A33"),
    ("BIRCH_LEAF", "93BC5E"), ("BIRCH_LEAF_LIGHT", "B5D47C"), ("BIRCH_LEAF_DARK", "729A48"),
    ("APPLE_LEAF", "5C9C46"), ("APPLE_LEAF_LIGHT", "82B965"), ("APPLE_LEAF_DARK", "3E7135"),
    ("APPLE_RED", "C8433A"), ("APPLE_RED_DARK", "962E2A"),
    ("ORANGE_LEAF", "477C40"), ("ORANGE_LEAF_LIGHT", "649653"), ("ORANGE_LEAF_DARK", "2D5630"),
    ("ORANGE_FRUIT", "EE9432"), ("ORANGE_FRUIT_DARK", "C8701E"),
    # Ore, the same colours as the ore blocks in the rock.
    ("COAL", "38363C"), ("COAL_LIGHT", "57555E"),
    ("COPPER_ORE", "5CA68E"), ("COPPER_ORE_DARK", "3F806C"),
    ("IRON_ORE", "B05E46"), ("IRON_ORE_DARK", "874431"),
    ("GOLD_ORE", "ECBE42"), ("GOLD_ORE_LIGHT", "F8DC84"),
    ("TIN_ORE", "A8B6AA"), ("TIN_ORE_DARK", "8A988C"), ("SILVER_ORE", "D6DEE8"), ("SILVER_ORE_DARK", "AEB8C6"),
    ("BRONZE", "C49252"), ("BRONZE_DARK", "9C7040"),
    # Items in the Stonehearth manner (Tools/voxart/GUIA-ESTILO-ITENS.md): a blue-grey iron (never a
    # neutral grey), a red-brown leather for straps and bindings, the dark foot of a loaf.
    ("IRON_LIGHT", "B3BECB"), ("IRON", "8A97A8"), ("IRON_DARK", "687385"), ("IRON_DEEP", "4E5767"),
    ("STRAP", "8A4A36"), ("STRAP_DARK", "6E392B"), ("CRUST_DARK", "A86C3A"),
    # Water in fountains and wells: a clear blue, its light catching the falls, its depth.
    ("WATER", "5DA9D6"), ("WATER_LIGHT", "9BD3EE"), ("WATER_DEEP", "3D85B8"),
    # A warm grey stone for the cook's oven, and slate for a stone chest.
    ("STONE_WARM_LIGHT", "D2CFBD"), ("STONE_WARM_PALE", "B9B6A4"), ("STONE_WARM_MID", "9E9B8C"),
    ("STONE_WARM", "8A877A"), ("STONE_WARM_DARK", "5E5B52"),
    ("SLATE_LIGHT", "80848C"), ("SLATE", "676B73"), ("SLATE_DARK", "4E525A"),
    # Stones a shade either side of the plain stone, for a wall's odd stones.
    ("STONE_SOFT_LIGHT", "A3A9B1"), ("STONE_SOFT_DARK", "888D94"),
    ("FARM_SOIL", "8E6647"), ("FARM_SOIL_LIGHT", "9C7452"),          # the ridges of a tilled field
    # Lote 7 (lavoura aprovada, lavoura.py): as cores das culturas que a paleta não tinha perto.
    ("CROP_LEAF_LIGHT", "ACCB55"),
    ("CROP_WHEAT_STEM", "C48735"), ("CROP_WHEAT", "F1AB40"), ("CROP_WHEAT_TIP", "FFDA68"),
    ("CROP_CORN", "FFBA27"),
    ("CROP_CARROT_DARK", "E56019"), ("CROP_CARROT", "FF8E23"), ("CROP_CARROT_LIGHT", "FFAF36"),
    ("CROP_TURNIP", "AC5088"), ("CROP_TURNIP_LIGHT", "D67BA0"),
    ("CROP_PUMPKIN_GREEN", "83AE38"), ("CROP_PUMPKIN_GREEN_LIGHT", "A9C241"),
    ("CROP_PUMPKIN", "EE8520"), ("CROP_PUMPKIN_LIGHT", "FFB32C"), ("CROP_PUMPKIN_STEM", "925021"),
    ("CROP_FLAX", "426FDE"), ("CROP_FLAX_LIGHT", "83BBFF"), ("CROP_FLAX_PALE", "D0E8FF"),
    ("CROP_DYE", "C22A60"), ("CROP_DYE_LIGHT", "F4608F"),
    # Adendo H4 (h4.py): Druida A2 e as formas do Bosque A, Mago de fogo C2, dragão Rubro, a fauna da
    # floresta e do vulcão, o elemental B3 e o grande guardião B8. Cada cor do estudo é ela mesma ou a
    # vizinha da paleta a até 9 em cada canal (as mais usadas ficam exatas); a paleta chega a 238 (240
    # a 246 são do editor de referências).
    ("H4_193E31", "193E31"), ("H4_1A6651", "1A6651"), ("H4_20171A", "20171A"), ("H4_207957", "207957"), ("H4_241E30", "241E30"),
    ("H4_263833", "263833"), ("H4_312929", "312929"), ("H4_32201C", "32201C"), ("H4_36705A", "36705A"), ("H4_39445A", "39445A"),
    ("H4_47384A", "47384A"), ("H4_508333", "508333"), ("H4_532420", "532420"), ("H4_535744", "535744"), ("H4_542433", "542433"),
    ("H4_57EDBD", "57EDBD"), ("H4_5CA451", "5CA451"), ("H4_64402B", "64402B"), ("H4_684A4D", "684A4D"), ("H4_75B5A3", "75B5A3"),
    ("H4_762D20", "762D20"), ("H4_774533", "774533"), ("H4_7D91AA", "7D91AA"), ("H4_7DFAC4", "7DFAC4"), ("H4_7EDCDC", "7EDCDC"),
    ("H4_84FFCF", "84FFCF"), ("H4_872534", "872534"), ("H4_948260", "948260"), ("H4_98B745", "98B745"), ("H4_98D979", "98D979"),
    ("H4_9F5130", "9F5130"), ("H4_A03632", "A03632"), ("H4_A06036", "A06036"), ("H4_A13025", "A13025"), ("H4_A2BBFF", "A2BBFF"),
    ("H4_A5DF54", "A5DF54"), ("H4_AB572D", "AB572D"), ("H4_B4CABB", "B4CABB"), ("H4_B4E456", "B4E456"), ("H4_B99453", "B99453"),
    ("H4_BA7844", "BA7844"), ("H4_BA7B32", "BA7B32"), ("H4_BD4428", "BD4428"), ("H4_BE905D", "BE905D"), ("H4_C72D19", "C72D19"),
    ("H4_C85922", "C85922"), ("H4_D65432", "D65432"), ("H4_E3A744", "E3A744"), ("H4_E8D8B6", "E8D8B6"), ("H4_E8EEF4", "E8EEF4"),
    ("H4_ECA258", "ECA258"), ("H4_F5C46A", "F5C46A"), ("H4_FF5421", "FF5421"), ("H4_FF6017", "FF6017"), ("H4_FF7726", "FF7726"),
    ("H4_FF7937", "FF7937"), ("H4_FF8737", "FF8737"), ("H4_FFA623", "FFA623"), ("H4_FFBF49", "FFBF49"), ("H4_FFCB81", "FFCB81"),
    ("H4_FFD44A", "FFD44A"), ("H4_FFE8BC", "FFE8BC"), ("H4_FFEA72", "FFEA72"), ("H4_FFF1CC", "FFF1CC"), ("H4_FFF5A4", "FFF5A4"),
    ("H4_FFF5B9", "FFF5B9"), ("H4_FFFFFF", "FFFFFF"),
]

PIVOT = 255
PIVOT_HEX = "FF00FF"

INDEX = {}
COLORS = {}
for i, (name, hex_) in enumerate(SLOTS):
    INDEX[name] = 1 + i
    COLORS[1 + i] = hex_
for i, (name, hex_) in enumerate(FIXED):
    INDEX[name] = 16 + i
    COLORS[16 + i] = hex_
assert 16 + len(FIXED) < PIVOT
INDEX["PIVOT"] = PIVOT
COLORS[PIVOT] = PIVOT_HEX
NAME = {i: n for n, i in INDEX.items()}


def c(name):
    """Palette index of a colour name."""
    return INDEX[name]


def write_palette_text(path):
    """The palette as text (index hex name), for the game to read."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("# Aconchego cozy palette: index hex name. 1-15 are per-villager slots.\n")
        for name, i in sorted(INDEX.items(), key=lambda kv: kv[1]):
            f.write(f"{i} {COLORS[i]} {name}\n")


# ---------------------------------------------------------------------------- model

class Model:
    def __init__(self, name):
        self.name = name
        self.v = {}  # (x, y, z) -> palette index
        self.pivot = None

    # Painting. Ranges are inclusive, in model voxels.
    def box(self, x0, y0, z0, x1, y1, z1, color):
        color = c(color) if isinstance(color, str) else color
        for x in range(min(x0, x1), max(x0, x1) + 1):
            for y in range(min(y0, y1), max(y0, y1) + 1):
                for z in range(min(z0, z1), max(z0, z1) + 1):
                    self.v[(x, y, z)] = color
        return self

    def set(self, x, y, z, color):
        self.v[(x, y, z)] = c(color) if isinstance(color, str) else color
        return self

    def clear(self, x0, y0, z0, x1, y1, z1):
        for x in range(min(x0, x1), max(x0, x1) + 1):
            for y in range(min(y0, y1), max(y0, y1) + 1):
                for z in range(min(z0, z1), max(z0, z1) + 1):
                    self.v.pop((x, y, z), None)
        return self

    def paint(self, x0, y0, z0, x1, y1, z1, color, where=None):
        """Recolour existing voxels in a box (optionally only those of a given colour)."""
        color = c(color) if isinstance(color, str) else color
        where = c(where) if isinstance(where, str) else where
        for x in range(min(x0, x1), max(x0, x1) + 1):
            for y in range(min(y0, y1), max(y0, y1) + 1):
                for z in range(min(z0, z1), max(z0, z1) + 1):
                    if (x, y, z) in self.v and (where is None or self.v[(x, y, z)] == where):
                        self.v[(x, y, z)] = color
        return self

    def speckle(self, color, chance, seed=1, where=None, only_surface=True):
        """Sprinkle a colour over some voxels, deterministically (texture)."""
        color = c(color) if isinstance(color, str) else color
        where = c(where) if isinstance(where, str) else where
        h = seed * 2654435761 & 0xFFFFFFFF
        for p in sorted(self.v):
            if where is not None and self.v[p] != where:
                continue
            if only_surface and not self.exposed(p):
                continue
            h = (h * 1103515245 + 12345 + p[0] * 73856093 ^ p[1] * 19349663 ^ p[2] * 83492791) & 0xFFFFFFFF
            if (h >> 8) % 1000 < chance * 1000:
                self.v[p] = color
        return self

    def exposed(self, p):
        x, y, z = p
        return any((x + dx, y + dy, z + dz) not in self.v
                   for dx, dy, dz in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)))

    # Material families for bevel(): base colour -> (lighter, darker).
    BEVEL = {
        "WOOD": ("WOOD_LIGHT", "WOOD_DARK"),
        "WOOD_DARK": ("WOOD", "WOOD_DEEP"),
        "WOOD_LIGHT": ("CREAM_SHADE", "WOOD"),
        "STONE": ("STONE_LIGHT", "STONE_DARK"),
        "STONE_LIGHT": ("CREAM_SHADE", "STONE"),
        "METAL": ("METAL_LIGHT", "METAL_DARK"),
        "METAL_DARK": ("METAL", "CHARCOAL"),
    }

    def bevel(self, only=None, shade=False):
        """Wear: voxels on a top edge (open above and at a side) get the lighter tone of their
        material. The style guide paints no shadows (the light makes them), so the darker bottom
        edge is only added when asked for (shade=True)."""
        light, dark = {}, {}
        for p, col in self.v.items():
            name = NAME.get(col)
            if name not in self.BEVEL or (only and name not in only):
                continue
            x, y, z = p
            side = any((x + dx, y, z + dz) not in self.v for dx, dz in ((1, 0), (-1, 0), (0, 1), (0, -1)))
            if not side:
                continue
            if (x, y + 1, z) not in self.v:
                light[p] = INDEX[self.BEVEL[name][0]]
            elif shade and (x, y - 1, z) not in self.v:
                dark[p] = INDEX[self.BEVEL[name][1]]
        self.v.update(light)
        self.v.update(dark)
        return self

    def planks(self, x0, y0, z0, x1, y1, z1, along="x", width=5, tones=("WOOD", "WOOD_LIGHT"), edge="WOOD_LIGHT"):
        """Paint boards on what is already there in a box: boards run along `along` ("x" or "z"),
        about `width` voxels wide, in two alternating tones of one wood, and the outer edge of the
        top one tone lighter (the guide's planks: a painted pattern, no relief)."""
        t0, t1 = (c(t) for t in tones)
        e = c(edge) if edge else None
        for (x, y, z), col in list(self.v.items()):
            if not (min(x0, x1) <= x <= max(x0, x1) and min(y0, y1) <= y <= max(y0, y1) and min(z0, z1) <= z <= max(z0, z1)):
                continue
            across = (z - min(z0, z1)) if along == "x" else (x - min(x0, x1))
            self.v[(x, y, z)] = t0 if (across // width) % 2 == 0 else t1
            if e is not None and (x, y + 1, z) not in self.v and (
                    x in (x0, x1) or z in (z0, z1)):
                self.v[(x, y, z)] = e
        return self

    def strap(self, x0, y0, z0, x1, y1, z1, color="METAL_DARK"):
        """A metal band two voxels wide over what is already there in a box."""
        return self.paint(x0, y0, z0, x1, y1, z1, color)

    def mirrored(self, name):
        """A copy mirrored left-right (x -> -x)."""
        m = Model(name)
        m.v = {(-x, y, z): col for (x, y, z), col in self.v.items()}
        if self.pivot:
            m.pivot = (-self.pivot[0], self.pivot[1], self.pivot[2])
        return m

    def set_pivot(self, x, y, z):
        """The game places and turns the model about this voxel's centre."""
        self.pivot = (x, y, z)
        return self

    # ------------------------------------------------------------------ writing

    def save(self, path):
        cells = dict(self.v)
        if self.pivot:
            cells[self.pivot] = PIVOT
        if not cells:
            raise ValueError(f"{self.name}: empty model")
        # Game axes -> MagicaVoxel axes, without mirroring: vox x = x, vox y = -z, vox z = y.
        pts = [(x, -z, y) for (x, y, z) in cells]
        mn = [min(p[i] for p in pts) for i in range(3)]
        mx = [max(p[i] for p in pts) for i in range(3)]
        size = [mx[i] - mn[i] + 1 for i in range(3)]
        if max(size) > 256:
            raise ValueError(f"{self.name}: larger than 256 voxels")
        xyzi = bytearray()
        for (x, y, z), col in cells.items():
            vx, vy, vz = x - mn[0], -z - mn[1], y - mn[2]
            xyzi += bytes((vx, vy, vz, col))

        def chunk(cid, content, children=b""):
            return cid + struct.pack("<ii", len(content), len(children)) + content + children

        size_chunk = chunk(b"SIZE", struct.pack("<iii", *size))
        xyzi_chunk = chunk(b"XYZI", struct.pack("<i", len(cells)) + bytes(xyzi))
        rgba = bytearray()
        for i in range(1, 257):  # file entry k holds palette index k + 1
            hex_ = COLORS.get(i, "000000") if i < 256 else "000000"
            rgba += bytes((int(hex_[0:2], 16), int(hex_[2:4], 16), int(hex_[4:6], 16), 255))
        rgba_chunk = chunk(b"RGBA", bytes(rgba))
        main = chunk(b"MAIN", b"", size_chunk + xyzi_chunk + rgba_chunk)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "wb") as f:
            f.write(b"VOX " + struct.pack("<i", 150) + main)
        return path
