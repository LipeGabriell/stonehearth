using Hearth.Village;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Construction
{
    // Even an empty buffer identifies a freehand project, distinct from rooms, roads and digs.
    public struct ManualWall : IBufferElementData { public WallSegment Segment; }

    public static partial class ConstructionApi
    {
        static bool RealWorkers(EntityManager em)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<ColonyRules>());
            return !q.IsEmpty && q.GetSingleton<ColonyRules>().VillagersDoTheWork;
        }

        // Append only. A working villager may already hold a task index on the original site.
        static Entity JoinManual(EntityManager em, Entity added)
        {
            em.AddBuffer<ManualWall>(added);
            var fresh = em.GetComponentData<ConstructionSite>(added);
            using var q = em.CreateEntityQuery(typeof(ManualWall), typeof(ConstructionSite), typeof(BuildTask));
            using var all = q.ToEntityArray(Allocator.Temp);
            if (all.Length < 2) return added;
            var tasks = em.GetBuffer<BuildTask>(added, true);
            using var near = new NativeHashSet<int3>(tasks.Length * 7, Allocator.Temp);
            foreach (BuildTask t in tasks)
            {
                near.Add(t.Voxel);
                for (int axis = 0; axis < 3; axis++)
                {
                    int3 d = default;
                    d[axis] = 1;
                    near.Add(t.Voxel + d);
                    near.Add(t.Voxel - d);
                }
            }
            Entity owner = Entity.Null;
            foreach (Entity e in all)
            {
                if (e == added) continue;
                var candidate = em.GetComponentData<ConstructionSite>(e);
                if (candidate.Draft != fresh.Draft || candidate.Status == SiteStatus.Complete) continue;
                bool touches = false;
                foreach (BuildTask t in em.GetBuffer<BuildTask>(e, true))
                    if (near.Contains(t.Voxel)) { touches = true; break; }
                if (!touches) continue;
                if (owner == Entity.Null) owner = e;
                else if (fresh.Draft) Append(em, owner, e);
            }
            if (owner == Entity.Null) return added;
            Append(em, owner, added);
            return owner;
        }

        static void Append(EntityManager em, Entity owner, Entity source)
        {
            var site = em.GetComponentData<ConstructionSite>(owner);
            var existing = em.GetBuffer<BuildTask>(owner);
            using var incoming = em.GetBuffer<BuildTask>(source, true).ToNativeArray(Allocator.Temp);
            using var occupied = new NativeHashSet<int3>(existing.Length + incoming.Length, Allocator.Temp);
            foreach (var t in existing) occupied.Add(t.Voxel);
            foreach (var t in incoming)
            {
                if (!occupied.Add(t.Voxel)) continue;
                existing.Add(t);
                site.Remaining++;
                site.Total++;
            }
            var walls = em.GetBuffer<ManualWall>(owner);
            using var segments = em.GetBuffer<ManualWall>(source, true).ToNativeArray(Allocator.Temp);
            foreach (var w in segments) walls.Add(w);
            site.Version++;
            em.SetComponentData(owner, site);
            em.DestroyEntity(source);
        }

        // A click can cover a closed rectangular shell. An open or irregular plan still uses drag.
        public static bool RoofFootprint(EntityManager em, int3 top, out int3 lo, out int3 hi)
        {
            lo = hi = top;
            if (!TryWallAt(em, top, out var wall, out Entity site) || !em.HasBuffer<ManualWall>(site)
                || top.y != wall.A.y + wall.Height - 1) return false;
            var segments = em.GetBuffer<ManualWall>(site, true);
            if (segments.Length < 4) return false;
            foreach (var entry in segments)
            {
                WallSegment w = entry.Segment;
                if (w.A.y + w.Height - 1 != top.y) continue;
                lo.xz = math.min(lo.xz, math.min(w.A.xz, w.B.xz));
                hi.xz = math.max(hi.xz, math.max(w.A.xz, w.B.xz));
            }
            if (math.any(hi.xz - lo.xz < 2) || math.any(hi.xz - lo.xz >= RoomSpec.MaxDrag)) return false;
            bool Covered(int x, int z)
            {
                foreach (ManualWall entry in segments)
                {
                    WallSegment w = entry.Segment;
                    int2 p = new int2(x, z);
                    if (w.A.y + w.Height - 1 == top.y && math.all(p >= math.min(w.A.xz, w.B.xz)) &&
                        math.all(p <= math.max(w.A.xz, w.B.xz))) return true;
                }
                return false;
            }
            for (int x = lo.x; x <= hi.x; x++) if (!Covered(x, lo.z) || !Covered(x, hi.z)) return false;
            for (int z = lo.z; z <= hi.z; z++) if (!Covered(lo.x, z) || !Covered(hi.x, z)) return false;
            return true;
        }

        // Test the real top faces, never the empty middle of the plan's bounding box.
        public static bool PlannedTop(EntityManager em, float3 origin, float3 direction, float limit, out VoxelHit hit)
        {
            hit = default;
            if (direction.y >= -0.0001f) return false;
            direction = math.normalize(direction);
            using var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
            using var all = q.ToEntityArray(Allocator.Temp);
            bool found = false;
            foreach (Entity e in all)
            {
                var site = em.GetComponentData<ConstructionSite>(e);
                if (site.Mining || site.Refund || site.Status == SiteStatus.Complete) continue;
                foreach (BuildTask task in em.GetBuffer<BuildTask>(e, true))
                {
                    if (task.Done || task.Block == BlockIds.Air || task.Stage != BuildStage.Walls) continue;
                    float t = (task.Voxel.y + 1 - origin.y) / direction.y;
                    if (t < 0 || t > limit || !math.all((int2)math.floor(origin.xz + t * direction.xz) == task.Voxel.xz)) continue;
                    limit = t;
                    hit = new VoxelHit { Voxel = task.Voxel, Normal = new int3(0, 1, 0), Distance = t };
                    found = true;
                }
            }
            return found;
        }
    }
}
