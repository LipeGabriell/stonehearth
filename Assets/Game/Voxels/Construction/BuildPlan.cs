using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Construction
{
    /// <summary>Order of work on a building. A stage starts only when every earlier stage is done.</summary>
    public enum BuildStage : byte
    {
        /// <summary>Clearing the ground, foundation and floor.</summary>
        Foundation = 0,
        /// <summary>Walls, columns and gable ends.</summary>
        Walls = 1,
        /// <summary>Mechanisms that must go in before the building is closed (not used by rooms yet).</summary>
        Mechanisms = 2,
        Roof = 3,
    }

    /// <summary>One voxel of a plan: the block it must become. Air means clear what is there.</summary>
    public struct PlannedVoxel
    {
        public int3 Voxel;
        public ushort Block;
        public BuildStage Stage;
    }

    public enum RoofStyle : byte
    {
        None,
        Flat,
        /// <summary>Two slopes of one voxel per voxel, ridge along the longer side.</summary>
        Gable,
    }

    /// <summary>A room drawn on the ground, Stonehearth style: floor, walls and an optional roof
    /// generated together. Sizes are in voxels and include the walls.</summary>
    public struct RoomSpec
    {
        /// <summary>Lowest x and z of the outer footprint; y is the floor level.</summary>
        public int3 Corner;
        public int2 Size;
        /// <summary>Wall voxels above the floor.</summary>
        public int WallHeight;
        public ushort Floor, Wall, Roof, Foundation;
        public RoofStyle RoofStyle;
        /// <summary>Wall that gets the door: 0 = -z, 1 = +x, 2 = +z, 3 = -x; -1 for none.</summary>
        public int DoorSide;
        public bool Windows;

        /// <summary>A small house: stone floor, plank walls six blocks tall (Stonehearth's walls) and a tiled gable roof.</summary>
        public static RoomSpec Cottage(int3 corner) => new RoomSpec
        {
            Corner = corner,
            Size = new int2(9, 7),
            WallHeight = BuildPlanner.DoorHeight + 2, // 6, Stonehearth's: a lintel over the door and a row more
            Floor = BlockIds.Planks,
            Wall = BlockIds.Planks,
            Roof = BlockIds.RoofTiles,
            Foundation = BlockIds.StoneBrick,
            RoofStyle = RoofStyle.Gable,
            DoorSide = 0,
            Windows = true,
        };
    }

    public enum PlanProblem : byte
    {
        None,
        Empty,
        /// <summary>Part of the plan is outside the loaded area, so it cannot be checked or built.</summary>
        NotLoaded,
        /// <summary>Part of the plan would float: no path of walls or columns down to the ground.</summary>
        Floating,
    }

    public struct PlanCheck
    {
        public PlanProblem Problem;
        public int ProblemCount;
        public int3 FirstProblem;
        public bool Ok => Problem == PlanProblem.None;

        public override string ToString() => Problem switch
        {
            PlanProblem.None => "ok",
            PlanProblem.Empty => "planta vazia",
            PlanProblem.NotLoaded => $"{ProblemCount} voxels fora da área carregada (ex.: {FirstProblem})",
            _ => $"{ProblemCount} voxels flutuando, sem apoio até o chão (ex.: {FirstProblem})",
        };
    }

    /// <summary>
    /// Turns building tools into plans: lists of voxels with the block and stage each needs. The
    /// plan is separate from the world; a construction site builds it over time.
    /// </summary>
    public static class BuildPlanner
    {
        /// <summary>A door is one voxel wide and tall enough for a 2.5-voxel villager.</summary>
        public const int DoorHeight = 4;
        /// <summary>A house's doorway is three wide, centred on its wall: a villager with a hat and
        /// hands (2.4 wide) passes clear. Windows are two wide.</summary>
        public const int DoorWidth = 3;
        public const int WindowWidth = 2;
        /// <summary>Deepest foundation a floor fills under itself on uneven ground.</summary>
        public const int MaxFoundationDepth = 12;

        /// <summary>Plan a room: floor (with foundation down to the ground where it is lower),
        /// walls with door and windows, and the roof. Solid ground inside the room is cleared.</summary>
        public static void Room(in RoomSpec spec, ref VoxelReader world, NativeList<PlannedVoxel> plan)
        {
            var seen = new NativeHashSet<int3>(256, Allocator.Temp);
            int x0 = spec.Corner.x, z0 = spec.Corner.z;
            int x1 = x0 + spec.Size.x - 1, z1 = z0 + spec.Size.y - 1;
            int y0 = spec.Corner.y;
            int top = y0 + spec.WallHeight;

            // Foundation stage: clear the inside, lay the floor, fill under it.
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                bool perimeter = x == x0 || x == x1 || z == z0 || z == z1;
                for (int y = y0 + 1; y <= top; y++)
                {
                    var v = new int3(x, y, z);
                    bool opening = perimeter && IsOpening(spec, x, y, z);
                    if ((!perimeter || opening) && world.IsStructural(v))
                        Add(plan, seen, v, BlockIds.Air, BuildStage.Foundation);
                }

                Add(plan, seen, new int3(x, y0, z), spec.Floor, BuildStage.Foundation);
                for (int depth = 1; depth <= MaxFoundationDepth; depth++)
                {
                    var below = new int3(x, y0 - depth, z);
                    if (world.IsStructural(below)) break;
                    Add(plan, seen, below, spec.Foundation, BuildStage.Foundation);
                }
            }

            // The way through the door stays clear: the doorway and one voxel in front and behind
            // (dug out if there is ground there), so nothing (scaffolding included) blocks it.
            if (spec.DoorSide >= 0)
            {
                int3 door = spec.DoorSide switch
                {
                    0 => new int3((x0 + x1) / 2, y0, z0),
                    1 => new int3(x1, y0, (z0 + z1) / 2),
                    2 => new int3((x0 + x1) / 2, y0, z1),
                    _ => new int3(x0, y0, (z0 + z1) / 2),
                };
                int3 outward = spec.DoorSide switch { 0 => new int3(0, 0, -1), 1 => new int3(1, 0, 0), 2 => new int3(0, 0, 1), _ => new int3(-1, 0, 0) };
                int3 along = spec.DoorSide == 0 || spec.DoorSide == 2 ? new int3(1, 0, 0) : new int3(0, 0, 1);
                for (int w = -1; w <= 1; w++)
                for (int h = 1; h <= DoorHeight; h++)
                {
                    Add(plan, seen, door + along * w + outward + new int3(0, h, 0), BlockIds.Air, BuildStage.Foundation);
                    Add(plan, seen, door + along * w - outward + new int3(0, h, 0), BlockIds.Air, BuildStage.Foundation);
                }
            }

            // Walls, leaving the door and windows open.
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                if (x != x0 && x != x1 && z != z0 && z != z1) continue;
                for (int y = y0 + 1; y <= top; y++)
                    if (!IsOpening(spec, x, y, z))
                        Add(plan, seen, new int3(x, y, z), spec.Wall, BuildStage.Walls);
            }

            if (spec.RoofStyle == RoofStyle.Flat)
            {
                for (int z = z0 - 1; z <= z1 + 1; z++)
                for (int x = x0 - 1; x <= x1 + 1; x++)
                    Add(plan, seen, new int3(x, top + 1, z), spec.Roof, BuildStage.Roof);
            }
            else if (spec.RoofStyle == RoofStyle.Gable)
            {
                // u runs across the slopes, v along the ridge. One voxel of overhang all round.
                bool ridgeAlongX = spec.Size.x >= spec.Size.y;
                int u0 = ridgeAlongX ? z0 : x0, u1 = ridgeAlongX ? z1 : x1;
                int v0 = ridgeAlongX ? x0 : z0, v1 = ridgeAlongX ? x1 : z1;
                for (int u = u0 - 1; u <= u1 + 1; u++)
                {
                    int ridge = top + 1 + math.min(u - (u0 - 1), (u1 + 1) - u);
                    int lowest = math.max(ridge - 1, top + 1); // two voxels thick, so the steps share faces
                    for (int v = v0 - 1; v <= v1 + 1; v++)
                    for (int y = lowest; y <= ridge; y++)
                        Add(plan, seen, ridgeAlongX ? new int3(v, y, u) : new int3(u, y, v), spec.Roof, BuildStage.Roof);

                    // Gable ends: wall up to the underside of the roof, at both ends of the ridge.
                    if (u < u0 || u > u1) continue;
                    for (int y = top + 1; y < lowest; y++)
                    {
                        Add(plan, seen, ridgeAlongX ? new int3(v0, y, u) : new int3(u, y, v0), spec.Wall, BuildStage.Walls);
                        Add(plan, seen, ridgeAlongX ? new int3(v1, y, u) : new int3(u, y, v1), spec.Wall, BuildStage.Walls);
                    }
                }
            }
            seen.Dispose();
        }

        /// <summary>The room's door and windows: the lower cell of each opening and its outward orientation
        /// (wall 0 = -z faces out with orientation 4, 1 = +x with 6, 2 = +z with 0, 3 = -x with 2).</summary>
        public static void Openings(in RoomSpec spec, DynamicBuffer<SiteOpening> openings)
        {
            int x0 = spec.Corner.x, z0 = spec.Corner.z;
            int x1 = x0 + spec.Size.x - 1, z1 = z0 + spec.Size.y - 1;
            int mx = (x0 + x1) / 2, mz = (z0 + z1) / 2;
            for (int side = 0; side < 4; side++)
            {
                bool door = side == spec.DoorSide;
                if (!door && (!spec.Windows || spec.WallHeight < 4)) continue;
                int y = spec.Corner.y + (door ? 1 : 2);
                int3 cell = side switch { 0 => new int3(mx, y, z0), 1 => new int3(x1, y, mz), 2 => new int3(mx, y, z1), _ => new int3(x0, y, mz) };
                byte orientation = side switch { 0 => (byte)4, 1 => (byte)6, 2 => (byte)0, _ => (byte)2 };
                if (!door)
                {
                    // The window's anchor is its left cell as it faces out: whichever of the two
                    // its local +x leads from to the other.
                    int3 along = side == 0 || side == 2 ? new int3(1, 0, 0) : new int3(0, 0, 1);
                    int3 right = Hearth.Voxels.Mechanics.Directions.RotateOffset(new int3(1, 0, 0), orientation);
                    if (!right.Equals(along)) cell += along;
                }
                openings.Add(new SiteOpening { Cell = cell, Orientation = orientation, Door = door });
            }
        }

        /// <summary>Door (centre of its wall, DoorHeight tall) and windows (centre of the other
        /// walls, two voxels tall, one above the floor).</summary>
        static bool IsOpening(in RoomSpec spec, int x, int y, int z)
        {
            int x0 = spec.Corner.x, z0 = spec.Corner.z;
            int x1 = x0 + spec.Size.x - 1, z1 = z0 + spec.Size.y - 1;
            int side = z == z0 ? 0 : x == x1 ? 1 : z == z1 ? 2 : x == x0 ? 3 : -1;
            if (side < 0) return false;
            bool corner = (x == x0 || x == x1) && (z == z0 || z == z1);
            if (corner) return false;
            int along = side == 0 || side == 2 ? x : z;
            int middle = side == 0 || side == 2 ? (x0 + x1) / 2 : (z0 + z1) / 2;
            int h = y - spec.Corner.y;
            if (side == spec.DoorSide) return math.abs(along - middle) <= DoorWidth / 2 && h >= 1 && h <= DoorHeight;
            if (along < middle || along >= middle + WindowWidth) return false;
            return spec.Windows && h >= 2 && h <= 3 && spec.WallHeight >= 4;
        }

        static void Add(NativeList<PlannedVoxel> plan, NativeHashSet<int3> seen, int3 voxel, ushort block, BuildStage stage)
        {
            if (seen.Add(voxel))
                plan.Add(new PlannedVoxel { Voxel = voxel, Block = block, Stage = stage });
        }

        /// <summary>
        /// A plan is buildable if every voxel is loaded and every solid voxel reaches the ground
        /// through face-connected planned voxels. Ground is anything structural that the plan does
        /// not clear. No stress or collapse: just "nothing floats".
        /// </summary>
        public static PlanCheck Check(NativeArray<PlannedVoxel> plan, ref VoxelReader world)
        {
            var check = new PlanCheck();
            if (plan.Length == 0)
            {
                check.Problem = PlanProblem.Empty;
                return check;
            }

            var solid = new NativeHashSet<int3>(plan.Length, Allocator.Temp);
            var cleared = new NativeHashSet<int3>(16, Allocator.Temp);
            foreach (PlannedVoxel p in plan)
            {
                if (!world.IsLoaded(p.Voxel))
                {
                    if (check.ProblemCount++ == 0) check.FirstProblem = p.Voxel;
                    check.Problem = PlanProblem.NotLoaded;
                }
                if (p.Block == BlockIds.Air) cleared.Add(p.Voxel);
                else solid.Add(p.Voxel);
            }
            if (check.Problem != PlanProblem.None)
            {
                solid.Dispose();
                cleared.Dispose();
                return check;
            }

            var reached = new NativeHashSet<int3>(plan.Length, Allocator.Temp);
            var queue = new NativeQueue<int3>(Allocator.Temp);
            foreach (PlannedVoxel p in plan)
            {
                if (p.Block == BlockIds.Air) continue;
                for (int d = 0; d < 6; d++)
                {
                    int3 n = p.Voxel + VoxelMath.FaceDirections[d];
                    if (!solid.Contains(n) && !cleared.Contains(n) && world.IsStructural(n))
                    {
                        if (reached.Add(p.Voxel)) queue.Enqueue(p.Voxel);
                        break;
                    }
                }
            }
            while (queue.TryDequeue(out int3 v))
            {
                for (int d = 0; d < 6; d++)
                {
                    int3 n = v + VoxelMath.FaceDirections[d];
                    if (solid.Contains(n) && reached.Add(n)) queue.Enqueue(n);
                }
            }
            foreach (PlannedVoxel p in plan)
            {
                if (p.Block == BlockIds.Air || reached.Contains(p.Voxel)) continue;
                if (check.ProblemCount++ == 0) check.FirstProblem = p.Voxel;
                check.Problem = PlanProblem.Floating;
            }

            solid.Dispose();
            cleared.Dispose();
            reached.Dispose();
            queue.Dispose();
            return check;
        }
    }
}
