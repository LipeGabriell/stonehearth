using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Professions. Each specialised one is taken up with its tool. Values are saved.</summary>
    public enum Profession : byte
    {
        Worker = 0,
        Farmer = 1,
        Carpenter = 2,
        Cook = 3,
        /// <summary>Works iron and copper at the smelter, the forge and the anvil.</summary>
        Smith = 4,
        /// <summary>Cuts stone into bricks at the mason's bench and, once experienced, fires clay at the kiln.</summary>
        Mason = 5,
        /// <summary>Fishes at the water's edge with a rod.</summary>
        Fisher = 6,
        /// <summary>Tends the pastures: shears, feeds and sees to the surplus.</summary>
        Shepherd = 7,
        /// <summary>Hunts and sets snares in the wild.</summary>
        Trapper = 8,
        /// <summary>Defends the village with a sword.</summary>
        Guard = 9,
        /// <summary>Defends from a distance with a bow; an expert trades up to a crossbow.</summary>
        Archer = 10,
        /// <summary>Holds the line with a shield: hard to knock down.</summary>
        Knight = 11,
        /// <summary>Gets the knocked-down back on their feet and tends the hurt.</summary>
        Healer = 12,
        /// <summary>Goes on journeys and brings back what is out there.</summary>
        Cartographer = 13,
        /// <summary>Weaves flax and wool into cloth at the loom.</summary>
        Weaver = 14,
        /// <summary>Plays the lute where the villagers gather.</summary>
        Bard = 15,
        // H2-6: o Fundeiro (16) deixou de ser ofício: a funda é arma de milícia (MilitiaRules).
        /// <summary>Tans the trapper's hides into leather.</summary>
        Tanner = 16,
        /// <summary>H2-6: o Engenheiro monta, conserta e desmonta as máquinas de cerco, faz a carroça
        /// e ensina quem as opera (EngineerRules).</summary>
        Engineer = 17,
        /// <summary>H4-2: faz poções na bancada de alquimia (só depois da tábua do alambique).</summary>
        Alchemist = 18,
        /// <summary>H4-6: o Mago de Fogo, feito pelo rito no altar ígneo; não se escolhe na ficha nem se tira.</summary>
        FireMage = 19,
        /// <summary>H4-5: o Druida, feito pela floresta ancestral no rito (não se escolhe na ficha e não se tira).</summary>
        Druid = 20,
    }

    public static class Professions
    {
        public const int Count = 21;
        /// <summary>O Mago de Fogo (H4-6) só sai do rito: não se escolhe na ficha.</summary>
        public static bool Selectable(Profession p) => p != Profession.FireMage;

        public static bool Fights(Profession p) => p == Profession.Guard || p == Profession.Archer || p == Profession.Knight;

        /// <summary>The better weapon a fighter trades up to when one is in stock: the guard's iron
        /// sword, the expert archer's crossbow. Held in Villager.IronSword.</summary>
        public static bool BetterWeapon(Profession p, int experience, out Item weapon)
        {
            weapon = p == Profession.Guard ? Item.Sword : Item.Crossbow;
            return p == Profession.Guard || (p == Profession.Archer && Level(experience) >= TradeLevels.SeniorLevel);
        }


        public static string Name(Profession p) => p switch
        {
            Profession.Farmer => "Fazendeiro",
            Profession.Carpenter => "Carpinteiro",
            Profession.Cook => "Cozinheiro",
            Profession.Smith => "Ferreiro",
            Profession.Mason => "Artesão de pedra",
            Profession.Fisher => "Pescador",
            Profession.Shepherd => "Pastor",
            Profession.Trapper => "Caçador",
            Profession.Guard => "Guarda",
            Profession.Archer => "Arqueiro",
            Profession.Knight => "Cavaleiro",
            Profession.Healer => "Curandeiro",
            Profession.Cartographer => "Cartógrafo",
            Profession.Weaver => "Tecelão",
            Profession.Bard => "Bardo",
            Profession.Tanner => "Curtidor",
            Profession.Engineer => "Engenheiro",
            Profession.Alchemist => "Alquimista",
            Profession.FireMage => "Mago de Fogo",
            Profession.Druid => "Druida",
            _ => "Trabalhador",
        };

        /// <summary>O ofício no plural e em minúsculas, para contar gente ("2 ferreiros").</summary>
        public static string Plural(Profession p) => p switch
        {
            Profession.Mason => "artesãos de pedra",
            Profession.Weaver => "tecelões",
            Profession.FireMage => "magos de fogo",
            Profession.Fisher => "pescadores",
            Profession.Shepherd => "pastores",
            Profession.Trapper => "caçadores",
            Profession.Tanner => "curtidores",
            Profession.Worker => "trabalhadores",
            _ => Name(p).ToLowerInvariant() + "s",
        };

        /// <summary>
        /// The trade tree, as Stonehearth's (the Ascendancy's): the worker at the root (anyone
        /// chops, mines, builds and hauls); carpenter, mason, farmer, trapper, footman (guard),
        /// herbalist (healer), weaver and blacksmith straight from it; the cook from an experienced
        /// farmer, the shepherd from an experienced trapper, the archer from an experienced guard,
        /// the knight from an expert guard and the potter from an expert mason. Ours that
        /// Stonehearth lacks hang where they fit: the fisher from the worker, the cartographer from
        /// the trapper, the beekeeper from the farmer, and the bard from the worker. Some
        /// trades have a second way in (AltParent): the cook from the fisher as well as the farmer.
        /// One the villager already worked in is open again.
        /// </summary>
        public static Profession Parent(Profession p) => p switch
        {
            Profession.Cook => Profession.Farmer,
            Profession.Shepherd => Profession.Trapper,
            Profession.Cartographer => Profession.Trapper,
            Profession.Tanner => Profession.Trapper,
            Profession.Engineer => Profession.Carpenter,
            Profession.Archer => Profession.Guard,
            Profession.Knight => Profession.Guard,
            _ => Profession.Worker,
        };

        /// <summary>A second trade that also leads to this one (at the same level as Parent); false for none.</summary>
        public static bool AltParent(Profession p, out Profession alt)
        {
            alt = p switch
            {
                Profession.Cook => Profession.Fisher,
                _ => Profession.Worker,
            };
            return alt != Profession.Worker;
        }

        /// <summary>O nível (TradeLevels) que o ofício de cima pede antes; 0 para nenhum.</summary>
        public static int ParentLevel(Profession p) => p switch
        {
            Profession.Knight => TradeLevels.KnightLevel,
            _ => Parent(p) == Profession.Worker ? 0 : TradeLevels.PromotionLevel,
        };

        /// <summary>The experience a villager has in a trade, the current one or one kept from before.</summary>
        public static int ExperienceIn(Profession p, in Villager v, in TradeExperience kept) =>
            v.Profession == p ? v.Experience : kept.Get(p);

        /// <summary>
        /// The trades on the way from the worker to this one, both included. Where two trades lead
        /// to the same one, the way goes through the one this villager is further along in.
        /// </summary>
        public static List<Profession> PathTo(Profession p, in Villager v, in TradeExperience kept)
        {
            var path = new List<Profession> { p };
            while (p != Profession.Worker)
            {
                Profession parent = Parent(p);
                if (AltParent(p, out Profession alt) && v.Profession != parent
                    && (v.Profession == alt || ExperienceIn(alt, v, kept) > ExperienceIn(parent, v, kept)))
                    parent = alt;
                path.Add(parent);
                p = parent;
            }
            path.Reverse();
            return path;
        }

        /// <summary>Why a villager cannot take up a trade now (null when they can).</summary>
        public static string Requirement(Profession p, in Villager v, in TradeExperience kept)
        {
            // H4-5: o Druida sai do rito no círculo de pedras, nunca da ficha.
            if (p == Profession.Druid) return v.Profession == Profession.Druid ? null : $"só o espírito da floresta faz um Druida (Favor {ForestRules.DruidFrom} e o rito)";
            if (ExperienceIn(p, v, kept) > 0) return null; // done it before: they can go back to it
            int level = ParentLevel(p);
            if (level > 0)
            {
                Profession parent = Parent(p);
                bool hasAlt = AltParent(p, out Profession alt);
                if (Level(ExperienceIn(parent, v, kept)) < level && (!hasAlt || Level(ExperienceIn(alt, v, kept)) < level))
                {
                    string who = hasAlt ? $"{Name(parent).ToLowerInvariant()} ou {Name(alt).ToLowerInvariant()}" : Name(parent).ToLowerInvariant();
                    return $"precisa ser {who} {TradeLevels.Name(level)} antes";
                }
            }
            return null;
        }

        /// <summary>The iron tool for a shared job, independent of the villager's profession.</summary>
        public static bool IronTool(WorkKind work, out Item tool)
        {
            tool = work switch
            {
                WorkKind.Mine => Item.IronPickaxe,
                WorkKind.Chop => Item.IronAxe,
                _ => default,
            };
            return work is WorkKind.Mine or WorkKind.Chop;
        }

        /// <summary>H4-6: a ferramenta de aço negro do mesmo trabalho (VolcanoRecipes.BlackToolSpeed).</summary>
        public static Item BlackTool(WorkKind work) => work == WorkKind.Mine ? Item.BlackPickaxe : Item.BlackAxe;

        /// <summary>O machado e a picareta comuns: ninguém precisa deles para cortar ou minerar, mas quem os tem trabalha mais rápido.</summary>
        public static Item CommonTool(WorkKind work) => work == WorkKind.Mine ? Item.Pickaxe : Item.Axe;

        public const float CommonToolSpeed = 1.15f;

        /// <summary>Quanto esta ferramenta acelera a mineração ou o corte (antes da qualidade); 1 no que não é picareta nem machado.</summary>
        public static float ToolSpeed(Item tool) => tool switch
        {
            Item.Pickaxe or Item.Axe => CommonToolSpeed,
            Item.IronPickaxe or Item.IronAxe => IronToolSpeed,
            Item.BlackPickaxe or Item.BlackAxe => VolcanoRecipes.BlackToolSpeed,
            _ => 1f,
        };

        /// <summary>How much faster an iron tool works.</summary>
        public const float IronToolSpeed = 1.3f;

        /// <summary>The tool that makes a villager this profession; false for Worker.</summary>
        public static bool Tool(Profession p, out Item tool)
        {
            tool = p switch
            {
                Profession.Farmer => Item.Hoe,
                Profession.Carpenter => Item.Saw,
                Profession.Cook => Item.Ladle,
                Profession.Smith => Item.Hammer,
                Profession.Mason => Item.Chisel,
                Profession.Fisher => Item.FishingRod,
                Profession.Shepherd => Item.Crook,
                Profession.Trapper => Item.Snare,
                Profession.Guard => Item.WoodenSword,
                Profession.Archer => Item.Bow,
                Profession.Knight => Item.Shield,
                Profession.Healer => Item.Bandage,
                Profession.Cartographer => Item.Compass,
                Profession.Weaver => Item.Spindle,
                Profession.Bard => Item.Lute,
                Profession.Tanner => Item.TanningKnife,
                Profession.Engineer => Item.EngineerSquare,
                Profession.Alchemist => Item.Mortar,
                Profession.Druid => Item.DruidStaff,
                _ => default,
            };
            return p != Profession.Worker && p != Profession.Druid && Selectable(p);
        }

        public static UnityEngine.Color32 Shirt(Profession p) => p switch
        {
            Profession.Farmer => new UnityEngine.Color32(120, 152, 84, 255),
            Profession.Carpenter => new UnityEngine.Color32(190, 140, 70, 255),
            Profession.Cook => new UnityEngine.Color32(236, 228, 210, 255),
            Profession.Smith => new UnityEngine.Color32(96, 86, 82, 255),
            Profession.Mason => new UnityEngine.Color32(150, 156, 163, 255),
            Profession.Fisher => new UnityEngine.Color32(92, 134, 160, 255),
            Profession.Shepherd => new UnityEngine.Color32(160, 132, 96, 255),
            Profession.Trapper => new UnityEngine.Color32(108, 126, 84, 255),
            Profession.Guard => new UnityEngine.Color32(150, 64, 56, 255),
            Profession.Archer => new UnityEngine.Color32(86, 112, 70, 255),
            Profession.Knight => new UnityEngine.Color32(120, 128, 150, 255),
            Profession.Healer => new UnityEngine.Color32(236, 230, 214, 255),
            Profession.Cartographer => new UnityEngine.Color32(128, 104, 150, 255),
            Profession.Weaver => new UnityEngine.Color32(150, 120, 170, 255),
            Profession.Bard => new UnityEngine.Color32(176, 72, 108, 255),
            Profession.Tanner => new UnityEngine.Color32(122, 86, 56, 255),
            Profession.Engineer => new UnityEngine.Color32(112, 100, 90, 255),
            Profession.Alchemist => new UnityEngine.Color32(92, 120, 150, 255),
            Profession.FireMage => new UnityEngine.Color32(176, 64, 40, 255),
            Profession.Druid => new UnityEngine.Color32(84, 120, 80, 255),
            _ => new UnityEngine.Color32(176, 150, 112, 255),
        };

        /// <summary>O nível no ofício (0 Aprendiz a 4 Mestre, TradeLevels) pela experiência acumulada.</summary>
        public static int Level(int experience) => TradeLevels.Of(experience);

        public static string LevelName(int experience) => TradeLevels.Name(TradeLevels.Of(experience));
    }

    public enum Season : byte { Spring, Summer, Autumn, Winter }

    /// <summary>Crops and the seasons: nothing grows or is sown in winter.</summary>
    public static class Seasons
    {
        public static float Growth(Season s) => s switch
        {
            Season.Winter => 0f,
            Season.Autumn => 0.8f,
            _ => 1f,
        };

        public static bool CanSow(Season s) => s != Season.Winter;

        /// <summary>How long a dry spell lasts, in hours (spring is the wettest).</summary>
        public static float2 DryHours(Season s) => s switch
        {
            Season.Spring => new float2(8f, 24f),
            Season.Summer => new float2(18f, 42f),
            Season.Autumn => new float2(12f, 30f),
            _ => new float2(14f, 36f),
        };
    }

    /// <summary>Game clock: day number and hour. Created with the colony.</summary>
    public struct WorldTime : IComponentData
    {
        /// <summary>Real game seconds in one day at 1x speed: 24 minutes, an hour of the clock a minute.
        /// Needs, growing, raids and deadlines count in days; work and walking in seconds, so a
        /// longer day gets more done.</summary>
        public const float DayLength = 1440f;
        public const float DefaultCalendarRate = 2f;
        public const float NightStarts = 21f;
        public const float NightEnds = 6f;

        public double Seconds;

        public int Day => (int)(Seconds / DayLength) + 1;
        public float Hour => (float)(Seconds % DayLength / DayLength * 24.0);
        /// <summary>Night by the season: long winter nights, short summer ones (spring: 21 h to 6 h).</summary>
        public bool IsNight => Hour >= NightStartsIn(Season) || Hour < NightEndsIn(Season);

        /// <summary>Days in each season: the year is four of them.</summary>
        public const int DaysPerSeason = 6;
        public Season Season => (Season)((Day - 1) / DaysPerSeason % 4);
        public int DayOfSeason => (Day - 1) % DaysPerSeason + 1;

        public static float NightStartsIn(Season s) => s switch
        {
            Season.Summer => 22f,
            Season.Autumn => 20f,
            Season.Winter => 19f,
            _ => NightStarts,
        };

        public static float NightEndsIn(Season s) => s switch
        {
            Season.Summer => 5f,
            Season.Autumn => 6.5f,
            Season.Winter => 7f,
            _ => NightEnds,
        };

        public static string SeasonName(Season s) => s switch
        {
            Season.Summer => "Verão",
            Season.Autumn => "Outono",
            Season.Winter => "Inverno",
            _ => "Primavera",
        };

        public static WorldTime StartOfGame => new WorldTime { Seconds = DayLength * 8.0 / 24.0 }; // day 1, 8:00

        public override string ToString()
        {
            float h = Hour;
            int hh = (int)h;
            int mm = (int)((h - hh) * 60f) / 10 * 10;
            return $"Dia {Day}, {hh:00}:{mm:00}";
        }
    }

    /// <summary>A stockpile zone on the ground. Each voxel of it holds one stack (a slot).</summary>
    public struct Stockpile : IComponentData
    {
        public const int SlotCapacity = 20;
        /// <summary>Lowest corner; y is the level villagers stand on (the voxel above the ground).</summary>
        public int3 Min;
        public int2 Size;
        /// <summary>Items it takes, one bit per item number; 0 takes everything.</summary>
        public ulong Allowed;
        /// <summary>1 (lowest) to 5 (highest); 0 is the default, 3. Haulers move items from lower to
        /// higher piles that take them.</summary>
        public byte Priority;

        public const int DefaultPriority = 3;

        /// <summary>Most of one item a slot holds; 0 is an open cell's SlotCapacity (a chest holds less).</summary>
        public int SlotLimit;
        /// <summary>The chest or crate this storage is (Null for an open stockpile zone): items
        /// are put in and taken out from beside it.</summary>
        public Entity Container;
        /// <summary>Kept out of the weather and the mice (chests): food lasts longer there.</summary>
        public bool Protected;

        public int PerSlot => SlotLimit > 0 ? SlotLimit : SlotCapacity;

        public int Rank => Priority == 0 ? DefaultPriority : Priority;

        /// <summary>Items 64 to 127 it takes (with Allowed; both 0 takes everything).</summary>
        public ulong Allowed2;
        /// <summary>Itens de 128 a 191 (H4-2: as poções passaram de 127). Os três 0: aceita tudo.</summary>
        public ulong Allowed3;
        /// <summary>H4-7: itens de 192 a 255 (os eventos mundiais passaram de 191).</summary>
        public ulong Allowed4;

        public bool TakesAll => Allowed == 0 && Allowed2 == 0 && Allowed3 == 0 && Allowed4 == 0;

        public bool Accepts(Item item) => TakesAll
            || ((int)item < 64 ? (Allowed & (1ul << (int)item)) != 0
                : (int)item < 128 ? (Allowed2 & (1ul << ((int)item - 64))) != 0
                : (int)item < 192 ? (Allowed3 & (1ul << ((int)item - 128))) != 0
                : (Allowed4 & (1ul << ((int)item - 192))) != 0);

        public static ulong Bit(Item item) => (int)item < 64 ? 1ul << (int)item : 0ul;

        public int3 SlotCell(int slot) => new int3(Min.x + slot % Size.x, Min.y, Min.z + slot / Size.x);

        public int SlotAt(int3 cell) => cell.x - Min.x + (cell.z - Min.z) * Size.x;

        public bool Contains(int3 cell) =>
            cell.y == Min.y && cell.x >= Min.x && cell.z >= Min.z && cell.x < Min.x + Size.x && cell.z < Min.z + Size.y;
    }

    [InternalBufferCapacity(0)]
    public struct StockpileSlot : IBufferElementData
    {
        public Item Item;
        public int Count;
        /// <summary>Weighted average material value per item currently in this stack.</summary>
        public float UnitCost;
        /// <summary>How far gone the food in it is, 0 (fresh) to 1 (spoiled: it goes). Mixed in by count.</summary>
        public float Spoil;

        /// <summary>A cell of the rectangle that is no part of the stockpile (see Zones): its Count is
        /// negative, so it is neither empty nor holding anything.</summary>
        public static StockpileSlot NoCell => new StockpileSlot { Count = -1 };
        public bool Outside => Count < 0;
    }

    /// <summary>Items lying on the ground (dropped by work, or by a villager), waiting to be hauled.</summary>
    /// <summary>How full the stockpiles are, and which items lie on the ground with no room
    /// anywhere (one bit per item number). Worked out by StockSystem every update.</summary>
    public struct StorageStatus : IComponentData
    {
        public int Used;
        public int Capacity;
        public ulong FullFor, FullFor2, FullFor3, FullFor4;

        public bool IsFullFor(Item item) => (int)item < 64 ? (FullFor & (1ul << (int)item)) != 0
            : (int)item < 128 ? (FullFor2 & (1ul << ((int)item - 64))) != 0
            : (int)item < 192 ? (FullFor3 & (1ul << ((int)item - 128))) != 0
            : (FullFor4 & (1ul << ((int)item - 192))) != 0; // H4-7: os itens passaram de 191
    }

    public struct GroundItem : IComponentData
    {
        public Item Item;
        public int Count;
        public int3 Cell;
        public Entity ReservedBy;
        /// <summary>How far gone food lying here is (as in a stockpile slot).</summary>
        public float Spoil;
        /// <summary>H3-5 C: desde quando espera alguém carregar (segundos do mundo).</summary>
        public double WaitingSince;
        /// <summary>H3-5 B: de onde veio, para a entrada no estoque (None: pelo item).</summary>
        public FlowCause From;
    }

    /// <summary>The herbalist's gathering ground (a dragged area): there first for herbs.</summary>
    public struct HerbArea : IComponentData
    {
        public int3 Min, Max;
    }

    /// <summary>An item on the ground the player asked to have put away first.</summary>
    public struct HaulFirst : IComponentData { }

    public struct WorkFirst : IComponentData { }

    public static class WorkPriority
    {
        public static bool Mark(EntityManager em, Entity target, bool urgent = true)
        {
            if (!em.Exists(target)) return false;
            if (em.HasComponent<GroundItem>(target))
            {
                if (!urgent) em.RemoveComponent<HaulFirst>(target);
                else if (!em.HasComponent<HaulFirst>(target)) em.AddComponent<HaulFirst>(target);
            }
            else
            {
                if (!urgent) em.RemoveComponent<WorkFirst>(target);
                else if (!em.HasComponent<WorkFirst>(target)) em.AddComponent<WorkFirst>(target);
            }
            if (urgent) em.World.GetExistingSystemManaged<VillagerSystem>()?.RequestRecheck();
            return true;
        }

        public static int CollectArea(EntityManager em, int2 min, int2 max)
        {
            using var q = em.CreateEntityQuery(typeof(GroundItem));
            using var items = q.ToEntityArray(Allocator.Temp);
            int count = 0;
            foreach (Entity e in items)
            {
                var item = em.GetComponentData<GroundItem>(e);
                if (item.Count <= 0 || math.any(item.Cell.xz < min) || math.any(item.Cell.xz > max)) continue;
                if (!em.HasComponent<HaulFirst>(e) && Mark(em, e)) count++;
            }
            return count;
        }
    }

    /// <summary>The colony's coins, for trade. Abstract: coins are not hauled.</summary>
    public struct Treasury : IComponentData
    {
        public int Coins;
    }

    public enum HarvestKind : byte
    {
        Tree,
        Bush,
        /// <summary>The fruit of a fruit tree (the order stands at its trunk's corner).</summary>
        Fruit,
    }

    /// <summary>A tree to chop or a bush to pick, marked by the player.</summary>
    [InternalBufferCapacity(0)]
    public struct HarvestOrder : IBufferElementData
    {
        public HarvestKind Kind;
        /// <summary>The trunk's lowest log, or the bush voxel.</summary>
        public int3 Voxel;
        /// <summary>Asked for now (a window's "já"): before any other order.</summary>
        public bool Urgent;
    }

    /// <summary>A field: tilled, planted and harvested by farmers. Cells are its voxels of ground.</summary>
    public struct Field : IComponentData
    {
        /// <summary>Lowest corner; y is the ground voxel that becomes farmland.</summary>
        public int3 Min;
        public int2 Size;
        /// <summary>What this field grows (wheat by default), or fallow.</summary>
        public Crop Crop;
        /// <summary>H4-2: o jogador marcou para adubar; o lavrador aplica o adubo alquímico.</summary>
        public bool FertilizeMarked;

        public int3 Ground(int index) => new int3(Min.x + index % Size.x, Min.y, Min.z + index / Size.x);
    }

    /// <summary>What a field grows. Fallow: it rests, nothing is sown.</summary>
    public enum Crop : byte { Wheat, Carrot, Turnip, Corn, Pumpkin, Flax, DyeFlower, Fallow }

    /// <summary>The crops: what each gives, how long it takes and the season it likes (half as fast
    /// again then).</summary>
    public static class Crops
    {
        public const int Count = 8;

        public static string Name(Crop c) => c switch
        {
            Crop.Carrot => "cenoura",
            Crop.Turnip => "nabo",
            Crop.Corn => "milho",
            Crop.Pumpkin => "abóbora",
            Crop.Flax => "linho",
            Crop.DyeFlower => "flor de tinta",
            Crop.Fallow => "pousio",
            _ => "trigo",
        };

        public static Hearth.Voxels.Construction.Item Yield(Crop c, out int count)
        {
            count = c switch { Crop.Wheat => Farming.GrainPerCell, _ => 1 };
            return c switch
            {
                Crop.Carrot => Hearth.Voxels.Construction.Item.Carrot,
                Crop.Turnip => Hearth.Voxels.Construction.Item.Turnip,
                Crop.Corn => Hearth.Voxels.Construction.Item.Corn,
                Crop.Pumpkin => Hearth.Voxels.Construction.Item.Pumpkin,
                Crop.Flax => Hearth.Voxels.Construction.Item.Flax,
                Crop.DyeFlower => Hearth.Voxels.Construction.Item.Dye,
                _ => Hearth.Voxels.Construction.Item.Grain,
            };
        }

        public static float DaysToGrow(Crop c) => c switch
        {
            Crop.Carrot or Crop.Turnip => 1f,
            Crop.Corn => 1.75f,
            Crop.Pumpkin => 2.5f,
            Crop.Flax or Crop.DyeFlower => 1.5f,
            _ => Farming.DaysToGrow,
        };

        public static Season Likes(Crop c) => c switch
        {
            Crop.Carrot or Crop.Turnip => Season.Autumn,
            Crop.Corn or Crop.Pumpkin => Season.Summer,
            _ => Season.Spring,
        };

        /// <summary>Growth per day's share, the season counted.</summary>
        public static float Speed(Crop c, Season now) =>
            c == Crop.Fallow ? 0f : Seasons.Growth(now) * (Likes(c) == now ? 1.5f : 1f) / DaysToGrow(c);

        /// <summary>Its look in the field (the props model names start with it).</summary>
        public static string Model(Crop c) => c switch
        {
            Crop.DyeFlower => "dyeflower",
            Crop.Fallow => "wheat",
            _ => c.ToString().ToLowerInvariant(),
        };
    }

    public enum CropStage : byte
    {
        Untilled,
        Tilled,
        Growing,
        Ripe,
        /// <summary>A cell of the rectangle that is no part of the field (see Zones).</summary>
        Outside,
    }

    [InternalBufferCapacity(0)]
    public struct FieldCell : IBufferElementData
    {
        public CropStage Stage;
        /// <summary>0..1 while growing.</summary>
        public float Growth;
        public float WaterDays;
        public bool NeedsWater;
        /// <summary>H4-2: adubo alquímico; a próxima colheita daqui cresce 50% mais rápido.</summary>
        public bool Fertilized;
        /// <summary>H4-6: cinza espalhada pelo lavrador, ou (H4-7) ficou sob a da erupção; a próxima colheita daqui cresce 25% mais rápido.</summary>
        public bool Ashen;
    }

    /// <summary>Farming numbers.</summary>
    public static class Farming
    {
        /// <summary>Days from planting to harvest.</summary>
        public const float DaysToGrow = 1.25f;
        public const int GrainPerCell = 1;
    }

    /// <summary>Where the village's settlers came from.</summary>
    public struct ColonyOrigin : IComponentData
    {
        public ColonySetup.Origin Origin;

        public static ColonySetup.Origin Of(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(ColonyOrigin));
            return q.IsEmpty ? ColonySetup.Origin.Valley : q.GetSingleton<ColonyOrigin>().Origin;
        }
    }

    /// <summary>Who speaks for the village (Villager.Id; 0 for nobody). One at a time.</summary>
    public struct ColonyLeader : IComponentData
    {
        public int MayorId;
    }

    public static class Mayors
    {
        /// <summary>Mood the village needs to attract newcomers; a mayor lowers it a little.</summary>
        public const float ImmigrationMood = 0.55f, ImmigrationMoodWithMayor = 0.50f;

        public static int MayorId(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(ColonyLeader));
            return q.IsEmpty ? 0 : q.GetSingleton<ColonyLeader>().MayorId;
        }

        /// <summary>H3-3: o motivo do Reinado para a ficha não nomear nem deixar o cargo.</summary>
        public const string LifeRulerReason = "No Reinado o cargo é vitalício: passa ao herdeiro quando o governante morre";

        /// <summary>
        /// Por que a ficha não pode nomear este morador (ou, com 0, deixar o cargo vago) agora; null:
        /// pode. No Reinado, com o governante vivo, nem outro é nomeado nem ele abdica: o cargo só
        /// muda na morte (o herdeiro, Governance.Heir). A spec não prevê abdicação (decisão aberta).
        /// </summary>
        public static string AppointProblem(EntityManager em, int villagerId)
        {
            if (!Governance.LifeRuler(em, out int ruler)) return null;
            return villagerId == ruler ? null : LifeRulerReason;
        }

        /// <summary>Name someone mayor (0 for nobody); there is only ever one.</summary>
        public static void Appoint(EntityManager em, int villagerId)
        {
            // H3-3: no Reinado o governante é para a vida toda: outro não é nomeado enquanto ele vive.
            if (villagerId != 0 && Governance.LifeRuler(em, out int ruler) && ruler != villagerId) return;
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(em);
            if (em.HasComponent<ColonyLeader>(colony)) em.SetComponentData(colony, new ColonyLeader { MayorId = villagerId });
            else em.AddComponentData(colony, new ColonyLeader { MayorId = villagerId });
        }

        /// <summary>Who would suit it best: the most compassion and willpower together.</summary>
        public static Entity Suggest(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            int bestScore = int.MinValue;
            foreach (Entity v in all)
            {
                Villager villager = em.GetComponentData<Villager>(v);
                if (villager.IsTrader) continue;
                int score = villager.Stats.Compassion + villager.Stats.Willpower;
                if (score > bestScore) { bestScore = score; best = v; }
            }
            return best;
        }
    }

    /// <summary>Places of the village fixed by its banner, shared by the drawing and the villagers.</summary>
    public static class VillageSpots
    {
        /// <summary>The campfire beside the banner (its centre, on the ground).</summary>
        public static float3 Campfire(int3 banner) => new float3(banner.x - 2.5f, banner.y, banner.z + 3.5f);

        /// <summary>The village's campfire: where the player moved it, else beside the banner.</summary>
        public static float3 Campfire(EntityManager em)
        {
            using (var q = em.CreateEntityQuery(typeof(ColonyCampfire)))
                if (!q.IsEmpty) return q.GetSingleton<ColonyCampfire>().At;
            using (var q = em.CreateEntityQuery(typeof(ColonyBanner)))
                return q.IsEmpty ? float3.zero : Campfire(q.GetSingleton<ColonyBanner>().Cell);
        }
    }

    /// <summary>The campfire moved by the player, on its own (no longer beside the banner).</summary>
    public struct ColonyCampfire : IComponentData
    {
        public float3 At;
    }

    /// <summary>Where the colony's banner stands: traders and new arrivals walk here.</summary>
    public struct ColonyBanner : IComponentData
    {
        public int3 Cell;
    }

    /// <summary>The village's name, chosen by the player when the banner goes in (Stonehearth's
    /// "name your town"), shown at the top left.</summary>
    public struct VillageName : IComponentData
    {
        public FixedString64Bytes Name;

        static readonly string[] Suggestions =
            { "Recanto do Vale", "Pedra Mansa", "Riacho Verde", "Bosque Alto", "Vila Serena", "Campo do Sol", "Ninho das Colinas", "Lareira Nova" };

        /// <summary>A name to start with, from the world's seed.</summary>
        public static string Suggest(uint seed) => Suggestions[seed % (uint)Suggestions.Length];

        public static string Of(EntityManager em)
        {
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(em);
            return em.HasComponent<VillageName>(colony) ? em.GetComponentData<VillageName>(colony).Name.ToString() : "";
        }

        public static void Set(EntityManager em, string name)
        {
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(em);
            var value = new VillageName();
            string trimmed = (name ?? "").Trim();
            if (trimmed.Length > 30) trimmed = trimmed.Substring(0, 30);
            value.Name = trimmed;
            if (em.HasComponent<VillageName>(colony)) em.SetComponentData(colony, value);
            else em.AddComponentData(colony, value);
        }
    }

    /// <summary>What a log message is about: each kind has its own colour and icon, and the
    /// diary filters by it. Saved as its number: add new kinds at the end.</summary>
    public enum MessageKind : byte
    {
        Info = 0,
        /// <summary>Someone arrived, learned a trade, got lost.</summary>
        Villager = 1,
        /// <summary>Orders, building sites, harvests.</summary>
        Work = 2,
        /// <summary>Neighbours, traders and their requests.</summary>
        Trade = 3,
        /// <summary>Something the player should look at soon (food running out, later raids).</summary>
        Danger = 4,
        /// <summary>Goals reached.</summary>
        Goal = 5,
        /// <summary>Someone waits for an answer (encounters).</summary>
        Decision = 6,
    }

    public static class MessageKinds
    {
        public const int Count = 7;

        public static string Name(MessageKind kind) => kind switch
        {
            MessageKind.Villager => "Moradores",
            MessageKind.Work => "Trabalho",
            MessageKind.Trade => "Comércio",
            MessageKind.Danger => "Perigo",
            MessageKind.Goal => "Metas",
            MessageKind.Decision => "Decisões",
            _ => "Geral",
        };
    }

    /// <summary>A short message for the player's log (arrivals, finished orders, blocked work),
    /// with what it is about and, when it has one, the place and the villager it concerns, so a
    /// click on it takes the camera there.</summary>
    [InternalBufferCapacity(0)]
    public struct ColonyMessage : IBufferElementData
    {
        /// <summary>Up to 509 bytes: 125 cut the long warnings in the middle.</summary>
        public FixedString512Bytes Text;
        public double Time;
        public MessageKind Kind;
        public bool HasAt;
        public bool PauseOnArrival;
        /// <summary>Só no diário: a tela já mostra isto de outro jeito (um alerta com botão).</summary>
        public bool Quiet;
        public int3 At;
        /// <summary>Villager.Id of who it is about; 0 for nobody (ids are saved, entities are not).</summary>
        public int Who;
        /// <summary>O som próprio da notícia. Quem escreve a mensagem diz qual é: a tela nunca lê o texto para saber.</summary>
        public MessageCue Cue;
    }

    /// <summary>O que uma notícia do diário toca quando chega (None: o som comum de mensagem).</summary>
    public enum MessageCue : byte { None, GoalMet, Trader, Refused }

    public static class ColonyLog
    {
        public const int Capacity = 40;

        public static void Attack(EntityManager em, string text, int3 at, Entity victim = default)
        {
            Post(em, text, MessageKind.Danger, at, victim);
            using var q = em.CreateEntityQuery(typeof(ColonyMessage));
            if (q.IsEmpty) return;
            var log = em.GetBuffer<ColonyMessage>(q.GetSingletonEntity());
            var msg = log[log.Length - 1];
            msg.PauseOnArrival = true;
            log[log.Length - 1] = msg;
        }

        /// <summary>Quantas linhas o diário já recebeu (a tela mostra as novas mesmo com ele cheio).</summary>
        public static int Posted { get; private set; }

        /// <summary>Uma linha só do diário, sem cartão: quem avisa na tela é um alerta com botão.</summary>
        public static void PostQuiet(EntityManager em, string text, MessageKind kind, int3? at = null)
        {
            int before = Posted;
            Post(em, text, kind, at);
            if (Posted == before) return;
            using var q = em.CreateEntityQuery(typeof(ColonyMessage));
            var log = em.GetBuffer<ColonyMessage>(q.GetSingletonEntity());
            var msg = log[log.Length - 1];
            msg.Quiet = true;
            log[log.Length - 1] = msg;
        }

        public static void Post(EntityManager em, string text) => Post(em, text, MessageKind.Info);

        /// <summary>How many messages the log holds now.</summary>
        public static int Count(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(ColonyMessage));
            return query.IsEmpty ? 0 : em.GetBuffer<ColonyMessage>(query.GetSingletonEntity()).Length;
        }

        public static void Post(EntityManager em, string text, MessageKind kind, int3? at = null, Entity who = default, MessageCue cue = MessageCue.None)
        {
            int id = who != Entity.Null && em.Exists(who) && em.HasComponent<Villager>(who) ? em.GetComponentData<Villager>(who).Id : 0;
            Post(em, text, kind, at, id, cue);
        }

        public static void Post(EntityManager em, string text, MessageKind kind, int3? at, int whoId, MessageCue cue = MessageCue.None)
        {
            using var query = em.CreateEntityQuery(typeof(ColonyMessage));
            if (query.IsEmpty) return;
            DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(query.GetSingletonEntity());
            double time = 0;
            using (var timeQuery = em.CreateEntityQuery(typeof(WorldTime)))
                if (!timeQuery.IsEmpty) time = timeQuery.GetSingleton<WorldTime>().Seconds;
            var fixedText = new FixedString512Bytes();
            fixedText.CopyFromTruncated(text);
            log.Add(new ColonyMessage
            {
                Text = fixedText, Time = time, Kind = kind,
                HasAt = at.HasValue, At = at ?? default, Who = whoId, Cue = cue,
            });
            Posted++;
            if (log.Length > Capacity) log.RemoveAt(0);
        }

        /// <summary>The villager with this id, if there is one.</summary>
        public static Entity Find(EntityManager em, int id)
        {
            if (id == 0) return Entity.Null;
            using var query = em.CreateEntityQuery(typeof(Villager));
            using var all = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in all)
                if (em.GetComponentData<Villager>(e).Id == id) return e;
            return Entity.Null;
        }
    }
}
