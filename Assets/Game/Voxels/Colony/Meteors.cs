using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Quem levou o que havia numa cratera.</summary>
    public enum CraterTaker : byte { Nobody, Orcs, Town, Village }

    /// <summary>
    /// Uma queda da chuva de meteoros (H4-7): onde cai e quando, a cratera (cavada quando a área
    /// carrega), o ferro-do-céu que resta, o estilhaço, e a corrida (o bando orc, o grupo vizinho).
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct MeteorCrater : IBufferElementData
    {
        public int2 Column;
        public float Radius;
        /// <summary>De qual chuva (o número do evento): a corrida e o fim do evento olham só as da chuva de agora.</summary>
        public int Shower;
        public double FallAt;
        public bool Fallen, Carved, Lake;
        /// <summary>Blocos de ferro-do-céu no começo e os que restam; o estilhaço (1 em cada 2) e se ainda está no chão.</summary>
        public int OreStart, Ore;
        public bool Shard, ShardLying;
        /// <summary>O chão da cratera depois de cavada (y do fundo); o chão do gerador no meio (achado uma vez).</summary>
        public int Bottom, GroundY;
        public bool HasY;
        /// <summary>O bando orc a caminho (0: nenhum) e o grupo vizinho (o mercador e os guardas).</summary>
        public double OrcsAt, TownAt;
        public Entity Town;
        public bool OrcsDone, TownDone, OrcsHere;
        /// <summary>Os vizinhos chegaram com gente da vila lá: o jogador escolhe ceder, dividir ou tomar.</summary>
        public bool Contest;
        public CraterTaker Taken;
    }

    /// <summary>Um bloco de ferro-do-céu de uma cratera (para o que resta, e para quem o leva).</summary>
    [InternalBufferCapacity(0)]
    public struct MeteorOre : IBufferElementData
    {
        public int Crater;
        public int3 Cell;
    }

    /// <summary>O que o jogador escolhe quando os vizinhos chegam à cratera com a gente dele lá.</summary>
    public enum CraterChoice : byte { Cede, Divide, Take }

    /// <summary>A chuva de meteoros (H4-7, evento 5): só da base; a única dos eventos na Pacífica.</summary>
    public static class Meteors
    {
        const double Hour = WorldTime.DayLength / 24.0;

        public static DynamicBuffer<MeteorCrater> Craters(EntityManager em) => WorldEvents.Buffer<MeteorCrater>(em);
        public static DynamicBuffer<MeteorOre> Ores(EntityManager em) => WorldEvents.Buffer<MeteorOre>(em);

        static void Put(EntityManager em, int index, in MeteorCrater c)
        {
            DynamicBuffer<MeteorCrater> craters = Craters(em);
            craters[index] = c;
        }

        public static bool HasStarBlade(EntityManager em, Entity v) =>
            em.HasComponent<Equipment>(v) && em.GetComponentData<Equipment>(v).StarBlade;

        /// <summary>Quantas caem pelo tamanho do mundo (Pequeno 3, Médio 4 ou 5, Grande 5 ou 6).</summary>
        public static int CountFor(WorldSize size, ref Random r) => size switch
        {
            WorldSize.Medium => r.NextInt(WorldEventRules.MeteorsMediumMin, WorldEventRules.MeteorsMediumMax + 1),
            WorldSize.Large => r.NextInt(WorldEventRules.MeteorsLargeMin, WorldEventRules.MeteorsLargeMax + 1),
            _ => WorldEventRules.MeteorsSmall,
        };

        /// <summary>Os lugares de que as quedas ficam longe: o estandarte, os postos e cidades do jogador e as vilas vizinhas.</summary>
        public static List<float2> Keep(EntityManager em)
        {
            var list = new List<float2> { (float2)Banners.HomeCell(em).xz };
            using (var q = em.CreateEntityQuery(typeof(Settlement)))
            using (var all = q.ToComponentDataArray<Settlement>(Allocator.Temp))
                foreach (Settlement s in all)
                    if (s.Kind != SettlementKind.Ruin && !s.Centre.Equals(int3.zero)) list.Add((float2)s.Centre.xz);
            using (var q = em.CreateEntityQuery(typeof(Town)))
            using (var all = q.ToComponentDataArray<Town>(Allocator.Temp))
                foreach (Town t in all) list.Add((float2)t.Location);
            return list;
        }

        public static float Nearest(List<float2> spots, float2 p)
        {
            float best = float.MaxValue;
            foreach (float2 s in spots) best = math.min(best, math.distance(s, p));
            return best;
        }

        /// <summary>Os sinais: as quedas sorteadas (lugar, raio, minério, estilhaço) e a noite delas.</summary>
        public static bool Prepare(EntityManager em, double now)
        {
            WorldEventState s = WorldEvents.Of(em);
            Random r = WorldEvents.Roll(em, s.Count, 0x3E7E0u);
            int2 world = WorldEvents.WorldSizeInVoxels(em);
            int n = CountFor(WorldSizes.OfVoxels(world), ref r);
            List<float2> keep = Keep(em);
            DynamicBuffer<MeteorCrater> craters = Craters(em);
            float margin = math.min(40f, math.cmin((float2)world) * 0.1f);
            for (int i = 0; i < n; i++)
            {
                float2 at = default;
                bool found = false;
                for (int tries = 0; tries < 96 && !found; tries++)
                {
                    at = new float2(r.NextFloat(margin, world.x - margin), r.NextFloat(margin, world.y - margin));
                    if (Nearest(keep, at) < WorldEventRules.MeteorKeepAway) continue;
                    bool apart = true;
                    foreach (MeteorCrater c in craters) if (!c.Fallen && math.distance((float2)c.Column, at) < 2f * WorldEventRules.CraterMax + 8f) apart = false;
                    found = apart;
                }
                if (!found) continue;
                craters = Craters(em);
                int ore = r.NextInt(WorldEventRules.OreMin, WorldEventRules.OreMax + 1);
                craters.Add(new MeteorCrater
                {
                    Column = (int2)math.floor(at), Radius = r.NextFloat(WorldEventRules.CraterMin, WorldEventRules.CraterMax),
                    OreStart = ore, Ore = ore, Shard = r.NextInt(WorldEventRules.ShardOneIn) == 0, FallAt = -1, Shower = s.Count,
                });
            }
            craters = Craters(em);
            int added = 0;
            foreach (MeteorCrater c in craters) if (!c.Fallen) added++;
            if (added == 0) return false;
            // A noite da queda: a das 22 h do dia em que os sinais acabam.
            double signsEnd = s.EventAt;
            double night = math.floor(signsEnd / WorldTime.DayLength) * WorldTime.DayLength + WorldEventRules.FallFromHour * Hour;
            if (night < signsEnd) night += WorldTime.DayLength;
            s = WorldEvents.Of(em);
            s.EventAt = night;
            float2 banner = (float2)Banners.HomeCell(em).xz;
            float best = float.MaxValue;
            for (int i = 0; i < craters.Length; i++)
            {
                MeteorCrater c = craters[i];
                if (c.Fallen) continue;
                c.FallAt = night + r.NextFloat(0f, WorldEventRules.FallHours) * Hour;
                craters[i] = c;
                float d = math.distance((float2)c.Column, banner);
                if (d < best) { best = d; s.Where = (float2)c.Column; }
            }
            WorldEvents.Set(em, s);
            return true;
        }

        /// <summary>Sinais: as estrelas cadentes (desenho: pendência). Nada de regra.</summary>
        public static void Signs(EntityManager em, double now, bool newHour, bool newDay) { }

        public static void Start(EntityManager em, double now)
        {
            ColonyLog.Post(em, "Começou a chuva de meteoros: riscos de luz cortam o céu.", MessageKind.Danger);
        }

        /// <summary>A noite: cada queda no seu momento; acaba quando todas caíram.</summary>
        public static bool During(EntityManager em, double now)
        {
            DynamicBuffer<MeteorCrater> craters = Craters(em);
            bool all = true;
            for (int i = 0; i < craters.Length; i++)
            {
                MeteorCrater c = craters[i];
                if (c.Fallen || c.FallAt < 0) continue;
                if (now < c.FallAt) { all = false; continue; }
                Fall(em, i, c.FallAt);
                craters = Craters(em);
            }
            return all;
        }

        /// <summary>Uma queda: vista de qualquer lugar (a região, não o ponto); a corrida começa.</summary>
        static void Fall(EntityManager em, int index, double at)
        {
            DynamicBuffer<MeteorCrater> craters = Craters(em);
            MeteorCrater c = craters[index];
            c.Fallen = true;
            // A vila vizinha mais perto manda o mercador e os guardas, em 3 dias.
            Entity town = NearestTown(em, (float2)c.Column);
            if (town != Entity.Null) { c.Town = town; c.TownAt = at + WorldEventRules.TownDays * WorldTime.DayLength; }
            craters[index] = c;
            int2 region = Regions.Of(c.Column);
            int2 mid = Regions.Centre(region);
            ColonyLog.Post(em, $"Queda vista: na região {Direction(em, mid)}. É preciso ir achar.", MessageKind.Goal,
                new int3(mid.x, TerrainGenerator.SurfaceHeight(mid.x, mid.y, VoxelWorldBootstrap.TerrainContextOf(em)) + 1, mid.y));
        }

        static string Direction(EntityManager em, int2 p) => WorldEvents.Direction(em, p);

        static Entity NearestTown(EntityManager em, float2 p)
        {
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            using var q = em.CreateEntityQuery(typeof(Town));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Town t = em.GetComponentData<Town>(e);
                if (em.HasComponent<TownDiplomacy>(e))
                {
                    TownDiplomacy d = em.GetComponentData<TownDiplomacy>(e);
                    if (d.Destroyed) continue;
                }
                float dist = math.distance((float2)t.Location, p);
                if (dist < bestD) { bestD = dist; best = e; }
            }
            return best;
        }

        /// <summary>A noite acabou: o ferro-do-céu existe (as receitas aparecem); o bando orc sai para a cratera mais perto dele.</summary>
        public static void End(EntityManager em, double now)
        {
            WorldEventState s = WorldEvents.Of(em);
            bool first = !s.SkyIron;
            s.SkyIron = true;
            WorldEvents.Set(em, s);
            if (first) ColonyLog.Post(em, "Ferro-do-céu: o ferreiro já sabe fundir o minério das crateras; o Engenheiro, montar um astrolábio.", MessageKind.Goal);
            // Na Pacífica a corrida é só com os vizinhos.
            if (WorldEvents.Peaceful(em)) return;
            if (!OrcBase(em, out float2 camp)) return;
            DynamicBuffer<MeteorCrater> craters = Craters(em);
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < craters.Length; i++)
            {
                if (!craters[i].Fallen || craters[i].OrcsDone || craters[i].OrcsAt > 0 || craters[i].Shower != WorldEvents.Of(em).Count) continue;
                float d = math.distance((float2)craters[i].Column, camp);
                if (d < bestD) { bestD = d; best = i; }
            }
            if (best < 0) return;
            MeteorCrater c = craters[best];
            c.OrcsAt = c.FallAt + WorldEventRules.OrcDays * WorldTime.DayLength;
            craters[best] = c;
        }

        /// <summary>O acampamento orc mais perto que existe (o de H1-1 ou o do clã).</summary>
        static bool OrcBase(EntityManager em, out float2 at)
        {
            at = default;
            bool any = false;
            if (OrcCamps.Has(em, out _, out OrcCamp camp)) { at = (float2)camp.Location; any = true; }
            if (Migration.ClanCamp(em, out ClanCamp clan) && (!any)) { at = (float2)clan.Location; any = true; }
            return any;
        }

        /// <summary>O que ficou: as crateras; o evento acaba quando a corrida se resolveu.</summary>
        public static bool Remains(EntityManager em, double now)
        {
            int shower = WorldEvents.Of(em).Count;
            foreach (MeteorCrater c in Craters(em))
            {
                if (!c.Fallen || c.Shower != shower) continue;
                if ((c.OrcsAt > 0 && !c.OrcsDone) || (c.TownAt > 0 && !c.TownDone) || c.Contest) return false;
            }
            return true;
        }

        public static string AfterLine(EntityManager em, double now)
        {
            double next = double.MaxValue;
            foreach (MeteorCrater c in Craters(em))
            {
                if (c.OrcsAt > 0 && !c.OrcsDone) next = math.min(next, c.OrcsAt);
                if (c.TownAt > 0 && !c.TownDone) next = math.min(next, c.TownAt);
            }
            if (next == double.MaxValue) return "Crateras: a corrida acabou";
            return $"Crateras: outros chegam em {WorldEvents.DaysTo(now, next)} d";
        }

        // ------------------------------------------------------------------ todo segundo

        /// <summary>As crateras cavadas quando a área carrega, e a corrida (o bando orc, os vizinhos).</summary>
        public static void Watch(EntityManager em, double now)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<MeteorCrater>(colony)) return;
            DynamicBuffer<MeteorCrater> craters = Craters(em);
            if (craters.Length == 0) return;
            VoxelReader w = VoxelReader.Create(em);
            for (int i = 0; i < Craters(em).Length; i++)
            {
                MeteorCrater c = Craters(em)[i];
                if (!c.Fallen) continue;
                if (!c.Carved && !c.HasY) { c.GroundY = TerrainGenerator.SurfaceHeight(c.Column.x, c.Column.y, VoxelWorldBootstrap.TerrainContextOf(em)); c.HasY = true; Put(em, i, c); }
                if (!c.Carved && Loaded(ref w, c)) { Carve(em, i, ref w); w = VoxelReader.Create(em); c = Craters(em)[i]; }
                if (c.OrcsAt > 0 && !c.OrcsDone && now >= c.OrcsAt) OrcsArrive(em, i, now);
                c = Craters(em)[i];
                if (c.TownAt > 0 && !c.TownDone && now >= c.TownAt && !c.Contest) TownArrives(em, i, now);
                c = Craters(em)[i];
                // A gente da vila foi embora com os vizinhos lá: eles levam o que havia.
                if (c.Contest && !PlayerAt(em, c)) { Hand(em, i, CraterTaker.Town); ResolveTown(em, i, gain: true); }
            }
        }

        /// <summary>A cratera inteira carregada: a coluna do meio e as quatro beiras, no chão de cada uma.</summary>
        static bool Loaded(ref VoxelReader w, in MeteorCrater c)
        {
            int r = (int)math.ceil(c.Radius) + WorldEventRules.BurnReach;
            int y = c.GroundY;
            foreach (int2 d in new[] { int2.zero, new int2(r, 0), new int2(-r, 0), new int2(0, r), new int2(0, -r) })
            {
                int2 col = c.Column + d;
                if (!w.IsLoaded(new int3(col.x, y, col.y)) || !w.IsLoaded(new int3(col.x, y + 12, col.y)) || !w.IsLoaded(new int3(col.x, y - 8, col.y))) return false;
            }
            return true;
        }

        /// <summary>O topo do chão natural numa coluna carregada (−9999: nenhum).</summary>
        static int GroundTop(ref VoxelReader w, int2 col, int around)
        {
            for (int y = around + 24; y >= around - 32; y--)
            {
                int3 v = new int3(col.x, y, col.y);
                if (!w.IsLoaded(v)) continue;
                if (Exploration.IsNaturalGround(w.Block(v))) return y;
            }
            return -9999;
        }

        /// <summary>
        /// A cratera no chão: raio 4 a 6, fundura 3, a madeira num raio de 4 em volta queimada (pelo
        /// ponto único do fogo), o nódulo de ferro-do-céu no fundo e, em 1 de cada 2, o estilhaço.
        /// O que os outros já levaram não vem. Na água, a cratera vira lagoa.
        /// </summary>
        static void Carve(EntityManager em, int index, ref VoxelReader w)
        {
            MeteorCrater c = Craters(em)[index];
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            TerrainColumn mid = TerrainGenerator.Column(c.Column.x, c.Column.y, ctx);
            int top = GroundTop(ref w, c.Column, mid.Surface);
            if (top < -9000) top = mid.Surface;
            int r = (int)math.ceil(c.Radius);
            int reach = r + WorldEventRules.BurnReach;
            int bottom = top - WorldEventRules.CraterDepth;
            for (int dz = -reach; dz <= reach; dz++)
            for (int dx = -reach; dx <= reach; dx++)
            {
                int2 col = c.Column + new int2(dx, dz);
                float dist = math.length(new float2(dx, dz));
                int colTop = GroundTop(ref w, col, top);
                if (colTop < -9000) continue;
                // A madeira em volta (e dentro) queima; o resto do que está de pé na cratera some.
                for (int y = colTop + 1; y <= colTop + 18; y++)
                {
                    int3 v = new int3(col.x, y, col.y);
                    ushort b = w.Block(v);
                    if (b == BlockIds.Air) continue;
                    if (Lava.Burns(b))
                    {
                        VoxelWorldBootstrap.RequestEdit(em, v, BlockIds.Air);
                        Fire.Burned(em, v, b, default, false);
                    }
                    else if (dist <= c.Radius && (Lava.Withers(b) || BlockIds.IsSwampPlant(b))) VoxelWorldBootstrap.RequestEdit(em, v, BlockIds.Air);
                }
                if (dist > c.Radius) continue;
                float k = 1f - (dist / c.Radius) * (dist / c.Radius);
                int floor = math.min(colTop, top - (int)math.round(WorldEventRules.CraterDepth * k));
                for (int y = floor + 1; y <= colTop; y++)
                {
                    int3 v = new int3(col.x, y, col.y);
                    if (Exploration.IsNaturalGround(w.Block(v))) VoxelWorldBootstrap.RequestEdit(em, v, BlockIds.Air);
                }
                if (dx == 0 && dz == 0) bottom = floor;
            }
            // O nódulo de ferro-do-céu, no fundo (o que resta).
            int3 core = new int3(c.Column.x, bottom, c.Column.y);
            DynamicBuffer<MeteorOre> ores = Ores(em);
            int placed = 0;
            foreach (int3 d in NoduleOffsets)
            {
                if (placed >= c.Ore) break;
                int3 cell = core + d;
                VoxelWorldBootstrap.RequestEdit(em, cell, BlockIds.SkyIron);
                ores = Ores(em);
                ores.Add(new MeteorOre { Crater = index, Cell = cell });
                placed++;
            }
            c.Ore = placed;
            // Na água: a cratera vira lagoa (a água do rio ou do mar enche até onde estava).
            if (mid.HasWater)
            {
                c.Lake = true;
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (dx * dx + dz * dz > c.Radius * c.Radius) continue;
                    for (int y = bottom + 1; y <= mid.WaterTop; y++)
                        VoxelWorldBootstrap.RequestWater(em, new int3(c.Column.x + dx, y, c.Column.y + dz), Water.Max);
                }
            }
            if (c.Shard)
            {
                StockpileOps.Drop(em, Item.StarShard, 1, core + new int3(0, 1, 0));
                c.ShardLying = true;
                c.Shard = false;
            }
            c.Carved = true;
            c.Bottom = bottom;
            DynamicBuffer<MeteorCrater> craters = Craters(em);
            craters[index] = c;
        }

        /// <summary>A forma do nódulo: do meio do fundo para os lados e para baixo (até 12).</summary>
        static readonly int3[] NoduleOffsets =
        {
            new int3(0, 0, 0), new int3(1, 0, 0), new int3(-1, 0, 0), new int3(0, 0, 1), new int3(0, 0, -1), new int3(0, -1, 0),
            new int3(1, 0, 1), new int3(-1, 0, -1), new int3(1, -1, 0), new int3(-1, -1, 0), new int3(0, -1, 1), new int3(0, -1, -1),
        };

        /// <summary>Um bloco de ferro-do-céu minerado (chamado da mineração): conta para o que resta.</summary>
        public static void OreMined(EntityManager em, int3 cell)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<MeteorOre>(colony)) return;
            DynamicBuffer<MeteorOre> ores = Ores(em);
            for (int i = ores.Length - 1; i >= 0; i--)
            {
                if (!ores[i].Cell.Equals(cell)) continue;
                int k = ores[i].Crater;
                ores.RemoveAt(i);
                DynamicBuffer<MeteorCrater> craters = Craters(em);
                if (k < craters.Length)
                {
                    MeteorCrater c = craters[k];
                    c.Ore = math.max(0, c.Ore - 1);
                    if (c.Ore == 0 && c.Taken == CraterTaker.Nobody) c.Taken = CraterTaker.Village;
                    craters[k] = c;
                }
                return;
            }
        }

        /// <summary>Alguém da vila de pé a até 24 da cratera.</summary>
        public static bool PlayerAt(EntityManager em, in MeteorCrater c)
        {
            float2 at = (float2)c.Column + 0.5f;
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (em.GetComponentData<Villager>(v).IsTrader || em.HasComponent<Travelling>(v) || em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v)) continue;
                if (math.distance(em.GetComponentData<VillagerBody>(v).Position.xz, at) <= WorldEventRules.ContestReach) return true;
            }
            return false;
        }

        static bool Left(in MeteorCrater c) => c.Ore > 0 || c.ShardLying || (!c.Carved && (c.Ore > 0 || c.Shard));

        /// <summary>
        /// O bando orc chega (2 dias): sem ninguém da vila lá, leva o minério (Suprimento +20) e a
        /// cratera fica vazia; com gente da vila lá e a área carregada, é encontro.
        /// </summary>
        static void OrcsArrive(EntityManager em, int index, double now)
        {
            MeteorCrater c = Craters(em)[index];
            c.OrcsDone = true;
            Put(em, index, c);
            if (!Left(c)) return;
            VoxelReader w = VoxelReader.Create(em);
            int3 spot = new int3(c.Column.x, c.Carved ? c.Bottom + 1 : WorldEvents.Cell(em, (float2)c.Column).y, c.Column.y);
            RaidSystem raids = em.World.GetExistingSystemManaged<RaidSystem>();
            if (PlayerAt(em, c) && raids != null && w.IsLoaded(spot))
            {
                // A luta: três orcs na beira da cratera.
                int3 rim = spot + new int3((int)math.ceil(c.Radius) + 2, 0, 0);
                if (!Nav.TryStandNear(ref w, rim.xz, rim.y + 3, 6, out int3 feet)) feet = spot;
                for (int i = 0; i < WorldEventRules.OrcBand; i++)
                {
                    Entity o = raids.Spawn(feet, RaiderKind.Raider);
                    em.AddComponentData(o, new EventOrc { Kind = EventOrcKind.Meteor, Index = index });
                }
                c = Craters(em)[index];
                c.OrcsHere = true;
                Put(em, index, c);
                ColonyLog.Attack(em, "Um bando orc chegou à cratera: a gente da vila está lá!", spot);
                return;
            }
            OrcsTake(em, index);
        }

        /// <summary>Os orcs levam o que havia: o minério e o estilhaço somem, o acampamento ganha 20 de Suprimento.</summary>
        public static void OrcsTake(EntityManager em, int index)
        {
            MeteorCrater c = Craters(em)[index];
            if (!Left(c)) return;
            Hand(em, index, CraterTaker.Orcs);
            if (OrcCamps.Has(em, out Entity colony, out OrcCamp camp))
            {
                OrcCamps.AddSupply(ref camp, WorldEventRules.OrcSupply);
                em.SetComponentData(colony, camp);
            }
            else Migration.AddClanSupply(em, WorldEventRules.OrcSupply);
            ColonyLog.Post(em, "Os orcs chegaram primeiro a uma cratera e levaram o ferro-do-céu.", MessageKind.Danger, WorldEvents.Cell(em, (float2)c.Column));
        }

        /// <summary>Os orcs da cratera venceram (ninguém da vila em pé por perto): levam o que há e somem (vão para casa).</summary>
        public static void OrcsLeave(EntityManager em, int index)
        {
            OrcsTake(em, index);
            using var q = em.CreateEntityQuery(typeof(EventOrc), typeof(Raider));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                EventOrc o = em.GetComponentData<EventOrc>(e);
                if (o.Kind != EventOrcKind.Meteor || o.Index != index) continue;
                Raider r = em.GetComponentData<Raider>(e);
                r.State = RaiderState.Gone;
                em.SetComponentData(e, r);
            }
            if (index >= 0 && index < Craters(em).Length)
            {
                MeteorCrater c = Craters(em)[index];
                c.OrcsHere = false;
                Put(em, index, c);
            }
        }

        /// <summary>O que há na cratera passa a quem chegou (os blocos somem, o estilhaço no chão some).</summary>
        static void Hand(EntityManager em, int index, CraterTaker who)
        {
            DynamicBuffer<MeteorOre> ores = Ores(em);
            VoxelReader w = VoxelReader.Create(em);
            var cells = new List<int3>();
            for (int i = ores.Length - 1; i >= 0; i--)
            {
                if (ores[i].Crater != index) continue;
                cells.Add(ores[i].Cell);
                ores.RemoveAt(i);
            }
            foreach (int3 cell in cells)
                if (!w.IsLoaded(cell) || w.Block(cell) == BlockIds.SkyIron) VoxelWorldBootstrap.RequestEdit(em, cell, BlockIds.Stone);
            MeteorCrater c = Craters(em)[index];
            RemoveShard(em, c);
            c = Craters(em)[index];
            c.Ore = 0;
            c.Shard = false;
            c.ShardLying = false;
            c.Contest = false;
            c.Taken = who;
            Put(em, index, c);
        }

        static void RemoveShard(EntityManager em, in MeteorCrater c)
        {
            if (!c.ShardLying) return;
            float2 at = (float2)c.Column + 0.5f;
            var gone = new List<Entity>();
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    GroundItem g = em.GetComponentData<GroundItem>(e);
                    if (g.Item == Item.StarShard && math.distance(((float3)g.Cell).xz, at) <= c.Radius + 2f) gone.Add(e);
                }
            foreach (Entity e in gone) em.DestroyEntity(e);
        }

        /// <summary>
        /// Os vizinhos chegam (3 dias): sem ninguém da vila lá, levam o que houver e ganham
        /// prosperidade; com gente da vila lá, o jogador escolhe (ceder, dividir, tomar).
        /// </summary>
        static void TownArrives(EntityManager em, int index, double now)
        {
            MeteorCrater c = Craters(em)[index];
            if (!Left(c) || c.Town == Entity.Null || !em.Exists(c.Town)) { c.TownDone = true; Put(em, index, c); return; }
            string name = em.GetComponentData<Town>(c.Town).Name.ToString();
            if (PlayerAt(em, c))
            {
                c.Contest = true;
                Put(em, index, c);
                Alerts.Warn(em, $"O mercador e os guardas de {name} chegaram à cratera com a nossa gente lá: ceder (relação +{WorldEventRules.CedeRelation:0.00}), dividir (metade para cada) ou tomar (relação {WorldEventRules.TakeRelation:0.00}).",
                    WorldEvents.Cell(em, (float2)c.Column));
                return;
            }
            Hand(em, index, CraterTaker.Town);
            ResolveTown(em, index, gain: true);
            ColonyLog.Post(em, $"{name} chegou primeiro a uma cratera e levou o ferro-do-céu.", MessageKind.Trade, WorldEvents.Cell(em, (float2)c.Column));
        }

        static void ResolveTown(EntityManager em, int index, bool gain)
        {
            MeteorCrater c = Craters(em)[index];
            c.TownDone = true;
            c.Contest = false;
            Put(em, index, c);
            if (!gain || c.Town == Entity.Null || !em.Exists(c.Town)) return;
            Town t = em.GetComponentData<Town>(c.Town);
            t.Prosperity = math.saturate(t.Prosperity + WorldEventRules.TownProsperity);
            em.SetComponentData(c.Town, t);
        }

        /// <summary>Crateras com os vizinhos esperando a escolha do jogador.</summary>
        public static List<int> Contests(EntityManager em)
        {
            var list = new List<int>();
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<MeteorCrater>(colony)) return list;
            DynamicBuffer<MeteorCrater> craters = Craters(em);
            for (int i = 0; i < craters.Length; i++) if (craters[i].Contest) list.Add(i);
            return list;
        }

        /// <summary>A escolha na cratera: ceder (+0,05), dividir (metade do minério para cada, sem efeito) ou tomar (−0,20).</summary>
        public static bool Choose(EntityManager em, int index, CraterChoice choice)
        {
            DynamicBuffer<MeteorCrater> craters = Craters(em);
            if (index < 0 || index >= craters.Length || !craters[index].Contest) return false;
            MeteorCrater c = craters[index];
            Entity town = c.Town;
            switch (choice)
            {
                case CraterChoice.Cede:
                    Hand(em, index, CraterTaker.Town);
                    if (em.Exists(town)) Diplomacy.Change(em, town, WorldEventRules.CedeRelation);
                    ResolveTown(em, index, gain: true);
                    break;
                case CraterChoice.Divide:
                {
                    // Metade dos blocos que restam vão com eles (os de cima primeiro); o estilhaço fica.
                    DynamicBuffer<MeteorOre> ores = Ores(em);
                    var mine = new List<int>();
                    for (int i = 0; i < ores.Length; i++) if (ores[i].Crater == index) mine.Add(i);
                    int give = mine.Count / 2;
                    VoxelReader w = VoxelReader.Create(em);
                    for (int k = mine.Count - 1, n = 0; k >= 0 && n < give; k--, n++)
                    {
                        int3 cell = ores[mine[k]].Cell;
                        if (!w.IsLoaded(cell) || w.Block(cell) == BlockIds.SkyIron) VoxelWorldBootstrap.RequestEdit(em, cell, BlockIds.Stone);
                        ores = Ores(em);
                        ores.RemoveAt(mine[k]);
                    }
                    c = Craters(em)[index];
                    c.Ore = math.max(0, c.Ore - give);
                    c.Contest = false;
                    Put(em, index, c);
                    ResolveTown(em, index, gain: true);
                    break;
                }
                default:
                    if (em.Exists(town)) Diplomacy.Change(em, town, WorldEventRules.TakeRelation);
                    ResolveTown(em, index, gain: false);
                    break;
            }
            return true;
        }
    }
}
