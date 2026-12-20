using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Construction
{
    public static partial class ConstructionApi
    {
        // Rotate the actual design (including hand-cut openings and stairs). Only the
        // earthwork and footings depend on the destination and must be generated anew.
        public static PlanCheck TransformDraft(EntityManager em, Entity site, int3 delta, int turns)
        {
            if (!em.HasComponent<ConstructionSite>(site)) return new PlanCheck { Problem = PlanProblem.Empty };
            var state = em.GetComponentData<ConstructionSite>(site);
            if (!state.Draft || state.Mining || state.Refund || !Untouched(em, site))
                return new PlanCheck { Problem = PlanProblem.Empty };

            var tasks = em.GetBuffer<BuildTask>(site);
            if (tasks.Length == 0) return new PlanCheck { Problem = PlanProblem.Empty };
            bool house = em.HasComponent<BuildingSpec>(site);
            bool manual = em.HasBuffer<ManualWall>(site);
            var spec = house ? em.GetComponentData<BuildingSpec>(site) : default;
            int3 lo = tasks[0].Voxel, hi = lo;
            foreach (var task in tasks)
            {
                lo = math.min(lo, task.Voxel);
                hi = math.max(hi, task.Voxel);
            }
            turns &= 3;
            byte angle = (byte)(2 * turns);
            int3 pivot = lo + (hi - lo) / 2;
            // Keep the same centre voxel even when an even-length side changes axes.
            if (house)
            {
                lo.xz = spec.Room.Corner.xz;
                hi.xz = lo.xz + spec.Room.Size - 1;
                pivot.xz = lo.xz + (spec.Room.Size - 1) / 2;
            }
            int2 a = Directions.RotateOffset(lo - pivot, angle).xz;
            int2 b = Directions.RotateOffset(hi - pivot, angle).xz;
            delta.xz -= math.min(a, b) + math.abs(a - b) / 2;
            int3 Move(int3 p) => pivot + delta + Directions.RotateOffset(p - pivot, angle);
            int floorY = spec.Room.Corner.y;
            if (house)
            {
                spec.Room = Blueprints.Rotated(spec.Room, pivot, turns);
                spec.Room.Corner += delta;
            }

            var world = VoxelReader.Create(em);
            using var plan = new NativeList<PlannedVoxel>(tasks.Length, Allocator.Temp);
            using var floors = new NativeHashSet<int3>(tasks.Length, Allocator.Temp);
            using var solids = new NativeHashSet<int3>(tasks.Length, Allocator.Temp);
            foreach (var task in tasks)
            {
                if (task.Block == BlockIds.Air)
                {
                    // The empty approach to a door also keeps scaffolds out of the way.
                    if (house) plan.Add(new PlannedVoxel { Voxel = Move(task.Voxel), Stage = task.Stage, Block = BlockIds.Air });
                    continue;
                }
                int3 v = Move(task.Voxel);
                if (task.Stage == BuildStage.Foundation && (manual || house))
                {
                    if (manual ? !task.Resurface : task.Voxel.y != floorY) continue;
                    int clearance = house ? (spec.Room.WallHeight + 1) * math.max(1, spec.Storeys) - 1 : CharacterScale.BodyCells;
                    var column = GroundColumn(plan, ref world, v, task.Block, house ? spec.Room.Foundation : BlockIds.Stone, clearance);
                    if (!column.Ok) return column;
                    floors.Add(v);
                }
                else plan.Add(new PlannedVoxel { Voxel = v, Block = task.Block, Stage = task.Stage });
                solids.Add(v);
            }
            // Terrain in a future wall is replaced by that wall, never also cleared afterwards.
            using var clear = new NativeHashSet<int3>(plan.Length, Allocator.Temp);
            using var other = PlannedVoxels(em, site);
            for (int i = plan.Length - 1; i >= 0; i--)
            {
                var p = plan[i];
                if (p.Block == BlockIds.Air && (solids.Contains(p.Voxel) || !clear.Add(p.Voxel))) { plan.RemoveAtSwapBack(i); continue; }
                ushort block = world.Block(p.Voxel);
                if (other.Contains(p.Voxel) || world.HasObject(p.Voxel)
                    || (world.IsStructural(p.Voxel) && !Diggable(block) && !ConstructionSystem.IsTreeBlock(block)))
                    return Occupied(p.Voxel);
            }
            var check = BuildPlanner.Check(plan.AsArray(), ref world, default, other);
            if (!check.Ok) return check;

            plan.Sort(new StageThenHeight());
            tasks.Clear();
            foreach (var p in plan)
                tasks.Add(new BuildTask { Voxel = p.Voxel, Block = p.Block, Stage = p.Stage, Resurface = manual && floors.Contains(p.Voxel) });
            if (house) em.SetComponentData(site, spec);
            if (manual)
            {
                var walls = em.GetBuffer<ManualWall>(site);
                for (int i = 0; i < walls.Length; i++)
                {
                    var w = walls[i].Segment;
                    w.A = Move(w.A);
                    w.B = Move(w.B);
                    walls[i] = new ManualWall { Segment = w };
                }
            }
            if (em.HasBuffer<SiteOpening>(site))
            {
                var openings = em.GetBuffer<SiteOpening>(site);
                for (int i = 0; i < openings.Length; i++)
                {
                    var o = openings[i];
                    o.Cell = Move(o.Cell);
                    o.Orientation = Directions.Rotate(o.Orientation, angle);
                    openings[i] = o;
                }
            }
            if (em.HasBuffer<SiteFixture>(site))
            {
                var fixtures = em.GetBuffer<SiteFixture>(site);
                for (int i = 0; i < fixtures.Length; i++)
                {
                    var f = fixtures[i];
                    f.Anchor = Move(f.Anchor);
                    f.Orientation = Directions.Rotate(f.Orientation, angle);
                    fixtures[i] = f;
                }
            }
            state.Total = state.Remaining = tasks.Length;
            state.Version++;
            em.SetComponentData(site, state);
            return check;
        }
    }
}
