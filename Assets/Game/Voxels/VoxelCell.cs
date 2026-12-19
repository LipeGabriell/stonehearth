using Unity.Entities;

namespace Hearth.Voxels
{
    /// <summary>
    /// One voxel of a subchunk. Stored in a DynamicBuffer on the subchunk entity, in the order
    /// given by <see cref="VoxelMath.LocalIndex"/>. Placed objects (furniture, machines, doors)
    /// and their orientation live elsewhere: most voxels never need those fields.
    /// </summary>
    // Capacity 0: a subchunk holds thousands of cells, so the payload always lives outside the
    // ECS archetype chunk instead of wasting inline space there.
    [InternalBufferCapacity(0)]
    public struct VoxelCell : IBufferElementData
    {
        public ushort Block;

        public VoxelCell(ushort block) => Block = block;
    }

    /// <summary>
    /// Compact block ids. Placeholder set for the foundation; a Blob Asset of block definitions
    /// (solid, opaque, colour, material) replaces this when meshing and building need it.
    /// </summary>
    public static class BlockIds
    {
        public const ushort Air = 0;
        public const ushort Stone = 1;
        public const ushort Dirt = 2;
        public const ushort Grass = 3;
        public const ushort Bedrock = 4;
        public const ushort StoneDark = 5;
        public const ushort Sand = 6;
        public const ushort Sandstone = 7;
        public const ushort SandstoneDark = 8;
        public const ushort GrassDark = 9;
        public const ushort SandDark = 10;
        public const ushort Snow = 11;
        public const ushort ColdGrass = 12;
        /// <summary>Static water for rivers and the sea, until the water simulation takes over.
        /// Drawn as an opaque block for now; not solid for walking.</summary>
        public const ushort Water = 13;

        // Building materials and construction helpers.
        public const ushort Planks = 14;
        public const ushort StoneBrick = 15;
        public const ushort RoofTiles = 16;
        /// <summary>Temporary scaffolding: solid to stand on, but never counts as support for a building.</summary>
        public const ushort Scaffold = 17;
        /// <summary>Dark wood, for axles, gearboxes and machine frames.</summary>
        public const ushort DarkWood = 18;

        // Flora and farming.
        public const ushort Log = 19;
        public const ushort OakLeaves = 20;
        public const ushort PineLeaves = 21;
        /// <summary>A berry bush: not solid (villagers walk through it), harvested for berries.</summary>
        public const ushort BerryBush = 22;
        /// <summary>Tilled soil of a field.</summary>
        public const ushort Farmland = 23;
        /// <summary>A ladder: not solid, and villagers climb up and down through it.</summary>
        public const ushort Ladder = 24;
        /// <summary>A fruit hanging on a fruit tree (drawn by the tree; picked, it is gone).</summary>
        public const ushort Fruit = 25;

        // Ore in the rock (Geology), in order of rarity: the rarer wins where veins meet.
        public const ushort Coal = 26;
        public const ushort Copper = 27;
        public const ushort Iron = 28;
        public const ushort Gold = 29;
        public const ushort Tin = 30;
        public const ushort Silver = 31;
        /// <summary>Bricks cut from dark stone and from sandstone (the mason's other colours).</summary>
        public const ushort StoneBrickDark = 32;
        public const ushort SandstoneBrick = 33;
        /// <summary>A clump of cave mushrooms on a cave floor: not in the way, picked for food (drawn as a model).</summary>
        public const ushort Mushroom = 34;
        /// <summary>A gravel road: the top of the ground, quicker to walk on.</summary>
        public const ushort Road = 35;
        /// <summary>River clay: the soil under the grass along rivers and shores (the potter's).</summary>
        public const ushort Clay = 36;
        /// <summary>Fired clay bricks, a wall material from the potter.</summary>
        public const ushort ClayBrick = 37;
        /// <summary>A fruit tree's fruit as it grows: in flower, then green; ripe is Fruit.</summary>
        public const ushort FruitFlower = 38;
        public const ushort FruitGreen = 39;
        /// <summary>Cave formations: stalactites, stalagmites and columns of pale calcite.</summary>
        public const ushort Dripstone = 40;
        /// <summary>A loose stone lying on the ground (Stonehearth's): dug up, it gives stone whole.</summary>
        public const ushort LooseStone = 41;
        /// <summary>Straw thatch (ACE's): a roof or walls of bundled straw, from wheat.</summary>
        public const ushort Thatch = 42;
        /// <summary>Whitewashed plaster between dark beams: timber-framed walls (enxaimel).</summary>
        public const ushort Plaster = 43;
        // H4-1 · cavernas profundas.
        /// <summary>Cristal: em aglomerados nos salões profundos; brilha; só a picareta de ferro o tira.</summary>
        public const ushort Crystal = 44;
        /// <summary>Cogumelo luminoso: junto da água dos lagos profundos; brilha; colhido como o comum.</summary>
        public const ushort GlowMushroom = 45;
        /// <summary>O ninho dos rastejantes (2 × 2): destruído a picareta, acaba a reposição.</summary>
        public const ushort Nest = 46;
        /// <summary>Tijolo antigo com musgo, das ruínas.</summary>
        public const ushort MossyBrick = 47;
        /// <summary>A porta de pedra selada de uma ruína (2 de altura): aberta a picareta, não volta.</summary>
        public const ushort RuinDoor = 48;
        /// <summary>A arca antiga de uma ruína: uma relíquia e talvez uma tábua.</summary>
        public const ushort AncientChest = 49;

        /// <summary>Trilha pisada (H2-2): terra batida, um tom mais claro que a terra; a grama que muito
        /// passo gastou. Volta a ser grama sem uso.</summary>
        public const ushort Trail = 50;
        /// <summary>Tabuleiro de ponte (H2-2): tábuas por onde a carroça passa como em estrada.</summary>
        public const ushort BridgeDeck = 51;
        /// <summary>Estaca de ponte (H2-2): tora fincada do tabuleiro até o fundo.</summary>
        public const ushort BridgePile = 52;

        // H4-3 · montanhas congeladas.
        /// <summary>Gelo: sobre os lagos frios e nos paredões ao norte; a picareta o corta em um item.</summary>
        public const ushort Ice = 53;
        /// <summary>Cristal glacial: veios na rocha exposta do maciço; só a picareta de ferro o tira.</summary>
        public const ushort GlacialCrystal = 54;
        /// <summary>Flor-da-neve: na encosta gelada; não atrapalha o passo; colhida.</summary>
        public const ushort Snowflower = 55;

        // H4-6 · vulcão.
        /// <summary>Basalto: o cone do vulcão, e a lava que esfriou.</summary>
        public const ushort Basalt = 56;
        /// <summary>Cinza: faixas do cone e o anel em volta (solta como areia); a pá a tira.</summary>
        public const ushort Ash = 57;
        /// <summary>Obsidiana: veios na encosta, e onde lava encontra água; só a picareta de ferro a tira.</summary>
        public const ushort Obsidian = 58;
        /// <summary>Crosta de basalto sobre lava parada: anda-se nela; por baixo continua lava.</summary>
        public const ushort Crust = 59;
        /// <summary>Ferro negro: veios dentro dos túneis de lava (picareta de ferro).</summary>
        public const ushort BlackIron = 60;
        /// <summary>Cristal ígneo: no ninho e nos túneis mais fundos; não renasce (picareta de ferro).</summary>
        public const ushort IgneousCrystal = 61;
        /// <summary>Crosta amarela de enxofre junto às fumarolas: colhida, renasce em 6 dias.</summary>
        public const ushort Sulfur = 62;

        public const int Count = 63;
        // H4-5 · floresta ancestral (a partir do 60: os de 53 a 59 ficam para as outras regiões).
        /// <summary>Madeira ancestral: tronco e raízes das árvores ancestrais (só sai derrubando a árvore).</summary>
        public const ushort AncientWood = 60;
        /// <summary>Folha ancestral: as camadas largas da copa.</summary>
        public const ushort AncientLeaves = 61;
        /// <summary>Musgo: o chão da floresta ancestral (como a grama).</summary>
        public const ushort Moss = 62;
        /// <summary>Flor-da-lua: nas clareiras da floresta; colhida só à noite, renasce em 4 dias. Não atrapalha o passo.</summary>
        public const ushort MoonFlower = 63;
        /// <summary>Pedra de pé do círculo de pedras.</summary>
        public const ushort RuneStone = 64;
        /// <summary>Bloco de madeira ancestral para construir: a lava não o queima (H4-6).</summary>
        public const ushort AncientPlanks = 65;

        public const int Count = 66;

        public static bool IsOre(ushort block) => block >= Coal && block <= Silver;

        /// <summary>H4-1: blocos que dão luz (cristal raio 3, cogumelo luminoso raio 2).</summary>
        public static bool Glows(ushort block) => block == Crystal || block == GlowMushroom || block == IgneousCrystal;
    }
}
