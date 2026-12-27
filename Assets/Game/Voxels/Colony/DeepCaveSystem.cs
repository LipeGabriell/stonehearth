using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os salões profundos como números (H4-1): o estado de cada um, achado, ninho,
    /// rastejantes, ruína e sentinela, valendo com ou sem o terreno carregado.</summary>
    public static class DeepHalls
    {
        public static WorldMap Map(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            return q.IsEmpty ? default : q.GetSingleton<WorldMapData>().Map;
        }

        public static bool Any(in WorldMap map) => map.DeepHalls.IsCreated && map.DeepHalls.Length > 0;

        /// <summary>O estado de todos os salões do mundo, criado na primeira vez.</summary>
        public static DynamicBuffer<DeepHallState> Of(EntityManager em, double now)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<DeepHallState>(colony)) return em.GetBuffer<DeepHallState>(colony);
            WorldMap map = Map(em);
            var states = new List<DeepHallState>();
            if (Any(map))
                for (int i = 0; i < map.DeepHalls.Length; i++)
                {
                    DeepHall h = map.DeepHalls[i];
                    uint roll = math.hash(new int2(i, 0x4E455354));
                    states.Add(new DeepHallState
                    {
                        Hall = i,
                        Nest = h.HasNest,
                        Crawlers = h.HasNest ? CaveRules.CrawlersMin + (int)(roll % (uint)(CaveRules.CrawlersMax - CaveRules.CrawlersMin + 1)) : 0,
                        NextRefill = now + CaveRules.NestRefillDays * WorldTime.DayLength,
                        Sentinel = SentinelState.Dormant,
                        SentinelHealth = CaveRules.SentinelHealth,
                        EmptySince = -1,
                    });
                }
            DynamicBuffer<DeepHallState> buffer = em.AddBuffer<DeepHallState>(colony);
            foreach (DeepHallState s in states) buffer.Add(s);
            return buffer;
        }

        public static bool Find(EntityManager em, int hall, out DeepHallState state)
        {
            state = default;
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<DeepHallState>(colony)) return false;
            foreach (DeepHallState s in em.GetBuffer<DeepHallState>(colony))
                if (s.Hall == hall) { state = s; return true; }
            return false;
        }

        public static void Set(EntityManager em, in DeepHallState state)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<DeepHallState>(colony)) return;
            DynamicBuffer<DeepHallState> all = em.GetBuffer<DeepHallState>(colony);
            for (int i = 0; i < all.Length; i++)
                if (all[i].Hall == state.Hall) { all[i] = state; return; }
        }

        /// <summary>Em que salão profundo estão estes pés (-1: nenhum): a coluna dentro dele e a altura
        /// entre o chão e a cúpula.</summary>
        public static int At(in WorldMap map, float3 at)
        {
            if (!Any(map)) return -1;
            var ctx = new TerrainContext { Map = map };
            int idx = DeepKarst.HallAt((int2)math.floor(at.xz), ctx, out DeepHall h);
            if (idx < 0) return -1;
            if (at.y < h.Floor - 2 || at.y > h.Floor + h.Height + 2) return -1;
            if (!DeepKarst.HallSpan(math.floor(at.xz) + 0.5f, h, out _, out _, out _) && !(h.HasRuin && DeepKarst.InRuinPad(math.floor(at.xz) + 0.5f, h)))
                return -1;
            return idx;
        }

        /// <summary>A tábua do mapa: os salões profundos e as ruínas da região da vila e das 8 vizinhas
        /// passam a ser conhecidos.</summary>
        public static void RevealAround(EntityManager em)
        {
            using var bq = em.CreateEntityQuery(typeof(ColonyBanner));
            if (bq.IsEmpty) return;
            int2 home = Regions.Of(bq.GetSingleton<ColonyBanner>().Cell.xz);
            WorldMap map = Map(em);
            if (!Any(map)) return;
            DynamicBuffer<DeepHallState> all = Of(em, 0);
            for (int i = 0; i < all.Length; i++)
            {
                DeepHallState s = all[i];
                DeepHall h = map.DeepHalls[s.Hall];
                int2 r = Regions.Of((int2)math.floor(h.Centre));
                if (math.any(math.abs(r - home) > 1)) continue;
                s.Found = true;
                s.RuinFound |= h.HasRuin;
                all[i] = s;
            }
        }

        public static int Count(EntityManager em, System.Func<DeepHallState, bool> which)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<DeepHallState>(colony)) return 0;
            int n = 0;
            foreach (DeepHallState s in em.GetBuffer<DeepHallState>(colony)) if (which(s)) n++;
            return n;
        }
    }

    /// <summary>O pedestal com uma relíquia exposta (a aparência, de cinco).</summary>
    public struct RelicShown : IComponentData
    {
        public byte Look;
    }

    /// <summary>
    /// H4-1 no jogo: a luz (fontes e velas), o escuro de quem está na caverna, os salões profundos
    /// (achados, ninho, ruína aberta, tábuas que chegam ao estoque) e as criaturas do fundo, com corpo
    /// só onde o salão está carregado (BASE-1).
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class DeepCaveSystem : SystemBase
    {
        public DeepLight Light { get; private set; } = new DeepLight();
        ulong _seed;
        bool _started;
        double _nextSecond = double.MinValue, _lastNow = double.NaN;
        /// <summary>Quem está presente neste quadro: onde, ofício, salão profundo (-1), caído, e se está
        /// no claro (olhado uma vez por quadro).</summary>
        readonly List<(Entity E, float3 At, int3 Feet, Profession Job, bool Iron, int Hall, bool Down, bool Lit)> _people = new List<(Entity, float3, int3, Profession, bool, int, bool, bool)>();
        double _nextLook;
        Random _random = new Random(0x4445u);

        protected override void OnCreate()
        {
            // Só com o mundo de voxels de pé (no menu ele ainda não existe).
            RequireForUpdate<VoxelWorldState>();
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<WorldMapData>();
            RequireForUpdate<BlockRegistry>();
            RequireForUpdate<ColonyClock>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            // Outro mundo no mesmo World (um save carregado por cima): a conta de luz recomeça.
            ulong seed = SystemAPI.GetSingleton<VoxelWorldConfig>().Seed;
            if (!_started || seed != _seed)
            {
                _started = true;
                _seed = seed;
                Light = new DeepLight();
                _nextSecond = double.MinValue;
                _lastNow = double.NaN;
            }
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            double days = double.IsNaN(_lastNow) ? 0 : math.max(0, now - _lastNow) / WorldTime.DayLength;
            _lastNow = now;
            VoxelReader w = VoxelReader.Create(em);
            Light.Refresh(em, ref w, now);
            WorldMap map = DeepHalls.Map(em);
            Snapshot(em, map, ref w);
            Candles(em, ref w, dt, (float)days, now);
            if (!DeepHalls.Any(map)) return;
            DeepHalls.Of(em, now);
            bool second = now >= _nextSecond;
            if (second)
            {
                _nextSecond = now + 1.0;
                KeepHalls(em, map, ref w, now);
                Tablets(em);
                Relics(em, now);
            }
            Creatures(em, map, ref w, dt, now);
        }

        void Snapshot(EntityManager em, in WorldMap map, ref VoxelReader w)
        {
            _people.Clear();
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Villager who = em.GetComponentData<Villager>(v);
                if (who.IsTrader || em.HasComponent<Away>(v) || em.HasComponent<Travelling>(v) || em.HasComponent<Captive>(v)) continue;
                VillagerBody body = em.GetComponentData<VillagerBody>(v);
                int hall = DeepHalls.At(map, body.Position);
                // Só quem está num salão profundo precisa da pergunta da luz para as criaturas.
                bool lit = hall < 0 || Light.IsLit(em, ref w, body.Feet);
                _people.Add((v, body.Position, body.Feet, who.Profession, who.IronSword, hall, em.HasComponent<KnockedOut>(v), lit));
            }
        }

        // ------------------------------------------------------------------ velas e escuro

        void Candles(EntityManager em, ref VoxelReader w, float dt, float days, double now)
        {
            bool second = now >= _nextSecond;
            foreach (var p in _people)
            {
                Entity v = p.E;
                bool cave = Light.InCave(em, ref w, p.Feet);
                if (em.HasComponent<Candle>(v))
                {
                    Candle c = em.GetComponentData<Candle>(v);
                    string name = em.GetComponentData<Villager>(v).Name.ToString();
                    if (now - c.LastMelee > CaveRules.MeleeForget) c.Melee = 0f;
                    bool blown = p.Down || c.Melee >= CaveRules.CandleMeleeSeconds;
                    c.Lit = cave && !blown;
                    if (c.Lit) c.Left -= days / CaveRules.CandleDays;
                    if (blown || c.Left <= 0f)
                    {
                        em.RemoveComponent<Candle>(v);
                        if (cave && !em.HasComponent<CandleWanted>(v)) em.AddComponentData(v, new CandleWanted { Out = !blown });
                        ColonyLog.Post(em, blown ? $"A vela de {name} apagou na luta." : $"A vela de {name} acabou.", MessageKind.Villager, p.Feet, v);
                        continue;
                    }
                    em.SetComponentData(v, c);
                }
                else if (cave && !em.HasComponent<CandleWanted>(v))
                    em.AddComponentData(v, new CandleWanted());
                if (second && em.HasBuffer<Thought>(v))
                    Thoughts.Set(em.GetBuffer<Thought>(v), ThoughtKind.InTheDark, cave && Light.InTheDark(em, ref w, v) && !Alchemy.SeesInDark(em, v));
            }
        }

        // ------------------------------------------------------------------ salões

        void KeepHalls(EntityManager em, in WorldMap map, ref VoxelReader w, double now)
        {
            DynamicBuffer<DeepHallState> all = DeepHalls.Of(em, now);
            int n = all.Length;
            // Corpos que existem, por salão.
            var crawlers = new Dictionary<int, int>();
            var sentinels = new Dictionary<int, Entity>();
            using (var q = em.CreateEntityQuery(typeof(DeepCreature)))
            using (var bodies = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in bodies)
                {
                    DeepCreature c = em.GetComponentData<DeepCreature>(e);
                    if (c.Kind == DeepCreatureKind.Sentinel) sentinels[c.Hall] = e;
                    else { crawlers.TryGetValue(c.Hall, out int k); crawlers[c.Hall] = k + 1; }
                }
            for (int i = 0; i < n; i++)
            {
                DeepHallState s = DeepHalls.Of(em, now)[i];
                DeepHall h = map.DeepHalls[s.Hall];
                int3 probe = h.HasNest ? h.Nest : new int3((int)h.Centre.x, h.Floor + 1, (int)h.Centre.y);
                bool loaded = w.IsLoaded(probe);
                bool someone = false;
                foreach (var p in _people) if (p.Hall == s.Hall && !p.Down) { someone = true; break; }

                // A fenda: alguém chegou à boca dela, lá em cima.
                if (!s.FissureFound && Mouth(map, s.Hall, out float3 mouth))
                    foreach (var p in _people)
                        if (math.distance(p.At, mouth) < 8f)
                        {
                            s.FissureFound = true;
                            ColonyLog.Post(em, "Acharam uma fenda que desce para o fundo da caverna.", MessageKind.Work, (int3)math.floor(mouth));
                            break;
                        }
                // Achado: alguém pisou no salão; a ruína, alguém chegou perto dela.
                if (someone && !s.Found)
                {
                    s.Found = true;
                    ColonyLog.Post(em, "Salão profundo descoberto.", MessageKind.Work, probe);
                }
                if (h.HasRuin && !s.RuinFound)
                    foreach (var p in _people)
                        if (p.Hall == s.Hall && math.distance(p.At.xz, (float2)h.RuinCorner + DeepRules.RuinSide * 0.5f) < 16f)
                        {
                            s.RuinFound = true;
                            ColonyLog.Post(em, "Acharam uma ruína selada no fundo do salão.", MessageKind.Work, h.RuinDoor);
                            break;
                        }

                if (loaded)
                {
                    // O ninho: destruído a picareta, acaba a reposição; submerso, para de repor.
                    if (s.Nest && h.HasNest)
                    {
                        bool standing = false;
                        for (int dz = 0; dz <= 1; dz++)
                        for (int dx = 0; dx <= 1; dx++)
                            standing |= w.Block(h.Nest + new int3(dx, 0, dz)) == BlockIds.Nest;
                        if (!standing)
                        {
                            s.Nest = false;
                            ColonyLog.Post(em, "O ninho dos rastejantes foi destruído.", MessageKind.Goal, h.Nest);
                        }
                    }
                    // A porta: aberta (os dois blocos fora), não volta.
                    if (h.HasRuin && !s.RuinOpen && w.Block(h.RuinDoor) != BlockIds.RuinDoor && w.Block(h.RuinDoor + new int3(0, 1, 0)) != BlockIds.RuinDoor)
                        OpenRuin(em, ref s, h);
                }
                bool submerged = h.HasNest && loaded && w.Water(h.Nest) > 0;
                if (s.Nest && !submerged && s.Crawlers < CaveRules.CrawlersMax && now >= s.NextRefill)
                {
                    s.Crawlers++;
                    s.NextRefill = now + CaveRules.NestRefillDays * WorldTime.DayLength;
                }
                else if (!s.Nest || submerged || s.Crawlers >= CaveRules.CrawlersMax)
                    s.NextRefill = math.max(s.NextRefill, now + CaveRules.NestRefillDays * WorldTime.DayLength);

                // A sentinela: acorda com a porta aberta e gente no salão; vazio por um dia, dorme de novo.
                if (h.HasRuin && s.Sentinel != SentinelState.Dead)
                {
                    if (someone) s.EmptySince = -1;
                    if (s.Sentinel == SentinelState.Awake && !someone)
                    {
                        if (s.EmptySince < 0) s.EmptySince = now;
                        else if (now - s.EmptySince >= CaveRules.SentinelSleepDays * WorldTime.DayLength)
                        {
                            s.Sentinel = SentinelState.Dormant;
                            s.SentinelHealth = CaveRules.SentinelHealth;
                            s.EmptySince = -1;
                            if (sentinels.TryGetValue(s.Hall, out Entity body)) { em.DestroyEntity(body); sentinels.Remove(s.Hall); }
                        }
                    }
                    else if (s.Sentinel == SentinelState.Dormant && s.RuinOpen && someone)
                        s.Sentinel = SentinelState.Awake;
                }

                // Corpos: só no salão carregado; fora dele, só os números.
                crawlers.TryGetValue(s.Hall, out int have);
                if (loaded)
                {
                    if (have < s.Crawlers) SpawnCrawlers(em, ref w, h, s.Hall, s.Crawlers - have);
                    else if (have > s.Crawlers) Thin(em, s.Hall, have - s.Crawlers);
                    if (h.HasRuin && s.Sentinel != SentinelState.Dead && !sentinels.ContainsKey(s.Hall))
                        SpawnSentinel(em, h, s);
                }
                else
                {
                    if (have > 0 || sentinels.ContainsKey(s.Hall)) Unload(em, s.Hall, ref s);
                }
                DynamicBuffer<DeepHallState> after = DeepHalls.Of(em, now);
                after[i] = s;
            }
        }

        /// <summary>A boca de cima da fenda de um salão (o ponto mais alto dela).</summary>
        public static bool Mouth(in WorldMap map, int hall, out float3 at)
        {
            at = default;
            int best = int.MinValue;
            foreach (DeepTunnel t in map.DeepTunnels)
            {
                if (!t.Fissure || t.HallB != hall || t.HallA >= 0 || t.FloorA <= best) continue;
                best = t.FloorA;
                at = new float3(t.A.x, t.FloorA + 1, t.A.y);
            }
            return best != int.MinValue;
        }

        void OpenRuin(EntityManager em, ref DeepHallState s, in DeepHall h)
        {
            s.RuinOpen = true;
            if (s.Sentinel == SentinelState.Dormant) s.Sentinel = SentinelState.Awake;
            int3 chest = h.RuinChest;
            int3 front = chest + (h.RuinSentinel - chest) / 2;
            StockpileOps.Drop(em, Item.Relic, 1, front, FlowCause.Found);
            DeepFinds finds = DeepKnowledge.Of(em);
            string tablet = "";
            if (finds.TabletsOut < CaveRules.Tablets)
            {
                finds.TabletsOut++;
                DeepKnowledge.Set(em, finds);
                StockpileOps.Drop(em, Item.Tablet, 1, front, FlowCause.Found);
                tablet = " e uma tábua escrita";
            }
            ColonyLog.Post(em, $"A porta da ruína cedeu, e algo guarda este lugar. A arca tem uma relíquia{tablet}.", MessageKind.Danger, h.RuinDoor);
        }

        void SpawnCrawlers(EntityManager em, ref VoxelReader w, in DeepHall h, int hall, int count)
        {
            int3 at = h.HasNest ? h.Nest : new int3((int)h.Centre.x, h.Floor + 1, (int)h.Centre.y);
            for (int k = 0; k < count; k++)
            {
                int2 off = _random.NextInt2(new int2(-3), new int2(4));
                if (!Nav.TryStandNear(ref w, at.xz + off, at.y, 4, out int3 feet) && !Nav.TryStandNear(ref w, at.xz, at.y, 6, out feet)) return;
                Entity e = em.CreateEntity(typeof(DeepCreature));
                em.SetName(e, "Rastejante");
                float3 pos = VillagerBody.Centre(feet);
                em.SetComponentData(e, new DeepCreature
                {
                    Kind = DeepCreatureKind.Crawler, Hall = hall, Position = pos, Goal = pos,
                    Health = CaveRules.CrawlerHealth, MaxHealth = CaveRules.CrawlerHealth,
                    Heading = _random.NextFloat(0f, 6.283f),
                });
            }
        }

        static void Thin(EntityManager em, int hall, int extra)
        {
            using var q = em.CreateEntityQuery(typeof(DeepCreature));
            using var bodies = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in bodies)
            {
                if (extra <= 0) return;
                DeepCreature c = em.GetComponentData<DeepCreature>(e);
                if (c.Hall != hall || c.Kind != DeepCreatureKind.Crawler) continue;
                em.DestroyEntity(e);
                extra--;
            }
        }

        void SpawnSentinel(EntityManager em, in DeepHall h, in DeepHallState s)
        {
            Entity e = em.CreateEntity(typeof(DeepCreature));
            em.SetName(e, "Sentinela de pedra");
            float3 pos = VillagerBody.Centre(h.RuinSentinel);
            em.SetComponentData(e, new DeepCreature
            {
                Kind = DeepCreatureKind.Sentinel, Hall = s.Hall, Position = pos, Goal = pos,
                Health = s.SentinelHealth, MaxHealth = CaveRules.SentinelHealth,
                Heading = (h.RuinDoorSide switch { 0 => -0.5f, 1 => 0.5f, 2 => 1f, _ => 0f }) * math.PI,
            });
        }

        /// <summary>O salão saiu da área carregada: os corpos somem, a vida da sentinela fica guardada.</summary>
        void Unload(EntityManager em, int hall, ref DeepHallState s)
        {
            using var q = em.CreateEntityQuery(typeof(DeepCreature));
            using var bodies = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in bodies)
            {
                DeepCreature c = em.GetComponentData<DeepCreature>(e);
                if (c.Hall != hall) continue;
                if (c.Kind == DeepCreatureKind.Sentinel) s.SentinelHealth = c.Health;
                em.DestroyEntity(e);
            }
        }

        // ------------------------------------------------------------------ tábuas e relíquias

        /// <summary>Tábuas que chegaram ao estoque: saem dele e liberam o conhecimento, uma a uma.</summary>
        void Tablets(EntityManager em)
        {
            int found = 0;
            using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in piles)
                    found += StockpileOps.Withdraw(em.GetBuffer<StockpileSlot>(p), Item.Tablet, 99);
            if (found == 0)
            {
                // Sem pilhas (mundo de teste): o estoque é só a conta.
                ColonyStock stock = Colony.Stock(em);
                found = stock.Get(Item.Tablet);
                if (found > 0) { stock.Set(Item.Tablet, 0); Colony.SetStock(em, stock); }
            }
            for (int i = 0; i < found; i++) DeepKnowledge.Deliver(em);
        }

        /// <summary>"Viu uma relíquia": quem passa perto de uma exposta, uma vez por dia.</summary>
        void Relics(EntityManager em, double now)
        {
            using var q = em.CreateEntityQuery(typeof(RelicShown), typeof(MechanicalPart));
            if (q.IsEmpty) return;
            using var parts = q.ToComponentDataArray<MechanicalPart>(Allocator.Temp);
            foreach (var p in _people)
            {
                if (!em.HasBuffer<Thought>(p.E)) continue;
                foreach (MechanicalPart part in parts)
                {
                    if (math.distance(p.At, (float3)part.Anchor + 0.5f) > CaveRules.RelicSeen) continue;
                    DynamicBuffer<Thought> thoughts = em.GetBuffer<Thought>(p.E);
                    if (!Thoughts.Has(thoughts, ThoughtKind.SawARelic)) Thoughts.Add(thoughts, ThoughtKind.SawARelic, now);
                    break;
                }
            }
        }

        public static int RelicsShown(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(RelicShown), typeof(MechanicalPart));
            return q.CalculateEntityCount();
        }

        // ------------------------------------------------------------------ criaturas

        void Creatures(EntityManager em, in WorldMap map, ref VoxelReader w, float dt, double now)
        {
            using var q = em.CreateEntityQuery(typeof(DeepCreature));
            if (q.IsEmpty) return;
            using var bodies = q.ToEntityArray(Allocator.Temp);
            DeepFinds finds = DeepKnowledge.Of(em);
            // Quem vê quem: quatro vezes por segundo basta (para o desenho e o primeiro aviso).
            _crawled.Clear();
            bool look = now >= _nextLook;
            if (look) _nextLook = now + 0.25;
            foreach (Entity e in bodies)
            {
                DeepCreature c = em.GetComponentData<DeepCreature>(e);
                if (!DeepHalls.Find(em, c.Hall, out DeepHallState s)) { em.DestroyEntity(e); continue; }
                DeepHall h = map.DeepHalls[c.Hall];
                bool sentinel = c.Kind == DeepCreatureKind.Sentinel;
                bool awake = !sentinel || s.Sentinel == SentinelState.Awake;

                // Quem a vê, e quem a acerta (de perto ou, com arco e funda, do claro).
                if (look) c.Seen = false;
                float3 shooter = default;
                bool shot = false;
                foreach (var p in _people)
                {
                    float d = math.distance(p.At, c.Position);
                    float sight = p.Lit || Alchemy.SeesInDark(em, p.E) ? 12f : CaveRules.DarkSight; // H4-2: o elixir de visão
                    // Quem caiu ainda vê o que está em cima dele: sem isto, com todos no chão, o bicho sumia da tela.
                    if (look && !c.Seen && d <= sight && Combat.Sees(ref w, p.At, c.Position)) c.Seen = true;
                    if (p.Down || !awake) continue;
                    float reach = p.Job == Profession.Trapper ? Combat.BowReach : Professions.Fights(p.Job) ? Combat.Reach(p.Job) : 0f;
                    if (reach <= 0f || d > reach || !Combat.Sees(ref w, p.At, c.Position)) continue;
                    float attack = (p.Job == Profession.Trapper ? 1.5f : Combat.Armed(em, p.E, p.Job, p.Iron)) * Pieces.GearFactor(em, p.E, weapon: true) + Combat.ArrowBonus(em, p.E) + Alchemy.AttackBonus(em, p.E, living: !sentinel); // H4-2: o óleo não vale na pedra
                    c.Health -= Combat.Hit(attack, sentinel ? CaveRules.SentinelDefense : CaveRules.CrawlerDefense) * dt;
                    if (reach > Combat.MeleeReach + 0.5f) { shot = true; shooter = p.At; }
                }
                if (c.Seen && !sentinel && !finds.CrawlerSeen)
                {
                    finds.CrawlerSeen = true;
                    DeepKnowledge.Set(em, finds);
                    ColonyLog.Post(em, "Algo se move no escuro.", MessageKind.Danger, (int3)math.floor(c.Position));
                }
                if (c.Health <= 0f) { Die(em, e, c, ref s, h); continue; }

                if (sentinel) Sentinel(em, ref w, ref c, h, awake, dt, now);
                else
                {
                    Crawler(em, ref w, ref c, h, shot, shooter, dt, now);
                    Apart(ref w, ref c, dt);
                }
                em.SetComponentData(e, c);
            }
        }

        /// <summary>Onde os rastejantes que já andaram neste passo estão.</summary>
        readonly List<float3> _crawled = new List<float3>();

        /// <summary>Dois rastejantes no mesmo lugar (os três em volta da mesma presa ficavam um dentro do outro):
        /// o segundo se afasta, andando, para onde há chão.</summary>
        void Apart(ref VoxelReader w, ref DeepCreature c, float dt)
        {
            const float room = 1.1f, speed = 1.6f;
            for (int k = 0; k < _crawled.Count; k++)
            {
                float3 d = c.Position - _crawled[k];
                if (math.abs(d.y) > 1.5f || math.lengthsq(d.xz) >= room * room) continue;
                float at = math.lengthsq(d.xz) > 1e-4f ? math.atan2(d.z, d.x) : (_crawled.Count * 2.4f);
                // Para longe do outro; com parede ali, vai abrindo o ângulo para um lado e para o outro.
                for (int turn = 0; turn < 8; turn++)
                {
                    float a = at + (turn + 1) / 2 * ((turn & 1) == 1 ? 0.8f : -0.8f);
                    float3 to = c.Position + new float3(math.cos(a), 0f, math.sin(a)) * speed * dt;
                    int3 cell = (int3)math.floor(to + new float3(0f, 0.01f, 0f));
                    if (w.IsSolid(cell) || !w.IsSolid(cell - new int3(0, 1, 0))) continue;
                    c.Position = to;
                    break;
                }
                break;
            }
            _crawled.Add(c.Position);
        }

        void Die(EntityManager em, Entity e, in DeepCreature c, ref DeepHallState s, in DeepHall h)
        {
            int3 at = (int3)math.floor(c.Position);
            if (c.Kind == DeepCreatureKind.Sentinel)
            {
                s.Sentinel = SentinelState.Dead;
                s.SentinelHealth = 0f;
                StockpileOps.Drop(em, Item.StoneBrick, CaveRules.SentinelBricks, at);
                StockpileOps.Drop(em, Item.StoneHeart, 1, at);
                ColonyLog.Post(em, "A sentinela de pedra desabou e deixou um coração de pedra.", MessageKind.Goal, at);
            }
            else
            {
                s.Crawlers = math.max(0, s.Crawlers - 1);
                s.Killed++;
                if (s.Killed % 2 == 1) StockpileOps.Drop(em, Item.CrawlerGland, 1, at);
            }
            DeepHalls.Set(em, s);
            em.DestroyEntity(e);
        }

        /// <summary>Está dentro do salão (coluna no vão dele, ou na sala da ruína), fora da água.</summary>
        static bool Inside(ref VoxelReader w, in DeepHall h, int3 feet)
        {
            float2 c = (float2)feet.xz + 0.5f;
            bool span = DeepKarst.HallSpan(c, h, out _, out _, out _) || (h.HasRuin && DeepKarst.InRuinPad(c, h));
            return span && feet.y >= h.Floor - 2 && feet.y <= h.Floor + h.Height && w.Water(feet) == 0;
        }

        /// <summary>O rastejante: persegue quem está no escuro, nunca pisa no claro (fica a 2 da borda),
        /// recua quando a luz o alcança ou quando é ferido de longe, e não sai do salão.</summary>
        void Crawler(EntityManager em, ref VoxelReader w, ref DeepCreature c, in DeepHall h, bool shot, float3 shooter, float dt, double now)
        {
            int3 feet = (int3)math.floor(c.Position + new float3(0f, 0.01f, 0f));
            bool lit = Light.IsLit(em, ref w, feet);
            // O alvo: o aldeão no escuro mais perto, até 14, no mesmo salão.
            int target = -1;
            float best = CaveRules.CrawlerReach;
            for (int i = 0; i < _people.Count; i++)
            {
                var p = _people[i];
                if (p.Hall != c.Hall || p.Down) continue;
                float d = math.distance(p.At, c.Position);
                if (d >= best || p.Lit) continue;
                best = d;
                target = i;
            }
            if (shot) c.FleeUntil = now + 3.0;
            c.Fleeing = lit || now < c.FleeUntil;
            c.Chasing = !c.Fleeing && target >= 0;
            float speed = CaveRules.CrawlerSpeed;
            if (c.Fleeing)
            {
                // Para longe de quem atira, ou da luz: o passo vizinho escuro que mais afasta.
                float3 from = shot ? shooter : NearestLight(em, ref w, c.Position);
                c.Goal = Away(em, ref w, c, h, from);
            }
            else if (c.Chasing) c.Goal = _people[target].At;
            else
            {
                speed = 1.4f;
                if (now >= c.NextWander || math.distancesq(c.Goal.xz, c.Position.xz) < 0.3f)
                {
                    c.NextWander = now + _random.NextFloat(4f, 9f);
                    float3 home = h.HasNest ? VillagerBody.Centre(h.Nest) : c.Position;
                    float ang = _random.NextFloat(0f, 6.283f);
                    c.Goal = home + new float3(math.cos(ang), 0f, math.sin(ang)) * _random.NextFloat(2f, 8f);
                }
            }
            Step(em, ref w, ref c, h, speed, dt, maxClimb: CharacterScale.MaxClimb, avoidLight: !c.Fleeing, stopAt: c.Chasing ? 1.1f : 0.6f);

            // A mordida: no escuro, de perto.
            if (c.Chasing && target >= 0)
            {
                var p = _people[target];
                if (math.distance(p.At, c.Position) <= Combat.MeleeReach)
                {
                    Melee(em, p.E, now, dt);
                    if (now >= c.NextBite)
                    {
                        c.NextBite = now + CaveRules.CrawlerBiteEvery;
                        Hurt(em, p.E, c.Position, "um rastejante", CaveRules.CrawlerAttack, CaveRules.CrawlerBiteWeight, now);
                    }
                }
            }
        }

        /// <summary>A sentinela: dormente junto à arca; acordada, vai atrás de quem estiver no salão,
        /// devagar, sem subir degrau de 2, e não sai dele.</summary>
        /// <summary>O caminho da sentinela até quem ela persegue (refeito a cada 2 s): ela sai da sala
        /// pela porta em vez de empurrar a parede. Não salvo.</summary>
        readonly Dictionary<int, (double Until, List<int3> Steps)> _routes = new Dictionary<int, (double, List<int3>)>();
        readonly List<int3> _goals = new List<int3>(1);
        const double RouteSeconds = 2.0;
        const int RouteExpansions = 4000;

        float3 RouteGoal(ref VoxelReader w, in DeepCreature c, float3 goal, double now)
        {
            if (!_routes.TryGetValue(c.Hall, out var route) || now >= route.Until)
            {
                var steps = route.Steps ?? new List<int3>();
                _goals.Clear();
                int3 to = (int3)math.floor(goal + new float3(0f, 0.01f, 0f));
                if (!Nav.TryStandNear(ref w, to.xz, to.y, 2, out int3 stand)) stand = to;
                _goals.Add(stand);
                int3 from = (int3)math.floor(c.Position + new float3(0f, 0.01f, 0f));
                if (!Nav.FindPath(ref w, from, _goals, steps, RouteExpansions)) steps.Clear();
                route = (now + RouteSeconds, steps);
                _routes[c.Hall] = route;
            }
            // O primeiro passo do caminho que ainda não foi alcançado.
            List<int3> path = route.Steps;
            while (path.Count > 0 && math.distancesq(VillagerBody.Centre(path[0]).xz, c.Position.xz) < 0.3f) path.RemoveAt(0);
            return path.Count > 0 ? VillagerBody.Centre(path[0]) : goal;
        }

        void Sentinel(EntityManager em, ref VoxelReader w, ref DeepCreature c, in DeepHall h, bool awake, float dt, double now)
        {
            float3 rest = VillagerBody.Centre(h.RuinSentinel);
            if (!awake)
            {
                c.Moving = false;
                c.Chasing = false;
                c.Position = rest;
                c.Health = math.min(c.MaxHealth, c.Health);
                return;
            }
            int target = -1;
            float best = float.MaxValue;
            for (int i = 0; i < _people.Count; i++)
            {
                var p = _people[i];
                if (p.Hall != c.Hall || p.Down) continue;
                float d = math.distance(p.At, c.Position);
                if (d < best) { best = d; target = i; }
            }
            c.Chasing = target >= 0;
            float3 want = c.Chasing ? _people[target].At : rest;
            bool close = math.distance(want, c.Position) <= 2.5f;
            c.Goal = close ? want : RouteGoal(ref w, c, want, now);
            Step(em, ref w, ref c, h, CaveRules.SentinelSpeed, dt, maxClimb: 1, avoidLight: false, stopAt: c.Chasing && close ? 1.1f : 0.2f);
            if (!c.Chasing) return;
            var t = _people[target];
            if (math.distance(t.At, c.Position) > Combat.MeleeReach) return;
            Melee(em, t.E, now, dt);
            if (now < c.NextBite) return;
            c.NextBite = now + CaveRules.SentinelBiteEvery;
            Hurt(em, t.E, c.Position, "a sentinela de pedra", CaveRules.SentinelAttack, CaveRules.SentinelBiteWeight, now);
        }

        /// <summary>O ponto de luz mais perto de onde está (vela de alguém ou fonte fixa).</summary>
        float3 NearestLight(EntityManager em, ref VoxelReader w, float3 at)
        {
            float best = float.MaxValue;
            float3 from = at + new float3(1f, 0f, 0f);
            foreach (var p in _people)
            {
                if (!em.HasComponent<Candle>(p.E) || !em.GetComponentData<Candle>(p.E).Lit) continue;
                float d = math.distancesq(p.At, at);
                if (d < best) { best = d; from = p.At; }
            }
            if (Light.NearestFixed(at, out float3 source) && math.distancesq(source, at) < best) from = source;
            return from;
        }

        /// <summary>Um alvo de fuga: das oito direções, a que dá chão dentro do salão, de preferência
        /// no escuro, e mais longe do perigo.</summary>
        float3 Away(EntityManager em, ref VoxelReader w, in DeepCreature c, in DeepHall h, float3 from)
        {
            float3 best = c.Position;
            float bestScore = float.MinValue;
            int y = (int)math.floor(c.Position.y + 0.01f);
            for (int k = 0; k < 8; k++)
            {
                float ang = k * math.PI / 4f;
                float3 dir = new float3(math.cos(ang), 0f, math.sin(ang));
                float3 probe = c.Position + dir * 2.5f;
                if (!Nav.TryStandNear(ref w, (int2)math.floor(probe.xz), y, CharacterScale.MaxClimb, out int3 ground) || !Inside(ref w, h, ground)) continue;
                float score = math.distance(probe.xz, from.xz) + (Light.IsLit(em, ref w, ground) ? 0f : 20f);
                if (score > bestScore) { bestScore = score; best = c.Position + dir * 4f; }
            }
            return best;
        }

        void Step(EntityManager em, ref VoxelReader w, ref DeepCreature c, in DeepHall h, float speed, float dt, int maxClimb, bool avoidLight, float stopAt = 0.6f)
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
            if (!Nav.TryStandNear(ref w, (int2)math.floor(next.xz), y, maxClimb, out int3 ground) || math.abs(ground.y - y) > maxClimb) { c.NextWander = 0; return; }
            if (!Inside(ref w, h, ground)) { c.NextWander = 0; return; }
            if (avoidLight)
            {
                // Nunca no claro, e fica a dois blocos da borda dele.
                int3 ahead = ground + new int3((int)math.round(dir.x * CaveRules.CrawlerEdge), 0, (int)math.round(dir.z * CaveRules.CrawlerEdge));
                bool aheadLit = Nav.TryStandNear(ref w, ahead.xz, ground.y, 2, out int3 aheadFeet) && Light.IsLit(em, ref w, aheadFeet);
                if (Light.IsLit(em, ref w, ground) || aheadLit)
                {
                    c.Chasing = false;
                    c.NextWander = 0;
                    return;
                }
            }
            next.y = ground.y;
            c.Position = next;
            c.Moving = true;
            c.Stride += step * 3.6f;
            c.Heading = math.atan2(dir.x, dir.z);
        }

        /// <summary>Luta corpo a corpo: a vela de quem luta apaga depois de 10 s seguidos.</summary>
        public static void Melee(EntityManager em, Entity v, double now, float dt)
        {
            if (!em.HasComponent<Candle>(v)) return;
            Candle c = em.GetComponentData<Candle>(v);
            if (now - c.LastMelee > CaveRules.MeleeForget) c.Melee = 0f;
            c.Melee += dt;
            c.LastMelee = now;
            em.SetComponentData(v, c);
        }

        static void Hurt(EntityManager em, Entity v, float3 from, string who, float attack, float weight, double now)
        {
            if (em.HasComponent<KnockedOut>(v)) return;
            Villager villager = em.GetComponentData<Villager>(v);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            Defense.WarnVictim(em, v, from, who, now);
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            float defense = Combat.Defense(villager.Profession, gear) * Pieces.GearFactor(em, v, weapon: false) + Alchemy.DefenseBonus(em, v);
            n.Health = math.max(0.1f, n.Health - Combat.WoundRate(attack, defense, villager.Stats.MaxHealth) * weight * Defense.Exposure(em, v, now));
            em.SetComponentData(v, n);
            if (n.Health <= 0.1f) Defense.KnockDown(em, v, now);
        }
    }
}
