using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Mechanics
{
    public enum PartKind : byte
    {
        /// <summary>Horizontal axle, one voxel; any of the eight orientations (diagonals reach the next diagonal voxel).</summary>
        Shaft,
        /// <summary>Vertical axle, one voxel: up and down.</summary>
        VerticalShaft,
        /// <summary>Joins axles in any direction: turns, branches and changes of level.</summary>
        Gearbox,
        /// <summary>A villager turning a crank: a small, steady source.</summary>
        HandCrank,
        /// <summary>Power from water falling through it. Axle along its local x, 5 voxels across.</summary>
        WaterWheel,
        /// <summary>Grain into flour.</summary>
        Millstone,

        // Workshops and furniture: placed objects without mechanical ports.
        Workbench,
        Oven,
        Bed,
        Table,
        Chair,
        /// <summary>A house's window, 2 x 2 (as Stonehearth's): shutters on the outside of the
        /// opening (local +z outwards), and the row in front, where they swing open.</summary>
        Window,
        /// <summary>A house's door, 3 wide and 4 tall (a villager with a hat and hands passes
        /// clear): two leaves in the doorway (local +z outwards) and the two rows inside where they
        /// swing open; villagers walk through all of it. Two side by side make one wide door.</summary>
        Door,
        /// <summary>Storage that keeps a little less than an open stockpile cell, out of the
        /// weather (food lasts longer). Items go in and out from beside it.</summary>
        Chest,
        /// <summary>A cheaper, smaller box of storage.</summary>
        Crate,
        /// <summary>The village's strongbox: piles of coins grow beside it as the treasury does
        /// (coins are not hauled; it only shows them).</summary>
        Strongbox,
        // Decorations: they make a room nicer (Beauty). A rug is walked over.
        Rug,
        FlowerPot,
        Lamp,
        /// <summary>A market stall: what is put on it is for sale to travellers passing through.</summary>
        MarketStall,
        /// <summary>The smith's forge: the metal is heated in it and quenched in its water (Smithing).</summary>
        Forge,
        /// <summary>The smith's anvil: with a forge near it, bars are shaped into tools, weapons and armour.</summary>
        Anvil,
        /// <summary>The mason's bench: stone becomes bricks.</summary>
        MasonBench,
        /// <summary>A straw dummy on a post: woodcutters, miners and farmers practise on it.</summary>
        TrainingDummy,
        /// <summary>A small bench where crafters practise their trade.</summary>
        ApprenticeBench,
        /// <summary>EXTRA-10: o lugar da fogueira da vila (3 × 3), guardado desde o primeiro pedido de
        /// melhoria; o nível vai no estilo da peça. Não se coloca pelo menu (VillageFires).</summary>
        VillageHearth,
        // 26: reservado (era o santuário, que saiu do jogo na EXTRA-10). Não reutilizar.
        /// <summary>A lamp post: a candle lantern on a pole, lit from nine at night to six in the
        /// morning; work near it goes at the day's pace.</summary>
        LampPost = 27,
        /// <summary>A beehive: honey and wax by the flowers around it; a farmer gathers them.</summary>
        Beehive,
        /// <summary>One block of low fence: nobody walks through it.</summary>
        Fence,
        /// <summary>A gate in a fence: villagers go through, animals and raiders do not.</summary>
        Gate,
        /// <summary>A hidden snare pit: a raider who steps in is down for a while (villagers walk round it).</summary>
        Trap,
        /// <summary>The orc chief's banner on a stand: a trophy that makes the room nicer.</summary>
        TrophyStand,
        /// <summary>A statue for the square (two by two, three tall): bought with coins and stone.</summary>
        Statue,
        /// <summary>A fountain for the square (three by three): bought with coins, stone and iron.</summary>
        Fountain,
        /// <summary>The weaver's loom (two wide).</summary>
        Loom,
        /// <summary>The potter's kiln.</summary>
        Kiln,
        /// <summary>A tall painted vase from the potter: beauty.</summary>
        Vase,
        /// <summary>A cloth banner on a pole from the weaver: beauty.</summary>
        ClothBanner,
        /// <summary>The smelter: a stone furnace where ore and coal become bars (two by two, three tall).</summary>
        Smelter,
        /// <summary>A sprocket: a piece of axle (along its local x) with a toothed wheel; a chain
        /// round two of them carries the power across a gap (Chains).</summary>
        ChainSprocket,
        /// <summary>Power from the wind: sails on an axle along its local x, turning in the square
        /// across it (as a water wheel does), giving as the wind blows into it. The small one: 5×5.</summary>
        Windmill,
        /// <summary>A windmill whose sails turn in 7×7.</summary>
        Windmill2,
        /// <summary>A windmill whose sails turn in 9×9.</summary>
        Windmill3,
        /// <summary>The great windmill: sails turning in 13×13.</summary>
        Windmill4,
        /// <summary>A ballista (two by two): shoots at raiders within its reach while a siege engineer is in the village.</summary>
        Ballista,
        /// <summary>A catapult (two by two): throws stones further than the ballista reaches, though not close by.</summary>
        Catapult,
        SideTable,
        /// <summary>A stone well (one block): a bucket of water for the fields anywhere, slower to
        /// draw in a drought. It feeds no channel nor wheel.</summary>
        Well,
        /// <summary>H4-1: o lampião de cristal, luz de raio 12 (pede a primeira tábua).</summary>
        CrystalLamp,
        /// <summary>H4-1: um pedestal de pedra; com uma relíquia, soma ao rank e alegra quem passa.</summary>
        Pedestal,
        /// <summary>H4-1: o sino de prata (pede a quinta tábua).</summary>
        SilverBell,
        /// <summary>H4-2: a bancada de alquimia (dois de comprido), só sob teto.</summary>
        AlchemyBench,
        /// <summary>H2-6: o suporte de armas (um bloco): guarda até 4 armas de milícia.</summary>
        WeaponRack,
        /// <summary>H3-1: a mesa do prefeito (dois de comprido): a sede da cidade, uma por assentamento.</summary>
        MayorDesk,
        /// <summary>H4-3: a tenda armada (o mastro no meio); cobre 3 × 3 como teto e, com lenha, aquece.</summary>
        Tent,
        /// <summary>H4-3: a caixa de gelo (um bloco); com gelo dentro, a comida a até 3 blocos não estraga.</summary>
        IceBox,
        /// <summary>H4-3: a câmara fria (2 × 2); a comida a até 5 blocos não estraga, sem gastar nada.</summary>
        ColdChamber,
        /// <summary>H4-3: o tapete de pele de urso-gigante (pisa-se nele).</summary>
        FurRug,
        /// <summary>H4-6: o poste de oferenda (um bloco, dois de altura): um animal amarrado nele, o dragão o leva.</summary>
        OfferingPost,
        /// <summary>H4-6: o altar ígneo (3 × 3), só a até 2 blocos de lava: o rito do Mago de Fogo.</summary>
        IgneousAltar,
        /// <summary>H4-6: o crânio do dragão num pedestal (2 × 2): peça de monumento.</summary>
        DragonSkull,
        /// <summary>H4-5: a pedra de pé (o bosque do druida, com 6 árvores vivas a 10 blocos, uma a muda ancestral crescida).</summary>
        StandingStone,
        /// <summary>H4-4: o marco de contenção (1 × 1): a mancha não avança a menos de 12 blocos dele.</summary>
        ContainmentMarker,
        /// <summary>H4-7: o astrolábio (2 × 2, a céu aberto): os sinais dos eventos chegam 2 dias antes, previsão de 3 dias.</summary>
        Astrolabe,
        /// <summary>EXTRA-10: a galhada branca num escudo de madeira, presa numa parede (2 × 2 na face dela).</summary>
        AntlerTrophy = 65,
    }

    /// <summary>A connection point: a voxel of the part and the direction it faces. Two parts are
    /// connected only when each has a port facing the other's port voxel; touching corners is not enough.</summary>
    public struct Port
    {
        public int3 Cell;
        public byte Direction;
    }

    /// <summary>The eight horizontal directions (45° apart, 0 = +x, 2 = +z) plus up and down.</summary>
    public static class Directions
    {
        public const byte Up = 8;
        public const byte Down = 9;

        public static int3 Offset(byte direction) => direction switch
        {
            0 => new int3(1, 0, 0),
            1 => new int3(1, 0, 1),
            2 => new int3(0, 0, 1),
            3 => new int3(-1, 0, 1),
            4 => new int3(-1, 0, 0),
            5 => new int3(-1, 0, -1),
            6 => new int3(0, 0, -1),
            7 => new int3(1, 0, -1),
            Up => new int3(0, 1, 0),
            _ => new int3(0, -1, 0),
        };

        public static byte Opposite(byte direction) =>
            direction < 8 ? (byte)((direction + 4) & 7) : direction == Up ? Down : Up;

        public static byte Rotate(byte direction, byte orientation) =>
            direction < 8 ? (byte)((direction + orientation) & 7) : direction;

        /// <summary>Rotate a local offset by a multiple of 90° (orientation 0, 2, 4, 6).</summary>
        public static int3 RotateOffset(int3 local, byte orientation)
        {
            for (int q = 0; q < (orientation >> 1 & 3); q++)
                local = new int3(-local.z, local.y, local.x);
            return local;
        }

        /// <summary>The world rotation of an orientation: local +x turns toward direction 'orientation'.</summary>
        public static quaternion Rotation(byte orientation) => quaternion.RotateY(-orientation * math.PI / 4f);
    }

    /// <summary>How a villager uses a piece of furniture: the pose, and where (on the floor, in the
    /// piece's own frame: blocks from its anchor's centre, +z its front) and facing which way.</summary>
    public enum UsePose : byte { None, Sit, Lie }

    public struct UseSpot
    {
        public UsePose Pose;
        public float3 Local;
        /// <summary>Radians in the piece's frame; 0 faces its +z.</summary>
        public float Heading;
    }

    /// <summary>What a machine makes per cycle, how fast by hand and with full power, and the
    /// power it asks for while it has work. Prototype numbers (the notebook's 10 vs 30 example).</summary>
    public struct Recipe
    {
        public Item Input;
        public int InputCount;
        public Item Output;
        public int OutputCount;
        public float ManualPerMinute;
        public float PoweredPerMinute;
        public float Demand;
    }

    public static class PartCatalog
    {
        public const int WheelRadius = 2;
        /// <summary>Power a water wheel keeps from the water falling through it.</summary>
        public const float WheelEfficiency = 0.7f;
        public const float WheelCapacity = 12f;
        public const float CrankPower = 2f;
        /// <summary>A windmill's sails reach this many blocks round the axle.</summary>
        public const int SailRadius = 2;
        /// <summary>Power a windmill gives in a full wind straight into its sails, in the open.</summary>
        public const float WindCapacity = 10f;

        /// <summary>The four windmills, small to great.</summary>
        public static bool IsWindmill(PartKind kind) =>
            kind == PartKind.Windmill || kind == PartKind.Windmill2 || kind == PartKind.Windmill3 || kind == PartKind.Windmill4;

        /// <summary>How far a windmill's sails reach round the axle: 5×5, 7×7, 9×9, 13×13.</summary>
        public static int SailRadiusOf(PartKind kind) => kind switch
        {
            PartKind.Windmill2 => 3,
            PartKind.Windmill3 => 4,
            PartKind.Windmill4 => 6,
            _ => SailRadius,
        };

        /// <summary>Blocks the bigger windmills' bowsprit reaches forward of the hub (+x).</summary>
        public static int BowspritOf(PartKind kind) => kind switch
        {
            PartKind.Windmill3 => 1,
            PartKind.Windmill4 => 2,
            _ => 0,
        };

        /// <summary>A windmill's power in a full wind, in the open: more for bigger sails, though
        /// less than their size grows (the sails' ends catch the most).</summary>
        public static float WindCapacityOf(PartKind kind) => kind switch
        {
            PartKind.Windmill2 => 18f,
            PartKind.Windmill3 => 28f,
            PartKind.Windmill4 => 45f,
            _ => WindCapacity,
        };

        public static string Name(PartKind kind) => kind switch
        {
            PartKind.Shaft => "eixo",
            PartKind.VerticalShaft => "eixo vertical",
            PartKind.Gearbox => "caixa de engrenagem",
            PartKind.HandCrank => "manivela",
            PartKind.WaterWheel => "roda d'água",
            PartKind.Windmill => "catavento pequeno",
            PartKind.Windmill2 => "catavento",
            PartKind.Windmill3 => "moinho de vento",
            PartKind.Windmill4 => "grande moinho de vento",
            PartKind.Millstone => "moinho",
            PartKind.Workbench => "bancada",
            PartKind.Oven => "forno",
            PartKind.Bed => "cama",
            PartKind.Table => "mesa",
            PartKind.SideTable => "mesa pequena",
            PartKind.Window => "janela",
            PartKind.Door => "porta",
            PartKind.Chest => "baú",
            PartKind.Crate => "caixote",
            PartKind.Strongbox => "cofre",
            PartKind.Rug => "tapete",
            PartKind.FlowerPot => "vaso de flores",
            PartKind.Lamp => "lamparina",
            PartKind.MarketStall => "barraca de venda",
            PartKind.Forge => "forja",
            PartKind.Anvil => "bigorna",
            PartKind.MasonBench => "bancada do artesão de pedra",
            PartKind.TrainingDummy => "boneco de treino",
            PartKind.ApprenticeBench => "bancada de aprendiz",
            PartKind.VillageHearth => "fogueira da vila",
            PartKind.LampPost => "poste de luz",
            PartKind.Beehive => "colmeia",
            PartKind.Fence => "cerca",
            PartKind.Gate => "portão",
            PartKind.Trap => "armadilha",
            PartKind.TrophyStand => "troféu do chefe orc",
            PartKind.Statue => "estátua",
            PartKind.Fountain => "chafariz",
            PartKind.Loom => "tear",
            PartKind.Kiln => "forno de oleiro",
            PartKind.Vase => "vaso pintado",
            PartKind.ClothBanner => "estandarte de tecido",
            PartKind.Ballista => "balista",
            PartKind.Catapult => "catapulta",
            PartKind.Smelter => "fornalha de fundição",
            PartKind.ChainSprocket => "roda dentada",
            PartKind.Well => "poço",
            PartKind.CrystalLamp => "lampião de cristal",
            PartKind.Pedestal => "pedestal",
            PartKind.SilverBell => "sino de prata",
            PartKind.AlchemyBench => "bancada de alquimia",
            PartKind.WeaponRack => "suporte de armas",
            PartKind.MayorDesk => "mesa do prefeito",
            PartKind.Tent => "tenda",
            PartKind.IceBox => "caixa de gelo",
            PartKind.ColdChamber => "câmara fria",
            PartKind.FurRug => "tapete de pele",
            PartKind.OfferingPost => "poste de oferenda",
            PartKind.IgneousAltar => "altar ígneo",
            PartKind.DragonSkull => "crânio do dragão",
            PartKind.AntlerTrophy => "troféu da galhada branca",
            PartKind.StandingStone => "pedra de pé",
            PartKind.ContainmentMarker => "marco de contenção",
            PartKind.Astrolabe => "astrolábio",
            _ => "cadeira",
        };

        /// <summary>Placed objects that take part in mechanical networks.</summary>
        public static bool IsMechanical(PartKind kind) => kind <= PartKind.Millstone || kind == PartKind.ChainSprocket;

        /// <summary>Parts of one voxel can turn in 45° steps; bigger ones only in 90° steps.</summary>
        public static bool AllowsDiagonal(PartKind kind) =>
            kind == PartKind.Shaft || kind == PartKind.Gearbox || kind == PartKind.HandCrank;

        public static bool IsSource(PartKind kind) => kind == PartKind.HandCrank || kind == PartKind.WaterWheel || IsWindmill(kind);

        public static bool IsMachine(PartKind kind) => kind == PartKind.Millstone;

        public static Recipe RecipeOf(PartKind kind) =>
            new Recipe { Input = Item.Grain, InputCount = 3, Output = Item.Flour, OutputCount = 1, ManualPerMinute = 10, PoweredPerMinute = 30, Demand = 4 };

        static void LocalFootprint(PartKind kind, NativeList<int3> cells)
        {
            switch (kind)
            {
                case PartKind.WaterWheel: // the whole square the wheel turns in: its paddles reach 2.5 blocks out
                case PartKind.Windmill:   // the square its sails turn in
                case PartKind.Windmill2:
                case PartKind.Windmill3:
                case PartKind.Windmill4:
                {
                    int r = kind == PartKind.WaterWheel ? WheelRadius : SailRadiusOf(kind);
                    for (int y = -r; y <= r; y++)
                    for (int z = -r; z <= r; z++)
                        cells.Add(new int3(0, y, z));
                    // The bigger mills' bowsprit: a pole forward of the hub (+x) the rigging runs to.
                    for (int x = 1; x <= BowspritOf(kind); x++)
                        cells.Add(new int3(x, 0, 0));
                    break;
                }
                case PartKind.Millstone:
                    for (int y = 0; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                    for (int x = -1; x <= 1; x++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.Bed: // two wide, three long (a sleeper shows a head and a blanket, the boots tucked away), three tall (the blanket over a sleeper)
                    for (int y = 0; y <= 2; y++)
                    for (int z = 0; z <= 1; z++)
                    for (int x = 0; x <= 2; x++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.Door: // the doorway (3 wide, 4 tall, the anchor its middle), and the two rows inside where its leaves swing
                    for (int x = -1; x <= 1; x++)
                    for (int y = 0; y <= 3; y++)
                    for (int z = -2; z <= 0; z++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.Window: // the opening (2 wide, 2 tall, the anchor its left cell), and the row outside where the shutters swing
                    for (int x = 0; x <= 1; x++)
                    for (int y = 0; y <= 1; y++)
                    for (int z = 0; z <= 1; z++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.Workbench: // two blocks long, its top a block up, the tools on it above
                case PartKind.MasonBench:
                case PartKind.AlchemyBench:
                    for (int y = 0; y <= 1; y++)
                    for (int x = 0; x <= 1; x++)
                        cells.Add(new int3(x, y, 0));
                    break;
                case PartKind.ApprenticeBench: // a block, its top a block up, a piece on it above
                    cells.Add(int3.zero);
                    cells.Add(new int3(0, 1, 0));
                    break;
                case PartKind.MarketStall: // three by three, four tall: the counter, the posts and the awning
                case PartKind.Forge: // three by three, four tall: the hearth, the hood and its chimneys
                    for (int y = 0; y < 4; y++)
                    for (int z = 0; z <= 2; z++)
                    for (int x = 0; x <= 2; x++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.ClothBanner: // the pole and its cloth
                    cells.Add(int3.zero);
                    cells.Add(new int3(0, 1, 0));
                    break;
                case PartKind.Ballista: // two by two, two tall: its frame, bow and bolt
                case PartKind.Catapult: // two by two, two tall: its frame and arm
                    for (int y = 0; y <= 1; y++)
                    for (int z = 0; z <= 1; z++)
                    for (int x = 0; x <= 1; x++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.MayorDesk: // H3-1: dois de comprido, um de largura
                    cells.Add(int3.zero);
                    cells.Add(new int3(1, 0, 0));
                    break;
                case PartKind.Table: // two by two, its top a block up
                    for (int z = 0; z <= 1; z++)
                    for (int x = 0; x <= 1; x++)
                        cells.Add(new int3(x, 0, z));
                    break;
                case PartKind.SideTable:
                case PartKind.Chest: // a square chest, its barrel lid arched: one block
                    cells.Add(int3.zero);
                    break;
                case PartKind.Chair: // the back
                case PartKind.TrainingDummy: // a straw figure as tall as a villager
                case PartKind.TrophyStand: // a banner on a pole
                case PartKind.LampPost: // the pole and its lantern
                case PartKind.CrystalLamp: // o poste e o cristal no alto
                case PartKind.SilverBell: // a armação e o sino
                case PartKind.OfferingPost: // H4-6: o poste e a corda
                    cells.Add(int3.zero);
                    cells.Add(new int3(0, 1, 0));
                    break;
                case PartKind.WeaponRack: // F-003 (22/12): três de largura (o modelo tem 2,7), um de fundo, dois de altura
                    for (int y = 0; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                        cells.Add(new int3(x, y, 0));
                    break;
                case PartKind.Trap: // flush with the ground
                    cells.Add(int3.zero);
                    break;
                case PartKind.Astrolabe: // H4-7: dois por dois, dois de altura: a base de pedra e os anéis
                case PartKind.ColdChamber: // H4-3: dois por dois, dois de altura: a câmara de pedra
                    for (int y = 0; y <= 1; y++)
                    for (int z = 0; z <= 1; z++)
                    for (int x = 0; x <= 1; x++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.IgneousAltar: // H4-6: três por três, um de altura
                    for (int z = 0; z <= 2; z++)
                    for (int x = 0; x <= 2; x++)
                        cells.Add(new int3(x, 0, z));
                    break;
                case PartKind.DragonSkull: // H4-6: dois por dois, dois de altura: o pedestal e o crânio
                    for (int y = 0; y <= 1; y++)
                    for (int z = 0; z <= 1; z++)
                    for (int x = 0; x <= 1; x++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.Tent: // H4-3: o mastro do meio (a lona cobre 3 × 3 em volta, sem ocupar)
                    cells.Add(int3.zero);
                    cells.Add(new int3(0, 1, 0));
                    break;
                case PartKind.Smelter: // two by two, three tall: the furnace and its chimney
                case PartKind.Oven: // two by two, nearly three tall: its base, ledge and great block of stone
                case PartKind.Loom: // two by two, a little over two tall: its frame, posts and capping beams
                case PartKind.Kiln: // two by two, nearly three tall: a beehive of brick and its chimney
                    for (int y = 0; y < 3; y++)
                    for (int z = 0; z <= 1; z++)
                    for (int x = 0; x <= 1; x++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.Statue: // two by two, four tall: a villager in stone on a tall pedestal
                    for (int y = 0; y < 4; y++)
                    for (int z = 0; z <= 1; z++)
                    for (int x = 0; x <= 1; x++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.Fountain: // seven by seven, eight tall: a monument of the square, its column and bowls
                    for (int y = 0; y < 8; y++)
                    for (int z = 0; z <= 6; z++)
                    for (int x = 0; x <= 6; x++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.Well: // F-003 (22/12): o poço 07A, dois por dois e três de altura (o telhado)
                    for (int y = 0; y < 3; y++)
                    for (int z = 0; z <= 1; z++)
                    for (int x = 0; x <= 1; x++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.VillageHearth: // EXTRA-10: três por três, o fogo na célula do meio (a âncora)
                    for (int y = 0; y < Hearth.Village.FireRules.Height; y++)
                    for (int z = -Hearth.Village.FireRules.Half; z <= Hearth.Village.FireRules.Half; z++)
                    for (int x = -Hearth.Village.FireRules.Half; x <= Hearth.Village.FireRules.Half; x++)
                        cells.Add(new int3(x, y, z));
                    break;
                case PartKind.AntlerTrophy: // EXTRA-10: dois por dois na face da parede (que fica no −z)
                    for (int y = 0; y <= 1; y++)
                    for (int x = 0; x <= 1; x++)
                        cells.Add(new int3(x, y, 0));
                    break;
                default:
                    cells.Add(int3.zero);
                    break;
            }
        }

        static void LocalPorts(PartKind kind, NativeList<Port> ports)
        {
            switch (kind)
            {
                case PartKind.Shaft:
                case PartKind.WaterWheel:
                case PartKind.Windmill:
                case PartKind.Windmill2:
                case PartKind.ChainSprocket: // a piece of axle with the wheel on it
                    ports.Add(new Port { Cell = int3.zero, Direction = 0 });
                    ports.Add(new Port { Cell = int3.zero, Direction = 4 });
                    break;
                case PartKind.Windmill3:
                case PartKind.Windmill4: // the bowsprit takes the front: the axle leaves at the back
                    ports.Add(new Port { Cell = int3.zero, Direction = 4 });
                    break;
                case PartKind.VerticalShaft:
                    ports.Add(new Port { Cell = int3.zero, Direction = Directions.Up });
                    ports.Add(new Port { Cell = int3.zero, Direction = Directions.Down });
                    break;
                case PartKind.Gearbox:
                    for (byte d = 0; d < 10; d++)
                        ports.Add(new Port { Cell = int3.zero, Direction = d });
                    break;
                case PartKind.HandCrank:
                    ports.Add(new Port { Cell = int3.zero, Direction = 0 });
                    break;
                case PartKind.Millstone: // the drive axle comes in at the middle of the -x side
                    ports.Add(new Port { Cell = new int3(-1, 0, 0), Direction = 4 });
                    break;
                default: // furniture and workshops have no ports
                    break;
            }
        }

        public static void Footprint(PartKind kind, int3 anchor, byte orientation, NativeList<int3> cells)
        {
            int start = cells.Length;
            LocalFootprint(kind, cells);
            for (int i = start; i < cells.Length; i++)
                cells[i] = anchor + Directions.RotateOffset(cells[i], orientation);
        }

        /// <summary>Where and how a villager uses a piece of furniture, if it is used in place
        /// (stations are worked from beside them instead: see Workplaces).</summary>
        public static UseSpot UseOf(PartKind kind) => kind switch
        {
            // Sitting on the seat, back clear of the chair's back.
            PartKind.Chair => new UseSpot { Pose = UsePose.Sit, Local = new float3(0f, 0f, 0.2f), Heading = 0f },
            // Lying along the bed, head to the headboard (-x): the point is in the foot cell, 2.35 from
            // the head end's anchor centre, half way across (the body is drawn half a block further
            // on, so the head rests by the headboard and the blanket reaches the foot).
            PartKind.Bed => new UseSpot { Pose = UsePose.Lie, Local = new float3(2.35f, 0f, 0.45f), Heading = math.PI / 2f },
            _ => default,
        };

        /// <summary>Where a villager stands to open or shut a window: the cell inside the house in
        /// front of it (the window starts a block above the floor), facing it.</summary>
        public static void WindowStand(int3 anchor, byte orientation, out int3 feet, out float heading)
        {
            feet = anchor + Directions.RotateOffset(new int3(0, -1, -1), orientation);
            heading = -orientation * math.PI / 4f; // facing the window: the window's +z
        }

        /// <summary>Where the opener stands, exactly: in front of the middle of the window (between its two cells).</summary>
        public static float3 WindowStandPoint(int3 anchor, byte orientation)
        {
            WindowStand(anchor, orientation, out int3 feet, out _);
            return new float3(feet.x + 0.5f, feet.y, feet.z + 0.5f) + math.mul(Directions.Rotation(orientation), new float3(0.5f, 0f, 0f));
        }

        /// <summary>A use spot in the world: the point on the floor and the heading.</summary>
        public static void UseInWorld(PartKind kind, int3 anchor, byte orientation, out float3 point, out float heading, out UsePose pose)
        {
            UseSpot u = UseOf(kind);
            pose = u.Pose;
            point = new float3(anchor.x + 0.5f, anchor.y, anchor.z + 0.5f) + math.mul(Directions.Rotation(orientation), u.Local);
            heading = u.Heading - orientation * math.PI / 4f;
        }

        /// <summary>F-003 (22/12): o suporte ocupa 2 de altura, mas as lanças em pé chegam a 4,5
        /// blocos do chão: ele só vai onde há tantos blocos livres acima do chão (PlaceError.LowCeiling).</summary>
        public const int RackHeadroom = 5;

        /// <summary>Blocos livres acima do chão que a peça pede além da sua ocupação (0: só a ocupação).</summary>
        public static int Headroom(PartKind kind) => kind == PartKind.WeaponRack ? RackHeadroom : 0;

        /// <summary>Parts villagers walk through although they hold their cells (nothing else can
        /// be put there).</summary>
        public static bool Passable(PartKind kind) => kind == PartKind.Door || kind == PartKind.Rug || kind == PartKind.Gate || kind == PartKind.Trap || kind == PartKind.FurRug;

        /// <summary>Parts the village walks through and raiders do not, until they force them.</summary>
        public static bool Bars(PartKind kind) => kind == PartKind.Door || kind == PartKind.Gate;

        /// <summary>Seconds a raider spends forcing one open.</summary>
        public static float ForceSeconds(PartKind kind) => kind == PartKind.Gate ? 20f : 12f;

        /// <summary>The same for a piece of a given design: a reinforced door holds twice as long.</summary>
        public static float ForceSeconds(PartKind kind, byte style) => ForceSeconds(kind) * (PartStyles.Reinforced(kind, style) ? 2f : 1f)
            * (PartStyles.IsAncient(kind, style) ? 2f : 1f); // H4-5: a madeira ancestral, acumulando com a reforçada

        /// <summary>EXTRA-10: presa numa parede (a que fica no −z da peça); ver WallPieces.</summary>
        public static bool OnWall(PartKind kind) => kind == PartKind.AntlerTrophy;

        /// <summary>Beauty of a piece of a given design: a rough one half, a fine one double (the
        /// village's fire: only once it is of stone).</summary>
        public static float Beauty(PartKind kind, byte style) =>
            kind == PartKind.VillageHearth && style < Hearth.Village.FireRules.Stone ? 0f : Beauty(kind) * (!PartStyles.HasTiers(kind) ? 1f : style == PartStyles.Rough ? 0.5f : style == PartStyles.Fine ? 2f : 1f);

        /// <summary>How much a placed object adds to the beauty of the room it stands in.</summary>
        public static float Beauty(PartKind kind) => kind switch
        {
            PartKind.Bed or PartKind.Table or PartKind.SideTable or PartKind.Window => 1f,
            PartKind.Chair or PartKind.Chest or PartKind.MarketStall => 0.5f,
            PartKind.Rug or PartKind.FlowerPot or PartKind.Lamp => 1.5f,
            // H4-3: o tapete de pele vale um móvel fino (o tapete comum, em dobro).
            PartKind.FurRug => 3f,
            PartKind.LampPost => 0.5f,
            PartKind.CrystalLamp => 1f,
            PartKind.Pedestal => 1f,
            PartKind.StandingStone => 1f,
            PartKind.VillageHearth or PartKind.TrophyStand => 2f,
            PartKind.Fountain => 3f,
            PartKind.Vase => 2f,
            PartKind.ClothBanner => 1.5f,
            PartKind.Statue => 4f,
            PartKind.DragonSkull => 4f,
            PartKind.AntlerTrophy => 4f,
            _ => 0f,
        };

        /// <summary>Coins a piece costs on top of its materials (the square's monuments), paid when it is placed.</summary>
        public static int CoinCost(PartKind kind) => kind switch
        {
            PartKind.Statue => 150,
            PartKind.Fountain => 100,
            _ => 0,
        };

        /// <summary>The square's monuments: they count for the town's score and cheer passers-by.</summary>
        public static bool IsMonument(PartKind kind) => kind == PartKind.Statue || kind == PartKind.Fountain || kind == PartKind.DragonSkull;

        /// <summary>The cells of a passable part villagers walk through: a door's middle column
        /// (through its doorway and the rows inside), so they pass clear of its open leaves and of
        /// the wall beside it.</summary>
        public static void PassableCells(PartKind kind, int3 anchor, byte orientation, NativeList<int3> cells)
        {
            if (kind == PartKind.Rug || kind == PartKind.FurRug || kind == PartKind.Gate || kind == PartKind.Trap) { cells.Add(anchor); return; }
            if (kind != PartKind.Door) return;
            for (int y = 0; y <= 3; y++)
            for (int z = -2; z <= 0; z++)
                cells.Add(anchor + Directions.RotateOffset(new int3(0, y, z), orientation));
        }

        /// <summary>Parts whose sides the player can open and close: two gearboxes side by side can
        /// then stay apart, each turning its own axles; a market stall's sides are ways in or
        /// shelves (Stalls).</summary>
        public static bool Configurable(PartKind kind) => kind == PartKind.Gearbox || kind == PartKind.MarketStall;

        /// <summary>The six sides that can be closed, as directions: +x, -x, +z, -z, up, down.</summary>
        public static readonly byte[] Sides = { 0, 4, 2, 6, Directions.Up, Directions.Down };

        /// <summary>The ports a closed-sides mask shuts: the closed sides themselves, and each
        /// diagonal next to a closed side (a diagonal stays open only between two open sides).</summary>
        public static ushort ClosedPorts(ushort closed)
        {
            ushort ports = closed;
            for (int d = 1; d < 8; d += 2)
                if ((closed & (1 << (d - 1))) != 0 || (closed & (1 << ((d + 1) & 7))) != 0)
                    ports |= (ushort)(1 << d);
            return ports;
        }

        /// <summary>A placed part's ports, without those on its closed sides.</summary>
        public static void Ports(in MechanicalPart part, NativeList<Port> ports)
        {
            int start = ports.Length;
            Ports(part.Kind, part.Anchor, part.Orientation, ports);
            if (part.Closed == 0) return;
            ushort shut = ClosedPorts(part.Closed);
            for (int i = ports.Length - 1; i >= start; i--)
                if ((shut & (1 << ports[i].Direction)) != 0) ports.RemoveAt(i);
        }

        public static void Ports(PartKind kind, int3 anchor, byte orientation, NativeList<Port> ports)
        {
            int start = ports.Length;
            LocalPorts(kind, ports);
            for (int i = start; i < ports.Length; i++)
            {
                Port p = ports[i];
                ports[i] = new Port
                {
                    Cell = anchor + Directions.RotateOffset(p.Cell, orientation),
                    Direction = Directions.Rotate(p.Direction, orientation),
                };
            }
        }
    }

    /// <summary>What MechanicalPart.OpeningStyle means for each kind. Furniture (bed, tables, chair)
    /// comes in three tiers: 0 the common piece, Rough, Fine. A door's style holds two choices: the
    /// surround in its low three bits (plain, carved-medieval, stone, worked) and the leaf above
    /// them (dark boards, framed, knot, diamonds, arch, reinforced with iron).</summary>
    public static class PartStyles
    {
        public const byte Common = 0, Rough = 1, Fine = 2;
        public const int Surrounds = 4, Leaves = 6, ReinforcedLeaf = 5, WorkedSurround = 3;

        public static bool HasTiers(PartKind kind) => kind is PartKind.Bed or PartKind.Table or PartKind.SideTable or PartKind.Chair;
        public static byte Tier(PartKind kind, byte style) => HasTiers(kind) && style <= Fine ? style : Common;
        public static int Surround(byte style) => math.min(style & 7, Surrounds - 1);
        public static int Leaf(byte style) => math.min((style >> 3) & 7, Leaves - 1);
        /// <summary>H4-5: porta ou portão de madeira ancestral (o bit alto do estilo).</summary>
        public const byte AncientBit = 0x40;
        public static byte Ancient(byte style) => (byte)(style | AncientBit);
        public static bool IsAncient(PartKind kind, byte style) => (kind == PartKind.Door || kind == PartKind.Gate) && (style & AncientBit) != 0;
        public static byte Door(int surround, int leaf) => (byte)(surround | leaf << 3);
        public static bool Reinforced(PartKind kind, byte style) => kind == PartKind.Door && Leaf(style) == ReinforcedLeaf;
    }

    /// <summary>A placed mechanical part. Parts are not voxels: they sit in air voxels the
    /// occupancy map reserves, and water passes through them.</summary>
    public struct MechanicalPart : IComponentData
    {
        public int OwnerId;
        public byte OpeningStyle;
        public PartKind Kind;
        public int3 Anchor;
        /// <summary>0..7, in 45° steps; 0 has the part's local +x along world +x.</summary>
        public byte Orientation;
        /// <summary>Index into MechanicsState.Networks, rebuilt when parts change.</summary>
        public int Network;
        /// <summary>Sides a gearbox refuses to connect on, a bit per world direction (only the four
        /// horizontal sides, up and down are set; see PartCatalog.ClosedPorts). 0: every side open.</summary>
        public ushort Closed;
    }

    /// <summary>Something that opens and shuts: a window's shutters.</summary>
    public struct Hinged : IComponentData
    {
        public bool Open;
    }

    /// <summary>A part that puts power into its network.</summary>
    public struct PowerSource : IComponentData
    {
        public float Capacity;
        public float Output;
    }

    /// <summary>
    /// Windmill bookkeeping: what it last found of the land and of the things upwind (looked at
    /// again every few seconds and when the wind turns), and its power, which follows the wind
    /// over a second or two.
    /// </summary>
    public struct Windmill : IComponentData
    {
        public float Exposure;
        public float Shelter;
        /// <summary>Colony seconds when it looks again, and the wind's angle when it last did.</summary>
        public double NextLook;
        public float LookedAngle;
        public float Smoothed;
    }

    /// <summary>Water wheel bookkeeping: how much falling water it has seen.</summary>
    public struct WaterWheel : IComponentData
    {
        public long LastWaterStep;
        /// <summary>Power from the falling water before the wheel's cap, smoothed over a second or two.</summary>
        public float Smoothed;
    }

    public enum MachineStatus : byte
    {
        NoInput,
        /// <summary>Working at the manual rate: no power reaches it.</summary>
        Manual,
        PartlyPowered,
        Powered,
    }

    /// <summary>A machine on a recipe. Power raises its rate from manual toward powered; a
    /// villager is assumed to be operating it (there are no villagers yet).</summary>
    public struct Machine : IComponentData
    {
        public Recipe Recipe;
        public int Input;
        public float Progress;
        public int Produced;
        public bool HasWork;
        public float Satisfaction;
        public float RatePerMinute;
        public MachineStatus Status;
    }

    public struct NetworkInfo
    {
        public int Parts;
        public float Supply;
        public float Demand;
        /// <summary>Share of the demand the supply covers, 0..1.</summary>
        public float Satisfaction;
        /// <summary>Visual rotation speed, radians per second, and the current angle.</summary>
        public float Speed;
        public float Angle;
    }

    /// <summary>Mechanical parts in the world, owned by MechanicsSystem.</summary>
    public struct MechanicsState : IComponentData
    {
        /// <summary>Voxel to the part that occupies it.</summary>
        public NativeHashMap<int3, Entity> Occupancy;
        /// <summary>Occupied voxels villagers may walk through all the same: a door's.</summary>
        public NativeHashSet<int3> Passable;
        /// <summary>Passable voxels that are shut to raiders: a door's and a gate's, until forced.</summary>
        public NativeHashSet<int3> Barriers;
        public NativeList<NetworkInfo> Networks;
        /// <summary>Set when parts are placed or removed: connectivity is rebuilt only then.</summary>
        public bool Dirty;
    }
}
