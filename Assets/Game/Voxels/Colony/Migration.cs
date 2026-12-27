using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// O clã que migra (H4-7, evento 4), no colono: a identidade do grupo (Clan: nunca "a facção
    /// orc"), a borda de onde vem e o lugar no anel do meio aonde vai, quantos guerreiros saíram e
    /// quantos caíram, as duas carroças de suprimento, a velocidade (passo de carroça: chega em 2 a 4
    /// dias), o grupo em viagem (BASE-2) e o que aconteceu (chegou, disperso).
    /// </summary>
    public struct MigrationState : IComponentData
    {
        public int Clan;
        public int2 Edge, Destination;
        public int Start, Fallen, Carts;
        public float Days, Speed, Length;
        public double DepartAt;
        public Entity Group;
        public bool Departed, Arrived, Dispersed;
        /// <summary>Sem o sistema de viagem (testes): o clã anda como número pela rota.</summary>
        public bool Numbers;
        public double QuietSince;
        /// <summary>F-001: a rota a pé (degraus de 2) está pronta; até lá, a do mapa é a linha traçada.</summary>
        public bool Planned;
        /// <summary>F-001: quantos pares de borda e lugar já se provaram sem caminho.</summary>
        public int Tries;
        /// <summary>F-001: quem pede a rota em segundo plano, com os trechos já achados (ClanPlan); não salvo.</summary>
        public Entity Planner;
        /// <summary>O melhor lugar de onde o bando ainda não chega à vila a pé (quanto falta, 0: nenhum),
        /// para o último caso; e se é ele que está sendo usado.</summary>
        public int2 SpareEdge, SpareDestination;
        public float SpareGap;
        public bool LastResort;
        /// <summary>De lugar nenhum se chega a pé à vila (um planalto sem saída): vale o primeiro lugar com
        /// caminho desde a borda; de lá o bando abre caminho (RaidSystem.Besiege).</summary>
        public bool Isolated;
        /// <summary>Quantas tentativas ao todo: com a mancha contada, quase todas custam nada; isolada, cada uma é uma busca.</summary>
        public int MostTries => Isolated ? WorldEventRules.ClanIsolatedTries : WorldEventRules.ClanMostTries;
        /// <summary>A volta do lugar à vila sendo medida no terreno sem as obras (não salvo).</summary>
        public bool HomeNatural;
    }

    /// <summary>F-001: os trechos já achados da rota do clã (na entidade que a planeja).</summary>
    [InternalBufferCapacity(0)]
    public struct ClanPlan : IBufferElementData
    {
        public int3 Cell;
    }

    /// <summary>A rota prevista do clã, célula por célula (para a partida e para o mapa).</summary>
    [InternalBufferCapacity(0)]
    public struct ClanRoute : IBufferElementData
    {
        public int3 Cell;
    }

    /// <summary>
    /// O segundo acampamento (o do clã que chegou): com tudo de H1-1 que cabe sem mexer no
    /// acampamento único de hoje — Guerreiros, Suprimento e Alerta próprios, ataque à vila quando
    /// tem mais Alerta que o outro (nunca os dois juntos), ataques às vilas vizinhas ao alcance e os
    /// guardas no totem. Numa entidade própria, com a identidade do clã.
    /// </summary>
    public struct ClanCamp : IComponentData
    {
        public int Clan;
        public int2 Location;
        public int3 Center;
        public int Warriors;
        public float Supply, Alert;
        public double GrowAt, Founded;
        public bool Cleared;
        /// <summary>Alguém no totem (os guardas caídos): o trabalho somado e quando foi.</summary>
        public float TotemWork;
        public double TotemAt;
        /// <summary>O bando contra a vila: esperando a rota, fora.</summary>
        public bool BandPending, BandOut;
        public int LastDay;
    }

    /// <summary>A próxima vez que o acampamento do clã ataca uma vila vizinha (por vila).</summary>
    [InternalBufferCapacity(0)]
    public struct ClanTownRaid : IBufferElementData
    {
        public Entity Town;
        public double Next;
    }

    /// <summary>Uma vila ao alcance do acampamento do clã que propôs o pacto de defesa (a aliança com 0,5).</summary>
    [InternalBufferCapacity(0)]
    public struct ClanPact : IBufferElementData
    {
        public Entity Town;
    }

    /// <summary>A migração orc (H4-7, evento 4) e o segundo acampamento.</summary>
    public static class Migration
    {
        public static bool OfClan(EventOrcKind kind) => kind == EventOrcKind.Clan || kind == EventOrcKind.ClanGuard;

        public static MigrationState Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<MigrationState>(colony) ? em.GetComponentData<MigrationState>(colony) : default;
        }

        public static void Set(EntityManager em, in MigrationState s)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<MigrationState>(colony)) em.SetComponentData(colony, s);
            else em.AddComponentData(colony, s);
        }

        public static DynamicBuffer<ClanRoute> Route(EntityManager em) => WorldEvents.Buffer<ClanRoute>(em);

        // ------------------------------------------------------------------ o segundo acampamento

        public static bool ClanCamp(EntityManager em, out ClanCamp camp)
        {
            camp = default;
            Entity e = ClanCampEntity(em);
            if (e == Entity.Null) return false;
            camp = em.GetComponentData<ClanCamp>(e);
            return !camp.Cleared;
        }

        public static Entity ClanCampEntity(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(ClanCamp));
            if (q.IsEmpty) return Entity.Null;
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (!em.GetComponentData<ClanCamp>(e).Cleared) return e;
            return all[0];
        }

        public static bool ClanCampStands(EntityManager em) => ClanCamp(em, out _);

        /// <summary>Quantos acampamentos orcs há no mundo agora (nunca mais de dois).</summary>
        public static int Camps(EntityManager em) => (OrcCamps.Has(em, out _, out _) ? 1 : 0) + (ClanCampStands(em) ? 1 : 0);

        /// <summary>O acampamento de H1-1 não reúne bando enquanto o do clã tem mais Alerta ou já tem bando fora.</summary>
        public static bool HoldsMainBand(EntityManager em, float mainAlert)
        {
            if (!ClanCamp(em, out ClanCamp c)) return false;
            return c.BandOut || c.BandPending || c.Alert > mainAlert;
        }

        public static void AddClanSupply(EntityManager em, float amount)
        {
            Entity e = ClanCampEntity(em);
            if (e == Entity.Null) return;
            ClanCamp c = em.GetComponentData<ClanCamp>(e);
            if (c.Cleared) return;
            c.Supply = math.clamp(c.Supply + amount, 0f, CampRules.MostSupply);
            em.SetComponentData(e, c);
        }

        public static bool PactOffered(EntityManager em, Entity town)
        {
            if (!ClanCampStands(em)) return false;
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<ClanPact>(colony)) return false;
            foreach (ClanPact p in em.GetBuffer<ClanPact>(colony)) if (p.Town == town) return true;
            return false;
        }

        // ------------------------------------------------------------------ os sinais

        /// <summary>A borda de onde o clã vem, o lugar aonde vai (anel do meio, fora do território do
        /// dragão, longe dos outros), o tamanho, os dias e a rota (que contorna o território do dragão).</summary>
        public static bool Prepare(EntityManager em, double now)
        {
            WorldEventState s = WorldEvents.Of(em);
            if (!Choose(em, 0, out int2 edge, out float2 dest)) return false;
            DragonData dragon = Dragon.State(em);
            var route = Trace(em, (float2)edge, dest, dragon, VoxelWorldBootstrap.TerrainContextOf(em));
            if (route.Count < 2) return false;
            DynamicBuffer<ClanRoute> buffer = Route(em);
            buffer.Clear();
            foreach (int3 c in route) buffer.Add(new ClanRoute { Cell = c });
            Random r = WorldEvents.Roll(em, s.Count, 0xC1A8u);
            var m = new MigrationState
            {
                Clan = s.Count, Edge = edge, Destination = (int2)math.floor(dest),
                Start = r.NextInt(WorldEventRules.ClanMin, WorldEventRules.ClanMax + 1), Carts = WorldEventRules.ClanCarts,
                Days = r.NextFloat(WorldEventRules.ClanDaysMin, WorldEventRules.ClanDaysMax),
                Length = Travel.Length(route),
            };
            Set(em, m);
            s = WorldEvents.Of(em);
            s.Where = (float2)edge;
            WorldEvents.Set(em, s);
            return true;
        }

        /// <summary>A borda e o lugar de uma tentativa: o lugar muda a cada uma, a borda a cada
        /// WorldEventRules.ClanTriesPerEdge (para o aviso dos sinais valer enquanto der).</summary>
        static bool Choose(EntityManager em, int attempt, out int2 edge, out float2 dest, Entity planner = default)
        {
            // De onde não se chega a pé à vila (a mancha já contada), nem se tenta.
            TravelSystem travel = planner == Entity.Null ? null : em.World.GetExistingSystemManaged<TravelSystem>();
            edge = default;
            dest = default;
            int count = WorldEvents.Of(em).Count;
            Random r = WorldEvents.Roll(em, count, 0xC1A7u + (uint)attempt * 7919u);
            Random side4 = WorldEvents.Roll(em, count, 0xED6Eu + (uint)(attempt / WorldEventRules.ClanTriesPerEdge) * 7919u);
            int2 world = WorldEvents.WorldSizeInVoxels(em);
            WorldMap map = WorldEvents.Map(em);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            float2 cradle = (float2)Banners.HomeCell(em).xz;
            float2 ring = new float2(math.cmin((float2)world) * 0.3f, math.cmin((float2)world) * 0.42f);
            if (map.HasPlan && WorldPlan.TryFind(map.Plan, PlaceKind.Cradle, out PlanPlace place))
            {
                cradle = place.Centre;
                ring = WorldPlanRules.Ring(PlaceKind.Swamp, WorldSizes.OfVoxels(world)); // o anel do meio
            }
            List<float2> keep = Meteors.Keep(em);
            bool camp = OrcCamps.Has(em, out _, out OrcCamp main);
            DragonData dragon = Dragon.State(em);
            bool found = false;
            for (int tries = 0; tries < 64 && !found; tries++)
            {
                float a = r.NextFloat(0f, 2f * math.PI), d = r.NextFloat(ring.x, ring.y);
                dest = cradle + new float2(math.cos(a), math.sin(a)) * d;
                if (math.any(dest < 24f) || math.any(dest > (float2)world - 24f)) continue;
                if (Meteors.Nearest(keep, dest) < 120f) continue;
                if (camp && math.distance(dest, (float2)main.Location) < 150f) continue;
                if (dragon.Alive && math.distance(dest, dragon.Volcano) < dragon.Territory + 30f) continue;
                if (TerrainGenerator.Column((int)dest.x, (int)dest.y, ctx).HasWater) continue;
                if (travel != null && !travel.Reaches(planner, (int2)math.floor(dest))) continue;
                found = true;
            }
            if (!found) return false;
            // A borda: um ponto de terra num dos lados (nunca o do mar), longe do berço.
            found = false;
            for (int tries = 0; tries < 48 && !found; tries++)
            {
                int side = side4.NextInt(4);
                if (map.IsCreated && side == map.CoastSide) continue;
                float u = side4.NextFloat(0.2f, 0.8f);
                float2 p = side switch
                {
                    0 => new float2(6f, u * world.y),
                    1 => new float2(world.x - 7f, u * world.y),
                    2 => new float2(u * world.x, 6f),
                    _ => new float2(u * world.x, world.y - 7f),
                };
                if (map.Blocks.Made && !Hearth.Voxels.Geo.GeoBridge.Landing(map, side, u, out p)) continue; // sem terra na borda, desembarcam
                if (TerrainGenerator.SurfaceHeight((int)p.x, (int)p.y, ctx) <= WorldMap.SeaLevel) continue;
                if (travel != null && !travel.Reaches(planner, (int2)math.floor(p))) continue;
                edge = (int2)math.floor(p);
                found = true;
            }
            return found;
        }

        /// <summary>
        /// F-001 (22/12): o clã também sobe só 2 blocos. Enquanto duram os sinais, a rota a pé da
        /// borda ao lugar (contornando o território do dragão) é procurada em segundo plano, um
        /// trecho por vez; sem caminho, outro lugar, e depois outra borda. True quando acabou:
        /// rota pronta (Planned) ou nenhuma (Tries chegou a MostTries).
        /// Sem o sistema de viagem (testes) vale a linha traçada.
        /// </summary>
        static bool Plan(EntityManager em)
        {
            MigrationState m = Of(em);
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            if (m.Planned || m.Tries >= m.MostTries || travel == null) return true;
            if (m.Planner == Entity.Null || !em.Exists(m.Planner))
            {
                m.Planner = em.CreateEntity(typeof(ClanPlan));
                em.SetName(m.Planner, "ClanPlan");
                Set(em, m);
            }
            // Primeiro, de onde se chega a pé à vila (o mundo todo, uma vez); o que está fora nem tem a rota pedida.
            if (!travel.FloodLater(m.Planner, HomeGround(em, travel))) return false;
            if (!m.LastResort && !m.Isolated && em.GetBuffer<ClanPlan>(m.Planner).Length == 0 && !Walks(em, travel, m)) return Another(em, m);
            List<float2> points = Points((float2)m.Edge, (float2)m.Destination, Dragon.State(em));
            DynamicBuffer<ClanPlan> plan = em.GetBuffer<ClanPlan>(m.Planner);
            // Em que trecho está: o que já foi achado termina na coluna de um dos pontos.
            int leg = 1;
            int3 from = default;
            bool fresh = plan.Length == 0; // lido antes: achar o chão muda entidades e invalida o buffer
            if (!fresh)
            {
                from = plan[plan.Length - 1].Cell;
                for (int i = 1; i < points.Count - 1; i++) if (((int2)math.floor(points[i])).Equals(from.xz)) leg = i + 1;
            }
            if (!fresh && ((int2)math.floor(points[points.Count - 1])).Equals(from.xz)) return FromThere(em, travel, m, from);
            bool ground = travel.GroundAt(WorldEvents.Cell(em, points[leg]), out int3 to);
            if (ground && fresh) ground = travel.GroundAt(WorldEvents.Cell(em, points[0]), out from);
            var route = new List<int3>();
            RouteAnswer answer = ground ? travel.RouteLater(m.Planner, from, to, route, nearWithin: CampRules.AnyDistance) : RouteAnswer.None;
            if (answer == RouteAnswer.Waiting) return false;
            if (answer == RouteAnswer.Found && !route[route.Count - 1].Equals(to)) answer = RouteAnswer.None; // só chegou perto
            plan = em.GetBuffer<ClanPlan>(m.Planner);
            if (answer != RouteAnswer.Found)
            {
                return Another(em, m);
            }
            for (int i = fresh ? 0 : 1; i < route.Count; i++) plan.Add(new ClanPlan { Cell = route[i] });
            return false; // o trecho seguinte, ou a volta do lugar à vila (FromThere)
        }

        /// <summary>O clã só se instala onde um bando chega a pé à vila (a mesma regra do acampamento de
        /// H1-1: RaidSystem.FindSite). Não chega: outro lugar; e o melhor deles fica para o último caso.</summary>
        static bool FromThere(EntityManager em, TravelSystem travel, MigrationState m, int3 from)
        {
            if (!m.LastResort)
            {
                int3 home = HomeGround(em, travel);
                var way = new List<int3>();
                RouteAnswer answer = travel.RouteLater(m.Planner, from, home, way, nearWithin: CampRules.AnyDistance, natural: m.HomeNatural);
                if (answer == RouteAnswer.Waiting) return false;
                float gap = answer == RouteAnswer.Found ? math.distance((float3)way[way.Count - 1], (float3)home) : float.MaxValue * 0.5f;
                if (gap > (m.HomeNatural ? CampRules.SiteNear : 0f))
                {
                    if (m.Isolated)
                    {
                        UnityEngine.Debug.LogWarning($"[Orcs] the village at {home} is cut off on foot by the ground itself: the clan settles at {m.Destination}, {gap:0} blocks short");
                        m.SpareGap = gap;
                        m.LastResort = true;
                        return Settle(em, m);
                    }
                    if (m.SpareGap <= 0f || gap < m.SpareGap) { m.SpareGap = gap; m.SpareEdge = m.Edge; m.SpareDestination = m.Destination; }
                    if (!m.HomeNatural) { m.HomeNatural = true; Set(em, m); return false; }
                    return Another(em, m);
                }
            }
            return Settle(em, m);
        }

        /// <summary>A borda, o desvio do dragão e o lugar estão todos na mancha de onde se chega à vila?</summary>
        static bool Walks(EntityManager em, TravelSystem travel, in MigrationState m)
        {
            foreach (float2 p in Points((float2)m.Edge, (float2)m.Destination, Dragon.State(em)))
                if (!travel.Reaches(m.Planner, (int2)math.floor(p))) return false;
            return true;
        }

        static int3 HomeGround(EntityManager em, TravelSystem travel) =>
            travel.GroundAt(Banners.HomeCell(em), out int3 ground) ? ground : Banners.HomeCell(em);

        /// <summary>Esta tentativa não serve: a próxima; acabadas, o melhor lugar que sobrou (o log diz) ou nada.</summary>
        static bool Another(EntityManager em, MigrationState m)
        {
            em.GetBuffer<ClanPlan>(m.Planner).Clear();
            m.HomeNatural = false;
            if (m.LastResort) { m.Tries = m.MostTries; Forget(em, m); Set(em, m); return true; }
            m.Tries++;
            while (m.Tries < m.MostTries && !TryNext(em, ref m))
            {
                // Nem um lugar ou uma borda da mancha: a vila está isolada pelo próprio relevo.
                if (!m.Isolated && m.SpareGap <= 0f) { m.Isolated = true; m.Tries = 0; }
                else m.Tries++;
            }
            if (m.Tries >= m.MostTries && m.SpareGap > 0f)
            {
                UnityEngine.Debug.LogWarning($"[Orcs] no place for the clan walks all the way to the village: {m.SpareDestination} stops {m.SpareGap:0} blocks short");
                m.LastResort = true;
                m.Tries = m.MostTries - 1;
                Head(em, ref m, m.SpareEdge, (float2)m.SpareDestination + 0.5f);
            }
            if (m.Tries >= m.MostTries) Forget(em, m);
            Set(em, m);
            return m.Tries >= m.MostTries;
        }

        static void Forget(EntityManager em, in MigrationState m) => em.World.GetExistingSystemManaged<TravelSystem>()?.ForgetFlood(m.Planner);

        /// <summary>A rota do clã está pronta: vai para o mapa e para a partida.</summary>
        static bool Settle(EntityManager em, MigrationState m)
        {
            var route = new List<int3>();
            foreach (ClanPlan c in em.GetBuffer<ClanPlan>(m.Planner)) route.Add(c.Cell);
            Forget(em, m);
            em.DestroyEntity(m.Planner);
            DynamicBuffer<ClanRoute> buffer = Route(em);
            buffer.Clear();
            foreach (int3 c in route) buffer.Add(new ClanRoute { Cell = c });
            m.Planner = Entity.Null;
            m.Planned = true;
            m.Length = Travel.Length(route);
            Set(em, m);
            return true;
        }

        /// <summary>Outra tentativa: o lugar (e a borda) dela, com a linha traçada no mapa até a rota vir.</summary>
        static bool TryNext(EntityManager em, ref MigrationState m)
        {
            if (!Choose(em, m.Tries, out int2 edge, out float2 dest, m.Isolated ? Entity.Null : m.Planner)) return false;
            Head(em, ref m, edge, dest);
            return true;
        }

        static void Head(EntityManager em, ref MigrationState m, int2 edge, float2 dest)
        {
            m.Edge = edge;
            m.Destination = (int2)math.floor(dest);
            DynamicBuffer<ClanRoute> buffer = Route(em);
            buffer.Clear();
            foreach (int3 c in Trace(em, (float2)edge, dest, Dragon.State(em), VoxelWorldBootstrap.TerrainContextOf(em))) buffer.Add(new ClanRoute { Cell = c });
            WorldEventState s = WorldEvents.Of(em);
            s.Where = (float2)edge;
            WorldEvents.Set(em, s);
        }

        /// <summary>A rota: em linha (passos de um bloco, 4 vizinhos) pelo chão, contornando o território do dragão.</summary>
        static List<int3> Trace(EntityManager em, float2 a, float2 b, in DragonData dragon, in TerrainContext ctx)
        {
            List<float2> points = Points(a, b, dragon);
            var cells = new List<int3>();
            int2 at = (int2)math.floor(a);
            for (int k = 1; k < points.Count; k++)
            {
                int2 to = (int2)math.floor(points[k]);
                int guard = 0;
                while (!at.Equals(to) && guard++ < 20000)
                {
                    cells.Add(new int3(at.x, TerrainGenerator.SurfaceHeight(at.x, at.y, ctx) + 1, at.y));
                    int2 d = to - at;
                    // Um passo no eixo que mais falta (4 vizinhos: a escada de passos é andada como diagonal).
                    if (math.abs(d.x) >= math.abs(d.y)) at.x += (int)math.sign(d.x); else at.y += (int)math.sign(d.y);
                }
            }
            cells.Add(new int3(at.x, TerrainGenerator.SurfaceHeight(at.x, at.y, ctx) + 1, at.y));
            return cells;
        }

        /// <summary>Os pontos da rota: a borda, o desvio do território do dragão (se a reta passa por ele) e o lugar.</summary>
        static List<float2> Points(float2 a, float2 b, in DragonData dragon)
        {
            var points = new List<float2> { a };
            if (dragon.Alive)
            {
                // Passa perto demais do território: um desvio pela beira, do lado mais perto da reta.
                float2 ab = b - a;
                float t = math.saturate(math.dot(dragon.Volcano - a, ab) / math.max(1f, math.lengthsq(ab)));
                float2 closest = a + ab * t;
                float keep = dragon.Territory + 40f;
                if (math.distance(closest, dragon.Volcano) < keep)
                {
                    float2 away = math.normalizesafe(closest - dragon.Volcano, math.normalizesafe(new float2(-ab.y, ab.x)));
                    points.Add(dragon.Volcano + away * keep);
                }
            }
            points.Add(b);
            return points;
        }

        /// <summary>Sinais: batedores onde nunca andaram, rastros na borda, o recado da vila mais perto dela.</summary>
        public static void Signs(EntityManager em, double now, bool newHour, bool newDay)
        {
            Plan(em);
            if (!newDay) return;
            MigrationState m = Of(em);
            int day = WorldEvents.Of(em).Day - (int)(WorldEvents.Of(em).SignsAt / WorldTime.DayLength);
            if (day == 1)
                ColonyLog.Post(em, $"Batedores orcs desconhecidos vistos {WorldEvents.Direction(em, (float2)m.Edge)}: não são do acampamento de sempre.", MessageKind.Danger, WorldEvents.Cell(em, (float2)m.Edge));
            else if (day == 2)
            {
                Entity town = NearestTown(em, (float2)m.Edge);
                if (town != Entity.Null)
                    ColonyLog.Post(em, $"Recado de {em.GetComponentData<Town>(town).Name}: muitos rastros de orcs e de carroças na borda do mundo.", MessageKind.Danger, WorldEvents.Cell(em, (float2)m.Edge));
            }
        }

        static Entity NearestTown(EntityManager em, float2 p)
        {
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            using var q = em.CreateEntityQuery(typeof(Town));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Town t = em.GetComponentData<Town>(e);
                if (!t.Known) continue;
                float d = math.distance((float2)t.Location, p);
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }

        // ------------------------------------------------------------------ a viagem

        /// <summary>O clã entra pela borda: de 12 a 16 guerreiros e 2 carroças, em viagem (BASE-2), devagar.
        /// A rota a pé ainda sendo procurada (o evento forçado): ele entra quando ela vier (During).
        /// Nenhum lugar com caminho: não vem.</summary>
        public static void Start(EntityManager em, double now)
        {
            MigrationState m = Of(em);
            m.DepartAt = now;
            Set(em, m);
            if (!Plan(em)) return;
            m = Of(em);
            if (!m.Planned && em.World.GetExistingSystemManaged<TravelSystem>() != null)
            {
                if (m.Planner != Entity.Null && em.Exists(m.Planner)) em.DestroyEntity(m.Planner);
                m.Planner = Entity.Null;
                m.Dispersed = true;
                m.Carts = 0;
                Set(em, m);
                ColonyLog.Post(em, "O clã orc não achou caminho para entrar e foi embora.", MessageKind.Goal, WorldEvents.Cell(em, (float2)m.Edge));
                return;
            }
            m.Departed = true;
            DynamicBuffer<ClanRoute> buffer = Route(em);
            var route = new List<int3>();
            foreach (ClanRoute c in buffer) route.Add(c.Cell);
            m.Speed = m.Length / math.max(1f, m.Days * WorldTime.DayLength);
            RaidSystem raids = em.World.GetExistingSystemManaged<RaidSystem>();
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            if (raids != null && travel != null && route.Count >= 2)
            {
                var orcs = new List<Entity>();
                for (int i = 0; i < m.Start; i++)
                {
                    Entity o = raids.Spawn(route[0], RaiderKind.Raider);
                    em.AddComponentData(o, new EventOrc { Kind = EventOrcKind.Clan, Clan = m.Clan });
                    orcs.Add(o);
                }
                m.Group = travel.SendClan(orcs, route, m.Speed);
                if (m.Group == Entity.Null) { foreach (Entity o in orcs) em.DestroyEntity(o); m.Numbers = true; }
            }
            else m.Numbers = true;
            Set(em, m);
            ColonyLog.Attack(em, $"Um clã orc entrou no mundo {WorldEvents.Direction(em, (float2)m.Edge)}: {m.Start} guerreiros e {m.Carts} carroças, rumo {WorldEvents.Direction(em, (float2)m.Destination)}.",
                WorldEvents.Cell(em, (float2)m.Edge));
        }

        /// <summary>Os guerreiros do clã que estão de pé (em viagem ou fora da estrada).</summary>
        public static List<Entity> ClanOrcs(EntityManager em, int clan)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(typeof(EventOrc), typeof(Raider));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                EventOrc o = em.GetComponentData<EventOrc>(e);
                if (o.Kind == EventOrcKind.Clan && o.Clan == clan && em.GetComponentData<Raider>(e).Health > 0f) list.Add(e);
            }
            return list;
        }

        /// <summary>Quantos do clã ainda estão de pé.</summary>
        public static int Standing(EntityManager em)
        {
            MigrationState m = Of(em);
            return math.max(0, m.Start - m.Fallen);
        }

        /// <summary>Onde o clã está agora (a frente da rota).</summary>
        public static int3 Where(EntityManager em, double now)
        {
            MigrationState m = Of(em);
            DynamicBuffer<ClanRoute> route = Route(em);
            if (route.Length == 0) return int3.zero;
            if (!m.Numbers && m.Group != Entity.Null && em.Exists(m.Group))
            {
                TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
                if (travel != null) return travel.LeadOf(m.Group);
            }
            float f = m.Departed ? (float)math.saturate((now - m.DepartAt) / math.max(1.0, m.Days * WorldTime.DayLength)) : 0f;
            return route[math.clamp((int)(f * (route.Length - 1)), 0, route.Length - 1)].Cell;
        }

        /// <summary>
        /// A viagem: ataque de passagem a quem da vila está a até 40 (sai da estrada e luta; sem
        /// ninguém por 10 s, volta); metade morta: disperso (as carroças ficam com a carga, o resto
        /// foge para a borda, nenhum acampamento); chegou: ergue o segundo acampamento.
        /// </summary>
        public static bool During(EntityManager em, double now)
        {
            MigrationState m = Of(em);
            if (m.Dispersed || m.Arrived) return true;
            if (!m.Departed) { Start(em, now); return Of(em).Dispersed; }
            if (m.Fallen * 2 >= m.Start) { Disperse(em, now); return true; }
            if (m.Numbers)
            {
                if (now >= m.DepartAt + m.Days * WorldTime.DayLength) { Arrive(em, now); return true; }
                return false;
            }
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            bool onRoad = m.Group != Entity.Null && em.Exists(m.Group) && em.HasComponent<TravelGroup>(m.Group);
            if (!onRoad)
            {
                // O grupo acabou: chegou ao lugar (os que sobraram estão lá), ou não sobrou ninguém.
                if (ClanOrcs(em, m.Clan).Count == 0) { Disperse(em, now); return true; }
                Arrive(em, now);
                return true;
            }
            if (travel == null) return false;
            if (em.GetComponentData<TravelGroup>(m.Group).Homeward)
            {
                // F-001: o caminho foi cortado e não há outro a pé: o clã deu meia-volta, com as carroças.
                m.Dispersed = true;
                m.Carts = 0;
                Set(em, m);
                foreach (Entity o in ClanOrcs(em, m.Clan)) em.DestroyEntity(o);
                ColonyLog.Post(em, "O clã orc ficou sem caminho e voltou para a borda.", MessageKind.Goal, travel.LeadOf(m.Group));
                return true;
            }
            bool held = em.HasComponent<GroupHeld>(m.Group);
            int3 lead = travel.LeadOf(m.Group);
            if (!held)
            {
                if (VillageNear(em, (float3)lead, WorldEventRules.PassReach) && travel.Halt(m.Group, now))
                    ColonyLog.Attack(em, "O clã orc parou para atacar quem está perto do caminho!", lead);
            }
            else
            {
                bool any = false;
                foreach (Entity o in ClanOrcs(em, m.Clan))
                    if (!em.HasComponent<Travelling>(o) && VillageNear(em, em.GetComponentData<Raider>(o).Position, WorldEventRules.PassReach)) any = true;
                m = Of(em);
                if (any) m.QuietSince = 0;
                else if (m.QuietSince <= 0) m.QuietSince = now;
                else if (now - m.QuietSince >= WorldEventRules.ClanQuietSeconds) { travel.Release(m.Group); m.QuietSince = 0; }
                Set(em, m);
            }
            return false;
        }

        /// <summary>Alguém da vila de pé (no mundo, não em viagem) a até tanto de um ponto.</summary>
        static bool VillageNear(EntityManager em, float3 at, float reach)
        {
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (em.GetComponentData<Villager>(v).IsTrader || em.HasComponent<Travelling>(v) || em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v)) continue;
                if (math.distance(em.GetComponentData<VillagerBody>(v).Position.xz, at.xz) <= reach) return true;
            }
            return false;
        }

        /// <summary>Um orc do clã caiu (na viagem) ou um guarda do acampamento do clã.</summary>
        public static void ClanOrcFell(EntityManager em, Entity e, int3 at, double now)
        {
            EventOrc o = em.GetComponentData<EventOrc>(e);
            if (o.Kind == EventOrcKind.Clan)
            {
                MigrationState m = Of(em);
                if (m.Clan == o.Clan) { m.Fallen++; Set(em, m); }
                return;
            }
            Entity ce = ClanCampEntity(em);
            if (ce == Entity.Null) return;
            ClanCamp c = em.GetComponentData<ClanCamp>(ce);
            if (c.Clan != o.Clan) return;
            c.Warriors = math.max(0, c.Warriors - 1);
            c.Alert = math.min(CampRules.MostAlert, c.Alert + CampRules.AlertPerOrcKilled);
            em.SetComponentData(ce, c);
        }

        /// <summary>Um orc do bando do clã (contra a vila) caiu: o clã perde 1.</summary>
        public static void ClanRaiderFell(EntityManager em, Entity e)
        {
            Entity ce = ClanCampEntity(em);
            if (ce == Entity.Null) return;
            ClanCamp c = em.GetComponentData<ClanCamp>(ce);
            c.Warriors = math.max(0, c.Warriors - 1);
            c.Alert = math.min(CampRules.MostAlert, c.Alert + CampRules.AlertPerOrcKilled);
            em.SetComponentData(ce, c);
        }

        /// <summary>Disperso (metade morta): as carroças ficam com a carga onde estavam; o resto foge para a borda.</summary>
        static void Disperse(EntityManager em, double now)
        {
            MigrationState m = Of(em);
            int3 at = Where(em, now);
            m.Dispersed = true;
            int carts = m.Carts;
            m.Carts = 0;
            Set(em, m);
            if (carts > 0)
            {
                StockpileOps.Drop(em, Item.Bread, WorldEventRules.CartFood, at);
                StockpileOps.Drop(em, Item.IronBar, WorldEventRules.CartIron, at);
            }
            foreach (Entity o in ClanOrcs(em, m.Clan))
            {
                Raider r = em.GetComponentData<Raider>(o);
                r.State = RaiderState.Gone;
                em.SetComponentData(o, r);
                if (em.HasComponent<Travelling>(o)) em.DestroyEntity(o); // os que estão na estrada somem já
            }
            if (m.Group != Entity.Null && em.Exists(m.Group))
            {
                if (em.HasComponent<GroupHeld>(m.Group)) em.RemoveComponent<GroupHeld>(m.Group);
                Travel.Recall(em, m.Group);
            }
            ColonyLog.Post(em, $"O clã foi disperso: os que sobraram fugiram para a borda. As carroças ficaram com a carga ({WorldEventRules.CartFood} de comida, {WorldEventRules.CartIron} barras de ferro).",
                MessageKind.Goal, at);
        }

        /// <summary>Chegou: ergue o segundo acampamento (nunca o terceiro), com os guerreiros que chegaram.</summary>
        static void Arrive(EntityManager em, double now)
        {
            MigrationState m = Of(em);
            m.Arrived = true;
            Set(em, m);
            int warriors = Standing(em);
            foreach (Entity o in ClanOrcs(em, m.Clan)) em.DestroyEntity(o); // viram os números do acampamento
            if (ClanCampStands(em) || warriors <= 0) return;
            Entity e = em.CreateEntity(typeof(ClanCamp));
            em.SetName(e, "ClanCamp");
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int2 loc = m.Destination;
            // O totem fica no fim da rota (de lá o bando sai para a vila).
            int3 centre = new int3(loc.x, TerrainGenerator.SurfaceHeight(loc.x, loc.y, ctx) + 1, loc.y);
            DynamicBuffer<ClanRoute> walked = Route(em);
            if (m.Planned && walked.Length > 0 && walked[walked.Length - 1].Cell.xz.Equals(loc)) centre = walked[walked.Length - 1].Cell;
            em.SetComponentData(e, new ClanCamp
            {
                Clan = m.Clan, Location = loc, Center = centre,
                Warriors = warriors, Supply = CampRules.StartSupply, Alert = CampRules.StartAlert, Founded = now,
                GrowAt = now + CampRules.GrowEveryDays * WorldTime.DayLength, LastDay = (int)(now / WorldTime.DayLength),
            });
            em.AddBuffer<ClanTownRaid>(e);
            Alerts.Warn(em, $"O clã se instalou {WorldEvents.Direction(em, (float2)loc)}: um segundo acampamento orc, com {warriors} guerreiros.", new int3(loc.x, TerrainGenerator.SurfaceHeight(loc.x, loc.y, ctx) + 1, loc.y));
            OfferPacts(em, loc);
        }

        /// <summary>As vilas ao alcance do novo acampamento, cordiais ou melhor, propõem pacto de defesa.</summary>
        static void OfferPacts(EntityManager em, int2 camp)
        {
            DynamicBuffer<ClanPact> pacts = WorldEvents.Buffer<ClanPact>(em);
            pacts.Clear();
            using var q = em.CreateEntityQuery(typeof(Town));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity t in all)
            {
                Town town = em.GetComponentData<Town>(t);
                if (!town.Known || math.distance((float2)town.Location, (float2)camp) > DiplomacyRules.OrcRaidReach) continue;
                if (!em.HasComponent<TownDiplomacy>(t) || Diplomacy.Band(em, t) < TownBand.Cordial) continue;
                pacts = WorldEvents.Buffer<ClanPact>(em);
                pacts.Add(new ClanPact { Town = t });
                ColonyLog.Post(em, $"{town.Name} propõe um pacto de defesa contra o clã: a aliança, com relação {WorldEventRules.PactRelation:0.0}.", MessageKind.Trade);
            }
        }

        public static void End(EntityManager em, double now) { }

        // ------------------------------------------------------------------ ordens do jogador

        /// <summary>Os lutadores livres da vila (de pé, em casa, fora de viagem).</summary>
        public static List<Entity> FreeFighters(EntityManager em)
        {
            var list = new List<Entity>();
            Entity colony = Colony.Ensure(em);
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (em.GetComponentData<Villager>(v).IsTrader || em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v) || em.HasComponent<OnJourney>(v)
                    || em.HasComponent<Travelling>(v) || em.HasComponent<Child>(v)) continue;
                if (!Combat.Fighter(em, v) || Settlements.HomeOf(em, v) != colony) continue;
                list.Add(v);
            }
            return list;
        }

        /// <summary>
        /// "Interceptar o clã": os lutadores livres vão (em viagem, BASE-2) a um ponto do caminho do clã
        /// adiante dele, aonde chegam antes; o clã que passa a até 40 deles para e luta.
        /// </summary>
        public static bool Intercept(EntityManager em, double now, out string why)
        {
            why = null;
            MigrationState m = Of(em);
            if (!WorldEvents.In(em, WorldEventKind.Migration, WorldEventPhase.Event) || m.Arrived || m.Dispersed) { why = "não há clã na estrada"; return false; }
            List<Entity> fighters = FreeFighters(em);
            if (fighters.Count == 0) { why = "nenhum lutador livre"; return false; }
            DynamicBuffer<ClanRoute> route = Route(em);
            if (route.Length < 2) { why = "sem caminho"; return false; }
            int3 lead = Where(em, now);
            int from = 0;
            float best = float.MaxValue;
            for (int i = 0; i < route.Length; i += 4)
            {
                float d = math.distancesq((float3)route[i].Cell, (float3)lead);
                if (d < best) { best = d; from = i; }
            }
            float3 home = Travel.PositionOf(em, fighters[0]);
            int target = route.Length - 1;
            for (int i = from + 8; i < route.Length; i += 8)
            {
                float ours = math.distance(home.xz, ((float3)route[i].Cell).xz) / VillagerRules.WalkSpeed;
                float theirs = (i - from) / math.max(0.01f, m.Speed);
                if (ours <= theirs * 0.8f) { target = i; break; }
            }
            int3 spot = route[target].Cell;
            if (!Travel.Send(em, fighters, spot, TravelFaction.Village, "o caminho do clã", TravelErrand.None, out _, out why)) return false;
            ColonyLog.Post(em, $"{fighters.Count} lutadores saíram para cortar o caminho do clã.", MessageKind.Danger, spot);
            return true;
        }

        /// <summary>"Atacar o acampamento do clã": os lutadores livres vão até o totem (em viagem).</summary>
        public static bool AttackCamp(EntityManager em, out string why)
        {
            why = null;
            if (!ClanCamp(em, out ClanCamp c)) { why = "não há acampamento do clã"; return false; }
            List<Entity> fighters = FreeFighters(em);
            if (fighters.Count == 0) { why = "nenhum lutador livre"; return false; }
            if (!Travel.Send(em, fighters, c.Center, TravelFaction.Village, "o acampamento do clã", TravelErrand.None, out _, out why)) return false;
            ColonyLog.Post(em, $"{fighters.Count} lutadores saíram para atacar o acampamento do clã.", MessageKind.Danger, c.Center);
            return true;
        }

        public static string EventLine(EntityManager em, double now)
        {
            MigrationState m = Of(em);
            double arrive = m.DepartAt + m.Days * WorldTime.DayLength;
            return $"Clã orc: {Standing(em)} guerreiros, chega em {WorldEvents.DaysTo(now, arrive)} d";
        }

        // ------------------------------------------------------------------ o acampamento do clã, todo segundo

        /// <summary>
        /// A vida do segundo acampamento: Alerta que sobe a cada dia, um guerreiro a cada 2 dias com
        /// suprimento, o bando contra a vila (o de mais Alerta; nunca os dois juntos), os ataques às
        /// vilas vizinhas, os guardas no totem com a área carregada, e o totem derrubado.
        /// </summary>
        public static void Watch(EntityManager em, double now)
        {
            Entity e = ClanCampEntity(em);
            if (e == Entity.Null) return;
            ClanCamp c = em.GetComponentData<ClanCamp>(e);
            if (c.Cleared) return;
            int day = (int)(now / WorldTime.DayLength);
            Difficulty difficulty = Defense.Rules(em).Difficulty;
            while (c.LastDay < day)
            {
                c.LastDay++;
                float perDay = difficulty == Difficulty.Challenging ? CampRules.AlertPerDayChallenging : CampRules.AlertPerDay;
                c.Alert = math.clamp(c.Alert + perDay / TownStances.RaidSpacing(em), 0f, CampRules.MostAlert);
            }
            if (now >= c.GrowAt)
            {
                c.GrowAt = now + CampRules.GrowEveryDays * WorldTime.DayLength;
                if (c.Supply >= CampRules.GrowSupply && c.Warriors < CampRules.MostWarriors) { c.Warriors++; c.Supply -= CampRules.WarriorCost; }
            }
            em.SetComponentData(e, c);
            if (difficulty != Difficulty.Peaceful)
            {
                Band(em, e, now);
                TownRaidsFrom(em, e, now);
            }
            Guards(em, e, now);
        }

        /// <summary>O bando do clã contra a vila: com Alerta de reunião, mais Alerta que o outro, sem bando de nenhum dos dois fora.</summary>
        static void Band(EntityManager em, Entity e, double now)
        {
            ClanCamp c = em.GetComponentData<ClanCamp>(e);
            if (c.BandOut)
            {
                using var q = em.CreateEntityQuery(typeof(ClanRaider));
                if (q.IsEmpty) { c.BandOut = false; em.SetComponentData(e, c); }
                return;
            }
            bool mainOut = OrcCamps.Has(em, out _, out OrcCamp main) && main.Band != BandPhase.None;
            bool ready = c.Alert >= CampRules.GatherAlert && c.Warriors >= CampRules.GatherWarriors && c.Supply >= CampRules.GatherSupply
                         && !mainOut && !Defense.RaidersAround(em) && (!OrcCamps.Has(em, out _, out OrcCamp other) || c.Alert > other.Alert);
            if (!ready && !c.BandPending) return;
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            RaidSystem raids = em.World.GetExistingSystemManaged<RaidSystem>();
            if (travel == null || raids == null) return;
            c.BandPending = true;
            em.SetComponentData(e, c);
            var route = new List<int3>();
            RouteAnswer answer = travel.RouteLater(e, c.Center, Banners.HomeCell(em), route, nearWithin: CampRules.AnyDistance); // F-001: sem escalar
            if (answer == RouteAnswer.Waiting) return;
            c = em.GetComponentData<ClanCamp>(e);
            c.BandPending = false;
            if (route.Count == 1) route.Add(route[0]); // cercado no acampamento: abre caminho dali
            if (answer != RouteAnswer.Found || route.Count < 2) { c.Alert -= 10f; em.SetComponentData(e, c); return; }
            int size = math.max(1, c.Warriors - CampRules.GuardsLeft);
            var band = new List<Entity>();
            for (int i = 0; i < size; i++)
            {
                Entity o = raids.Spawn(route[0], RaiderKind.Raider);
                em.AddComponentData(o, new ClanRaider { Clan = c.Clan });
                band.Add(o);
            }
            Entity g = travel.SendFromAfar(band, route, TravelFaction.Orcs, TravelErrand.None, "a vila");
            if (g == Entity.Null) { foreach (Entity o in band) em.DestroyEntity(o); em.SetComponentData(e, c); return; }
            c.BandOut = true;
            c.Alert = math.max(0f, c.Alert - CampRules.AlertPerBand);
            c.Supply = math.max(0f, c.Supply - CampRules.SupplyPerBand);
            em.SetComponentData(e, c);
            ColonyLog.Attack(em, $"Um bando do clã orc ({size}) vem para a vila!", Banners.HomeCell(em));
        }

        /// <summary>Os ataques do clã às vilas vizinhas ao alcance dele (H3-2), a cada 8 a 12 dias por vila.</summary>
        static void TownRaidsFrom(EntityManager em, Entity e, double now)
        {
            ClanCamp c = em.GetComponentData<ClanCamp>(e);
            if (c.Warriors < DiplomacyRules.OrcRaidWarriors) return;
            using var q = em.CreateEntityQuery(typeof(Town), typeof(TownDiplomacy));
            using var towns = q.ToEntityArray(Allocator.Temp);
            foreach (Entity t in towns)
            {
                Town town = em.GetComponentData<Town>(t);
                TownDiplomacy d = em.GetComponentData<TownDiplomacy>(t);
                if (d.Destroyed || now < d.RuinUntil || TownRaids.Of(em, t, out _)) continue;
                float dist = math.distance((float2)town.Location, (float2)c.Location);
                if (dist > DiplomacyRules.OrcRaidReach) continue;
                DynamicBuffer<ClanTownRaid> next = em.GetBuffer<ClanTownRaid>(e);
                int k = -1;
                for (int i = 0; i < next.Length; i++) if (next[i].Town == t) k = i;
                var r = new Random(math.max(1u, math.hash(new int4(town.Location, c.Clan, (int)(now / WorldTime.DayLength)))));
                double every = r.NextFloat(DiplomacyRules.OrcRaidEveryLeast, DiplomacyRules.OrcRaidEveryMost) * WorldTime.DayLength;
                if (k < 0) { next.Add(new ClanTownRaid { Town = t, Next = now + every }); continue; }
                if (now < next[k].Next) continue;
                next[k] = new ClanTownRaid { Town = t, Next = now + every };
                int orcs = r.NextInt(DiplomacyRules.OrcRaidLeast, DiplomacyRules.OrcRaidMost + 1);
                Entity raid = TownRaids.Start(em, t, orcs, now);
                TownRaid tr = em.GetComponentData<TownRaid>(raid);
                tr.ArriveAt = now + dist / Combat.RaiderSpeed; // do acampamento do clã, não do de H1-1
                em.SetComponentData(raid, tr);
                return;
            }
        }

        /// <summary>
        /// Os guardas do acampamento do clã, com a área carregada (até 4, dos guerreiros); com todos
        /// caídos, quem fica 30 s no totem o derruba e o acampamento acaba. Sem acampamento nenhum,
        /// a regra de H1-3 volta (outro bando em 12 a 18 dias).
        /// </summary>
        static void Guards(EntityManager em, Entity e, double now)
        {
            ClanCamp c = em.GetComponentData<ClanCamp>(e);
            VoxelReader w = VoxelReader.Create(em);
            if (!w.IsLoaded(c.Center))
            {
                // Longe de todos: os guardas voltam a ser números.
                using var q0 = em.CreateEntityQuery(typeof(EventOrc), typeof(Raider));
                using var all0 = q0.ToEntityArray(Allocator.Temp);
                foreach (Entity o in all0) if (em.GetComponentData<EventOrc>(o).Kind == EventOrcKind.ClanGuard) em.DestroyEntity(o);
                return;
            }
            int have = 0;
            using (var q = em.CreateEntityQuery(typeof(EventOrc), typeof(Raider)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity o in all)
                {
                    EventOrc eo = em.GetComponentData<EventOrc>(o);
                    if (eo.Kind == EventOrcKind.ClanGuard && eo.Clan == c.Clan) have++;
                }
            int want = math.min(WorldEventRules.ClanGuards, c.Warriors);
            RaidSystem raids = em.World.GetExistingSystemManaged<RaidSystem>();
            if (have < want && raids != null && !c.BandOut && now - c.TotemAt > 60.0)
            {
                if (Nav.TryStandNear(ref w, c.Center.xz, c.Center.y, 8, out int3 feet))
                    for (int i = have; i < want; i++)
                    {
                        Entity o = raids.Spawn(feet, RaiderKind.Raider);
                        em.AddComponentData(o, new EventOrc { Kind = EventOrcKind.ClanGuard, Clan = c.Clan });
                    }
                return;
            }
            if (have > 0 && c.Warriors > 0) { c.TotemWork = 0f; em.SetComponentData(e, c); return; }
            // Ninguém de guarda: alguém da vila no totem o derruba (30 s somados).
            bool at = VillageNear(em, VillagerBody.Centre(c.Center), 3f);
            if (!at) return;
            c.TotemWork += (float)math.clamp(now - (c.TotemAt > 0 ? c.TotemAt : now), 0.0, 2.0);
            c.TotemAt = now;
            if (c.TotemWork >= WorldEventRules.ClanTotemSeconds) { Destroy(em, e, now); return; }
            em.SetComponentData(e, c);
        }

        /// <summary>O acampamento do clã destruído (testes e o totem derrubado).</summary>
        public static void Destroy(EntityManager em, Entity e, double now)
        {
            ClanCamp c = em.GetComponentData<ClanCamp>(e);
            c.Cleared = true;
            em.SetComponentData(e, c);
            DynamicBuffer<ClanPact> pacts = WorldEvents.Buffer<ClanPact>(em);
            pacts.Clear();
            ColonyLog.Post(em, "O acampamento do clã foi destruído.", MessageKind.Goal, c.Center);
            // Sem nenhum acampamento agora: a regra de H1-3 (outro bando em 12 a 18 dias) volta a valer.
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<OrcCamp>(colony))
            {
                OrcCamp main = em.GetComponentData<OrcCamp>(colony);
                if (main.Cleared && main.ReturnAt <= 0)
                {
                    var r = new Random(math.max(1u, math.hash(new int2(c.Clan, (int)(now / 60.0)))));
                    main.ReturnAt = now + r.NextFloat(CampRules.ReturnMinDays, CampRules.ReturnMaxDays) * WorldTime.DayLength;
                    em.SetComponentData(colony, main);
                }
            }
        }
    }
}
