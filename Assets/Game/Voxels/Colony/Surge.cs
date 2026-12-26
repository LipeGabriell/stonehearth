using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// O surto de corrupção em números (H4-7, evento 2). Com o coração vivo: o raio de antes (o pulso
    /// dos sinais é em volta dele), surto e volta, a madeira morta (até onde chegou). Com o coração
    /// morto: a semente (lugar, chão, raio, nascimento, o trabalho do machado, a vila que pede ajuda)
    /// e, deixada 15 dias, o coração que nasce dela (Heart, raízes e chãos: salvos aqui, porque não
    /// vêm mais da semente do mundo).
    /// </summary>
    public struct SurgeState : IComponentData
    {
        public bool Seed;
        public float BaseRadius;
        public bool Surging, Receding, EndNow;
        public float Withered;
        public int PulseDay;
        // A semente.
        public float2 SeedAt;
        public int SeedBase;
        public float SeedRadius;
        public bool SeedCore, SeedAlive, SeedOrdered, SeedInForest;
        public double SeedBorn, SeedWorkAt;
        public float SeedWork;
        public Entity SeedTown;
        // O coração que nasceu da semente.
        public bool HeartMoved;
        public int2 Heart, Root0, Root1, Root2;
        public int HeartBase, RootBase0, RootBase1, RootBase2;
    }

    /// <summary>Uma célula do mapa (8 × 8) de rio contaminado rio abaixo da mancha em surto.</summary>
    [InternalBufferCapacity(0)]
    public struct ContaminatedCell : IBufferElementData
    {
        public int Index;
    }

    /// <summary>O surto de corrupção (H4-7, evento 2): pede o pântano (H4-4).</summary>
    public static class Surge
    {
        /// <summary>O índice da tarefa de corte (CutCorruption) que é a semente.</summary>
        public const int SeedTask = -2;

        public static bool Has(EntityManager em) => em.HasComponent<SurgeState>(Colony.Ensure(em));

        public static SurgeState Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<SurgeState>(colony) ? em.GetComponentData<SurgeState>(colony) : default;
        }

        public static void Set(EntityManager em, in SurgeState s)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<SurgeState>(colony)) em.SetComponentData(colony, s);
            else em.AddComponentData(colony, s);
        }

        public static bool Surging(EntityManager em) => Has(em) && Of(em).Surging;
        public static bool SeedAlive(EntityManager em) => Has(em) && Of(em).SeedAlive;
        public static bool SeedMode(EntityManager em) => Has(em) && Of(em).Seed;
        public static bool SeedOrdered(EntityManager em) => Has(em) && Of(em).SeedAlive && Of(em).SeedCore && Of(em).SeedOrdered;
        /// <summary>A neblina escurece e o fogo-fátuo some (sinais): o desenho é de outra frente.</summary>
        public static bool DarkFog(EntityManager em) => WorldEvents.In(em, WorldEventKind.Surge, WorldEventPhase.Signs) && !SeedMode(em);

        /// <summary>O afogado anda e caça na mancha; no surto, até 60 além da borda dela.</summary>
        public static bool MayRoam(in SwampSite site, float2 p, float beyond) =>
            Swamp.Blighted(site, p) || (beyond > 0f && site.Exists && math.distance(p, site.HeartCentre) <= site.Blight + beyond);

        // ------------------------------------------------------------------ o mapa que o gerador lê

        /// <summary>Copia para o mapa a madeira morta, a semente e o coração que nasceu dela.</summary>
        public static void ApplyTo(EntityManager em, ref SwampSite site)
        {
            if (!Has(em)) return;
            SurgeState s = Of(em);
            site.Withered = s.Withered;
            site.SeedAt = s.SeedAt;
            site.SeedBase = s.SeedBase;
            site.SeedBlight = s.SeedAlive ? s.SeedRadius : 0f;
            site.SeedCore = s.SeedAlive && s.SeedCore;
            if (!s.HeartMoved) return;
            site.HeartMoved = true;
            site.Heart = s.Heart;
            site.HeartBase = s.HeartBase;
            site.Roots.Clear();
            site.Roots.Add(s.Root0); site.Roots.Add(s.Root1); site.Roots.Add(s.Root2);
            site.RootBase.Clear();
            site.RootBase.Add(s.RootBase0); site.RootBase.Add(s.RootBase1); site.RootBase.Add(s.RootBase2);
        }

        public static bool SameDrawing(in SwampSite a, in SwampSite b)
        {
            if (a.Withered != b.Withered || !a.SeedAt.Equals(b.SeedAt) || a.SeedBlight != b.SeedBlight || a.SeedBase != b.SeedBase || a.SeedCore != b.SeedCore) return false;
            if (a.HeartMoved != b.HeartMoved || !a.Heart.Equals(b.Heart) || a.HeartBase != b.HeartBase) return false;
            if (a.Roots.Length != b.Roots.Length) return false;
            for (int i = 0; i < a.Roots.Length; i++) if (!a.Roots[i].Equals(b.Roots[i])) return false;
            return true;
        }

        /// <summary>O que o gerador desenha em blocos (a semente, o coração e as raízes) mudou de lugar ou apareceu.</summary>
        public static bool StructuresChanged(in SwampSite a, in SwampSite b) =>
            a.SeedCore != b.SeedCore || !a.SeedAt.Equals(b.SeedAt) || a.HeartMoved != b.HeartMoved || !a.Heart.Equals(b.Heart);

        /// <summary>A caixa a pôr em dia inclui a semente (a de antes e a de agora), os corações e a madeira morta.</summary>
        public static void Bounds(in SwampSite a, in SwampSite b, ref float2 lo, ref float2 hi)
        {
            float heart = WorldEventRules.SeedMax + SwampRules.RootDistance + 8f;
            if (a.SeedBlight > 0f || a.SeedCore) Grow(ref lo, ref hi, a.SeedAt, a.SeedBlight + 8f);
            if (b.SeedBlight > 0f || b.SeedCore) Grow(ref lo, ref hi, b.SeedAt, b.SeedBlight + 8f);
            if (a.HeartMoved != b.HeartMoved || !a.Heart.Equals(b.Heart)) { Grow(ref lo, ref hi, a.HeartCentre, heart); Grow(ref lo, ref hi, b.HeartCentre, heart); }
            if (b.Withered > 0f) Grow(ref lo, ref hi, b.HeartCentre, b.Withered + 4f);
        }

        static void Grow(ref float2 lo, ref float2 hi, float2 c, float r)
        {
            lo = math.min(lo, c - r);
            hi = math.max(hi, c + r);
        }

        /// <summary>O pedaço encosta na semente ou num dos corações (o velho e o novo): pede o gerador inteiro.</summary>
        public static bool NearStructures(in SwampSite a, in SwampSite b, int3 sub, int3 size)
        {
            float2 mid = (float2)(sub.xz * size.xz) + (float2)size.xz * 0.5f;
            float reach = size.x + SwampRules.RootDistance + SwampRules.RootJitter + 4f;
            return math.distance(mid, a.SeedAt) <= size.x + 4f || math.distance(mid, b.SeedAt) <= size.x + 4f
                || math.distance(mid, a.HeartCentre) <= reach || math.distance(mid, b.HeartCentre) <= reach;
        }

        // ------------------------------------------------------------------ o dia da mancha (SwampSystem)

        /// <summary>
        /// O dia da mancha durante o evento (chamado por Swamps.Day): nos sinais, a borda pulsa 2 para
        /// fora e para dentro; no surto, 4 por dia até 150 além do pântano; depois, recua 2 por dia até
        /// o teto. True quando o evento decidiu o raio do dia (o crescimento de sempre não conta).
        /// </summary>
        public static bool DayOfSurge(EntityManager em, ref SwampState s, in SwampSite site)
        {
            if (!Has(em) || s.HeartDead) return false;
            SurgeState g = Of(em);
            if (g.Seed) return false;
            WorldEventState w = WorldEvents.Of(em);
            if (w.Kind == WorldEventKind.Surge && w.Phase == WorldEventPhase.Signs)
            {
                g.PulseDay++;
                s.Radius = math.max(0f, g.BaseRadius + (g.PulseDay % 2 == 1 ? WorldEventRules.SurgePulse : -WorldEventRules.SurgePulse));
                Set(em, g);
                return true;
            }
            if (g.Surging)
            {
                s.Radius = math.min(Swamps.Cap(site) + WorldEventRules.SurgeBeyond, s.Radius + WorldEventRules.SurgeGrowth);
                g.Withered = math.max(g.Withered, s.Radius);
                Set(em, g);
                return true;
            }
            if (g.Receding)
            {
                float cap = Swamps.Cap(site);
                if (s.Radius > cap) { s.Radius = math.max(cap, s.Radius - WorldEventRules.SurgeRecede); return true; }
                g.Receding = false;
                Set(em, g);
            }
            return false;
        }

        // ------------------------------------------------------------------ os sinais

        public static bool Prepare(EntityManager em, double now)
        {
            WorldMap map = WorldEvents.Map(em);
            if (!map.Swamp.Exists) return false;
            Swamps.Place(em, now);
            SwampState swamp = Swamps.Of(em);
            SurgeState g = Of(em);
            WorldEventState w = WorldEvents.Of(em);
            g.EndNow = false;
            g.PulseDay = 0;
            if (!swamp.HeartDead)
            {
                g.Seed = false;
                g.BaseRadius = swamp.Radius;
                Set(em, g);
                w.Where = map.Swamp.HeartCentre;
                WorldEvents.Set(em, w);
                // O recado da bruxa: direto se já a visitaram; senão, por um morador da vila vizinha mais perto.
                string witch = Swamps.WitchName(swamp.WitchLook);
                bool visited = swamp.Taught != 0 || swamp.Shown != 0 || swamp.AntidotesSold > 0;
                Entity town = NearestTown(em, map.Swamp.Centre, float.MaxValue);
                string by = visited || town == Entity.Null ? $"{witch} manda dizer" : $"Um morador de {em.GetComponentData<Town>(town).Name} traz recado de {witch}";
                ColonyLog.Post(em, $"{by}: a mancha do pântano vai crescer mais que o normal. Cortar uma raiz segura o avanço.", MessageKind.Danger, WorldEvents.Cell(em, map.Swamp.HeartCentre));
                return true;
            }
            if (g.SeedAlive || (g.HeartMoved && !swamp.HeartDead)) return false;
            // A semente: num lugar do anel do meio, a pelo menos 300 da borda do berço.
            Random r = WorldEvents.Roll(em, w.Count, 0x5EEDu);
            int2 world = WorldEvents.WorldSizeInVoxels(em);
            float2 cradle = (float2)Banners.HomeCell(em).xz;
            float cradleRadius = 0f;
            float2 ring = new float2(WorldEventRules.SeedFromCradle, WorldEventRules.SeedFromCradle + math.cmin((float2)world) * 0.15f);
            if (map.HasPlan && WorldPlan.TryFind(map.Plan, PlaceKind.Cradle, out PlanPlace place))
            {
                cradle = place.Centre;
                cradleRadius = place.Radius;
                ring = WorldPlanRules.Ring(PlaceKind.Swamp, WorldSizes.OfVoxels(world));
                ring.x = math.max(ring.x, cradleRadius + WorldEventRules.SeedFromCradle);
                ring.y = math.max(ring.y, ring.x + 40f);
            }
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            float2 at = default;
            bool found = false;
            for (int tries = 0; tries < 64 && !found; tries++)
            {
                float a = r.NextFloat(0f, 2f * math.PI), d = r.NextFloat(ring.x, ring.y);
                at = cradle + new float2(math.cos(a), math.sin(a)) * d;
                if (math.any(at < 16f) || math.any(at > (float2)world - 16f)) continue;
                TerrainColumn col = TerrainGenerator.Column((int)at.x, (int)at.y, ctx);
                if (col.HasWater || col.Surface <= WorldMap.SeaLevel) continue;
                if (Meteors.Nearest(new List<float2> { (float2)Banners.HomeCell(em).xz }, at) < WorldEventRules.SeedFromCradle) continue;
                found = true;
            }
            if (!found) return false;
            int2 c = (int2)math.floor(at);
            g = new SurgeState
            {
                Seed = true, SeedAt = (float2)c + 0.5f, SeedBase = TerrainGenerator.SurfaceHeight(c.x, c.y, ctx), SeedRadius = WorldEventRules.SeedSignRadius,
                SeedAlive = true, SeedCore = false, SeedInForest = map.Forest.Exists && map.Forest.Contains(at),
                SeedTown = NearestTown(em, at, WorldEventRules.SeedHelpReach), Withered = g.Withered,
                HeartMoved = g.HeartMoved, Heart = g.Heart, HeartBase = g.HeartBase, Root0 = g.Root0, Root1 = g.Root1, Root2 = g.Root2,
                RootBase0 = g.RootBase0, RootBase1 = g.RootBase1, RootBase2 = g.RootBase2,
            };
            Set(em, g);
            w = WorldEvents.Of(em);
            w.Where = g.SeedAt;
            WorldEvents.Set(em, w);
            Swamps.Apply(em);
            return true;
        }

        static Entity NearestTown(EntityManager em, float2 p, float reach)
        {
            Entity best = Entity.Null;
            float bestD = reach;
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

        public static void Signs(EntityManager em, double now, bool newHour, bool newDay) { }

        // ------------------------------------------------------------------ o evento

        public static void Start(EntityManager em, double now)
        {
            SurgeState g = Of(em);
            if (!g.Seed)
            {
                SwampState s = Swamps.Of(em);
                s.Radius = g.BaseRadius;
                Swamps.Set(em, s);
                g.Surging = true;
                g.Receding = false;
                g.Withered = math.max(g.Withered, s.Radius);
                Set(em, g);
                Contaminate(em);
                Swamps.Apply(em);
                Alerts.Warn(em, $"Surto de corrupção: a mancha cresce {WorldEventRules.SurgeGrowth:0} blocos por dia por {WorldEventRules.SurgeDays:0} dias, além do teto. A água rio abaixo fica contaminada.",
                    WorldEvents.Cell(em, WorldEvents.Map(em).Swamp.HeartCentre));
                return;
            }
            g.SeedCore = true;
            g.SeedRadius = WorldEventRules.SeedRadius;
            g.SeedBorn = now;
            Set(em, g);
            Swamps.Apply(em);
            Alerts.Warn(em, $"Nasceu uma semente da corrupção {WorldEvents.Direction(em, g.SeedAt)}: {WorldEventRules.SeedSeconds:0} s de machado no núcleo acabam com ela; deixada {WorldEventRules.SeedHeartDays:0} dias, vira um coração.",
                WorldEvents.Cell(em, g.SeedAt));
            if (g.SeedTown != Entity.Null && em.Exists(g.SeedTown))
                ColonyLog.Post(em, $"{em.GetComponentData<Town>(g.SeedTown).Name} pede ajuda: a semente cresce perto deles (acabar com ela: relação +{WorldEventRules.SeedHelpRelation:0.00}).", MessageKind.Trade, WorldEvents.Cell(em, g.SeedAt));
        }

        /// <summary>O dia: a água contaminada acompanha a mancha; a semente cresce 1 (até 60) e, na floresta, o Favor cai 2.</summary>
        public static void Daily(EntityManager em, double now)
        {
            SurgeState g = Of(em);
            if (g.Surging) { Contaminate(em); return; }
            if (!g.Seed || !g.SeedAlive || !g.SeedCore) return;
            g.SeedRadius = math.min(WorldEventRules.SeedMax, g.SeedRadius + WorldEventRules.SeedGrowth);
            Set(em, g);
            Swamps.Apply(em);
            if (g.SeedInForest) AncientForests.Change(em, -WorldEventRules.SeedForestPerDay, "a semente da corrupção");
        }

        public static bool During(EntityManager em, double now, bool newHour)
        {
            SurgeState g = Of(em);
            WorldEventState w = WorldEvents.Of(em);
            if (!g.Seed)
            {
                if (Swamps.Of(em).HeartDead) return true; // o coração morreu no meio: acabou
                return g.EndNow || now >= w.EventAt + WorldEventRules.SurgeDays * WorldTime.DayLength;
            }
            if (!g.SeedAlive) return true;
            if (now >= g.SeedBorn + WorldEventRules.SeedHeartDays * WorldTime.DayLength) { BecomeHeart(em, now); return true; }
            return false;
        }

        public static void End(EntityManager em, double now)
        {
            SurgeState g = Of(em);
            if (g.Seed) return;
            g.Surging = false;
            g.Receding = true;
            g.EndNow = false;
            g.Withered = math.max(g.Withered, Swamps.Of(em).Radius);
            Set(em, g);
            Swamps.Apply(em);
            WorldEvents.Buffer<ContaminatedCell>(em).Clear();
            ColonyLog.Post(em, "O surto acabou: a mancha recua 2 blocos por dia até o tamanho de antes. As árvores que perderam as folhas ficaram secas.", MessageKind.Goal);
        }

        /// <summary>Depois do surto: até a mancha voltar ao teto. A semente não tem depois.</summary>
        public static bool Remains(EntityManager em, double now)
        {
            SurgeState g = Of(em);
            if (g.Seed) return true;
            return !g.Receding || Swamps.Of(em).HeartDead;
        }

        public static string EventLine(EntityManager em, double now)
        {
            SurgeState g = Of(em);
            WorldEventState w = WorldEvents.Of(em);
            if (!g.Seed) return $"Surto de corrupção: {WorldEvents.DaysTo(now, w.EventAt + WorldEventRules.SurgeDays * WorldTime.DayLength)} d";
            return $"Semente da corrupção: vira coração em {WorldEvents.DaysTo(now, g.SeedBorn + WorldEventRules.SeedHeartDays * WorldTime.DayLength)} d";
        }

        /// <summary>Uma raiz cortada no surto: ele acaba na hora.</summary>
        public static void RootCut(EntityManager em, double now)
        {
            if (!Surging(em)) return;
            SurgeState g = Of(em);
            g.EndNow = true;
            Set(em, g);
            ColonyLog.Post(em, "A raiz cortada segurou o surto: a mancha para de crescer.", MessageKind.Goal);
        }

        // ------------------------------------------------------------------ a água contaminada

        /// <summary>
        /// Os rios que nascem ou passam na mancha ficam contaminados rio abaixo por até 500 blocos (as
        /// células do mapa, pelo sentido da água).
        /// </summary>
        public static void Contaminate(EntityManager em)
        {
            DynamicBuffer<ContaminatedCell> cells = WorldEvents.Buffer<ContaminatedCell>(em);
            cells.Clear();
            WorldMap map = WorldEvents.Map(em);
            if (!map.IsCreated || !map.Downstream.IsCreated || !map.Swamp.Exists) return;
            SwampSite site = map.Swamp;
            float reach = site.Blight + 8f;
            int2 lo = WorldMap.CellOf(site.HeartCentre - reach), hi = WorldMap.CellOf(site.HeartCentre + reach);
            var seen = new HashSet<int>();
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                int2 c = new int2(x, z);
                if (!map.InBounds(c)) continue;
                int i = map.Index(c);
                if (!map.IsRiver(i) || !Swamp.Blighted(site, WorldMap.CellCentre(c))) continue;
                float walked = 0f;
                int j = i;
                while (j >= 0 && walked <= WorldEventRules.ContaminatedReach && seen.Count < 4096)
                {
                    if (map.IsSea(j)) break;
                    if (seen.Add(j)) cells.Add(new ContaminatedCell { Index = j });
                    j = map.Downstream[j];
                    walked += WorldMap.CellSize;
                }
            }
        }

        /// <summary>A água aqui está contaminada pelo surto (rio abaixo da mancha); a da própria mancha já é (Swamps.InBlight).</summary>
        public static bool Contaminated(EntityManager em, float2 at)
        {
            if (!Surging(em)) return false;
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<ContaminatedCell>(colony)) return false;
            DynamicBuffer<ContaminatedCell> cells = em.GetBuffer<ContaminatedCell>(colony);
            if (cells.Length == 0) return false;
            WorldMap map = WorldEvents.Map(em);
            if (!map.IsCreated) return false;
            int2 c = WorldMap.CellOf(at);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int2 n = c + new int2(dx, dz);
                if (!map.InBounds(n)) continue;
                int i = map.Index(n);
                foreach (ContaminatedCell k in cells) if (k.Index == i) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ a semente

        /// <summary>"Cortar a semente": quem pode cortar vai e corta (60 s de machado no núcleo).</summary>
        public static bool OrderSeedCut(EntityManager em, out string why)
        {
            why = null;
            SurgeState g = Of(em);
            if (!g.SeedAlive || !g.SeedCore) { why = "não há semente"; return false; }
            g.SeedOrdered = true;
            Set(em, g);
            return true;
        }

        /// <summary>Trabalho de machado na semente (somado de quem corta); true quando ela morre.</summary>
        public static bool WorkSeed(EntityManager em, float seconds, double now)
        {
            SurgeState g = Of(em);
            if (!g.SeedAlive || !g.SeedCore) return false;
            if (g.SeedWork > 0f && now - g.SeedWorkAt > SwampRules.CutKeptDays * WorldTime.DayLength) g.SeedWork = 0f;
            g.SeedWork += seconds;
            g.SeedWorkAt = now;
            Set(em, g);
            if (g.SeedWork < WorldEventRules.SeedSeconds) return false;
            KillSeed(em, now);
            return true;
        }

        /// <summary>A semente cortada: some, a mancha dela some; a vila que pediu ajuda +0,20; na floresta, +30.</summary>
        public static void KillSeed(EntityManager em, double now)
        {
            SurgeState g = Of(em);
            if (!g.SeedAlive) return;
            g.SeedAlive = false;
            g.SeedCore = false;
            g.SeedRadius = 0f;
            g.SeedOrdered = false;
            g.SeedWork = 0f;
            Set(em, g);
            Swamps.Apply(em);
            if (g.SeedTown != Entity.Null && em.Exists(g.SeedTown)) Diplomacy.Change(em, g.SeedTown, WorldEventRules.SeedHelpRelation);
            if (g.SeedInForest) AncientForests.Change(em, WorldEventRules.SeedForestKilled, "a semente da corrupção cortada");
            ColonyLog.Post(em, "A semente da corrupção foi cortada e sumiu.", MessageKind.Goal, WorldEvents.Cell(em, g.SeedAt));
        }

        /// <summary>
        /// Ninguém mexeu em 15 dias: a semente cria três raízes e vira um coração inteiro, com tudo de
        /// H4-4 (a mancha, as raízes que se cortam, os ingredientes, os afogados). O coração e as raízes
        /// passam a vir do jogo (salvos), não da semente do mundo.
        /// </summary>
        public static void BecomeHeart(EntityManager em, double now)
        {
            SurgeState g = Of(em);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int2 corner = (int2)math.floor(g.SeedAt) - 1;
            g.HeartMoved = true;
            g.Heart = corner;
            g.HeartBase = g.SeedBase;
            float2 centre = (float2)corner + SwampRules.HeartTrunk * 0.5f;
            uint h = math.hash(new float3(g.SeedAt, g.SeedBorn > 0 ? (float)(g.SeedBorn % 9973.0) : 1f));
            float turn = (h % 6283u) / 1000f;
            var roots = new int2[3];
            var bases = new int[3];
            for (int i = 0; i < 3; i++)
            {
                float a = turn + i * 2.0943951f;
                roots[i] = (int2)math.floor(centre + new float2(math.cos(a), math.sin(a)) * SwampRules.RootDistance);
                bases[i] = TerrainGenerator.SurfaceHeight(roots[i].x, roots[i].y, ctx);
            }
            g.Root0 = roots[0]; g.Root1 = roots[1]; g.Root2 = roots[2];
            g.RootBase0 = bases[0]; g.RootBase1 = bases[1]; g.RootBase2 = bases[2];
            float radius = g.SeedRadius;
            g.SeedAlive = false;
            g.SeedCore = false;
            g.SeedRadius = 0f;
            g.SeedOrdered = false;
            g.Seed = false;
            Set(em, g);
            SwampState s = Swamps.Of(em);
            s.HeartDead = false;
            s.HeartDiedAt = 0;
            s.HeartWork = 0f;
            s.HeartOrdered = false;
            s.GrowDays = 0;
            s.Radius = radius;
            s.StockSet = false;
            Swamps.Set(em, s);
            DynamicBuffer<SwampRoot> buffer = Swamps.Roots(em);
            buffer.Clear();
            for (int i = 0; i < 3; i++) buffer.Add(new SwampRoot { Index = i });
            Swamps.Apply(em);
            Alerts.Warn(em, "Ninguém cortou a semente: ela criou três raízes e virou um coração da corrupção. A mancha voltou a crescer.", WorldEvents.Cell(em, centre));
        }
    }
}
