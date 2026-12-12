using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// The market stall's sides. Its front (+z in its own frame) is always the counter; each of the
    /// other three sides is open (a way in) or closed with a shelf, a bit per side in
    /// MechanicalPart.Closed, in the stall's own frame (so turning the stall turns its sides), like
    /// the gearbox's. Close both sides and only the back is open; close one and it stands in a
    /// corner; stalls side by side make a little market. An old stall (nothing closed) has the
    /// counter only, as before.
    ///
    /// Whoever comes to it (to stock it, to buy, to sell) stands just outside an open side, the
    /// corners beside an open side counting too; the seller steps in to the middle and sells there.
    /// </summary>
    public static class Stalls
    {
        /// <summary>The counter's side, in the stall's frame (+z).</summary>
        public const byte Front = 2;
        /// <summary>The sides that can be open or shelved, in the stall's frame: +x, -x and the back.</summary>
        public static readonly byte[] Sides = { 0, 4, 6 };

        public static bool HasShelf(in MechanicalPart p, byte localSide) =>
            localSide != Front && (p.Closed & (1 << localSide)) != 0;

        public static bool IsOpen(in MechanicalPart p, byte localSide) =>
            localSide != Front && localSide < 8 && (localSide & 1) == 0 && !HasShelf(p, localSide);

        /// <summary>A side of the stall, in its frame, as a step in the world.</summary>
        public static int3 Outward(in MechanicalPart p, byte localSide) =>
            Directions.Offset(Directions.Rotate(localSide, p.Orientation));

        /// <summary>The stall's ground cells: their smallest and largest corner.</summary>
        static void Bounds(in MechanicalPart p, out int3 lo, out int3 hi)
        {
            var cells = new NativeList<int3>(16, Allocator.Temp);
            PartCatalog.Footprint(p.Kind, p.Anchor, p.Orientation, cells);
            lo = new int3(int.MaxValue, p.Anchor.y, int.MaxValue);
            hi = new int3(int.MinValue, p.Anchor.y, int.MinValue);
            foreach (int3 c in cells)
            {
                if (c.y != p.Anchor.y) continue;
                lo = math.min(lo, c);
                hi = math.max(hi, c);
            }
            cells.Dispose();
            if (lo.x > hi.x) { lo = hi = p.Anchor; }
        }

        /// <summary>Its middle cell, where the seller stands.</summary>
        public static int3 Middle(in MechanicalPart p)
        {
            Bounds(p, out int3 lo, out int3 hi);
            return new int3((lo.x + hi.x) / 2, p.Anchor.y, (lo.z + hi.z) / 2);
        }

        /// <summary>
        /// The places to stand to use the stall: just outside each open side, and the corners
        /// beside an open side (diagonally from the stall's corner), where a villager can stand.
        /// Nearest the middle first.
        /// </summary>
        public static void Entrances(EntityManager em, ref VoxelReader w, Entity stall, List<int3> spots)
        {
            spots.Clear();
            MechanicalPart p = em.GetComponentData<MechanicalPart>(stall);
            Bounds(p, out int3 lo, out int3 hi);
            NativeHashMap<int3, Entity> occupied = MechanicsApi.State(em).Occupancy;
            var seen = new HashSet<int3>();
            foreach (byte side in Sides)
            {
                if (!IsOpen(p, side)) continue;
                int3 o = Outward(p, side);
                // Along the side, one past each end (the corners).
                int3 along = o.x != 0 ? new int3(0, 0, 1) : new int3(1, 0, 0);
                int3 start = o.x > 0 ? new int3(hi.x + 1, lo.y, lo.z) : o.x < 0 ? new int3(lo.x - 1, lo.y, lo.z)
                           : o.z > 0 ? new int3(lo.x, lo.y, hi.z + 1) : new int3(lo.x, lo.y, lo.z - 1);
                int length = o.x != 0 ? hi.z - lo.z : hi.x - lo.x;
                for (int i = -1; i <= length + 1; i++)
                for (int dy = 0; dy >= -1; dy--) // level with it, or a step down
                {
                    int3 feet = start + along * i + new int3(0, dy, 0);
                    if (!seen.Add(feet)) continue;
                    if (!Free(occupied, feet) || !Nav.IsWalkable(ref w, feet)) continue;
                    spots.Add(feet);
                }
            }
            int3 middle = Middle(p);
            spots.Sort((a, b) => math.lengthsq(a - middle).CompareTo(math.lengthsq(b - middle)));
        }

        static bool Free(NativeHashMap<int3, Entity> occupied, int3 feet)
        {
            for (int h = 0; h < 3; h++)
                if (occupied.ContainsKey(feet + new int3(0, h, 0))) return false;
            return true;
        }

        /// <summary>Is this cell inside a market stall (its seller's place)?</summary>
        public static bool Inside(EntityManager em, int3 feet, out Entity stall)
        {
            stall = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(MechanicsState)))
                if (q.IsEmpty) return false;
            NativeHashMap<int3, Entity> occupied = MechanicsApi.State(em).Occupancy;
            if (!occupied.TryGetValue(feet, out Entity e) || !em.Exists(e) || !em.HasComponent<MechanicalPart>(e)) return false;
            if (em.GetComponentData<MechanicalPart>(e).Kind != PartKind.MarketStall) return false;
            stall = e;
            return true;
        }

        /// <summary>Is there anything on this stall to sell?</summary>
        public static bool HasGoods(EntityManager em, Entity stall)
        {
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var piles = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
            {
                if (em.GetComponentData<Stockpile>(p).Container != stall) continue;
                foreach (StockpileSlot s in em.GetBuffer<StockpileSlot>(p))
                    if (s.Count > 0) return true;
            }
            return false;
        }

        /// <summary>Is a traveller in the village who has not bought anything yet?</summary>
        public static bool ShopperAround(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Traveller));
            using var all = q.ToComponentDataArray<Traveller>(Allocator.Temp);
            foreach (Traveller t in all)
                if (!t.Shopped && !t.Leaving) return true;
            return false;
        }

        /// <summary>Game seconds a seller stays behind the counter at most, waiting for buyers.</summary>
        public const float LongestShift = WorldTime.DayLength / 8f;

        /// <summary>The seller's heading, toward the counter (radians, as VillagerBody.Heading).</summary>
        public static float CounterHeading(in MechanicalPart p)
        {
            int3 o = Outward(p, Front);
            return math.atan2(o.x, o.z);
        }
    }
}
