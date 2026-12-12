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
        public bool Done;
    }

    /// <summary>A column of scaffolding the site put up to reach high work. Cells Base.y up to
    /// Base.y + Height - 1. Costs one plank while it stands; the plank comes back when it is taken down.</summary>
    [InternalBufferCapacity(4)]
    /// <summary>A window or door a room's plan leaves open: its lower cell (in the wall) and which
    /// way is out (an orientation, as placed parts use). Put in when the room is finished.</summary>
    public struct SiteOpening : IBufferElementData
    {
        public int3 Cell;
        public byte Orientation;
        /// <summary>A door rather than a window (its cell is the doorway's lowest).</summary>
        public bool Door;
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
        /// <summary>The work is too high and there is no plank for scaffolding.</summary>
        NoScaffoldMaterial,
        /// <summary>Too high to reach and no free column next to it for scaffolding.</summary>
        Unreachable,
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
            BlockReason.NoScaffoldMaterial => "falta tábua para andaime",
            BlockReason.Unreachable => "fora de alcance, sem lugar para andaime",
            _ => "",
        };
    }

    public static class ConstructionApi
    {
        public const int DefaultBuilders = 2;
        public const float DefaultSecondsPerVoxel = 1.5f;

        /// <summary>Check a plan and, if it is buildable, open a site for it. The plan's voxels
        /// are sorted by stage and height so the site works bottom-up.</summary>
        public static PlanCheck Submit(EntityManager em, NativeList<PlannedVoxel> plan, out Entity site, int builders = DefaultBuilders)
        {
            site = Entity.Null;
            VoxelReader world = VoxelReader.Create(em);
            PlanCheck check = BuildPlanner.Check(plan.AsArray(), ref world);
            if (!check.Ok)
                return check;

            plan.Sort(new StageThenHeight());
            site = em.CreateEntity(typeof(ConstructionSite), typeof(BuildTask), typeof(ScaffoldTower));
            em.SetName(site, "ConstructionSite");
            em.SetComponentData(site, new ConstructionSite
            {
                Builders = builders,
                SecondsPerVoxel = DefaultSecondsPerVoxel,
                Remaining = plan.Length,
                Total = plan.Length,
                Version = 1,
            });
            DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site);
            tasks.EnsureCapacity(plan.Length);
            foreach (PlannedVoxel p in plan)
                tasks.Add(new BuildTask { Voxel = p.Voxel, Block = p.Block, Stage = p.Stage });
            return check;
        }

        /// <summary>Plan a room and submit it.</summary>
        public static PlanCheck SubmitRoom(EntityManager em, in RoomSpec spec, out Entity site, int builders = DefaultBuilders)
        {
            VoxelReader world = VoxelReader.Create(em);
            var plan = new NativeList<PlannedVoxel>(512, Allocator.Temp);
            BuildPlanner.Room(spec, ref world, plan);
            PlanCheck check = Submit(em, plan, out site, builders);
            plan.Dispose();
            if (check.Ok)
            {
                var openings = em.AddBuffer<SiteOpening>(site);
                BuildPlanner.Openings(spec, openings);
                MarkTreesInTheWay(em, spec);
            }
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
                if (world.IsStructural(v) && world.Block(v) != BlockIds.Bedrock)
                    plan.Add(new PlannedVoxel { Voxel = v, Block = BlockIds.Air, Stage = BuildStage.Foundation });
            }
            PlanCheck check = Submit(em, plan, out site, builders: 0);
            plan.Dispose();
            if (check.Ok)
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                s.Mining = true;
                em.SetComponentData(site, s);
            }
            return check;
        }

        /// <summary>A ladder up a wall: a column of ladder voxels in front of it, from the floor to the wall's top.</summary>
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
