using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Construction
{
    /// <summary>
    /// Everything a villager can carry, store, craft or trade. Saved as its number: a new item
    /// goes at the end (and becomes <see cref="ItemCatalog.Last"/>), with its own sheet
    /// (StreamingAssets/Fichas/itens); without one, no sheet loads and the check says which is missing.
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

    /// <summary>Names, colours and values of items, from their sheets (<see cref="ItemSheets"/>).</summary>
    public static class ItemCatalog
    {
        /// <summary>The last item of the enum: move it when an item is added at the end.</summary>
        public const Item Last = Item.Astrolabe;
        public const int Count = (int)Last + 1;
        // Slot 1 is reserved for planks in legacy saves.
        // A numeração é contígua de 0 a Last (as frentes H4-3, H4-6 e H4-5 juntas: 134 a 174).
        public static bool IsDefined(Item item) => (int)item < Count && (int)item != 1;

        // O que cada item é está na ficha dele (StreamingAssets/Fichas/itens).

        /// <summary>A ficha de um item; o número que não é item nenhum é dito (os testes falham), nunca calado.</summary>
        static ref readonly ItemSheet Sheet(Item item)
        {
            ref readonly ItemSheet s = ref ItemSheets.Of(item);
            if (s.Name == null) { UnityEngine.Debug.LogError($"ItemCatalog: item {item} ({(int)item}) não tem ficha."); return ref ItemSheets.Missing; }
            return ref s;
        }

        public static string Name(Item item) => Sheet(item).Name;

        /// <summary>A quantity followed by a naturally inflected item name, for player-facing text.</summary>
        public static string CountName(Item item, int count) => count == 1 ? "1 " + Sheet(item).One : count + " " + Sheet(item).Many;

        /// <summary>O nome no plural, sem a quantidade ("barras de ferro"), para um cabeçalho de lista.</summary>
        public static string Plural(Item item)
        {
            string two = Sheet(item).Many;
            // O que se conta em unidades, porções ou potes fica com o nome do item ("Linho", "Mel").
            string name = Name(item).ToLowerInvariant();
            return string.CompareOrdinal(two, 0, name, 0, 3) == 0 ? two : name;
        }

        /// <summary>Colour of the crate or bundle that shows the item in the world and in the interface.</summary>
        public static UnityEngine.Color32 Color(Item item) => Sheet(item).Color;

        /// <summary>What one is worth, in coins.</summary>
        public static int Value(Item item) => Sheet(item).Value;

        /// <summary>How much of the food need one portion fills (0 for things you cannot eat).</summary>
        public static float FoodValue(Item item) => ItemSheets.Of(item).Food;

        /// <summary>Everything that can be eaten, best first (os crus por último).</summary>
        public static Item[] Foods => ItemSheets.Foods;

        /// <summary>Carne e peixe crus: só se comem quando não há outra comida (o cozinheiro faz melhor uso deles).</summary>
        public static bool IsRaw(Item item) => ItemSheets.Of(item).Raw;

        /// <summary>A cooked dish: eating one gives a small lift until bedtime (MealBuff) and a good thought.</summary>
        public static bool IsDish(Item item) => ItemSheets.Of(item).Dish != Hearth.Village.BuffKind.None;

        public static bool IsFood(Item item) => FoodValue(item) > 0f;

        /// <summary>Furniture carried as one piece (two fit in a wheelbarrow).</summary>
        public static bool IsFurniture(Item item) => ItemSheets.Of(item).Furniture;

        /// <summary>Ore dug out of the rock, as it comes from the mine.</summary>
        public static Item[] Ores => ItemSheets.Ores;

        public static bool IsOre(Item item) => ItemSheets.Of(item).Ore;

        /// <summary>What digging out one ore block gives.</summary>
        public static Item OreOf(ushort block) => block switch
        {
            BlockIds.Tin => Item.TinOre,
            BlockIds.Silver => Item.SilverOre,
            _ => (Item)((int)Item.Coal + (block - BlockIds.Coal)),
        };

        /// <summary>Most of one item a villager carries in one trip.</summary>
        public static int CarryLimit(Item item) => ItemSheets.Of(item).Carry;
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
