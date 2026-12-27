using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Burst;
using Unity.Jobs;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Putting items into and taking them out of stockpile slots.</summary>
    public static class StockpileOps
    {
        public static string PartBusy(EntityManager em, Entity part, bool removing)
        {
            if (!em.HasComponent<MechanicalPart>(part)) return "Objeto removido.";
            using var tasks = em.CreateEntityQuery(typeof(VillagerTask));
            using var jobs = tasks.ToComponentDataArray<VillagerTask>(Allocator.Temp);
            foreach (var job in jobs)
                if (job.Entity == part && job.Kind != TaskKind.None) return "Aguarde o morador terminar.";
            if (removing)
            {
                using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
                using var piles = q.ToEntityArray(Allocator.Temp);
                foreach (var e in piles)
                    if (em.GetComponentData<Stockpile>(e).Container == part)
                        foreach (var slot in em.GetBuffer<StockpileSlot>(e, true))
                            if (slot.Count > 0) return "Esvazie o recipiente primeiro.";
            }
            return null;
        }

        /// <summary>O que uma peça desmontada devolve ao estoque: a própria peça pronta, o vaso, a galhada do troféu.</summary>
        public static bool Stores(Item item) => ItemCatalog.IsFurniture(item) || item == Item.Vase || item == Item.WhiteAntler;

        public static string RemovePart(EntityManager em, Entity part, bool store)
        {
            string reason = PartBusy(em, part, true);
            if (reason != null) return reason;
            var p = em.GetComponentData<MechanicalPart>(part);
            if (p.Kind == PartKind.VillageHearth) return "A fogueira da vila não se desmonta.";
            if (p.Kind == PartKind.WeaponRack) Militia.Spill(em, part); // H2-6: as armas ficam no chão
            var bill = ObjectCosts.For(p.Kind, p.OpeningStyle);
            if (store)
            {
                if (!MechanicsSystem.IsBuilt(em, part) || !Stores(bill.Cost1))
                    return "Esta peça não cabe no estoque.";
                using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
                using var piles = q.ToEntityArray(Allocator.Temp);
                bool stored = false;
                foreach (var e in piles)
                {
                    var pile = em.GetComponentData<Stockpile>(e);
                    if (pile.Container == part || !pile.Accepts(bill.Cost1)) continue;
                    if (pile.Container != Entity.Null && (!em.Exists(pile.Container) ||
                        em.GetComponentData<MechanicalPart>(pile.Container).Kind == PartKind.MarketStall)) continue;
                    if (Deposit(em.GetBuffer<StockpileSlot>(e), bill.Cost1, 1, pile.PerSlot) != 1) continue;
                    stored = true;
                    break;
                }
                if (!stored) return "Sem espaço em um estoque que aceite esta peça.";
                if (em.HasComponent<PartQuality>(part))
                    FineStock.Add(FineStock.Of(em), bill.Cost1, em.GetComponentData<PartQuality>(part).Quality);
            }
            else if (!MechanicsSystem.IsBuilt(em, part))
            {
                var b = em.GetComponentData<ObjectBuild>(part);
                Drop(em, b.Cost1, b.Have1, p.Anchor, FlowCause.Moved);
                Drop(em, b.Cost2, b.Have2, p.Anchor, FlowCause.Moved);
            }
            MechanicsApi.Remove(em, part);
            return null;
        }

        // Sort only usable cells. Merge partial stacks while preserving age and value.
        public static void Organize(DynamicBuffer<StockpileSlot> slots, int capacity)
        {
            if (capacity <= 0) return;
            var stacks = new System.Collections.Generic.List<StockpileSlot>();
            foreach (var s in slots)
            {
                if (s.Count > capacity) return;
                if (s.Count > 0) stacks.Add(s);
            }
            stacks.Sort((a,b) => a.Item != b.Item ? a.Item.CompareTo(b.Item) : b.Spoil.CompareTo(a.Spoil));
            int write = 0, previous = -1;
            foreach (var stack in stacks)
            {
                var remaining = stack;
                if (previous >= 0 && slots[previous].Item == stack.Item)
                {
                    var s = slots[previous];
                    int take = math.min(capacity - s.Count, stack.Count);
                    s.Spoil = (s.Spoil * s.Count + stack.Spoil * take) / (s.Count + take);
                    s.UnitCost = (s.UnitCost * s.Count + stack.UnitCost * take) / (s.Count + take);
                    s.Count += take;
                    slots[previous] = s;
                    remaining.Count -= take;
                }
                if (remaining.Count == 0) continue;
                while (slots[write].Outside) write++;
                previous = write;
                slots[write++] = remaining;
            }
            for (; write < slots.Length; write++) if (!slots[write].Outside) slots[write] = default;
        }

        public static int Space(DynamicBuffer<StockpileSlot> slots, Item item, int perSlot = Stockpile.SlotCapacity)
        {
            int space = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                StockpileSlot s = slots[i];
                if (s.Count == 0) space += perSlot;
                else if (s.Count > 0 && s.Item == item) space += math.max(0, perSlot - s.Count);
            }
            return space;
        }

        public static int Count(DynamicBuffer<StockpileSlot> slots, Item item)
        {
            int n = 0;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Count > 0 && slots[i].Item == item) n += slots[i].Count;
            return n;
        }

        public static float AverageUnitCost(DynamicBuffer<StockpileSlot> slots, Item item)
        {
            int count = 0;
            float total = 0f;
            for (int i = 0; i < slots.Length; i++)
            {
                StockpileSlot slot = slots[i];
                if (slot.Count <= 0 || slot.Item != item) continue;
                total += (slot.UnitCost > 0f ? slot.UnitCost : ItemCatalog.Value(item)) * slot.Count;
                count += slot.Count;
            }
            return count > 0 ? total / count : ItemCatalog.Value(item);
        }

        /// <summary>Fill stacks of the same item first, then empty slots. Returns how many went in.</summary>
        public static int Deposit(DynamicBuffer<StockpileSlot> slots, Item item, int count, int perSlot = Stockpile.SlotCapacity, float unitCost = -1f)
        {
            int left = count;
            if (unitCost < 0f) unitCost = ItemCatalog.Value(item);
            for (int pass = 0; pass < 2 && left > 0; pass++)
            {
                for (int i = 0; i < slots.Length && left > 0; i++)
                {
                    StockpileSlot s = slots[i];
                    bool fits = pass == 0 ? s.Count > 0 && s.Item == item : s.Count == 0;
                    if (!fits) continue;
                    int put = math.min(left, perSlot - s.Count);
                    if (put <= 0) continue;
                    // What comes in is fresh: the stack's age is mixed by count.
                    s.Spoil = s.Count > 0 ? s.Spoil * s.Count / (s.Count + put) : 0f;
                    s.UnitCost = s.Count > 0 ? (s.UnitCost * s.Count + unitCost * put) / (s.Count + put) : unitCost;
                    s.Item = item;
                    s.Count += put;
                    slots[i] = s;
                    left -= put;
                }
            }
            return count - left;
        }

        /// <summary>Take items out, the oldest stack first (food that would spoil soonest is eaten first).</summary>
        public static int Withdraw(DynamicBuffer<StockpileSlot> slots, Item item, int count)
        {
            int left = count;
            while (left > 0)
            {
                int best = -1;
                for (int i = slots.Length - 1; i >= 0; i--)
                {
                    StockpileSlot c = slots[i];
                    if (c.Count <= 0 || c.Item != item) continue;
                    if (best < 0 || c.Spoil > slots[best].Spoil) best = i;
                }
                if (best < 0) break;
                StockpileSlot s = slots[best];
                int take = math.min(left, s.Count);
                s.Count -= take;
                if (s.Count == 0) s.Spoil = 0f;
                slots[best] = s;
                left -= take;
            }
            return count - left;
        }

        /// <summary>A slot index holding the item (or with room for it), -1 if none.</summary>
        public static int SlotWith(DynamicBuffer<StockpileSlot> slots, Item item)
        {
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Count > 0 && slots[i].Item == item) return i;
            return -1;
        }

        public static int SlotFor(DynamicBuffer<StockpileSlot> slots, Item item, int perSlot = Stockpile.SlotCapacity)
        {
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Count > 0 && slots[i].Item == item && slots[i].Count < perSlot) return i;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Count == 0) return i;
            return -1;
        }

        /// <summary>The storage of a chest or crate standing at an anchor.</summary>
        public static Entity CreateContainer(EntityManager em, Entity container, int3 anchor, int perSlot, bool protect, int slotCount = 1)
        {
            Entity e = Create(em, anchor, new int2(math.max(1, slotCount), 1));
            em.SetName(e, "Container");
            Stockpile sp = em.GetComponentData<Stockpile>(e);
            sp.SlotLimit = perSlot;
            sp.Container = container;
            sp.Protected = protect;
            em.SetComponentData(e, sp);
            return e;
        }

        public static Entity Create(EntityManager em, int3 min, int2 size)
        {
            Entity e = em.CreateEntity(typeof(Stockpile), typeof(StockpileSlot));
            em.SetName(e, "Stockpile");
            em.SetComponentData(e, new Stockpile { Min = min, Size = size });
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(e);
            slots.ResizeUninitialized(size.x * size.y);
            for (int i = 0; i < slots.Length; i++) slots[i] = default;
            return e;
        }

        /// <summary>Drop items on the ground (merging with a pile of the same item in that voxel, which
        /// keeps waiting since it was first left). from: H3-5 B, de onde veio.</summary>
        public static Entity Drop(EntityManager em, Item item, int count, int3 cell, FlowCause from = FlowCause.None)
        {
            if (count <= 0) return Entity.Null;
            using (var query = em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all)
                {
                    GroundItem g = em.GetComponentData<GroundItem>(e);
                    if (g.Item != item || !g.Cell.Equals(cell) || g.ReservedBy != Entity.Null) continue;
                    if (count > g.Count) g.From = from;
                    g.Count += count;
                    em.SetComponentData(e, g);
                    return e;
                }
            }
            Entity pile = em.CreateEntity(typeof(GroundItem));
            em.SetComponentData(pile, new GroundItem { Item = item, Count = count, Cell = cell, From = from, WaitingSince = Clock(em) });
            return pile;
        }

        static double Clock(EntityManager em)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<WorldTime>());
            return q.CalculateEntityCount() == 1 ? q.GetSingleton<WorldTime>().Seconds : 0;
        }
    }

    // Each worker owns the totals for one pile. Refuse outside cells and apply both halves of
    // its filter once, so a thousand ground stacks need only a thousand bit tests.
    struct PileTotals
    {
        public ColonyStock Stock;
        public int Capacity, Used;
        public ulong Room, Room2, Room3, Room4;

        public static PileTotals Count(in Stockpile pile, DynamicBuffer<StockpileSlot> slots)
        {
            var result = new PileTotals();
            int per = pile.PerSlot;
            for (int i = 0; i < slots.Length; i++)
            {
                StockpileSlot slot = slots[i];
                if (slot.Outside) continue;
                result.Capacity += per;
                if (slot.Count == 0)
                {
                    result.Room = result.Room2 = result.Room3 = result.Room4 = ulong.MaxValue;
                    continue;
                }
                result.Used += slot.Count;
                result.Stock.Add(slot.Item, slot.Count);
                if (slot.Count >= per) continue;
                int id = (int)slot.Item;
                if (id < 64) result.Room |= 1ul << id;
                else if (id < 128) result.Room2 |= 1ul << (id - 64);
                else if (id < 192) result.Room3 |= 1ul << (id - 128);
                else result.Room4 |= 1ul << (id - 192);
            }
            if (!pile.TakesAll)
            {
                result.Room &= pile.Allowed;
                result.Room2 &= pile.Allowed2;
                result.Room3 &= pile.Allowed3;
                result.Room4 &= pile.Allowed4;
            }
            return result;
        }
    }

    [BurstCompile]
    struct CountPilesJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Entity> Piles;
        [ReadOnly] public ComponentLookup<Stockpile> Data;
        [ReadOnly] public BufferLookup<StockpileSlot> Slots;
        [WriteOnly] public NativeArray<PileTotals> Totals;

        public void Execute(int i)
        {
            Entity e = Piles[i];
            Totals[i] = PileTotals.Count(Data[e], Slots[e]);
        }
    }

    /// <summary>
    /// Keeps the colony's stock counts equal to what lies in its stockpiles (when there are any),
    /// and advances the game clock.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(ConstructionSystem))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial class StockSystem : SystemBase
    {
        EntityQuery _stockpiles, _ground, _parts;

        /// <summary>Slots and what each holds of a chest or a crate.</summary>
        public static bool IsContainer(PartKind kind) => kind == PartKind.Chest || kind == PartKind.Crate || kind == PartKind.MarketStall;
        public const int ChestPerSlot = 16, CratePerSlot = 12, StallPerSlot = 6;

        /// <summary>
        /// Chests and crates are stockpiles of one slot: a built one gets its storage, and one
        /// that is gone (taken down) leaves what it held on the ground where it stood.
        /// </summary>
        void SyncContainers(EntityManager em)
        {
            var linked = new System.Collections.Generic.HashSet<Entity>();
            using (NativeArray<Entity> piles = _stockpiles.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity pile in piles)
                {
                    Stockpile sp = em.GetComponentData<Stockpile>(pile);
                    if (sp.Container == Entity.Null) continue;
                    if (em.Exists(sp.Container) && em.HasComponent<MechanicalPart>(sp.Container)) { linked.Add(sp.Container); continue; }
                    foreach (StockpileSlot slot in em.GetBuffer<StockpileSlot>(pile))
                        if (slot.Count > 0) StockpileOps.Drop(em, slot.Item, slot.Count, sp.Min, FlowCause.Moved);
                    em.DestroyEntity(pile);
                }
            }
            using NativeArray<Entity> parts = _parts.ToEntityArray(Allocator.Temp);
            foreach (Entity part in parts)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(part);
                if (!IsContainer(p.Kind) || linked.Contains(part) || !MechanicsSystem.IsBuilt(em, part)) continue;
                Entity made = StockpileOps.CreateContainer(em, part, p.Anchor,
                    p.Kind == PartKind.Chest ? ChestPerSlot : p.Kind == PartKind.MarketStall ? StallPerSlot : CratePerSlot,
                    p.Kind == PartKind.Chest, p.Kind == PartKind.MarketStall ? 8 : 1);
                if (p.Kind == PartKind.MarketStall)
                {
                    // A stall takes what travellers like (dishes, bread, furniture) first; the player can change it.
                    Stockpile stall = em.GetComponentData<Stockpile>(made);
                    stall.Allowed = Travellers.ForSale;
                    stall.Priority = 4;
                    em.SetComponentData(made, stall);
                }
            }
        }
        readonly SettlementMap _map = new SettlementMap();
        ColonyStock[] _counts = new ColonyStock[1];
        bool[] _counted = new bool[1];

        /// <summary>Index of the settlement a spot is in: 0 the village, then the map's outposts.</summary>
        int PlaceOf(int3 cell)
        {
            Entity owner = _map.Of(cell);
            for (int i = 0; i < _map.OutpostCount; i++) if (_map.Outpost(i) == owner) return i + 1;
            return 0;
        }

        /// <summary>When "no room for" was last posted per item (game seconds): at most once a day.</summary>
        readonly System.Collections.Generic.Dictionary<Item, double> _warned = new System.Collections.Generic.Dictionary<Item, double>();

        protected override void OnCreate()
        {
            _stockpiles = GetEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            _ground = GetEntityQuery(typeof(GroundItem));
            _parts = GetEntityQuery(typeof(MechanicalPart));
            Colony.Ensure(EntityManager);
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            ColonyClock clock = em.GetComponentData<ColonyClock>(colony);
            float dt = clock.DeltaTime(SystemAPI.Time.DeltaTime);
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            time.Seconds += dt * clock.EffectiveCalendarRate;
            em.SetComponentData(colony, time);

            SyncContainers(em);
            Settlements.SyncVillage(em, colony);
            if (_stockpiles.IsEmpty) return;
            _map.Refresh(em);
            // One count per settlement (BASE-3), the village's first: each holds what lies in its
            // own piles (a settlement with none keeps the count it has).
            int places = _map.OutpostCount + 1;
            if (_counts.Length < places) { _counts = new ColonyStock[places]; _counted = new bool[places]; }
            System.Array.Clear(_counted, 0, places);
            var status = new StorageStatus();
            bool parallel = _stockpiles.CalculateEntityCount() >= 32;
            Allocator lifetime = parallel ? Allocator.TempJob : Allocator.Temp;
            using NativeArray<Entity> piles = _stockpiles.ToEntityArray(lifetime);
            using var totals = new NativeArray<PileTotals>(parallel ? piles.Length : 0, lifetime, NativeArrayOptions.UninitializedMemory);
            JobHandle counts = default;
            if (parallel)
            {
                counts = new CountPilesJob
                {
                    Piles = piles, Data = GetComponentLookup<Stockpile>(true),
                    Slots = GetBufferLookup<StockpileSlot>(true), Totals = totals
                }.Schedule(piles.Length, 8, Dependency);
            }
            using var ground = _ground.ToComponentDataArray<GroundItem>(Allocator.Temp);
            counts.Complete();
            ulong room = 0, room2 = 0, room3 = 0, room4 = 0;
            for (int i = 0; i < piles.Length; i++)
            {
                Entity e = piles[i];
                var sum = parallel ? totals[i] : PileTotals.Count(em.GetComponentData<Stockpile>(e), em.GetBuffer<StockpileSlot>(e, true));
                status.Capacity += sum.Capacity;
                status.Used += sum.Used;
                room |= sum.Room;
                room2 |= sum.Room2;
                room3 |= sum.Room3;
                room4 |= sum.Room4;
                int place = _map.Single ? 0 : PlaceOf(em.GetComponentData<Stockpile>(e).Min);
                if (!_counted[place]) { _counts[place] = sum.Stock; _counted[place] = true; }
                else if (sum.Used > 0)
                    for (int k = 0; k < ColonyStock.ItemCount; k++)
                    {
                        int n = sum.Stock.Get((Item)k);
                        if (n != 0) _counts[place].Add((Item)k, n);
                    }
            }
            for (int p = 0; p < places; p++)
            {
                if (!_counted[p]) continue;
                Entity place = p == 0 ? colony : _map.Outpost(p - 1);
                em.SetComponentData(place, _counts[p]);
                StockFlows.Reconcile(em, place, _counts[p], time); // H3-5 B: o que ninguém anotou
            }

            foreach (GroundItem g in ground)
            {
                int id = (int)g.Item;
                if (id >= ColonyStock.ItemCount || status.IsFullFor(g.Item)) continue;
                ulong bit = 1ul << (id & 63);
                if (((id < 64 ? room : id < 128 ? room2 : id < 192 ? room3 : room4) & bit) != 0) continue;
                if (id < 64) status.FullFor |= bit;
                else if (id < 128) status.FullFor2 |= bit;
                else if (id < 192) status.FullFor3 |= bit;
                else status.FullFor4 |= bit;
                if (!_warned.TryGetValue(g.Item, out double last) || time.Seconds - last >= WorldTime.DayLength)
                {
                    _warned[g.Item] = time.Seconds;
                    ColonyLog.Post(em, $"Sem lugar para {ItemCatalog.Name(g.Item).ToLowerInvariant()}: faça mais estoque.", MessageKind.Work, g.Cell);
                }
            }
            if (em.HasComponent<StorageStatus>(colony)) em.SetComponentData(colony, status);
            else em.AddComponentData(colony, status);
        }
    }
}
