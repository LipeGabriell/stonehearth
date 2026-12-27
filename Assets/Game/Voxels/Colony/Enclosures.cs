using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Mechanics;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A pen is what a fence closes in: the player puts fence pieces (and a gate) round a piece of
    /// ground, and the ground they close in can become a pasture or a coop. Found by flooding out
    /// from a cell at its own level, stopped by fences, gates and anything solid; open if the flood
    /// gets out past the most a pen holds. Pens are rectangles (the animals keep inside the box).
    /// </summary>
    public static class Enclosures
    {
        /// <summary>Most cells a pen closes in (a pasture's 16 by 16).</summary>
        public const int MostCells = 256;

        public enum Result : byte { Closed, Open, NotARectangle, TooSmall }

        /// <summary>Cerca ou portão nesta célula, de pé ou ainda só marcado.</summary>
        public static bool IsFence(EntityManager em, in MechanicsState state, int3 c) =>
            state.Occupancy.TryGetValue(c, out Entity e) && em.Exists(e) && em.HasComponent<MechanicalPart>(e)
            && em.GetComponentData<MechanicalPart>(e).Kind is PartKind.Fence or PartKind.Gate;

        /// <summary>The ground closed in round this cell (feet level), as a rectangle.</summary>
        public static Result Find(EntityManager em, int3 cell, out int3 min, out int2 size)
        {
            min = default;
            size = default;
            VoxelReader w = VoxelReader.Create(em);
            MechanicsState state = MechanicsApi.State(em);
            bool Fenced(int3 c) => IsFence(em, state, c) || w.IsSolid(c);
            if (Fenced(cell)) return Result.Open;
            var seen = new HashSet<int2> { cell.xz };
            var queue = new Queue<int2>();
            queue.Enqueue(cell.xz);
            int2 lo = cell.xz, hi = cell.xz;
            int2[] sides = { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) };
            while (queue.Count > 0)
            {
                int2 at = queue.Dequeue();
                foreach (int2 d in sides)
                {
                    int2 next = at + d;
                    if (seen.Contains(next)) continue;
                    if (Fenced(new int3(next.x, cell.y, next.y))) continue;
                    seen.Add(next);
                    if (seen.Count > MostCells) return Result.Open;
                    lo = math.min(lo, next);
                    hi = math.max(hi, next);
                    queue.Enqueue(next);
                }
            }
            size = hi - lo + 1;
            min = new int3(lo.x, cell.y, lo.y);
            if (size.x < 2 || size.y < 2) return Result.TooSmall;
            return seen.Count == size.x * size.y ? Result.Closed : Result.NotARectangle;
        }

        /// <summary>The pen whose ground holds this cell, if any.</summary>
        public static Entity PenAt(EntityManager em, int3 cell)
        {
            using var q = em.CreateEntityQuery(typeof(Pen));
            using var pens = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity p in pens)
            {
                Pen pen = em.GetComponentData<Pen>(p);
                if (pen.Contains(cell) && math.abs(cell.y - pen.Min.y) <= 1) return p;
            }
            return Entity.Null;
        }
    }
}
