using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Construction
{
    /// <summary>One voxel of work on a site: make Voxel into Block (Air: clear it).</summary>
    [InternalBufferCapacity(0)]
    public struct BuildTask : IBufferElementData
    {
        public int3 Voxel;
        public ushort Block;
        public BuildStage Stage;
        public bool Done, Resurface;
    }

    /// <summary>A column of scaffolding the site put up to reach high work. Cells Base.y up to
    /// Base.y + Height - 1. Costs one log while it stands; the log comes back when it is taken down.</summary>
    [InternalBufferCapacity(4)]
    /// <summary>A window or door a room's plan leaves open: its lower cell (in the wall) and which
    /// way is out (an orientation, as placed parts use). Put in when the room is finished.</summary>
    public struct SiteOpening : IBufferElementData
    {
        public int3 Cell;
        public byte Orientation;
        /// <summary>A door rather than a window (its cell is the doorway's lowest).</summary>
        public bool Door;
        public byte Style;
    }

    public struct ScaffoldTower : IBufferElementData
    {
        public int3 Base;
        public int Height;
        public int Top => Base.y + Height - 1;
    }

    public enum SiteStatus : byte
    {
        Building,
        /// <summary>Nothing can be done right now; <see cref="ConstructionSite.Reason"/> says why.</summary>
        Blocked,
        Complete,
    }

    /// <summary>Why a site is waiting. Shown to the player so they can fix it.</summary>
    public enum BlockReason : byte
    {
        None,
        /// <summary>The next voxels have nothing under or beside them yet (normal mid-build; rare as a final state).</summary>
        WaitingForSupport,
        NoMaterial,
        /// <summary>The work is too high and there is no log for scaffolding.</summary>
        NoScaffoldMaterial,
        /// <summary>Too high to reach and no free column next to it for scaffolding.</summary>
        Unreachable,
        /// <summary>A tree's trunk stands where the building goes: it waits for it to be felled.</summary>
        TreeInTheWay,
        /// <summary>H4-1: cristal só sai com picareta de ferro.</summary>
        NeedsIronPickaxe,
    }

    /// <summary>
    /// A building under construction: its plan as <see cref="BuildTask"/>s, plus scaffolding.
    /// Builders here are abstract (a count and a speed) until villagers exist; they obey the same
    /// rules villagers will: the current stage only, nothing placed without support, material from
    /// the stock, and only within reach of a standing position (scaffolding otherwise).
    /// </summary>
    public struct ConstructionSite : IComponentData
    {
        public int Builders;
        public float SecondsPerVoxel;
        /// <summary>Work banked toward the next voxel, in voxels.</summary>
        public float Work;
        public BuildStage Stage;
        public SiteStatus Status;
        public BlockReason Reason;
        public int3 ReasonVoxel;
        public int Remaining;
        public int Total;
        /// <summary>Bumped whenever the remaining plan changes, so its preview mesh is rebuilt.</summary>
        public uint Version;
        /// <summary>A dig: only miners work on it, and what they remove drops as items.</summary>
        public bool Mining;
        /// <summary>Taking something built down: what the builders remove goes back as its material.</summary>
        public bool Refund;
        /// <summary>Still a plan on paper (Stonehearth's blueprint): drawn and shown, but nobody
        /// works on it or fetches its material until the player orders it built.</summary>
        public bool Draft;
        public bool Paused;
        /// <summary>Seconds since a worker last reported Reason (villager-built sites).</summary>
        public float ReasonAge;

        public string Describe()
        {
            string stage = Stage switch
            {
                BuildStage.Foundation => "fundação",
                BuildStage.Walls => "paredes",
                BuildStage.Mechanisms => "mecanismos",
                _ => "telhado",
            };
            string state = Status switch
            {
                SiteStatus.Complete => Mining ? "escavada" : "pronta",
                SiteStatus.Blocked => "parada: " + ReasonText(Reason),
                _ => "construindo " + stage,
            };
            return $"{Total - Remaining}/{Total} · {state}";
        }

        public static string ReasonText(BlockReason reason) => reason switch
        {
            BlockReason.WaitingForSupport => "sem apoio",
            BlockReason.NoMaterial => "falta material",
            BlockReason.NoScaffoldMaterial => "falta tora para andaime",
            BlockReason.Unreachable => "sem acesso, nem lugar para andaime",
            BlockReason.TreeInTheWay => "uma árvore no caminho: falta cortá-la",
            BlockReason.NeedsIronPickaxe => "cristal só sai com picareta de ferro",
            _ => "",
        };
    }

    public static partial class ConstructionApi
    {
        public const int DefaultBuilders = 2;
        public const float DefaultSecondsPerVoxel = 1.5f;

        /// <summary>Planning mode (as in Stonehearth): what the building tools draw stays a
        /// blueprint (Draft) until <see cref="BuildDrafts"/>.</summary>
        public static bool Drafting;

        /// <summary>The blueprints waiting for an order, and what they would take (in items, the
        /// way builders spend them: one log or stone for every BuildCredit blocks).</summary>
        public static int Drafts(EntityManager em, System.Collections.Generic.Dictionary<Item, int> cost)
        {
            cost?.Clear();
            var blocks = new System.Collections.Generic.Dictionary<Item, int>();
            int n = 0;
            using (var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    if (!em.GetComponentData<ConstructionSite>(e).Draft) continue;
                    n++;
                    if (cost == null) continue;
                    foreach (BuildTask t in em.GetBuffer<BuildTask>(e))
                        if (!t.Done && t.Block != BlockIds.Air && Colony.CostOf(t.Block, out Item item))
                        {
                            blocks.TryGetValue(item, out int c);
                            blocks[item] = c + 1;
                        }
                }
            if (cost != null)
                foreach (var pair in blocks) cost[pair.Key] = BuildCredit.Resources(pair.Value);
            return n;
        }

        /// <summary>Every voxel the open sites (blueprints included) are still to put up.</summary>
        static NativeHashSet<int3> PlannedVoxels(EntityManager em, Entity ignore = default)
        {
            var set = new NativeHashSet<int3>(256, Allocator.Temp);
            using var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(e);
                if (e == ignore || s.Status == SiteStatus.Complete || s.Mining || s.Refund) continue;
                foreach (BuildTask t in em.GetBuffer<BuildTask>(e))
                    if (!t.Done && t.Block != BlockIds.Air) set.Add(t.Voxel);
            }
            return set;
        }

        /// <summary>What a site still needs, in items (one for every BuildCredit blocks).</summary>
        public static void SiteCost(EntityManager em, Entity site, System.Collections.Generic.Dictionary<Item, int> cost)
        {
            cost.Clear();
            var blocks = new System.Collections.Generic.Dictionary<Item, int>();
            foreach (BuildTask t in em.GetBuffer<BuildTask>(site))
                if (!t.Done && t.Block != BlockIds.Air && Colony.CostOf(t.Block, out Item item))
                    blocks[item] = (blocks.TryGetValue(item, out int n) ? n : 0) + 1;
            foreach (var pair in blocks) cost[pair.Key] = BuildCredit.Resources(pair.Value);
        }

        /// <summary>Nothing of this site built yet.</summary>
        public static bool Untouched(EntityManager em, Entity site)
        {
            foreach (BuildTask t in em.GetBuffer<BuildTask>(site)) if (t.Done) return false;
            return true;
        }

        /// <summary>A house blueprint drawn again with other walls, height or roof (its doors and
        /// windows come back where the room puts them). Only before anything of it is built.</summary>
        public static PlanCheck ReplanRoom(EntityManager em, Entity site, in RoomSpec room, int storeys, out Entity again)
        {
            again = site;
            if (!em.Exists(site) || !Untouched(em, site)) return new PlanCheck { Problem = PlanProblem.Empty };
            bool draft = em.GetComponentData<ConstructionSite>(site).Draft;
            var kept = new NativeList<SiteOpening>(8, Allocator.Temp);
            if (em.HasBuffer<SiteOpening>(site)) kept.AddRange(em.GetBuffer<SiteOpening>(site).AsNativeArray());
            var furniture = new NativeList<Hearth.Voxels.Mechanics.SiteFixture>(8, Allocator.Temp);
            if (em.HasBuffer<Hearth.Voxels.Mechanics.SiteFixture>(site)) furniture.AddRange(em.GetBuffer<Hearth.Voxels.Mechanics.SiteFixture>(site).AsNativeArray());
            RoomSpec before = em.HasComponent<BuildingSpec>(site) ? em.GetComponentData<BuildingSpec>(site).Room : room;
            em.DestroyEntity(site);
            bool was = Drafting;
            Drafting = draft;
            PlanCheck check = storeys >= 2 ? SubmitTwoStoreys(em, room, out again, builders: 0) : SubmitRoom(em, room, out again, builders: 0);
            // Refused (it would not stand): the blueprint stays as it was.
            if (!check.Ok) { if (storeys >= 2) SubmitTwoStoreys(em, before, out again, builders: 0); else SubmitRoom(em, before, out again, builders: 0); }
            Drafting = was;
            // The doors and windows drawn by hand come back where they were (if they still fit).
            if (em.Exists(again))
            {
                RoomSpec now = em.GetComponentData<BuildingSpec>(again).Room;
                var cells = new NativeList<int3>(16, Allocator.Temp);
                foreach (SiteOpening old in kept)
                {
                    bool there = false;
                    if (em.HasBuffer<SiteOpening>(again))
                        foreach (SiteOpening o in em.GetBuffer<SiteOpening>(again)) there |= o.Cell.Equals(old.Cell);
                    if (there) continue;
                    int3[] tries = { old.Cell, old.Cell - new int3(1, 0, 0), old.Cell - new int3(0, 0, 1) };
                    foreach (int3 c in tries)
                        if (BuildPlanner.OpeningAt(now, c, old.Door, cells, out SiteOpening op) && op.Cell.Equals(old.Cell) && op.Orientation == old.Orientation)
                        {
                            op.Style = old.Style;
                            TryOpenInPlan(em, now, cells, op, out _);
                            break;
                        }
                }
                cells.Dispose();
                // The furniture still inside the new walls stays in the plan.
                int oldFeet = before.Corner.y + 1;
                foreach (var kept2 in furniture)
                {
                    var f = kept2;
                    // Upstairs furniture follows the upper floor (its height moves with the walls');
                    // a house now of one storey loses it.
                    if (f.Anchor.y != oldFeet)
                    {
                        if (storeys < 2) continue;
                        f.Anchor.y = BuildPlanner.UpperOf(now).Corner.y + 1;
                    }
                    if (f.Anchor.x > now.Corner.x && f.Anchor.x < now.Corner.x + now.Size.x - 1 && f.Anchor.z > now.Corner.z && f.Anchor.z < now.Corner.z + now.Size.y - 1)
                    {
                        if (!em.HasBuffer<Hearth.Voxels.Mechanics.SiteFixture>(again)) em.AddBuffer<Hearth.Voxels.Mechanics.SiteFixture>(again);
                        em.GetBuffer<Hearth.Voxels.Mechanics.SiteFixture>(again).Add(f);
                    }
                }
            }
            kept.Dispose();
            furniture.Dispose();
            return check;
        }

        /// <summary>The open site (not a dig) that is still to put something at this voxel.</summary>
        public static Entity SiteAt(EntityManager em, int3 voxel)
        {
            using var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(e);
                if (s.Status == SiteStatus.Complete || s.Mining) continue;
                foreach (BuildTask t in em.GetBuffer<BuildTask>(e))
                    if (!t.Done && t.Block != BlockIds.Air && t.Voxel.Equals(voxel)) return e;
            }
            return Entity.Null;
        }

        public static bool Diggable(ushort block) => Exploration.IsNaturalGround(block)
            && block != BlockIds.Bedrock && block != BlockIds.Farmland;

        static PlanCheck Occupied(int3 cell) => new PlanCheck
            { Problem = PlanProblem.Occupied, FirstProblem = cell, ProblemCount = 1 };

        // Only queue work. Nothing in the world changes while the player edits the blueprint.
        static PlanCheck GroundColumn(NativeList<PlannedVoxel> plan, ref VoxelReader world,
            int3 floor, ushort block, ushort foundation, int clearance)
        {
            if (!world.IsLoaded(floor)) return new PlanCheck { Problem = PlanProblem.NotLoaded, FirstProblem = floor, ProblemCount = 1 };
            ushort here = world.Block(floor);
            if (world.IsStructural(floor) && here != block && !Diggable(here)) return Occupied(floor);
            for (int dy = 1; dy <= clearance; dy++)
            {
                int3 v = floor + new int3(0, dy, 0);
                if (Diggable(world.Block(v)))
                    plan.Add(new PlannedVoxel { Voxel = v, Stage = BuildStage.Foundation, Block = BlockIds.Air });
            }
            plan.Add(new PlannedVoxel { Voxel = floor, Stage = BuildStage.Foundation, Block = block });
            for (int d = 1; d <= BuildPlanner.MaxFoundationDepth; d++)
            {
                int3 v = floor - new int3(0, d, 0);
                if (world.IsStructural(v)) break;
                plan.Add(new PlannedVoxel { Voxel = v, Stage = BuildStage.Foundation, Block = foundation });
            }
            return default;
        }

        /// <summary>Start a blueprint or pause/resume an existing site.</summary>
        public static void SetPaused(EntityManager em, Entity site, bool paused)
        {
            if (!em.Exists(site) || !em.HasComponent<ConstructionSite>(site)) return;
            ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
            if (s.Draft && em.HasComponent<BuildingSpec>(site))
                MarkTreesInTheWay(em, em.GetComponentData<BuildingSpec>(site).Room);
            s.Draft = false;
            s.Paused = paused;
            if (!paused && em.HasComponent<Hearth.Village.WorkFirst>(site))
                em.World.GetExistingSystemManaged<Hearth.Village.VillagerSystem>()?.RequestRecheck();
            s.Version++;
            em.SetComponentData(site, s);
        }

        /// <summary>Every blueprint ordered built: the builders start on them.</summary>
        public static void BuildDrafts(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(ConstructionSite));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(e);
                if (!s.Draft) continue;
                SetPaused(em, e, false);
            }
        }

        /// <summary>Every blueprint thrown away (nothing was built or spent).</summary>
        public static void DiscardDrafts(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(ConstructionSite));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
                if (em.GetComponentData<ConstructionSite>(e).Draft) em.DestroyEntity(e);
        }

        /// <summary>Check a plan and, if it is buildable, open a site for it. The plan's voxels
        /// are sorted by stage and height so the site works bottom-up.</summary>
        public static PlanCheck Submit(EntityManager em, NativeList<PlannedVoxel> plan, out Entity site, int builders = DefaultBuilders)
        {
            site = Entity.Null;
            VoxelReader world = VoxelReader.Create(em);
            NativeHashSet<int3> planned = PlannedVoxels(em);
            PlanCheck check = BuildPlanner.Check(plan.AsArray(), ref world, default, planned);
            planned.Dispose();
            if (!check.Ok)
                return check;

            plan.Sort(new StageThenHeight());
            site = em.CreateEntity(typeof(ConstructionSite), typeof(BuildTask), typeof(ScaffoldTower));
            em.SetName(site, "ConstructionSite");
            em.SetComponentData(site, new ConstructionSite
            {
                Builders = RealWorkers(em) ? 0 : builders,
                SecondsPerVoxel = DefaultSecondsPerVoxel,
                Remaining = plan.Length,
                Total = plan.Length,
                Version = 1,
                Draft = Drafting,
            });
            DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site);
            tasks.EnsureCapacity(plan.Length);
            foreach (PlannedVoxel p in plan)
                tasks.Add(new BuildTask { Voxel = p.Voxel, Block = p.Block, Stage = p.Stage });
            return check;
        }

        /// <summary>Plan a room and submit it.</summary>
        /// <summary>Single blocks placed (or, with Air, taken out: their material comes back), with
        /// the usual cost and support rules.</summary>
        public static PlanCheck SubmitBlocks(EntityManager em, System.Collections.Generic.IReadOnlyList<int3> cells, ushort block, out Entity site)
        {
            var plan = new NativeList<PlannedVoxel>(cells.Count, Allocator.Temp);
            foreach (int3 c in cells) plan.Add(new PlannedVoxel { Voxel = c, Block = block, Stage = BuildStage.Walls });
            PlanCheck check = Submit(em, plan, out site);
            plan.Dispose();
            if (check.Ok && block == BlockIds.Air)
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                s.Refund = true;
                em.SetComponentData(site, s);
            }
            return check;
        }

        /// <summary>A straight wall from A to B (same row), Height blocks tall from A's level.</summary>
        public static PlanCheck SubmitWall(EntityManager em, int3 a, int3 b, int height, ushort block, out Entity site)
        {
            var plan = new NativeList<PlannedVoxel>(64, Allocator.Temp);
            BuildPlanner.WallLine(a, b, height, block, plan);
            PlanCheck check = Submit(em, plan, out site);
            if (check.Ok)
            {
                var wall = new WallSegment { A = a, B = b, Height = height, Block = block };
                site = JoinManual(em, site);
                em.GetBuffer<ManualWall>(site).Add(new ManualWall { Segment = wall });
                RecognizeRoom(em, site, wall);
            }
            plan.Dispose();
            return check;
        }

        /// <summary>Take a wall down: builders remove it and its material comes back. Refused, with
        /// Floating, when what rests on it would be left hanging.</summary>
        public static PlanCheck SubmitRemoveWall(EntityManager em, in WallSegment wall, out Entity site)
        {
            site = Entity.Null;
            VoxelReader world = VoxelReader.Create(em);
            var built = new NativeList<PlannedVoxel>(64, Allocator.Temp);
            BuildPlanner.WallLine(wall.A, wall.B, wall.Height, wall.Block, built);
            var plan = new NativeList<PlannedVoxel>(built.Length, Allocator.Temp);
            var removed = new NativeHashSet<int3>(built.Length, Allocator.Temp);
            foreach (PlannedVoxel p in built)
                if (world.Block(p.Voxel) == wall.Block)
                {
                    plan.Add(new PlannedVoxel { Voxel = p.Voxel, Block = BlockIds.Air, Stage = BuildStage.Walls });
                    removed.Add(p.Voxel);
                }
            built.Dispose();
            PlanCheck check = BuildPlanner.CheckRemoval(removed, ref world);
            removed.Dispose();
            if (!check.Ok) { plan.Dispose(); return check; }
            check = Submit(em, plan, out site);
            plan.Dispose();
            if (check.Ok)
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                s.Refund = true;
                em.SetComponentData(site, s);
            }
            return check;
        }

        /// <summary>Take a finished house down (walls, roof, upper floor; its ground floor stays, with
        /// what stands on it): the builders remove it and its material comes back; its doors and
        /// windows go at once. The house is no longer a house.</summary>
        public static PlanCheck SubmitDemolish(EntityManager em, Entity house, out Entity site)
        {
            site = Entity.Null;
            if (!em.Exists(house) || !em.HasComponent<BuildingSpec>(house)) return new PlanCheck { Problem = PlanProblem.Empty };
            BuildingSpec spec = em.GetComponentData<BuildingSpec>(house);
            RoomSpec room = spec.Room;
            VoxelReader world = VoxelReader.Create(em);
            var built = new NativeList<PlannedVoxel>(1024, Allocator.Temp);
            if (spec.Storeys >= 2) BuildPlanner.TwoStoreys(room, ref world, built); else BuildPlanner.Room(room, ref world, built);
            var plan = new NativeList<PlannedVoxel>(built.Length, Allocator.Temp);
            var removed = new NativeHashSet<int3>(built.Length, Allocator.Temp);
            foreach (PlannedVoxel p in built)
                if (p.Block != BlockIds.Air && p.Voxel.y > room.Corner.y && world.Block(p.Voxel) == p.Block && removed.Add(p.Voxel))
                    plan.Add(new PlannedVoxel { Voxel = p.Voxel, Block = BlockIds.Air, Stage = BuildStage.Walls });
            built.Dispose();
            PlanCheck check = BuildPlanner.CheckRemoval(removed, ref world);
            removed.Dispose();
            if (!check.Ok) { plan.Dispose(); return check; }
            check = Submit(em, plan, out site);
            plan.Dispose();
            if (!check.Ok) return check;
            ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
            s.Refund = true;
            em.SetComponentData(site, s);
            // Doors and windows in its walls go with it.
            int x0 = room.Corner.x, z0 = room.Corner.z, x1 = x0 + room.Size.x - 1, z1 = z0 + room.Size.y - 1;
            var gone = new NativeList<Entity>(8, Allocator.Temp);
            using (var q = em.CreateEntityQuery(typeof(Hearth.Voxels.Mechanics.MechanicalPart)))
            using (var parts = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in parts)
                {
                    var part = em.GetComponentData<Hearth.Voxels.Mechanics.MechanicalPart>(p);
                    if (part.Kind != Hearth.Voxels.Mechanics.PartKind.Door && part.Kind != Hearth.Voxels.Mechanics.PartKind.Window) continue;
                    int3 a = part.Anchor;
                    bool onWall = (a.x == x0 || a.x == x1 || a.z == z0 || a.z == z1) && a.x >= x0 && a.x <= x1 && a.z >= z0 && a.z <= z1 && a.y > room.Corner.y;
                    if (onWall) gone.Add(p);
                }
            foreach (Entity p in gone) Hearth.Voxels.Mechanics.MechanicsApi.Remove(em, p);
            gone.Dispose();
            em.DestroyEntity(house);
            return check;
        }

        /// <summary>The wall (as it was planned) holding this voxel, if any.</summary>
        public static bool TryWallAt(EntityManager em, int3 voxel, out WallSegment wall, out Entity site)
        {
            wall = default;
            site = Entity.Null;
            using var manual = em.CreateEntityQuery(typeof(ManualWall));
            using var all = manual.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
                foreach (ManualWall entry in em.GetBuffer<ManualWall>(e, true))
                {
                    WallSegment part = entry.Segment;
                    if (math.all(voxel.xz >= math.min(part.A.xz, part.B.xz)) && math.all(voxel.xz <= math.max(part.A.xz, part.B.xz))
                        && voxel.y >= part.A.y && voxel.y < part.A.y + part.Height)
                    { wall = part; site = e; return true; }
                }
            using var q = em.CreateEntityQuery(typeof(WallSegment));
            using var walls = q.ToComponentDataArray<WallSegment>(Allocator.Temp);
            using var sites = q.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < walls.Length; i++)
            {
                WallSegment w = walls[i];
                int3 lo = math.min(w.A, w.B), hi = math.max(w.A, w.B);
                if (voxel.x >= lo.x && voxel.x <= hi.x && voxel.z >= lo.z && voxel.z <= hi.z && voxel.y >= w.A.y && voxel.y < w.A.y + w.Height)
                {
                    wall = w;
                    site = sites[i];
                    return true;
                }
            }
            return false;
        }

        /// <summary>A door or window added to a finished building: a small site that opens the
        /// wall there; the part is fitted when it is done.</summary>
        public static PlanCheck SubmitOpening(EntityManager em, in RoomSpec room, int3 wallVoxel, bool door, out Entity site, byte style = 0)
        {
            site = Entity.Null;
            var cells = new NativeList<int3>(16, Allocator.Temp);
            if (!BuildPlanner.OpeningAt(room, wallVoxel, door, cells, out SiteOpening opening))
            {
                cells.Dispose();
                return new PlanCheck { Problem = PlanProblem.Empty };
            }
            opening.Style = style;
            // A house still on paper or going up: the opening goes into its own plan (as in
            // Stonehearth, doors and windows are drawn on the blueprint's walls).
            if (TryOpenInPlan(em, room, cells, opening, out site))
            {
                cells.Dispose();
                return new PlanCheck();
            }
            var plan = new NativeList<PlannedVoxel>(cells.Length, Allocator.Temp);
            foreach (int3 c in cells) plan.Add(new PlannedVoxel { Voxel = c, Block = BlockIds.Air, Stage = BuildStage.Walls });
            PlanCheck check = Submit(em, plan, out site);
            if (check.Ok) em.AddBuffer<SiteOpening>(site).Add(opening);
            plan.Dispose();
            cells.Dispose();
            return check;
        }

        /// <summary>The unfinished site of this room, if its walls are not yet up where the opening
        /// goes: those cells are left empty in its plan and the part is fitted when it is done.</summary>
        static bool TryOpenInPlan(EntityManager em, in RoomSpec room, NativeList<int3> cells, in SiteOpening opening, out Entity site)
        {
            site = Entity.Null;
            using var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildingSpec), typeof(BuildTask));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(e);
                RoomSpec r = em.GetComponentData<BuildingSpec>(e).Room;
                if (s.Status == SiteStatus.Complete || !r.Corner.Equals(room.Corner) || !r.Size.Equals(room.Size)) continue;
                DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(e);
                var at = new NativeList<int>(cells.Length, Allocator.Temp);
                for (int i = 0; i < tasks.Length; i++)
                    if (cells.Contains(tasks[i].Voxel)) at.Add(i);
                bool open = at.Length == cells.Length;
                foreach (int i in at) open &= !tasks[i].Done;
                if (open)
                {
                    foreach (int i in at)
                    {
                        BuildTask t = tasks[i];
                        t.Block = BlockIds.Air;
                        tasks[i] = t;
                    }
                    if (!em.HasBuffer<SiteOpening>(e)) em.AddBuffer<SiteOpening>(e);
                    em.GetBuffer<SiteOpening>(e).Add(opening);
                    s.Version++;
                    em.SetComponentData(e, s);
                    site = e;
                }
                at.Dispose();
                return open;
            }
            return false;
        }

        /// <summary>A door or window taken out of a wall: the part goes and the wall is filled
        /// with the building's own material (a small site).</summary>
        public static PlanCheck SubmitCloseOpening(EntityManager em, Entity part, ushort wall, out Entity site)
        {
            site = Entity.Null;
            if (!em.Exists(part) || !em.HasComponent<Hearth.Voxels.Mechanics.MechanicalPart>(part)) return new PlanCheck { Problem = PlanProblem.Empty };
            var p = em.GetComponentData<Hearth.Voxels.Mechanics.MechanicalPart>(part);
            var cells = new NativeList<int3>(16, Allocator.Temp);
            Hearth.Voxels.Mechanics.PartCatalog.Footprint(p.Kind, p.Anchor, p.Orientation, cells);
            Hearth.Voxels.Mechanics.MechanicsApi.Remove(em, part);
            var plan = new NativeList<PlannedVoxel>(cells.Length, Allocator.Temp);
            foreach (int3 c in cells) plan.Add(new PlannedVoxel { Voxel = c, Block = wall, Stage = BuildStage.Walls });
            PlanCheck check = Submit(em, plan, out site);
            plan.Dispose();
            cells.Dispose();
            return check;
        }

        /// <summary>The finished building whose walls hold this voxel, if any.</summary>
        public static bool TryBuildingAt(EntityManager em, int3 voxel, out RoomSpec room)
        {
            room = default;
            using var q = em.CreateEntityQuery(typeof(BuildingSpec));
            using var specs = q.ToComponentDataArray<BuildingSpec>(Allocator.Temp);
            foreach (BuildingSpec s in specs)
            {
                RoomSpec r = s.Room;
                bool inFootprint = voxel.x >= r.Corner.x && voxel.x < r.Corner.x + r.Size.x && voxel.z >= r.Corner.z && voxel.z < r.Corner.z + r.Size.y;
                if (inFootprint && voxel.y > r.Corner.y && voxel.y <= r.Corner.y + r.WallHeight) { room = r; return true; }
            }
            return false;
        }

        /// <summary>What a plan would take before it is ordered: each material it needs (and what
        /// the stock holds), and every voxel with a problem (floating, outside the loaded land).</summary>
        public static PlanCheck Preview(EntityManager em, NativeList<PlannedVoxel> plan, PlanCost cost, NativeList<int3> problems)
        {
            VoxelReader world = VoxelReader.Create(em);
            cost.Clear();
            // Measured against the stock of the settlement the plan stands in (BASE-3).
            ColonyStock stock = plan.Length > 0 ? Hearth.Village.Settlements.Stock(em, Hearth.Village.Settlements.Of(em, plan[0].Voxel)) : Colony.Stock(em);
            var blocks = new System.Collections.Generic.Dictionary<Item, int>();
            foreach (PlannedVoxel p in plan)
            {
                if (p.Block == BlockIds.Air || world.Block(p.Voxel) == p.Block) continue;
                if (Colony.CostOf(p.Block, out Item item)) blocks[item] = (blocks.TryGetValue(item, out int n) ? n : 0) + 1;
            }
            foreach (var pair in blocks) cost.Add(pair.Key, BuildCredit.Resources(pair.Value));
            cost.Have(stock);
            if (problems.IsCreated) problems.Clear();
            NativeHashSet<int3> planned = PlannedVoxels(em);
            PlanCheck check = BuildPlanner.Check(plan.AsArray(), ref world, problems, planned);
            planned.Dispose();
            return check;
        }

        public static PlanCheck PreviewRoom(EntityManager em, in RoomSpec spec, PlanCost cost, NativeList<int3> problems)
        {
            VoxelReader world = VoxelReader.Create(em);
            var plan = new NativeList<PlannedVoxel>(512, Allocator.Temp);
            BuildPlanner.Room(spec, ref world, plan);
            PlanCheck check = Preview(em, plan, cost, problems);
            plan.Dispose();
            return check;
        }

        public static PlanCheck PreviewTwoStoreys(EntityManager em, in RoomSpec spec, PlanCost cost, NativeList<int3> problems)
        {
            VoxelReader world = VoxelReader.Create(em);
            var plan = new NativeList<PlannedVoxel>(1024, Allocator.Temp);
            BuildPlanner.TwoStoreys(spec, ref world, plan);
            PlanCheck check = Preview(em, plan, cost, problems);
            plan.Dispose();
            return check;
        }

        // As prévias das outras ferramentas: o mesmo plano que a ordem faria, só contado e conferido (o custo e o
        // motivo aparecem no cursor antes do clique).

        static PlanCheck PreviewOf(EntityManager em, PlanCost cost, System.Func<NativeList<PlannedVoxel>, PlanCheck> fill)
        {
            var plan = new NativeList<PlannedVoxel>(128, Allocator.Temp);
            PlanCheck check = fill(plan);
            if (check.Ok) check = Preview(em, plan, cost, default);
            else cost.Clear();
            plan.Dispose();
            return check;
        }

        public static PlanCheck PreviewFloor(EntityManager em, int3 min, int3 max, ushort block, PlanCost cost) =>
            PreviewOf(em, cost, plan => FloorPlan(em, min, max, block, plan));

        public static PlanCheck PreviewWall(EntityManager em, int3 a, int3 b, int height, ushort block, PlanCost cost) =>
            PreviewOf(em, cost, plan => { BuildPlanner.WallLine(a, b, height, block, plan); return default; });

        public static PlanCheck PreviewRoof(EntityManager em, RoomSpec spec, PlanCost cost) =>
            PreviewOf(em, cost, plan => { BuildPlanner.Roof(spec, plan); return default; });

        public static PlanCheck PreviewStairs(EntityManager em, int3 bottom, int3 forward, int rise, ushort block, PlanCost cost) =>
            PreviewOf(em, cost, plan => { StairsPlan(em, bottom, forward, rise, block, plan); return default; });

        public static PlanCheck PreviewBlocks(EntityManager em, System.Collections.Generic.IReadOnlyList<int3> cells, ushort block, PlanCost cost) =>
            PreviewOf(em, cost, plan =>
            {
                foreach (int3 c in cells) plan.Add(new PlannedVoxel { Voxel = c, Block = block, Stage = BuildStage.Walls });
                return default;
            });

        /// <summary>A house of two storeys, with stairs inside (one site; the upper floor waits for the walls below).</summary>
        public static PlanCheck SubmitTwoStoreys(EntityManager em, in RoomSpec spec, out Entity site, int builders = DefaultBuilders)
        {
            site = Entity.Null;
            if (!BuildPlanner.FitsStairs(spec)) return new PlanCheck { Problem = PlanProblem.Empty };
            VoxelReader world = VoxelReader.Create(em);
            var plan = new NativeList<PlannedVoxel>(1024, Allocator.Temp);
            BuildPlanner.TwoStoreys(spec, ref world, plan);
            PlanCheck check = Submit(em, plan, out site, builders);
            plan.Dispose();
            if (check.Ok)
            {
                var openings = em.AddBuffer<SiteOpening>(site);
                BuildPlanner.Openings(spec, openings);
                BuildPlanner.Openings(BuildPlanner.UpperOf(spec), openings);
                if (!Drafting) MarkTreesInTheWay(em, spec);
                em.AddComponentData(site, new BuildingSpec { Room = spec, Storeys = 2 });
            }
            return check;
        }

        public static PlanCheck SubmitRoom(EntityManager em, in RoomSpec spec, out Entity site, int builders = DefaultBuilders)
        {
            VoxelReader world = VoxelReader.Create(em);
            var plan = new NativeList<PlannedVoxel>(512, Allocator.Temp);
            BuildPlanner.Room(spec, ref world, plan);
            // A room drawn against another (Stonehearth's joined rooms): one wall between them,
            // with a doorway through it.
            var through = new NativeList<int3>(16, Allocator.Temp);
            SharedDoorways(em, spec, through);
            if (through.Length > 0)
            {
                for (int i = plan.Length - 1; i >= 0; i--)
                    if (through.Contains(plan[i].Voxel)) plan.RemoveAtSwapBack(i);
                foreach (int3 c in through)
                    if (world.IsStructural(c)) plan.Add(new PlannedVoxel { Voxel = c, Block = BlockIds.Air, Stage = BuildStage.Walls });
            }
            PlanCheck check = Submit(em, plan, out site, builders);
            plan.Dispose();
            if (check.Ok && through.Length > 0)
            {
                // The neighbour still on paper or going up leaves the doorway open too.
                using var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                {
                    if (e == site || em.GetComponentData<ConstructionSite>(e).Status == SiteStatus.Complete) continue;
                    DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(e);
                    bool changed = false;
                    for (int i = 0; i < tasks.Length; i++)
                    {
                        BuildTask t = tasks[i];
                        if (t.Done || t.Block == BlockIds.Air || !through.Contains(t.Voxel)) continue;
                        t.Block = BlockIds.Air;
                        tasks[i] = t;
                        changed = true;
                    }
                    if (changed)
                    {
                        ConstructionSite s = em.GetComponentData<ConstructionSite>(e);
                        s.Version++;
                        em.SetComponentData(e, s);
                    }
                }
            }
            through.Dispose();
            if (check.Ok)
            {
                var openings = em.AddBuffer<SiteOpening>(site);
                BuildPlanner.Openings(spec, openings);
                if (!Drafting) MarkTreesInTheWay(em, spec);
                em.AddComponentData(site, new BuildingSpec { Room = spec });
            }
            return check;
        }

        /// <summary>Where a new room shares a wall with a room already planned or built at the same
        /// floor: a doorway (three wide, a door tall) in the middle of each shared stretch.</summary>
        static void SharedDoorways(EntityManager em, in RoomSpec room, NativeList<int3> cells)
        {
            using var q = em.CreateEntityQuery(typeof(BuildingSpec));
            using var specs = q.ToComponentDataArray<BuildingSpec>(Allocator.Temp);
            int ax0 = room.Corner.x, az0 = room.Corner.z, ax1 = ax0 + room.Size.x - 1, az1 = az0 + room.Size.y - 1;
            foreach (BuildingSpec b in specs)
            {
                RoomSpec o = b.Room;
                if (o.Corner.y != room.Corner.y) continue;
                int bx0 = o.Corner.x, bz0 = o.Corner.z, bx1 = bx0 + o.Size.x - 1, bz1 = bz0 + o.Size.y - 1;
                // A shared line along x (one's front is the other's back), or along z.
                for (int pass = 0; pass < 2; pass++)
                {
                    bool alongX = pass == 0;
                    int line = -1;
                    bool shares = false;
                    if (alongX && (az0 == bz1 || az1 == bz0)) { line = az0 == bz1 ? az0 : az1; shares = true; }
                    if (!alongX && (ax0 == bx1 || ax1 == bx0)) { line = ax0 == bx1 ? ax0 : ax1; shares = true; }
                    if (!shares) continue;
                    int lo = alongX ? math.max(ax0, bx0) + 1 : math.max(az0, bz0) + 1;
                    int hi = alongX ? math.min(ax1, bx1) - 1 : math.min(az1, bz1) - 1;
                    if (hi - lo + 1 < BuildPlanner.DoorWidth) continue;
                    int mid = (lo + hi) / 2;
                    for (int a = mid - BuildPlanner.DoorWidth / 2; a < mid - BuildPlanner.DoorWidth / 2 + BuildPlanner.DoorWidth; a++)
                        for (int h = 1; h <= BuildPlanner.DoorHeight; h++)
                            cells.Add(alongX ? new int3(a, room.Corner.y + h, line) : new int3(line, room.Corner.y + h, a));
                }
            }
        }

        /// <summary>A roof alone over walls already standing (the roof tool). It must rest on
        /// something: over open ground it is refused as floating.</summary>
        public static PlanCheck SubmitRoof(EntityManager em, in RoomSpec spec, out Entity site, int builders = DefaultBuilders)
        {
            var plan = new NativeList<PlannedVoxel>(256, Allocator.Temp);
            BuildPlanner.Roof(spec, plan);
            PlanCheck check = Submit(em, plan, out site, builders);
            if (check.Ok)
            {
                site = JoinManual(em, site);
                if (em.HasComponent<BuildingSpec>(site))
                {
                    var house = em.GetComponentData<BuildingSpec>(site);
                    if (house.Room.Size.Equals(spec.Size) && house.Room.Corner.xz.Equals(spec.Corner.xz))
                    {
                        house.Room.Roof = spec.Roof;
                        house.Room.RoofStyle = spec.RoofStyle;
                        em.SetComponentData(site, house);
                    }
                }
            }
            plan.Dispose();
            return check;
        }

        /// <summary>Trees standing in a room's way (their trunk, branches or crown in its walls and
        /// roof, or in the room round it its scaffolding needs) are marked for felling, as a player
        /// would have to: leaves are solid, and a crown over the roof leaves no place for scaffolds.</summary>
        public static int MarkTreesInTheWay(EntityManager em, in RoomSpec spec)
        {
            int3 lo = spec.Corner - new int3(2, 0, 2);
            int3 hi = spec.Corner + new int3(spec.Size.x + 1, spec.WallHeight + math.max(spec.Size.x, spec.Size.y) / 2 + 2 + CharacterScale.BodyCells, spec.Size.y + 1);
            VoxelReader reader = VoxelReader.Create(em);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int2 c0 = (int2)math.floor((float2)(lo.xz - Flora.CrownRadius) / Flora.Grid);
            int2 c1 = (int2)math.floor((float2)(hi.xz + Flora.CrownRadius) / Flora.Grid);
            DynamicBuffer<Hearth.Village.HarvestOrder> orders = em.GetBuffer<Hearth.Village.HarvestOrder>(Colony.Ensure(em));
            int marked = 0;
            foreach (TreeSite t in TreeScanJob.Scan(ctx, c0, c1))
            {
                if (!reader.IsLoaded(t.Base) || reader.Block(t.Base) != BlockIds.Log || !Flora.Touches(t, lo, hi)) continue;
                bool known = false;
                for (int i = 0; i < orders.Length; i++) known |= orders[i].Voxel.Equals(t.Base);
                if (known) continue;
                orders.Add(new Hearth.Village.HarvestOrder { Kind = Hearth.Village.HarvestKind.Tree, Voxel = t.Base });
                marked++;
            }
            return marked;
        }

        /// <summary>Dig out the solid ground in a box (never bedrock): a site only miners work on,
        /// top layer first; what they remove drops as items.</summary>
        public static PlanCheck SubmitDig(EntityManager em, int3 min, int3 max, out Entity site)
        {
            VoxelReader world = VoxelReader.Create(em);
            var plan = new NativeList<PlannedVoxel>(256, Allocator.Temp);
            for (int y = max.y; y >= min.y; y--)
            for (int z = min.z; z <= max.z; z++)
            for (int x = min.x; x <= max.x; x++)
            {
                var v = new int3(x, y, z);
                ushort block = world.Block(v);
                // Trees are felled whole (the woodcutter's), never dug out block by block.
                bool tree = block == BlockIds.Log || block == BlockIds.OakLeaves || block == BlockIds.PineLeaves;
                if (world.IsStructural(v) && block != BlockIds.Bedrock && !tree)
                    plan.Add(new PlannedVoxel { Voxel = v, Block = BlockIds.Air, Stage = BuildStage.Foundation });
            }
            PlanCheck check = Submit(em, plan, out site, builders: 0);
            if (check.Ok) WarnGuarded(em, plan, world);
            plan.Dispose();
            if (check.Ok)
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                s.Mining = true;
                em.SetComponentData(site, s);
            }
            return check;
        }

        /// <summary>Dig out just these blocks (a loose rock, an ore vein clicked on): a miners' site.</summary>
        public static PlanCheck SubmitDigCells(EntityManager em, System.Collections.Generic.IList<int3> cells, out Entity site)
        {
            VoxelReader world = VoxelReader.Create(em);
            var plan = new NativeList<PlannedVoxel>(cells.Count, Allocator.Temp);
            foreach (int3 v in cells)
                if (world.IsStructural(v) && world.Block(v) != BlockIds.Bedrock)
                    plan.Add(new PlannedVoxel { Voxel = v, Block = BlockIds.Air, Stage = BuildStage.Foundation });
            PlanCheck check = Submit(em, plan, out site, builders: 0);
            if (check.Ok) WarnGuarded(em, plan, world);
            plan.Dispose();
            if (check.Ok)
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                s.Mining = true;
                em.SetComponentData(site, s);
            }
            return check;
        }

        /// <summary>H4-1: a porta de uma ruína marcada para cavar: o aviso de que algo a guarda (a
        /// sentinela acorda quando ela cede, haja lutadores por perto ou não).</summary>
        static void WarnGuarded(EntityManager em, NativeList<PlannedVoxel> plan, VoxelReader world)
        {
            foreach (PlannedVoxel p in plan)
                if (world.Block(p.Voxel) == BlockIds.RuinDoor)
                {
                    Hearth.Village.ColonyLog.Post(em, "Porta de ruína marcada: algo guarda este lugar.", Hearth.Village.MessageKind.Danger, p.Voxel);
                    return;
                }
        }

        /// <summary>Is this block marked to be dug out (a miners' site has it still to do)?</summary>
        public static bool MarkedForDigging(EntityManager em, int3 voxel)
        {
            using var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
            using var sites = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in sites)
            {
                if (!em.GetComponentData<ConstructionSite>(e).Mining) continue;
                foreach (BuildTask t in em.GetBuffer<BuildTask>(e, true))
                    if (!t.Done && t.Voxel.Equals(voxel)) return true;
            }
            return false;
        }

        /// <summary>A road over the ground: in each column of the rectangle the top of the ground
        /// (the solid voxel under open air, near the given height) becomes gravel.</summary>
        public static PlanCheck SubmitRoad(EntityManager em, int3 min, int3 max, out Entity site) => SubmitFloor(em, min, max, BlockIds.Road, out site);

        /// <summary>The ground's top over an area laid with a block (a road, a floor of planks or
        /// bricks: Stonehearth's floor tool), following small rises.</summary>
        public static PlanCheck SubmitFloor(EntityManager em, int3 min, int3 max, ushort block, out Entity site)
        {
            var plan = new NativeList<PlannedVoxel>(64, Allocator.Temp);
            PlanCheck check = FloorPlan(em, min, max, block, plan);
            if (!check.Ok) { plan.Dispose(); site = Entity.Null; return check; }
            check = Submit(em, plan, out site);
            if (check.Ok && block != BlockIds.Road) // piso
            {
                var tasks = em.GetBuffer<BuildTask>(site);
                for (int i = 0; i < tasks.Length; i++)
                {
                    BuildTask task = tasks[i];
                    task.Resurface = task.Block != BlockIds.Air && task.Voxel.y == min.y;
                    tasks[i] = task;
                }
                site = JoinManual(em, site);
            }
            plan.Dispose();
            return check;
        }

        static PlanCheck FloorPlan(EntityManager em, int3 min, int3 max, ushort block, NativeList<PlannedVoxel> plan)
        {
            VoxelReader world = VoxelReader.Create(em);
            for (int z = min.z; z <= max.z; z++)
            for (int x = min.x; x <= max.x; x++)
            {
                if (block != BlockIds.Road)
                {
                    PlanCheck column = GroundColumn(plan, ref world, new int3(x, min.y, z), block, BlockIds.Stone, CharacterScale.BodyCells);
                    if (!column.Ok) return column;
                    continue;
                }
                // The ground's top near the clicked height (roads follow small rises).
                for (int y = max.y + 3; y >= min.y - 3; y--)
                {
                    var v = new int3(x, y, z);
                    if (!world.IsStructural(v) || world.IsStructural(v + new int3(0, 1, 0))) continue;
                    ushort top = world.Block(v);
                    if (top != block && top != BlockIds.Bedrock && top != BlockIds.Farmland)
                        plan.Add(new PlannedVoxel { Voxel = v, Block = block, Stage = BuildStage.Foundation });
                    break;
                }
            }
            return default;
        }

        /// <summary>A flight of stairs (Stonehearth's stairs tool): from the cell one stands in, one
        /// step up for each step forward, each step solid down to the ground so it stands on its own.</summary>
        public static PlanCheck SubmitStairs(EntityManager em, int3 bottom, int3 forward, int rise, ushort block, out Entity site)
        {
            var plan = new NativeList<PlannedVoxel>(rise * 4, Allocator.Temp);
            StairsPlan(em, bottom, forward, rise, block, plan);
            PlanCheck check = Submit(em, plan, out site);
            plan.Dispose();
            return check;
        }

        static void StairsPlan(EntityManager em, int3 bottom, int3 forward, int rise, ushort block, NativeList<PlannedVoxel> plan)
        {
            VoxelReader world = VoxelReader.Create(em);
            for (int i = 0; i < rise; i++)
            {
                int3 step = bottom + forward * i + new int3(0, i, 0);
                for (int y = step.y; y >= bottom.y - 3; y--)
                {
                    var v = new int3(step.x, y, step.z);
                    if (y < step.y && world.IsStructural(v)) break;
                    plan.Add(new PlannedVoxel { Voxel = v, Block = block, Stage = BuildStage.Walls });
                }
                // Head room over each step.
                for (int h = 1; h <= 3; h++)
                {
                    var above = step + new int3(0, h, 0);
                    if (world.IsStructural(above)) plan.Add(new PlannedVoxel { Voxel = above, Block = BlockIds.Air, Stage = BuildStage.Foundation });
                }
            }
        }

        /// <summary>A ladder up a wall: a column of ladder voxels in front of it, from the floor to the wall's top.</summary>
        public static PlanCheck RemoveLadder(EntityManager em, int3 at, out Entity site)
        {
            var world = VoxelReader.Create(em);
            var cells = new System.Collections.Generic.List<int3>();
            var up = new int3(0, 1, 0);
            if (world.Block(at) == BlockIds.Ladder)
            {
                while (world.Block(at - up) == BlockIds.Ladder) at -= up;
                for (; world.Block(at) == BlockIds.Ladder; at += up) cells.Add(at);
            }
            return SubmitBlocks(em, cells, BlockIds.Air, out site);
        }

        public static PlanCheck SubmitLadder(EntityManager em, int3 bottom, int height, out Entity site)
        {
            var plan = new NativeList<PlannedVoxel>(height, Allocator.Temp);
            for (int y = 0; y < height; y++)
                plan.Add(new PlannedVoxel { Voxel = bottom + new int3(0, y, 0), Block = BlockIds.Ladder, Stage = BuildStage.Walls });
            PlanCheck check = Submit(em, plan, out site, builders: 0);
            plan.Dispose();
            return check;
        }

        struct StageThenHeight : System.Collections.Generic.IComparer<PlannedVoxel>
        {
            public int Compare(PlannedVoxel a, PlannedVoxel b)
            {
                if (a.Stage != b.Stage) return a.Stage.CompareTo(b.Stage);
                // Clearing goes top-down (nothing left hanging), building bottom-up.
                bool clearA = a.Block == BlockIds.Air, clearB = b.Block == BlockIds.Air;
                if (clearA != clearB) return clearA ? -1 : 1;
                if (a.Voxel.y != b.Voxel.y) return clearA ? b.Voxel.y.CompareTo(a.Voxel.y) : a.Voxel.y.CompareTo(b.Voxel.y);
                if (a.Voxel.z != b.Voxel.z) return a.Voxel.z.CompareTo(b.Voxel.z);
                return a.Voxel.x.CompareTo(b.Voxel.x);
            }
        }
    }
}
