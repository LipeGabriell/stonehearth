using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H4-5 no jogo: o dia da floresta (o Favor volta para 0, galhos caídos, pactos, guardiões que
    /// crescem de novo), quem se perde, os guardiões com corpo onde o terreno está carregado (BASE-1),
    /// o espírito no círculo, o cervo-branco e o javali-de-musgo, a flor-da-lua e os tocos que voltam,
    /// a muda ancestral na vila, o rito e o Vigor do Druida.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class AncientForestSystem : SystemBase
    {
        readonly List<(Entity E, float3 At, bool Inside, Profession Job, TaskKind Task, int3 Target, bool Down, bool Iron)> _people
            = new List<(Entity, float3, bool, Profession, TaskKind, int3, bool, bool)>();
        double _nextSecond = double.MinValue, _lastSecond = double.NaN, _nextFauna;
        ulong _seed;
        bool _started;
        Random _random = new Random(0xF0E57u);
        /// <summary>Quanto o último quadro custou (ms): o teste de desempenho lê.</summary>
        public static double LastMs;

        protected override void OnCreate()
        {
            RequireForUpdate<VoxelWorldState>();
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<WorldMapData>();
            RequireForUpdate<ColonyClock>();
        }

        protected override void OnUpdate()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            EntityManager em = EntityManager;
            ulong seed = SystemAPI.GetSingleton<VoxelWorldConfig>().Seed;
            if (!_started || seed != _seed)
            {
                _started = true;
                _seed = seed;
                _nextSecond = double.MinValue;
                _lastSecond = double.NaN;
                _routes.Clear();
            }
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            WorldMap map = SystemAPI.GetSingleton<WorldMapData>().Map;
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            double now = time.Seconds;
            VoxelReader w = VoxelReader.Create(em);
            // A muda ancestral e o Druida valem com ou sem floresta carregada.
            AncientSaplings.Grow(em, dt / WorldTime.DayLength, ref w, em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>()));
            if (!AncientGrove.Any(map)) { Druidic(em, now, time.IsNight); LastMs = clock.Elapsed.TotalMilliseconds; return; }
            AncientForests.Place(em, now);
            Snapshot(em, map, ref w);
            bool second = now >= _nextSecond;
            if (second)
            {
                double since = double.IsNaN(_lastSecond) ? 0 : now - _lastSecond;
                _lastSecond = now;
                _nextSecond = now + 1.0;
                Daily(em, map, now);
                Seconds(em, map, ref w, (float)since, now, time.IsNight);
                Druidic(em, now, time.IsNight);
            }
            if (now >= _nextFauna)
            {
                _nextFauna = now + 4.0;
                Fauna(em, map, ref w, now);
            }
            Guardians(em, map, ref w, dt, now);
            LastMs = clock.Elapsed.TotalMilliseconds;
        }

        void Snapshot(EntityManager em, in WorldMap map, ref VoxelReader w)
        {
            _people.Clear();
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody), typeof(VillagerTask));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Villager who = em.GetComponentData<Villager>(v);
                if (who.IsTrader || em.HasComponent<Travelling>(v) || em.HasComponent<Captive>(v)) continue;
                VillagerBody body = em.GetComponentData<VillagerBody>(v);
                VillagerTask task = em.GetComponentData<VillagerTask>(v);
                _people.Add((v, body.Position, map.Forest.Contains(body.Position.xz), who.Profession, task.Kind, task.Target,
                    em.HasComponent<KnockedOut>(v), who.IronSword));
            }
        }

        // ------------------------------------------------------------------ o dia

        void Daily(EntityManager em, in WorldMap map, double now)
        {
            ForestState s = AncientForests.Of(em);
            int day = (int)(now / WorldTime.DayLength) + 1;
            if (s.LastDay == 0) { s.LastDay = day; AncientForests.Set(em, s); return; }
            while (s.LastDay < day)
            {
                s.LastDay++;
                // O Favor volta 1 por dia na direção de 0.
                if (s.Favor != 0)
                {
                    AncientForests.Set(em, s);
                    AncientForests.Change(em, s.Favor > 0 ? -ForestRules.DecayPerDay : ForestRules.DecayPerDay, null);
                    s = AncientForests.Of(em);
                }
                ForestMood mood = AncientForests.MoodOf(s.Favor);
                // Galhos caídos (não em Hostil), e os do pacto no círculo.
                if (mood != ForestMood.Hostile)
                    DropBranches(em, map, ForestRules.BranchesMin + _random.NextInt(ForestRules.BranchesMax - ForestRules.BranchesMin + 1), false);
                if (s.PactBranches)
                {
                    DropBranches(em, map, ForestRules.PactBranches, true);
                    if (now > s.BranchesDue)
                    {
                        s.BranchMisses++;
                        s.BranchesDue = now + ForestRules.SapEveryDays * WorldTime.DayLength;
                        bool over = s.BranchMisses >= 3;
                        if (over) s.PactBranches = false;
                        AncientForests.Set(em, s);
                        AncientForests.Change(em, ForestRules.MissBranchOffering, "oferenda do pacto dos galhos perdida");
                        if (over) ColonyLog.Post(em, "O pacto dos galhos acabou: três oferendas perdidas.", MessageKind.Danger);
                        s = AncientForests.Of(em);
                    }
                }
                // O javali volta devagar; o guardião cresce de novo em Amiga ou Guardiã.
                if (now >= s.NextBoar)
                {
                    s.NextBoar = now + ForestRules.BoarRegrowDays * WorldTime.DayLength;
                    if (s.Boars < s.BoarsOrigin) s.Boars++;
                }
                if (now >= s.NextGuardian)
                {
                    s.NextGuardian = now + ForestRules.GuardianRegrowDays * WorldTime.DayLength;
                    if (mood >= ForestMood.Friendly) RegrowGuardian(em, map);
                }
                AncientForests.Set(em, s);
            }
        }

        /// <summary>Galhos caídos: toras ancestrais no chão, ao pé de árvores sorteadas (ou juntas no círculo).</summary>
        void DropBranches(EntityManager em, in WorldMap map, int n, bool atCircle)
        {
            // Os que ninguém buscou ficam; acima de um tanto não caem mais.
            int lying = 0;
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var items = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in items)
                    if (g.Item == Item.AncientLog && map.Forest.Contains(((float3)g.Cell).xz)) lying += g.Count;
            if (lying >= ForestRules.BranchesLyingMax) return;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            for (int i = 0; i < n; i++)
            {
                int3 cell;
                if (atCircle) cell = map.Forest.Spirit + new int3(1, 0, 1);
                else
                {
                    AncientTree t = map.AncientTrees[_random.NextInt(map.AncientTrees.Length)];
                    int2 col = t.Corner + new int2(-2 - _random.NextInt(3), _random.NextInt(t.Trunk));
                    cell = new int3(col.x, TerrainGenerator.Column(col.x, col.y, ctx).Surface + 1, col.y);
                }
                StockpileOps.Drop(em, Item.AncientLog, 1, cell);
            }
        }

        void RegrowGuardian(EntityManager em, in WorldMap map)
        {
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<ForestGuardian> all = em.GetBuffer<ForestGuardian>(colony);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].Alive) continue;
                ForestGuardian g = all[i];
                g.Alive = true;
                g.Health = ForestRules.GuardianHealth;
                g.Away = g.Returning = false;
                all[i] = g;
                ColonyLog.Post(em, "Um guardião novo cresceu na floresta ancestral.", MessageKind.Work);
                return;
            }
        }

        // ------------------------------------------------------------------ a cada segundo

        void Seconds(EntityManager em, in WorldMap map, ref VoxelReader w, float since, double now, bool night)
        {
            ForestState s = AncientForests.Of(em);
            ForestMood mood = AncientForests.MoodOf(s.Favor);
            // Achada: alguém entrou.
            if (!s.Found)
                foreach (var p in _people)
                    if (p.Inside)
                    {
                        s.Found = true;
                        AncientForests.Set(em, s);
                        ColonyLog.Post(em, "Acharam uma floresta de árvores enormes com um círculo de pedras no meio.", MessageKind.Goal, map.Forest.Spirit);
                        break;
                    }
            // Perder-se: em Arisca e Hostil, por hora de jogo dentro da floresta.
            float perHour = mood == ForestMood.Hostile ? ForestRules.LostPerHourHostile : mood == ForestMood.Wary ? ForestRules.LostPerHourWary : 0f;
            if (perHour > 0f && since > 0f)
            {
                float chance = 1f - math.pow(1f - perHour, since / (WorldTime.DayLength / 24f));
                foreach (var p in _people)
                {
                    if (!p.Inside || p.Down || em.HasComponent<LostInForest>(p.E) || em.HasComponent<InRite>(p.E)) continue;
                    if (Druids.Is(em, p.E)) continue; // a floresta não perde o seu Druida
                    if (_random.NextFloat() >= chance) continue;
                    Lose(em, map, p.E, p.At, escorted: false);
                }
            }
            // O espírito: visível enquanto alguém fala com ele.
            foreach (var p in _people)
                if (p.Task == TaskKind.TalkToSpirit && math.distance(p.At, (float3)map.Forest.Spirit) < 12f) { s = AncientForests.Of(em); s.SpiritUntil = now + 30.0; AncientForests.Set(em, s); break; }
            Spirit(em, map, now);
            // Quem vê o cervo-branco; quem passa à sombra da muda ancestral.
            SeeWhiteDeer(em, ref w, now);
            foreach (var p in _people)
                if (AncientSaplings.ShadeNear(em, p.At, ForestRules.ShadeSeen)) Thoughts.Add(em, p.E, ThoughtKind.ShadeOfOldTree, now);
            // A flor-da-lua volta; o toco vira muda.
            Regrow(em, ref w, now);
            Pact(em, map, now);
            Rite(em, map, now, mood);
        }

        /// <summary>Perdido (ou expulso por um guardião): anda até a borda mais perto.</summary>
        public static void Lose(EntityManager em, in WorldMap map, Entity v, float3 at, bool escorted)
        {
            float2 dir = math.normalizesafe(at.xz - map.Forest.Centre, new float2(1, 0));
            float2 exit = map.Forest.Shape.Toward(dir, 1f, 6f);
            var lost = new LostInForest { Exit = new float3(exit.x, at.y, exit.y), Escorted = escorted };
            if (em.HasComponent<LostInForest>(v)) em.SetComponentData(v, lost);
            else em.AddComponentData(v, lost);
            if (!escorted)
                ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} se perdeu na floresta ancestral.", MessageKind.Danger, (int3)math.floor(at), v);
        }

        void SeeWhiteDeer(EntityManager em, ref VoxelReader w, double now)
        {
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            if (q.IsEmpty) return;
            using var animals = q.ToComponentDataArray<WildAnimal>(Allocator.Temp);
            foreach (WildAnimal a in animals)
            {
                if (a.Kind != WildAnimalKind.WhiteDeer || a.Health <= 0f) continue;
                foreach (var p in _people)
                {
                    if (p.Down || math.distance(p.At, a.Position) > ForestRules.SawDeerReach) continue;
                    double last = em.HasComponent<SawWhiteDeer>(p.E) ? em.GetComponentData<SawWhiteDeer>(p.E).Last : double.MinValue;
                    if (now - last < ForestRules.SawDeerAgainDays * WorldTime.DayLength) continue;
                    if (!Combat.Sees(ref w, p.At + new float3(0, 1.5f, 0), a.Position + new float3(0, 1f, 0))) continue;
                    var seen = new SawWhiteDeer { Last = now };
                    if (em.HasComponent<SawWhiteDeer>(p.E)) em.SetComponentData(p.E, seen);
                    else em.AddComponentData(p.E, seen);
                    Thoughts.Add(em, p.E, ThoughtKind.SawWhiteDeer, now);
                }
            }
        }

        void Regrow(EntityManager em, ref VoxelReader w, double now)
        {
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<VoxelEditRequest> edits = em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>());
            if (em.HasBuffer<MoonflowerPicked>(colony))
            {
                DynamicBuffer<MoonflowerPicked> flowers = em.GetBuffer<MoonflowerPicked>(colony);
                for (int i = flowers.Length - 1; i >= 0; i--)
                {
                    if (now < flowers[i].Back || !w.IsLoaded(flowers[i].Cell)) continue;
                    if (w.Block(flowers[i].Cell) == BlockIds.Air) edits.Add(new VoxelEditRequest { Voxel = flowers[i].Cell, Block = BlockIds.MoonFlower });
                    flowers.RemoveAt(i);
                }
            }
            if (em.HasBuffer<ForestStump>(colony))
            {
                DynamicBuffer<ForestStump> stumps = em.GetBuffer<ForestStump>(colony);
                for (int i = stumps.Length - 1; i >= 0; i--)
                {
                    if (now < stumps[i].At) continue;
                    int3 foot = stumps[i].Foot;
                    stumps.RemoveAt(i);
                    Saplings.Plant(em, colony, foot);
                    stumps = em.GetBuffer<ForestStump>(colony);
                }
            }
        }

        // ------------------------------------------------------------------ o espírito

        void Spirit(EntityManager em, in WorldMap map, double now)
        {
            ForestState s = AncientForests.Of(em);
            using var q = em.CreateEntityQuery(typeof(ForestCreature));
            using var all = q.ToEntityArray(Allocator.Temp);
            Entity body = Entity.Null;
            foreach (Entity e in all) if (em.GetComponentData<ForestCreature>(e).Kind == ForestCreatureKind.Spirit) body = e;
            bool shown = now < s.SpiritUntil;
            if (shown && body == Entity.Null)
            {
                Entity e = em.CreateEntity(typeof(ForestCreature));
                em.SetName(e, "Espírito da floresta");
                float3 at = VillagerBody.Centre(map.Forest.Spirit);
                em.SetComponentData(e, new ForestCreature { Kind = ForestCreatureKind.Spirit, Position = at, Goal = at, Awake = true, Seen = true });
            }
            else if (!shown && body != Entity.Null) em.DestroyEntity(body);
        }

        // ------------------------------------------------------------------ pacto da guarda

        /// <summary>Com aviso de ataque a um assentamento a até 200 blocos da borda (a vila, ou um posto
        /// com o bando nele), um guardião viaja até lá e luta; sem orcs, volta. Com o Favor abaixo de 40,
        /// termina a luta e volta.</summary>
        void Pact(EntityManager em, in WorldMap map, double now)
        {
            ForestState s = AncientForests.Of(em);
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<ForestGuardian>(colony)) return;
            using var bq = em.CreateEntityQuery(typeof(ColonyBanner));
            if (bq.IsEmpty) return;
            float3 banner = bq.GetSingleton<ColonyBanner>().Cell;
            // O assentamento sob aviso mais perto da floresta: a vila primeiro, depois os postos atacados.
            bool warned = false;
            float3 target = banner;
            float reach = float.MaxValue;
            if (em.HasComponent<RaidWarning>(colony) || Defense.RaidersAround(em))
            {
                warned = true;
                reach = map.Forest.Shape.Edge(banner.xz);
            }
            if (!warned || reach > ForestRules.GuardPactReach) // a vila vem antes
                foreach (Entity post in Outposts.All(em))
                {
                    if (!PostRaids.UnderAttack(em, post)) continue;
                    float3 site = em.GetComponentData<Outpost>(post).Site;
                    float d = map.Forest.Shape.Edge(site.xz);
                    if (d < reach) { reach = d; target = site; warned = true; }
                }
            bool wanted = s.PactGuard && s.Favor >= ForestRules.PactFrom && warned && reach <= ForestRules.GuardPactReach;
            DynamicBuffer<ForestGuardian> guards = em.GetBuffer<ForestGuardian>(colony);
            int away = -1;
            for (int i = 0; i < guards.Length; i++) if (guards[i].Alive && guards[i].Away) away = i;
            if (away < 0 && wanted)
            {
                float travel = math.max(0f, reach) / ForestRules.GuardianSpeed;
                for (int i = 0; i < guards.Length; i++)
                {
                    if (!guards[i].Alive) continue;
                    ForestGuardian g = guards[i];
                    g.Away = true;
                    g.Returning = false;
                    g.AwayAt = target;
                    g.Arrives = now + travel;
                    guards[i] = g;
                    RemoveBody(em, g.Id, ref g);
                    guards = em.GetBuffer<ForestGuardian>(colony);
                    guards[i] = g;
                    bool village = target.Equals(banner);
                    ColonyLog.Post(em, village ? "Pacto da guarda: um guardião da floresta vem defender a vila."
                        : "Pacto da guarda: um guardião da floresta vai defender o posto.", MessageKind.Goal, (int3)target);
                    return;
                }
                return;
            }
            if (away < 0) return;
            ForestGuardian a = guards[away];
            float3 at = a.AwayAt;
            bool raiders = RaidersNear(em, at, ForestRules.GuardianFightReach);
            if (!a.Returning && now >= a.Arrives && !raiders && (!warned || !s.PactGuard || s.Favor < ForestRules.PactFrom))
            {
                // Acabou a luta (ou o pacto, ou o Favor caiu): volta para a floresta.
                RemoveBody(em, a.Id, ref a);
                guards = em.GetBuffer<ForestGuardian>(colony);
                a.Returning = true;
                a.Arrives = now + math.max(0f, map.Forest.Shape.Edge(at.xz)) / ForestRules.GuardianSpeed;
                guards[away] = a;
                ColonyLog.Post(em, "O guardião volta para a floresta ancestral.", MessageKind.Work);
            }
            else if (a.Returning && now >= a.Arrives)
            {
                a.Away = a.Returning = false;
                guards[away] = a;
            }
        }

        /// <summary>Os orcs contra quem o guardião do pacto luta: os que atacam a vila e o bando no posto.</summary>
        static bool Foe(EntityManager em, Entity r) => !Defense.AwayFromTheVillage(em, r) || em.HasComponent<PostRaider>(r);

        static bool RaidersNear(EntityManager em, float3 at, float reach)
        {
            using var q = em.CreateEntityQuery(typeof(Raider));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity r in all)
                if (Foe(em, r) && em.GetComponentData<Raider>(r).Health > 0f
                    && math.distance(em.GetComponentData<Raider>(r).Position, at) <= reach) return true;
            return false;
        }

        void RemoveBody(EntityManager em, int id, ref ForestGuardian g)
        {
            using var q = em.CreateEntityQuery(typeof(ForestCreature));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                ForestCreature c = em.GetComponentData<ForestCreature>(e);
                if (c.Kind != ForestCreatureKind.Guardian || c.Id != id) continue;
                g.Health = c.Health;
                em.DestroyEntity(e);
            }
        }

        // ------------------------------------------------------------------ o rito

        void Rite(EntityManager em, in WorldMap map, double now, ForestMood mood)
        {
            ForestState s = AncientForests.Of(em);
            if (s.RiteId == 0) return;
            Entity v = Druids.Find(em, s.RiteId);
            string fail = null;
            if (v == Entity.Null || !em.HasComponent<InRite>(v)) fail = "quem fazia o rito não está mais no círculo";
            else if (em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v)) fail = "foi atacado no círculo";
            else if (em.GetComponentData<VillagerNeeds>(v).Health < em.GetComponentData<InRite>(v).HealthAtStart - 0.05f) fail = "foi atacado no círculo";
            else if (mood == ForestMood.Hostile) fail = "a floresta ficou hostil";
            if (fail == null)
            {
                // A comida levada: uma porção a cada meio dia, enquanto houver.
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                if (n.Food < 0.45f)
                {
                    if (s.RiteFood <= 0) fail = "a comida do rito acabou";
                    else
                    {
                        s.RiteFood--;
                        n.Food = math.min(1f, n.Food + 0.5f);
                        em.SetComponentData(v, n);
                        AncientForests.Set(em, s);
                    }
                }
            }
            if (fail != null)
            {
                byte staff = s.RiteStaff;
                if (staff == Druids.FromTree) s.StaffsKept++;
                s.RiteStaff = 0;
                s.RiteId = 0;
                s.RiteRetryFrom = now + ForestRules.RiteRetryDays * WorldTime.DayLength;
                AncientForests.Set(em, s);
                if (v != Entity.Null && em.Exists(v))
                {
                    if (em.HasComponent<InRite>(v)) em.RemoveComponent<InRite>(v);
                    int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
                    if (staff == Druids.FromStock) { StockpileOps.Drop(em, Item.DruidStaff, 1, feet); Druids.StaffFell(em); }
                    else if (staff == 0) StockpileOps.Drop(em, Item.AncientLog, ForestRules.StaffLogs, feet);
                }
                else if (staff == Druids.FromStock) Druids.KeepStaff(em); // não há mais quem o segure: volta à árvore-mãe
                ColonyLog.Post(em, $"O rito do Druida falhou: {fail}. Pode ser tentado de novo em {ForestRules.RiteRetryDays:0} dias.", MessageKind.Danger, map.Forest.Spirit);
                return;
            }
            if (now - s.RiteStart < ForestRules.RiteDays * WorldTime.DayLength) return;
            em.RemoveComponent<InRite>(v);
            Druids.Make(em, v);
            s.RiteId = 0;
            s.RiteStaff = 0;
            s.DruidId = em.GetComponentData<Villager>(v).Id;
            AncientForests.Set(em, s);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} é o Druida da floresta ancestral. Recebeu o cajado.", MessageKind.Goal, map.Forest.Spirit, v);
        }

        /// <summary>Começa o rito (o aldeão chegou ao círculo com a comida; as toras do cajado saem do estoque).</summary>
        public static bool BeginRite(EntityManager em, Entity v, int food, double now, out string why)
        {
            why = AncientForests.CannotAsk(em, SpiritAsk.Druid, v);
            ForestState s = AncientForests.Of(em);
            if (why == null && s.Favor < ForestRules.DruidFrom) why = $"pede Favor {ForestRules.DruidFrom}";
            if (why == null && food < ForestRules.RiteFood) why = $"pede {ForestRules.RiteFood} de comida levada";
            byte staff = 0;
            if (why == null)
            {
                // O cajado de quem veio antes, se há; senão, um novo, das toras.
                if (s.StaffsKept > 0) { s.StaffsKept--; staff = Druids.FromTree; }
                else if (Trade.TakeFromStock(em, Item.DruidStaff, 1)) staff = Druids.FromStock;
            }
            if (why == null && staff == 0 && !Trade.TakeFromStock(em, Item.AncientLog, ForestRules.StaffLogs)) why = $"faltam {ForestRules.StaffLogs} toras ancestrais";
            if (why != null) return false;
            s.RiteId = em.GetComponentData<Villager>(v).Id;
            s.RiteStart = now;
            s.RiteFood = food;
            s.RiteStaff = staff;
            AncientForests.Set(em, s);
            var rite = new InRite { Start = now, HealthAtStart = em.GetComponentData<VillagerNeeds>(v).Health };
            if (em.HasComponent<InRite>(v)) em.SetComponentData(v, rite);
            else em.AddComponentData(v, rite);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} começou o rito do Druida: {ForestRules.RiteDays:0} dias no círculo.", MessageKind.Goal, null, v);
            return true;
        }

        // ------------------------------------------------------------------ o Druida

        void Druidic(EntityManager em, double now, bool night)
        {
            Entity colony = Colony.Ensure(em);
            using (var q = em.CreateEntityQuery(typeof(Druid), typeof(Villager), typeof(VillagerBody)))
            using (var all = q.ToEntityArray(Allocator.Temp))
            {
                float hours = (float)(double.IsNaN(_druidLast) ? 0 : (now - _druidLast) / (WorldTime.DayLength / 24.0));
                foreach (Entity v in all) Druids.Tick(em, v, math.max(0f, hours), night);
            }
            _druidLast = now;
            AncientSaplings.GroveBack(em);
            // Morto o Druida: outro só depois de 20 dias.
            if (!em.HasComponent<ForestState>(colony)) return;
            Druids.StaffHome(em, now);
            ForestState s = em.GetComponentData<ForestState>(colony);
            if (s.DruidId != 0 && Druids.Find(em, s.DruidId) == Entity.Null)
            {
                s.DruidId = 0;
                s.DruidAgainFrom = now + ForestRules.DruidAgainDays * WorldTime.DayLength;
                em.SetComponentData(colony, s);
                ColonyLog.Post(em, $"O Druida morreu. A floresta aceita outro em {ForestRules.DruidAgainDays:0} dias, com Favor {ForestRules.DruidFrom}.", MessageKind.Danger);
            }
        }

        double _druidLast = double.NaN;

        // ------------------------------------------------------------------ cervo-branco e javali

        /// <summary>Os bichos da floresta: corpos só perto de quem está nela (os números ficam na floresta).</summary>
        void Fauna(EntityManager em, in WorldMap map, ref VoxelReader w, double now)
        {
            ForestState s = AncientForests.Of(em);
            bool friendly = AncientForests.MoodOf(s.Favor) >= ForestMood.Friendly;
            int deer = 0, boars = 0;
            using (var q = em.CreateEntityQuery(typeof(WildAnimal)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    WildAnimal a = em.GetComponentData<WildAnimal>(e);
                    if (!a.OfTheForest || a.Tamed || a.Health <= 0f) continue;
                    bool near = a.Marked;
                    foreach (var p in _people) if (math.distancesq(p.At, a.Position) < ForestRules.FaunaNear * ForestRules.FaunaNear) { near = true; break; }
                    if (!near) { em.DestroyEntity(e); continue; }
                    if (a.Kind == WildAnimalKind.WhiteDeer) { deer++; if (a.Unafraid != friendly) { a.Unafraid = friendly; em.SetComponentData(e, a); } }
                    else boars++;
                }
            var inside = new List<float3>();
            foreach (var p in _people) if (p.Inside && !p.Down) inside.Add(p.At);
            if (inside.Count == 0) return;
            for (int k = 0; k < 2; k++)
            {
                bool white = k == 0;
                if ((white ? deer >= s.WhiteDeer : boars >= s.Boars)) continue;
                float3 around = inside[_random.NextInt(inside.Count)];
                float2 off = _random.NextFloat2Direction() * _random.NextFloat(14f, 30f);
                int2 col = (int2)math.floor(around.xz + off);
                if (!map.Forest.Contains(col)) continue;
                if (!Nav.TryStandNear(ref w, col, (int)around.y, 10, out int3 feet) || w.Block(feet - new int3(0, 1, 0)) != BlockIds.Moss) continue;
                Entity body = WildFaunaSystem.Spawn(em, Regions.Of(feet.xz), white ? WildAnimalKind.WhiteDeer : WildAnimalKind.MossBoar, VillagerBody.Centre(feet), _random.NextFloat(0f, 6.283f));
                WildAnimal a = em.GetComponentData<WildAnimal>(body);
                a.Unafraid = white && friendly;
                a.Female = _random.NextBool();
                em.SetComponentData(body, a);
            }
        }

        // ------------------------------------------------------------------ guardiões

        readonly Dictionary<int, (double Until, List<int3> Steps)> _routes = new Dictionary<int, (double, List<int3>)>();
        readonly List<int3> _goals = new List<int3>(1);

        readonly Dictionary<int2, int> _ground = new Dictionary<int2, int>();
        (float2, byte, int2) _groundOf; // semente, relevo e tamanho: o mundo

        /// <summary>A altura de nascença do lugar de um guardião: perguntada ao gerador uma vez só.</summary>
        int GroundOf(EntityManager em, int2 at)
        {
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            var of = (ctx.SeedOffset, ctx.Map.Style, ctx.Map.Size);
            if (!of.Equals(_groundOf)) { _ground.Clear(); _groundOf = of; }
            if (!_ground.TryGetValue(at, out int y)) _ground[at] = y = TerrainGenerator.Column(at.x, at.y, ctx).Surface;
            return y;
        }

        void Guardians(EntityManager em, in WorldMap map, ref VoxelReader w, float dt, double now)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<ForestGuardian>(colony)) return;
            ForestMood mood = AncientForests.Mood(em);
            // Corpos que existem.
            var bodies = new Dictionary<int, Entity>();
            using (var q = em.CreateEntityQuery(typeof(ForestCreature)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    ForestCreature c = em.GetComponentData<ForestCreature>(e);
                    if (c.Kind == ForestCreatureKind.Guardian) bodies[c.Id] = e;
                }
            int n = em.GetBuffer<ForestGuardian>(colony).Length;
            for (int i = 0; i < n; i++)
            {
                ForestGuardian g = em.GetBuffer<ForestGuardian>(colony)[i];
                bodies.TryGetValue(g.Id, out Entity body);
                bool pactHere = g.Alive && g.Away && !g.Returning && now >= g.Arrives;
                if (!g.Alive || (g.Away && !pactHere))
                {
                    if (body != Entity.Null) em.DestroyEntity(body);
                    continue;
                }
                float3 home = pactHere ? g.AwayAt : g.Home;
                // Só onde o terreno está carregado (BASE-1).
                int3 probe = new int3((int)math.floor(home.x), (int)math.floor(home.y), (int)math.floor(home.z));
                if (home.y == 0f) probe.y = GroundOf(em, probe.xz) + 1;
                if (body == Entity.Null)
                {
                    if (!w.IsLoaded(probe) || !Nav.TryStandNear(ref w, probe.xz, probe.y, 8, out int3 feet)) continue;
                    if (!pactHere && home.y == 0f)
                    {
                        g.Home = VillagerBody.Centre(feet);
                        DynamicBuffer<ForestGuardian> guards = em.GetBuffer<ForestGuardian>(colony);
                        guards[i] = g;
                    }
                    body = em.CreateEntity(typeof(ForestCreature));
                    em.SetName(body, "Guardião");
                    float3 at = VillagerBody.Centre(feet);
                    em.SetComponentData(body, new ForestCreature
                    {
                        Kind = ForestCreatureKind.Guardian, Id = g.Id, Position = at, Goal = at, Health = g.Health,
                        Awake = pactHere, Pact = pactHere, Heading = (g.Id * 1.3f) % 6.28f,
                    });
                }
                else if (!pactHere && !w.IsLoaded((int3)math.floor(em.GetComponentData<ForestCreature>(body).Position)))
                {
                    // Saiu da área carregada: o corpo some, a vida fica guardada.
                    g.Health = em.GetComponentData<ForestCreature>(body).Health;
                    DynamicBuffer<ForestGuardian> guards = em.GetBuffer<ForestGuardian>(colony);
                    guards[i] = g;
                    em.DestroyEntity(body);
                    continue;
                }
                ForestCreature c = em.GetComponentData<ForestCreature>(body);
                TakeHits(em, ref w, ref c, dt, now);
                if (c.Health <= 0f)
                {
                    GuardianDied(em, body, c, i);
                    continue;
                }
                if (pactHere) Defend(em, ref w, ref c, home, dt, now);
                else Guard(em, map, ref w, ref c, mood, dt, now);
                em.SetComponentData(body, c);
            }
        }

        /// <summary>Lutadores (e o Druida em forma de bicho) a alcance acertam o guardião; ele lembra quem.</summary>
        void TakeHits(EntityManager em, ref VoxelReader w, ref ForestCreature c, float dt, double now)
        {
            c.Seen = false;
            foreach (var p in _people)
            {
                if (p.Down) continue;
                float d = math.distance(p.At, c.Position);
                if (d < 16f) c.Seen = true;
                bool druid = Druids.Fights(em, p.E);
                if (!Professions.Fights(p.Job) && !druid) continue;
                // Num guardião parado como árvore, só quem foi mandado bate (o lutador não ataca árvore).
                if (!c.Awake && c.HurtBy != p.E) continue;
                float reach = druid ? Combat.MeleeReach : Combat.Reach(p.Job);
                if (d > reach || !Combat.Sees(ref w, p.At, c.Position)) continue;
                if (!c.Awake && !c.Pact) continue;
                c.Health -= Combat.Hit(Druids.Attack(em, p.E, p.Job, p.Iron) * Pieces.GearFactor(em, p.E, weapon: true) + Combat.ArrowBonus(em, p.E) + Alchemy.AttackBonus(em, p.E, living: true), ForestRules.GuardianDefense) * dt;
                if (!c.Pact) { c.HurtBy = p.E; c.LastHurt = now; }
            }
        }

        void GuardianDied(EntityManager em, Entity body, in ForestCreature c, int index)
        {
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<ForestGuardian> guards = em.GetBuffer<ForestGuardian>(colony);
            ForestGuardian g = guards[index];
            g.Alive = false;
            g.Away = g.Returning = false;
            g.Health = 0f;
            guards[index] = g;
            int3 at = (int3)math.floor(c.Position);
            em.DestroyEntity(body);
            StockpileOps.Drop(em, Item.AncientLog, ForestRules.GuardianLogs, at);
            ForestState s = AncientForests.Of(em);
            if (s.NextGuardian <= 0) { s.NextGuardian = em.GetComponentData<WorldTime>(colony).Seconds + ForestRules.GuardianRegrowDays * WorldTime.DayLength; AncientForests.Set(em, s); }
            AncientForests.Change(em, ForestRules.KillGuardian, "um guardião foi morto");
            ColonyLog.Post(em, "O guardião caiu e deixou só as toras.", MessageKind.Danger, at);
        }

        /// <summary>
        /// O guardião na floresta: parado como árvore até se mexer. Ataca quem o ataca e quem derruba uma
        /// árvore ancestral a até 30 blocos; em Hostil, qualquer aldeão a até 30; em Arisca, vai até quem
        /// corta ou caça, derruba a ferramenta e o segue até a borda (sem ferir).
        /// </summary>
        void Guard(EntityManager em, in WorldMap map, ref VoxelReader w, ref ForestCreature c, ForestMood mood, float dt, double now)
        {
            int target = -1;
            bool disarm = false;
            float best = ForestRules.GuardianReach;
            // Quem o feriu, se ainda está perto.
            if (c.HurtBy != Entity.Null)
                for (int i = 0; i < _people.Count; i++)
                    if (_people[i].E == c.HurtBy && !_people[i].Down && math.distance(_people[i].At, c.Position) <= ForestRules.GuardianReach) { target = i; break; }
            if (target < 0)
                for (int i = 0; i < _people.Count; i++)
                {
                    var p = _people[i];
                    if (p.Down) continue;
                    float d = math.distance(p.At, c.Position);
                    if (d > best) continue;
                    bool felling = p.Task == TaskKind.Chop && w.IsLoaded(p.Target) && w.Block(p.Target) == BlockIds.AncientWood;
                    if (felling || (mood == ForestMood.Hostile && p.Inside)) { target = i; best = d; disarm = false; continue; }
                    if (mood == ForestMood.Wary && p.Inside && (p.Task == TaskKind.Chop || p.Task == TaskKind.Hunt)
                        && !em.HasComponent<LostInForest>(p.E) && !em.HasComponent<Disarmed>(p.E))
                    {
                        target = i; best = d; disarm = true;
                    }
                }
            // Seguindo até a borda quem perdeu a ferramenta.
            if (target < 0 && c.Escorting && c.Target != Entity.Null && em.Exists(c.Target) && em.HasComponent<LostInForest>(c.Target))
            {
                float3 at = em.GetComponentData<VillagerBody>(c.Target).Position;
                c.Awake = true;
                c.Goal = math.distance(at, c.Position) > 4f ? RouteGoal(ref w, c, at, now) : c.Position;
                Step(map, ref w, ref c, ForestRules.GuardianSpeed, dt, stopAt: 3f, keepInForest: true);
                return;
            }
            c.Escorting = false;
            if (target < 0)
            {
                // Ninguém: volta para casa e fica parado como árvore.
                ForestGuardian g = default;
                foreach (ForestGuardian x in em.GetBuffer<ForestGuardian>(Colony.Ensure(em))) if (x.Id == c.Id) g = x;
                float3 home = g.Home.y == 0f ? c.Position : g.Home;
                if (math.distance(home.xz, c.Position.xz) < 0.8f) { c.Awake = false; c.Moving = false; c.Target = Entity.Null; c.HurtBy = Entity.Null; return; }
                c.Goal = RouteGoal(ref w, c, home, now);
                Step(map, ref w, ref c, ForestRules.GuardianSpeed, dt, stopAt: 0.2f, keepInForest: true);
                return;
            }
            var t = _people[target];
            c.Awake = true;
            c.Target = t.E;
            c.Disarming = disarm;
            bool close = math.distance(t.At, c.Position) <= 2.5f;
            c.Goal = close ? t.At : RouteGoal(ref w, c, t.At, now);
            Step(map, ref w, ref c, ForestRules.GuardianSpeed, dt, stopAt: close ? 1.1f : 0.2f, keepInForest: true);
            if (math.distance(t.At, c.Position) > Combat.MeleeReach) return;
            if (disarm)
            {
                // Derruba a ferramenta: 5 s sem agir, larga a tarefa, e é levado até a borda.
                var d = new Disarmed { Until = now + ForestRules.DisarmSeconds };
                if (em.HasComponent<Disarmed>(t.E)) em.SetComponentData(t.E, d); else em.AddComponentData(t.E, d);
                Lose(em, map, t.E, t.At, escorted: true);
                c.Escorting = true;
                c.Disarming = false;
                ColonyLog.Post(em, $"Um guardião derrubou a ferramenta de {em.GetComponentData<Villager>(t.E).Name} e o leva para fora da floresta.", MessageKind.Danger, (int3)math.floor(t.At), t.E);
                return;
            }
            if (now < c.NextHit) return;
            c.NextHit = now + ForestRules.GuardianHitEvery;
            Hurt(em, t.E, c.Position, now);
        }

        /// <summary>O guardião do pacto na vila: o orc mais perto a até 40 blocos do estandarte; bate nele.</summary>
        void Defend(EntityManager em, ref VoxelReader w, ref ForestCreature c, float3 post, float dt, double now)
        {
            c.Awake = true;
            c.Pact = true;
            using var q = em.CreateEntityQuery(typeof(Raider));
            using var all = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestD = 40f;
            foreach (Entity r in all)
            {
                if (!Foe(em, r)) continue;
                Raider raider = em.GetComponentData<Raider>(r);
                if (raider.Health <= 0f) continue;
                float d = math.distance(raider.Position, c.Position);
                if (d < bestD) { bestD = d; best = r; }
            }
            if (best == Entity.Null)
            {
                c.Goal = post;
                StepFree(ref w, ref c, ForestRules.GuardianSpeed, dt, 1.5f);
                return;
            }
            Raider foe = em.GetComponentData<Raider>(best);
            bool close = bestD <= 2.5f;
            c.Goal = close ? foe.Position : RouteGoal(ref w, c, foe.Position, now);
            StepFree(ref w, ref c, ForestRules.GuardianSpeed, dt, close ? 1.1f : 0.2f);
            if (math.distance(foe.Position, c.Position) > Combat.MeleeReach) return;
            foe.Health -= Combat.Hit(ForestRules.GuardianAttack, Combat.RaiderDefense(foe.Kind)) * dt;
            em.SetComponentData(best, foe);
            c.Health -= Combat.Hit(Combat.RaiderAttack(foe.Kind), ForestRules.GuardianDefense) * dt * 0.5f;
        }

        static void Hurt(EntityManager em, Entity v, float3 from, double now)
        {
            if (em.HasComponent<KnockedOut>(v)) return;
            Villager villager = em.GetComponentData<Villager>(v);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            Defense.WarnVictim(em, v, from, "um guardião da floresta", now);
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            float defense = Druids.DefenseOf(em, v, villager.Profession, gear) * Pieces.GearFactor(em, v, weapon: false) + Alchemy.DefenseBonus(em, v);
            n.Health = math.max(0.1f, n.Health - Combat.WoundRate(ForestRules.GuardianAttack, defense, villager.Stats.MaxHealth) / Druids.HealthFactor(em, v)
                * ForestRules.GuardianHitWeight * Defense.Exposure(em, v, now));
            em.SetComponentData(v, n);
            if (n.Health <= 0.1f) Defense.KnockDown(em, v, now);
        }

        float3 RouteGoal(ref VoxelReader w, in ForestCreature c, float3 goal, double now)
        {
            if (!_routes.TryGetValue(c.Id, out var route) || now >= route.Until)
            {
                var steps = route.Steps ?? new List<int3>();
                _goals.Clear();
                int3 to = (int3)math.floor(goal + new float3(0f, 0.01f, 0f));
                if (!Nav.TryStandNear(ref w, to.xz, to.y, 2, out int3 stand)) stand = to;
                _goals.Add(stand);
                int3 from = (int3)math.floor(c.Position + new float3(0f, 0.01f, 0f));
                if (!Nav.FindPath(ref w, from, _goals, steps, 4000)) steps.Clear();
                route = (now + 2.0, steps);
                _routes[c.Id] = route;
            }
            List<int3> path = route.Steps;
            while (path.Count > 0 && math.distancesq(VillagerBody.Centre(path[0]).xz, c.Position.xz) < 0.3f) path.RemoveAt(0);
            return path.Count > 0 ? VillagerBody.Centre(path[0]) : goal;
        }

        /// <summary>Um passo, lento e sem subir degrau de 2; na floresta, não sai dela.</summary>
        static void Step(in WorldMap map, ref VoxelReader w, ref ForestCreature c, float speed, float dt, float stopAt, bool keepInForest)
        {
            c.Moving = false;
            float3 delta = c.Goal - c.Position;
            delta.y = 0f;
            float distance = math.length(delta);
            if (distance < stopAt) return;
            float3 dir = delta / distance;
            float step = math.min(distance, speed * dt);
            float3 next = c.Position + dir * step;
            int y = (int)math.floor(c.Position.y + 0.01f);
            if (!Nav.TryStandNear(ref w, (int2)math.floor(next.xz), y, 1, out int3 ground) || math.abs(ground.y - y) > 1) return;
            if (keepInForest && !map.Forest.Contains(next.xz)) return;
            next.y = ground.y;
            c.Position = next;
            c.Moving = true;
            c.Stride += step * 2.4f;
            c.Heading = math.atan2(dir.x, dir.z);
        }

        static void StepFree(ref VoxelReader w, ref ForestCreature c, float speed, float dt, float stopAt)
        {
            var none = default(WorldMap);
            Step(none, ref w, ref c, speed, dt, stopAt, keepInForest: false);
        }
    }
}
