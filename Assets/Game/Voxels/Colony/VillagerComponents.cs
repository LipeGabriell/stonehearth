using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public struct Villager : IComponentData
    {
        public FixedString32Bytes Name;
        public int Id;
        public Profession Profession;
        public int Experience;
        /// <summary>Seed for looks (skin, hair).</summary>
        public uint Look;
        /// <summary>General work the player allows this villager to take.</summary>
        public bool CanHaul;
        public bool CanBuild;
        /// <summary>A visiting trader, not a member of the colony.</summary>
        public bool IsTrader;
        public Trait Trait;
        /// <summary>Mind, body and spirit, and the attributes that come from them.</summary>
        public VillagerStats Stats;
    }

    /// <summary>
    /// What a villager is made of: three main stats (mind, body, spirit) and eight attributes
    /// worked out from them, each 10 x its main stat plus a bonus rolled at birth (1 to 9; speed
    /// is 77 + 3 x body plus 0 to 5). Mind helps crafters, body workers, farmers and fighters,
    /// spirit herders and healers (the classic hearth-game scheme).
    /// </summary>
    public struct VillagerStats
    {
        public byte Mind, Body, Spirit;
        /// <summary>Rolled bonuses, one per attribute, in <see cref="Attribute"/> order.</summary>
        public byte DiligenceBonus, CuriosityBonus, MuscleBonus, SpeedBonus, StaminaBonus, CourageBonus, WillpowerBonus, CompassionBonus;

        public const int Count = 3;
        public const int MaxMain = 6;

        // ---- main stats

        public int this[int i] => i switch { 0 => Mind, 1 => Body, _ => Spirit };

        public static string Name(int i) => i switch { 0 => "Mente", 1 => "Corpo", _ => "Espírito" };

        public static string Effect(int i) => i switch
        {
            0 => "pensar e aprender: diligência e curiosidade; ajuda carpinteiros e cozinheiros",
            1 => "força física: músculo, velocidade e resistência; ajuda trabalhadores, lenhadores, mineiros e fazendeiros",
            _ => "fé em si e nos outros: coragem, força de vontade e compaixão",
        };

        // ---- attributes

        public enum Attribute { Diligence, Curiosity, Muscle, Speed, Stamina, Courage, Willpower, Compassion }
        public const int AttributeCount = 8;

        public int Diligence => 10 * Mind + DiligenceBonus;
        public int Curiosity => 10 * Mind + CuriosityBonus;
        public int Muscle => 10 * Body + MuscleBonus;
        public int Speed => 77 + 3 * Body + SpeedBonus;
        public int Stamina => 10 * Body + StaminaBonus;
        public int Courage => 10 * Spirit + CourageBonus;
        public int Willpower => 10 * Spirit + WillpowerBonus;
        public int Compassion => 10 * Spirit + CompassionBonus;

        public int Value(Attribute a) => a switch
        {
            Attribute.Diligence => Diligence,
            Attribute.Curiosity => Curiosity,
            Attribute.Muscle => Muscle,
            Attribute.Speed => Speed,
            Attribute.Stamina => Stamina,
            Attribute.Courage => Courage,
            Attribute.Willpower => Willpower,
            _ => Compassion,
        };

        public static string Name(Attribute a) => a switch
        {
            Attribute.Diligence => "Diligência",
            Attribute.Curiosity => "Curiosidade",
            Attribute.Muscle => "Músculo",
            Attribute.Speed => "Velocidade",
            Attribute.Stamina => "Resistência",
            Attribute.Courage => "Coragem",
            Attribute.Willpower => "Força de vontade",
            _ => "Compaixão",
        };

        /// <summary>Main stat an attribute comes from (0 mind, 1 body, 2 spirit).</summary>
        public static int MainOf(Attribute a) => a <= Attribute.Curiosity ? 0 : a <= Attribute.Stamina ? 1 : 2;

        public static string Effect(Attribute a) => a switch
        {
            Attribute.Diligence => "precisa de menos sono: descansa mais depressa",
            Attribute.Curiosity => "cada 10 pontos, mais chance de ganhar experiência extra",
            Attribute.Muscle => "corta, minera e carrega mais rápido (e, no futuro, bate mais forte)",
            Attribute.Speed => "velocidade ao andar (100 é o normal de um aldeão bem disposto)",
            Attribute.Stamina => "cada ponto é um ponto de vida máxima",
            Attribute.Courage => "no futuro: resistir ao medo e não fugir de perigos",
            Attribute.Willpower => "recupera a vida mais depressa",
            _ => "no futuro: lidar com animais e curar os outros",
        };

        /// <summary>
        /// Stats a villager is born with, fixed by their looks seed: the three main stats get
        /// 1 each plus 7 more points dealt at random (at most 6 in one), so everyone has a
        /// strength and the total stays fair; every attribute gets its own 1..9 bonus (speed 0..5).
        /// </summary>
        public static VillagerStats FromLook(uint look)
        {
            var random = new Random(look * 2654435761u + 97u | 1);
            var main = new int3(1);
            for (int dealt = 0; dealt < 7;)
            {
                int i = random.NextInt(3);
                if (main[i] >= MaxMain) continue;
                main[i]++;
                dealt++;
            }
            byte Bonus() => (byte)random.NextInt(1, 10);
            return new VillagerStats
            {
                Mind = (byte)main.x,
                Body = (byte)main.y,
                Spirit = (byte)main.z,
                DiligenceBonus = Bonus(),
                CuriosityBonus = Bonus(),
                MuscleBonus = Bonus(),
                SpeedBonus = (byte)random.NextInt(0, 6),
                StaminaBonus = Bonus(),
                CourageBonus = Bonus(),
                WillpowerBonus = Bonus(),
                CompassionBonus = Bonus(),
            };
        }

        // ---- effects (an average villager, main stats around 3, gets 1.0 everywhere)

        /// <summary>Speed multiplier from an attribute: 35 (average) is 1.0, 69 about 1.17, 11 about 0.88.</summary>
        public static float FromAttribute(int value) => 0.825f + 0.005f * value;

        /// <summary>Speed multiplier from a main stat: 3 is 1.0, 6 is 1.15, 1 is 0.9.</summary>
        public static float FromMain(int value) => 0.85f + 0.05f * value;

        /// <summary>Walking speed multiplier: Speed / 90 (90 is about average).</summary>
        public float WalkFactor => Speed / 90f;

        /// <summary>How fast rest refills energy: from diligence.</summary>
        public float RestFactor => FromAttribute(Diligence);

        /// <summary>How fast health mends: from willpower.</summary>
        public float MendFactor => FromAttribute(Willpower);

        /// <summary>Hit points at full health: one per point of stamina.</summary>
        public int MaxHealth => math.max(1, Stamina);

        /// <summary>The stat a task leans on, as a work speed multiplier.</summary>
        public float ForTask(TaskKind kind) => kind switch
        {
            TaskKind.Chop or TaskKind.Mine or TaskKind.Haul => FromAttribute(Muscle),
            TaskKind.Build or TaskKind.Scaffold or TaskKind.TakeDown => FromMain(Body),
            TaskKind.Till or TaskKind.Plant or TaskKind.Harvest or TaskKind.Forage => FromMain(Body),
            TaskKind.Craft or TaskKind.BuildObject => FromMain(Mind),
            _ => 1f,
        };

        /// <summary>Chance (0..1) that a bit of experience comes with one more: curiosity / 100.</summary>
        public float BonusExperienceChance => math.saturate(Curiosity / 100f);

        /// <summary>How well suited someone is to a profession.</summary>
        public float Aptitude(Profession p) => p switch
        {
            Profession.Woodcutter => Body * 10 + Muscle * 0.5f,
            Profession.Miner => Body * 10 + Muscle * 0.4f + Stamina * 0.1f,
            Profession.Farmer => Body * 10 + Stamina * 0.3f + Willpower * 0.2f,
            Profession.Carpenter => Mind * 10 + Diligence * 0.3f + Curiosity * 0.2f,
            Profession.Cook => Mind * 10 + Curiosity * 0.3f + Compassion * 0.2f,
            _ => 0f,
        };

        /// <summary>The profession these stats suit best.</summary>
        public Profession BestProfession()
        {
            Profession best = Profession.Woodcutter;
            for (int p = 1; p < Professions.Count; p++)
                if (Aptitude((Profession)p) > Aptitude(best)) best = (Profession)p;
            return best;
        }
    }

    /// <summary>A gentle personality trait: small bonuses and quirks, never crises (notebook rule).</summary>
    public enum Trait : byte
    {
        None,
        Diligent,
        Hearty,
        Sleepyhead,
        Cheerful,
        Nimble,
        GreenThumb,
    }

    public static class Traits
    {
        public const int Count = 7;

        public static string Name(Trait t) => t switch
        {
            Trait.Diligent => "Caprichoso",
            Trait.Hearty => "Bom de garfo",
            Trait.Sleepyhead => "Dorminhoco",
            Trait.Cheerful => "Alegre",
            Trait.Nimble => "Ligeiro",
            Trait.GreenThumb => "Mão verde",
            _ => "Tranquilo",
        };

        public static string Description(Trait t) => t switch
        {
            Trait.Diligent => "trabalha 15% mais rápido",
            Trait.Hearty => "sente fome 25% mais devagar",
            Trait.Sleepyhead => "cansa mais, mas descansa mais depressa",
            Trait.Cheerful => "está sempre um pouco mais animado",
            Trait.Nimble => "anda 20% mais rápido",
            Trait.GreenThumb => "planta e colhe com o dobro de jeito",
            _ => "sem manias",
        };
    }

    /// <summary>0..1 each; 1 is full / rested / happy.</summary>
    public struct VillagerNeeds : IComponentData
    {
        public float Food;
        public float Energy;
        public float Mood;
        /// <summary>Recent comforts, for mood: slept in a bed, ate at a table (count down in days).</summary>
        public float BedComfort;
        public float TableComfort;
        /// <summary>0..1. Falls while starving or exhausted, mends with food and sleep (faster with
        /// vigour). Never lethal: a weak villager just works and walks slowly.</summary>
        public float Health;
    }

    /// <summary>Where the villager is: feet position in world units (voxel centre at +0.5 on x and z).</summary>
    public struct VillagerBody : IComponentData
    {
        public float3 Position;
        public float Heading;
        /// <summary>Walking animation phase.</summary>
        public float Walk;
        public bool Sleeping;
        public bool Working;

        public int3 Feet => (int3)math.floor(Position + new float3(0f, 0.01f, 0f));

        public static float3 Centre(int3 feet) => new float3(feet.x + 0.5f, feet.y, feet.z + 0.5f);
    }

    public enum TaskKind : byte
    {
        None,
        Wander,
        Eat,
        Sleep,
        Haul,
        Build,
        Scaffold,
        TakeDown,
        Mine,
        Chop,
        Forage,
        Till,
        Plant,
        Harvest,
        Craft,
        BuildObject,
        TakeProfession,
        Visit,
        /// <summary>Opening or shutting a window (Index 1 opens, 0 shuts).</summary>
        Shutter,
    }

    /// <summary>What a villager is doing: a small state machine. Step counts up through the
    /// task's phases (fetch, walk, work, deliver), each waiting for the walk to finish.</summary>
    public struct VillagerTask : IComponentData
    {
        public TaskKind Kind;
        public byte Step;
        public float Timer;
        public int3 Target;
        public Entity Entity;
        public int Index;
        public Item Item;
        public int Count;
        public ushort Block;
        public int3 Extra;
    }

    public struct Carrying : IComponentData
    {
        public Item Item;
        public int Count;
    }

    [InternalBufferCapacity(16)]
    public struct PathStep : IBufferElementData
    {
        public int3 Cell;
    }

    public struct PathState : IComponentData
    {
        public int Next;
        public bool Active;
    }

    /// <summary>A craft job from a production order, in the villager's queue (at most seven).</summary>
    [InternalBufferCapacity(7)]
    public struct QueuedCraft : IBufferElementData
    {
        public Entity Order;
        public int Recipe;
    }

    /// <summary>What the villager is doing and why it is waiting, for the interface.</summary>
    public struct VillagerStatus : IComponentData
    {
        public FixedString64Bytes Text;
    }

    public static class VillagerRules
    {
        public const int QueueLimit = 7;
        /// <summary>Voxels per second.</summary>
        public const float WalkSpeed = 3f;
        /// <summary>Food and energy used per game day.</summary>
        public const float FoodPerDay = 0.85f;
        public const float EnergyPerDay = 0.9f;
        public const float SleepPerDay = 3.2f;
        public const float HungryBelow = 0.35f;
        public const float TiredBelow = 0.22f;
        /// <summary>Health lost per day while starving or exhausted, and mended per day otherwise.</summary>
        public const float HurtPerDay = 0.6f;
        public const float MendPerDay = 0.5f;
        /// <summary>Below this health a villager is weak: slower at everything.</summary>
        public const float WeakBelow = 0.35f;
    }

    /// <summary>Building state of a placed object (workshop, furniture, mechanical part).</summary>
    public struct ObjectBuild : IComponentData
    {
        public bool Built;
        public Item Cost1;
        public int Need1;
        public int Have1;
        public Item Cost2;
        public int Need2;
        public int Have2;
        public Entity ReservedBy;
    }

    /// <summary>Rules switch: in the real game villagers carry and craft; without it the construction
    /// and machine placeholders (abstract builders, instant hauling) run.</summary>
    public struct ColonyRules : IComponentData
    {
        public bool VillagersDoTheWork;
    }

    public static class ObjectCosts
    {
        /// <summary>What villagers must bring to build a placed object.</summary>
        public static ObjectBuild For(PartKind kind) => kind switch
        {
            PartKind.Workbench => Cost(Item.Plank, 4),
            PartKind.Oven => Cost(Item.Stone, 5, Item.Plank, 1),
            PartKind.Bed => Cost(Item.Bed, 1),
            PartKind.Table => Cost(Item.Table, 1),
            PartKind.Chair => Cost(Item.Chair, 1),
            PartKind.Shaft or PartKind.VerticalShaft => Cost(Item.Plank, 1),
            PartKind.Gearbox => Cost(Item.Plank, 2, Item.Stone, 1),
            PartKind.HandCrank => Cost(Item.Plank, 2),
            PartKind.WaterWheel => Cost(Item.Plank, 8),
            PartKind.Millstone => Cost(Item.Stone, 6),
            PartKind.Sawmill => Cost(Item.Plank, 6, Item.Stone, 2),
            _ => Cost(Item.Plank, 1),
        };

        static ObjectBuild Cost(Item a, int na, Item b = default, int nb = 0) =>
            new ObjectBuild { Cost1 = a, Need1 = na, Cost2 = b, Need2 = nb };
    }
}
