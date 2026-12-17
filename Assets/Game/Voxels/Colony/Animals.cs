using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public enum AnimalKind : byte { Hen, Sheep }

    /// <summary>What a pen does with animals over its cap (the shepherd's choice; selling is the default).</summary>
    public enum SurplusPolicy : byte { Sell, Slaughter, Release }

    /// <summary>A fenced pen: a coop for hens or a pasture for sheep. Feed is the grain in its trough.</summary>
    public struct Pen : IComponentData
    {
        public int3 Min;
        public int2 Size;
        public AnimalKind Kind;
        public int Feed;
        public SurplusPolicy Policy;
        /// <summary>First day the pen can produce again after an outbreak.</summary>
        public int SickUntilDay;

        /// <summary>The most animals it keeps: one hen for every 4 cells, one sheep for every 8.</summary>
        public int Cap => math.max(1, Size.x * Size.y / (Kind == AnimalKind.Hen ? 4 : 8));

        public bool Contains(int3 cell) => cell.x >= Min.x && cell.x < Min.x + Size.x && cell.z >= Min.z && cell.z < Min.z + Size.y;
        public bool IsSick(int day) => day < SickUntilDay;
    }

    /// <summary>A farm animal: a light body that wanders inside its pen (simpler than a villager's).</summary>
    public struct Animal : IComponentData
    {
        public AnimalKind Kind;
        public Entity Pen;
        public float3 Position;
        public float3 Target;
        public float Heading;
        public float Wait;
        /// <summary>Fed today (a ration from the trough this morning).</summary>
        public bool Fed;
        /// <summary>Wool grown since the last shearing (sheep), 0..1.</summary>
        public float Wool;
        /// <summary>Villager.Id of who last tended it (fed its pen, sheared it); 0: nobody yet.</summary>
        public int KeeperId;
        /// <summary>How friendly it is with that keeper, 0..1: it grows as they tend it and fades
        /// a little each day. A friendly hen now and then lays a second egg; a friendly sheep
        /// grows its wool faster.</summary>
        public float Friendship;

        /// <summary>Tended by a villager: a new keeper starts with half of what the last one had.</summary>
        public void Tend(int keeperId, float gain)
        {
            if (KeeperId != keeperId)
            {
                KeeperId = keeperId;
                Friendship *= 0.5f;
            }
            Friendship = math.min(1f, Friendship + gain);
        }
    }

    /// <summary>Pens and their animals: wandering inside, a ration of grain each morning, an egg a
    /// day from each fed hen, slow young up to the cap. Nobody starves: unfed animals only stop
    /// giving.</summary>
    public static class Pens
    {
        public const float Speed = 1.2f;
        /// <summary>Days between young when the pen is fed and below its cap.</summary>
        public const int DaysPerYoung = 3;
        public const int DaysToRecover = 3;
        /// <summary>The shortest and the longest side of a pen.</summary>
        public const int SmallestSide = 2, LongestSide = 16;

        /// <summary>A resident healer can treat a pen using a ration of the herbal tea already made in the village.</summary>
        public static bool Treat(EntityManager em, Entity pen, out string why)
        {
            int day = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            if (!em.Exists(pen) || !em.HasComponent<Pen>(pen) || !em.GetComponentData<Pen>(pen).IsSick(day))
            {
                why = "O cercado está saudável.";
                return false;
            }
            using var query = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Villager>() },
                None = new[] { ComponentType.ReadOnly<Child>(), ComponentType.ReadOnly<Away>(), ComponentType.ReadOnly<Captive>(),
                    ComponentType.ReadOnly<KnockedOut>(), ComponentType.ReadOnly<OutpostResident>() },
            });
            using var villagers = query.ToEntityArray(Allocator.Temp);
            Entity healer = Entity.Null;
            foreach (Entity entity in villagers)
            {
                Villager villager = em.GetComponentData<Villager>(entity);
                if (villager.Profession != Profession.Healer || villager.IsTrader || villager.Retired) continue;
                healer = entity;
                break;
            }
            if (healer == Entity.Null)
            {
                why = "O tratamento precisa de um curandeiro na vila.";
                return false;
            }
            if (!Trade.TakeFromStock(em, Item.HerbalTea, 1))
            {
                why = "Falta chá de ervas no estoque.";
                return false;
            }
            Pen recovered = em.GetComponentData<Pen>(pen);
            recovered.SickUntilDay = 0;
            em.SetComponentData(pen, recovered);
            Deeds.Add(em, healer, DeedKind.Treated);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(healer).Name} tratou os animais do cercado com chá de ervas.", MessageKind.Work, recovered.Min, healer);
            why = null;
            return true;
        }

        /// <summary>Open a pen. The first of each kind: a neighbour gives two animals to start with.</summary>
        public static Entity Found(EntityManager em, int3 min, int2 size, AnimalKind kind)
        {
            bool first = true;
            using (var q = em.CreateEntityQuery(typeof(Pen)))
            using (var pens = q.ToComponentDataArray<Pen>(Allocator.Temp))
                foreach (Pen other in pens) if (other.Kind == kind) first = false;
            Entity pen = Create(em, min, size, kind);
            if (!first) return pen;
            Add(em, pen, kind, 11u);
            Add(em, pen, kind, 29u);
            ColonyLog.Post(em, kind == AnimalKind.Hen ? "Galinheiro pronto: um vizinho deu duas galinhas para começar." : "Pasto pronto: um vizinho deu duas ovelhas para começar.", MessageKind.Villager, min);
            return pen;
        }

        /// <summary>Close a pen: its animals go off into the wild.</summary>
        public static void Remove(EntityManager em, Entity pen)
        {
            using (var q = em.CreateEntityQuery(typeof(Animal)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity a in all) if (em.GetComponentData<Animal>(a).Pen == pen) em.DestroyEntity(a);
            em.DestroyEntity(pen);
        }

        public static Entity Create(EntityManager em, int3 min, int2 size, AnimalKind kind)
        {
            Entity e = em.CreateEntity(typeof(Pen));
            em.SetName(e, kind == AnimalKind.Hen ? "Coop" : "Pasture");
            em.SetComponentData(e, new Pen { Min = min, Size = size, Kind = kind });
            return e;
        }

        public static Entity Add(EntityManager em, Entity pen, AnimalKind kind, uint seed)
        {
            Pen p = em.GetComponentData<Pen>(pen);
            var random = Random.CreateFromIndex(seed);
            float3 at = new float3(p.Min.x + random.NextFloat(0.3f, p.Size.x - 0.3f), p.Min.y, p.Min.z + random.NextFloat(0.3f, p.Size.y - 0.3f));
            Entity a = em.CreateEntity(typeof(Animal));
            em.SetName(a, kind == AnimalKind.Hen ? "Hen" : "Sheep");
            em.SetComponentData(a, new Animal { Kind = kind, Pen = pen, Position = at, Target = at, Heading = random.NextFloat(0f, 6.28f) });
            return a;
        }

        public static int Count(EntityManager em, Entity pen)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(Animal));
            using var all = q.ToComponentDataArray<Animal>(Allocator.Temp);
            foreach (Animal a in all) if (a.Pen == pen) n++;
            return n;
        }

        /// <summary>Walk each animal toward a spot of its pen; pick a new one after a pause.</summary>
        public static void Wander(EntityManager em, float dt, ref Random random)
        {
            using var q = em.CreateEntityQuery(typeof(Animal));
            using var animals = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in animals)
            {
                Animal a = em.GetComponentData<Animal>(e);
                if (!em.Exists(a.Pen)) { em.DestroyEntity(e); continue; }
                Pen p = em.GetComponentData<Pen>(a.Pen);
                float3 d = a.Target - a.Position;
                d.y = 0f;
                float dist = math.length(d);
                if (dist < 0.05f)
                {
                    a.Wait -= dt;
                    if (a.Wait <= 0f)
                    {
                        a.Target = new float3(p.Min.x + random.NextFloat(0.3f, p.Size.x - 0.3f), p.Min.y, p.Min.z + random.NextFloat(0.3f, p.Size.y - 0.3f));
                        a.Wait = random.NextFloat(1.5f, 6f);
                    }
                }
                else
                {
                    float step = math.min(dist, Speed * dt);
                    a.Position += d / dist * step;
                    a.Heading = math.atan2(d.x, d.z);
                }
                // Inside the fence, whatever happens.
                a.Position.x = math.clamp(a.Position.x, p.Min.x + 0.2f, p.Min.x + p.Size.x - 0.2f);
                a.Position.z = math.clamp(a.Position.z, p.Min.z + 0.2f, p.Min.z + p.Size.y - 0.2f);
                a.Position.y = p.Min.y;
                em.SetComponentData(e, a);
            }
        }

        /// <summary>The morning round: each animal eats a ration if the trough has one; fed hens lay
        /// an egg, fed sheep grow wool; a fed pen under its cap has young every few days.</summary>
        public static void Morning(EntityManager em, int day)
        {
            using var pq = em.CreateEntityQuery(typeof(Pen));
            using var pens = pq.ToEntityArray(Allocator.Temp);
            using var aq = em.CreateEntityQuery(typeof(Animal));
            foreach (Entity pen in pens)
            {
                Pen p = em.GetComponentData<Pen>(pen);
                int fed = 0, count = 0;
                bool sick = p.IsSick(day);
                using (var animals = aq.ToEntityArray(Allocator.Temp))
                    foreach (Entity e in animals)
                    {
                        Animal a = em.GetComponentData<Animal>(e);
                        if (a.Pen != pen) continue;
                        count++;
                        a.Friendship = math.max(0f, a.Friendship - 0.02f);
                        a.Fed = p.Feed > 0;
                        if (a.Fed)
                        {
                            p.Feed--;
                            fed++;
                            if (!sick && a.Kind == AnimalKind.Hen)
                            {
                                // A friendly hen now and then lays a second egg.
                                bool second = (math.hash(new int2(day, e.Index)) & 0xFF) / 255f < a.Friendship * 0.5f;
                                StockpileOps.Drop(em, Item.Egg, second ? 2 : 1, (int3)math.floor(a.Position));
                            }
                            else if (!sick)
                                a.Wool = math.min(1f, a.Wool + 0.34f * (1f + 0.5f * a.Friendship));
                        }
                        em.SetComponentData(e, a);
                    }
                bool stressed = fed < count || count > p.Cap;
                if (!sick && count >= 2 && stressed && (fed == 0 || math.hash(new int4(p.Min, day)) % 4 == 0))
                {
                    sick = true;
                    p.SickUntilDay = day + DaysToRecover;
                    ColonyLog.Post(em, "Os animais adoeceram num cercado. Garanta espaço e ração, ou peça tratamento a um curandeiro.", MessageKind.Danger, p.Min);
                }
                em.SetComponentData(pen, p);
                // Young keep coming one past the cap: the shepherd sees to the surplus.
                if (!sick && fed == count && count >= 2 && count <= p.Cap && day % DaysPerYoung == 0)
                    Add(em, pen, p.Kind, (uint)(day * 977 + pen.Index));
            }
        }
    }

    public static class Surplus
    {
        /// <summary>Coins a trader pays for an animal.</summary>
        public static int Price(AnimalKind kind) => kind == AnimalKind.Sheep ? 18 : 6;

        /// <summary>Animals over a pen's cap go by its policy: sold to a trader who is in the village
        /// (the default: otherwise they wait for one), slaughtered for meat (and wool), or let go.
        /// Returns how many went.</summary>
        public static int Settle(EntityManager em)
        {
            int gone = 0;
            bool trader;
            using (var tq = em.CreateEntityQuery(typeof(TraderVisit))) trader = !tq.IsEmpty;
            using var pq = em.CreateEntityQuery(typeof(Pen));
            using var pens = pq.ToEntityArray(Allocator.Temp);
            foreach (Entity pen in pens)
            {
                Pen p = em.GetComponentData<Pen>(pen);
                int over = Pens.Count(em, pen) - p.Cap;
                if (over <= 0) continue;
                if (p.Policy == SurplusPolicy.Sell && !trader) continue;
                using var aq = em.CreateEntityQuery(typeof(Animal));
                using var animals = aq.ToEntityArray(Allocator.Temp);
                foreach (Entity e in animals)
                {
                    if (over <= 0) break;
                    Animal a = em.GetComponentData<Animal>(e);
                    if (a.Pen != pen) continue;
                    var at = (int3)math.floor(a.Position);
                    switch (p.Policy)
                    {
                        case SurplusPolicy.Sell:
                            Entity colony = Colony.Ensure(em);
                            Treasury t = em.GetComponentData<Treasury>(colony);
                            t.Coins += Price(a.Kind);
                            em.SetComponentData(colony, t);
                            break;
                        case SurplusPolicy.Slaughter:
                            StockpileOps.Drop(em, Item.Meat, a.Kind == AnimalKind.Sheep ? 3 : 1, at);
                            if (a.Wool >= 0.5f) StockpileOps.Drop(em, Item.Wool, 1, at);
                            break;
                    }
                    em.DestroyEntity(e);
                    over--;
                    gone++;
                }
            }
            if (gone > 0)
                ColonyLog.Post(em, $"Excedente do cercado resolvido: {gone} {(gone == 1 ? "animal" : "animais")} a menos.", MessageKind.Work);
            return gone;
        }
    }

    /// <summary>Animals wander every frame; once a day, in the morning, they eat and give.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class AnimalSystem : SystemBase
    {
        int _lastDay = -1;
        float _settle = 30f;
        Random _random = new Random(4242);

        protected override void OnCreate() => RequireForUpdate<WorldTime>();

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = SystemAPI.GetSingletonEntity<WorldTime>();
            float dt = em.HasComponent<ColonyClock>(colony) ? em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime) : 0f;
            if (dt > 0f) Pens.Wander(em, dt, ref _random);
            // Every half minute, the surplus (a trader may have come in the meantime).
            _settle -= dt;
            if (_settle <= 0f)
            {
                _settle = 30f;
                Surplus.Settle(em);
            }
            WorldTime time = SystemAPI.GetSingleton<WorldTime>();
            if (time.Hour < WorldTime.NightEnds) return;
            int day = time.Day;
            if (_lastDay < 0) { _lastDay = day; return; }
            if (day == _lastDay) return;
            _lastDay = day;
            Pens.Morning(em, day);
        }
    }
}
