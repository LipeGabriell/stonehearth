using System.Collections.Generic;
using Hearth.Village;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Construction
{
    /// <summary>
    /// Works on construction sites. Each builder turns work time into one voxel at a time:
    ///  1. scaffolding nothing needs any more comes down first (its log returns to the stock);
    ///  2. only the earliest unfinished stage is worked on (foundation, walls, mechanisms, roof);
    ///  3. a voxel is placed only if something structural is under or beside it, so the building
    ///     never floats while it goes up, and only if the stock has its material;
    ///  4. the builder must reach it from a standing position (feet on something solid, room for
    ///     a body): up to CharacterScale.Reach above the feet and ReachRadius columns away. One
    ///     stands on the ground, the floor, scaffolding or roof already laid, never on top of a
    ///     wall. When nothing in the stage is reachable, it raises a scaffold column next to the work.
    /// Edits go through VoxelEditRequest like any other change, so meshes, saves and water follow.
    ///
    /// Placeholder until villagers exist: builders have no position or path, so "reachable" does
    /// not check that a villager could walk to the standing spot, and materials come straight
    /// from the stock counts.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(SubchunkStreamingSystem))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial class ConstructionSystem : SystemBase
    {
        public const int MaxScaffoldHeight = 24;
        /// <summary>Game seconds a blocked site waits before looking again.</summary>
        public const float BlockedRetrySeconds = 0.5f;

        readonly Dictionary<Entity, NativeHashMap<int3, BuildStage>> _planCells = new Dictionary<Entity, NativeHashMap<int3, BuildStage>>();
        NativeHashMap<int3, BuildStage> _plan; // of the site being worked on
        bool _digging;                         // and whether it is a dig
        readonly List<Entity> _stale = new List<Entity>();
        readonly Dictionary<Entity, float> _cooldown = new Dictionary<Entity, float>();
        NativeHashMap<int3, ushort> _overlay;
        NativeList<int3> _spotScan;
        /// <summary>Voxels scaffolding must keep clear: stockpiles, placed objects and the banner.</summary>
        readonly HashSet<int3> _avoid = new HashSet<int3>();
        readonly HashSet<int3> _topsSeen = new HashSet<int3>();
        readonly Dictionary<int3, double> _rejectedBases = new Dictionary<int3, double>();
        readonly List<int3> _expiredBases = new List<int3>();
        double _workTime;

        /// <summary>Give alternatives a chance, then reconsider when excavation may have opened the route.</summary>
        public void RejectScaffoldBase(int3 baseVoxel) => _rejectedBases[baseVoxel] = _workTime + 8.0;
        VoxelReader _world;
        EntityQuery _sites;
        readonly StockBook _stocks = new StockBook();

        protected override void OnCreate()
        {
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<VoxelWorldState>();
            RequireForUpdate<BlockRegistry>();
            _sites = GetEntityQuery(typeof(ConstructionSite), typeof(BuildTask), typeof(ScaffoldTower));
            RequireForUpdate(_sites);
            _overlay = new NativeHashMap<int3, ushort>(64, Allocator.Persistent);
            _spotScan = new NativeList<int3>(128, Allocator.Persistent);
            Colony.Ensure(EntityManager);
        }

        protected override void OnDestroy()
        {
            foreach (NativeHashMap<int3, BuildStage> map in _planCells.Values)
                map.Dispose();
            _planCells.Clear();
            if (_overlay.IsCreated) _overlay.Dispose();
            if (_spotScan.IsCreated) _spotScan.Dispose();
        }

        /// <summary>A site was finished this frame: the building view takes in its roof and walls.</summary>
        static bool s_finishedOne;
        /// <summary>Sites finished so far (all worlds): something new stands, so ways may have opened.</summary>
        public static int Finished;

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            if (s_finishedOne)
            {
                s_finishedOne = false;
                BuildingView.Refresh(em);
            }
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f)
                return;

            bool staffed = em.HasComponent<Hearth.Village.ColonyRules>(colony)
                && em.GetComponentData<Hearth.Village.ColonyRules>(colony).VillagersDoTheWork;
            ForgetRemovedSites();
            _world = VoxelReader.Create(em);
            _avoidKnown = false;
            _overlay.Clear();
            _stocks.Begin(em); // each site takes from its settlement's stock (BASE-3)
            var credits = new System.Collections.Generic.Dictionary<Entity, BuildCredit>(); // one per settlement (BASE-3)
            DynamicBuffer<VoxelEditRequest> edits = em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>());

            using NativeArray<Entity> sites = _sites.ToEntityArray(Allocator.Temp);
            foreach (Entity entity in sites)
            {
                ConstructionSite site = em.GetComponentData<ConstructionSite>(entity);
                if (site.Status == SiteStatus.Complete || site.Draft || site.Paused)
                    continue;
                DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(entity);
                DynamicBuffer<ScaffoldTower> towers = em.GetBuffer<ScaffoldTower>(entity);
                NativeHashMap<int3, BuildStage> planCells = PlanCells(entity, tasks);
                _plan = planCells;
                _digging = site.Mining;

                if (staffed && site.Builders != 0)
                {
                    site.Builders = 0;
                    site.Work = 0;
                    em.SetComponentData(entity, site);
                }
                if (site.Builders <= 0)
                {
                    // Villagers do this site's work (see the worker API below); keep its summary current.
                    for (int i = 0; i < tasks.Length; i++)
                    {
                        BuildTask t = tasks[i];
                        bool satisfied = IsSatisfied(t);
                        if (t.Done)
                        {
                            // A block it laid (or found there) is gone: a tree it counted on was
                            // felled, someone dug it out. It is work to do again, or what stands on
                            // it would wait for support for ever.
                            if (satisfied || t.Block == BlockIds.Air || !_world.IsLoaded(t.Voxel)) continue;
                            t.Done = false;
                            tasks[i] = t;
                            site.Version++;
                            continue;
                        }
                        if (!satisfied) continue;
                        t.Done = true;
                        tasks[i] = t;
                        site.Version++;
                    }
                    site.ReasonAge += dt;
                    BlockReason kept = site.ReasonAge < 3f ? site.Reason : BlockReason.None;
                    Summarize(ref site, tasks, towers, kept != BlockReason.None, kept, site.ReasonVoxel);
                    em.SetComponentData(entity, site);
                    continue;
                }

                site.Work = math.min(site.Work + dt * site.Builders / math.max(site.SecondsPerVoxel, 0.01f), site.Builders + 1);
                if (_cooldown.TryGetValue(entity, out float wait) && wait > 0f)
                {
                    _cooldown[entity] = wait - dt;
                }
                else
                {
                    BlockReason reason = BlockReason.None;
                    int3 reasonVoxel = default;
                    bool stuck = false;
                    Entity owner = tasks.Length > 0 ? _stocks.OwnerOf(tasks[0].Voxel) : Settlements.Village(em);
                    ColonyStock stock = _stocks.Get(owner);
                    if (!credits.TryGetValue(owner, out BuildCredit credit)) credit = BuildCredit.Of(em, owner);
                    while (site.Work >= 1f)
                    {
                        if (!Step(ref site, tasks, towers, planCells, ref stock, ref credit, edits, ref reason, ref reasonVoxel))
                        {
                            stuck = true;
                            break;
                        }
                        site.Work -= 1f;
                    }
                    _stocks.Put(owner, stock);
                    credits[owner] = credit;
                    Summarize(ref site, tasks, towers, stuck, reason, reasonVoxel);
                    _cooldown[entity] = stuck ? BlockedRetrySeconds : 0f;
                }
                em.SetComponentData(entity, site);
            }
            _stocks.End();
            foreach (var paid in credits) BuildCredit.Save(em, paid.Value, paid.Key);
        }

        bool Step(ref ConstructionSite site, DynamicBuffer<BuildTask> tasks, DynamicBuffer<ScaffoldTower> towers,
            NativeHashMap<int3, BuildStage> planCells, ref ColonyStock stock, ref BuildCredit credit, DynamicBuffer<VoxelEditRequest> edits,
            ref BlockReason reason, ref int3 reasonVoxel)
        {
            // 1. Take down scaffolding that no remaining work needs, one voxel at a time.
            for (int i = 0; i < towers.Length; i++)
            {
                ScaffoldTower tower = towers[i];
                if (TowerNeeded(tower, tasks)) continue;
                Edit(edits, new int3(tower.Base.x, tower.Top, tower.Base.z), BlockIds.Air);
                tower.Height--;
                if (tower.Height <= 0)
                {
                    towers.RemoveAt(i);
                    stock.Log++;
                }
                else
                {
                    towers[i] = tower;
                }
                return true;
            }

            // 2. The earliest stage with work left.
            int stage = int.MaxValue;
            for (int i = 0; i < tasks.Length; i++)
                if (!tasks[i].Done) stage = math.min(stage, (int)tasks[i].Stage);
            if (stage == int.MaxValue)
                return false;
            site.Stage = (BuildStage)stage;

            // 3. The lowest voxel of the stage that can be placed from where a builder can stand.
            int scaffoldFor = -1;
            for (int i = 0; i < tasks.Length; i++)
            {
                BuildTask task = tasks[i];
                if (task.Done || (int)task.Stage != stage) continue;
                if (IsSatisfied(task))
                {
                    task.Done = true;
                    tasks[i] = task;
                    site.Version++;
                    continue;
                }
                if (task.Block != BlockIds.Air)
                {
                    if (!IsSupported(task.Voxel, task.Block))
                    {
                        Note(ref reason, ref reasonVoxel, BlockReason.WaitingForSupport, task.Voxel);
                        continue;
                    }
                    if (Colony.CostOf(task.Block, out Item item) && credit.Get(item) < 1 && stock.Get(item) < 1
                        || Colony.AlsoCosts(task.Block, out Item second) && credit.Get(second) < 1 && stock.Get(second) < 1)
                    {
                        Note(ref reason, ref reasonVoxel, BlockReason.NoMaterial, task.Voxel);
                        continue;
                    }
                }
                if (!CanReach(task.Voxel))
                {
                    if (scaffoldFor < 0) scaffoldFor = i;
                    continue;
                }

                if (task.Block != BlockIds.Air && Colony.CostOf(task.Block, out Item cost) && !credit.TryUse(cost))
                {
                    stock.Add(cost, -1);
                    credit.Paid(cost, Colony.BlocksPerUnit(task.Block));
                }
                if (Colony.AlsoCosts(task.Block, out Item also) && !credit.TryUse(also))
                {
                    stock.Add(also, -1);
                    credit.Paid(also, Colony.BlocksPerUnit(task.Block));
                }
                if (task.Block == BlockIds.Air && site.Refund && Colony.CostOf(BlockAt(task.Voxel), out Item back) && credit.GiveBack(back))
                    stock.Add(back, 1); // return recovered material
                if (task.Block == BlockIds.Road) RoadIndex.Mark(EntityManager);
                BuildingView.Placed(task, tasks);
                Edit(edits, task.Voxel, task.Block);
                task.Done = true;
                tasks[i] = task;
                site.Version++;
                return true;
            }

            // 4. Nothing reachable: scaffolding toward the lowest waiting voxel.
            if (scaffoldFor < 0)
                return false;
            int3 target = tasks[scaffoldFor].Voxel;
            switch (RaiseScaffold(target, towers, planCells, ref stock, edits))
            {
                case ScaffoldResult.Raised:
                    return true;
                case ScaffoldResult.NoWood:
                    Note(ref reason, ref reasonVoxel, BlockReason.NoScaffoldMaterial, target);
                    return false;
                default:
                    Note(ref reason, ref reasonVoxel, BlockReason.Unreachable, target);
                    return false;
            }
        }

        static void Summarize(ref ConstructionSite site, DynamicBuffer<BuildTask> tasks, DynamicBuffer<ScaffoldTower> towers,
            bool stuck, BlockReason reason, int3 reasonVoxel)
        {
            int remaining = 0;
            int stage = int.MaxValue;
            for (int i = 0; i < tasks.Length; i++)
            {
                if (tasks[i].Done) continue;
                remaining++;
                stage = math.min(stage, (int)tasks[i].Stage);
            }
            site.Remaining = remaining;
            if (stage != int.MaxValue) site.Stage = (BuildStage)stage;

            if (remaining == 0 && towers.Length == 0)
            {
                if (site.Status != SiteStatus.Complete) { s_finishedOne = true; Finished++; }
                site.Status = SiteStatus.Complete;
                site.Reason = BlockReason.None;
            }
            else if (stuck && remaining > 0)
            {
                site.Status = SiteStatus.Blocked;
                site.Reason = reason;
                site.ReasonVoxel = reasonVoxel;
            }
            else
            {
                site.Status = SiteStatus.Building;
                site.Reason = BlockReason.None;
            }
        }

        /// <summary>Keeps the most important reason: missing material first, then scaffold
        /// material, then no room to reach, then support (which usually resolves itself).</summary>
        static void Note(ref BlockReason reason, ref int3 voxel, BlockReason candidate, int3 at)
        {
            if (Priority(candidate) <= Priority(reason)) return;
            reason = candidate;
            voxel = at;
        }

        static int Priority(BlockReason r) => r switch
        {
            BlockReason.NoMaterial => 4,
            BlockReason.NoScaffoldMaterial => 3,
            BlockReason.Unreachable => 2,
            BlockReason.TreeInTheWay => 2,
            BlockReason.NeedsIronPickaxe => 2,
            BlockReason.WaitingForSupport => 1,
            _ => 0,
        };

        // ---- World reads, with this update's own edits applied on top ----

        void Edit(DynamicBuffer<VoxelEditRequest> edits, int3 voxel, ushort block)
        {
            edits.Add(new VoxelEditRequest { Voxel = voxel, Block = block });
            _overlay[voxel] = block;
        }

        ushort BlockAt(int3 voxel) => _overlay.TryGetValue(voxel, out ushort block) ? block : _world.Block(voxel);

        bool IsSolid(int3 voxel) => _world.IsSolidBlock(BlockAt(voxel));

        bool IsStructural(int3 voxel)
        {
            ushort block = BlockAt(voxel);
            return block != BlockIds.Scaffold && _world.IsSolidBlock(block);
        }

        bool IsSatisfied(in BuildTask task) =>
            task.Block == BlockIds.Air ? (!IsSolid(task.Voxel) && BlockAt(task.Voxel) != BlockIds.Ladder) || (!_digging && task.Stage == BuildStage.Foundation && !ConstructionApi.Diggable(BlockAt(task.Voxel)))
            : BlockAt(task.Voxel) == task.Block || (IsStructural(task.Voxel) && !ConstructionApi.Diggable(BlockAt(task.Voxel)) && !Resurfaces(task.Block) && !IsTreeBlock(BlockAt(task.Voxel)));

        /// <summary>A tree's blocks (its wood, leaves, fruit): they stand in for nothing of a
        /// building, since the tree is felled and they go with it.</summary>
        public static bool IsTreeBlock(ushort block) =>
            block == BlockIds.Log || block == BlockIds.OakLeaves || block == BlockIds.PineLeaves
            || block == BlockIds.Fruit || block == BlockIds.FruitFlower || block == BlockIds.FruitGreen;

        /// <summary>Where Candidates last found the building's work waiting on a tree's trunk (none: -1 y).</summary>
        public int3 TreeInTheWay { get; private set; }

        /// <summary>Blocks laid in place of the ground's top (a road): the ground there does not count as done.</summary>
        public static bool Resurfaces(ushort block) => block == BlockIds.Road;

        bool IsSupported(int3 voxel, ushort block)
        {
            // A ladder stands on the rung below it or hangs from the one above (built down into a pit).
            if (block == BlockIds.Ladder && (BlockAt(voxel - new int3(0, 1, 0)) == BlockIds.Ladder || HangsFromALadder(voxel))) return true;
            for (int d = 0; d < 6; d++)
                if (IsStructural(voxel + VoxelMath.FaceDirections[d]))
                    return true;
            return false;
        }

        /// <summary>Feet in voxel (c, f): something solid underneath and room for the body. Walls
        /// of the building are not a place to stand: nobody walks up there without scaffolding.</summary>
        /// <summary>The rung right above is in place: a villager standing on it reaches down to this one.</summary>
        bool HangsFromALadder(int3 voxel) => BlockAt(voxel + new int3(0, 1, 0)) == BlockIds.Ladder;

        bool IsStandable(int2 column, int feet)
        {
            var under = new int3(column.x, feet - 1, column.y);
            if (!IsSolid(under)) return false;
            if (_plan.IsCreated && _plan.TryGetValue(under, out BuildStage stage)
                && (stage == BuildStage.Walls || stage == BuildStage.Mechanisms)) return false;
            for (int h = 0; h < CharacterScale.BodyCells; h++)
                if (IsSolid(new int3(column.x, feet + h, column.y))) return false;
            return true;
        }

        /// <summary>Some standing position has the voxel within reach: at most Reach above the
        /// feet, one below, ReachRadius columns away, and not inside the builder's own body.</summary>
        bool CanReach(int3 target)
        {
            if (HangsFromALadder(target)) return true;
            int r = CharacterScale.ReachRadius;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                var column = new int2(target.x + dx, target.z + dz);
                for (int feet = target.y + 1; feet >= target.y - CharacterScale.Reach; feet--)
                {
                    if (dx == 0 && dz == 0 && target.y >= feet - 1 && target.y < feet + CharacterScale.BodyCells)
                        continue;
                    if (IsStandable(column, feet))
                        return true;
                }
            }
            return false;
        }

        /// <summary>A tower stays while any remaining work of the site is out of reach from the
        /// ground it stands on: it may be the way up onto a roof whose top is reached by walking on it.</summary>
        static bool TowerNeeded(in ScaffoldTower tower, DynamicBuffer<BuildTask> tasks)
        {
            for (int i = 0; i < tasks.Length; i++)
            {
                BuildTask task = tasks[i];
                if (!task.Done && task.Voxel.y > tower.Base.y + CharacterScale.Reach)
                    return true;
            }
            return false;
        }

        enum ScaffoldResult { Raised, NoWood, NoSpot }

        /// <summary>
        /// Raise scaffolding so a builder standing on top reaches the target: a new column (one
        /// plank) or a taller existing one, next to the work, clear of the plan and of solid
        /// ground, with headroom for the body on top. One scaffold voxel per call.
        /// </summary>
        ScaffoldResult RaiseScaffold(int3 target, DynamicBuffer<ScaffoldTower> towers, NativeHashMap<int3, BuildStage> planCells,
            ref ColonyStock stock, DynamicBuffer<VoxelEditRequest> edits)
        {
            if (!BestScaffold(target, towers, planCells, out int bestTower, out int3 bestBase))
                return ScaffoldResult.NoSpot;
            if (bestTower < 0)
            {
                if (stock.Log < 1)
                    return ScaffoldResult.NoWood;
                stock.Log--;
                towers.Add(new ScaffoldTower { Base = bestBase, Height = 1 });
                Edit(edits, bestBase, BlockIds.Scaffold);
                return ScaffoldResult.Raised;
            }

            ScaffoldTower raised = towers[bestTower];
            raised.Height++;
            towers[bestTower] = raised;
            Edit(edits, new int3(raised.Base.x, raised.Top, raised.Base.z), BlockIds.Scaffold);
            return ScaffoldResult.Raised;
        }

        /// <summary>
        /// The best column for scaffolding that lets a builder standing on top reach the target:
        /// an existing tower to raise (index) or a new one (index -1, its base voxel), next to the
        /// work, clear of the plan and of solid ground, with headroom for the body on top.
        /// </summary>
        bool BestScaffold(int3 target, DynamicBuffer<ScaffoldTower> towers, NativeHashMap<int3, BuildStage> planCells,
            out int bestTower, out int3 bestBase)
        {
            int top = target.y - CharacterScale.Reach - 1; // feet at top + 1
            int r = CharacterScale.ReachRadius;
            float bestCost = float.MaxValue;
            bestTower = -1;
            bestBase = default;

            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                var column = new int2(target.x + dx, target.z + dz);
                int existing = -1;
                for (int t = 0; t < towers.Length; t++)
                    if (towers[t].Base.xz.Equals(column)) existing = t;

                int from;
                float cost;
                int3 baseVoxel;
                if (existing >= 0)
                {
                    ScaffoldTower tower = towers[existing];
                    if (tower.Top >= top || _rejectedBases.ContainsKey(tower.Base)) continue;
                    from = tower.Top + 1;
                    baseVoxel = tower.Base;
                    cost = top - tower.Top;
                }
                else
                {
                    int ground = int.MinValue;
                    for (int y = top; y >= top - MaxScaffoldHeight; y--)
                    {
                        if (IsSolid(new int3(column.x, y, column.y))) { ground = y; break; }
                    }
                    if (ground != int.MinValue && !IsScaffoldGround(new int3(column.x, ground, column.y))) continue;
                    if (ground == int.MinValue || ground >= top) continue;
                    from = ground + 1;
                    baseVoxel = new int3(column.x, from, column.y);
                    cost = top - ground + 3f; // a new column also costs a log
                }
                if (math.max(math.abs(dx), math.abs(dz)) > 1) cost += 0.5f;
                if (cost >= bestCost) continue;

                bool clear = true;
                for (int y = from; y <= top + CharacterScale.BodyCells && clear; y++)
                {
                    var cell = new int3(column.x, y, column.y);
                    clear = !IsSolid(cell) && !PlanKeepsOut(cell) && !Avoids(cell);
                }
                if (!clear) continue;

                bestCost = cost;
                bestTower = existing;
                bestBase = baseVoxel;
            }
            return bestCost != float.MaxValue;
        }

        // ---- Worker API: villagers take work from sites with no abstract builders ----

        public enum WorkKind : byte { None, Place, Scaffold, TakeDown }

        public struct SiteWork
        {
            public WorkKind Kind;
            public int TaskIndex;
            public int3 Voxel;
            public ushort Block;
            public int TowerIndex;
            public int3 TowerBase;
            public int TowerTop;
        }

        /// <summary>Call once before using the worker API in an update.</summary>
        public void BeginWork()
        {
            _workTime = EntityManager.GetComponentData<WorldTime>(Colony.Ensure(EntityManager)).Seconds;
            _expiredBases.Clear();
            foreach (var blocked in _rejectedBases)
                if (blocked.Value <= _workTime) _expiredBases.Add(blocked.Key);
            foreach (var cell in _expiredBases) _rejectedBases.Remove(cell);
            _avoidKnown = false;
            _world = VoxelReader.Create(EntityManager);
            _overlay.Clear();
        }

        void Select(Entity site)
        {
            _plan = PlanCells(site, EntityManager.GetBuffer<BuildTask>(site));
            _digging = EntityManager.GetComponentData<ConstructionSite>(site).Mining;
        }

        /// <summary>Must scaffolding keep out of this voxel? A dig's own voxels, once dug, are open
        /// ground; a building's are where its blocks go.</summary>
        bool PlanKeepsOut(int3 voxel) => !_digging && _plan.IsCreated && _plan.ContainsKey(voxel);

        /// <summary>
        /// A dig's blocks still to do, one height at a time from the top: those of the next height
        /// (from task index <paramref name="next"/> on) with somewhere to stand to reach them. Heights
        /// with none leave one of their blocks in <paramref name="stuck"/>. False when there are no more.
        /// </summary>
        public bool DigLayer(Entity site, System.Func<int3, bool> reserved, bool closedIn, ref int next,
            List<(int Index, List<int3> Spots)> result, List<int3> stuck, int max)
        {
            result.Clear();
            Select(site);
            DynamicBuffer<BuildTask> tasks = EntityManager.GetBuffer<BuildTask>(site);
            int level = int.MinValue;
            int3 waiting = default;
            bool anyWaiting = false;
            for (; next < tasks.Length; next++)
            {
                BuildTask task = tasks[next];
                if (task.Done || IsSatisfied(task) || (!closedIn && !IsExposed(task.Voxel)) || reserved(task.Voxel)) continue;
                if (task.Voxel.y != level)
                {
                    if (result.Count > 0) return true;
                    if (anyWaiting) stuck.Add(waiting);
                    anyWaiting = false;
                    level = task.Voxel.y;
                }
                if (result.Count >= max) return true;
                var spots = new List<int3>();
                StandSpots(task.Voxel, spots);
                if (spots.Count > 0) result.Add((next, spots));
                else if (!anyWaiting) { anyWaiting = true; waiting = task.Voxel; }
            }
            if (result.Count == 0 && anyWaiting) stuck.Add(waiting);
            return result.Count > 0;
        }

        bool IsExposed(int3 voxel)
        {
            for (int d = 0; d < 6; d++)
                if (!IsSolid(voxel + VoxelMath.FaceDirections[d])) return true;
            return false;
        }

        /// <summary>Scaffolding the site no longer needs, if any.</summary>
        public bool FindTakeDown(Entity site, out SiteWork work)
        {
            work = default;
            DynamicBuffer<BuildTask> tasks = EntityManager.GetBuffer<BuildTask>(site);
            DynamicBuffer<ScaffoldTower> towers = EntityManager.GetBuffer<ScaffoldTower>(site);
            for (int i = 0; i < towers.Length; i++)
            {
                if (TowerNeeded(towers[i], tasks)) continue;
                work = new SiteWork { Kind = WorkKind.TakeDown, TowerIndex = i, TowerBase = towers[i].Base, TowerTop = towers[i].Top };
                return true;
            }
            return false;
        }

        /// <summary>
        /// Voxels of the current stage that can be worked on now (supported, not reserved), lowest
        /// first, with the feet voxels a villager could stand in to reach each. The caller picks
        /// one it can walk to.
        /// </summary>
        public void Candidates(Entity site, System.Func<int3, bool> reserved, List<(int Index, List<int3> Spots)> result, int max)
        {
            result.Clear();
            Select(site);
            DynamicBuffer<BuildTask> tasks = EntityManager.GetBuffer<BuildTask>(site);
            int stage = int.MaxValue;
            for (int i = 0; i < tasks.Length; i++)
                if (!tasks[i].Done) stage = math.min(stage, (int)tasks[i].Stage);
            if (stage == int.MaxValue) return;
            TreeInTheWay = new int3(0, int.MinValue, 0);
            for (int i = 0; i < tasks.Length && result.Count < max; i++)
            {
                BuildTask task = tasks[i];
                if (task.Done || (int)task.Stage != stage || reserved(task.Voxel)) continue;
                if (IsSatisfied(task)) continue;
                // A standing trunk is not built over: the woodcutter fells the tree first (its
                // leaves and fruit may be built over: they go when it falls, the building stays).
                if (task.Block != BlockIds.Air && BlockAt(task.Voxel) == BlockIds.Log) { TreeInTheWay = task.Voxel; continue; }
                if (task.Block != BlockIds.Air && !IsSupported(task.Voxel, task.Block)) continue;
                var spots = new List<int3>();
                StandSpots(task.Voxel, spots);
                result.Add((i, spots));
            }
            // A ladder may only be reachable from its top (down into a pit): its highest rungs that
            // can go in now are offered first, the lowest ones after them.
            int fromTheTop = 0;
            for (int i = tasks.Length - 1; i >= 0 && fromTheTop < 2; i--)
            {
                BuildTask task = tasks[i];
                if (task.Done || (int)task.Stage != stage || task.Block != BlockIds.Ladder || reserved(task.Voxel)) continue;
                if (IsSatisfied(task) || !IsSupported(task.Voxel, task.Block)) continue;
                int already = result.FindIndex(c => c.Index == i);
                if (already >= 0) result.RemoveAt(already);
                var spots = new List<int3>();
                StandSpots(task.Voxel, spots);
                result.Insert(fromTheTop++, (i, spots));
            }
        }

        /// <summary>Feet voxels from which a voxel of a site is within reach.</summary>
        public void StandSpots(Entity site, int3 target, List<int3> spots)
        {
            Select(site);
            StandSpots(target, spots);
        }

        /// <summary>Feet voxels from which a voxel is within reach (see CanReach).</summary>
        public void StandSpots(int3 target, List<int3> spots)
        {
            if (_overlay.IsEmpty)
            {
                // Quem trabalha é aldeão: nada por vir além do que já está no mundo, e a conta vai compilada.
                BuildScan.StandSpots(ref _world, ref _plan, target, ref _spotScan);
                for (int i = 0; i < _spotScan.Length; i++) spots.Add(_spotScan[i]);
                return;
            }
            if (HangsFromALadder(target)) spots.Add(target + new int3(0, 1, 0));
            int r = CharacterScale.ReachRadius;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                var column = new int2(target.x + dx, target.z + dz);
                for (int feet = target.y + 1; feet >= target.y - CharacterScale.Reach; feet--)
                {
                    if (dx == 0 && dz == 0 && target.y >= feet - 1 && target.y < feet + CharacterScale.BodyCells)
                        continue;
                    if (IsStandable(column, feet))
                        spots.Add(new int3(column.x, feet, column.y));
                }
            }
        }

        /// <summary>Where scaffolding would let a villager reach a voxel, without building it.</summary>
        public bool PlanScaffoldFor(Entity site, int3 target, out SiteWork work)
        {
            work = default;
            Select(site);
            DynamicBuffer<ScaffoldTower> towers = EntityManager.GetBuffer<ScaffoldTower>(site);
            if (!BestScaffold(target, towers, _plan, out int towerIndex, out int3 baseVoxel))
                return false;
            work = new SiteWork
            {
                Kind = WorkKind.Scaffold,
                Voxel = target,
                TowerIndex = towerIndex,
                TowerBase = baseVoxel,
                TowerTop = target.y - CharacterScale.Reach - 1,
            };
            return true;
        }

        /// <summary>
        /// Scaffolding that gives access to a place to stand rather than reach from: a column
        /// right beside one of the spots, whose top is at most a climbable step below it (the way
        /// onto a roof). For work that no column can reach directly.
        /// </summary>
        public bool PlanAccessScaffold(Entity site, List<int3> spots, out SiteWork work)
        {
            work = default;
            Select(site);
            DynamicBuffer<ScaffoldTower> towers = EntityManager.GetBuffer<ScaffoldTower>(site);
            float bestCost = float.MaxValue;
            _topsSeen.Clear();
            foreach (int3 spot in spots)
            {
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (math.abs(dx) + math.abs(dz) != 1) continue;
                    var column = new int2(spot.x + dx, spot.z + dz);
                    for (int top = spot.y - 1; top >= spot.y - 1 - CharacterScale.MaxClimb; top--)
                    {
                        // Lugares vizinhos dão nas mesmas colunas: a segunda vez custaria o mesmo e nunca venceria a primeira.
                        if (!_topsSeen.Add(new int3(column.x, top, column.y))) continue;
                        int existing = -1;
                        for (int t = 0; t < towers.Length; t++)
                            if (towers[t].Base.xz.Equals(column)) existing = t;
                        int from;
                        int3 baseVoxel;
                        float cost;
                        if (existing >= 0)
                        {
                            if (towers[existing].Top >= top || _rejectedBases.ContainsKey(towers[existing].Base)) continue;
                            from = towers[existing].Top + 1;
                            baseVoxel = towers[existing].Base;
                            cost = top - towers[existing].Top;
                        }
                        else
                        {
                            int ground = int.MinValue;
                            for (int y = top; y >= top - MaxScaffoldHeight; y--)
                                if (IsSolid(new int3(column.x, y, column.y))) { ground = y; break; }
                            if (ground != int.MinValue && !IsScaffoldGround(new int3(column.x, ground, column.y))) continue;
                            if (ground == int.MinValue || ground >= top) continue;
                            from = ground + 1;
                            baseVoxel = new int3(column.x, from, column.y);
                            cost = top - ground + 3f;
                        }
                        if (cost >= bestCost) continue;
                        bool clear = true;
                        for (int y = from; y <= top + CharacterScale.BodyCells && clear; y++)
                        {
                            var cell = new int3(column.x, y, column.y);
                            clear = !IsSolid(cell) && !PlanKeepsOut(cell) && !Avoids(cell);
                        }
                        if (!clear) continue;
                        bestCost = cost;
                        work = new SiteWork { Kind = WorkKind.Scaffold, Voxel = spot, TowerIndex = existing, TowerBase = baseVoxel, TowerTop = top };
                    }
                }
            }
            return bestCost != float.MaxValue;
        }

        /// <summary>Place a planned voxel (the villager brought its material).</summary>
        public void CompletePlace(Entity site, int taskIndex)
        {
            DynamicBuffer<BuildTask> tasks = EntityManager.GetBuffer<BuildTask>(site);
            BuildTask task = tasks[taskIndex];
            if (task.Block == BlockIds.Road) RoadIndex.Mark(EntityManager);
            BuildingView.Placed(task, tasks);
            Edit(EditBuffer(), task.Voxel, task.Block);
            task.Done = true;
            tasks[taskIndex] = task;
            Bump(site);
        }

        /// <summary>Raise (or start) a scaffold column to a height in one go.</summary>
        public void CompleteScaffold(Entity site, in SiteWork work)
        {
            DynamicBuffer<ScaffoldTower> towers = EntityManager.GetBuffer<ScaffoldTower>(site);
            DynamicBuffer<VoxelEditRequest> edits = EditBuffer();
            int index = -1;
            for (int t = 0; t < towers.Length; t++)
                if (towers[t].Base.Equals(work.TowerBase)) index = t;
            if (index < 0)
            {
                towers.Add(new ScaffoldTower { Base = work.TowerBase, Height = 0 });
                index = towers.Length - 1;
            }
            ScaffoldTower tower = towers[index];
            for (int y = tower.Top + 1; y <= work.TowerTop; y++)
                Edit(edits, new int3(tower.Base.x, y, tower.Base.z), BlockIds.Scaffold);
            tower.Height = math.max(tower.Height, work.TowerTop - tower.Base.y + 1);
            towers[index] = tower;
            Bump(site);
        }

        public void CompleteTakeDown(Entity site, int towerIndex)
        {
            DynamicBuffer<ScaffoldTower> towers = EntityManager.GetBuffer<ScaffoldTower>(site);
            if (towerIndex >= towers.Length) return;
            ScaffoldTower tower = towers[towerIndex];
            DynamicBuffer<VoxelEditRequest> edits = EditBuffer();
            for (int y = tower.Base.y; y <= tower.Top; y++)
                Edit(edits, new int3(tower.Base.x, y, tower.Base.z), BlockIds.Air);
            towers.RemoveAt(towerIndex);
            Bump(site);
        }

        /// <summary>A villager could not do any work here: say why, for the interface.</summary>
        public void ReportBlocked(Entity site, BlockReason reason, int3 voxel)
        {
            ConstructionSite s = EntityManager.GetComponentData<ConstructionSite>(site);
            s.Reason = reason;
            s.ReasonVoxel = voxel;
            s.ReasonAge = 0f;
            EntityManager.SetComponentData(site, s);
            Announce(site, s, reason, voxel);
        }

        /// <summary>Last block posted to the log per site: a reason is posted when it is new for the
        /// site, or again after a day, never every time a worker runs into it.</summary>
        readonly Dictionary<Entity, (BlockReason Reason, double At)> _announced = new Dictionary<Entity, (BlockReason, double)>();

        void Announce(Entity site, in ConstructionSite s, BlockReason reason, int3 voxel)
        {
            if (reason == BlockReason.None) return;
            double now = 0;
            using (var timeQuery = EntityManager.CreateEntityQuery(typeof(Hearth.Village.WorldTime)))
                if (!timeQuery.IsEmpty) now = timeQuery.GetSingleton<Hearth.Village.WorldTime>().Seconds;
            if (_announced.TryGetValue(site, out var last) && last.Reason == reason && now - last.At < Hearth.Village.WorldTime.DayLength)
                return;
            _announced[site] = (reason, now);
            string what = s.Mining ? "Escavação parada" : "Obra parada";
            Hearth.Village.ColonyLog.Post(EntityManager, $"{what}: {ConstructionSite.ReasonText(reason)}.", Hearth.Village.MessageKind.Work, voxel);
        }

        public ushort CurrentBlock(int3 voxel) => BlockAt(voxel);

        void Bump(Entity site)
        {
            ConstructionSite s = EntityManager.GetComponentData<ConstructionSite>(site);
            s.Version++;
            EntityManager.SetComponentData(site, s);
        }

        DynamicBuffer<VoxelEditRequest> EditBuffer() =>
            EntityManager.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>());

        /// <summary>Scaffolding stands on the ground or a floor, never on the building's walls or roof.</summary>
        bool IsScaffoldGround(int3 voxel)
        {
            ushort block = BlockAt(voxel);
            if (block == BlockIds.Scaffold || block == BlockIds.OakLeaves || block == BlockIds.PineLeaves
                || block == BlockIds.Log || block == BlockIds.BerryBush || block == BlockIds.Mushroom || block == BlockIds.Snowflower) return false;
            if (_digging && _plan.IsCreated && _plan.ContainsKey(voxel)) return false; // dug out from under it later
            if (_rejectedBases.ContainsKey(voxel + new int3(0, 1, 0))) return false;
            if (_plan.IsCreated && _plan.TryGetValue(voxel, out BuildStage stage) && stage != BuildStage.Foundation) return false;
            return true;
        }

        bool _avoidKnown;

        /// <summary>O andaime não pode pisar aqui? A lista só é montada quando alguém planeja um andaime.</summary>
        bool Avoids(int3 cell)
        {
            if (!_avoidKnown) { CollectAvoid(); _avoidKnown = true; }
            return _avoid.Contains(cell);
        }

        void CollectAvoid()
        {
            _avoid.Clear();
            EntityManager em = EntityManager;
            using (var piles = em.CreateEntityQuery(typeof(Hearth.Village.Stockpile), typeof(Hearth.Village.StockpileSlot)))
            using (var all = piles.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all)
                {
                    Hearth.Village.Stockpile p = em.GetComponentData<Hearth.Village.Stockpile>(e);
                    DynamicBuffer<Hearth.Village.StockpileSlot> slots = em.GetBuffer<Hearth.Village.StockpileSlot>(e, true);
                    for (int i = 0; i < slots.Length; i++)
                        for (int h = 0; h < CharacterScale.BodyCells; h++)
                            if (!slots[i].Outside) _avoid.Add(p.SlotCell(i) + new int3(0, h, 0));
                }
            }
            using (var mech = em.CreateEntityQuery(typeof(Hearth.Voxels.Mechanics.MechanicsState)))
            {
                if (!mech.IsEmpty)
                {
                    using var keys = mech.GetSingleton<Hearth.Voxels.Mechanics.MechanicsState>().Occupancy.GetKeyArray(Allocator.Temp);
                    foreach (int3 k in keys) _avoid.Add(k);
                }
            }
            using (var banner = em.CreateEntityQuery(typeof(Hearth.Village.ColonyBanner)))
            {
                if (!banner.IsEmpty)
                {
                    int3 b = banner.GetSingleton<Hearth.Village.ColonyBanner>().Cell;
                    for (int h = 0; h < 5; h++) _avoid.Add(b + new int3(0, h, 0));
                }
            }
        }

        // ---- Plan cells: where scaffolding must never go ----

        NativeHashMap<int3, BuildStage> PlanCells(Entity site, DynamicBuffer<BuildTask> tasks)
        {
            if (_planCells.TryGetValue(site, out NativeHashMap<int3, BuildStage> cells))
            {
                if (!EntityManager.HasBuffer<ManualWall>(site) || cells.Count == tasks.Length) return cells;
                cells.Dispose();
                _planCells.Remove(site);
            }
            // Every planned voxel, cleared ones included: scaffolding never goes where the plan
            // wants air (a doorway) or a block.
            cells = new NativeHashMap<int3, BuildStage>(tasks.Length, Allocator.Persistent);
            for (int i = 0; i < tasks.Length; i++)
                cells.TryAdd(tasks[i].Voxel, tasks[i].Block == BlockIds.Air ? BuildStage.Foundation : tasks[i].Stage);
            _planCells.Add(site, cells);
            return cells;
        }

        void ForgetRemovedSites()
        {
            _stale.Clear();
            foreach (Entity site in _planCells.Keys)
                if (!EntityManager.Exists(site) || !EntityManager.HasComponent<ConstructionSite>(site))
                    _stale.Add(site);
            foreach (Entity site in _stale)
            {
                _planCells[site].Dispose();
                _planCells.Remove(site);
                _cooldown.Remove(site);
            }
        }
    }
}
