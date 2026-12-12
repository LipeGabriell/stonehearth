using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Professions. Each specialised one is taken up with its tool.</summary>
    public enum Profession : byte
    {
        Worker = 0,
        Woodcutter = 1,
        Miner = 2,
        Farmer = 3,
        Carpenter = 4,
        Cook = 5,
    }

    public static class Professions
    {
        public const int Count = 6;

        public static string Name(Profession p) => p switch
        {
            Profession.Woodcutter => "Lenhador",
            Profession.Miner => "Minerador",
            Profession.Farmer => "Fazendeiro",
            Profession.Carpenter => "Carpinteiro",
            Profession.Cook => "Cozinheiro",
            _ => "Trabalhador",
        };

        /// <summary>The tool that makes a villager this profession; false for Worker.</summary>
        public static bool Tool(Profession p, out Item tool)
        {
            tool = p switch
            {
                Profession.Woodcutter => Item.Axe,
                Profession.Miner => Item.Pickaxe,
                Profession.Farmer => Item.Hoe,
                Profession.Carpenter => Item.Saw,
                Profession.Cook => Item.Ladle,
                _ => default,
            };
            return p != Profession.Worker;
        }

        public static UnityEngine.Color32 Shirt(Profession p) => p switch
        {
            Profession.Woodcutter => new UnityEngine.Color32(184, 78, 64, 255),
            Profession.Miner => new UnityEngine.Color32(94, 112, 140, 255),
            Profession.Farmer => new UnityEngine.Color32(120, 152, 84, 255),
            Profession.Carpenter => new UnityEngine.Color32(190, 140, 70, 255),
            Profession.Cook => new UnityEngine.Color32(236, 228, 210, 255),
            _ => new UnityEngine.Color32(176, 150, 112, 255),
        };

        /// <summary>Experience bands: beginner, experienced, expert.</summary>
        public static int Level(int experience) => experience >= 60 ? 2 : experience >= 20 ? 1 : 0;

        public static string LevelName(int experience) => Level(experience) switch
        {
            2 => "especialista",
            1 => "experiente",
            _ => "iniciante",
        };
    }

    /// <summary>Game clock: day number and hour. Created with the colony.</summary>
    public struct WorldTime : IComponentData
    {
        /// <summary>Real game seconds in one day at 1x speed.</summary>
        public const float DayLength = 720f;
        public const float NightStarts = 21f;
        public const float NightEnds = 6f;

        public double Seconds;

        public int Day => (int)(Seconds / DayLength) + 1;
        public float Hour => (float)(Seconds % DayLength / DayLength * 24.0);
        public bool IsNight => Hour >= NightStarts || Hour < NightEnds;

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

        public int3 SlotCell(int slot) => new int3(Min.x + slot % Size.x, Min.y, Min.z + slot / Size.x);

        public bool Contains(int3 cell) =>
            cell.y == Min.y && cell.x >= Min.x && cell.z >= Min.z && cell.x < Min.x + Size.x && cell.z < Min.z + Size.y;
    }

    [InternalBufferCapacity(0)]
    public struct StockpileSlot : IBufferElementData
    {
        public Item Item;
        public int Count;
    }

    /// <summary>Items lying on the ground (dropped by work, or by a villager), waiting to be hauled.</summary>
    public struct GroundItem : IComponentData
    {
        public Item Item;
        public int Count;
        public int3 Cell;
        public Entity ReservedBy;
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
    }

    /// <summary>A field: tilled, planted and harvested by farmers. Cells are its voxels of ground.</summary>
    public struct Field : IComponentData
    {
        /// <summary>Lowest corner; y is the ground voxel that becomes farmland.</summary>
        public int3 Min;
        public int2 Size;

        public int3 Ground(int index) => new int3(Min.x + index % Size.x, Min.y, Min.z + index / Size.x);
    }

    public enum CropStage : byte
    {
        Untilled,
        Tilled,
        Growing,
        Ripe,
    }

    [InternalBufferCapacity(0)]
    public struct FieldCell : IBufferElementData
    {
        public CropStage Stage;
        /// <summary>0..1 while growing.</summary>
        public float Growth;
    }

    /// <summary>Farming numbers.</summary>
    public static class Farming
    {
        /// <summary>Days from planting to harvest.</summary>
        public const float DaysToGrow = 1.25f;
        public const int GrainPerCell = 2;
    }

    /// <summary>Where the colony's banner stands: traders and new arrivals walk here.</summary>
    public struct ColonyBanner : IComponentData
    {
        public int3 Cell;
    }

    /// <summary>A short message for the player's log (arrivals, finished orders, blocked work).</summary>
    [InternalBufferCapacity(0)]
    public struct ColonyMessage : IBufferElementData
    {
        public FixedString128Bytes Text;
        public double Time;
    }

    public static class ColonyLog
    {
        public static void Post(EntityManager em, string text)
        {
            using var query = em.CreateEntityQuery(typeof(ColonyMessage));
            if (query.IsEmpty) return;
            DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(query.GetSingletonEntity());
            double time = 0;
            using (var timeQuery = em.CreateEntityQuery(typeof(WorldTime)))
                if (!timeQuery.IsEmpty) time = timeQuery.GetSingleton<WorldTime>().Seconds;
            var fixedText = new FixedString128Bytes();
            fixedText.CopyFromTruncated(text);
            log.Add(new ColonyMessage { Text = fixedText, Time = time });
            if (log.Length > 40) log.RemoveAt(0);
        }
    }
}
