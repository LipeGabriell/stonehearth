using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>What an ox does (EXTRA-1 C): stays in the pen, pulls a cart (H2-2, not in the game
    /// yet: see HerdRules.CartEnabled) or draws a plough with a farmer.</summary>
    public enum OxUse : byte { Pen, Cart, Plough }

    /// <summary>The numbers of the herd (EXTRA-1): male and female, young, pasture, cattle.</summary>
    public static class HerdRules
    {
        // ------------------------------------------------------------ A · male and female

        /// <summary>One male covers up to this many females; more males make no difference.</summary>
        public const int FemalesPerMale = 6;

        /// <summary>Days between young for each fed female (hens: only with the brood on).</summary>
        public static int DaysPerYoung(AnimalKind kind) => kind switch
        {
            AnimalKind.Hen => 4,
            AnimalKind.Sheep => 6,
            AnimalKind.Cattle => 10,
            _ => 6, // goat (H4-3)
        };

        /// <summary>Days a young one takes to grow up.</summary>
        public static int DaysToGrow(AnimalKind kind) => kind switch
        {
            AnimalKind.Hen => 3,
            AnimalKind.Sheep => 5,
            AnimalKind.Cattle => 8,
            _ => 5,
        };

        /// <summary>A young one counts as this much of an animal toward the pen's cap.</summary>
        public const float YoungLoad = 0.5f;

        /// <summary>Cells of pen for each head: the cap (one hen in 4, one sheep in 8, one head of cattle in 12).
        /// The goat's is not in the spec: taken as the sheep's (off until H4-3).</summary>
        public static int CellsPerHead(AnimalKind kind) => kind switch
        {
            AnimalKind.Hen => 4,
            AnimalKind.Cattle => 12,
            _ => 8,
        };

        /// <summary>As pelagens do gado (22/12): malhada, castanha e serra, nesta ordem. Cada fundador sorteia a sua, e
        /// o bezerro herda a do pai ou a da mãe, metade de chance para cada um. Os outros bichos têm só a 0.</summary>
        public const int CattleCoats = 3;

        /// <summary>The shortest side of a pen of a kind (cattle need 4).</summary>
        public static int SmallestSide(AnimalKind kind) => kind == AnimalKind.Cattle ? 4 : Pens.SmallestSide;

        /// <summary>The goat waits for the frozen mountains (H4-3): its pen is not offered.</summary>
        public const bool GoatEnabled = false;

        /// <summary>With the brood on and a cock in the coop, one egg in this many is kept to brood
        /// instead of going to the stock (half of them).</summary>
        public const int BroodShare = 2;

        /// <summary>Prices of a live animal bought from a trader (the trader's live animals are a hook: see Herd.Buy).</summary>
        public static int BuyPrice(AnimalKind kind) => kind switch
        {
            AnimalKind.Hen => 15,
            AnimalKind.Sheep => 40,
            AnimalKind.Cattle => 120,
            _ => 40,
        };

        /// <summary>Coins a trader pays for a surplus animal. Cattle are not in the spec: provisional,
        /// in the same proportion to the buying price as the sheep's.</summary>
        public static int SellPrice(AnimalKind kind) => kind switch
        {
            AnimalKind.Hen => 6,
            AnimalKind.Sheep => 18,
            AnimalKind.Cattle => 54,
            _ => 18,
        };

        /// <summary>What slaughtering an animal gives (meat, hides).</summary>
        public static int2 Slaughter(AnimalKind kind) => kind switch
        {
            AnimalKind.Hen => new int2(1, 0),
            AnimalKind.Cattle => new int2(4, 2),
            _ => new int2(3, 0),
        };

        /// <summary>Herd animals a settlement keeps at most: past this the surplus goes even with
        /// room in the pens.</summary>
        public const int MostPerSettlement = 40;

        // ------------------------------------------------------------ names

        /// <summary>Friendship with the keeper from which an animal (or a guard wolf) gets a name.</summary>
        public const float NameFriendship = 0.8f;
        /// <summary>Daily fade and gains of friendship (as the pens have had them).</summary>
        public const float FriendshipFade = 0.02f, FeedGain = 0.05f, ShearGain = 0.15f, MilkGain = 0.1f;
        /// <summary>The keeper's thought when a named one is sold or slaughtered ("Levaram"), or
        /// killed ("Perdemos"), and how long it lasts.</summary>
        public const sbyte AnimalTakenMood = -5, LostAnimalMood = -8;
        public const float GoneThoughtDays = 3f;

        // ------------------------------------------------------------ B · pasture

        /// <summary>Grass cells an adult grazes bare in a day (none: it eats only grain). The spec
        /// gives one cell for sheep and goats, and a pasture that keeps one head of cattle in 12
        /// cells: read as two cells a day.</summary>
        public static int GrazeCells(AnimalKind kind) => kind switch
        {
            AnimalKind.Sheep => 1,
            AnimalKind.Cattle => 2,
            AnimalKind.Goat => 1,
            _ => 0,
        };

        /// <summary>Grain an adult eats from the trough in a day when it finds no pasture.</summary>
        public static int GrainPerDay(AnimalKind kind) => kind == AnimalKind.Cattle ? 2 : 1;

        /// <summary>A grazed cell grows back to grass in this many days.</summary>
        public const int RegrowDays = 5;

        /// <summary>The bare ground of a grazed cell (stand-in for "short turf": see PENDENCIAS).</summary>
        public const ushort ShornGround = BlockIds.Dirt;

        /// <summary>What a kind grazes on: grass, and the goat also cold grass (and bushes: H4-3).</summary>
        public static bool Grazes(AnimalKind kind, ushort ground) =>
            ground == BlockIds.Grass || ground == BlockIds.GrassDark || (kind == AnimalKind.Goat && ground == BlockIds.ColdGrass);

        // ------------------------------------------------------------ C · cattle

        /// <summary>Seconds the shepherd takes to milk a cow; a cow gives one milk a day.</summary>
        public const float MilkSeconds = 10f;
        /// <summary>Milk goes off in two days, chest or not (only the ice box of H4-3 will keep it).</summary>
        public const float MilkSpoilPerDay = 0.5f;
        /// <summary>The cook's cheese: this much milk for one cheese.</summary>
        public const int CheeseMilk = 3;

        /// <summary>A grown ox fights back: its attack and health. Its defence is not in the spec:
        /// a wolf's (0.5).</summary>
        public const float OxAttack = 3f, OxHealth = 40f, OxDefense = 0.5f;

        /// <summary>Seconds to put an ox to the plough (or to a cart).</summary>
        public const float YokeSeconds = 10f;
        /// <summary>A farmer with an ox and a plough tills this many times faster.</summary>
        public const float PloughSpeed = 3f;

        // O boi na carroça (H2-2, ligado com a carroça com condutor).
        public const bool CartEnabled = true;
        public const int CartLoadDriver = 24, CartLoadDriverHarness = 32, CartLoadOx = 40, CartLoadOxHarness = 48;
        public const float CartPaceOx = 0.9f;
        /// <summary>Grain the ox eats a day on the road when it finds no grass at a stop; after this
        /// many days without, the cart goes at half its pace.</summary>
        public const int OxRoadGrain = 2, OxUnfedRoadDays = 2;
        public const float OxUnfedPace = 0.5f;
        /// <summary>An ox taken by orcs in an ambush (H2-3): Supply it is worth, days to rescue it alive.</summary>
        public const float OxStolenSupply = 30f;
        public const int OxRescueDays = 2;
    }

    /// <summary>Names a friendly animal (or guard wolf) gets from its keeper.</summary>
    public static class HerdNames
    {
        static readonly string[] s_names =
        {
            "Mimosa", "Estrela", "Malhada", "Pintada", "Flor", "Bolota", "Nuvem", "Canela", "Pipoca", "Fumaça",
            "Trovão", "Valente", "Lua", "Cacau", "Brisa", "Tição", "Faísca", "Pérola", "Jasmim", "Bigode",
            "Neblina", "Pingo", "Ventania", "Sereno", "Carvão", "Margarida", "Tufão", "Amora", "Pitanga", "Sombra",
        };

        public static int Count => s_names.Length;

        /// <summary>A name by its saved number (0: none).</summary>
        public static string Of(byte name) => name == 0 || name > s_names.Length ? "" : s_names[name - 1];

        /// <summary>A name number picked from a seed.</summary>
        public static byte Pick(uint seed) => (byte)(1 + math.hash(new uint2(seed, 0x9E37u)) % (uint)s_names.Length);

        /// <summary>A named animal or guard wolf of the village is gone: its keeper takes it hard
        /// ("Levaram" when sold or slaughtered, "Perdemos" when killed). Hook (H4-6): the dragon
        /// that carries off a pen animal or an ox from a cart calls this with killed.</summary>
        public static void Gone(EntityManager em, int keeperId, byte name, bool killed, int3? at = null)
        {
            if (name == 0) return;
            string text = killed ? $"Perdemos {Of(name)}." : $"Levaram {Of(name)}.";
            Entity keeper = keeperId != 0 ? ColonyLog.Find(em, keeperId) : Entity.Null;
            if (keeper != Entity.Null && em.Exists(keeper))
            {
                double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                Thoughts.Add(em, keeper, killed ? ThoughtKind.LostAnAnimal : ThoughtKind.AnimalTaken, now);
            }
            ColonyLog.Post(em, text, killed ? MessageKind.Danger : MessageKind.Villager, at);
        }
    }

    /// <summary>A grazed cell of a pen: bare until it grows back (and what it was).</summary>
    [InternalBufferCapacity(0)]
    public struct ShornCell : IBufferElementData
    {
        public int3 Cell;
        /// <summary>The day it is grass again.</summary>
        public int Back;
        public ushort Was;
    }

    /// <summary>The pasture of the pens: one count a pen a day (which cells get grazed), never a
    /// path for each animal.</summary>
    public static class Pasture
    {
        static bool HasWorld(EntityManager em)
        {
            using var a = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            using var b = em.CreateEntityQuery(typeof(VoxelWorldState));
            using var c = em.CreateEntityQuery(typeof(BlockRegistry));
            return !a.IsEmpty && !b.IsEmpty && !c.IsEmpty;
        }

        /// <summary>The grass cells of a pen (its ground, a block under the animals' feet) that are
        /// not bare; none where the ground is not loaded or there is no world (tests).</summary>
        public static void Grass(EntityManager em, Entity pen, in Pen p, NativeList<int3> cells)
        {
            cells.Clear();
            // Hook (H4-7): while snow or ash covers the ground, no pasture: grain only.
            if (HerdRules.GrazeCells(p.Kind) == 0 || !HasWorld(em)) return;
            VoxelReader reader = VoxelReader.Create(em);
            int3 corner = p.Min - new int3(0, 1, 0);
            if (!reader.IsLoaded(corner) || !reader.IsLoaded(corner + new int3(p.Size.x - 1, 0, p.Size.y - 1))) return;
            DynamicBuffer<ShornCell> shorn = em.HasBuffer<ShornCell>(pen) ? em.GetBuffer<ShornCell>(pen) : default;
            for (int x = 0; x < p.Size.x; x++)
            for (int z = 0; z < p.Size.y; z++)
            {
                int3 cell = corner + new int3(x, 0, z);
                // A cell that grew back this morning is grass, though its block changes only when the edit lands.
                bool fresh = false;
                if (shorn.IsCreated)
                    for (int i = 0; i < shorn.Length && !fresh; i++) fresh = shorn[i].Cell.Equals(cell) && shorn[i].Back == int.MinValue;
                if (!fresh && !HerdRules.Grazes(p.Kind, reader.Block(cell))) continue;
                bool bare = false;
                if (shorn.IsCreated)
                    for (int i = 0; i < shorn.Length && !bare; i++) bare = shorn[i].Cell.Equals(cell) && shorn[i].Back != int.MinValue;
                if (!bare) cells.Add(cell);
            }
        }

        /// <summary>Cells whose time has come grow back to grass. They stay listed until the next
        /// morning, marked fresh (Back = int.MinValue), so today's grazing sees them as grass.</summary>
        public static void Regrow(EntityManager em, Entity pen, int day)
        {
            if (!em.HasBuffer<ShornCell>(pen)) return;
            bool world = HasWorld(em);
            DynamicBuffer<ShornCell> shorn = em.GetBuffer<ShornCell>(pen);
            for (int i = shorn.Length - 1; i >= 0; i--)
            {
                ShornCell c = shorn[i];
                if (c.Back == int.MinValue) { shorn.RemoveAt(i); continue; } // grew back yesterday
                if (day < c.Back) continue;
                c.Back = int.MinValue;
                shorn[i] = c;
                if (world) VoxelWorldBootstrap.RequestEdit(em, c.Cell, c.Was);
            }
        }

        /// <summary>A cell grazed bare today.</summary>
        public static void Graze(EntityManager em, Entity pen, int3 cell, int day)
        {
            ushort was = VoxelReader.Create(em).Block(cell);
            DynamicBuffer<ShornCell> shorn = em.HasBuffer<ShornCell>(pen) ? em.GetBuffer<ShornCell>(pen) : em.AddBuffer<ShornCell>(pen);
            // Grazed again the morning it grew back: what it was is already known.
            for (int i = shorn.Length - 1; i >= 0; i--)
                if (shorn[i].Cell.Equals(cell)) { was = shorn[i].Was; shorn.RemoveAt(i); }
            shorn.Add(new ShornCell { Cell = cell, Back = day + HerdRules.RegrowDays, Was = was });
            VoxelWorldBootstrap.RequestEdit(em, cell, HerdRules.ShornGround);
        }

        /// <summary>A pen let go: its bare cells are grass again at once.</summary>
        public static void Restore(EntityManager em, Entity pen)
        {
            if (!em.HasBuffer<ShornCell>(pen)) return;
            bool world = HasWorld(em);
            foreach (ShornCell c in em.GetBuffer<ShornCell>(pen))
                if (world && c.Back != int.MinValue) VoxelWorldBootstrap.RequestEdit(em, c.Cell, c.Was);
        }

        /// <summary>Days of pasture left for the grazers in the pen: grass that remains ÷ what they eat a day
        /// (-1: nothing grazes there).</summary>
        public static float DaysLeft(in Pen p, int adults)
        {
            int eat = adults * HerdRules.GrazeCells(p.Kind);
            if (eat <= 0) return -1f;
            return p.Grass / (float)eat;
        }
    }

    /// <summary>Who is in a pen, counted once (EXTRA-1 A).</summary>
    public struct HerdCount
    {
        public int Males, Females, Young, Named;
        public int Heads => Males + Females + Young;
        public float Load => Males + Females + Young * HerdRules.YoungLoad;
        /// <summary>At least one grown male and one grown female.</summary>
        public bool Couple => Males > 0 && Females > 0;

        public static HerdCount Of(EntityManager em, Entity pen)
        {
            var c = new HerdCount();
            using var q = em.CreateEntityQuery(typeof(Animal));
            using var all = q.ToComponentDataArray<Animal>(Allocator.Temp);
            foreach (Animal a in all)
            {
                if (a.Pen != pen) continue;
                if (!a.Adult) c.Young++;
                else if (a.Female) c.Females++;
                else c.Males++;
                if (a.Name != 0) c.Named++;
            }
            return c;
        }

        /// <summary>Males the surplus keeps: the pen's own number, or by default one for every six females.</summary>
        public static int KeepMales(in Pen p, int females) =>
            p.KeepMales > 0 ? p.KeepMales : (females + HerdRules.FemalesPerMale - 1) / HerdRules.FemalesPerMale;
    }

    /// <summary>The ox and the plough (EXTRA-1 C): a farmer puts an ox chosen for the plough to it
    /// with a plough from the stock; the ox walks beside them while they till, three times as
    /// fast; at night it goes back to its pen and the plough is left by it, for the stock.</summary>
    public static class Ploughing
    {
        /// <summary>The ox a villager is working with, if any.</summary>
        public static Entity OxOf(EntityManager em, Entity villager)
        {
            if (villager == Entity.Null) return Entity.Null;
            using var q = em.CreateEntityQuery(typeof(Animal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
                if (em.GetComponentData<Animal>(e).Yoke == villager) return e;
            return Entity.Null;
        }

        /// <summary>How much faster a villager tills (with an ox at the plough by them).</summary>
        public static float TillSpeed(EntityManager em, Entity villager) =>
            OxOf(em, villager) != Entity.Null ? HerdRules.PloughSpeed : 1f;

        /// <summary>An ox free for the plough in a settlement: grown, chosen for it, not at work.</summary>
        public static Entity FreeOx(EntityManager em, Entity settlement)
        {
            using var q = em.CreateEntityQuery(typeof(Animal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Animal a = em.GetComponentData<Animal>(e);
                if (!a.IsOx || a.Use != OxUse.Plough || a.Yoke != Entity.Null || !em.Exists(a.Pen)) continue;
                if (settlement != Entity.Null && Settlements.Of(em, em.GetComponentData<Pen>(a.Pen).Centre) != settlement) continue; // do cercado (BASE-3)
                return e;
            }
            return Entity.Null;
        }

        /// <summary>Put to the plough (the plough is now on the ox).</summary>
        public static void Yoke(EntityManager em, Entity ox, Entity villager)
        {
            Animal a = em.GetComponentData<Animal>(ox);
            a.Yoke = villager;
            a.Plough = true;
            em.SetComponentData(ox, a);
        }

        /// <summary>Let go: the plough is left on the ground by the ox and the ox walks back to its pen.</summary>
        public static void Release(EntityManager em, Entity ox)
        {
            Animal a = em.GetComponentData<Animal>(ox);
            if (a.Plough) StockpileOps.Drop(em, Item.Plough, 1, (int3)math.floor(a.Position));
            a.Plough = false;
            a.Yoke = Entity.Null;
            em.SetComponentData(ox, a);
        }

        /// <summary>At night, or when the farmer is gone or no longer a farmer, every ox goes home.</summary>
        public static void ReleaseIdle(EntityManager em, bool night)
        {
            using var q = em.CreateEntityQuery(typeof(Animal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Animal a = em.GetComponentData<Animal>(e);
                if (a.Yoke == Entity.Null || a.Use == OxUse.Cart || a.Offered) continue; // o da oferenda (H4-6) segue quem o leva; o da carroça anda com o condutor
                bool farmer = em.Exists(a.Yoke) && em.HasComponent<Villager>(a.Yoke)
                    && em.GetComponentData<Villager>(a.Yoke).Profession == Profession.Farmer;
                if (night || !farmer || a.Use != OxUse.Plough) Release(em, e);
            }
        }

        /// <summary>The ox's use, as the player sets it (na carroça: o condutor o atrela na próxima saída, H2-2).</summary>
        public static bool SetUse(EntityManager em, Entity ox, OxUse use)
        {
            if (!em.HasComponent<Animal>(ox)) return false;
            Animal a = em.GetComponentData<Animal>(ox);
            if (!a.IsOx || (use == OxUse.Cart && !HerdRules.CartEnabled)) return false;
            if (a.Use == OxUse.Cart && use != OxUse.Cart) Carts.FreeOx(em, ox);
            if (a.Yoke != Entity.Null && use != OxUse.Plough) Release(em, ox);
            a = em.GetComponentData<Animal>(ox);
            a.Use = use;
            em.SetComponentData(ox, a);
            return true;
        }
    }

    /// <summary>Moving a herd to the next pen through the gate between them (EXTRA-1 B, rotation).</summary>
    public static class Rotation
    {
        public const byte Free = 0, NoGate = 1, GateShut = 2, NoPen = 3;

        public static string Why(byte blocked) => blocked switch
        {
            NoGate => "sem portão entre os cercados",
            GateShut => "portão fechado ou quebrado",
            NoPen => "sem outro cercado ao lado",
            _ => "",
        };

        /// <summary>The pen beside this one (touching, the fence between) of the same kind, and the
        /// gate in that fence, if any.</summary>
        public static Entity Neighbour(EntityManager em, Entity pen, out int3 gate, out byte blocked)
        {
            gate = default;
            blocked = NoPen;
            Pen p = em.GetComponentData<Pen>(pen);
            using var q = em.CreateEntityQuery(typeof(Pen));
            using var pens = q.ToEntityArray(Allocator.Temp);
            foreach (Entity other in pens)
            {
                if (other == pen) continue;
                Pen o = em.GetComponentData<Pen>(other);
                if (o.Kind != p.Kind || Pens.Gap(p, o) > 1) continue;
                blocked = NoGate;
                if (FindGate(em, p, o, out gate, out bool usable))
                {
                    blocked = usable ? Free : GateShut;
                    return other;
                }
                return other;
            }
            return Entity.Null;
        }

        /// <summary>A gate on the fence line between two pens one block apart.</summary>
        static bool FindGate(EntityManager em, in Pen a, in Pen b, out int3 gate, out bool usable)
        {
            gate = default;
            usable = false;
            int2 lo = math.max(a.Min.xz, b.Min.xz) - 1, hi = math.min(a.Min.xz + a.Size, b.Min.xz + b.Size);
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(e);
                if (part.Kind != PartKind.Gate) continue;
                int3 at = part.Anchor;
                if (math.abs(at.y - a.Min.y) > 1 || math.any(at.xz < lo) || math.any(at.xz > hi)) continue;
                if (a.Contains(at) || b.Contains(at)) continue;
                gate = at;
                usable = MechanicsSystem.IsBuilt(em, e);
                return true;
            }
            return false;
        }

        /// <summary>Send the herd of a pen to its neighbour: each animal walks through the gate.</summary>
        public static bool Move(EntityManager em, Entity from, Entity to, int3 gate)
        {
            if (!em.Exists(from) || !em.Exists(to)) return false;
            using var q = em.CreateEntityQuery(typeof(Animal));
            using var all = q.ToEntityArray(Allocator.Temp);
            bool any = false;
            foreach (Entity e in all)
            {
                Animal a = em.GetComponentData<Animal>(e);
                if (a.Pen != from || a.Yoke != Entity.Null) continue;
                a.Pen = to;
                a.Herding = true;
                a.Via = VillagerBody.Centre(gate);
                a.Target = a.Via;
                em.SetComponentData(e, a);
                any = true;
            }
            return any;
        }
    }
}
