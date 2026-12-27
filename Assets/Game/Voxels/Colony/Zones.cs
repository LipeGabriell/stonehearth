using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// The zones drawn on the ground (stockpiles, fields, pens): made where there is ground and no
    /// other zone, joined, and taken away. A stockpile's or a field's rectangle may have cells that
    /// are no part of it (StockpileSlot.Outside, CropStage.Outside): where the ground falls away or
    /// rises, and round the corner of two joined ones.
    /// </summary>
    public static class Zones
    {
        static readonly int2[] Sides = { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) };

        /// <summary>Firm, dry ground under this cell (feet level) and nothing solid in it.</summary>
        public static bool HasGround(ref VoxelReader w, int3 cell)
        {
            int3 below = cell - new int3(0, 1, 0);
            return w.IsSolid(below) && !ConstructionSystem.IsTreeBlock(w.Block(below)) && !w.IsSolid(cell) && w.Water(cell) == 0;
        }

        /// <summary>Which cells of a rectangle (feet level) a new zone can take, row by row from min.</summary>
        public static bool[] Free(EntityManager em, int3 min, int2 size, bool overObjects = false)
        {
            VoxelReader w = VoxelReader.Create(em);
            var free = new bool[size.x * size.y];
            // O cercado fica por cima de móveis, mas não da cerca, nem da que ainda está só marcada.
            MechanicsState state = overObjects ? MechanicsApi.State(em) : default;
            for (int i = 0; i < free.Length; i++)
            {
                int3 cell = min + new int3(i % size.x, 0, i / size.x);
                free[i] = HasGround(ref w, cell) && (overObjects ? !Enclosures.IsFence(em, state, cell) : !w.HasObject(cell));
            }
            void Take(int3 zoneMin, int2 zoneSize, System.Func<int, bool> inside)
            {
                if (zoneMin.y != min.y) return;
                int2 lo = math.max(zoneMin.xz, min.xz), hi = math.min(zoneMin.xz + zoneSize, min.xz + size);
                for (int z = lo.y; z < hi.y; z++)
                for (int x = lo.x; x < hi.x; x++)
                    if (inside(x - zoneMin.x + (z - zoneMin.z) * zoneSize.x)) free[x - min.x + (z - min.z) * size.x] = false;
            }
            using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Stockpile p = em.GetComponentData<Stockpile>(e);
                    if (p.Container != Entity.Null) continue;
                    DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(e, true);
                    Take(p.Min, p.Size, i => !slots[i].Outside);
                }
            using (var q = em.CreateEntityQuery(typeof(Field), typeof(FieldCell)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Field f = em.GetComponentData<Field>(e);
                    DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(e, true);
                    Take(f.Min + new int3(0, 1, 0), f.Size, i => cells[i].Stage != CropStage.Outside);
                }
            using (var q = em.CreateEntityQuery(typeof(Pen)))
            using (var all = q.ToComponentDataArray<Pen>(Allocator.Temp))
                foreach (Pen p in all) Take(p.Min, p.Size, _ => true);
            return free;
        }

        /// <summary>Cut a rectangle down to the cells that are free; false when none is.</summary>
        static bool Trim(ref int3 min, ref int2 size, ref bool[] free)
        {
            int2 lo = new int2(int.MaxValue), hi = new int2(int.MinValue);
            for (int i = 0; i < free.Length; i++)
            {
                if (!free[i]) continue;
                var at = new int2(i % size.x, i / size.x);
                lo = math.min(lo, at);
                hi = math.max(hi, at);
            }
            if (lo.x > hi.x) return false;
            int2 cut = hi - lo + 1;
            var kept = new bool[cut.x * cut.y];
            for (int i = 0; i < kept.Length; i++) kept[i] = free[lo.x + i % cut.x + (lo.y + i / cut.x) * size.x];
            min += new int3(lo.x, 0, lo.y);
            size = cut;
            free = kept;
            return true;
        }

        /// <summary>A stockpile on the free cells of a rectangle (feet level); Null when there are none.</summary>
        public static Entity CreateStockpile(EntityManager em, int3 min, int2 size)
        {
            bool[] free = Free(em, min, size);
            if (!Trim(ref min, ref size, ref free)) return Entity.Null;
            Entity e = StockpileOps.Create(em, min, size);
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(e);
            for (int i = 0; i < slots.Length; i++)
                if (!free[i]) slots[i] = StockpileSlot.NoCell;
            return e;
        }

        /// <summary>A field on the free cells of a rectangle (feet level); Null when there are none.</summary>
        public static Entity CreateField(EntityManager em, int3 min, int2 size, Crop crop)
        {
            bool[] free = Free(em, min, size);
            if (!Trim(ref min, ref size, ref free)) return Entity.Null;
            Entity e = NewField(em, new Field { Min = min - new int3(0, 1, 0), Size = size, Crop = crop });
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(e);
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new FieldCell { Stage = free[i] ? CropStage.Untilled : CropStage.Outside };
            return e;
        }

        static Entity NewField(EntityManager em, Field field)
        {
            Entity e = em.CreateEntity(typeof(Field), typeof(FieldCell));
            em.SetName(e, "Field");
            em.SetComponentData(e, field);
            em.GetBuffer<FieldCell>(e).ResizeUninitialized(field.Size.x * field.Size.y);
            return e;
        }

        /// <summary>Por que um cercado deste bicho não cabe nesta área.</summary>
        public enum PenError : byte { None, TooSmall, Taken }

        /// <summary>O que o cursor diz antes de soltar: o lado mínimo do bicho, e chão plano e livre na área toda.</summary>
        public static PenError PenProblem(EntityManager em, int3 min, int2 size, AnimalKind kind)
        {
            if (math.any(size < HerdRules.SmallestSide(kind))) return PenError.TooSmall;
            foreach (bool free in Free(em, min, size, overObjects: true)) if (!free) return PenError.Taken;
            return PenError.None;
        }

        /// <summary>Dentro de uma cerca fechada, a zona é o cercado inteiro: o chão que ela fecha em volta desta célula
        /// (altura dos pés). False sem cerca fechada, ou se já há um cercado ali.</summary>
        public static bool FencedGround(EntityManager em, int3 cell, out int3 min, out int2 size) =>
            Enclosures.Find(em, cell, out min, out size) == Enclosures.Result.Closed && Enclosures.PenAt(em, cell) == Entity.Null;

        /// <summary>A pen on a rectangle (feet level), which must be free all over since its animals
        /// walk anywhere in it; Null when it is not.</summary>
        public static Entity CreatePen(EntityManager em, int3 min, int2 size, AnimalKind kind)
        {
            if (PenProblem(em, min, size, kind) != PenError.None) return Entity.Null;
            return Pens.Found(em, min, size, kind);
        }

        /// <summary>The open stockpile on this cell (feet level), or Null.</summary>
        public static Entity StockpileAt(EntityManager em, int3 cell)
        {
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Stockpile p = em.GetComponentData<Stockpile>(e);
                if (p.Container == Entity.Null && p.Contains(cell) && !em.GetBuffer<StockpileSlot>(e, true)[p.SlotAt(cell)].Outside) return e;
            }
            return Entity.Null;
        }

        /// <summary>The field on this cell (feet level), or Null.</summary>
        public static Entity FieldAt(EntityManager em, int3 cell)
        {
            using var q = em.CreateEntityQuery(typeof(Field), typeof(FieldCell));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Field f = em.GetComponentData<Field>(e);
                int2 at = cell.xz - f.Min.xz;
                if (cell.y != f.Min.y + 1 || math.any(at < 0) || math.any(at >= f.Size)) continue;
                if (em.GetBuffer<FieldCell>(e, true)[at.x + at.y * f.Size.x].Stage != CropStage.Outside) return e;
            }
            return Entity.Null;
        }

        /// <summary>Another stockpile on the same level that shares a side with this one, or Null.</summary>
        public static Entity StockpileBeside(EntityManager em, Entity pile)
        {
            Stockpile p = em.GetComponentData<Stockpile>(pile);
            if (p.Container != Entity.Null) return Entity.Null;
            int count = em.GetBuffer<StockpileSlot>(pile, true).Length;
            for (int i = 0; i < count; i++)
            {
                if (em.GetBuffer<StockpileSlot>(pile, true)[i].Outside) continue;
                foreach (int2 side in Sides)
                {
                    Entity other = StockpileAt(em, p.SlotCell(i) + new int3(side.x, 0, side.y));
                    if (other != Entity.Null && other != pile) return other;
                }
            }
            return Entity.Null;
        }

        /// <summary>Another field on the same level that shares a side with this one, or Null.</summary>
        public static Entity FieldBeside(EntityManager em, Entity field)
        {
            Field f = em.GetComponentData<Field>(field);
            int count = em.GetBuffer<FieldCell>(field, true).Length;
            for (int i = 0; i < count; i++)
            {
                if (em.GetBuffer<FieldCell>(field, true)[i].Stage == CropStage.Outside) continue;
                foreach (int2 side in Sides)
                {
                    Entity other = FieldAt(em, f.Ground(i) + new int3(side.x, 1, side.y));
                    if (other != Entity.Null && other != field) return other;
                }
            }
            return Entity.Null;
        }

        /// <summary>Two stockpiles made one, with the first one's settings. A new entity: whoever was
        /// on the way to a slot of the old ones looks again.</summary>
        public static Entity JoinStockpiles(EntityManager em, Entity first, Entity second)
        {
            Stockpile a = em.GetComponentData<Stockpile>(first), b = em.GetComponentData<Stockpile>(second);
            Stockpile joined = a;
            joined.Min = math.min(a.Min, b.Min);
            joined.Size = math.max(a.Min.xz + a.Size, b.Min.xz + b.Size) - joined.Min.xz;
            Entity e = StockpileOps.Create(em, joined.Min, joined.Size);
            em.SetComponentData(e, joined);
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(e);
            for (int i = 0; i < slots.Length; i++) slots[i] = StockpileSlot.NoCell;
            foreach ((Entity from, Stockpile p) in new[] { (first, a), (second, b) })
            {
                DynamicBuffer<StockpileSlot> old = em.GetBuffer<StockpileSlot>(from, true);
                for (int i = 0; i < old.Length; i++)
                    if (!old[i].Outside) slots[joined.SlotAt(p.SlotCell(i))] = old[i];
            }
            em.DestroyEntity(first);
            em.DestroyEntity(second);
            return e;
        }

        /// <summary>Two fields made one, growing what the first one grows.</summary>
        public static Entity JoinFields(EntityManager em, Entity first, Entity second)
        {
            Field a = em.GetComponentData<Field>(first), b = em.GetComponentData<Field>(second);
            Field joined = a;
            joined.Min = math.min(a.Min, b.Min);
            joined.Size = math.max(a.Min.xz + a.Size, b.Min.xz + b.Size) - joined.Min.xz;
            if (b.Crop != a.Crop) SetCrop(em, second, a.Crop);
            Entity e = NewField(em, joined);
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(e);
            for (int i = 0; i < cells.Length; i++) cells[i] = new FieldCell { Stage = CropStage.Outside };
            foreach ((Entity from, Field f) in new[] { (first, a), (second, b) })
            {
                DynamicBuffer<FieldCell> old = em.GetBuffer<FieldCell>(from, true);
                for (int i = 0; i < old.Length; i++)
                {
                    int2 at = f.Ground(i).xz - joined.Min.xz;
                    if (old[i].Stage != CropStage.Outside) cells[at.x + at.y * joined.Size.x] = old[i];
                }
            }
            em.DestroyEntity(first);
            em.DestroyEntity(second);
            return e;
        }

        /// <summary>Change what a field grows: what was growing or ripe is lost and sown again.</summary>
        public static void SetCrop(EntityManager em, Entity field, Crop crop)
        {
            Field f = em.GetComponentData<Field>(field);
            if (f.Crop == crop) return;
            f.Crop = crop;
            em.SetComponentData(field, f);
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(field);
            for (int i = 0; i < cells.Length; i++)
                if (cells[i].Stage == CropStage.Growing || cells[i].Stage == CropStage.Ripe) cells[i] = new FieldCell { Stage = CropStage.Tilled };
        }

        /// <summary>Take a stockpile away: what it held stays lying on the ground.</summary>
        public static void RemoveStockpile(EntityManager em, Entity pile)
        {
            Stockpile p = em.GetComponentData<Stockpile>(pile);
            using NativeArray<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile).ToNativeArray(Allocator.Temp);
            em.DestroyEntity(pile);
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Count > 0) StockpileOps.Drop(em, slots[i].Item, slots[i].Count, p.SlotCell(i), FlowCause.Moved);
            // With no stockpile StockSystem stops counting a settlement: the last count would stand for ever.
            var map = new SettlementMap();
            map.Refresh(em);
            Entity owner = map.Of(p.Min);
            using var left = em.CreateEntityQuery(typeof(Stockpile));
            using (var rest = left.ToComponentDataArray<Stockpile>(Allocator.Temp))
                foreach (Stockpile other in rest)
                    if (map.Of(other.Min) == owner) return;
            Settlements.SetStock(em, owner, default);
            if (!left.IsEmpty) return;
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<StorageStatus>(colony)) em.SetComponentData(colony, default(StorageStatus));
        }

        /// <summary>Take a field away: its crops go and the tilled earth is plain earth again.</summary>
        public static void RemoveField(EntityManager em, Entity field)
        {
            Field f = em.GetComponentData<Field>(field);
            VoxelReader w = VoxelReader.Create(em);
            int count = em.GetBuffer<FieldCell>(field, true).Length;
            for (int i = 0; i < count; i++)
                if (em.GetBuffer<FieldCell>(field, true)[i].Stage != CropStage.Outside && w.Block(f.Ground(i)) == BlockIds.Farmland)
                    VoxelWorldBootstrap.RequestEdit(em, f.Ground(i), BlockIds.Dirt);
            em.DestroyEntity(field);
        }
    }
}
