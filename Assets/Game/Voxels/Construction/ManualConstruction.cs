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
                if (candidate.Paused || candidate.Draft != fresh.Draft || candidate.Status == SiteStatus.Complete) continue;
                if (em.HasComponent<BuildingSpec>(e))
                {
                    RoomSpec room = em.GetComponentData<BuildingSpec>(e).Room;
                    bool inside = true;
                    foreach (var t in em.GetBuffer<BuildTask>(added, true))
                    {
                        int2 margin = t.Stage == BuildStage.Roof ? new int2(1) : int2.zero;
                        if (math.any(t.Voxel.xz < room.Corner.xz - margin) ||
                            math.any(t.Voxel.xz >= room.Corner.xz + room.Size + margin)) { inside = false; break; }
                    }
                    if (!inside) continue;
                }
                bool touches = false;
                foreach (BuildTask t in em.GetBuffer<BuildTask>(e, true))
                    if (near.Contains(t.Voxel)) { touches = true; break; }
                if (!touches) continue;
                if (owner == Entity.Null) owner = e;
                else if (fresh.Draft && !em.HasComponent<BuildingSpec>(e) && Untouched(em, e) && Untouched(em, owner)) Append(em, owner, e);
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
            using var occupied = new NativeHashMap<int3, int>(existing.Length + incoming.Length, Allocator.Temp);
            for (int i = 0; i < existing.Length; i++) occupied.TryAdd(existing[i].Voxel, i);
            foreach (var t in incoming)
            {
                if (!occupied.TryAdd(t.Voxel, existing.Length))
                {
                    int index = occupied[t.Voxel];
                    if (t.Block != BlockIds.Air && existing[index].Block == BlockIds.Air && site.Draft)
                        existing[index] = t;
                    continue;
                }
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

        // Keep the hand-drawn tasks. The room metadata enables the existing doors, windows,
        // cutaway, naming and finished-house sheet without redrawing the player's plan.
        static void RecognizeRoom(EntityManager em, Entity site, WallSegment segment)
        {
            int3 top = segment.A + new int3(0, segment.Height - 1, 0);
            if (em.HasComponent<BuildingSpec>(site) || em.GetBuffer<ManualWall>(site).Length < 4 ||
                !RoofFootprint(em, top, out int3 lo, out int3 hi)) return;
            int2 size = hi.xz - lo.xz + 1;
            if (math.any(size < RoomSpec.MinDrag)) return;
            RoomSpec room = new RoomSpec
            {
                Corner = lo - new int3(0, segment.Height, 0), Size = size, WallHeight = segment.Height,
                Wall = segment.Block, Foundation = BlockIds.Stone, Floor = BlockIds.Planks,
                RoofStyle = RoofStyle.None, Roof = BlockIds.RoofTiles, DoorSide = -1
            };
            foreach (ManualWall w in em.GetBuffer<ManualWall>(site, true))
            {
                var edge = w.Segment;
                if (edge.A.y != segment.A.y || edge.Height != segment.Height) return;
                if (edge.A.z == edge.B.z && edge.A.z == lo.z) room.Wall = edge.Block;
                else if (edge.A.z == edge.B.z && edge.A.z == hi.z) room.Wall2 = edge.Block;
                else if (edge.A.x == edge.B.x && edge.A.x == hi.x) room.Wall1 = edge.Block;
                else if (edge.A.x == edge.B.x && edge.A.x == lo.x) room.Wall3 = edge.Block;
                else return;
            }
            foreach (var t in em.GetBuffer<BuildTask>(site, true))
                if (t.Resurface) { room.Floor = t.Block; break; }
            em.AddComponentData(site, new BuildingSpec { Room = room, Storeys = 1 });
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

        public static bool EditCover(EntityManager em, Entity site, RoofStyle style, ushort material)
        {
            if (!em.HasComponent<BuildingSpec>(site) || !em.HasBuffer<ManualWall>(site) ||
                !em.GetComponentData<ConstructionSite>(site).Draft || !Untouched(em, site)) return false;
            var spec = em.GetComponentData<BuildingSpec>(site);
            var tasks = em.GetBuffer<BuildTask>(site);
            var room = spec.Room;
            var next = new System.Collections.Generic.List<BuildTask>();
            foreach (var t in tasks)
                if (t.Stage != BuildStage.Roof && !(t.Stage == BuildStage.Walls && t.Voxel.y > room.Corner.y + room.WallHeight)) next.Add(t);
            room.Roof = material;
            room.RoofStyle = style;
            if (style != RoofStyle.None)
            {
                using var plan = new NativeList<PlannedVoxel>(256, Allocator.Temp);
                BuildPlanner.Roof(room, plan);
                var world = VoxelReader.Create(em);
                foreach (var p in plan)
                {
                    if (!world.IsLoaded(p.Voxel) || world.IsSolid(p.Voxel) || world.HasObject(p.Voxel)) return false;
                    next.Add(new BuildTask { Voxel = p.Voxel, Block = p.Block, Stage = p.Stage });
                }
            }
            tasks.CopyFrom(next.ToArray());
            spec.Room = room;
            em.SetComponentData(site, spec);
            var state = em.GetComponentData<ConstructionSite>(site);
            state.Total = state.Remaining = tasks.Length;
            state.Version++;
            em.SetComponentData(site, state);
            return true;
        }

        public static int WallIndex(EntityManager em, Entity site, int3 cell)
        {
            if (!em.HasBuffer<ManualWall>(site)) return -1;
            var walls = em.GetBuffer<ManualWall>(site, true);
            for (int i = 0; i < walls.Length; i++)
            {
                var w = walls[i].Segment;
                if (cell.y >= w.A.y && cell.y < w.A.y + w.Height && math.all(cell.xz >= math.min(w.A.xz,w.B.xz))
                    && math.all(cell.xz <= math.max(w.A.xz,w.B.xz))) return i;
            }
            return -1;
        }

        public static bool EditWall(EntityManager em, Entity site, int index, int height, ushort block)
        {
            if (!em.HasBuffer<ManualWall>(site) || !em.GetComponentData<ConstructionSite>(site).Draft ||
                !Untouched(em, site) || height < 4 || height > 12) return false;
            var walls = em.GetBuffer<ManualWall>(site);
            if (index < 0 || index >= walls.Length) return false;
            var w = walls[index].Segment;
            int delta = height - w.Height;
            var tasks = em.GetBuffer<BuildTask>(site);
            bool room = em.HasComponent<BuildingSpec>(site);
            var spec = room ? em.GetComponentData<BuildingSpec>(site) : default;
            bool connected = room && delta != 0;
            int ceiling = w.A.y + w.Height;
            if (connected && em.HasBuffer<SiteOpening>(site))
                foreach (var opening in em.GetBuffer<SiteOpening>(site,true))
                    if (opening.Cell.y + (opening.Door ? 4 : 2) >= ceiling + delta) return false;
            var next = new System.Collections.Generic.List<BuildTask>(tasks.Length);
            var used = new System.Collections.Generic.HashSet<int3>();
            var world = VoxelReader.Create(em);
            bool Inside(int3 p) => math.all(p.xz >= math.min(w.A.xz,w.B.xz)) && math.all(p.xz <= math.max(w.A.xz,w.B.xz));
            foreach (var original in tasks)
            {
                var t = original;
                if (t.Stage == BuildStage.Walls && t.Voxel.y >= w.A.y && t.Voxel.y < ceiling && t.Block != BlockIds.Air)
                {
                    bool selected = Inside(t.Voxel);
                    if (selected) t.Block = block;
                    if ((selected || connected) && t.Voxel.y >= ceiling + delta)
                    {
                        bool shared = false;
                        if (!connected)
                            for (int j = 0; j < walls.Length; j++)
                            {
                                var other = walls[j].Segment;
                                if (j != index && t.Voxel.y < other.A.y + other.Height && math.all(t.Voxel.xz >= math.min(other.A.xz,other.B.xz)) &&
                                    math.all(t.Voxel.xz <= math.max(other.A.xz,other.B.xz))) { shared = true; t.Block = other.Block; break; }
                            }
                        if (!shared) continue;
                    }
                    if (t.Voxel.y == ceiling - 1 && (selected || connected))
                        for (int y = 1; y <= delta; y++)
                        {
                            var added = t;
                            added.Voxel.y += y;
                            if (!world.IsLoaded(added.Voxel) || world.HasObject(added.Voxel) || world.IsSolid(added.Voxel)) return false;
                            if (used.Add(added.Voxel)) next.Add(added);
                        }
                }
                else if (connected && t.Voxel.y >= ceiling && (t.Stage == BuildStage.Roof || t.Stage == BuildStage.Walls))
                {
                    t.Voxel.y += delta;
                    if (!world.IsLoaded(t.Voxel) || world.HasObject(t.Voxel) || world.IsSolid(t.Voxel)) return false;
                }
                if (used.Add(t.Voxel)) next.Add(t);
            }
            for (int j = 0; j < walls.Length; j++)
            {
                var segment = walls[j].Segment;
                if (connected || j == index) segment.Height = height;
                if (j == index) segment.Block = block;
                walls[j] = new ManualWall { Segment = segment };
            }
            if (room)
            {
                spec.Room.WallHeight = height;
                if (w.A.z == w.B.z)
                {
                    if (w.A.z == spec.Room.Corner.z) spec.Room.Wall = block;
                    else spec.Room.Wall2 = block;
                }
                else if (w.A.x == spec.Room.Corner.x) spec.Room.Wall3 = block;
                else spec.Room.Wall1 = block;
                em.SetComponentData(site, spec);
            }
            tasks.CopyFrom(next.ToArray());
            var state = em.GetComponentData<ConstructionSite>(site);
            state.Total = state.Remaining = tasks.Length;
            state.Version++;
            em.SetComponentData(site, state);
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
