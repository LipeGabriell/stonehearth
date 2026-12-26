using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>H4-3: a variante do bicho selvagem do maciço (num <see cref="WildAnimal"/> e na toca). Salva pelo número.</summary>
    public static class FaunaVariant
    {
        public const byte Normal = 0;
        /// <summary>Lebre-das-neves (num coelho) e lobo-das-neves (num lobo).</summary>
        public const byte Snow = 1;
        /// <summary>Cabra-montês (num cervo): sobe degraus de 3.</summary>
        public const byte Goat = 2;
        /// <summary>Urso-gigante (num urso), dono da toca de gelo.</summary>
        public const byte Giant = 3;
    }

    /// <summary>Os números das criaturas do maciço gelado (H4-3, Parte C).</summary>
    public static class MassifFaunaRules
    {
        public const float GoatHealth = 14f, SnowWolfFactor = 1.3f;
        /// <summary>A cabra sobe degraus de tantos blocos (aldeão e lobo, de 2).</summary>
        public const int GoatClimb = 3;
        public const float GiantHealth = 120f, GiantAttack = 5f, GiantDefense = 1.5f;
        /// <summary>O urso-gigante ataca quem chega a 12 blocos da toca; persegue até 40 e volta.</summary>
        public const float GiantReach = 12f, GiantChase = 40f;
        public const float GiantReturnDays = 20f;
        public const int GiantMeat = 6;
        public const int SnowPack = 3;

        public static float Health(WildAnimalKind kind, byte variant) => kind switch
        {
            WildAnimalKind.Bear => variant == FaunaVariant.Giant ? GiantHealth : 24f,
            WildAnimalKind.Wolf => FaunaRules.WolfHealth * (variant == FaunaVariant.Snow ? SnowWolfFactor : 1f),
            WildAnimalKind.Deer => variant == FaunaVariant.Goat ? GoatHealth : 8f,
            _ => 8f,
        };

        /// <summary>O golpe de um bicho num aldeão.</summary>
        public static float Attack(WildAnimalKind kind, byte variant) => kind == WildAnimalKind.Bear
            ? (variant == FaunaVariant.Giant ? GiantAttack : FaunaRules.BearAttack)
            : FaunaRules.WolfAttack * (variant == FaunaVariant.Snow ? SnowWolfFactor : 1f);
    }

    /// <summary>Os números do troll e do elemental de gelo (H4-3, Parte C).</summary>
    public static class MassifCreatureRules
    {
        public const float TrollHealth = 150f, TrollAttack = 4f, TrollDefense = 2f;
        /// <summary>O território do troll em volta da mesa; quem fica mais que tanto nele (sem oferenda) é atacado.</summary>
        public const float TrollTerritory = 30f, TrollPatience = 20f;
        /// <summary>A pedra: até 12 blocos, a cada tantos segundos, dano de catapulta num raio de 1,5
        /// (contado como tantos segundos de golpe da catapulta).</summary>
        public const float RockReach = 12f, RockSeconds = 4f, RockRadius = 1.5f, RockImpactSeconds = 2f;
        public const float TrollMelee = 2.2f, TrollSpeed = 2.2f;
        /// <summary>Sem apanhar por 10 s, recupera 2% da vida por segundo.</summary>
        public const float RegenAfter = 10f, RegenShare = 0.02f;
        /// <summary>A oferenda: tanto de comida sobre a mesa dá tantos dias de passagem.</summary>
        public const int OfferingFood = 10;
        public const float OfferingDays = 5f, OfferingSeconds = 4f;
        public const int TrollStones = 8, TrollCrystals = 2;
        public const string TrollWarning = "O troll não quer visita";

        public const float ElementalHealth = 40f, ElementalAttack = 3f, ElementalDefense = 1f;
        /// <summary>Ataca quem estiver a até 10 blocos e fora de teto; cada golpe tira também 25 de Calor.</summary>
        public const float ElementalReach = 10f, ElementalWarmthHit = 25f, ElementalHitSeconds = 2f, ElementalMelee = 1.8f, ElementalSpeed = 2f;
        public const int ElementalsMin = 1, ElementalsMax = 3;
        /// <summary>Os elementais aparecem a tanto de um aldeão, e não entram a até 5 blocos de fogo.</summary>
        public const float ElementalSpawnNear = 14f, ElementalSpawnFar = 22f;
        /// <summary>Um aldeão a tanto vê a criatura (o jogador só a vê então).</summary>
        public const float SeenReach = 24f;
        /// <summary>A cada tanto o sistema olha quem está no maciço (fora disso, só as que existem andam).</summary>
        public const float LookSeconds = 0.5f;
    }

    public enum MassifCreatureKind : byte { Troll, IceElemental }

    /// <summary>Uma criatura do maciço com corpo no mundo carregado: o troll junto à mesa, um elemental na nevasca.</summary>
    public struct MassifCreature : IComponentData
    {
        public MassifCreatureKind Kind;
        public float3 Position, Home;
        public float Health, MaxHealth, Heading;
        public double LastHit, NextBlow;
        /// <summary>Villager.Id de quem ele ataca (0: ninguém).</summary>
        public int Target;
        public bool Moving, Standing;
    }

    /// <summary>O maciço na colônia: o lugar (copiado da planta, ou posto pelos testes), o troll (vivo,
    /// oferenda até quando) e a nevasca de agora (quantos elementais ela trouxe).</summary>
    public struct MassifState : IComponentData
    {
        public bool Set;
        /// <summary>A planta já foi olhada (sem maciço nela, não olha de novo).</summary>
        public bool Looked;
        /// <summary>O contorno do maciço (o do mapa).</summary>
        public PlaceShape Shape;
        public float2 Centre => Shape.Centre;
        public float Radius => Shape.Radius;
        public int3 Table, Den;
        public bool HasTable, HasDen;
        public bool TrollDead, TrollFound;
        public float TrollHealth;
        public double OfferingUntil;
        /// <summary>A nevasca (o fim dela) de que os elementais são, e quantos ela tem.</summary>
        public double BlizzardUntil;
        public int Elementals;
    }

    /// <summary>Quem entrou no território do troll: desde quando, e se já foi avisado (uma vez por pessoa).</summary>
    [InternalBufferCapacity(4)]
    public struct TrollVisitor : IBufferElementData
    {
        public int Id;
        public double Since;
        public bool Inside, Warned;
    }

    public static class MassifFauna
    {
        /// <summary>Um ponto dentro do maciço da planta (o coelho é lebre-das-neves, o cervo, cabra).</summary>
        public static bool InMassif(EntityManager em, float2 p)
        {
            MassifState s = Massif.State(em);
            return s.Set && s.Radius > 0f && s.Shape.Contains(p);
        }

        /// <summary>A toca do urso-gigante e uma matilha de lobos-das-neves no maciço (uma vez, com as outras tocas).</summary>
        public static void PlaceLairs(EntityManager em, Entity colony, double now)
        {
            MassifState s = Massif.State(em);
            if (!s.Set || !s.HasDen) return;
            foreach (PredatorLair l in Lairs.Of(em, colony)) if (l.Variant != FaunaVariant.Normal) return;
            int bear = Lairs.Add(em, colony, WildAnimalKind.Bear, s.Den, 1, now);
            SetVariant(em, colony, bear, FaunaVariant.Giant);
            // A matilha no outro lado do maciço (a toca do urso é dele).
            float2 away = s.Shape.Toward(math.normalizesafe(s.Centre - (float2)s.Den.xz, new float2(1f, 0f)), 0.4f);
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            if (q.IsEmpty) return;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int2 at = (int2)math.floor(away);
            int pack = Lairs.Add(em, colony, WildAnimalKind.Wolf, new int3(at.x, TerrainGenerator.Column(at.x, at.y, ctx).Surface + 1, at.y), MassifFaunaRules.SnowPack, now);
            SetVariant(em, colony, pack, FaunaVariant.Snow);
        }

        static void SetVariant(EntityManager em, Entity colony, int id, byte variant)
        {
            if (!Lairs.Find(em, colony, id, out PredatorLair lair)) return;
            lair.Variant = variant;
            Lairs.Set(em, colony, lair);
        }
    }

    /// <summary>O troll da montanha e os elementais de gelo (H4-3, Parte C): as regras, de corpo.</summary>
    public static class Massif
    {
        public static MassifState State(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            MassifState s = em.HasComponent<MassifState>(colony) ? em.GetComponentData<MassifState>(colony) : default;
            if (s.Set || s.Looked) return s;
            using var q = em.CreateEntityQuery(typeof(WorldMapData));
            if (q.IsEmpty) return s;
            MassifSite site = q.GetSingleton<WorldMapData>().Map.Massif;
            if (!site.Has)
            {
                s.Looked = true;
                Save(em, s);
                return s;
            }
            s = new MassifState
            {
                Set = true, Shape = site.Shape,
                Table = site.Table, HasTable = !site.Table.Equals(default(int3)),
                Den = site.Den, HasDen = !site.Den.Equals(default(int3)),
                TrollHealth = MassifCreatureRules.TrollHealth,
            };
            Save(em, s);
            return s;
        }

        public static void Save(EntityManager em, in MassifState s)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<MassifState>(colony)) em.SetComponentData(colony, s);
            else em.AddComponentData(colony, s);
        }

        /// <summary>Tests and tools: the massif's place (and the troll's table) without a world plan.</summary>
        public static void SetSite(EntityManager em, float2 centre, float radius, int3 table, int3 den)
        {
            Save(em, new MassifState
            {
                Set = true, Shape = new PlaceShape(centre, radius), Table = table, HasTable = true, Den = den, HasDen = !den.Equals(default(int3)),
                TrollHealth = MassifCreatureRules.TrollHealth,
            });
        }

        public static bool OfferingHolds(in MassifState s, double now) => s.OfferingUntil > now;

        public static bool InTerritory(in MassifState s, float3 at) =>
            s.HasTable && math.distance(at.xz, new float2(s.Table.x + 0.5f, s.Table.z + 0.5f)) <= MassifCreatureRules.TrollTerritory;

        /// <summary>A oferenda deixada sobre a mesa: o troll come, e por 5 dias deixa passar e minerar.</summary>
        public static void Offer(EntityManager em, double now)
        {
            MassifState s = State(em);
            s.OfferingUntil = now + MassifCreatureRules.OfferingDays * WorldTime.DayLength;
            Save(em, s);
            using var q = em.CreateEntityQuery(typeof(MassifCreature));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                MassifCreature c = em.GetComponentData<MassifCreature>(e);
                if (c.Kind != MassifCreatureKind.Troll) continue;
                c.Target = 0;
                c.Standing = false;
                em.SetComponentData(e, c);
            }
            ColonyLog.Post(em, $"O troll comeu a oferenda: por {MassifCreatureRules.OfferingDays:0} dias deixa passar e minerar.", MessageKind.Goal, s.Table);
        }

        /// <summary>A comida que mais há no estoque (a oferenda leva dela).</summary>
        public static bool OfferingFood(EntityManager em, out Item food)
        {
            food = default;
            ColonyStock stock = Colony.Stock(em);
            int best = 0;
            foreach (Item item in ItemCatalog.Foods)
                if (stock.Get(item) > best) { best = stock.Get(item); food = item; }
            return best >= MassifCreatureRules.OfferingFood;
        }

        /// <summary>A ordem "Deixar oferenda" na ficha: recusada com o motivo, ou ele vai.</summary>
        public static bool OrderOffering(EntityManager em, Entity v, out string why)
        {
            why = null;
            MassifState s = State(em);
            if (!s.Set || !s.HasTable) why = "não há mesa do troll";
            else if (s.TrollDead) why = "o troll morreu";
            else if (!OfferingFood(em, out _)) why = $"precisa de {MassifCreatureRules.OfferingFood} de uma comida no estoque";
            else if (!VillagerSystem.CanDirect(em, v)) why = "não pode agora";
            if (why != null) return false;
            if (em.HasComponent<OfferingOrder>(v)) return true;
            em.AddComponent<OfferingOrder>(v);
            return true;
        }

        public static float DefenseOf(MassifCreatureKind k) => k == MassifCreatureKind.Troll ? MassifCreatureRules.TrollDefense : MassifCreatureRules.ElementalDefense;
        public static string Name(MassifCreatureKind k) => k == MassifCreatureKind.Troll ? "o troll" : "um elemental de gelo";
    }

    /// <summary>A ordem direta "Deixar oferenda" (o aldeão leva 10 de comida à mesa do troll).</summary>
    public struct OfferingOrder : IComponentData { }

    /// <summary>
    /// O troll junto à mesa (só com o chão carregado), os elementais na nevasca acima de 81, e as
    /// lutas deles com os aldeões, pelas regras de combate da vila. Barato quando ninguém está no
    /// maciço: só olha a cada meio segundo se há alguém perto.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class MassifSystem : SystemBase
    {
        float _look;
        bool _anyoneNear;
        EntityQuery _bodies;
        Random _random = new Random(0x7A01u);
        readonly List<Entity> _people = new List<Entity>();

        protected override void OnCreate()
        {
            _bodies = GetEntityQuery(typeof(MassifCreature));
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
            MassifState s = Massif.State(em);
            EntityQuery bodies = _bodies;
            if (!s.Set && bodies.IsEmpty) return;
            _look -= dt;
            if (_look <= 0f)
            {
                _look = MassifCreatureRules.LookSeconds;
                Gather(em, s);
                if (_anyoneNear || !bodies.IsEmpty)
                {
                    VoxelReader w = VoxelReader.Create(em);
                    KeepTroll(em, ref s, ref w, now);
                    KeepElementals(em, ref s, ref w, now);
                    Massif.Save(em, s);
                }
            }
            if (bodies.IsEmpty) return;
            VoxelReader world = VoxelReader.Create(em);
            using var all = bodies.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (!em.Exists(e)) continue;
                MassifCreature c = em.GetComponentData<MassifCreature>(e);
                if (c.Kind == MassifCreatureKind.Troll) Troll(em, e, ref c, ref s, ref world, dt, now);
                else Elemental(em, e, ref c, ref world, dt, now);
                if (!em.Exists(e)) continue;
                if (c.Health <= 0f) { Died(em, e, c, ref s, now); continue; }
                em.SetComponentData(e, c);
            }
            Massif.Save(em, s);
        }

        /// <summary>Os aldeões no mundo (não em viagem nem fora) e se algum está no maciço.</summary>
        void Gather(EntityManager em, in MassifState s)
        {
            _people.Clear();
            _anyoneNear = false;
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (em.GetComponentData<Villager>(v).IsTrader || em.HasComponent<Away>(v) || em.HasComponent<Captive>(v) || em.HasComponent<Travelling>(v)) continue;
                _people.Add(v);
                if (s.Set && s.Shape.Edge(em.GetComponentData<VillagerBody>(v).Position.xz) <= MassifCreatureRules.TrollTerritory) _anyoneNear = true;
            }
        }

        // ------------------------------------------------------------------ o troll

        void KeepTroll(EntityManager em, ref MassifState s, ref VoxelReader w, double now)
        {
            if (!s.HasTable) return;
            Entity body = Body(em, MassifCreatureKind.Troll);
            bool loaded = w.IsLoaded(s.Table);
            if (s.TrollDead || !loaded)
            {
                if (body != Entity.Null)
                {
                    s.TrollHealth = em.GetComponentData<MassifCreature>(body).Health;
                    em.DestroyEntity(body);
                }
                return;
            }
            if (body == Entity.Null)
            {
                float3 at = VillagerBody.Centre(s.Table + new int3(0, 0, -2));
                if (Nav.TryStandNear(ref w, (s.Table + new int3(0, 0, -2)).xz, s.Table.y, 4, out int3 feet)) at = VillagerBody.Centre(feet);
                body = em.CreateEntity(typeof(MassifCreature));
                em.SetName(body, "Troll");
                em.SetComponentData(body, new MassifCreature
                {
                    Kind = MassifCreatureKind.Troll, Position = at, Home = at,
                    Health = s.TrollHealth > 0f ? s.TrollHealth : MassifCreatureRules.TrollHealth, MaxHealth = MassifCreatureRules.TrollHealth,
                });
            }
            MassifCreature troll = em.GetComponentData<MassifCreature>(body);
            if (!s.TrollFound)
                foreach (Entity v in _people)
                    if (math.distance(em.GetComponentData<VillagerBody>(v).Position, troll.Position) <= MassifCreatureRules.SeenReach)
                    {
                        s.TrollFound = true;
                        ColonyLog.Post(em, "Um troll da montanha guarda uma mesa de pedra no maciço gelado.", MessageKind.Danger, s.Table);
                        break;
                    }
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<TrollVisitor>(colony)) em.AddBuffer<TrollVisitor>(colony);
            DynamicBuffer<TrollVisitor> visitors = em.GetBuffer<TrollVisitor>(colony);
            bool offering = Massif.OfferingHolds(s, now);
            // Os avisos vão ao diário depois do laço (postar pode mexer nas entidades e no buffer).
            _posts.Clear();
            foreach (Entity v in _people)
            {
                int id = em.GetComponentData<Villager>(v).Id;
                float3 at = em.GetComponentData<VillagerBody>(v).Position;
                bool inside = Massif.InTerritory(s, at);
                int k = -1;
                for (int i = 0; i < visitors.Length; i++) if (visitors[i].Id == id) { k = i; break; }
                if (!inside)
                {
                    if (k >= 0 && visitors[k].Inside) { TrollVisitor gone = visitors[k]; gone.Inside = false; visitors[k] = gone; }
                    if (troll.Target == id) troll.Target = 0;
                    continue;
                }
                if (k < 0) { visitors.Add(new TrollVisitor { Id = id, Since = now }); k = visitors.Length - 1; }
                TrollVisitor t = visitors[k];
                if (!t.Inside) { t.Inside = true; t.Since = now; }
                if (offering) { visitors[k] = t; continue; }
                if (!t.Warned)
                {
                    // O aviso: ele se levanta e bate no chão (uma vez por pessoa).
                    t.Warned = true;
                    troll.Standing = true;
                    _posts.Add(($"{MassifCreatureRules.TrollWarning}: {em.GetComponentData<Villager>(v).Name} entrou no território dele.", v, true));
                }
                VillagerTask task = em.GetComponentData<VillagerTask>(v);
                // Quem leva a oferenda à mesa não é atacado no caminho (leitura assumida: ele vem dar de comer).
                if (task.Kind == TaskKind.Offering) { if (troll.Target == id) troll.Target = 0; visitors[k] = t; continue; }
                bool mining = task.Kind == TaskKind.Mine && Massif.InTerritory(s, task.Target);
                if (troll.Target == 0 && (mining || now - t.Since > MassifCreatureRules.TrollPatience))
                {
                    troll.Target = id;
                    _posts.Add(($"O troll ataca {em.GetComponentData<Villager>(v).Name}{(mining ? ", que minerava no território dele" : "")}.", v, false));
                }
                visitors[k] = t;
            }
            em.SetComponentData(body, troll);
            foreach (var (text, who, warn) in _posts)
            {
                if (warn) Alerts.Warn(em, text, s.Table, who);
                else ColonyLog.Post(em, text, MessageKind.Danger, (int3)math.floor(troll.Position), who);
            }
        }

        readonly List<(string Text, Entity Who, bool Warn)> _posts = new List<(string, Entity, bool)>();

        void Troll(EntityManager em, Entity e, ref MassifCreature c, ref MassifState s, ref VoxelReader w, float dt, double now)
        {
            // Sem apanhar por 10 s, recupera 2% da vida por segundo.
            if (now - c.LastHit >= MassifCreatureRules.RegenAfter && c.Health < c.MaxHealth)
                c.Health = math.min(c.MaxHealth, c.Health + c.MaxHealth * MassifCreatureRules.RegenShare * dt);
            Entity target = c.Target != 0 ? ColonyLog.Find(em, c.Target) : Entity.Null;
            if (target != Entity.Null && (!em.Exists(target) || em.HasComponent<KnockedOut>(target) || em.HasComponent<Travelling>(target)
                || !Massif.InTerritory(s, em.GetComponentData<VillagerBody>(target).Position) || Massif.OfferingHolds(s, now)))
            {
                c.Target = 0;
                target = Entity.Null;
            }
            TakeBlows(em, ref c, dt, now);
            if (target == Entity.Null)
            {
                Walk(ref c, ref w, c.Home, MassifCreatureRules.TrollSpeed * 0.6f, dt, s, troll: true);
                if (math.distance(c.Position.xz, c.Home.xz) < 1f) c.Standing = false;
                return;
            }
            c.Standing = true;
            float3 at = em.GetComponentData<VillagerBody>(target).Position;
            float d = math.distance(c.Position, at);
            if (d > MassifCreatureRules.TrollMelee) Walk(ref c, ref w, at, MassifCreatureRules.TrollSpeed, dt, s, troll: true);
            else c.Moving = false;
            if (now < c.NextBlow) return;
            if (d <= MassifCreatureRules.TrollMelee)
            {
                Wound(em, target, MassifCreatureRules.TrollAttack, 1f, now, "o troll");
                c.NextBlow = now + 1.0;
            }
            else if (d <= MassifCreatureRules.RockReach)
            {
                // A pedra: dano de catapulta em quem estiver a 1,5 do alvo.
                foreach (Entity v in _people)
                {
                    if (!em.Exists(v) || em.HasComponent<KnockedOut>(v)) continue;
                    if (math.distance(em.GetComponentData<VillagerBody>(v).Position, at) > MassifCreatureRules.RockRadius) continue;
                    Wound(em, v, Combat.EngineAttack(Hearth.Voxels.Mechanics.PartKind.Catapult), MassifCreatureRules.RockImpactSeconds, now, "uma pedra do troll");
                }
                c.NextBlow = now + MassifCreatureRules.RockSeconds;
            }
        }

        // ------------------------------------------------------------------ os elementais

        void KeepElementals(EntityManager em, ref MassifState s, ref VoxelReader w, double now)
        {
            Weather weather = WeatherSystem.Of(em);
            bool blizzard = weather.Kind == WeatherKind.Blizzard;
            using (var q = em.CreateEntityQuery(typeof(MassifCreature)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                if (!blizzard)
                {
                    bool any = false;
                    foreach (Entity e in all)
                        if (em.GetComponentData<MassifCreature>(e).Kind == MassifCreatureKind.IceElemental) { em.DestroyEntity(e); any = true; }
                    if (any) ColonyLog.Post(em, "A nevasca passou: os elementais de gelo se desfizeram.", MessageKind.Work);
                    s.Elementals = 0;
                    s.BlizzardUntil = 0;
                    return;
                }
            if (!s.Set) return;
            if (s.BlizzardUntil != weather.Until)
            {
                // Uma nevasca nova: de 1 a 3 elementais (pela semente do tempo).
                s.BlizzardUntil = weather.Until;
                s.Elementals = MassifCreatureRules.ElementalsMin + (int)(math.hash(new uint2(weather.Seed, 0xE1E3u)) % (uint)(MassifCreatureRules.ElementalsMax - MassifCreatureRules.ElementalsMin + 1));
            }
            int bodies = 0;
            using (var q = em.CreateEntityQuery(typeof(MassifCreature)))
            using (var all = q.ToComponentDataArray<MassifCreature>(Allocator.Temp))
                foreach (MassifCreature c in all) if (c.Kind == MassifCreatureKind.IceElemental) bodies++;
            if (bodies >= s.Elementals) return;
            // Aparece perto de quem está no maciço acima de 81, longe de fogo.
            var fires = new List<float3>();
            var tents = new List<(Entity, int3, double)>();
            Frost.Fires(em, now, false, fires, tents);
            foreach (Entity v in _people)
            {
                float3 at = em.GetComponentData<VillagerBody>(v).Position;
                if (at.y < FrostRules.SnowLine || !s.Shape.Contains(at.xz)) continue;
                for (int tries = 0; tries < 6 && bodies < s.Elementals; tries++)
                {
                    float2 off = _random.NextFloat2Direction() * _random.NextFloat(MassifCreatureRules.ElementalSpawnNear, MassifCreatureRules.ElementalSpawnFar);
                    int2 col = (int2)math.floor(at.xz + off);
                    if (!Nav.TryStandNear(ref w, col, (int)at.y, 8, out int3 feet) || feet.y < FrostRules.SnowLine) continue;
                    float3 spot = VillagerBody.Centre(feet);
                    bool nearFire = false;
                    foreach (float3 f in fires) nearFire |= math.distance(f, spot) <= FrostRules.FireReach;
                    if (nearFire) continue;
                    Entity e = em.CreateEntity(typeof(MassifCreature));
                    em.SetName(e, "IceElemental");
                    em.SetComponentData(e, new MassifCreature
                    {
                        Kind = MassifCreatureKind.IceElemental, Position = spot, Home = spot,
                        Health = MassifCreatureRules.ElementalHealth, MaxHealth = MassifCreatureRules.ElementalHealth,
                    });
                    bodies++;
                    ColonyLog.Post(em, "Um elemental de gelo surgiu na nevasca.", MessageKind.Danger, feet, v);
                }
                if (bodies >= s.Elementals) break;
            }
        }

        void Elemental(EntityManager em, Entity e, ref MassifCreature c, ref VoxelReader w, float dt, double now)
        {
            TakeBlows(em, ref c, dt, now);
            var fires = FiresNow(em, now);
            // O alvo: quem estiver a até 10 blocos, fora de teto (e de tenda).
            Entity target = Entity.Null;
            float best = MassifCreatureRules.ElementalReach;
            foreach (Entity v in _people)
            {
                if (!em.Exists(v) || em.HasComponent<KnockedOut>(v)) continue;
                VillagerBody b = em.GetComponentData<VillagerBody>(v);
                float d = math.distance(b.Position, c.Position);
                if (d > best) continue;
                if (Nav.IsSheltered(ref w, b.Feet) || _frostTents.InTent(b.Feet)) continue;
                best = d;
                target = v;
            }
            c.Target = target != Entity.Null ? em.GetComponentData<Villager>(target).Id : 0;
            float3 goal = target != Entity.Null ? em.GetComponentData<VillagerBody>(target).Position : c.Home;
            if (target == Entity.Null && math.distance(c.Position.xz, c.Home.xz) < 1.5f)
            {
                // Vagando: um ponto novo em volta de onde surgiu.
                float2 off = _random.NextFloat2Direction() * _random.NextFloat(3f, 9f);
                c.Home = new float3(c.Position.x + off.x, c.Position.y, c.Position.z + off.y);
            }
            if (target == Entity.Null || math.distance(c.Position, goal) > MassifCreatureRules.ElementalMelee)
                Walk(ref c, ref w, goal, MassifCreatureRules.ElementalSpeed, dt, default, troll: false, fires);
            if (target == Entity.Null || now < c.NextBlow || math.distance(c.Position, goal) > MassifCreatureRules.ElementalMelee) return;
            Wound(em, target, MassifCreatureRules.ElementalAttack, MassifCreatureRules.ElementalHitSeconds, now, "um elemental de gelo");
            if (em.Exists(target) && em.HasComponent<Warmth>(target))
            {
                Warmth wm = em.GetComponentData<Warmth>(target);
                wm.Value = math.max(0f, wm.Value - MassifCreatureRules.ElementalWarmthHit);
                em.SetComponentData(target, wm);
            }
            c.NextBlow = now + MassifCreatureRules.ElementalHitSeconds;
        }

        readonly FrostWorld _frostTents = new FrostWorld();
        double _firesAt = -1;

        List<float3> FiresNow(EntityManager em, double now)
        {
            if (_firesAt != now)
            {
                _firesAt = now;
                Frost.Fires(em, now, false, _frostTents.Fires, _frostTents.Tents);
            }
            return _frostTents.Fires;
        }

        // ------------------------------------------------------------------ comum

        static Entity Body(EntityManager em, MassifCreatureKind kind)
        {
            using var q = em.CreateEntityQuery(typeof(MassifCreature));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (em.GetComponentData<MassifCreature>(e).Kind == kind) return e;
            return Entity.Null;
        }

        /// <summary>Em linha reta (sem busca de caminho, como o rastejante), sem subir degrau de 3; o
        /// troll não sai do território; o elemental não entra a 5 blocos de fogo.</summary>
        static void Walk(ref MassifCreature c, ref VoxelReader w, float3 goal, float speed, float dt, in MassifState s, bool troll, List<float3> fires = null)
        {
            float3 delta = goal - c.Position;
            delta.y = 0f;
            float distance = math.length(delta);
            c.Moving = false;
            if (distance < 0.3f) return;
            float3 next = c.Position + delta / distance * math.min(distance, speed * dt);
            if (troll && !Massif.InTerritory(s, next)) return;
            if (fires != null)
                foreach (float3 f in fires)
                    if (math.distance(f.xz, next.xz) <= FrostRules.FireReach) return;
            if (!Nav.TryStandNear(ref w, (int2)math.floor(next.xz), (int)math.floor(c.Position.y), Nav.MaxClimb, out int3 ground)) return;
            next.y = ground.y;
            c.Position = next;
            c.Heading = math.atan2(delta.x, delta.z);
            c.Moving = true;
        }

        /// <summary>Os lutadores ao alcance batem nela (pelas regras de combate da vila).</summary>
        void TakeBlows(EntityManager em, ref MassifCreature c, float dt, double now)
        {
            foreach (Entity v in _people)
            {
                if (!em.Exists(v) || em.HasComponent<KnockedOut>(v)) continue;
                Villager who = em.GetComponentData<Villager>(v);
                if (!Professions.Fights(who.Profession) || who.Retired) continue;
                float reach = Combat.Reach(who.Profession, who.IronSword) + (c.Kind == MassifCreatureKind.Troll ? 0.6f : 0f);
                if (math.distance(em.GetComponentData<VillagerBody>(v).Position, c.Position) > reach) continue;
                float attack = Combat.Attack(who.Profession, who.IronSword) * Pieces.GearFactor(em, v, weapon: true) + Alchemy.AttackBonus(em, v, living: c.Kind == MassifCreatureKind.Troll);
                c.Health -= Combat.Hit(attack, Massif.DefenseOf(c.Kind)) * dt;
                c.LastHit = now;
            }
        }

        /// <summary>Um golpe (ou tantos segundos de golpe) num aldeão: cai ferido no fim, como numa luta.</summary>
        static void Wound(EntityManager em, Entity v, float attack, float seconds, double now, string by)
        {
            if (!em.Exists(v) || em.HasComponent<KnockedOut>(v)) return;
            Villager who = em.GetComponentData<Villager>(v);
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            float defense = Combat.Defense(who.Profession, gear) * Pieces.GearFactor(em, v, weapon: false) + Alchemy.DefenseBonus(em, v);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Health = math.max(0.1f, n.Health - Combat.WoundRate(attack, defense, who.Stats.MaxHealth) * seconds);
            em.SetComponentData(v, n);
            Defense.WarnVictim(em, v, em.GetComponentData<VillagerBody>(v).Position, by, now);
            if (n.Health <= 0.1f) Defense.KnockDown(em, v, now);
        }

        static void Died(EntityManager em, Entity e, in MassifCreature c, ref MassifState s, double now)
        {
            int3 at = (int3)math.floor(c.Position);
            if (c.Kind == MassifCreatureKind.Troll)
            {
                // Morto, não volta.
                s.TrollDead = true;
                s.TrollHealth = 0f;
                StockpileOps.Drop(em, Item.Stone, MassifCreatureRules.TrollStones, at);
                StockpileOps.Drop(em, Item.GlacialCrystal, MassifCreatureRules.TrollCrystals, at);
                ColonyLog.Post(em, "O troll da montanha caiu. A mesa de pedra está livre.", MessageKind.Goal, at);
            }
            else
            {
                StockpileOps.Drop(em, Item.GlacialCrystal, 1, at);
                s.Elementals = math.max(0, s.Elementals - 1);
                ColonyLog.Post(em, "Um elemental de gelo se desfez em cristal.", MessageKind.Goal, at);
            }
            em.DestroyEntity(e);
        }

        /// <summary>Tests: look again now (who is in the massif, the troll, the elementals).</summary>
        public void LookNow() => _look = 0f;
    }

    /// <summary>O que a Parte C salva: o estado do maciço, quem entrou no território do troll e as criaturas com corpo.</summary>
    [System.Serializable]
    public class MassifSave
    {
        public bool set; public float cx, cz, radius; public int tx, ty, tz, dx, dy, dz; public bool hasTable, hasDen;
        public bool trollDead, trollFound; public float trollHealth; public double offeringUntil, blizzardUntil; public int elementals;
        [System.Serializable] public class VisitorDto { public int id; public double since; public bool inside, warned; }
        [System.Serializable] public class CreatureDto { public int kind; public float x, y, z, hx, hy, hz, health, maxHealth; public double lastHit; public int target; }
        public List<VisitorDto> visitors = new List<VisitorDto>();
        public List<CreatureDto> creatures = new List<CreatureDto>();

        public static MassifSave Capture(EntityManager em)
        {
            var save = new MassifSave();
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<MassifState>(colony))
            {
                MassifState s = em.GetComponentData<MassifState>(colony);
                save.set = s.Set; save.cx = s.Centre.x; save.cz = s.Centre.y; save.radius = s.Radius;
                save.tx = s.Table.x; save.ty = s.Table.y; save.tz = s.Table.z; save.dx = s.Den.x; save.dy = s.Den.y; save.dz = s.Den.z;
                save.hasTable = s.HasTable; save.hasDen = s.HasDen; save.trollDead = s.TrollDead; save.trollFound = s.TrollFound;
                save.trollHealth = s.TrollHealth; save.offeringUntil = s.OfferingUntil; save.blizzardUntil = s.BlizzardUntil; save.elementals = s.Elementals;
            }
            if (em.HasBuffer<TrollVisitor>(colony))
                foreach (TrollVisitor t in em.GetBuffer<TrollVisitor>(colony))
                    save.visitors.Add(new VisitorDto { id = t.Id, since = t.Since, inside = t.Inside, warned = t.Warned });
            using var q = em.CreateEntityQuery(typeof(MassifCreature));
            using var all = q.ToComponentDataArray<MassifCreature>(Allocator.Temp);
            foreach (MassifCreature c in all)
                save.creatures.Add(new CreatureDto
                {
                    kind = (int)c.Kind, x = c.Position.x, y = c.Position.y, z = c.Position.z, hx = c.Home.x, hy = c.Home.y, hz = c.Home.z,
                    health = c.Health, maxHealth = c.MaxHealth, lastHit = c.LastHit, target = c.Target,
                });
            return save;
        }

        /// <summary>O contorno vem do mapa (feito da semente); o disco guardado só serve a um mundo sem mapa.</summary>
        static PlaceShape Outline(EntityManager em, MassifSave save)
        {
            using var q = em.CreateEntityQuery(typeof(WorldMapData));
            if (!q.IsEmpty)
            {
                MassifSite site = q.GetSingleton<WorldMapData>().Map.Massif;
                if (site.Has) return site.Shape;
            }
            return new PlaceShape(new float2(save.cx, save.cz), save.radius);
        }

        public static void Restore(EntityManager em, MassifSave save)
        {
            Entity colony = Colony.Ensure(em);
            if (save == null) return;
            if (save.set)
                Massif.Save(em, new MassifState
                {
                    Set = true, Shape = Outline(em, save),
                    Table = new int3(save.tx, save.ty, save.tz), Den = new int3(save.dx, save.dy, save.dz), HasTable = save.hasTable, HasDen = save.hasDen,
                    TrollDead = save.trollDead, TrollFound = save.trollFound, TrollHealth = save.trollHealth,
                    OfferingUntil = save.offeringUntil, BlizzardUntil = save.blizzardUntil, Elementals = save.elementals,
                });
            DynamicBuffer<TrollVisitor> visitors = em.HasBuffer<TrollVisitor>(colony) ? em.GetBuffer<TrollVisitor>(colony) : em.AddBuffer<TrollVisitor>(colony);
            visitors.Clear();
            foreach (VisitorDto v in save.visitors) visitors.Add(new TrollVisitor { Id = v.id, Since = v.since, Inside = v.inside, Warned = v.warned });
            foreach (CreatureDto c in save.creatures)
            {
                Entity e = em.CreateEntity(typeof(MassifCreature));
                em.SetName(e, ((MassifCreatureKind)c.kind).ToString());
                em.SetComponentData(e, new MassifCreature
                {
                    Kind = (MassifCreatureKind)c.kind, Position = new float3(c.x, c.y, c.z), Home = new float3(c.hx, c.hy, c.hz),
                    Health = c.health, MaxHealth = c.maxHealth, LastHit = c.lastHit, Target = c.target,
                });
            }
        }
    }
}
