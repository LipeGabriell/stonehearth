using Unity.Collections;
using Unity.Entities;

namespace Hearth.Voxels.Construction
{
    /// <summary>Everything a villager can carry, store, craft or trade.</summary>
    public enum Item : byte
    {
        Log = 0,
        Plank = 1,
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
    }

    /// <summary>
    /// The colony's stock as counts per item. With stockpiles in the world it is the sum of what
    /// lies in them (StockSystem keeps it up to date); without (tests, sandbox) systems take from
    /// and give to these counts directly.
    /// </summary>
    public struct ColonyStock : IComponentData
    {
        public const int ItemCount = 17;
        FixedList128Bytes<int> _counts; // room for 31 items

        public int Log { get => Get(Item.Log); set => Set(Item.Log, value); }
        public int Plank { get => Get(Item.Plank); set => Set(Item.Plank, value); }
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
            _counts[(int)item] = value;
        }

        public void Add(Item item, int amount) => Set(item, Get(item) + amount);

        public bool TryTake(Item item, int amount)
        {
            if (Get(item) < amount) return false;
            Add(item, -amount);
            return true;
        }

        public void Clear() => _counts.Clear();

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
        public static string Name(Item item) => item switch
        {
            Item.Log => "Tora",
            Item.Plank => "Tábua",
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
            _ => "Cadeira",
        };

        /// <summary>Colour of the crate or bundle that shows the item in the world and in the interface.</summary>
        public static UnityEngine.Color32 Color(Item item) => item switch
        {
            Item.Log => new UnityEngine.Color32(132, 94, 62, 255),
            Item.Plank => new UnityEngine.Color32(214, 170, 112, 255),
            Item.Stone => new UnityEngine.Color32(160, 160, 166, 255),
            Item.Grain => new UnityEngine.Color32(232, 196, 104, 255),
            Item.Flour => new UnityEngine.Color32(244, 236, 218, 255),
            Item.Bread => new UnityEngine.Color32(204, 140, 74, 255),
            Item.Berries => new UnityEngine.Color32(178, 74, 108, 255),
            Item.Apple => new UnityEngine.Color32(200, 67, 58, 255),
            Item.Orange => new UnityEngine.Color32(238, 148, 50, 255),
            Item.Bed => new UnityEngine.Color32(196, 110, 96, 255),
            Item.Table or Item.Chair => new UnityEngine.Color32(170, 122, 80, 255),
            _ => new UnityEngine.Color32(120, 128, 140, 255), // tools
        };

        /// <summary>Price in coins at a neutral town.</summary>
        public static int Value(Item item) => item switch
        {
            Item.Log => 2,
            Item.Plank => 1,
            Item.Stone => 1,
            Item.Grain => 2,
            Item.Flour => 3,
            Item.Bread => 6,
            Item.Berries => 1,
            Item.Apple or Item.Orange => 2,
            Item.Bed => 30,
            Item.Table => 20,
            Item.Chair => 12,
            _ => 25,
        };

        /// <summary>How much of the food need one portion fills (0 for things you cannot eat).</summary>
        public static float FoodValue(Item item) => item switch
        {
            Item.Bread => 0.7f,
            Item.Apple or Item.Orange => 0.45f,
            Item.Berries => 0.35f,
            _ => 0f,
        };

        /// <summary>Everything that can be eaten, best first.</summary>
        public static readonly Item[] Foods = { Item.Bread, Item.Apple, Item.Orange, Item.Berries };

        public static bool IsFood(Item item) => FoodValue(item) > 0f;

        /// <summary>Most of one item a villager carries in one trip.</summary>
        public static int CarryLimit(Item item) => item switch
        {
            Item.Log or Item.Stone => 4,
            Item.Bed or Item.Table or Item.Chair => 1,
            Item.Axe or Item.Pickaxe or Item.Hoe or Item.Saw or Item.Ladle => 1,
            _ => 10,
        };
    }

    /// <summary>Game time for colony work (construction, machines). Tests set FixedDeltaTime to run
    /// deterministic steps; TimeScale speeds the colony up for demos.</summary>
    public struct ColonyClock : IComponentData
    {
        public float FixedDeltaTime;
        public float TimeScale;

        public float DeltaTime(float frameDeltaTime) => (FixedDeltaTime > 0f ? FixedDeltaTime : frameDeltaTime) * TimeScale;
    }

    public static class Colony
    {
        /// <summary>The colony entity (stock and clock), created on first use.</summary>
        public static Entity Ensure(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(ColonyStock));
            if (!query.IsEmpty)
                return query.GetSingletonEntity();
            Entity entity = em.CreateEntity(typeof(ColonyStock), typeof(ColonyClock), typeof(Hearth.Village.WorldTime),
                typeof(Hearth.Village.Treasury), typeof(Hearth.Village.HarvestOrder), typeof(Hearth.Village.ColonyMessage));
            em.SetName(entity, "Colony");
            em.SetComponentData(entity, new ColonyClock { TimeScale = 1f });
            em.SetComponentData(entity, Hearth.Village.WorldTime.StartOfGame);
            return entity;
        }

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
                    item = Item.Plank;
                    return true;
                case BlockIds.StoneBrick:
                case BlockIds.Stone:
                    item = Item.Stone;
                    return true;
                default:
                    item = default;
                    return false;
            }
        }
    }
}
