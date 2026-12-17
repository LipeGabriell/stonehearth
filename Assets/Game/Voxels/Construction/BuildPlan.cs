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
        /// <summary>Four slopes (quatro águas): every side slopes up to a ridge, no gable ends.</summary>
        Hip,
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
        /// <summary>Another material on one wall (1 +x, 2 +z, 3 -x; 0: the same as Wall, which is wall 0's).</summary>
        public ushort Wall1, Wall2, Wall3;

        /// <summary>The material of one wall (0 -z, 1 +x, 2 +z, 3 -x).</summary>
        public ushort WallOf(int side) => side switch
        {
            1 when Wall1 != 0 => Wall1,
            2 when Wall2 != 0 => Wall2,
            3 when Wall3 != 0 => Wall3,
            _ => Wall,
        };
        public RoofStyle RoofStyle;
        /// <summary>Wall that gets the door: 0 = -z, 1 = +x, 2 = +z, 3 = -x; -1 for none.</summary>
        public int DoorSide;
        public bool Windows;
        /// <summary>An upper storey: its floor rests on the walls below; no ground is cleared and no
        /// foundation is laid.</summary>
        public bool Upper;
        /// <summary>Sides left open (a porch, a shed), one bit per wall as in DoorSide: only the
        /// corner posts stand there, holding the roof up.</summary>
        public byte OpenSides;

        public const int MinDrag = 5, MaxDrag = 31;

        /// <summary>A room dragged on the ground from one corner to the other (Stonehearth's room
        /// tool): that footprint, kept between MinDrag (room for the door) and MaxDrag, with the
        /// rest (walls, roof, door, open sides) taken from a style.</summary>
        public static RoomSpec FromDrag(int3 from, int3 to, in RoomSpec style)
        {
            RoomSpec room = style;
            int2 size = math.clamp(math.abs(to.xz - from.xz) + 1, MinDrag, MaxDrag);
            int2 lo = math.min(from.xz, to.xz);
            // Grown to the minimum away from where the drag started.
            if (to.x < from.x) lo.x = from.x - size.x + 1;
            if (to.z < from.z) lo.y = from.z - size.y + 1;
            room.Corner = new int3(lo.x, from.y, lo.y);
            room.Size = size;
            return room;
        }

        /// <summary>A roof alone over a dragged area (the roof tool): `top` is the height of the
        /// highest wall voxel it rests on.</summary>
        public static RoomSpec RoofOver(int3 from, int3 to, int top, RoofStyle style, ushort roof, ushort gable)
        {
            int2 lo = math.min(from.xz, to.xz);
            return new RoomSpec
            {
                Corner = new int3(lo.x, top, lo.y),
                Size = math.max(math.abs(to.xz - from.xz) + 1, 2),
                WallHeight = 0,
                Roof = roof,
                Wall = gable,
                RoofStyle = style,
                DoorSide = -1,
            };
        }

        public bool IsOpen(int side) => side >= 0 && (OpenSides & (1 << side)) != 0;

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
        Occupied,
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
            PlanProblem.Occupied => $"espaço ocupado em {FirstProblem}",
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

            // Foundation stage: clear the inside, lay the floor, fill under it. An upper storey only
            // lays its floor, on the walls below, after them.
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                if (spec.Upper)
                {
                    Add(plan, seen, new int3(x, y0, z), spec.Floor, BuildStage.Walls);
                    continue;
                }
                bool perimeter = x == x0 || x == x1 || z == z0 || z == z1;
                bool open = perimeter && IsOpenCell(spec, x, z);
                for (int y = y0 + 1; y <= top; y++)
                {
                    var v = new int3(x, y, z);
                    bool opening = perimeter && IsOpening(spec, x, y, z);
                    if ((!perimeter || opening || (open && y < top)) && ConstructionApi.Diggable(world.Block(v)))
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

            // Walls, leaving the door and windows open. An open side keeps its corner posts and a
            // beam along the top, which the roof rests on.
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                if (x != x0 && x != x1 && z != z0 && z != z1) continue;
                bool open = IsOpenCell(spec, x, z);
                for (int y = y0 + 1; y <= top; y++)
                    if (open ? y == top : !IsOpening(spec, x, y, z))
                        Add(plan, seen, new int3(x, y, z), WallBlock(spec, x, y, z), BuildStage.Walls);
            }

            AddRoof(spec, top, plan, seen);
            seen.Dispose();
        }

        /// <summary>The block of a wall voxel: the wall's own, except timber framing (plaster), whose
        /// corners, sill, top beam and every fourth post are dark wood.</summary>
        static ushort WallBlock(in RoomSpec spec, int x, int y, int z)
        {
            int x0 = spec.Corner.x, z0 = spec.Corner.z, x1 = x0 + spec.Size.x - 1, z1 = z0 + spec.Size.y - 1;
            int side = z == z0 ? 0 : z == z1 ? 2 : x == x1 ? 1 : 3;
            ushort wall = spec.WallOf(side);
            if (wall != BlockIds.Plaster) return wall;
            bool corner = (x == x0 || x == x1) && (z == z0 || z == z1);
            int along = z == z0 || z == z1 ? x - x0 : z - z0;
            bool beam = y == spec.Corner.y + 1 || y == spec.Corner.y + spec.WallHeight || along % 4 == 0;
            return corner || beam ? BlockIds.DarkWood : BlockIds.Plaster;
        }

        /// <summary>A roof alone (the roof tool), on whatever walls are under it.</summary>
        public static void Roof(in RoomSpec spec, NativeList<PlannedVoxel> plan)
        {
            var seen = new NativeHashSet<int3>(256, Allocator.Temp);
            AddRoof(spec, spec.Corner.y + spec.WallHeight, plan, seen);
            seen.Dispose();
        }

        /// <summary>The roof over a footprint whose walls end at `top`, one voxel of overhang all round.</summary>
        static void AddRoof(in RoomSpec spec, int top, NativeList<PlannedVoxel> plan, NativeHashSet<int3> seen)
        {
            int x0 = spec.Corner.x, z0 = spec.Corner.z;
            int x1 = x0 + spec.Size.x - 1, z1 = z0 + spec.Size.y - 1;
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
            else if (spec.RoofStyle == RoofStyle.Hip)
            {
                // Every side slopes: each column rises with its distance from the nearest edge
                // (the overhang is edge 0), two voxels thick so the steps share faces.
                for (int z = z0 - 1; z <= z1 + 1; z++)
                for (int x = x0 - 1; x <= x1 + 1; x++)
                {
                    int edge = math.min(math.min(x - (x0 - 1), (x1 + 1) - x), math.min(z - (z0 - 1), (z1 + 1) - z));
                    int ridge = top + 1 + edge;
                    for (int y = math.max(ridge - 1, top + 1); y <= ridge; y++)
                        Add(plan, seen, new int3(x, y, z), spec.Roof, BuildStage.Roof);
                }
            }
        }

        /// <summary>Is this perimeter column on an open side (and not a corner post)?</summary>
        static bool IsOpenCell(in RoomSpec spec, int x, int z)
        {
            if (spec.OpenSides == 0) return false;
            int x0 = spec.Corner.x, z0 = spec.Corner.z;
            int x1 = x0 + spec.Size.x - 1, z1 = z0 + spec.Size.y - 1;
            if ((x == x0 || x == x1) && (z == z0 || z == z1)) return false;
            return (z == z0 && spec.IsOpen(0)) || (x == x1 && spec.IsOpen(1)) || (z == z1 && spec.IsOpen(2)) || (x == x0 && spec.IsOpen(3));
        }

        /// <summary>The upper storey of a two-storey house: the same footprint on top of the walls,
        /// no door, the roof moved up to it.</summary>
        public static RoomSpec UpperOf(in RoomSpec ground)
        {
            RoomSpec upper = ground;
            upper.Corner = ground.Corner + new int3(0, ground.WallHeight + 1, 0);
            upper.Upper = true;
            upper.DoorSide = -1;
            return upper;
        }

        /// <summary>Can this room take a staircase inside (its longer inside run fits the climb)?</summary>
        public static bool FitsStairs(in RoomSpec ground) => math.max(ground.Size.x, ground.Size.y) >= ground.WallHeight + 3;

        /// <summary>A two-storey house: the ground room (no roof), the upper room on it (with the
        /// roof), and a staircase along the inside of the back wall, one voxel a step, with a gap
        /// in the upper floor over it wide enough for a villager.</summary>
        public static void TwoStoreys(in RoomSpec ground, ref VoxelReader world, NativeList<PlannedVoxel> plan)
        {
            RoomSpec lower = ground;
            RoomSpec upper = UpperOf(ground);
            lower.RoofStyle = RoofStyle.None;
            Room(lower, ref world, plan);
            var upperPlan = new NativeList<PlannedVoxel>(512, Allocator.Temp);
            Room(upper, ref world, upperPlan);

            // The stairs run along the longer side, by the wall opposite the door's side.
            bool alongX = ground.Size.x >= ground.Size.y;
            int3 c = ground.Corner;
            int3 step = alongX ? new int3(1, 0, 0) : new int3(0, 0, 1);
            int3 start = alongX ? new int3(c.x + 1, c.y, c.z + ground.Size.y - 2) : new int3(c.x + ground.Size.x - 2, c.y, c.z + 1);
            if (ground.DoorSide == 2 && alongX) start.z = c.z + 1;
            if (ground.DoorSide == 1 && !alongX) start.x = c.x + 1;
            int rise = ground.WallHeight;
            var stairs = new NativeHashSet<int3>(rise * 4, Allocator.Temp);
            var gap = new NativeHashSet<int3>(rise, Allocator.Temp);
            for (int i = 1; i <= rise; i++)
            {
                int3 block = start + step * (i - 1) + new int3(0, i, 0);
                stairs.Add(block);
                // Room over the step for the body (and the step up to the next one): cut the upper floor there.
                if (block.y + 1 + CharacterScale.BodyCells >= upper.Corner.y)
                    gap.Add(new int3(block.x, upper.Corner.y, block.z));
            }
            // Under the stairs it stays clear; the lower plan's clearing must not fight the steps.
            for (int i = plan.Length - 1; i >= 0; i--)
                if (stairs.Contains(plan[i].Voxel)) plan.RemoveAtSwapBack(i);
            foreach (int3 s in stairs) plan.Add(new PlannedVoxel { Voxel = s, Block = ground.Floor, Stage = BuildStage.Walls });
            foreach (PlannedVoxel p in upperPlan)
                if (!gap.Contains(p.Voxel)) plan.Add(p);
            upperPlan.Dispose();
            stairs.Dispose();
            gap.Dispose();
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
                if (spec.IsOpen(side)) continue;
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

        /// <summary>A straight wall: the columns from A to B along the row they share (x or z,
        /// whichever is longer), Height voxels tall from A's level.</summary>
        public static void WallLine(int3 a, int3 b, int height, ushort block, NativeList<PlannedVoxel> plan)
        {
            int3 d = b - a;
            bool alongX = math.abs(d.x) >= math.abs(d.z);
            int from = alongX ? math.min(a.x, b.x) : math.min(a.z, b.z), to = alongX ? math.max(a.x, b.x) : math.max(a.z, b.z);
            for (int c = from; c <= to; c++)
            for (int h = 0; h < height; h++)
                plan.Add(new PlannedVoxel
                {
                    Voxel = alongX ? new int3(c, a.y + h, a.z) : new int3(a.x, a.y + h, c),
                    Block = block,
                    Stage = BuildStage.Walls,
                });
        }

        /// <summary>Would taking these voxels out leave something built hanging? Everything solid
        /// touching them must still reach natural ground through what stays.</summary>
        public static PlanCheck CheckRemoval(NativeHashSet<int3> removed, ref VoxelReader world, int limit = 6000)
        {
            var check = new PlanCheck();
            var seen = new NativeHashSet<int3>(256, Allocator.Temp);
            var queue = new NativeQueue<int3>(Allocator.Temp);
            foreach (int3 r in removed)
            for (int f = 0; f < 6; f++)
            {
                int3 start = r + VoxelMath.FaceDirections[f];
                if (removed.Contains(start) || !world.IsStructural(start) || Exploration.IsNaturalGround(world.Block(start))) continue;
                // Walk what is built from here: is natural ground reached?
                seen.Clear();
                queue.Clear();
                seen.Add(start);
                queue.Enqueue(start);
                bool grounded = false;
                while (!grounded && queue.TryDequeue(out int3 v) && seen.Count < limit)
                    for (int g = 0; g < 6 && !grounded; g++)
                    {
                        int3 n = v + VoxelMath.FaceDirections[g];
                        if (removed.Contains(n) || !world.IsStructural(n)) continue;
                        if (Exploration.IsNaturalGround(world.Block(n))) { grounded = true; break; }
                        if (seen.Add(n)) queue.Enqueue(n);
                    }
                if (!grounded && seen.Count < limit)
                {
                    if (check.ProblemCount++ == 0) check.FirstProblem = start;
                    check.Problem = PlanProblem.Floating;
                }
            }
            seen.Dispose();
            queue.Dispose();
            return check;
        }

        /// <summary>A new door or window in a finished room's wall at a clicked wall voxel: the
        /// cells to open and the part to fit. False where it does not fit (a corner, off the wall,
        /// too near the corners, a wall too low).</summary>
        public static bool OpeningAt(in RoomSpec spec, int3 wallVoxel, bool door, NativeList<int3> cells, out SiteOpening opening)
        {
            opening = default;
            cells.Clear();
            int x0 = spec.Corner.x, z0 = spec.Corner.z;
            int x1 = x0 + spec.Size.x - 1, z1 = z0 + spec.Size.y - 1;
            int x = wallVoxel.x, z = wallVoxel.z;
            int side = z == z0 && x > x0 && x < x1 ? 0 : x == x1 && z > z0 && z < z1 ? 1 : z == z1 && x > x0 && x < x1 ? 2 : x == x0 && z > z0 && z < z1 ? 3 : -1;
            if (side < 0) return false;
            int along = side == 0 || side == 2 ? x : z;
            int lo = side == 0 || side == 2 ? x0 + 1 : z0 + 1, hi = side == 0 || side == 2 ? x1 - 1 : z1 - 1;
            int width = door ? DoorWidth : WindowWidth;
            int start = door ? along - DoorWidth / 2 : along;
            if (start < lo || start + width - 1 > hi) return false;
            int bottom = door ? 1 : math.clamp(wallVoxel.y - spec.Corner.y, 1, math.max(1, spec.WallHeight - 2));
            int top = door ? DoorHeight : bottom + 1;
            if (top >= spec.WallHeight) return false;
            for (int a = start; a < start + width; a++)
            for (int h = bottom; h <= top; h++)
                cells.Add(side == 0 || side == 2 ? new int3(a, spec.Corner.y + h, side == 0 ? z0 : z1) : new int3(side == 1 ? x1 : x0, spec.Corner.y + h, a));
            byte orientation = side switch { 0 => (byte)4, 1 => (byte)6, 2 => (byte)0, _ => (byte)2 };
            int3 anchor = side == 0 || side == 2 ? new int3(door ? along : start, spec.Corner.y + bottom, side == 0 ? z0 : z1)
                                                 : new int3(side == 1 ? x1 : x0, spec.Corner.y + bottom, door ? along : start);
            if (!door)
            {
                int3 alongDir = side == 0 || side == 2 ? new int3(1, 0, 0) : new int3(0, 0, 1);
                int3 right = Hearth.Voxels.Mechanics.Directions.RotateOffset(new int3(1, 0, 0), orientation);
                if (!right.Equals(alongDir)) anchor += alongDir;
            }
            opening = new SiteOpening { Cell = anchor, Orientation = orientation, Door = door };
            return true;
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
        public static PlanCheck Check(NativeArray<PlannedVoxel> plan, ref VoxelReader world) => Check(plan, ref world, default);

        /// <summary>The check, also listing every voxel with a problem (when the list is given).</summary>
        public static PlanCheck Check(NativeArray<PlannedVoxel> plan, ref VoxelReader world, NativeList<int3> problems) => Check(plan, ref world, problems, default);

        /// <summary>The check, with the voxels other plans will put up (blueprints and sites not
        /// yet built) holding it up too: a roof can be drawn on walls still on paper.</summary>
        public static PlanCheck Check(NativeArray<PlannedVoxel> plan, ref VoxelReader world, NativeList<int3> problems, NativeHashSet<int3> planned)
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
                    if (problems.IsCreated) problems.Add(p.Voxel);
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
                    if (!solid.Contains(n) && !cleared.Contains(n) && (world.IsStructural(n) || planned.IsCreated && planned.Contains(n)))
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
                if (problems.IsCreated) problems.Add(p.Voxel);
            }

            solid.Dispose();
            cleared.Dispose();
            reached.Dispose();
            queue.Dispose();
            return check;
        }
    }
}
