"""The game's item icons, drawn from the items' own voxel models.

Writes Assets/Game/Client/Resources/Sprites/itemicons/<item>.png for every name in the Item
enum (Colony.cs), lower-cased, which Cozy.ItemIcon uses before its old tinted sprites: tools
stand upright, as in the wiki. A .meta is written only for a new icon (point filtering, no
mipmaps, no compression), so the icons keep their guids when redrawn.

    python Tools/voxart/itemicons.py
"""
import os
import re
import uuid

import icons
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
ENUM = os.path.join(ROOT, "Assets", "Game", "Voxels", "Construction", "Colony.cs")
OUT = os.path.join(ROOT, "Assets", "Game", "Client", "Resources", "Sprites", "itemicons")
SIZE = 64

META = """fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 0
    sRGBTexture: 1
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 0
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  lightmap: 0
  compressionQuality: 50
  spriteMode: 0
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsToUnits: 100
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 1
  alphaIsTransparency: 1
  spriteTessellationMethod: 0
  spriteTessellationDetail: -1
  spriteGeometrySubdivision: -1
  textureType: 0
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings:
  - serializedVersion: 4
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 0
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    customData:
    physicsShape: []
    bones: []
    spriteID:
    internalID: 0
    vertices: []
    indices:
    edges: []
    weights: []
    secondaryTextures: []
    spriteCustomMetadata:
      entries: []
    nameFileIdTable: {{}}
  mipmapLimitGroupName:
  pSDRemoveMatte: 0
  userData:
  assetBundleName:
  assetBundleVariant:
"""


def fill(img, pad=1):
    """The picture cropped to the item and scaled to fill the icon's square (a thin tool as tall
    as the icon), drawn large first so the scaling down keeps it crisp."""
    l, t, r, b = img.getbbox()
    side = max(r - l, b - t)
    cx, cy = (l + r) / 2, (t + b) / 2
    box = (round(cx - side / 2), round(cy - side / 2), round(cx + side / 2), round(cy + side / 2))
    sq = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    sq.paste(img.crop(box), (0, 0))
    inner = SIZE - 2 * pad
    out = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    out.alpha_composite(sq.resize((inner, inner), Image.LANCZOS), (pad, pad))
    return out


def item_names():
    """The Item enum's names, in order."""
    with open(ENUM, encoding="utf-8") as f:
        s = f.read()
    a = s.index("public enum Item : byte")
    body = re.sub(r"///.*", "", s[a:s.index("}", a)])
    return re.findall(r"(\w+)\s*=\s*\d+", body)


def main():
    os.makedirs(OUT, exist_ok=True)
    folder = OUT + ".meta"
    if not os.path.exists(folder):
        with open(folder, "w", encoding="utf-8", newline="\n") as f:
            f.write(f"fileFormatVersion: 2\nguid: {uuid.uuid4().hex}\nfolderAsset: yes\nDefaultImporter:\n"
                    "  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n")
    names = item_names()
    tmp = os.path.join(OUT, "_render")
    for name in names:
        dest = os.path.join(OUT, name.lower() + ".png")
        # An icon of another size is an approved drawing (Modelos-Astra/sprites): never redrawn.
        if os.path.exists(dest) and Image.open(dest).size != (SIZE, SIZE):
            continue
        path = icons.wiki_icons(tmp, [name], [], size=SIZE * 4)[0]
        fill(Image.open(path).convert("RGBA")).save(dest)
        os.remove(path)
        meta = dest + ".meta"
        if not os.path.exists(meta):
            with open(meta, "w", encoding="utf-8", newline="\n") as f:
                f.write(META.format(guid=uuid.uuid4().hex))
    os.rmdir(tmp)
    print(f"{len(names)} item icons written to {OUT}")


if __name__ == "__main__":
    main()
