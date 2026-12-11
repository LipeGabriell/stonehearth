using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Putting items into and taking them out of stockpile slots.</summary>
    public static class StockpileOps
    {
        public static int Space(DynamicBuffer<StockpileSlot> slots, Item item)
        {
            int space = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                StockpileSlot s = slots[i];
                if (s.Count == 0) space += Stockpile.SlotCapacity;
                else if (s.Item == item) space += Stockpile.SlotCapacity - s.Count;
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

        /// <summary>Fill stacks of the same item first, then empty slots. Returns how many went in.</summary>
        public static int Deposit(DynamicBuffer<StockpileSlot> slots, Item item, int count)
        {
            int left = count;
            for (int pass = 0; pass < 2 && left > 0; pass++)
            {
                for (int i = 0; i < slots.Length && left > 0; i++)
                {
                    StockpileSlot s = slots[i];
                    bool fits = pass == 0 ? s.Count > 0 && s.Item == item : s.Count == 0;
                    if (!fits) continue;
                    int put = math.min(left, Stockpile.SlotCapacity - s.Count);
                    if (put <= 0) continue;
                    s.Item = item;
                    s.Count += put;
                    slots[i] = s;
                    left -= put;
                }
            }
            return count - left;
        }

        public static int Withdraw(DynamicBuffer<StockpileSlot> slots, Item item, int count)
        {
            int left = count;
            for (int i = slots.Length - 1; i >= 0 && left > 0; i--)
            {
                StockpileSlot s = slots[i];
                if (s.Count == 0 || s.Item != item) continue;
                int take = math.min(left, s.Count);
                s.Count -= take;
                slots[i] = s;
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

        public static int SlotFor(DynamicBuffer<StockpileSlot> slots, Item item)
        {
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Count > 0 && slots[i].Item == item && slots[i].Count < Stockpile.SlotCapacity) return i;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Count == 0) return i;
            return -1;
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

        /// <summary>Drop items on the ground (merging with a pile of the same item in that voxel).</summary>
        public static Entity Drop(EntityManager em, Item item, int count, int3 cell)
        {
            if (count <= 0) return Entity.Null;
            using (var query = em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all)
                {
                    GroundItem g = em.GetComponentData<GroundItem>(e);
                    if (g.Item != item || !g.Cell.Equals(cell) || g.ReservedBy != Entity.Null) continue;
                    g.Count += count;
                    em.SetComponentData(e, g);
                    return e;
                }
            }
            Entity pile = em.CreateEntity(typeof(GroundItem));
            em.SetComponentData(pile, new GroundItem { Item = item, Count = count, Cell = cell });
            return pile;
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
        EntityQuery _stockpiles;

        protected override void OnCreate()
        {
            _stockpiles = GetEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            Colony.Ensure(EntityManager);
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            time.Seconds += dt;
            em.SetComponentData(colony, time);

            if (_stockpiles.IsEmpty) return;
            var stock = new ColonyStock();
            using NativeArray<Entity> piles = _stockpiles.ToEntityArray(Allocator.Temp);
            foreach (Entity pile in piles)
            {
                DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile, true);
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i].Count > 0) stock.Add(slots[i].Item, slots[i].Count);
            }
            em.SetComponentData(colony, stock);
        }
    }
}
