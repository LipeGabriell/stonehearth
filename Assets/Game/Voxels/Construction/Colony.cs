using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Construction
{
    /// <summary>
    /// Everything a villager can carry, store, craft or trade. Saved as its number: a new item
    /// goes at the end (and becomes <see cref="ItemCatalog.Last"/>), with its own case in every
    /// ItemCatalog switch; a missing case is reported as an error, not quietly drawn as a chair.
    /// </summary>
    public enum Item : byte
    {
        /// <summary>Wood, used whole as in Stonehearth (1 was the plank, gone).</summary>
        Log = 0,
        Stone = 2,
        Grain = 3,
        Flour = 4,
        Bread = 5,
        Berries = 6,
        Axe = 7,
        Pickaxe = 8,
        Hoe = 9,
        Saw = 10,
        Ladle = 11,
        Bed = 12,
        Table = 13,
        Chair = 14,
        Apple = 15,
        Orange = 16,
        Coal = 17,
        CopperOre = 18,
        IronOre = 19,
        GoldOre = 20,
        Chest = 21,
        Crate = 22,
        Wheelbarrow = 23,
        Stew = 24,
        ApplePie = 25,
        IronBar = 26,
        CopperBar = 27,
        IronPickaxe = 28,
        IronAxe = 29,
        Sword = 30,
        StoneBrick = 31,
        /// <summary>The smith's tool (taken up to become a smith).</summary>
        Hammer = 32,
        /// <summary>The mason's tool.</summary>
        Chisel = 33,
        TinOre = 34,
        SilverOre = 35,
        BronzeBar = 36,
        /// <summary>Dark stone, dug from the dark rock: the dark bricks.</summary>
        DarkStone = 37,
        /// <summary>Sandstone, dug from the yellow rock: the sandstone bricks.</summary>
        Sandstone = 38,
        /// <summary>Cave mushrooms: plain food, picked in the caverns.</summary>
        Mushroom = 39,
        /// <summary>A candle lantern: who carries one works at night as by day.</summary>
        Lantern = 40,
        Carrot = 41,
        Turnip = 42,
        Corn = 43,
        Pumpkin = 44,
        /// <summary>Flax: the weaver's fibre (for later), sold meanwhile.</summary>
        Flax = 45,
        /// <summary>Dye from the dye flower: for cloth and paint (for later), sold meanwhile.</summary>
        Dye = 46,
        /// <summary>A tree sapling, left by a felled tree: an experienced farmer plants it.</summary>
        Sapling = 47,
        /// <summary>The fisher's rod (makes a villager a fisher).</summary>
        FishingRod = 48,
        /// <summary>A raw fish: plain food, better roasted.</summary>
        Fish = 49,
        RoastFish = 50,
        Honey = 51,
        /// <summary>Beeswax: candles are made of it.</summary>
        Wax = 52,
        Candle = 53,
        /// <summary>Herbs, found with the berries: for tea.</summary>
        Herbs = 54,
        /// <summary>Herbal tea: drinking it cures a cold.</summary>
        HerbalTea = 55,
        Egg = 56,
        /// <summary>Wool, shorn from the sheep: sold, or for the weaver later.</summary>
        Wool = 57,
        /// <summary>The shepherd's crook (makes a villager a shepherd).</summary>
        Crook = 58,
        Meat = 59,
        /// <summary>The trapper's snares (makes a villager a trapper).</summary>
        Snare = 60,
        /// <summary>The archer's bow.</summary>
        Bow = 61,
        /// <summary>The knight's shield.</summary>
        Shield = 62,
        /// <summary>The healer's bandages.</summary>
        Bandage = 63,
        /// <summary>An iron helmet: a fighter is harder to knock down.</summary>
        Helmet = 64,
        /// <summary>A padded wool vest: a little protection.</summary>
        Vest = 65,
        /// <summary>The orc chief's banner, taken: a trophy for the village (beauty).</summary>
        Trophy = 66,
        /// <summary>The cartographer's compass (makes a villager a cartographer).</summary>
        Compass = 67,
        /// <summary>River clay, dug from the banks: the potter's.</summary>
        Clay = 68,
        /// <summary>Fired clay bricks: a wall material.</summary>
        ClayBrick = 69,
        /// <summary>A painted vase (stands in a room: beauty).</summary>
        Vase = 70,
        /// <summary>A lidded clay pot: pots in the stockpiles keep food longer.</summary>
        Pot = 71,
        /// <summary>Cloth from the weaver's loom.</summary>
        Cloth = 72,
        /// <summary>The weaver's spindle (makes a villager a weaver).</summary>
        Spindle = 73,
        /// <summary>The beekeeper's smoker (makes a villager a beekeeper, once the trade is found).</summary>
        Smoker = 74,
        /// <summary>An iron chain from the smith: laid round two sprockets, it carries the power
        /// from one axle to another (Chains).</summary>
        Chain = 75,
        /// <summary>The carpenter's starter workbench: a placeable item kept in the village stock.</summary>
        Workbench = 76,
        /// <summary>The bard's lute (makes a villager a bard).</summary>
        Lute = 77,
        /// <summary>The slinger's sling (makes a villager a slinger).</summary>
        Sling = 78,
        /// <summary>A raw hide, from an animal the trapper brings in for meat.</summary>
        Hide = 79,
        /// <summary>Leather, tanned from hides by the tanner: for bows and crooks.</summary>
        Leather = 80,
        /// <summary>The tanner's knife (makes a villager a tanner).</summary>
        TanningKnife = 81,
        /// <summary>The crossbowman's crossbow (makes a villager a crossbowman).</summary>
        Crossbow = 82,
        /// <summary>The siege engineer's square (makes a villager a siege engineer).</summary>
        EngineerSquare = 83,
        Smelter = 100,
        WoodenSword = 101,
        /// <summary>A cow's milk (EXTRA-1): food that goes off in two days.</summary>
        Milk = 102,
        /// <summary>The cook's cheese, from milk: food that keeps.</summary>
        Cheese = 103,
        /// <summary>The plough an ox draws for a farmer (EXTRA-1).</summary>
        Plough = 104,
        // H4-1 · cavernas profundas.
        /// <summary>Cristal dos salões profundos (só com picareta de ferro): lampião, lente, alquimia.</summary>
        Crystal = 105,
        /// <summary>Cogumelo luminoso: não é comida; ingrediente (H4-2).</summary>
        GlowMushroom = 106,
        /// <summary>Glândula de rastejante: ingrediente (H4-2).</summary>
        CrawlerGland = 107,
        /// <summary>Peixe cego, dos lagos profundos: comida comum e ingrediente (H4-2).</summary>
        BlindFish = 108,
        /// <summary>Coração de pedra, da sentinela: ingrediente (H4-2) e peça de monumento.</summary>
        StoneHeart = 109,
        /// <summary>Relíquia de uma ruína: vende-se, dá-se de presente ou expõe-se num pedestal.</summary>
        Relic = 110,
        /// <summary>Tábua de conhecimento: levada ao estoque, libera uma coisa (DeepKnowledge).</summary>
        Tablet = 111,
        /// <summary>Lampião de cristal: peça de luz de raio 12 (pede a primeira tábua).</summary>
        CrystalLamp = 112,
        /// <summary>Pedestal de pedra para uma relíquia.</summary>
        Pedestal = 113,
        /// <summary>Lente de cristal para a balista (pede a terceira tábua).</summary>
        CrystalLens = 114,
        SilverBar = 115,
        GoldBar = 116,
        /// <summary>Sino de prata (pede a quinta tábua).</summary>
        SilverBell = 117,
        /// <summary>Joia de ouro (pede a sexta tábua): vale 60 moedas.</summary>
        Jewel = 118,
        /// <summary>A carroça (H2-2): sai do estoque e fica estacionada na vila; leva 24 pilhas.</summary>
        Cart = 119,
        /// <summary>O arreio do curtidor (H2-2): numa carroça, ela leva 32 pilhas.</summary>
        Harness = 120,
        // H4-2 · alquimia.
        /// <summary>Almofariz: a ferramenta do alquimista.</summary>
        Mortar = 121,
        /// <summary>Frasco vazio: cada dose de poção gasta um, que volta quando a dose é usada.</summary>
        Flask = 122,
        /// <summary>A bancada de alquimia (peça do carpinteiro; montada com um vaso).</summary>
        AlchemyBench = 123,
        HealingPotion = 124,
        FeverTonic = 125,
        SightElixir = 126,
        CrawlerOil = 127,
        VigorTonic = 128,
        StoneskinPotion = 129,
        Fertilizer = 130,
        /// <summary>H2-6: a lança de milícia (do carpinteiro), arma de corpo a corpo de quem é convocado.</summary>
        MilitiaSpear = 131,
        /// <summary>H2-6: o suporte de armas (peça do carpinteiro), guarda até 4 armas de milícia.</summary>
        WeaponRack = 132,
        /// <summary>H3-1: a mesa do prefeito (peça do carpinteiro, 2 × 1), a sede da cidade.</summary>
        MayorDesk = 133,
        // H4-3 · montanhas congeladas.
        /// <summary>Pele grossa (cabra-montês, lobo-das-neves): o casaco de pele.</summary>
        ThickPelt = 134,
        /// <summary>Casaco de pele: tira 2 do nível de frio; não é armadura.</summary>
        FurCoat = 135,
        /// <summary>Tenda do tecelão: um grupo a leva; armada, é teto (e fogo com uma tora).</summary>
        Tent = 136,
        /// <summary>Gelo cortado: derrete em 3 dias fora do bioma Frio; vai à caixa de gelo.</summary>
        Ice = 137,
        /// <summary>Cristal glacial (picareta de ferro): câmara fria, alquimia.</summary>
        GlacialCrystal = 138,
        /// <summary>Flor-da-neve: o elixir de calor.</summary>
        Snowflower = 139,
        /// <summary>Pele do urso-gigante: o tapete de pele.</summary>
        GiantBearPelt = 140,
        /// <summary>Caixa de gelo (peça do carpinteiro): com gelo, a comida perto não estraga.</summary>
        IceBox = 141,
        /// <summary>Câmara fria (peça do artesão de pedra): o mesmo, sem gastar nada.</summary>
        ColdChamber = 142,
        /// <summary>Elixir de calor: tira 2 do nível de frio, somando com a roupa.</summary>
        WarmthElixir = 143,
        /// <summary>Tapete de pele de urso-gigante: beleza de móvel fino.</summary>
        FurRug = 144,
        // H4-6 · vulcão, dragão e Mago de Fogo.
        /// <summary>Obsidiana (picareta de ferro): bloco de construção, ponta de flecha, o altar ígneo.</summary>
        Obsidian = 145,
        /// <summary>Enxofre das fumarolas (renasce em 6 dias): o pote incendiário.</summary>
        Sulfur = 146,
        /// <summary>Cinza do anel do vulcão: adubo (a próxima colheita do canteiro cresce 25% mais rápido).</summary>
        Ash = 147,
        /// <summary>Ferro negro dos túneis de lava (picareta de ferro): o aço negro.</summary>
        BlackIronOre = 148,
        /// <summary>Aço negro, da fornalha: ferramentas a 1,5 e a espada de aço negro.</summary>
        BlackSteelBar = 149,
        /// <summary>Cristal ígneo (ninho e túneis fundos; não renasce): o altar e o catalisador.</summary>
        IgneousCrystal = 150,
        /// <summary>Núcleo ígneo (elemental de fogo, tesouro do dragão): o catalisador.</summary>
        IgneousCore = 151,
        /// <summary>Couro de salamandra: o traje de salamandra.</summary>
        SalamanderHide = 152,
        /// <summary>Escama do dragão vencido: a armadura de escamas.</summary>
        DragonScale = 153,
        /// <summary>Traje de salamandra (no lugar do colete ou do casaco): sem ele, o calor do vulcão fere e atrasa.</summary>
        SalamanderSuit = 154,
        /// <summary>Armadura de escamas de dragão: defesa +3; o calor e o sopro pela metade.</summary>
        ScaleArmor = 155,
        /// <summary>Flecha de obsidiana: o Arqueiro que as tem ataca com +1 (gasta 1 por ataque em que lutou).</summary>
        ObsidianArrow = 156,
        /// <summary>Pote incendiário (munição de catapulta): queima a madeira num raio de 2 e fere quem está ali.</summary>
        FirePot = 157,
        /// <summary>Catalisador (bancada de alquimia): faz o altar ígneo.</summary>
        Catalyst = 158,
        /// <summary>Poste de oferenda (peça do carpinteiro): um animal amarrado nele, o dragão o leva e a Ira cai 20.</summary>
        OfferingPost = 159,
        /// <summary>Altar ígneo (3 × 3, junto à lava): o rito do Mago de Fogo.</summary>
        IgneousAltar = 160,
        /// <summary>Crânio do dragão: peça de monumento.</summary>
        DragonSkull = 161,
        /// <summary>Picareta de aço negro: trabalha a 1,5.</summary>
        BlackPickaxe = 162,
        /// <summary>Machado de aço negro: trabalha a 1,5.</summary>
        BlackAxe = 163,
        /// <summary>Espada de aço negro: o Guarda ataca a 5,5.</summary>
        BlackSword = 164,
        // H4-5 · floresta ancestral e o Druida: 165 a 174 (depois do vulcão).
        /// <summary>Tora ancestral: de árvore ancestral derrubada ou de galho caído na floresta.</summary>
        AncientLog = 165,
        /// <summary>Seiva de árvore ancestral (sangrada; uma a cada 3 dias por árvore).</summary>
        Sap = 166,
        /// <summary>Flor-da-lua, colhida à noite nas clareiras da floresta.</summary>
        Moonflower = 167,
        /// <summary>Muda ancestral: presente do espírito; plantada na vila, vira árvore em 20 dias.</summary>
        AncientSapling = 168,
        /// <summary>Galhada branca de um cervo-branco morto.</summary>
        WhiteAntler = 169,
        /// <summary>O cajado: a ferramenta do Druida (2 toras ancestrais).</summary>
        DruidStaff = 170,
        /// <summary>Arco longo do arqueiro: alcance +2 sobre o arco.</summary>
        Longbow = 171,
        MoonTea = 172,
        SapBalm = 173,
        /// <summary>A pedra de pé do artesão de pedra (o bosque do druida).</summary>
        StandingStone = 174,
        // H4-4 · pântano corrompido: 175 a 189.
        /// <summary>Turfa (sob a lama): 2 valem 1 carvão nas receitas.</summary>
        Peat = 175,
        /// <summary>Resina de salgueiro-do-brejo sangrado: passadiço, incenso.</summary>
        Resin = 176,
        /// <summary>Flor-do-brejo, da beira d'água: o antídoto.</summary>
        SwampFlower = 177,
        /// <summary>Fungo tóxico, do chão da mancha: o veneno de lâmina.</summary>
        ToxicFungus = 178,
        /// <summary>Erva-de-bruxa, da mancha perto da água: o tônico de sangue.</summary>
        WitchWeed = 179,
        /// <summary>Essência de criatura corrompida: tônico de sangue; pagamento à bruxa.</summary>
        Essence = 180,
        /// <summary>Couro escamado (lagarto-do-brejo): o colete de escamas.</summary>
        ScaledHide = 181,
        /// <summary>Seda de aranha gigante: 2 sedas = 1 pano no tear.</summary>
        Silk = 182,
        /// <summary>Máscara de ervas (tecelão): Miasma pela metade; gasta-se em 3 dias na mancha.</summary>
        HerbMask = 183,
        /// <summary>Colete de escamas (curtidor): armadura +1,25 e Miasma 25% mais lento.</summary>
        ScaleVest = 184,
        /// <summary>Marco de contenção (pedreiro): a mancha não avança a menos de 12 dele.</summary>
        ContainmentMarker = 185,
        Antidote = 186,
        RepellentIncense = 187,
        BladePoison = 188,
        BloodTonic = 189,
        // H4-7 · eventos mundiais (190 a 194).
        /// <summary>Minério de ferro-do-céu: o nódulo do fundo de uma cratera de meteoro (não renasce).</summary>
        SkyIronOre = 190,
        /// <summary>Barra de ferro-do-céu (ferreiro, fornalha: 2 minérios e 1 carvão).</summary>
        SkyIronBar = 191,
        /// <summary>Estilhaço estelar: achado em 1 de cada 2 crateras; vale por um núcleo ígneo no catalisador.</summary>
        StarShard = 192,
        /// <summary>Lâmina estelar (ferreiro, 3 barras): a espada do Guarda, ataque 6,5; não se gasta.</summary>
        StarBlade = 193,
        /// <summary>Astrolábio (Engenheiro: 3 barras de ferro-do-céu e 4 tijolos): peça 2 × 2 a céu aberto.</summary>
        Astrolabe = 194,
        Kiln = 99,
        Anvil = 98,
        Forge = 97,
        Millstone = 96,
        Oven = 95,
        ClothBanner = 94,
        Lamp = 93,
        FlowerPot = 92,
        Rug = 91,
        MasonBench = 90,
        Loom = 89,
        LampPost = 88,
        ApprenticeBench = 87,
        TrainingDummy = 86,
        MarketStall = 85,
        Strongbox = 84,
    }

    /// <summary>
    /// The colony's stock as counts per item. With stockpiles in the world it is the sum of what
    /// lies in them (StockSystem keeps it up to date); without (tests, sandbox) systems take from
    /// and give to these counts directly.
    /// </summary>
    /// <summary>
    /// Building by Stonehearth's measure: one log or one stone lays several blocks. The first
    /// block of a material uses up a whole unit and leaves the rest here as blocks already paid
    /// for, which the next blocks of it use first (one per settlement, on its entity; the village's
    /// is the colony: BASE-3).
    /// </summary>
    public struct BuildCredit : IComponentData
    {
        public const int BlocksPerResource = 24;
        FixedList512Bytes<byte> _blocks;
        /// <summary>Blocks of each material taken down or dug out since the last unit came back.</summary>
        FixedList512Bytes<byte> _taken;

        public int Get(Item item) => (int)item < _blocks.Length ? _blocks[(int)item] : 0;

        void Set(Item item, int blocks)
        {
            while (_blocks.Length <= (int)item) _blocks.Add(0);
            _blocks[(int)item] = (byte)math.clamp(blocks, 0, 255);
        }

        /// <summary>Lay a block with what is already paid for, if there is some.</summary>
        public bool TryUse(Item item)
        {
            int blocks = Get(item);
            if (blocks <= 0) return false;
            Set(item, blocks - 1);
            return true;
        }

        /// <summary>Uma unidade entregue que ainda não foi para bloco nenhum (o outro material dele falta).</summary>
        public void Deliver(Item item, int blocks) => Set(item, Get(item) + blocks);

        /// <summary>A whole unit went into a block: the rest of it is credit.</summary>
        public void Paid(Item item, int blocks = BlocksPerResource) => Set(item, Get(item) + blocks - 1);

        /// <summary>How many units so many blocks take.</summary>
        public static int Resources(int blocks) => (blocks + BlocksPerResource - 1) / BlocksPerResource;

        /// <summary>Blocks of natural rock dug for each stone.</summary>
        public const int RockPerStone = 48;
        public const int LoosePerStone = 4;
        public const int TrunkPerLog = 12;

        // All fractions use the same denominator, including mixed sources and save files.
        public int Recovered(Item item) => (int)item < _taken.Length ? _taken[(int)item] : 0;
        public int[] Capture()
        {
            var data = new int[ItemCatalog.Count * 2];
            for (int i = 0; i < ItemCatalog.Count; i++)
            {
                data[2 * i] = Get((Item)i);
                data[2 * i + 1] = Recovered((Item)i);
            }
            return data;
        }

        public static BuildCredit Restore(int[] data)
        {
            var credit = new BuildCredit();
            for (int i = 0; i < ItemCatalog.Count && 2 * i + 1 < data.Length; i++)
            {
                credit.Set((Item)i, data[2 * i]);
                credit._taken.Add((byte)math.clamp(data[2 * i + 1], 0, RockPerStone - 1));
            }
            return credit;
        }

        /// <summary>A block of this material taken down or dug out: true when it makes up a whole
        /// unit again, which then goes back to the stock. What was built gives back what it cost (one
        /// in BlocksPerResource), natural rock much less (one in RockPerStone).</summary>
        public bool GiveBack(Item item, bool natural = false) =>
            Recover(item, natural ? RockPerStone : BlocksPerResource);

        public bool Recover(Item item, int blocksPerUnit)
        {
            while (_taken.Length <= (int)item) _taken.Add(0);
            int taken = _taken[(int)item] + RockPerStone / blocksPerUnit;
            _taken[(int)item] = (byte)(taken % RockPerStone);
            return taken >= RockPerStone;
        }

        /// <summary>O crédito de um assentamento (sem dizer qual, o da vila).</summary>
        public static BuildCredit Of(EntityManager em, Entity place = default)
        {
            if (place == Entity.Null) place = Colony.Ensure(em);
            return em.HasComponent<BuildCredit>(place) ? em.GetComponentData<BuildCredit>(place) : default;
        }

        public static void Save(EntityManager em, in BuildCredit credit, Entity place = default)
        {
            if (place == Entity.Null) place = Colony.Ensure(em);
            if (em.HasComponent<BuildCredit>(place)) em.SetComponentData(place, credit);
            else em.AddComponentData(place, credit);
        }
    }

    public struct ColonyStock : IComponentData
    {
        public const int ItemCount = ItemCatalog.Count;
        // H4-2: os itens passaram de 127; em short cabem 255 itens no mesmo espaço (até 32 767 de cada).
        FixedList512Bytes<short> _counts;

        public int Log { get => Get(Item.Log); set => Set(Item.Log, value); }
        public int Stone { get => Get(Item.Stone); set => Set(Item.Stone, value); }
        public int Grain { get => Get(Item.Grain); set => Set(Item.Grain, value); }
        public int Flour { get => Get(Item.Flour); set => Set(Item.Flour, value); }

        public int Get(Item item) => (int)item < _counts.Length ? _counts[(int)item] : 0;

        /// <summary>Portions of food of every kind.</summary>
        public int Food
        {
            get
            {
                int food = 0;
                foreach (Item item in ItemCatalog.Foods) food += Get(item);
                return food;
            }
        }

        public void Set(Item item, int value)
        {
            while (_counts.Length <= (int)item) _counts.Add(0);
            _counts[(int)item] = (short)math.clamp(value, short.MinValue, short.MaxValue);
        }

        public void Add(Item item, int amount) => Set(item, Get(item) + amount);

        public bool TryTake(Item item, int amount)
        {
            if (Get(item) < amount) return false;
            Add(item, -amount);
            return true;
        }

        public void Clear() => _counts.Clear();

        /// <summary>As mesmas contagens (barato: compara a memória).</summary>
        public bool Same(in ColonyStock other) => _counts.Equals(other._counts);

        public int Total
        {
            get
            {
                int total = 0;
                for (int i = 0; i < _counts.Length; i++) total += _counts[i];
                return total;
            }
        }

        public override string ToString()
        {
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < ItemCount; i++)
            {
                int n = Get((Item)i);
                if (n == 0) continue;
                if (text.Length > 0) text.Append(" · ");
                text.Append(ItemCatalog.Name((Item)i).ToLowerInvariant()).Append(' ').Append(n);
            }
            return text.Length == 0 ? "vazio" : text.ToString();
        }
    }

    /// <summary>Names, colours and values of items. Prototype numbers.</summary>
    public static class ItemCatalog
    {
        /// <summary>The last item of the enum: move it when an item is added at the end.</summary>
        public const Item Last = Item.Astrolabe;
        public const int Count = (int)Last + 1;
        // Slot 1 is reserved for planks in legacy saves.
        // A numeração é contígua de 0 a Last (as frentes H4-3, H4-6 e H4-5 juntas: 134 a 174).
        public static bool IsDefined(Item item) => (int)item < Count && (int)item != 1;

        /// <summary>An item a switch has no case for: reported (tests fail on it), never silent.</summary>
        static T Missing<T>(Item item, T fallback, string what)
        {
            UnityEngine.Debug.LogError($"ItemCatalog: item {item} ({(int)item}) não tem {what}.");
            return fallback;
        }

        public static string Name(Item item) => item switch
        {
            Item.Log => "Tora",
            Item.Stone => "Pedra",
            Item.Grain => "Trigo",
            Item.Flour => "Farinha",
            Item.Bread => "Pão",
            Item.Berries => "Frutinhas",
            Item.Axe => "Machado",
            Item.Pickaxe => "Picareta",
            Item.Hoe => "Enxada",
            Item.Saw => "Serrote",
            Item.Ladle => "Concha",
            Item.Bed => "Cama",
            Item.Table => "Mesa",
            Item.Apple => "Maçã",
            Item.Orange => "Laranja",
            Item.Coal => "Carvão",
            Item.CopperOre => "Minério de cobre",
            Item.IronOre => "Minério de ferro",
            Item.GoldOre => "Minério de ouro",
            Item.Chair => "Cadeira",
            Item.Chest => "Baú",
            Item.Crate => "Caixote",
            Item.Wheelbarrow => "Carrinho de mão",
            Item.Stew => "Ensopado",
            Item.ApplePie => "Torta de maçã",
            Item.IronBar => "Barra de ferro",
            Item.CopperBar => "Barra de cobre",
            Item.IronPickaxe => "Picareta de ferro",
            Item.IronAxe => "Machado de ferro",
            Item.Sword => "Espada de ferro",
            Item.WoodenSword => "Espada de madeira",
            Item.StoneBrick => "Tijolo de pedra",
            Item.Hammer => "Martelo",
            Item.Chisel => "Cinzel",
            Item.TinOre => "Minério de estanho",
            Item.SilverOre => "Minério de prata",
            Item.BronzeBar => "Barra de bronze",
            Item.DarkStone => "Pedra escura",
            Item.Sandstone => "Arenito",
            Item.Mushroom => "Cogumelos",
            Item.Lantern => "Lanterna",
            Item.Carrot => "Cenoura",
            Item.Turnip => "Nabo",
            Item.Corn => "Milho",
            Item.Pumpkin => "Abóbora",
            Item.Flax => "Linho",
            Item.Dye => "Tinta",
            Item.Sapling => "Muda de árvore",
            Item.FishingRod => "Vara de pescar",
            Item.Fish => "Peixe",
            Item.RoastFish => "Peixe assado",
            Item.Honey => "Mel",
            Item.Wax => "Cera",
            Item.Candle => "Vela",
            Item.Herbs => "Ervas",
            Item.HerbalTea => "Chá de ervas",
            Item.Egg => "Ovos",
            Item.Wool => "Lã",
            Item.Crook => "Cajado",
            Item.Meat => "Carne",
            Item.Snare => "Armadilhas",
            Item.Bow => "Arco",
            Item.Shield => "Escudo",
            Item.Bandage => "Ataduras",
            Item.Helmet => "Elmo de ferro",
            Item.Vest => "Colete acolchoado",
            Item.Trophy => "Troféu do chefe",
            Item.Compass => "Bússola",
            Item.Clay => "Argila",
            Item.ClayBrick => "Tijolo de barro",
            Item.Vase => "Vaso",
            Item.Pot => "Pote de barro",
            Item.Cloth => "Tecido",
            Item.Spindle => "Fuso",
            Item.Smoker => "Fumigador",
            Item.Chain => "Corrente de ferro",
            Item.Workbench => "Bancada de carpinteiro",
            Item.Lute => "Alaúde",
            Item.Sling => "Funda",
            Item.Hide => "Pele",
            Item.Leather => "Couro",
            Item.TanningKnife => "Faca de curtidor",
            Item.Crossbow => "Besta",
            Item.EngineerSquare => "Esquadro de engenheiro",
            Item.Smelter => "Fornalha de fundição",
            Item.Kiln => "Forno de oleiro",
            Item.Anvil => "Bigorna",
            Item.Forge => "Forja",
            Item.Millstone => "Moinho",
            Item.Oven => "Forno",
            Item.ClothBanner => "Estandarte de tecido",
            Item.Lamp => "Lamparina",
            Item.FlowerPot => "Vaso de flores",
            Item.Rug => "Tapete",
            Item.MasonBench => "Bancada do artesão de pedra",
            Item.Loom => "Tear",
            Item.LampPost => "Poste de luz",
            Item.ApprenticeBench => "Bancada de aprendiz",
            Item.TrainingDummy => "Boneco de treino",
            Item.MarketStall => "Barraca de venda",
            Item.Strongbox => "Cofre",
            Item.Milk => "Leite",
            Item.Cheese => "Queijo",
            Item.Plough => "Arado",
            Item.Crystal => "Cristal",
            Item.GlowMushroom => "Cogumelo luminoso",
            Item.CrawlerGland => "Glândula de rastejante",
            Item.BlindFish => "Peixe cego",
            Item.StoneHeart => "Coração de pedra",
            Item.Relic => "Relíquia",
            Item.Tablet => "Tábua antiga",
            Item.CrystalLamp => "Lampião de cristal",
            Item.Pedestal => "Pedestal",
            Item.CrystalLens => "Lente de cristal",
            Item.SilverBar => "Barra de prata",
            Item.GoldBar => "Barra de ouro",
            Item.SilverBell => "Sino de prata",
            Item.Jewel => "Joia de ouro",
            Item.Cart => "Carroça",
            Item.Harness => "Arreio",
            Item.Mortar => "Almofariz",
            Item.Flask => "Frasco",
            Item.AlchemyBench => "Bancada de alquimia",
            Item.HealingPotion => "Poção de cura",
            Item.FeverTonic => "Tônico de febre",
            Item.SightElixir => "Elixir de visão",
            Item.CrawlerOil => "Óleo de rastejante",
            Item.VigorTonic => "Tônico de vigor",
            Item.StoneskinPotion => "Pele de pedra",
            Item.Fertilizer => "Adubo alquímico",
            Item.MilitiaSpear => "Lança de milícia",
            Item.WeaponRack => "Suporte de armas",
            Item.MayorDesk => "Mesa do prefeito",
            Item.ThickPelt => "Pele grossa",
            Item.FurCoat => "Casaco de pele",
            Item.Tent => "Tenda",
            Item.Ice => "Gelo",
            Item.GlacialCrystal => "Cristal glacial",
            Item.Snowflower => "Flor-da-neve",
            Item.GiantBearPelt => "Pele de urso-gigante",
            Item.IceBox => "Caixa de gelo",
            Item.ColdChamber => "Câmara fria",
            Item.WarmthElixir => "Elixir de calor",
            Item.FurRug => "Tapete de pele",
            Item.Obsidian => "Obsidiana",
            Item.Sulfur => "Enxofre",
            Item.Ash => "Cinza",
            Item.BlackIronOre => "Minério de ferro negro",
            Item.BlackSteelBar => "Barra de aço negro",
            Item.IgneousCrystal => "Cristal ígneo",
            Item.IgneousCore => "Núcleo ígneo",
            Item.SalamanderHide => "Couro de salamandra",
            Item.DragonScale => "Escama de dragão",
            Item.SalamanderSuit => "Traje de salamandra",
            Item.ScaleArmor => "Armadura de escamas",
            Item.ObsidianArrow => "Flecha de obsidiana",
            Item.FirePot => "Pote incendiário",
            Item.Catalyst => "Catalisador",
            Item.OfferingPost => "Poste de oferenda",
            Item.IgneousAltar => "Altar ígneo",
            Item.DragonSkull => "Crânio do dragão",
            Item.BlackPickaxe => "Picareta de aço negro",
            Item.BlackAxe => "Machado de aço negro",
            Item.BlackSword => "Espada de aço negro",
            Item.AncientLog => "Tora ancestral",
            Item.Sap => "Seiva",
            Item.Moonflower => "Flor-da-lua",
            Item.AncientSapling => "Muda ancestral",
            Item.WhiteAntler => "Galhada branca",
            Item.DruidStaff => "Cajado de druida",
            Item.Longbow => "Arco longo",
            Item.MoonTea => "Chá da lua",
            Item.SapBalm => "Bálsamo de seiva",
            Item.StandingStone => "Pedra de pé",
            Item.Peat => "Turfa",
            Item.Resin => "Resina",
            Item.SwampFlower => "Flor-do-brejo",
            Item.ToxicFungus => "Fungo tóxico",
            Item.WitchWeed => "Erva-de-bruxa",
            Item.Essence => "Essência",
            Item.ScaledHide => "Couro escamado",
            Item.Silk => "Seda",
            Item.HerbMask => "Máscara de ervas",
            Item.ScaleVest => "Colete de escamas",
            Item.ContainmentMarker => "Marco de contenção",
            Item.Antidote => "Antídoto",
            Item.RepellentIncense => "Incenso repelente",
            Item.BladePoison => "Veneno de lâmina",
            Item.BloodTonic => "Tônico de sangue",
            Item.SkyIronOre => "Minério de ferro-do-céu",
            Item.SkyIronBar => "Barra de ferro-do-céu",
            Item.StarShard => "Estilhaço estelar",
            Item.StarBlade => "Lâmina estelar",
            Item.Astrolabe => "Astrolábio",
            _ => Missing(item, "?", "nome"),
        };

        /// <summary>A quantity followed by a naturally inflected item name, for player-facing text.</summary>
        public static string CountName(Item item, int count)
        {
            string noun = item switch
            {
                Item.Berries when count == 1 => "frutinha",
                Item.Mushroom when count == 1 => "cogumelo",
                Item.Egg when count == 1 => "ovo",
                Item.Snare when count == 1 => "armadilha",
                Item.Bandage when count == 1 => "atadura",
                Item.Herbs when count == 1 => "erva",
                Item.Berries => "frutinhas",
                Item.Mushroom => "cogumelos",
                Item.Egg => "ovos",
                Item.Snare => "armadilhas",
                Item.Bandage => "ataduras",
                Item.Herbs => "ervas",
                Item.Grain => count == 1 ? "unidade de trigo" : "unidades de trigo",
                Item.Flour => count == 1 ? "porção de farinha" : "porções de farinha",
                Item.Bread => count == 1 ? "pão" : "pães",
                Item.Flax => count == 1 ? "unidade de linho" : "unidades de linho",
                Item.Clay => count == 1 ? "unidade de argila" : "unidades de argila",
                Item.Honey => count == 1 ? "pote de mel" : "potes de mel",
                Item.Wax => count == 1 ? "unidade de cera" : "unidades de cera",
                Item.Meat => count == 1 ? "porção de carne" : "porções de carne",
                Item.Wheelbarrow => count == 1 ? "carrinho de mão" : "carrinhos de mão",
                Item.Apple => count == 1 ? "maçã" : "maçãs",
                Item.Sapling => count == 1 ? "muda de árvore" : "mudas de árvore",
                Item.ApplePie => count == 1 ? "torta de maçã" : "tortas de maçã",
                Item.IronBar => count == 1 ? "barra de ferro" : "barras de ferro",
                Item.CopperBar => count == 1 ? "barra de cobre" : "barras de cobre",
                Item.BronzeBar => count == 1 ? "barra de bronze" : "barras de bronze",
                Item.IronPickaxe => count == 1 ? "picareta de ferro" : "picaretas de ferro",
                Item.IronAxe => count == 1 ? "machado de ferro" : "machados de ferro",
                Item.StoneBrick => count == 1 ? "tijolo de pedra" : "tijolos de pedra",
                Item.ClayBrick => count == 1 ? "tijolo de barro" : "tijolos de barro",
                Item.TinOre => count == 1 ? "minério de estanho" : "minérios de estanho",
                Item.SilverOre => count == 1 ? "minério de prata" : "minérios de prata",
                Item.CopperOre => count == 1 ? "minério de cobre" : "minérios de cobre",
                Item.IronOre => count == 1 ? "minério de ferro" : "minérios de ferro",
                Item.GoldOre => count == 1 ? "minério de ouro" : "minérios de ouro",
                Item.DarkStone => count == 1 ? "pedra escura" : "pedras escuras",
                Item.Sandstone => count == 1 ? "bloco de arenito" : "blocos de arenito",
                Item.Pot => count == 1 ? "pote de barro" : "potes de barro",
                Item.RoastFish => count == 1 ? "peixe assado" : "peixes assados",
                Item.Trophy => count == 1 ? "troféu do chefe" : "troféus do chefe",
                Item.HerbalTea => count == 1 ? "chá de ervas" : "chás de ervas",
                Item.Chest => count == 1 ? "baú" : "baús",
                Item.Vest => count == 1 ? "colete acolchoado" : "coletes acolchoados",
                Item.Helmet => count == 1 ? "elmo de ferro" : "elmos de ferro",
                Item.FishingRod => count == 1 ? "vara de pescar" : "varas de pescar",
                Item.Candle => count == 1 ? "vela" : "velas",
                Item.Crook => count == 1 ? "cajado" : "cajados",
                Item.Spindle => count == 1 ? "fuso" : "fusos",
                Item.Smoker => count == 1 ? "fumigador" : "fumigadores",
                Item.Chain => count == 1 ? "corrente de ferro" : "correntes de ferro",
                Item.Lute => count == 1 ? "alaúde" : "alaúdes",
                Item.Sling => count == 1 ? "funda" : "fundas",
                Item.Hide => count == 1 ? "pele" : "peles",
                Item.Leather => count == 1 ? "couro" : "couros",
                Item.TanningKnife => count == 1 ? "faca de curtidor" : "facas de curtidor",
                Item.Crossbow => count == 1 ? "besta" : "bestas",
                Item.EngineerSquare => count == 1 ? "esquadro de engenheiro" : "esquadros de engenheiro",
                Item.GlowMushroom => count == 1 ? "cogumelo luminoso" : "cogumelos luminosos",
                Item.CrawlerGland => count == 1 ? "glândula de rastejante" : "glândulas de rastejante",
                Item.BlindFish => count == 1 ? "peixe cego" : "peixes cegos",
                Item.StoneHeart => count == 1 ? "coração de pedra" : "corações de pedra",
                Item.Tablet => count == 1 ? "tábua antiga" : "tábuas antigas",
                Item.CrystalLamp => count == 1 ? "lampião de cristal" : "lampiões de cristal",
                Item.CrystalLens => count == 1 ? "lente de cristal" : "lentes de cristal",
                Item.SilverBar => count == 1 ? "barra de prata" : "barras de prata",
                Item.GoldBar => count == 1 ? "barra de ouro" : "barras de ouro",
                Item.SilverBell => count == 1 ? "sino de prata" : "sinos de prata",
                Item.Jewel => count == 1 ? "joia de ouro" : "joias de ouro",
                Item.Cart => count == 1 ? "carroça" : "carroças",
                Item.Harness => count == 1 ? "arreio" : "arreios",
                Item.HealingPotion => count == 1 ? "poção de cura" : "poções de cura",
                Item.FeverTonic => count == 1 ? "tônico de febre" : "tônicos de febre",
                Item.SightElixir => count == 1 ? "elixir de visão" : "elixires de visão",
                Item.CrawlerOil => count == 1 ? "óleo de rastejante" : "óleos de rastejante",
                Item.VigorTonic => count == 1 ? "tônico de vigor" : "tônicos de vigor",
                Item.StoneskinPotion => count == 1 ? "pele de pedra" : "doses de pele de pedra",
                Item.Fertilizer => count == 1 ? "adubo alquímico" : "doses de adubo alquímico",
                Item.MilitiaSpear => count == 1 ? "lança de milícia" : "lanças de milícia",
                Item.WeaponRack => count == 1 ? "suporte de armas" : "suportes de armas",
                Item.MayorDesk => count == 1 ? "mesa do prefeito" : "mesas do prefeito",
                Item.AlchemyBench => count == 1 ? "bancada de alquimia" : "bancadas de alquimia",
                Item.ThickPelt => count == 1 ? "pele grossa" : "peles grossas",
                Item.FurCoat => count == 1 ? "casaco de pele" : "casacos de pele",
                Item.Ice => count == 1 ? "bloco de gelo" : "blocos de gelo",
                Item.GlacialCrystal => count == 1 ? "cristal glacial" : "cristais glaciais",
                Item.Snowflower => count == 1 ? "flor-da-neve" : "flores-da-neve",
                Item.GiantBearPelt => count == 1 ? "pele de urso-gigante" : "peles de urso-gigante",
                Item.IceBox => count == 1 ? "caixa de gelo" : "caixas de gelo",
                Item.ColdChamber => count == 1 ? "câmara fria" : "câmaras frias",
                Item.WarmthElixir => count == 1 ? "elixir de calor" : "elixires de calor",
                Item.FurRug => count == 1 ? "tapete de pele" : "tapetes de pele",
                Item.Obsidian => count == 1 ? "obsidiana" : "obsidianas",
                Item.Sulfur => count == 1 ? "porção de enxofre" : "porções de enxofre",
                Item.Ash => count == 1 ? "saco de cinza" : "sacos de cinza",
                Item.BlackIronOre => count == 1 ? "minério de ferro negro" : "minérios de ferro negro",
                Item.BlackSteelBar => count == 1 ? "barra de aço negro" : "barras de aço negro",
                Item.IgneousCrystal => count == 1 ? "cristal ígneo" : "cristais ígneos",
                Item.IgneousCore => count == 1 ? "núcleo ígneo" : "núcleos ígneos",
                Item.SalamanderHide => count == 1 ? "couro de salamandra" : "couros de salamandra",
                Item.DragonScale => count == 1 ? "escama de dragão" : "escamas de dragão",
                Item.SalamanderSuit => count == 1 ? "traje de salamandra" : "trajes de salamandra",
                Item.ScaleArmor => count == 1 ? "armadura de escamas" : "armaduras de escamas",
                Item.ObsidianArrow => count == 1 ? "flecha de obsidiana" : "flechas de obsidiana",
                Item.FirePot => count == 1 ? "pote incendiário" : "potes incendiários",
                Item.Catalyst => count == 1 ? "catalisador" : "catalisadores",
                Item.OfferingPost => count == 1 ? "poste de oferenda" : "postes de oferenda",
                Item.IgneousAltar => count == 1 ? "altar ígneo" : "altares ígneos",
                Item.DragonSkull => count == 1 ? "crânio do dragão" : "crânios do dragão",
                Item.BlackPickaxe => count == 1 ? "picareta de aço negro" : "picaretas de aço negro",
                Item.BlackAxe => count == 1 ? "machado de aço negro" : "machados de aço negro",
                Item.BlackSword => count == 1 ? "espada de aço negro" : "espadas de aço negro",
                Item.AncientLog => count == 1 ? "tora ancestral" : "toras ancestrais",
                Item.Sap => count == 1 ? "porção de seiva" : "porções de seiva",
                Item.Moonflower => count == 1 ? "flor-da-lua" : "flores-da-lua",
                Item.AncientSapling => count == 1 ? "muda ancestral" : "mudas ancestrais",
                Item.WhiteAntler => count == 1 ? "galhada branca" : "galhadas brancas",
                Item.DruidStaff => count == 1 ? "cajado de druida" : "cajados de druida",
                Item.Longbow => count == 1 ? "arco longo" : "arcos longos",
                Item.MoonTea => count == 1 ? "chá da lua" : "doses de chá da lua",
                Item.SapBalm => count == 1 ? "bálsamo de seiva" : "doses de bálsamo de seiva",
                Item.StandingStone => count == 1 ? "pedra de pé" : "pedras de pé",
                Item.Peat => count == 1 ? "turfa" : "turfas",
                Item.SwampFlower => count == 1 ? "flor-do-brejo" : "flores-do-brejo",
                Item.ToxicFungus => count == 1 ? "fungo tóxico" : "fungos tóxicos",
                Item.WitchWeed => count == 1 ? "erva-de-bruxa" : "ervas-de-bruxa",
                Item.ScaledHide => count == 1 ? "couro escamado" : "couros escamados",
                Item.HerbMask => count == 1 ? "máscara de ervas" : "máscaras de ervas",
                Item.ScaleVest => count == 1 ? "colete de escamas" : "coletes de escamas",
                Item.ContainmentMarker => count == 1 ? "marco de contenção" : "marcos de contenção",
                Item.Antidote => count == 1 ? "antídoto" : "doses de antídoto",
                Item.RepellentIncense => count == 1 ? "incenso repelente" : "doses de incenso repelente",
                Item.BladePoison => count == 1 ? "veneno de lâmina" : "doses de veneno de lâmina",
                Item.BloodTonic => count == 1 ? "tônico de sangue" : "doses de tônico de sangue",
                Item.SkyIronOre => count == 1 ? "minério de ferro-do-céu" : "minérios de ferro-do-céu",
                Item.SkyIronBar => count == 1 ? "barra de ferro-do-céu" : "barras de ferro-do-céu",
                Item.StarShard => count == 1 ? "estilhaço estelar" : "estilhaços estelares",
                Item.StarBlade => count == 1 ? "lâmina estelar" : "lâminas estelares",
                Item.Astrolabe => count == 1 ? "astrolábio" : "astrolábios",
                _ => PluralName(item, count),
            };
            return $"{count} {noun}";
        }

        static string PluralName(Item item, int count)
        {
            string name = Name(item).ToLowerInvariant();
            if (count == 1) return name;
            // "espadas de ferro", "arcos de caça": só o que vem antes do "de" vai para o plural.
            string rest = "";
            foreach (string of in new[] { " de ", " do ", " da " })
            {
                int at = name.IndexOf(of, System.StringComparison.Ordinal);
                if (at <= 0) continue;
                rest = name.Substring(at) + rest;
                name = name.Substring(0, at);
            }
            string[] words = name.Split(' '); // "vasos pintados"
            for (int i = 0; i < words.Length; i++) words[i] = PluralWord(words[i]);
            return string.Join(" ", words) + rest;
        }

        static string PluralWord(string name)
        {
            if (name.EndsWith("ão")) return name.Substring(0, name.Length - 2) + "ões";
            if (name.EndsWith("el")) return name.Substring(0, name.Length - 2) + "éis";
            if (name.EndsWith("ol")) return name.Substring(0, name.Length - 2) + "óis";
            if (name.EndsWith("il")) return name.Substring(0, name.Length - 2) + "is";
            if (name.EndsWith("l")) return name.Substring(0, name.Length - 1) + "is";
            if (name.EndsWith("m")) return name.Substring(0, name.Length - 1) + "ns";
            if (name.EndsWith("r") || name.EndsWith("z")) return name + "es";
            return name.EndsWith("s") ? name : name + "s";
        }

        /// <summary>O nome no plural, sem a quantidade ("barras de ferro"), para um cabeçalho de lista.</summary>
        public static string Plural(Item item)
        {
            string two = CountName(item, 2);
            if (two.StartsWith("2 ")) two = two.Substring(2);
            // O que se conta em unidades, porções ou potes fica com o nome do item ("Linho", "Mel").
            string name = Name(item).ToLowerInvariant();
            return string.CompareOrdinal(two, 0, name, 0, 3) == 0 ? two : name;
        }

        /// <summary>Colour of the crate or bundle that shows the item in the world and in the interface.</summary>
        public static UnityEngine.Color32 Color(Item item) => item switch
        {
            Item.Log => new UnityEngine.Color32(132, 94, 62, 255),
            Item.Stone => new UnityEngine.Color32(160, 160, 166, 255),
            Item.Grain => new UnityEngine.Color32(232, 196, 104, 255),
            Item.Flour => new UnityEngine.Color32(244, 236, 218, 255),
            Item.Bread => new UnityEngine.Color32(204, 140, 74, 255),
            Item.Berries => new UnityEngine.Color32(178, 74, 108, 255),
            Item.Apple => new UnityEngine.Color32(200, 67, 58, 255),
            Item.Orange => new UnityEngine.Color32(238, 148, 50, 255),
            Item.Coal => new UnityEngine.Color32(56, 54, 60, 255),
            Item.CopperOre => new UnityEngine.Color32(92, 166, 142, 255),
            Item.IronOre => new UnityEngine.Color32(176, 94, 70, 255),
            Item.GoldOre => new UnityEngine.Color32(236, 190, 66, 255),
            Item.Bed => new UnityEngine.Color32(196, 110, 96, 255),
            Item.Table or Item.Chair => new UnityEngine.Color32(170, 122, 80, 255),
            Item.Chest => new UnityEngine.Color32(150, 104, 66, 255),
            Item.Crate => new UnityEngine.Color32(200, 160, 104, 255),
            Item.Wheelbarrow => new UnityEngine.Color32(176, 128, 82, 255),
            Item.Stew => new UnityEngine.Color32(176, 104, 64, 255),
            Item.ApplePie => new UnityEngine.Color32(214, 158, 92, 255),
            Item.IronBar => new UnityEngine.Color32(150, 156, 166, 255),
            Item.CopperBar => new UnityEngine.Color32(196, 120, 82, 255),
            Item.WoodenSword => new UnityEngine.Color32(180, 125, 71, 255),
            Item.IronPickaxe or Item.IronAxe or Item.Sword => new UnityEngine.Color32(176, 184, 194, 255),
            Item.StoneBrick => new UnityEngine.Color32(150, 156, 163, 255),
            Item.Hammer or Item.Chisel => new UnityEngine.Color32(140, 145, 150, 255),
            Item.TinOre => new UnityEngine.Color32(168, 182, 170, 255),
            Item.SilverOre => new UnityEngine.Color32(214, 222, 232, 255),
            Item.BronzeBar => new UnityEngine.Color32(196, 146, 82, 255),
            Item.DarkStone => new UnityEngine.Color32(118, 118, 126, 255),
            Item.Sandstone => new UnityEngine.Color32(216, 184, 138, 255),
            Item.Mushroom => new UnityEngine.Color32(190, 120, 96, 255),
            Item.Lantern => new UnityEngine.Color32(230, 184, 103, 255),
            Item.Carrot => new UnityEngine.Color32(229, 138, 62, 255),
            Item.Turnip => new UnityEngine.Color32(239, 230, 214, 255),
            Item.Corn => new UnityEngine.Color32(240, 200, 80, 255),
            Item.Pumpkin => new UnityEngine.Color32(224, 138, 52, 255),
            Item.Flax => new UnityEngine.Color32(138, 166, 216, 255),
            Item.Dye => new UnityEngine.Color32(192, 70, 110, 255),
            Item.Sapling => new UnityEngine.Color32(117, 169, 91, 255),
            Item.FishingRod => new UnityEngine.Color32(172, 129, 82, 255),
            Item.Fish => new UnityEngine.Color32(141, 180, 200, 255),
            Item.RoastFish => new UnityEngine.Color32(201, 138, 78, 255),
            Item.Honey => new UnityEngine.Color32(230, 184, 103, 255),
            Item.Wax => new UnityEngine.Color32(240, 218, 156, 255),
            Item.Candle => new UnityEngine.Color32(250, 246, 238, 255),
            Item.Herbs => new UnityEngine.Color32(110, 140, 92, 255),
            Item.HerbalTea => new UnityEngine.Color32(160, 120, 70, 255),
            Item.Egg => new UnityEngine.Color32(245, 236, 218, 255),
            Item.Wool => new UnityEngine.Color32(239, 226, 204, 255),
            Item.Crook => new UnityEngine.Color32(143, 105, 66, 255),
            Item.Meat => new UnityEngine.Color32(184, 110, 94, 255),
            Item.Snare => new UnityEngine.Color32(138, 104, 72, 255),
            Item.Bow => new UnityEngine.Color32(143, 105, 66, 255),
            Item.Shield => new UnityEngine.Color32(120, 128, 150, 255),
            Item.Bandage => new UnityEngine.Color32(250, 246, 238, 255),
            Item.Helmet => new UnityEngine.Color32(180, 184, 189, 255),
            Item.Vest => new UnityEngine.Color32(201, 164, 126, 255),
            Item.Trophy => new UnityEngine.Color32(178, 72, 60, 255),
            Item.Compass => new UnityEngine.Color32(196, 146, 82, 255),
            Item.Clay => new UnityEngine.Color32(178, 112, 84, 255),
            Item.ClayBrick => new UnityEngine.Color32(198, 112, 82, 255),
            Item.Vase => new UnityEngine.Color32(206, 120, 88, 255),
            Item.Pot => new UnityEngine.Color32(170, 106, 80, 255),
            Item.Cloth => new UnityEngine.Color32(236, 224, 200, 255),
            Item.Spindle => new UnityEngine.Color32(196, 160, 112, 255),
            Item.Smoker => new UnityEngine.Color32(190, 130, 80, 255),
            Item.Chain => new UnityEngine.Color32(110, 112, 120, 255),
            Item.Workbench => new UnityEngine.Color32(156, 118, 78, 255),
            Item.Lute => new UnityEngine.Color32(166, 112, 64, 255),
            Item.Sling => new UnityEngine.Color32(150, 128, 92, 255),
            Item.Hide => new UnityEngine.Color32(170, 128, 90, 255),
            Item.Leather => new UnityEngine.Color32(128, 84, 52, 255),
            Item.TanningKnife => new UnityEngine.Color32(140, 132, 124, 255),
            Item.Crossbow => new UnityEngine.Color32(120, 92, 64, 255),
            Item.EngineerSquare => new UnityEngine.Color32(150, 150, 156, 255),
            Item.Smelter => new UnityEngine.Color32(150, 151, 156, 255),
            Item.Kiln => new UnityEngine.Color32(150, 151, 156, 255),
            Item.Anvil => new UnityEngine.Color32(150, 151, 156, 255),
            Item.Forge => new UnityEngine.Color32(150, 151, 156, 255),
            Item.Millstone => new UnityEngine.Color32(150, 151, 156, 255),
            Item.Oven => new UnityEngine.Color32(150, 151, 156, 255),
            Item.ClothBanner => new UnityEngine.Color32(203, 147, 85, 255),
            Item.Lamp => new UnityEngine.Color32(203, 147, 85, 255),
            Item.FlowerPot => new UnityEngine.Color32(150, 151, 156, 255),
            Item.Rug => new UnityEngine.Color32(203, 147, 85, 255),
            Item.MasonBench => new UnityEngine.Color32(203, 147, 85, 255),
            Item.Loom => new UnityEngine.Color32(203, 147, 85, 255),
            Item.LampPost => new UnityEngine.Color32(203, 147, 85, 255),
            Item.ApprenticeBench => new UnityEngine.Color32(203, 147, 85, 255),
            Item.TrainingDummy => new UnityEngine.Color32(203, 147, 85, 255),
            Item.MarketStall => new UnityEngine.Color32(203, 147, 85, 255),
            Item.Strongbox => new UnityEngine.Color32(203, 147, 85, 255),
            Item.Milk => new UnityEngine.Color32(250, 246, 238, 255),
            Item.Cheese => new UnityEngine.Color32(240, 200, 96, 255),
            Item.Plough => new UnityEngine.Color32(132, 94, 62, 255),
            Item.Crystal => new UnityEngine.Color32(150, 214, 230, 255),
            Item.GlowMushroom => new UnityEngine.Color32(96, 214, 196, 255),
            Item.CrawlerGland => new UnityEngine.Color32(150, 170, 92, 255),
            Item.BlindFish => new UnityEngine.Color32(206, 210, 214, 255),
            Item.StoneHeart => new UnityEngine.Color32(120, 116, 128, 255),
            Item.Relic => new UnityEngine.Color32(212, 176, 96, 255),
            Item.Tablet => new UnityEngine.Color32(150, 144, 132, 255),
            Item.CrystalLamp => new UnityEngine.Color32(150, 214, 230, 255),
            Item.Pedestal => new UnityEngine.Color32(160, 160, 166, 255),
            Item.CrystalLens => new UnityEngine.Color32(170, 226, 236, 255),
            Item.SilverBar => new UnityEngine.Color32(214, 222, 232, 255),
            Item.GoldBar => new UnityEngine.Color32(236, 190, 66, 255),
            Item.SilverBell => new UnityEngine.Color32(214, 222, 232, 255),
            Item.Jewel => new UnityEngine.Color32(240, 200, 80, 255),
            Item.Cart => new UnityEngine.Color32(150, 104, 64, 255),
            Item.Harness => new UnityEngine.Color32(122, 86, 56, 255),
            Item.Mortar => new UnityEngine.Color32(150, 146, 140, 255),
            Item.Flask => new UnityEngine.Color32(200, 220, 226, 255),
            Item.AlchemyBench => new UnityEngine.Color32(156, 118, 78, 255),
            Item.HealingPotion => new UnityEngine.Color32(214, 70, 70, 255),
            Item.FeverTonic => new UnityEngine.Color32(236, 160, 60, 255),
            Item.SightElixir => new UnityEngine.Color32(96, 214, 196, 255),
            Item.CrawlerOil => new UnityEngine.Color32(150, 170, 92, 255),
            Item.VigorTonic => new UnityEngine.Color32(240, 210, 70, 255),
            Item.StoneskinPotion => new UnityEngine.Color32(140, 136, 150, 255),
            Item.Fertilizer => new UnityEngine.Color32(120, 90, 60, 255),
            Item.MilitiaSpear => new UnityEngine.Color32(150, 112, 72, 255),
            Item.WeaponRack => new UnityEngine.Color32(140, 100, 64, 255),
            Item.MayorDesk => new UnityEngine.Color32(150, 104, 62, 255),
            Item.ThickPelt => new UnityEngine.Color32(214, 206, 190, 255),
            Item.FurCoat => new UnityEngine.Color32(176, 140, 104, 255),
            Item.Tent => new UnityEngine.Color32(214, 196, 160, 255),
            Item.Ice => new UnityEngine.Color32(196, 228, 242, 255),
            Item.GlacialCrystal => new UnityEngine.Color32(92, 150, 230, 255),
            Item.Snowflower => new UnityEngine.Color32(236, 240, 252, 255),
            Item.GiantBearPelt => new UnityEngine.Color32(232, 226, 214, 255),
            Item.IceBox => new UnityEngine.Color32(150, 104, 66, 255),
            Item.ColdChamber => new UnityEngine.Color32(150, 156, 163, 255),
            Item.WarmthElixir => new UnityEngine.Color32(236, 110, 60, 255),
            Item.FurRug => new UnityEngine.Color32(232, 226, 214, 255),
            Item.Obsidian => new UnityEngine.Color32(46, 38, 58, 255),
            Item.Sulfur => new UnityEngine.Color32(232, 210, 72, 255),
            Item.Ash => new UnityEngine.Color32(150, 146, 140, 255),
            Item.BlackIronOre => new UnityEngine.Color32(52, 56, 64, 255),
            Item.BlackSteelBar => new UnityEngine.Color32(70, 74, 86, 255),
            Item.IgneousCrystal => new UnityEngine.Color32(255, 140, 70, 255),
            Item.IgneousCore => new UnityEngine.Color32(255, 96, 40, 255),
            Item.SalamanderHide => new UnityEngine.Color32(196, 92, 52, 255),
            Item.DragonScale => new UnityEngine.Color32(150, 44, 40, 255),
            Item.SalamanderSuit => new UnityEngine.Color32(204, 104, 60, 255),
            Item.ScaleArmor => new UnityEngine.Color32(170, 54, 46, 255),
            Item.ObsidianArrow => new UnityEngine.Color32(70, 58, 90, 255),
            Item.FirePot => new UnityEngine.Color32(214, 110, 50, 255),
            Item.Catalyst => new UnityEngine.Color32(255, 120, 60, 255),
            Item.OfferingPost => new UnityEngine.Color32(140, 100, 64, 255),
            Item.IgneousAltar => new UnityEngine.Color32(60, 46, 70, 255),
            Item.DragonSkull => new UnityEngine.Color32(222, 212, 190, 255),
            Item.BlackPickaxe => new UnityEngine.Color32(70, 74, 86, 255),
            Item.BlackAxe => new UnityEngine.Color32(70, 74, 86, 255),
            Item.BlackSword => new UnityEngine.Color32(70, 74, 86, 255),
            Item.AncientLog => new UnityEngine.Color32(110, 82, 58, 255),
            Item.Sap => new UnityEngine.Color32(214, 170, 74, 255),
            Item.Moonflower => new UnityEngine.Color32(196, 212, 240, 255),
            Item.AncientSapling => new UnityEngine.Color32(92, 150, 96, 255),
            Item.WhiteAntler => new UnityEngine.Color32(236, 232, 222, 255),
            Item.DruidStaff => new UnityEngine.Color32(124, 96, 62, 255),
            Item.Longbow => new UnityEngine.Color32(150, 112, 70, 255),
            Item.MoonTea => new UnityEngine.Color32(170, 190, 230, 255),
            Item.SapBalm => new UnityEngine.Color32(220, 176, 84, 255),
            Item.StandingStone => new UnityEngine.Color32(132, 134, 140, 255),
            Item.Peat => new UnityEngine.Color32(70, 52, 38, 255),
            Item.Resin => new UnityEngine.Color32(196, 140, 60, 255),
            Item.SwampFlower => new UnityEngine.Color32(238, 214, 116, 255),
            Item.ToxicFungus => new UnityEngine.Color32(150, 196, 82, 255),
            Item.WitchWeed => new UnityEngine.Color32(146, 92, 170, 255),
            Item.Essence => new UnityEngine.Color32(110, 60, 140, 255),
            Item.ScaledHide => new UnityEngine.Color32(110, 130, 96, 255),
            Item.Silk => new UnityEngine.Color32(236, 236, 228, 255),
            Item.HerbMask => new UnityEngine.Color32(130, 160, 110, 255),
            Item.ScaleVest => new UnityEngine.Color32(96, 120, 88, 255),
            Item.ContainmentMarker => new UnityEngine.Color32(176, 172, 164, 255),
            Item.Antidote => new UnityEngine.Color32(200, 220, 120, 255),
            Item.RepellentIncense => new UnityEngine.Color32(190, 160, 120, 255),
            Item.BladePoison => new UnityEngine.Color32(120, 170, 70, 255),
            Item.BloodTonic => new UnityEngine.Color32(170, 50, 60, 255),
            Item.SkyIronOre => new UnityEngine.Color32(58, 62, 78, 255),
            Item.SkyIronBar => new UnityEngine.Color32(96, 104, 132, 255),
            Item.StarShard => new UnityEngine.Color32(196, 214, 255, 255),
            Item.StarBlade => new UnityEngine.Color32(170, 190, 236, 255),
            Item.Astrolabe => new UnityEngine.Color32(184, 152, 88, 255),
            Item.Axe or Item.Pickaxe or Item.Hoe or Item.Saw or Item.Ladle => new UnityEngine.Color32(120, 128, 140, 255),
            _ => Missing(item, new UnityEngine.Color32(255, 0, 255, 255), "cor"),
        };

        /// <summary>Price in coins at a neutral town.</summary>
        public static int Value(Item item) => item switch
        {
            Item.Log => 2,
            Item.Stone => 1,
            Item.Grain => 2,
            Item.Flour => 3,
            Item.Bread => 6,
            Item.Berries => 1,
            Item.Apple or Item.Orange => 2,
            Item.Coal => 3,
            Item.CopperOre => 5,
            Item.IronOre => 6,
            Item.GoldOre => 18,
            Item.Bed => 30,
            Item.Table => 20,
            Item.Chair => 12,
            Item.Chest => 22,
            Item.Crate => 9,
            Item.Wheelbarrow => 16,
            Item.Stew => 9,
            Item.ApplePie => 10,
            Item.IronBar => 14,
            Item.CopperBar => 12,
            Item.IronPickaxe or Item.IronAxe => 45,
            Item.Workbench => 20,
            Item.Sword => 60,
            Item.WoodenSword => 8,
            Item.StoneBrick => 3,
            Item.Hammer or Item.Chisel => 25,
            Item.TinOre => 5,
            Item.SilverOre => 12,
            Item.BronzeBar => 16,
            Item.DarkStone or Item.Sandstone => 1,
            Item.Mushroom => 1,
            Item.Lantern => 6,
            Item.Carrot or Item.Turnip or Item.Corn => 1,
            Item.Pumpkin => 3,
            Item.Flax or Item.Dye => 2,
            Item.Sapling => 2,
            Item.FishingRod => 20,
            Item.Fish => 2,
            Item.RoastFish => 5,
            Item.Honey => 6,
            Item.Wax => 3,
            Item.Candle => 4,
            Item.Herbs => 1,
            Item.HerbalTea => 3,
            Item.Egg => 1,
            Item.Wool => 3,
            Item.Crook => 20,
            Item.Meat => 3,
            Item.Snare => 18,
            Item.Bow => 25,
            Item.Shield => 40,
            Item.Bandage => 4,
            Item.Helmet => 45,
            Item.Vest => 15,
            Item.Trophy => 80,
            Item.Compass => 30,
            Item.Clay => 1,
            Item.ClayBrick => 2,
            Item.Vase => 14,
            Item.Pot => 6,
            Item.Cloth => 6,
            Item.Spindle => 20,
            Item.Smoker => 25,
            Item.Chain => 20,
            Item.Lute => 25,
            Item.Sling => 15,
            Item.Hide => 4,
            Item.Leather => 8,
            Item.TanningKnife => 18,
            Item.Crossbow => 40,
            Item.EngineerSquare => 30,
            Item.Smelter => 40,
            Item.Kiln => 28,
            Item.Anvil => 19,
            Item.Forge => 28,
            Item.Millstone => 28,
            Item.Oven => 25,
            Item.ClothBanner => 16,
            Item.Lamp => 13,
            Item.FlowerPot => 16,
            Item.Rug => 19,
            Item.MasonBench => 13,
            Item.Loom => 16,
            Item.LampPost => 13,
            Item.ApprenticeBench => 13,
            Item.TrainingDummy => 16,
            Item.MarketStall => 16,
            Item.Strongbox => 13,
            Item.Milk => 3,
            Item.Cheese => 10,
            Item.Plough => 30,
            Item.Crystal => 20,
            Item.GlowMushroom => 4,
            Item.CrawlerGland => 8,
            Item.BlindFish => 3,
            Item.StoneHeart => 40,
            Item.Relic => 120,
            Item.Tablet => 10,
            Item.CrystalLamp => 30,
            Item.Pedestal => 14,
            Item.CrystalLens => 50,
            Item.SilverBar => 26,
            Item.GoldBar => 38,
            Item.SilverBell => 120,
            Item.Jewel => 60,
            Item.Cart => 60,
            Item.Harness => 25,
            Item.Mortar => 15,
            Item.Flask => 2,
            Item.AlchemyBench => 70,
            // H4-2: a dose vale de 25 a 60 (a cotação do mercado parte daqui).
            Item.HealingPotion => 40,
            Item.FeverTonic => 35,
            Item.SightElixir => 45,
            Item.CrawlerOil => 30,
            Item.VigorTonic => 25,
            Item.StoneskinPotion => 60,
            Item.Fertilizer => 25,
            Item.MilitiaSpear => 12,
            Item.WeaponRack => 25,
            Item.MayorDesk => 60,
            // H4-3.
            Item.ThickPelt => 8,
            Item.FurCoat => 30,
            Item.Tent => 24,
            Item.Ice => 2,
            Item.GlacialCrystal => 24,
            Item.Snowflower => 4,
            Item.GiantBearPelt => 40,
            Item.IceBox => 12,
            Item.ColdChamber => 60,
            Item.WarmthElixir => 35,
            Item.FurRug => 60,
            // H4-6.
            Item.Obsidian => 8,
            Item.Sulfur => 4,
            Item.Ash => 1,
            Item.BlackIronOre => 14,
            Item.BlackSteelBar => 40,
            Item.IgneousCrystal => 60,
            Item.IgneousCore => 120,
            Item.SalamanderHide => 12,
            Item.DragonScale => 150,
            Item.SalamanderSuit => 45,
            Item.ScaleArmor => 400,
            Item.ObsidianArrow => 2,
            Item.FirePot => 20,
            Item.Catalyst => 300,
            Item.OfferingPost => 10,
            Item.IgneousAltar => 800,
            Item.DragonSkull => 1000,
            Item.BlackPickaxe => 90,
            Item.BlackAxe => 90,
            Item.BlackSword => 140,
            // H4-5: a galhada branca vale 100; a madeira ancestral é o melhor material do jogo.
            Item.AncientLog => 12,
            Item.Sap => 15,
            Item.Moonflower => 8,
            Item.AncientSapling => 60,
            Item.WhiteAntler => 100,
            Item.DruidStaff => 40,
            Item.Longbow => 45,
            Item.MoonTea => 30,
            Item.SapBalm => 55,
            Item.StandingStone => 20,
            Item.Peat => 2,
            Item.Resin => 6,
            Item.SwampFlower => 6,
            Item.ToxicFungus => 10,
            Item.WitchWeed => 12,
            Item.Essence => 15,
            Item.ScaledHide => 6,
            Item.Silk => 4,
            Item.HerbMask => 10,
            Item.ScaleVest => 30,
            Item.ContainmentMarker => 40,
            Item.Antidote => 25,
            Item.RepellentIncense => 15,
            Item.BladePoison => 20,
            Item.BloodTonic => 35,
            // H4-7: o estilhaço vende por 300 (WorldEventRules.ShardCoins).
            Item.SkyIronOre => 30,
            Item.SkyIronBar => 70,
            Item.StarShard => 300,
            Item.StarBlade => 260,
            Item.Astrolabe => 300,
            Item.Axe or Item.Pickaxe or Item.Hoe or Item.Saw or Item.Ladle => 25,
            _ => Missing(item, 1, "valor"),
        };

        /// <summary>How much of the food need one portion fills (0 for things you cannot eat).</summary>
        public static float FoodValue(Item item) => item switch
        {
            // A cooked dish comes in servings (Stonehearth's): each is a meal, not a feast.
            Item.Stew => 0.5f,
            Item.ApplePie => 0.5f,
            Item.Bread => 0.7f,
            Item.Apple or Item.Orange => 0.45f,
            Item.Berries => 0.35f,
            Item.Mushroom => 0.3f,
            Item.Pumpkin => 0.5f,
            Item.Carrot or Item.Corn => 0.4f,
            Item.Turnip => 0.35f,
            Item.Fish => 0.3f,
            Item.BlindFish => 0.3f,
            Item.RoastFish => 0.45f,
            Item.Honey => 0.55f,
            Item.Egg => 0.3f,
            Item.Meat => 0.4f,
            Item.Milk => 0.25f,
            Item.Cheese => 0.5f,
            _ => 0f,
        };

        /// <summary>Everything that can be eaten, best first (os crus por último).</summary>
        public static readonly Item[] Foods = { Item.Stew, Item.ApplePie, Item.Bread, Item.RoastFish, Item.Honey, Item.Pumpkin, Item.Apple, Item.Orange, Item.Carrot, Item.Corn, Item.Berries, Item.Turnip, Item.Egg, Item.Mushroom, Item.BlindFish, Item.Cheese, Item.Milk, Item.Meat, Item.Fish };

        /// <summary>Carne e peixe crus: só se comem quando não há outra comida (o cozinheiro faz melhor uso deles).</summary>
        public static bool IsRaw(Item item) => item == Item.Meat || item == Item.Fish;

        /// <summary>A cooked dish: eating one gives a small lift until bedtime (MealBuff) and a good thought.</summary>
        public static bool IsDish(Item item) => item == Item.Stew || item == Item.ApplePie;

        public static bool IsFood(Item item) => FoodValue(item) > 0f;

        /// <summary>Furniture carried as one piece (two fit in a wheelbarrow).</summary>
        public static bool IsFurniture(Item item) =>
            item == Item.Bed || item == Item.Table || item == Item.Chair || item == Item.Chest || item == Item.Crate || item == Item.Workbench ||
            item is >= Item.Strongbox and <= Item.Smelter || item == Item.CrystalLamp || item == Item.Pedestal || item == Item.SilverBell || item == Item.AlchemyBench || item == Item.WeaponRack || item == Item.MayorDesk
            || item == Item.Tent || item == Item.IceBox || item == Item.ColdChamber || item == Item.FurRug
            || item == Item.OfferingPost || item == Item.IgneousAltar || item == Item.DragonSkull
            || item == Item.StandingStone || item == Item.ContainmentMarker
            || item == Item.Astrolabe; // H4-7

        /// <summary>Ore dug out of the rock, as it comes from the mine.</summary>
        public static readonly Item[] Ores = { Item.Coal, Item.CopperOre, Item.IronOre, Item.GoldOre, Item.TinOre, Item.SilverOre };

        public static bool IsOre(Item item) => (item >= Item.Coal && item <= Item.GoldOre) || item == Item.TinOre || item == Item.SilverOre;

        /// <summary>What digging out one ore block gives.</summary>
        public static Item OreOf(ushort block) => block switch
        {
            BlockIds.Tin => Item.TinOre,
            BlockIds.Silver => Item.SilverOre,
            _ => (Item)((int)Item.Coal + (block - BlockIds.Coal)),
        };

        /// <summary>Most of one item a villager carries in one trip.</summary>
        public static int CarryLimit(Item item) => item switch
        {
            Item.Log or Item.Stone or Item.DarkStone or Item.Sandstone or Item.Clay or Item.ClayBrick => 5,
            Item.Coal or Item.CopperOre or Item.IronOre or Item.GoldOre or Item.TinOre or Item.SilverOre => 5,
            Item.BronzeBar => 4,
            Item.Bed or Item.Table or Item.Chair or Item.Chest or Item.Crate or Item.Wheelbarrow or Item.Workbench => 1,
            >= Item.Strongbox and <= Item.Smelter => 1,
            Item.Axe or Item.Pickaxe or Item.Hoe or Item.Saw or Item.Ladle or Item.FishingRod or Item.Crook or Item.Snare => 1,
            Item.Bow or Item.Shield or Item.Helmet or Item.Vest or Item.Trophy or Item.Compass => 1,
            Item.Spindle or Item.Vase or Item.Smoker or Item.Lute or Item.Sling or Item.TanningKnife or Item.Crossbow or Item.EngineerSquare => 1,
            Item.Hide or Item.Leather => 4,
            Item.Chain => 2,
            Item.IronPickaxe or Item.IronAxe or Item.Sword or Item.WoodenSword or Item.Hammer or Item.Chisel => 1,
            Item.IronBar or Item.CopperBar => 4,
            Item.Lantern => 2,
            Item.Plough => 1,
            Item.CrystalLamp or Item.Pedestal or Item.SilverBell or Item.Relic or Item.Tablet or Item.StoneHeart or Item.CrystalLens => 1,
            Item.SilverBar or Item.GoldBar => 4,
            Item.Cart or Item.Harness or Item.Mortar or Item.AlchemyBench => 1,
            Item.MilitiaSpear or Item.WeaponRack or Item.MayorDesk => 1,
            Item.FurCoat or Item.Tent or Item.IceBox or Item.ColdChamber or Item.FurRug or Item.GiantBearPelt => 1,
            Item.ThickPelt => 4,
            Item.Ice or Item.GlacialCrystal => 5,
            // H4-6.
            Item.Obsidian => 5,
            Item.Sulfur => 5,
            Item.Ash => 5,
            Item.BlackIronOre => 5,
            Item.BlackSteelBar => 4,
            Item.IgneousCrystal => 1,
            Item.IgneousCore => 1,
            Item.SalamanderHide => 4,
            Item.DragonScale => 4,
            Item.SalamanderSuit => 1,
            Item.ScaleArmor => 1,
            Item.ObsidianArrow => 20,
            Item.FirePot => 2,
            Item.Catalyst => 1,
            Item.OfferingPost => 1,
            Item.IgneousAltar => 1,
            Item.DragonSkull => 1,
            Item.BlackPickaxe => 1,
            Item.BlackAxe => 1,
            Item.BlackSword => 1,
            Item.AncientLog => 5,
            Item.DruidStaff or Item.Longbow or Item.StandingStone or Item.AncientSapling or Item.WhiteAntler => 1,
            Item.ContainmentMarker or Item.ScaleVest => 1,
            // H4-7.
            Item.SkyIronOre => 5,
            Item.SkyIronBar => 4,
            Item.StarShard or Item.StarBlade or Item.Astrolabe => 1,
            _ => 10,
        };
    }

    /// <summary>Game time for colony work (construction, machines). Tests set FixedDeltaTime to run
    /// deterministic steps. TimeScale é a ÚNICA fonte da velocidade do jogo (GameSpeed a escreve): o
    /// relógio do Unity e o do ECS são derivados dela por GameSpeedSystem e já chegam multiplicados.</summary>
    public struct ColonyClock : IComponentData
    {
        public float FixedDeltaTime;
        public float TimeScale;
        public float CalendarRate;
        public float EffectiveCalendarRate => CalendarRate > 0f ? CalendarRate : 1f;

        /// <summary>O tempo de jogo deste quadro. O do quadro (SystemAPI.Time.DeltaTime) já vem na velocidade
        /// do jogo: nunca se multiplica por TimeScale outra vez. O passo fixo dos testes, sim, é multiplicado.</summary>
        public float DeltaTime(float frameDeltaTime) =>
            FixedDeltaTime > 0f ? FixedDeltaTime * TimeScale : TimeScale > 0f ? frameDeltaTime : 0f;
    }

    public static class Colony
    {
        /// <summary>The colony entity (clock, and the village's settlement and stock), created on first use.</summary>
        public static Entity Ensure(EntityManager em)
        {
            // By the clock: every settlement has a stock (BASE-3), only the colony has a clock.
            using var query = em.CreateEntityQuery(typeof(ColonyClock));
            if (!query.IsEmpty)
                return query.GetSingletonEntity();
            Entity entity = em.CreateEntity(typeof(ColonyStock), typeof(ColonyClock), typeof(Hearth.Village.WorldTime),
                typeof(Hearth.Village.Treasury), typeof(Hearth.Village.HarvestOrder), typeof(Hearth.Village.ColonyMessage), typeof(Hearth.Village.ColonyUnlocks), typeof(Hearth.Village.BalloonCue),
                typeof(Hearth.Village.Settlement), typeof(Hearth.Village.Piece));
            em.SetName(entity, "Colony");
            em.SetComponentData(entity, new ColonyClock { TimeScale = 1f });
            em.SetComponentData(entity, Hearth.Village.WorldTime.StartOfGame);
            em.SetComponentData(entity, new Hearth.Village.Settlement
            {
                Kind = Hearth.Village.SettlementKind.Village, Radius = Hearth.Village.SettlementRules.VillageRadius,
            });
            Hearth.Village.Pieces.Orcs(em); // o guardião do saque nasce com a colônia (ver Pieces: nada estrutural nos eventos)
            return entity;
        }

        /// <summary>The village's stock (each settlement has its own: <see cref="Hearth.Village.Settlements.Stock"/>).</summary>
        public static ColonyStock Stock(EntityManager em) => em.GetComponentData<ColonyStock>(Ensure(em));

        public static void SetStock(EntityManager em, ColonyStock stock) => em.SetComponentData(Ensure(em), stock);

        public static void AddToStock(EntityManager em, Item item, int amount)
        {
            ColonyStock stock = Stock(em);
            stock.Add(item, amount);
            SetStock(em, stock);
        }

        public static void SetClock(EntityManager em, ColonyClock clock) => em.SetComponentData(Ensure(em), clock);

        /// <summary>The item one voxel of a building block costs; false for blocks that cost nothing.</summary>
        public static bool CostOf(ushort block, out Item item)
        {
            switch (block)
            {
                case BlockIds.Planks:
                case BlockIds.RoofTiles: // wooden shingles
                case BlockIds.DarkWood:
                case BlockIds.Ladder:
                case BlockIds.BridgeDeck:
                case BlockIds.BridgePile:
                case BlockIds.Boardwalk: // H4-4: o passadiço (e 1 resina a cada 3 blocos, cobrada à parte)
                    item = Item.Log;
                    return true;
                case BlockIds.StoneBrick:
                case BlockIds.Stone:
                case BlockIds.Road:
                    item = Item.Stone;
                    return true;
                case BlockIds.StoneBrickDark:
                case BlockIds.StoneDark:
                    item = Item.DarkStone;
                    return true;
                case BlockIds.SandstoneBrick:
                case BlockIds.Sandstone:
                case BlockIds.SandstoneDark:
                    item = Item.Sandstone;
                    return true;
                case BlockIds.ClayBrick:
                    item = Item.ClayBrick;
                    return true;
                case BlockIds.Thatch:
                    item = Item.Grain;
                    return true;
                case BlockIds.Plaster:
                    item = Item.Clay;
                    return true;
                case BlockIds.Obsidian: // H4-6: a obsidiana é bloco de construção
                    item = Item.Obsidian;
                    return true;
                case BlockIds.AncientPlanks: // H4-5
                    item = Item.AncientLog;
                    return true;
                default:
                    item = default;
                    return false;
            }
        }

        /// <summary>O segundo material de um bloco: o passadiço (H4-4) leva também resina, na mesma conta da tora.</summary>
        public static bool AlsoCosts(ushort block, out Item item)
        {
            item = block == BlockIds.Boardwalk ? Item.Resin : default;
            return block == BlockIds.Boardwalk;
        }

        /// <summary>Quantas unidades de cada material tantos blocos de cada tipo levam.</summary>
        public static void Materials(System.Collections.Generic.Dictionary<ushort, int> blocks, System.Collections.Generic.Dictionary<Item, int> into)
        {
            // Os que assentam o mesmo tanto por unidade dividem a unidade (uma tora faz tábua e telhado).
            var parts = new System.Collections.Generic.Dictionary<(Item, int), int>();
            foreach (var pair in blocks)
            {
                if (!CostOf(pair.Key, out Item item)) continue;
                int per = BlocksPerUnit(pair.Key);
                parts[(item, per)] = (parts.TryGetValue((item, per), out int n) ? n : 0) + pair.Value;
                if (AlsoCosts(pair.Key, out Item also)) parts[(also, per)] = (parts.TryGetValue((also, per), out int m) ? m : 0) + pair.Value;
            }
            foreach (var pair in parts)
                into[pair.Key.Item1] = (into.TryGetValue(pair.Key.Item1, out int n) ? n : 0) + (pair.Value + pair.Key.Item2 - 1) / pair.Key.Item2;
        }

        /// <summary>Blocos que uma unidade do material assenta: 24 em geral (BuildCredit); a ponte
        /// (H2-2) custa 1 tora a cada 2 blocos de tabuleiro e 1 por estaca (uma estaca tem até
        /// CartRules.PileBlocks blocos).</summary>
        public static int BlocksPerUnit(ushort block) => block switch
        {
            BlockIds.BridgeDeck => Hearth.Voxels.Construction.BridgeCost.DeckPerLog,
            BlockIds.BridgePile => Hearth.Voxels.Construction.BridgeCost.PileBlocks,
            BlockIds.Boardwalk => Hearth.Voxels.Construction.BridgeCost.BoardwalkPerUnit,
            _ => BuildCredit.BlocksPerResource,
        };
    }

    /// <summary>O custo da ponte (H2-2), aqui porque a obra é que o cobra.</summary>
    public static class BridgeCost
    {
        public const int DeckPerLog = 2;
        /// <summary>Blocos de estaca que uma tora faz (uma estaca do tabuleiro até o fundo).</summary>
        public const int PileBlocks = 4;
        /// <summary>H4-4: o passadiço gasta 1 tora e 1 resina a cada tantos blocos.</summary>
        public const int BoardwalkPerUnit = 3;
    }
}
