using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Burst;
using Unity.Jobs;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public enum WildAnimalKind : byte { Deer, Wolf, Bear, Rabbit }
    public enum WildAnimalState : byte { Roam, Flee, Hunt }

    /// <summary>
    /// A physical wild animal in the world, backed by <see cref="FaunaPopulation"/>.
    /// Deer flee villagers and wolves; wolves hunt unprotected livestock or lone villagers;
    /// bears guard their territory.
    /// </summary>
    [System.Serializable]
    public struct WildAnimal : IComponentData
    {
        public WildAnimalKind Kind;
        public WildAnimalState State;
        public float3 Position;
        public float Heading, Stride;
        public bool Moving, Marked, Taming, Tamed;
        [System.NonSerialized] public bool FollowingRoute;
        public bool Prey => Kind == WildAnimalKind.Deer || Kind == WildAnimalKind.Rabbit;
        public int Meat => Kind == WildAnimalKind.Bear ? 4 : Kind == WildAnimalKind.Rabbit ? 1 : 2;
        public int Hides => Kind == WildAnimalKind.Bear ? 2 : Kind == WildAnimalKind.Wolf ? 0 : 1;
        public float Health;
        public float MaxHealth;
        public int2 HomeRegion;
        public float3 WanderTarget, Den;
        public double NextDecision, NextWarning, NextBite, BackOffUntil;
        public float AtPen;
    }

    public struct HuntingArea : IComponentData
    {
        public int3 Min, Max;

        public bool Contains(float3 position)
        {
            int2 cell = (int2)math.floor(position.xz);
            return math.all(cell >= Min.xz) && math.all(cell <= Max.xz);
        }
    }

    [InternalBufferCapacity(0)]
    public struct PatrolStep : IBufferElementData { public int3 Cell; }

    public static class WolfTraining
    {
        public static bool Patrol(EntityManager em, Entity wolf, int3 goal)
        {
            if (!em.HasComponent<WildAnimal>(wolf)) return false;
            var a = em.GetComponentData<WildAnimal>(wolf);
            if (!a.Tamed || a.Health <= 0) return false;
            var world = VoxelReader.Create(em);
            var path = new System.Collections.Generic.List<int3>();
            if (!Nav.IsStandable(ref world, goal) ||
                !Nav.FindPath(ref world, (int3)math.floor(a.Position), new[] { goal }, path)) return false;
            var route = em.HasBuffer<PatrolStep>(wolf) ? em.GetBuffer<PatrolStep>(wolf) : em.AddBuffer<PatrolStep>(wolf);
            route.Clear();
            for (int i = path.Count - 1; i >= 0; i--) route.Add(new PatrolStep { Cell = path[i] });
            a.Den = VillagerBody.Centre(goal);
            a.NextDecision = 0;
            a.WanderTarget = a.Den;
            em.SetComponentData(wolf, a);
            return true;
        }

        public static bool Qualified(in Villager who) =>
            (who.Profession == Profession.Trapper || who.Profession == Profession.Shepherd) &&
            Professions.Level(who.Experience) >= 2 && !who.IsTrader && !who.Retired;

        public static bool Available(EntityManager em)
        {
            var rules = WorkRules.Rules(em);
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var people = q.ToEntityArray(Allocator.Temp);
            foreach (var v in people)
            {
                var who = em.GetComponentData<Villager>(v);
                if (Qualified(who) && VillagerSystem.CanDirect(em, v) && !em.HasComponent<Child>(v)
                    && WorkRules.Allowed(who, rules, WorkKind.Trade)) return true;
            }
            return false;
        }

        public static bool Request(EntityManager em, Entity wolf, bool tame)
        {
            if (!em.HasComponent<WildAnimal>(wolf)) return false;
            var a = em.GetComponentData<WildAnimal>(wolf);
            if (a.Kind != WildAnimalKind.Wolf || a.Health <= 0 || a.Tamed || (tame && !Available(em))) return false;
            a.Taming = tame;
            if (tame) a.Marked = false;
            em.SetComponentData(wolf, a);
            if (tame) em.World.GetExistingSystemManaged<VillagerSystem>()?.RequestRecheck();
            return true;
        }
    }

    public static class Hunting
    {
        public static bool IsTarget(in WildAnimal animal, HuntingArea? area) =>
            animal.Health > 0f && (animal.Prey && (animal.Marked || area?.Contains(animal.Position) == true) ||
                animal.Kind == WildAnimalKind.Wolf && animal.Marked && !animal.Tamed && !animal.Taming);

        public static HuntingArea? Area(EntityManager em, Entity colony) =>
            em.HasComponent<HuntingArea>(colony) ? em.GetComponentData<HuntingArea>(colony) : null;

        public static bool Eligible(EntityManager em, Entity v, in ColonyRules rules)
        {
            Villager who = em.GetComponentData<Villager>(v);
            return who.Profession == Profession.Trapper && !who.IsTrader && !who.Retired
                && !em.HasComponent<Child>(v) && !em.HasComponent<Away>(v)
                && !em.HasComponent<KnockedOut>(v) && !em.HasComponent<Captive>(v)
                && WorkRules.Allowed(who, rules, WorkKind.Trade);
        }

        public static string Blocked(EntityManager em)
        {
            var rules = WorkRules.Rules(em);
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var people = q.ToEntityArray(Allocator.Temp);
            bool trained = false;
            foreach (Entity v in people)
            {
                if (em.GetComponentData<Villager>(v).Profession != Profession.Trapper) continue;
                trained = true;
                if (Eligible(em, v, rules)) return null;
            }
            return trained ? "Nenhum caçador disponível." : "Atribua o ofício de caçador a um morador.";
        }

        public static bool Mark(EntityManager em, Entity target, bool mark)
        {
            if (!em.HasComponent<WildAnimal>(target)) return false;
            var a = em.GetComponentData<WildAnimal>(target);
            if ((!a.Prey && a.Kind != WildAnimalKind.Wolf) || a.Tamed || a.Taming || a.Health <= 0f || (mark && Blocked(em) != null)) return false;
            a.Marked = mark;
            em.SetComponentData(target, a);
            return true;
        }
    }

    // Cell width is the largest sight radius. Each animal reads only the surrounding nine cells.
    struct FaunaContact
    {
        public Entity Id;
        public float3 At;
        public Profession Job;
        public Entity Training;
        public bool Watchdog, HasBait, IronSword;
        public static int2 Cell(float3 at) => (int2)math.floor(at.xz / 12f);
    }

    [BurstCompile]
    [WithNone(typeof(Away), typeof(Captive), typeof(KnockedOut))]
    partial struct IndexVillagersJob : IJobEntity
    {
        public NativeParallelMultiHashMap<int2, FaunaContact>.ParallelWriter Grid;
        void Execute(Entity e, in Villager who, in VillagerBody body, in VillagerNeeds needs, in VillagerTask task)
        {
            if (!who.IsTrader)
                Grid.Add(FaunaContact.Cell(body.Position), new FaunaContact { Id = e, At = body.Position, Job = who.Profession, IronSword = who.IronSword,
                    Training = task.Kind == TaskKind.Tame ? task.Entity : Entity.Null, HasBait = task.Step >= 2 });
        }
    }

    [BurstCompile]
    partial struct IndexLivestockJob : IJobEntity
    {
        public NativeParallelMultiHashMap<int2, FaunaContact>.ParallelWriter Grid;
        void Execute(Entity e, in Animal animal)
        {
            Grid.Add(FaunaContact.Cell(animal.Position), new FaunaContact { Id = e, At = animal.Position });
        }
    }

    struct FaunaContactResult
    {
        public Entity Hurt, Livestock;
        public bool Warn;
    }

    [BurstCompile]
    struct WildMovementJob : IJobParallelFor
    {
        [ReadOnly] public VoxelReader.JobView Terrain;
        [ReadOnly] public NativeParallelMultiHashMap<int2, FaunaContact> Grid;
        [ReadOnly] public NativeParallelMultiHashMap<int2, FaunaContact> Flock;
        [ReadOnly] public NativeArray<Entity> Ids;
        public float3 PackCenter;
        public int Wolves;
        public NativeArray<WildAnimal> Animals;
        [WriteOnly] public NativeArray<FaunaContactResult> Events;
        public float Dt;
        public double Now;
        public uint Seed;

        public void Execute(int index)
        {
            WildAnimal a = Animals[index];
            FaunaContactResult result = default;
            Events[index] = result;
            if (a.Health <= 0f) return;
            var world = Terrain.Open();
            // A shut door or gate keeps wild animals out; a tamed wolf goes through like the villagers.
            world.Barred = !a.Tamed;
            var random = Random.CreateFromIndex(Seed + (uint)index);
            a.Moving = false;
            FaunaContact nearest = default;
            float best = 144f;
            bool protectedFlock = false, calming = false;
            int2 cell = FaunaContact.Cell(a.Position);
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (!Grid.TryGetFirstValue(cell + new int2(dx, dz), out var person, out var iterator)) continue;
                do
                {
                    float d = math.distancesq(a.Position, person.At);
                    if (person.Watchdog) { if (d < 64f) protectedFlock = true; continue; }
                    bool handler = a.Taming && person.Training == Ids[index];
                    if (handler && person.HasBait && d <= 144f) { calming = true; continue; }
                    if (d < best || (d == best && person.Id.Index < nearest.Id.Index)) { nearest = person; best = d; }
                    if (a.Prey || a.Tamed || handler) continue;
                    Profession p = person.Job;
                    bool fighter = Professions.Fights(p);
                    if (d < 64 && (fighter || p == Profession.Shepherd || p == Profession.Trapper)) protectedFlock = true;
                    float reach = p == Profession.Trapper ? Combat.BowReach : fighter ? Combat.Reach(p) : 0f;
                    if (reach > 0 && d <= reach * reach)
                        a.Health -= Combat.Hit(p == Profession.Trapper ? 1.5f : Combat.Attack(p, person.IronSword), 0.5f) * Dt;
                } while (Grid.TryGetNextValue(out person, ref iterator));
            }
            if (a.Health <= 0f) { Animals[index] = a; return; }

            // Wolves give the village time to bring a shepherd or guard to an exposed pen.
            FaunaContact victim = default;
            if (a.Kind == WildAnimalKind.Wolf && !protectedFlock && !a.Tamed && !calming)
            {
                for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (!Flock.TryGetFirstValue(cell + new int2(dx, dz), out var sheep, out var it)) continue;
                    do
                    {
                        float d = math.distancesq(a.Position, sheep.At);
                        if (d < best || (d == best && sheep.Id.Index < victim.Id.Index)) { best = d; victim = sheep; }
                    } while (Flock.TryGetNextValue(out sheep, ref it));
                }
            }
            bool huntingStock = victim.Id != Entity.Null;
            bool close = best <= Combat.MeleeReach * Combat.MeleeReach;
            if (!close || !huntingStock) a.AtPen = 0f;
            if (a.Tamed || calming)
            {
                a.State = WildAnimalState.Roam;
                if (calming) a.WanderTarget = a.Position;
                else if (!a.FollowingRoute && (Now >= a.NextDecision || math.distancesq(a.Position, a.Den) > 36f))
                {
                    a.WanderTarget = a.Den;
                    if (math.distancesq(a.Position, a.Den) <= 36f)
                        a.WanderTarget += new float3(random.NextFloat(-3, 3), 0, random.NextFloat(-3, 3));
                    a.NextDecision = Now + 4;
                }
            }
            else if (a.Prey && best < 25f)
            {
                a.State = WildAnimalState.Flee;
                float3 away = math.normalizesafe(a.Position - nearest.At, new float3(1, 0, 0));
                a.WanderTarget = a.Position + away * 6f;
            }
            else if (!a.Prey && best < (a.Kind == WildAnimalKind.Bear ? 25f : 144f))
            {
                a.State = WildAnimalState.Hunt;
                a.WanderTarget = huntingStock ? victim.At : nearest.At;
                if (huntingStock && Now >= a.NextWarning)
                {
                    a.NextWarning = Now + 30;
                    result.Warn = true;
                }
                if (!huntingStock && a.Kind == WildAnimalKind.Wolf)
                {
                    float3 away = math.normalizesafe(a.Position - nearest.At, new float3(1,0,0));
                    if (close && Now >= a.NextBite)
                    {
                        result.Hurt = nearest.Id;
                        a.NextBite = Now + 2.4;
                        a.BackOffUntil = Now + 0.65;
                    }
                    if (Now < a.BackOffUntil) a.WanderTarget = a.Position + away * 2.5f;
                    else if (Now < a.NextBite) a.WanderTarget = nearest.At + away * 2.6f;
                    else if (!close) a.WanderTarget = nearest.At + away * 1.1f;
                }
                else if (close)
                {
                    if (!huntingStock) result.Hurt = nearest.Id;
                    else if ((a.AtPen += Dt) >= 10f) { result.Livestock = victim.Id; a.AtPen = 0; }
                }
            }
            else if (Now >= a.NextDecision || a.State == WildAnimalState.Hunt)
            {
                a.State = WildAnimalState.Roam;
                a.NextDecision = Now + random.NextFloat(4f, 9f);
                float ang = random.NextFloat(0f, 6.283f);
                float3 origin = a.Position;
                if (a.Kind == WildAnimalKind.Bear)
                {
                    if (!math.any(a.Den != 0f)) a.Den = a.Position; // pre-territory save
                    if (math.distancesq(a.Position, a.Den) > 16f * 16f) origin = a.Den;
                }
                else if (a.Kind == WildAnimalKind.Wolf && Wolves > 1)
                    origin = PackCenter;
                a.WanderTarget = origin + new float3(math.cos(ang), 0, math.sin(ang)) * random.NextFloat(4f, 10f);
            }

            float speed = a.State == WildAnimalState.Flee ? 4.2f : a.State == WildAnimalState.Hunt ? 3.4f : 1.6f;
            float3 delta = a.WanderTarget - a.Position;
            delta.y = 0f;
            float distance = math.length(delta);
            if (distance > 0.25f)
            {
                float step = math.min(distance, speed * Dt);
                float3 next = a.Position + delta / distance * step;
                if (Nav.TryStandNear(ref world, (int2)math.floor(next.xz), (int)math.floor(a.Position.y), Nav.MaxClimb, out int3 ground))
                {
                    next.y = ground.y;
                    a.Position = next;
                    a.Moving = true;
                    a.Stride += step * (a.Kind == WildAnimalKind.Rabbit ? 5f : 3.6f);
                    a.Heading = math.atan2(delta.x, delta.z);
                }
                else a.NextDecision = 0;
            }
            Animals[index] = a;
            Events[index] = result;
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class WildFaunaSystem : SystemBase
    {
        Random _random = new Random(9187);
        double _nextSpawnCheck;

        protected override void OnCreate()
        {
            RequireForUpdate<ColonyBanner>();
            RequireForUpdate<WorldTime>();
            RequireForUpdate<VoxelWorldState>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;

            if (now >= _nextSpawnCheck)
            {
                _nextSpawnCheck = now + 4.0;
                EnsureLocalFauna(em, colony, SystemAPI.GetSingleton<ColonyBanner>().Cell);
            }

            UpdateAnimals(em, dt, now);
        }

        void EnsureLocalFauna(EntityManager em, Entity colony, int3 banner)
        {
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToEntityArray(Allocator.Temp);
            using var people = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var villagers = people.ToEntityArray(Allocator.Temp);
            var nearby = new System.Collections.Generic.List<float3>();
            foreach (Entity v in villagers)
                if (!em.GetComponentData<Villager>(v).IsTrader && !em.HasComponent<Away>(v) && !em.HasComponent<Captive>(v))
                    nearby.Add(em.GetComponentData<VillagerBody>(v).Position);

            int wolves = 0, bears = 0, prey = 0;
            float3 wolf = default;
            var counts = new System.Collections.Generic.Dictionary<int2, int2>();
            foreach (Entity e in all)
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (a.Health <= 0f || a.Tamed) continue;
                if (a.Kind == WildAnimalKind.Wolf) { wolves++; wolf = a.Position; continue; }
                if (a.Kind == WildAnimalKind.Bear) { bears++; continue; }
                bool near = a.Marked;
                foreach (float3 pos in nearby)
                    if (math.distancesq(pos, a.Position) < 45*45) { near = true; break; }
                if (!near) { em.DestroyEntity(e); continue; }
                counts.TryGetValue(a.HomeRegion, out int2 n);
                counts[a.HomeRegion] = n + (a.Kind == WildAnimalKind.Deer ? new int2(0, 1) : new int2(1, 0));
                prey++;
            }

            VoxelReader world = VoxelReader.Create(em);
            var ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            for (int attempt = 0; attempt < 12 && prey < 10 && nearby.Count != 0; attempt++)
            {
                float3 around = nearby[_random.NextInt(nearby.Count)];
                bool deer = _random.NextFloat() < 0.35f;
                var kind = deer ? WildAnimalKind.Deer : WildAnimalKind.Rabbit;
                if (!TrySpot(ref world, around, 28f, kind, ctx, out float3 spot)) continue;
                int2 region = Regions.Of((int2)math.floor(spot.xz));
                var pop = Fauna.Get(em, colony, region);
                counts.TryGetValue(region, out int2 count);
                if (deer ? count.y >= pop.Deer : count.x >= pop.Rabbits) continue;
                counts[region] = count + (deer ? new int2(0, 1) : new int2(1, 0));
                Spawn(em, region, kind, spot);
                prey++;
            }
            if (wolves == 1)
            {
                int3 mate = (int3)math.floor(wolf);
                TrySpawnNear(em, ref world, mate, WildAnimalKind.Wolf, 3f, 6f);
            }
            else if (wolves == 0) TrySpawnNear(em, ref world, banner, WildAnimalKind.Wolf, 65f, 100f);
            if (bears < 1) TrySpawnNear(em, ref world, banner, WildAnimalKind.Bear, 80f, 110f);
        }

        /// <summary>
        /// Where an animal of a kind turns up: of a few grassy spots around, the one its habitat
        /// suits best. Rabbits keep to the open meadows by the woods (cover a hop away); deer to the
        /// woods' edge and the water's margin, where most wild things are found (the edge effect).
        /// </summary>
        bool TrySpot(ref VoxelReader reader, float3 around, float radius, WildAnimalKind kind, in TerrainContext ctx, out float3 spot)
        {
            spot = default;
            float best = -1f;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float2 offset = _random.NextFloat2Direction() * _random.NextFloat(8f, radius);
                var column = new int2((int)math.floor(around.x + offset.x), (int)math.floor(around.z + offset.y));
                if (!Hearth.Village.Nav.TryStandNear(ref reader, column, (int)around.y, 14, out int3 feet)
                    || reader.IsSolid(feet) || !(reader.Block(feet - new int3(0, 1, 0)) is BlockIds.Grass or BlockIds.GrassDark or BlockIds.ColdGrass))
                    continue;
                float fit = Habitat(kind, feet.xz, ctx);
                fit += _random.NextFloat(0f, 0.25f); // not always the very best spot
                if (fit > best) { best = fit; spot = new float3(feet.x + 0.5f, feet.y, feet.z + 0.5f); }
            }
            return best >= 0.15f;
        }

        /// <summary>How well a place suits a kind, 0..1.</summary>
        static float Habitat(WildAnimalKind kind, int2 at, in TerrainContext ctx)
        {
            float forest = Flora.ForestAt(at, ctx);
            float water = TerrainGenerator.Column(at.x, at.y, ctx).Riparian / 255f;
            if (kind == WildAnimalKind.Rabbit)
                return math.saturate(1f - math.abs(forest + 0.15f) * 2.2f) * 0.85f + 0.15f * (1f - water); // the meadow by the woods
            float edge = math.saturate(1f - math.abs(forest - 0.15f) * 3f);                                 // the woods' edge
            return math.max(edge, water * 0.9f);                                                              // or the water's margin
        }

        void TrySpawnNear(EntityManager em, ref VoxelReader world, int3 banner, WildAnimalKind kind, float minR, float maxR)
        {
            float a = _random.NextFloat(0f, 6.283f);
            float r = _random.NextFloat(minR, maxR);
            int2 xz = banner.xz + (int2)math.round(new float2(math.cos(a), math.sin(a)) * r);
            if (!Nav.TryStandNear(ref world, xz, banner.y, 16, out int3 spot)) return;

            Spawn(em, Regions.Of(spot.xz), kind, VillagerBody.Centre(spot));
        }

        void Spawn(EntityManager em, int2 region, WildAnimalKind kind, float3 at)
        {
            float hp = kind == WildAnimalKind.Bear ? 24f : kind == WildAnimalKind.Wolf ? 10f : 8f;
            Entity e = em.CreateEntity(typeof(WildAnimal));
            em.SetName(e, kind.ToString());
            em.SetComponentData(e, new WildAnimal
            {
                Kind = kind,
                State = WildAnimalState.Roam,
                Position = at,
                Health = hp,
                MaxHealth = hp,
                HomeRegion = region,
                WanderTarget = at, Den = at,
                Heading = _random.NextFloat(0f, 6.283f),
            });
        }

        void UpdateAnimals(EntityManager em, float dt, double now)
        {
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            if (q.IsEmpty) return;
            using var entities = q.ToEntityArray(Allocator.TempJob);

            using var people = em.CreateEntityQuery(typeof(Villager));
            using var stock = em.CreateEntityQuery(typeof(Animal));
            using var flock = new NativeParallelMultiHashMap<int2, FaunaContact>(math.max(1, stock.CalculateEntityCount()), Allocator.TempJob);
            using var snapshot = q.ToComponentDataArray<WildAnimal>(Allocator.TempJob);
            var animals = snapshot;
            using var grid = new NativeParallelMultiHashMap<int2, FaunaContact>(math.max(1, people.CalculateEntityCount() + animals.Length), Allocator.TempJob);
            int wolves = 0;
            float3 center = default;
            for (int i = 0; i < animals.Length; i++)
            {
                var a = animals[i];
                if (a.Kind != WildAnimalKind.Wolf || a.Health <= 0) continue;
                if (!a.Tamed) { wolves++; center += a.Position; continue; }
                grid.Add(FaunaContact.Cell(a.Position), new FaunaContact { At = a.Position, Watchdog = true });
                // Rebuild the path once for a newly trained wolf or after loading a save.
                if (!em.HasBuffer<PatrolStep>(entities[i]) && math.distancesq(a.Position, a.Den) > 36f)
                {
                    if (WolfTraining.Patrol(em, entities[i], (int3)math.floor(a.Den)))
                        a = em.GetComponentData<WildAnimal>(entities[i]);
                    else em.AddBuffer<PatrolStep>(entities[i]);
                }
                a.FollowingRoute = false;
                if (em.HasBuffer<PatrolStep>(entities[i]))
                {
                    var route = em.GetBuffer<PatrolStep>(entities[i]);
                    while (route.Length > 0)
                    {
                        var next = VillagerBody.Centre(route[route.Length - 1].Cell);
                        if (math.distancesq(a.Position.xz, next.xz) > .07f)
                        {
                            a.FollowingRoute = true;
                            a.WanderTarget = next;
                            break;
                        }
                        route.RemoveAt(route.Length - 1);
                    }
                }
                animals[i] = a;
            }
            using var events = new NativeArray<FaunaContactResult>(animals.Length, Allocator.TempJob);
            var view = VoxelReader.Create(em).ForJobs(GetBufferLookup<VoxelCell>(true));
            JobHandle indexed = new IndexVillagersJob { Grid = grid.AsParallelWriter() }.ScheduleParallel(Dependency);
            JobHandle livestock = stock.IsEmpty ? Dependency :
                new IndexLivestockJob { Grid = flock.AsParallelWriter() }.ScheduleParallel(Dependency);
            new WildMovementJob
            {
                Ids = entities, Grid = grid, Animals = animals, Flock = flock, Wolves = wolves, PackCenter = center / math.max(1, wolves), Events = events,
                Terrain = view, Dt = dt, Now = now, Seed = _random.NextUInt()
            }.Schedule(animals.Length, 4, JobHandle.CombineDependencies(indexed, livestock)).Complete();

            // Resolve competing claims in one place. Two wolves cannot take the same sheep twice.
            for (int i = 0; i < entities.Length; i++)
            {
                Entity e = entities[i];
                WildAnimal a = animals[i];
                int3 at = (int3)math.floor(a.Position);
                if (a.Health <= 0f)
                {
                    if (!a.Prey || Fauna.Take(em, Colony.Ensure(em), a.HomeRegion, a.Kind == WildAnimalKind.Deer))
                    {
                        StockpileOps.Drop(em, Item.Meat, a.Meat, at);
                        if (a.Hides > 0) StockpileOps.Drop(em, Item.Hide, a.Hides, at);
                    }
                    em.DestroyEntity(e);
                    continue;
                }
                em.SetComponentData(e, a);
                var ev = events[i];
                if (ev.Warn) ColonyLog.Post(em, "Lobo perto do rebanho. Envie um pastor ou um guarda.", MessageKind.Danger, at);
                if (ev.Livestock != Entity.Null && em.HasComponent<Animal>(ev.Livestock))
                {
                    bool hen = em.GetComponentData<Animal>(ev.Livestock).Kind == AnimalKind.Hen;
                    em.DestroyEntity(ev.Livestock);
                    ColonyLog.Post(em, hen ? "Um lobo levou uma galinha." : "Um lobo levou uma ovelha.", MessageKind.Danger, at);
                }
                Entity v = ev.Hurt;
                if (v == Entity.Null || em.HasComponent<KnockedOut>(v)) continue;
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                var who = em.GetComponentData<Villager>(v);
                bool bear = a.Kind == WildAnimalKind.Bear;
                Defense.WarnVictim(em, v, a.Position, bear ? "um urso" : "um lobo", now);
                float exposure = bear ? dt : 1.8f;
                if (!Professions.Fights(who.Profession) && who.Profession != Profession.Trapper && Defense.FacesThreat(em, v))
                {
                    a.Health -= 0.65f * exposure;
                    em.SetComponentData(e, a);
                }
                n.Health = math.max(0.1f, n.Health - Combat.WoundRate(bear ? 2.5f : 1.5f, 1f, who.Stats.MaxHealth) * exposure * Defense.Exposure(em, v, now));
                em.SetComponentData(v, n);
                if (n.Health <= 0.1f) Defense.KnockDown(em, v, now);
            }
        }
    }
}
