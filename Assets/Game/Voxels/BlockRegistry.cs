using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace Hearth.Voxels
{
    /// <summary>Which face of a block a colour belongs to. Order matters: it is part of the palette index.</summary>
    public enum BlockFace : byte
    {
        Top = 0,
        Side = 1,
        Bottom = 2,
    }

    public struct BlockDefinition
    {
        public const byte SolidFlag = 1;
        public const byte OpaqueFlag = 2;

        public byte Flags;
        public Color32 Top;
        public Color32 Side;
        public Color32 Bottom;

        public bool IsSolid => (Flags & SolidFlag) != 0;
        public bool IsOpaque => (Flags & OpaqueFlag) != 0;
    }

    /// <summary>Immutable block table, indexed by block id. Shared read-only by Burst jobs.</summary>
    public struct BlockDefinitionsBlob
    {
        public BlobArray<BlockDefinition> Blocks;

        /// <summary>Unknown ids count as opaque so a bad id shows up as a visible block, not a hole.</summary>
        public bool IsOpaque(ushort block) => block >= Blocks.Length || Blocks[block].IsOpaque;
    }

    /// <summary>Singleton holding the block table. Owned and disposed by <see cref="BlockRegistrySystem"/>.</summary>
    public struct BlockRegistry : IComponentData
    {
        public BlobAssetReference<BlockDefinitionsBlob> Value;
    }

    /// <summary>
    /// The block set and how its colours map into the palette texture the terrain material samples.
    /// Each (block, face) pair is one texel; greedy quads point all four corners at that texel.
    /// </summary>
    public static class BlockCatalog
    {
        public const int PaletteWidth = 16;
        public const int PaletteHeight = 32;
        /// <summary>Where the strata colours start: after room for 128 blocks of three colours.</summary>
        public const int StrataBase = 384;

        public static int PaletteIndex(ushort block, BlockFace face) => block * 3 + (int)face;

        /// <summary>The side of a stratified block (rock, earth) in one of its strata bands (1, 2:
        /// lighter and darker than its plain side, which is band 0).</summary>
        public static int StrataIndex(ushort block, int band) => StrataBase + block * 2 + (band - 1);

        /// <summary>Rock and earth show horizontal strata on their sides.</summary>
        public static bool HasStrata(ushort block) =>
            block == BlockIds.Stone || block == BlockIds.StoneDark || block == BlockIds.Dirt
            || block == BlockIds.Sandstone || block == BlockIds.SandstoneDark;

        /// <summary>Which strata band a world height is in (0 plain, 1 lighter, 2 darker): the same at
        /// every place, so a band runs level along a whole cliff; bands one to three blocks thick in
        /// an uneven pattern that repeats every 13 blocks.</summary>
        public static int Band(int worldY)
        {
            // Rows 0..12: 0 0 1 1 0 0 0 2 2 1 0 0 2, two bits each.
            const uint pattern = 0b10_00_00_01_10_10_00_00_00_01_01_00_00;
            int k = ((worldY % 13) + 13) % 13;
            return (int)((pattern >> (2 * k)) & 3u);
        }

        /// <summary>Palette entries for unexplored ground: what a cave nobody has seen looks like.</summary>
        public static int UnknownIndex(BlockFace face) => PaletteWidth * PaletteHeight - 4 + (int)face;


        public static BlobAssetReference<BlockDefinitionsBlob> CreateDefault(Allocator allocator)
        {
            using var builder = new BlobBuilder(Allocator.Temp);
            ref BlockDefinitionsBlob root = ref builder.ConstructRoot<BlockDefinitionsBlob>();
            BlobBuilderArray<BlockDefinition> blocks = builder.Allocate(ref root.Blocks, BlockIds.Count);

            // Our own palette: soft, slightly desaturated colours. Grass and snow have a coloured
            // side, lighter than their top (the light shades sides darker), so each terrace's edge
            // shows a light lip, as Stonehearth's do; rock and earth sides show strata.
            var dirt = new Color32(122, 92, 64, 255);
            var sand = new Color32(224, 206, 160, 255);
            blocks[BlockIds.Air] = default;
            blocks[BlockIds.Stone] = Solid(new Color32(146, 146, 150, 255));
            blocks[BlockIds.StoneDark] = Solid(new Color32(118, 118, 126, 255));
            blocks[BlockIds.Dirt] = Solid(dirt);
            blocks[BlockIds.Grass] = Solid(new Color32(118, 172, 78, 255), new Color32(140, 190, 94, 255), dirt);
            blocks[BlockIds.GrassDark] = Solid(new Color32(100, 156, 68, 255), new Color32(122, 174, 82, 255), dirt);
            blocks[BlockIds.Sand] = Solid(sand, new Color32(210, 190, 144, 255), sand);
            blocks[BlockIds.SandDark] = Solid(new Color32(206, 186, 140, 255), new Color32(196, 176, 130, 255), sand);
            blocks[BlockIds.Sandstone] = Solid(new Color32(216, 184, 138, 255));
            blocks[BlockIds.SandstoneDark] = Solid(new Color32(192, 158, 114, 255));
            blocks[BlockIds.Snow] = Solid(new Color32(238, 242, 246, 255), new Color32(222, 228, 236, 255), dirt);
            blocks[BlockIds.ColdGrass] = Solid(new Color32(150, 178, 140, 255), new Color32(170, 194, 160, 255), dirt);
            blocks[BlockIds.Bedrock] = Solid(new Color32(52, 52, 58, 255));
            blocks[BlockIds.Planks] = Solid(new Color32(190, 146, 96, 255), new Color32(172, 128, 82, 255), new Color32(150, 110, 70, 255));
            blocks[BlockIds.StoneBrick] = Solid(new Color32(176, 172, 164, 255), new Color32(156, 152, 146, 255), new Color32(140, 136, 130, 255));
            blocks[BlockIds.RoofTiles] = Solid(new Color32(170, 82, 62, 255), new Color32(146, 66, 52, 255), new Color32(120, 56, 46, 255));
            blocks[BlockIds.Scaffold] = Solid(new Color32(214, 180, 120, 255), new Color32(196, 160, 104, 255), new Color32(176, 142, 92, 255));
            blocks[BlockIds.DarkWood] = Solid(new Color32(112, 80, 54, 255));
            // Ore: one flat colour each, easy to tell from the rock around it.
            blocks[BlockIds.Coal] = Solid(new Color32(56, 54, 60, 255));
            blocks[BlockIds.Copper] = Solid(new Color32(92, 166, 142, 255));  // green, like weathered copper
            blocks[BlockIds.Iron] = Solid(new Color32(176, 94, 70, 255));     // rust
            blocks[BlockIds.Gold] = Solid(new Color32(236, 190, 66, 255));
            blocks[BlockIds.Tin] = Solid(new Color32(168, 182, 170, 255));
            blocks[BlockIds.Silver] = Solid(new Color32(214, 222, 232, 255));
            blocks[BlockIds.StoneBrickDark] = Solid(new Color32(122, 122, 130, 255), new Color32(108, 108, 116, 255), new Color32(96, 96, 104, 255));
            blocks[BlockIds.Road] = Solid(new Color32(184, 170, 148, 255), new Color32(160, 146, 126, 255), dirt);
            blocks[BlockIds.Clay] = Solid(new Color32(178, 112, 84, 255), new Color32(164, 100, 74, 255), new Color32(150, 92, 68, 255));
            blocks[BlockIds.ClayBrick] = Solid(new Color32(198, 112, 82, 255), new Color32(184, 100, 72, 255), new Color32(164, 88, 64, 255));
            blocks[BlockIds.Mushroom] = new BlockDefinition
            {
                Flags = 0, // drawn as a model
                Top = new Color32(214, 196, 168, 255),
                Side = new Color32(190, 120, 96, 255),
                Bottom = new Color32(170, 150, 128, 255),
            };
            // Straw thatch (a roof or walls of sheaves) and plaster for timber framing.
            blocks[BlockIds.Thatch] = Solid(new Color32(206, 176, 98, 255), new Color32(186, 154, 82, 255), new Color32(156, 128, 66, 255));
            blocks[BlockIds.Plaster] = Solid(new Color32(234, 224, 200, 255), new Color32(226, 214, 188, 255), new Color32(200, 190, 166, 255));
            blocks[BlockIds.LooseStone] = Solid(new Color32(170, 170, 176, 255), new Color32(146, 146, 154, 255), new Color32(120, 120, 128, 255));
            blocks[BlockIds.Dripstone] = Solid(new Color32(198, 188, 170, 255), new Color32(180, 170, 152, 255), new Color32(160, 150, 134, 255));
            // H2-2: trilha (terra batida, um tom mais claro que a terra), tabuleiro e estaca de ponte (provisórios).
            blocks[BlockIds.Trail] = Solid(new Color32(146, 114, 82, 255), new Color32(134, 102, 72, 255), dirt);
            blocks[BlockIds.BridgeDeck] = Solid(new Color32(178, 136, 88, 255), new Color32(160, 120, 76, 255), new Color32(140, 104, 66, 255));
            blocks[BlockIds.BridgePile] = Solid(new Color32(120, 88, 58, 255), new Color32(104, 76, 50, 255), new Color32(90, 66, 44, 255));
            blocks[BlockIds.SandstoneBrick] = Solid(new Color32(214, 180, 132, 255), new Color32(196, 162, 118, 255), new Color32(178, 146, 104, 255));
            // Trees and bushes are drawn as voxel-art models over their blocks (the client's
            // FloraRenderSystem): the blocks stay solid for walking and felling but are not meshed.
            // Their colours still paint the world map.
            blocks[BlockIds.Log] = Hidden(BlockDefinition.SolidFlag, new Color32(176, 136, 92, 255), new Color32(118, 86, 60, 255));
            blocks[BlockIds.OakLeaves] = Hidden(BlockDefinition.SolidFlag, new Color32(126, 176, 92, 255), new Color32(108, 158, 80, 255));
            blocks[BlockIds.PineLeaves] = Hidden(BlockDefinition.SolidFlag, new Color32(84, 132, 92, 255), new Color32(72, 118, 82, 255));
            blocks[BlockIds.Fruit] = Hidden(0, new Color32(200, 67, 58, 255), new Color32(200, 67, 58, 255)); // not in the way
            blocks[BlockIds.FruitFlower] = Hidden(0, new Color32(240, 214, 226, 255), new Color32(240, 214, 226, 255));
            blocks[BlockIds.FruitGreen] = Hidden(0, new Color32(150, 190, 90, 255), new Color32(150, 190, 90, 255));
            blocks[BlockIds.BerryBush] = new BlockDefinition
            {
                Flags = 0, // drawn as a model
                Top = new Color32(132, 168, 92, 255),
                Side = new Color32(112, 150, 82, 255), // berries are drawn over it as little props
                Bottom = new Color32(96, 132, 70, 255),
            };
            // H4-1: cristal claro e frio (brilha: o desenho o deixa sempre aceso), cogumelo luminoso
            // azul-esverdeado, o ninho de terra escura, e a ruína em tijolo escuro com musgo.
            blocks[BlockIds.Crystal] = Solid(new Color32(170, 226, 236, 255), new Color32(128, 198, 220, 255), new Color32(96, 162, 196, 255));
            blocks[BlockIds.GlowMushroom] = new BlockDefinition
            {
                Flags = BlockDefinition.OpaqueFlag, // desenhado como bloco; não atrapalha o passo
                Top = new Color32(120, 232, 206, 255),
                Side = new Color32(84, 196, 184, 255),
                Bottom = new Color32(206, 220, 196, 255),
            };
            blocks[BlockIds.Nest] = Solid(new Color32(92, 74, 62, 255), new Color32(78, 62, 54, 255), new Color32(64, 52, 46, 255));
            blocks[BlockIds.MossyBrick] = Solid(new Color32(104, 128, 92, 255), new Color32(110, 116, 112, 255), new Color32(96, 96, 104, 255));
            blocks[BlockIds.RuinDoor] = Solid(new Color32(96, 92, 100, 255), new Color32(84, 80, 92, 255), new Color32(72, 70, 80, 255));
            blocks[BlockIds.AncientChest] = Solid(new Color32(150, 124, 76, 255), new Color32(120, 96, 60, 255), new Color32(96, 78, 50, 255));
            // H4-3: gelo azul-claro (provisório: liso, sem transparência), cristal glacial azul forte
            // (distinto do cristal de caverna) e a flor-da-neve como bloco branco (provisório até o modelo).
            blocks[BlockIds.Ice] = Solid(new Color32(206, 232, 246, 255), new Color32(176, 214, 236, 255), new Color32(150, 194, 224, 255));
            blocks[BlockIds.GlacialCrystal] = Solid(new Color32(120, 176, 246, 255), new Color32(84, 140, 226, 255), new Color32(64, 110, 200, 255));
            blocks[BlockIds.Snowflower] = new BlockDefinition
            {
                Flags = BlockDefinition.OpaqueFlag, // desenhado como bloco; não atrapalha o passo
                Top = new Color32(246, 248, 255, 255),
                Side = new Color32(206, 222, 244, 255),
                Bottom = new Color32(150, 178, 140, 255),
            };
            // H4-6, provisórios até a arte própria: basalto cinza-chumbo, cinza clara e fosca, obsidiana
            // quase preta com um toque roxo, crosta um tom acima do basalto, ferro negro, cristal
            // ígneo vermelho-alaranjado (brilha) e enxofre amarelo.
            blocks[BlockIds.Basalt] = Solid(new Color32(78, 76, 82, 255), new Color32(66, 64, 70, 255), new Color32(56, 54, 60, 255));
            blocks[BlockIds.Ash] = Solid(new Color32(150, 146, 140, 255), new Color32(132, 128, 122, 255), new Color32(116, 112, 106, 255));
            blocks[BlockIds.Obsidian] = Solid(new Color32(46, 38, 58, 255), new Color32(36, 30, 48, 255), new Color32(28, 24, 38, 255));
            blocks[BlockIds.Crust] = Solid(new Color32(96, 86, 84, 255), new Color32(84, 74, 72, 255), new Color32(120, 60, 40, 255));
            blocks[BlockIds.BlackIron] = Solid(new Color32(52, 56, 64, 255), new Color32(44, 48, 56, 255), new Color32(38, 40, 48, 255));
            blocks[BlockIds.IgneousCrystal] = Solid(new Color32(255, 140, 70, 255), new Color32(232, 96, 52, 255), new Color32(196, 70, 40, 255));
            blocks[BlockIds.Sulfur] = Solid(new Color32(232, 210, 72, 255), new Color32(214, 190, 60, 255), new Color32(190, 168, 52, 255));
            // H4-5: madeira ancestral (casca escura, anel claro no topo), folha ancestral em verde
            // fundo, musgo verde-azulado, flor-da-lua clara (bloco que não atrapalha o passo), pedra de
            // pé cinza com musgo no topo, e o bloco de construção de madeira ancestral, dourado.
            blocks[BlockIds.AncientWood] = Solid(new Color32(170, 138, 96, 255), new Color32(96, 72, 54, 255), new Color32(80, 60, 46, 255));
            blocks[BlockIds.AncientLeaves] = Solid(new Color32(92, 150, 96, 255), new Color32(70, 124, 82, 255), new Color32(54, 98, 68, 255));
            blocks[BlockIds.Moss] = Solid(new Color32(96, 150, 104, 255), new Color32(116, 164, 116, 255), dirt);
            blocks[BlockIds.MoonFlower] = new BlockDefinition
            {
                Flags = BlockDefinition.OpaqueFlag,
                Top = new Color32(214, 226, 244, 255),
                Side = new Color32(168, 190, 226, 255),
                Bottom = new Color32(96, 140, 100, 255),
            };
            blocks[BlockIds.RuneStone] = Solid(new Color32(112, 146, 104, 255), new Color32(132, 134, 140, 255), new Color32(110, 112, 118, 255));
            blocks[BlockIds.AncientPlanks] = Solid(new Color32(204, 170, 110, 255), new Color32(184, 148, 92, 255), new Color32(158, 126, 78, 255));
            // A terra da lavoura do lote 7 (terra A): o fundo do sulco escuro, a terra funda por baixo.
            blocks[BlockIds.Farmland] = Solid(new Color32(100, 56, 34, 255), new Color32(120, 78, 52, 255), new Color32(120, 78, 52, 255));
            blocks[BlockIds.Ladder] = new BlockDefinition
            {
                Flags = BlockDefinition.OpaqueFlag,
                Top = new Color32(150, 112, 74, 255),
                Side = new Color32(168, 126, 84, 255),
                Bottom = new Color32(150, 112, 74, 255),
            };
            // H4-4, provisórios até a arte própria: lama marrom-esverdeada, lama corrompida quase roxa,
            // relva morta parda, turfa escura, teia clara (não sólida), salgueiro em casca cinza e folha
            // verde-oliva, junco, flor-do-brejo, fungo e erva-de-bruxa (blocos que não atrapalham o passo),
            // o coração em madeira morta e o núcleo escuro, a raiz aflorada e o passadiço.
            blocks[BlockIds.Mud] = Solid(new Color32(104, 92, 64, 255), new Color32(92, 80, 56, 255), new Color32(80, 70, 50, 255));
            blocks[BlockIds.CorruptMud] = Solid(new Color32(72, 56, 72, 255), new Color32(62, 48, 62, 255), new Color32(54, 42, 54, 255));
            blocks[BlockIds.DeadGrass] = Solid(new Color32(128, 116, 82, 255), new Color32(140, 126, 90, 255), dirt);
            blocks[BlockIds.Peat] = Solid(new Color32(70, 52, 38, 255), new Color32(62, 46, 34, 255), new Color32(54, 40, 30, 255));
            blocks[BlockIds.Web] = new BlockDefinition { Flags = BlockDefinition.OpaqueFlag, Top = new Color32(226, 226, 220, 255), Side = new Color32(210, 210, 204, 255), Bottom = new Color32(196, 196, 190, 255) };
            blocks[BlockIds.WillowWood] = Solid(new Color32(150, 140, 120, 255), new Color32(110, 100, 86, 255), new Color32(96, 88, 76, 255));
            blocks[BlockIds.WillowLeaves] = Solid(new Color32(128, 150, 84, 255), new Color32(110, 132, 74, 255), new Color32(92, 112, 62, 255));
            blocks[BlockIds.Reed] = new BlockDefinition { Flags = BlockDefinition.OpaqueFlag, Top = new Color32(170, 168, 96, 255), Side = new Color32(132, 146, 76, 255), Bottom = new Color32(104, 92, 64, 255) };
            blocks[BlockIds.SwampFlower] = new BlockDefinition { Flags = BlockDefinition.OpaqueFlag, Top = new Color32(238, 214, 116, 255), Side = new Color32(120, 150, 90, 255), Bottom = new Color32(104, 92, 64, 255) };
            blocks[BlockIds.ToxicFungus] = new BlockDefinition { Flags = BlockDefinition.OpaqueFlag, Top = new Color32(150, 196, 82, 255), Side = new Color32(116, 92, 126, 255), Bottom = new Color32(72, 56, 72, 255) };
            blocks[BlockIds.WitchWeed] = new BlockDefinition { Flags = BlockDefinition.OpaqueFlag, Top = new Color32(146, 92, 170, 255), Side = new Color32(86, 104, 70, 255), Bottom = new Color32(72, 56, 72, 255) };
            blocks[BlockIds.HeartWood] = Solid(new Color32(90, 80, 78, 255), new Color32(70, 62, 62, 255), new Color32(60, 54, 54, 255));
            blocks[BlockIds.HeartCore] = Solid(new Color32(60, 30, 70, 255), new Color32(92, 40, 106, 255), new Color32(50, 24, 58, 255));
            blocks[BlockIds.RootWood] = Solid(new Color32(104, 86, 80, 255), new Color32(80, 66, 64, 255), new Color32(68, 56, 54, 255));
            blocks[BlockIds.Boardwalk] = Solid(new Color32(176, 140, 96, 255), new Color32(150, 116, 78, 255), new Color32(126, 98, 66, 255));
            // H4-7, provisório até a arte própria: o ferro-do-céu escuro e azulado (os pontos claros pedem textura: pendência).
            blocks[BlockIds.SkyIron] = Solid(new Color32(70, 76, 98, 255), new Color32(56, 60, 80, 255), new Color32(44, 48, 64, 255));
            blocks[BlockIds.Water] = new BlockDefinition
            {
                Flags = BlockDefinition.OpaqueFlag, // drawn like a block for now, but not solid ground
                Top = new Color32(70, 150, 210, 255),
                Side = new Color32(56, 128, 190, 255),
                Bottom = new Color32(56, 128, 190, 255),
            };

            return builder.CreateBlobAssetReference<BlockDefinitionsBlob>(allocator);
        }

        const byte SolidOpaque = BlockDefinition.SolidFlag | BlockDefinition.OpaqueFlag;

        static Color32 Shade(Color32 c, float k) => new Color32(
            (byte)Mathf.Clamp(c.r * k, 0, 255), (byte)Mathf.Clamp(c.g * k, 0, 255), (byte)Mathf.Clamp(c.b * k, 0, 255), c.a);

        static BlockDefinition Solid(Color32 color) => Uniform(SolidOpaque, color);

        static BlockDefinition Hidden(byte flags, Color32 top, Color32 side) =>
            new BlockDefinition { Flags = flags, Top = top, Side = side, Bottom = side };

        static BlockDefinition Solid(Color32 top, Color32 side, Color32 bottom) =>
            new BlockDefinition { Flags = SolidOpaque, Top = top, Side = side, Bottom = bottom };

        static BlockDefinition Uniform(byte flags, Color32 color) =>
            new BlockDefinition { Flags = flags, Top = color, Side = color, Bottom = color };

        /// <summary>Build the palette texture from the block table. Point-filtered, no mipmaps, so
        /// neighbouring texels never bleed into a face.</summary>
        /// <summary>A paleta da noite (NightPalette), na mesma disposição da de dia.</summary>
        public static Texture2D CreateNightPaletteTexture(Texture2D day)
        {
            var texture = new Texture2D(PaletteWidth, PaletteHeight, TextureFormat.RGBA32, false)
            {
                name = "VoxelPalette, night",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            Color32[] pixels = day.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = i >= UnknownIndex(BlockFace.Top) ? NightPalette.Rock(pixels[i])
                    : NightPalette.Block((ushort)(i < StrataBase ? i / 3 : (i - StrataBase) / 2), pixels[i]);
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }

        public static Texture2D CreatePaletteTexture(ref BlockDefinitionsBlob blocks)
        {
            var texture = new Texture2D(PaletteWidth, PaletteHeight, TextureFormat.RGBA32, false)
            {
                name = "VoxelPalette",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[PaletteWidth * PaletteHeight];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(255, 0, 255, 255); // unused: magenta, easy to spot

            for (int b = 0; b < blocks.Blocks.Length; b++)
            {
                ref BlockDefinition def = ref blocks.Blocks[b];
                pixels[PaletteIndex((ushort)b, BlockFace.Top)] = def.Top;
                pixels[PaletteIndex((ushort)b, BlockFace.Side)] = def.Side;
                pixels[PaletteIndex((ushort)b, BlockFace.Bottom)] = def.Bottom;
                if (HasStrata((ushort)b))
                {
                    // Strata: a band a little lighter, a band a little darker (flat colours, no texture).
                    pixels[StrataIndex((ushort)b, 1)] = Shade(def.Side, 1.08f);
                    pixels[StrataIndex((ushort)b, 2)] = Shade(def.Side, 0.9f);
                }
            }
            pixels[UnknownIndex(BlockFace.Top)] = new Color32(74, 64, 60, 255);
            pixels[UnknownIndex(BlockFace.Side)] = new Color32(60, 52, 50, 255);
            pixels[UnknownIndex(BlockFace.Bottom)] = new Color32(50, 43, 42, 255);
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }
    }

    /// <summary>Creates the <see cref="BlockRegistry"/> singleton and frees its blob when the world goes away.</summary>
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    public partial struct BlockRegistrySystem : ISystem
    {
        BlobAssetReference<BlockDefinitionsBlob> _blob;

        public void OnCreate(ref SystemState state)
        {
            _blob = BlockCatalog.CreateDefault(Allocator.Persistent);
            Entity entity = state.EntityManager.CreateEntity(typeof(BlockRegistry));
            state.EntityManager.SetName(entity, "BlockRegistry");
            state.EntityManager.SetComponentData(entity, new BlockRegistry { Value = _blob });
            state.Enabled = false; // static data, nothing to update
        }

        public void OnUpdate(ref SystemState state)
        {
        }

        public void OnDestroy(ref SystemState state)
        {
            if (_blob.IsCreated)
                _blob.Dispose();
        }
    }
}
