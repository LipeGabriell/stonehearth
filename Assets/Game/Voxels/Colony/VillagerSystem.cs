using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Villagers: needs, decisions and physical work. Every job is done in person: a villager walks
    /// (Nav) to the stockpile to take materials, walks to where the work is, works for a while and
    /// carries what it made to a stockpile. Decisions follow the notebook's priorities: needs first
    /// (food, sleep), then the villager's queue of craft jobs, then its profession's work, then
    /// general work it is allowed to do (building, hauling), and otherwise it idles near the banner.
    /// Targets are reserved so two villagers never chase the same thing; a target nobody can reach
    /// is skipped for a while.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(StockSystem))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial class VillagerSystem : SystemBase
    {
        public const float ThinkInterval = 0.4f;
        /// <summary>Path search work per frame (A* nodes). Past it, the remaining villagers think next
        /// frame instead, so a crowd deciding at once does not make the frame hitch.</summary>
        public const int PathBudget = 6000;
        int _rotate;
        const float UnreachableSeconds = 20f;

        EntityQuery _villagers, _stockpiles, _groundItems, _sites, _fields, _objects, _orders;
        ConstructionSystem _construction;
        VoxelReader _w;
        Entity _colony;
        ColonyStock _stock;
        WorldTime _time;
        float _dt;
        double _now;
        readonly Dictionary<int3, Entity> _reserved = new Dictionary<int3, Entity>();
        readonly Dictionary<Entity, Entity> _objectUse = new Dictionary<Entity, Entity>();
        readonly Dictionary<int3, double> _unreachable = new Dictionary<int3, double>();
        readonly Dictionary<Entity, float> _think = new Dictionary<Entity, float>();
        /// <summary>After failing at a need (food out of reach), wait before trying it again.</summary>
        readonly Dictionary<(Entity, TaskKind), double> _needCooldown = new Dictionary<(Entity, TaskKind), double>();
        readonly List<int3> _path = new List<int3>();
        /// <summary>Voxels villagers' bodies are in this update: nothing gets built on top of someone.</summary>
        readonly HashSet<int3> _occupied = new HashSet<int3>();
        /// <summary>Every villager's feet this frame.</summary>
        readonly List<int3> _feet = new List<int3>();
        readonly Dictionary<Entity, int> _failStreak = new Dictionary<Entity, int>();
        readonly List<int3> _goals = new List<int3>();
        readonly List<(int Index, List<int3> Spots)> _candidates = new List<(int, List<int3>)>();
        float _scheduleTimer;
        Unity.Mathematics.Random _random = new Unity.Mathematics.Random(12345);

        protected override void OnCreate()
        {
            _villagers = GetEntityQuery(typeof(Villager), typeof(VillagerTask), typeof(VillagerBody));
            _stockpiles = GetEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            _groundItems = GetEntityQuery(typeof(GroundItem));
            _sites = GetEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
            _fields = GetEntityQuery(typeof(Field), typeof(FieldCell));
            _objects = GetEntityQuery(typeof(MechanicalPart));
            _orders = GetEntityQuery(typeof(ProductionOrder));
            RequireForUpdate(_villagers);
            RequireForUpdate<VoxelWorldState>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            _colony = Colony.Ensure(em);
            _dt = em.GetComponentData<ColonyClock>(_colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (_dt <= 0f) return;
            _time = em.GetComponentData<WorldTime>(_colony);
            _now = _time.Seconds;
            _stock = em.GetComponentData<ColonyStock>(_colony);
            _w = VoxelReader.Create(em);
            _construction = World.GetExistingSystemManaged<ConstructionSystem>();
            _construction?.BeginWork();

            GrowCrops();
            _scheduleTimer -= _dt;
            if (_scheduleTimer <= 0f)
            {
                _scheduleTimer = 1f;
                ScheduleOrders();
            }

            using NativeArray<Entity> villagers = _villagers.ToEntityArray(Allocator.Temp);
            _occupied.Clear();
            _feet.Clear();
            foreach (Entity v in villagers)
            {
                int3 f = em.GetComponentData<VillagerBody>(v).Feet;
                _feet.Add(f);
                for (int h = 0; h < CharacterScale.BodyCells; h++) _occupied.Add(f + new int3(0, h, 0));
            }
            Nav.Expansions = 0;
            // Start at a different villager each frame, so the budget is shared fairly.
            _rotate = villagers.Length > 0 ? (_rotate + 1) % villagers.Length : 0;
            for (int n = 0; n < villagers.Length; n++)
            {
                Entity v = villagers[(n + _rotate) % villagers.Length];
                if (!em.Exists(v)) continue;
                UpdateNeeds(v);
                Explore(v);
                PathState path = em.GetComponentData<PathState>(v);
                if (path.Active)
                {
                    Move(v);
                    continue;
                }
                VillagerTask task = em.GetComponentData<VillagerTask>(v);
                if (task.Kind == TaskKind.None)
                {
                    if (Nav.Expansions > PathBudget) continue; // out of path budget: decide next frame
                    float wait = _think.TryGetValue(v, out float t) ? t - _dt : 0f;
                    _think[v] = wait;
                    if (wait > 0f) continue;
                    _think[v] = ThinkInterval;
                    Decide(v);
                    continue;
                }
                Execute(v);
            }
        }

        // ------------------------------------------------------------------ needs

        void UpdateNeeds(Entity v)
        {
            EntityManager em = EntityManager;
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            Villager villager = em.GetComponentData<Villager>(v);
            float day = _dt / WorldTime.DayLength;
            float hunger = villager.Trait == Trait.Hearty ? 0.75f : 1f;
            float tiring = villager.Trait == Trait.Sleepyhead ? 1.25f : 1f;
            // Diligence: needs less sleep, so rest refills energy faster.
            float resting = (villager.Trait == Trait.Sleepyhead ? 1.3f : 1f) * villager.Stats.RestFactor;
            needs.Food = math.max(0f, needs.Food - VillagerRules.FoodPerDay * hunger * day);
            needs.Energy = body.Sleeping
                ? math.min(1f, needs.Energy + VillagerRules.SleepPerDay * resting * day)
                : math.max(0f, needs.Energy - VillagerRules.EnergyPerDay * tiring * day);
            bool suffering = needs.Food <= 0f || needs.Energy <= 0f;
            // Willpower: health mends faster.
            float mend = VillagerRules.MendPerDay * villager.Stats.MendFactor * (body.Sleeping ? 2f : 1f);
            // Health never drops below a sliver: in this village nobody dies of a bad week.
            needs.Health = suffering
                ? math.max(0.05f, needs.Health - VillagerRules.HurtPerDay * day)
                : math.min(1f, needs.Health + mend * day);
            needs.BedComfort = math.max(0f, needs.BedComfort - day);
            needs.TableComfort = math.max(0f, needs.TableComfort - day);
            float target = 0.3f * math.saturate(needs.Food * 1.6f) + 0.25f * math.saturate(needs.Energy * 1.6f)
                           + 0.15f * math.saturate(needs.BedComfort) + 0.1f * math.saturate(needs.TableComfort)
                           + 0.2f * (villager.Profession != Profession.Worker ? 1f : 0.6f)
                           + (villager.Trait == Trait.Cheerful ? 0.12f : 0f);
            needs.Mood += (target - needs.Mood) * math.saturate(day * 6f);
            em.SetComponentData(v, needs);
        }

        readonly Dictionary<Entity, int3> _lastSeen = new Dictionary<Entity, int3>();

        /// <summary>A villager underground reveals the cave around them as they move.</summary>
        void Explore(Entity v)
        {
            int3 feet = EntityManager.GetComponentData<VillagerBody>(v).Feet;
            if (_lastSeen.TryGetValue(v, out int3 last) && last.Equals(feet)) return;
            _lastSeen[v] = feet;
            int3 eyes = feet + new int3(0, 1, 0);
            if (!Exploration.IsUnderground(ref _w, eyes + new int3(0, 1, 0))) return;
            Exploration.Reveal(EntityManager, ref _w, eyes);
        }

        float WorkSpeed(Entity v)
        {
            float mood = EntityManager.GetComponentData<VillagerNeeds>(v).Mood;
            Villager villager = EntityManager.GetComponentData<Villager>(v);
            float trait = villager.Trait == Trait.Diligent ? 1.15f : 1f;
            VillagerTask task = EntityManager.GetComponentData<VillagerTask>(v);
            if (villager.Trait == Trait.GreenThumb && task.Kind is TaskKind.Till or TaskKind.Plant or TaskKind.Harvest) trait = 2f;
            VillagerNeeds needs = EntityManager.GetComponentData<VillagerNeeds>(v);
            float weak = needs.Health < VillagerRules.WeakBelow ? 0.6f : 1f;
            return (0.8f + 0.4f * mood) * trait * villager.Stats.ForTask(task.Kind) * weak;
        }

        // ------------------------------------------------------------------ movement

        bool StartWalk(Entity v, List<int3> goals)
        {
            EntityManager em = EntityManager;
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            int3 feet = body.Feet;
            // On a chair or bed it was using, a villager just walks off; boxed in by an object placed
            // around it, it steps out like from a wall.
            bool boxedIn = Nav.InObject(ref _w, feet) && !Nav.HasWayOut(ref _w, feet);
            if (!Nav.IsStandable(ref _w, feet) || boxedIn)
            {
                // Pushed into a wall by an edit, or standing on something removed: step out.
                if (Nav.TryRescue(ref _w, feet, out int3 free))
                {
                    body.Position = VillagerBody.Centre(free);
                    em.SetComponentData(v, body);
                    feet = free;
                }
            }
            if (!Nav.FindPath(ref _w, feet, goals, _path))
                return false;
            DynamicBuffer<PathStep> steps = em.GetBuffer<PathStep>(v);
            steps.Clear();
            foreach (int3 cell in _path) steps.Add(new PathStep { Cell = cell });
            em.SetComponentData(v, new PathState { Next = 0, Active = steps.Length > 0 });
            return true;
        }

        bool StartWalk(Entity v, int3 goal)
        {
            _goals.Clear();
            _goals.Add(goal);
            return StartWalk(v, _goals);
        }

        void Move(Entity v)
        {
            EntityManager em = EntityManager;
            PathState state = em.GetComponentData<PathState>(v);
            DynamicBuffer<PathStep> steps = em.GetBuffer<PathStep>(v);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            body.Sleeping = false;
            body.Working = false;
            Villager walker = em.GetComponentData<Villager>(v);
            // Speed (77 + 3 x body + bonus): about 90 walks at the normal pace.
            float pace = (walker.Trait == Trait.Nimble ? 1.2f : 1f) * walker.Stats.WalkFactor
                         * (em.GetComponentData<VillagerNeeds>(v).Health < VillagerRules.WeakBelow ? 0.75f : 1f);
            float budget = VillagerRules.WalkSpeed * _dt * pace;
            while (budget > 0f && state.Next < steps.Length)
            {
                // Something was placed on the way since the path was planned: find another way to
                // the same end rather than walk through it, or stop here if there is none.
                if (state.Next < steps.Length - 1 && Nav.InObject(ref _w, steps[state.Next].Cell))
                {
                    int3 end = steps[steps.Length - 1].Cell;
                    em.SetComponentData(v, body);
                    if (StartWalk(v, end)) return;
                    body = em.GetComponentData<VillagerBody>(v); // it may have stepped out of something
                    state.Active = false;
                    break;
                }
                float3 target = VillagerBody.Centre(steps[state.Next].Cell);
                float3 delta = target - body.Position;
                float dist = math.length(delta);
                if (dist <= budget)
                {
                    body.Position = target;
                    budget -= dist;
                    state.Next++;
                }
                else
                {
                    body.Position += delta / dist * budget;
                    budget = 0f;
                }
                if (math.lengthsq(delta.xz) > 1e-6f)
                    body.Heading = math.atan2(delta.x, delta.z);
            }
            body.Walk += _dt * 9f;
            if (state.Next >= steps.Length)
                state.Active = false;
            em.SetComponentData(v, body);
            em.SetComponentData(v, state);
        }

        void Face(Entity v, int3 target)
        {
            VillagerBody body = EntityManager.GetComponentData<VillagerBody>(v);
            float3 d = (float3)target + 0.5f - body.Position;
            if (math.lengthsq(d.xz) > 1e-4f) body.Heading = math.atan2(d.x, d.z);
            body.Working = true;
            EntityManager.SetComponentData(v, body);
        }

        // ------------------------------------------------------------------ bookkeeping

        bool Reserve(int3 voxel, Entity v)
        {
            if (_reserved.TryGetValue(voxel, out Entity owner) && owner != v && EntityManager.Exists(owner)) return false;
            _reserved[voxel] = v;
            return true;
        }

        bool IsReserved(int3 voxel, Entity v) =>
            _reserved.TryGetValue(voxel, out Entity owner) && owner != v && EntityManager.Exists(owner);

        void ReleaseAll(Entity v)
        {
            var mine = new List<int3>();
            foreach (var pair in _reserved) if (pair.Value == v) mine.Add(pair.Key);
            foreach (int3 k in mine) _reserved.Remove(k);
            var objects = new List<Entity>();
            foreach (var pair in _objectUse) if (pair.Value == v) objects.Add(pair.Key);
            foreach (Entity o in objects) _objectUse.Remove(o);
        }

        bool Unreachable(int3 voxel) => _unreachable.TryGetValue(voxel, out double until) && until > _now;

        /// <summary>Tests and debugging: log why tasks fail.</summary>
        public static bool LogFailures;

        void MarkUnreachable(int3 voxel)
        {
            _unreachable[voxel] = _now + UnreachableSeconds;
            if (LogFailures) UnityEngine.Debug.Log($"[Villagers] unreachable {voxel}");
        }

        void SetStatus(Entity v, string text)
        {
            var s = new FixedString64Bytes();
            s.CopyFromTruncated(text);
            EntityManager.SetComponentData(v, new VillagerStatus { Text = s });
        }

        /// <summary>Done with the current task; a task done (not failed, not idling) ends a run of failures.</summary>
        void Finish(Entity v, bool failed = false)
        {
            if (!failed && EntityManager.GetComponentData<VillagerTask>(v).Kind != TaskKind.Wander) _failStreak[v] = 0;
            ReleaseAll(v);
            VillagerBody body = EntityManager.GetComponentData<VillagerBody>(v);
            body.Working = false;
            EntityManager.SetComponentData(v, body);
            EntityManager.SetComponentData(v, new VillagerTask());
        }

        void Fail(Entity v, int3 target, string why)
        {
            VillagerTask task = EntityManager.GetComponentData<VillagerTask>(v);
            if (task.Kind == TaskKind.Craft) CraftFailed(v, task);
            if (LogFailures)
                UnityEngine.Debug.Log($"[Villagers] {EntityManager.GetComponentData<Villager>(v).Name} failed {task.Kind} step {task.Step} at {target}: {why} (feet {EntityManager.GetComponentData<VillagerBody>(v).Feet})");
            // Lost: many failures in a row and no way back to the banner. Walk them home.
            _failStreak.TryGetValue(v, out int streak);
            _failStreak[v] = ++streak;
            if (streak >= 10)
            {
                _failStreak[v] = 0;
                Rescue(v);
            }
            if (task.Kind == TaskKind.Eat || task.Kind == TaskKind.Sleep || task.Kind == TaskKind.TakeProfession)
                _needCooldown[(v, task.Kind)] = _now + 25.0;
            MarkUnreachable(target);
            SetStatus(v, why);
            Finish(v, failed: true); // (the streak must survive, or Rescue never comes)
        }

        void Rescue(Entity v)
        {
            EntityManager em = EntityManager;
            using var bannerQuery = em.CreateEntityQuery(typeof(ColonyBanner));
            if (bannerQuery.IsEmpty) return;
            int3 banner = bannerQuery.GetSingleton<ColonyBanner>().Cell;
            if (StartWalk(v, banner)) return;
            if (!Nav.TryStandNear(ref _w, banner.xz + new int2(1, 1), banner.y, 4, out int3 spot)) return;
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            body.Position = VillagerBody.Centre(spot);
            em.SetComponentData(v, body);
            em.SetComponentData(v, new PathState());
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} se perdeu e voltou para a vila.");
        }

        Carrying Carried(Entity v) => EntityManager.GetComponentData<Carrying>(v);

        void SetCarried(Entity v, Item item, int count) =>
            EntityManager.SetComponentData(v, new Carrying { Item = item, Count = math.max(0, count) });

        void GainExperience(Entity v, int amount = 1)
        {
            Villager villager = EntityManager.GetComponentData<Villager>(v);
            int before = Professions.Level(villager.Experience);
            // Curiosity: a chance of a little extra experience (fixed per villager and moment, no dice state).
            uint roll = math.hash(new int2(villager.Id, villager.Experience)) % 100u;
            if (roll < (uint)(villager.Stats.BonusExperienceChance * 100f)) amount++;
            villager.Experience += amount;
            EntityManager.SetComponentData(v, villager);
            if (Professions.Level(villager.Experience) > before && villager.Profession != Profession.Worker)
                ColonyLog.Post(EntityManager, $"{villager.Name} agora é {Professions.Name(villager.Profession).ToLowerInvariant()} {Professions.LevelName(villager.Experience)}.");
        }

        // ------------------------------------------------------------------ stockpiles

        /// <summary>Nearest stockpile slot holding an item; its voxel is where to stand.</summary>
        bool FindSlotWith(Entity v, Item item, out Entity pile, out int slot)
        {
            pile = Entity.Null;
            slot = -1;
            float3 at = EntityManager.GetComponentData<VillagerBody>(v).Position;
            float best = float.MaxValue;
            using NativeArray<Entity> piles = _stockpiles.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
            {
                DynamicBuffer<StockpileSlot> slots = EntityManager.GetBuffer<StockpileSlot>(p, true);
                int s = StockpileOps.SlotWith(slots, item);
                if (s < 0) continue;
                Stockpile sp = EntityManager.GetComponentData<Stockpile>(p);
                float d = math.distancesq(at, sp.SlotCell(s));
                if (d >= best || Unreachable(sp.SlotCell(s))) continue;
                best = d;
                pile = p;
                slot = s;
            }
            return pile != Entity.Null;
        }

        bool FindSlotFor(Entity v, Item item, out Entity pile, out int slot)
        {
            pile = Entity.Null;
            slot = -1;
            float3 at = EntityManager.GetComponentData<VillagerBody>(v).Position;
            float best = float.MaxValue;
            using NativeArray<Entity> piles = _stockpiles.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
            {
                DynamicBuffer<StockpileSlot> slots = EntityManager.GetBuffer<StockpileSlot>(p, true);
                int s = StockpileOps.SlotFor(slots, item);
                if (s < 0) continue;
                Stockpile sp = EntityManager.GetComponentData<Stockpile>(p);
                float d = math.distancesq(at, sp.SlotCell(s));
                if (d >= best || Unreachable(sp.SlotCell(s))) continue;
                best = d;
                pile = p;
                slot = s;
            }
            return pile != Entity.Null;
        }

        bool HasStockpiles => !_stockpiles.IsEmpty;

        /// <summary>
        /// Fetch phase shared by jobs that need material: steps 0 and 1. Returns true once the
        /// villager carries what it needs; false while fetching (or after failing the task).
        /// </summary>
        bool Fetch(Entity v, ref VillagerTask task, Item item, int count)
        {
            Carrying carried = Carried(v);
            if (carried.Count > 0 && carried.Item == item && carried.Count >= count)
                return true;
            EntityManager em = EntityManager;
            if (task.Step == 0)
            {
                if (carried.Count > 0 && carried.Item != item)
                {
                    StockpileOps.Drop(em, carried.Item, carried.Count, em.GetComponentData<VillagerBody>(v).Feet);
                    SetCarried(v, item, 0);
                }
                if (!FindSlotWith(v, item, out Entity pile, out int slot))
                {
                    Fail(v, task.Target, "sem " + ItemCatalog.Name(item).ToLowerInvariant() + " no estoque");
                    return false;
                }
                int3 cell = em.GetComponentData<Stockpile>(pile).SlotCell(slot);
                if (!StartWalk(v, cell))
                {
                    MarkUnreachable(cell);
                    Fail(v, task.Target, "sem caminho até o estoque");
                    return false;
                }
                task.Step = 1;
                task.Extra = cell;
                SetStatus(v, "buscando " + ItemCatalog.Name(item).ToLowerInvariant());
                em.SetComponentData(v, task);
                return false;
            }
            // Step 1: at the stockpile.
            Entity here = PileAt(task.Extra);
            int have = carried.Item == item ? carried.Count : 0;
            // Builders take an armful, so the next voxels need no trip.
            int want = (task.Kind == TaskKind.Build ? math.max(count, ItemCatalog.CarryLimit(item)) : count) - have;
            int got = here == Entity.Null ? 0 : StockpileOps.Withdraw(em.GetBuffer<StockpileSlot>(here), item, want);
            if (have + got <= 0)
            {
                task.Step = 0; // someone took it; look again
                em.SetComponentData(v, task);
                return false;
            }
            SetCarried(v, item, have + got);
            if (have + got < count)
            {
                task.Step = 0; // part of it here; find more elsewhere
                em.SetComponentData(v, task);
                return false;
            }
            return true;
        }

        Entity PileAt(int3 cell)
        {
            using NativeArray<Entity> piles = _stockpiles.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
                if (EntityManager.GetComponentData<Stockpile>(p).Contains(cell)) return p;
            return Entity.Null;
        }

        /// <summary>Is there enough of an item for a job, counting what the villager carries?</summary>
        bool Available(Entity v, Item item, int count)
        {
            Carrying c = Carried(v);
            int carried = c.Item == item ? c.Count : 0;
            return carried >= count || (!HasStockpiles ? false : _stock.Get(item) + carried >= count);
        }
    }
}
