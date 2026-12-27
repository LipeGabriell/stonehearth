using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números dos eventos mundiais (H4-7). Todo número de regra mora aqui.</summary>
    public static class WorldEventRules
    {
        // ------------------------------------------------------------ quando
        /// <summary>O primeiro evento só vem com a capital em Cidade, ou depois do dia 60.</summary>
        public const int FirstDay = 60;
        /// <summary>Entre o fim de um e o começo do aviso do próximo (Desafiador: 18 a 28).</summary>
        public const float GapMinDays = 25f, GapMaxDays = 40f, GapMinDaysHard = 18f, GapMaxDaysHard = 28f;
        /// <summary>Os sinais: 3 dias (2 na Desafiador); com astrolábio, 2 dias antes.</summary>
        public const float SignDays = 3f, SignDaysHard = 2f, AstrolabeEarlierDays = 2f;
        /// <summary>A previsão do tempo: 1 dia; com astrolábio, 3.</summary>
        public const int ForecastDays = 1, ForecastDaysAstrolabe = 3;
        /// <summary>O pensamento "A terra tremeu" e "Cinza no ar" (−3), renovados a cada hora.</summary>
        public const sbyte QuakeMood = -3, AshMood = -3;
        public const float MoodHours = 1.5f;

        // ------------------------------------------------------------ erupção
        public const float QuakeReach = 400f;
        /// <summary>Nos sinais as fumarolas soltam jato duas vezes mais vezes; o dragão ganha 20 de Ira.</summary>
        public const float FumaroleFaster = 2f, SignsIre = 20f;
        public const float EruptionDays = 2f;
        public const int VentsMin = 2, VentsMax = 4;
        /// <summary>As bocas novas repõem lava forte (por passo) por 2 dias; abrem a meio caminho da encosta.</summary>
        public const byte VentRate = 16;
        public const float VentSlope = 0.55f;
        /// <summary>A lava chega de 250 a 400 blocos da base do cone antes de esfriar.</summary>
        public const float FlowMin = 250f, FlowMax = 400f;
        /// <summary>O passo da conta simples (blocos) e a largura do campo de basalto (de cada lado do meio).</summary>
        public const float FlowStep = 2f;
        public const int FieldHalf = 1;
        /// <summary>Pontos do caminho que vão ao chão por segundo numa área carregada (o custo do segundo; o resto, um por quadro).</summary>
        public const int FieldPointsPerSecond = 4;
        /// <summary>Com ponto carregado esperando, mais um por quadro entre os segundos (o custo espalhado).</summary>
        public const int FieldPointsPerFrame = 1;
        /// <summary>Cinza num raio de 700 do vulcão por 10 dias; a lavoura cresce pela metade nos 5 primeiros;
        /// o canteiro que ficou sob ela dá a colheita seguinte 25% mais rápido.</summary>
        public const float AshRadius = 700f, AshDays = 10f, AshSlowDays = 5f, AshGrowth = 0.5f, AshBonus = VolcanoRecipes.AshGrowth;
        /// <summary>O céu sob a cinza (número para o céu, que é de outra frente): a luz cai a tanto.</summary>
        public const float AshLight = 0.65f;
        /// <summary>Elementais: até 6 vivos na erupção (3 fora dela); a Ira do dragão vai a 60 no primeiro dia.</summary>
        public const int EruptionElementals = 6;
        public const float EruptionIre = 60f;
        /// <summary>Os veios novos nas encostas refeitas: 3 a 6, 1 ou 2 de cristal ígneo; 3 blocos cada.</summary>
        public const int VeinsMin = 3, VeinsMax = 6, CrystalVeinsMin = 1, CrystalVeinsMax = 2, VeinBlocks = 3;
        /// <summary>Gargalo: "Lava a N blocos de [lugar]" com a frente a tanto ou menos.</summary>
        public const float LavaWarnReach = 120f;

        // ------------------------------------------------------------ surto de corrupção
        /// <summary>Sinais: a borda avança e recua 2 por dia.</summary>
        public const float SurgePulse = 2f;
        /// <summary>O surto: 6 dias, 4 de raio por dia, até 150 além do pântano.</summary>
        public const float SurgeDays = 6f, SurgeGrowth = 4f, SurgeBeyond = 150f;
        /// <summary>Afogados até 60 blocos além da borda; a água contaminada rio abaixo até 500.</summary>
        public const float DrownedBeyond = 60f, ContaminatedReach = 500f;
        /// <summary>Depois: recua 2 por dia até o teto normal.</summary>
        public const float SurgeRecede = 2f;
        /// <summary>A semente: no anel do meio, a pelo menos 300 da borda do berço; sinal num círculo de 6.</summary>
        public const float SeedFromCradle = 300f, SeedSignRadius = 6f;
        /// <summary>Raio 15, cresce 1 por dia até 60; 60 s de machado; 15 dias e vira coração com três raízes.</summary>
        public const float SeedRadius = 15f, SeedGrowth = 1f, SeedMax = 60f, SeedSeconds = 60f, SeedHeartDays = 15f;
        public const int SeedHeight = 4;
        /// <summary>A vila vizinha a até 200 da semente pede ajuda; acabar com ela vale +0,20.</summary>
        public const float SeedHelpReach = 200f, SeedHelpRelation = 0.20f;
        /// <summary>Na floresta ancestral: o Favor cai 2 por dia enquanto ela vive; acabar com ela dá +30.</summary>
        public const int SeedForestPerDay = 2, SeedForestKilled = 30;
        /// <summary>LEITURA ASSUMIDA: o coração que nasce da semente tem o teto de 60 (o da semente).</summary>
        public const float MovedHeartCap = SeedMax;

        // ------------------------------------------------------------ dragão errante
        public const float WandererDays = 4f, WandererHuntReach = 250f;
        /// <summary>Com o vulcão ocupado: os dois se enfrentam no 3º dia; o do vulcão fica com 50 de Ira por 5 dias.</summary>
        public const int FightDay = 3;
        public const float VolcanoIreAfter = 50f, VolcanoIreDays = 5f;
        /// <summary>As presas do caminho ficam a metade por 10 dias.</summary>
        public const float PreyDays = 10f, PreyShare = 0.5f;
        /// <summary>O tesouro novo do errante que fica com o ninho.</summary>
        public const int NewGold = 15, NewJewels = 2, NewRelics = 1, NewCrystals = 2, NewCores = 1;
        public const float LandingSearch = 120f;

        // ------------------------------------------------------------ migração orc
        /// <summary>F-001: lugares tentados por borda, e quantos ao todo, até o clã desistir por falta de caminho a pé.</summary>
        public const int ClanTriesPerEdge = 3, ClanMostTries = 48, ClanIsolatedTries = 12;
        public const int ClanMin = 12, ClanMax = 16, ClanCarts = 2;
        public const float ClanDaysMin = 2f, ClanDaysMax = 4f;
        /// <summary>Grupo ou posto do jogador a até 40 blocos do caminho é atacado de passagem.</summary>
        public const float PassReach = 40f;
        /// <summary>A carga das carroças vencidas: 60 de comida e 20 barras de ferro.</summary>
        public const int CartFood = 60, CartIron = 20;
        /// <summary>O pacto de defesa: a aliança oferecida com relação 0,5 em vez de 0,8.</summary>
        public const float PactRelation = 0.5f;
        /// <summary>Sem ninguém por perto há tanto tempo (s), o clã volta à estrada.</summary>
        public const float ClanQuietSeconds = 10f;
        /// <summary>O segundo acampamento destruído: os guardas caídos e alguém 30 s no totem.</summary>
        public const float ClanTotemSeconds = 30f;
        /// <summary>Guardas de pé no acampamento do clã (o resto sai em bandos).</summary>
        public const int ClanGuards = 4;

        // ------------------------------------------------------------ meteoros
        public const int MeteorsSmall = 3, MeteorsMediumMin = 4, MeteorsMediumMax = 5, MeteorsLargeMin = 5, MeteorsLargeMax = 6;
        public const float MeteorKeepAway = 80f;
        public const float CraterMin = 4f, CraterMax = 6f;
        public const int CraterDepth = 3, BurnReach = 4, OreMin = 6, OreMax = 12, ShardOneIn = 2;
        /// <summary>A queda acontece de noite, das 22 h até as 4 h.</summary>
        public const float FallFromHour = 22f, FallHours = 6f;
        /// <summary>A corrida: o bando orc (3) em 2 dias (Suprimento +20); os vizinhos em 3 dias.</summary>
        public const float OrcDays = 2f, TownDays = 3f;
        public const int OrcBand = 3;
        public const float OrcSupply = 20f, TownProsperity = 0.05f;
        public const float CedeRelation = 0.05f, TakeRelation = -0.20f;
        /// <summary>Alguém da vila a tanto da cratera conta como "lá".</summary>
        public const float ContestReach = 24f;
        /// <summary>O ferro-do-céu: barra (2 minérios e 1 carvão), lâmina (3 barras), astrolábio (3 barras e 4 tijolos).</summary>
        public const int BarOre = 2, BarCoal = 1, BladeBars = 3, AstrolabeBars = 3, AstrolabeBricks = 4;
        public const float StarBladeAttack = 6.5f;
    }

    public enum WorldEventKind : byte { None, Eruption, Surge, WanderingDragon, Migration, Meteors }

    public enum WorldEventPhase : byte { Idle, Signs, Event, After }

    /// <summary>O relógio de eventos e o evento em curso (H4-7). Números do mundo, valem sem terreno carregado.</summary>
    public struct WorldEventState : IComponentData
    {
        public bool Started;
        /// <summary>Segundos de relógio que ainda faltam até o aviso do próximo (só corre parado e sem ataque).</summary>
        public double Gap;
        public double Counted;
        public WorldEventKind Kind, Last;
        public WorldEventPhase Phase;
        /// <summary>Começo dos sinais, do evento, fim do evento e fim do que ficou com prazo.</summary>
        public double SignsAt, EventAt, EventEnds, AfterEnds;
        public int Count;
        /// <summary>Já houve uma chuva de meteoros (o ferro-do-céu e o astrolábio existem).</summary>
        public bool SkyIron;
        /// <summary>Onde (o lugar do evento) e se a região nunca foi descoberta.</summary>
        public float2 Where;
        public bool Unknown;
        /// <summary>Forçado pelo painel de desenvolvedor ou pelos testes (não espera o dia 60).</summary>
        public bool Forced;
        public int Hour, Day;
    }

    /// <summary>
    /// Os eventos mundiais (H4-7): o relógio, o sorteio (do hash do mundo e do dia: não mexe na
    /// sequência aleatória de nenhum outro sistema), as três fases (sinais, o evento, o que ficou) e
    /// o aviso. Cada evento mora no seu arquivo (Eruption, Surge, WanderingDragon, Migration, Meteors).
    /// </summary>
    public static class WorldEvents
    {
        const double Hour = WorldTime.DayLength / 24.0;

        // ------------------------------------------------------------------ estado

        public static WorldEventState Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<WorldEventState>(colony) ? em.GetComponentData<WorldEventState>(colony) : default;
        }

        public static void Set(EntityManager em, in WorldEventState s)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<WorldEventState>(colony)) em.SetComponentData(colony, s);
            else em.AddComponentData(colony, s);
        }

        public static DynamicBuffer<T> Buffer<T>(EntityManager em) where T : unmanaged, IBufferElementData
        {
            Entity colony = Colony.Ensure(em);
            return em.HasBuffer<T>(colony) ? em.GetBuffer<T>(colony) : em.AddBuffer<T>(colony);
        }

        public static bool Active(EntityManager em, WorldEventKind kind)
        {
            WorldEventState s = Of(em);
            return s.Kind == kind && s.Phase != WorldEventPhase.Idle;
        }

        public static bool In(EntityManager em, WorldEventKind kind, WorldEventPhase phase)
        {
            WorldEventState s = Of(em);
            return s.Kind == kind && s.Phase == phase;
        }

        public static bool SkyIronKnown(EntityManager em) => Of(em).SkyIron;

        public static WorldMap Map(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            return q.IsEmpty ? default : q.GetSingleton<WorldMapData>().Map;
        }

        public static ulong Seed(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            return q.IsEmpty ? 1ul : q.GetSingleton<VoxelWorldConfig>().Seed;
        }

        public static int2 WorldSizeInVoxels(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            if (q.IsEmpty) return new int2(512);
            VoxelWorldConfig c = q.GetSingleton<VoxelWorldConfig>();
            return c.WorldSizeInColumns * c.SubchunkSize.xz;
        }

        /// <summary>Um sorteio dos eventos: do mundo, de quantos já houve e de um sal (nunca o Random de outro sistema).</summary>
        public static Random Roll(EntityManager em, int count, uint salt)
        {
            ulong seed = Seed(em);
            uint h = math.hash(new uint4((uint)seed, (uint)(seed >> 32), (uint)count * 7919u + 17u, salt));
            return new Random(h | 1u);
        }

        // ------------------------------------------------------------------ quando

        public static bool Hard(EntityManager em) => Defense.Rules(em).Difficulty == Difficulty.Challenging;
        public static bool Peaceful(EntityManager em) => Defense.Rules(em).Difficulty == Difficulty.Peaceful;

        /// <summary>Pode vir evento: a capital é Cidade, ou passou do dia 60.</summary>
        public static bool Eligible(EntityManager em, double now) =>
            (int)(now / WorldTime.DayLength) + 1 > WorldEventRules.FirstDay || TownRanks.Of(em).Rank >= TownRanks.City;

        public static double GapDays(EntityManager em, int count)
        {
            Random r = Roll(em, count, 0x6A9u);
            return Hard(em) ? r.NextFloat(WorldEventRules.GapMinDaysHard, WorldEventRules.GapMaxDaysHard)
                : r.NextFloat(WorldEventRules.GapMinDays, WorldEventRules.GapMaxDays);
        }

        /// <summary>Há um astrolábio pronto (na capital: a vila ou um posto, não numa cidade).</summary>
        public static bool HasAstrolabe(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (p.Kind != PartKind.Astrolabe || !MechanicsSystem.IsBuilt(em, e)) continue;
                Entity place = Settlements.Of(em, VillagerBody.Centre(p.Anchor));
                if (place != Entity.Null && em.HasComponent<Settlement>(place) && em.GetComponentData<Settlement>(place).Kind == SettlementKind.City) continue;
                return true;
            }
            return false;
        }

        /// <summary>Dias de sinais: 3 (2 na Desafiador), mais 2 com astrolábio.</summary>
        public static float SignDays(EntityManager em) =>
            (Hard(em) ? WorldEventRules.SignDaysHard : WorldEventRules.SignDays) + (HasAstrolabe(em) ? WorldEventRules.AstrolabeEarlierDays : 0f);

        /// <summary>Quantos dias a previsão do tempo mostra além de hoje.</summary>
        public static int ForecastDays(EntityManager em) => HasAstrolabe(em) ? WorldEventRules.ForecastDaysAstrolabe : WorldEventRules.ForecastDays;

        public static PlaceError CanPlaceAstrolabe(EntityManager em, int3 anchor, byte orientation)
        {
            VoxelReader w = VoxelReader.Create(em);
            var cells = new NativeList<int3>(8, Allocator.Temp);
            PartCatalog.Footprint(PartKind.Astrolabe, anchor, orientation, cells);
            try
            {
                foreach (int3 c in cells)
                    for (int y = 1; y <= 32; y++)
                    {
                        int3 up = new int3(c.x, anchor.y + 1 + y, c.z);
                        if (!w.IsLoaded(up)) break;
                        if (w.IsSolid(up)) return PlaceError.NeedsSky;
                    }
                return PlaceError.None;
            }
            finally { cells.Dispose(); }
        }

        /// <summary>Os eventos que podem ser sorteados agora (sem repetir o último, se houver outro).</summary>
        public static List<WorldEventKind> Possible(EntityManager em)
        {
            var list = new List<WorldEventKind>();
            WorldMap map = Map(em);
            if (Peaceful(em)) { list.Add(WorldEventKind.Meteors); return list; }
            if (map.Volcano.Has) list.Add(WorldEventKind.Eruption);
            if (map.Swamp.Exists) list.Add(WorldEventKind.Surge);
            if (map.Volcano.Has || Dragon.State(em).Set) list.Add(WorldEventKind.WanderingDragon);
            if (!Migration.ClanCampStands(em)) list.Add(WorldEventKind.Migration);
            list.Add(WorldEventKind.Meteors);
            WorldEventKind last = Of(em).Last;
            if (list.Count > 1) list.Remove(last);
            return list;
        }

        // ------------------------------------------------------------------ o passo

        /// <summary>
        /// Uma vez por segundo (ou um salto de tempo, nos testes): o relógio de eventos corre (parado,
        /// sem ataque), e o evento em curso passa pelas fases.
        /// </summary>
        public static void Step(EntityManager em, double now)
        {
            WorldEventState s = Of(em);
            if (!s.Started)
            {
                s.Started = true;
                s.Counted = now;
                s.Gap = GapDays(em, 0) * WorldTime.DayLength;
                s.Day = (int)(now / WorldTime.DayLength);
                s.Hour = (int)(now / Hour);
                Set(em, s);
            }
            double since = math.max(0.0, now - s.Counted);
            s.Counted = now;
            if (s.Phase == WorldEventPhase.Idle)
            {
                if (!Defense.RaidersAround(em)) s.Gap -= since;
                Set(em, s);
                if (s.Gap <= 0 && Eligible(em, now)) Begin(em, Draw(em, s), now, forced: false);
            }
            else Set(em, s);
            Advance(em, now);
        }

        /// <summary>O segundo inteiro (o sistema e os testes): o relógio e as fases, e o que o que ficou pede
        /// (crateras a cavar e a corrida, o campo de basalto ao carregar, a Ira depois da luta, o acampamento do clã).</summary>
        public static void Second(EntityManager em, double now)
        {
            Step(em, now);
            Meteors.Watch(em, now);
            Eruption.Watch(em, now);
            WanderingDragon.Watch(em, now);
            Migration.Watch(em, now);
        }

        static WorldEventKind Draw(EntityManager em, in WorldEventState s)
        {
            List<WorldEventKind> list = Possible(em);
            Random r = Roll(em, s.Count + 1, 0x5EA7u);
            return list[r.NextInt(list.Count)];
        }

        /// <summary>O painel de desenvolvedor e os testes: o evento começa já (os sinais).</summary>
        public static bool Force(EntityManager em, WorldEventKind kind, double now)
        {
            WorldEventState s = Of(em);
            if (s.Phase != WorldEventPhase.Idle) return false;
            if (!s.Started) { Step(em, now); s = Of(em); if (s.Phase != WorldEventPhase.Idle) return false; }
            Begin(em, kind, now, forced: true);
            return true;
        }

        /// <summary>
        /// O painel de desenvolvedor: adianta o relógio até a próxima virada do evento em curso (o começo dele,
        /// a última queda da chuva de meteoros, o fim) e roda as fases. Trazer a hora marcada para agora não
        /// servia: o que os sinais planejaram para aquela noite, como as quedas, continuava marcado para depois.
        /// Devolve para onde o relógio foi (now quando não há evento).
        /// </summary>
        public static double SkipPhase(EntityManager em, double now)
        {
            WorldEventState s = Of(em);
            if (s.Phase == WorldEventPhase.Idle) return now;
            double to = now + WorldTime.DayLength;
            if (s.Phase == WorldEventPhase.Signs) to = math.max(now, s.EventAt);
            else if (s.Phase == WorldEventPhase.Event)
                switch (s.Kind)
                {
                    case WorldEventKind.Meteors:
                        to = now;
                        foreach (MeteorCrater c in Meteors.Craters(em)) if (!c.Fallen && c.FallAt > to) to = c.FallAt;
                        break;
                    case WorldEventKind.Eruption: to = math.max(now, s.EventAt + WorldEventRules.EruptionDays * WorldTime.DayLength); break;
                    case WorldEventKind.WanderingDragon: to = math.max(now, s.EventAt + WorldEventRules.WandererDays * WorldTime.DayLength); break;
                }
            Entity colony = Colony.Ensure(em);
            em.SetComponentData(colony, new WorldTime { Seconds = to });
            Second(em, to);
            return to;
        }

        /// <summary>Começa os sinais de um evento: o lugar, o aviso com pausa e a linha no HUD.</summary>
        static void Begin(EntityManager em, WorldEventKind kind, double now, bool forced)
        {
            WorldEventState s = Of(em);
            s.Kind = kind;
            s.Phase = WorldEventPhase.Signs;
            s.Count++;
            s.Forced = forced;
            s.SignsAt = now;
            s.EventAt = now + SignDays(em) * WorldTime.DayLength;
            s.EventEnds = s.AfterEnds = 0;
            s.Hour = (int)(now / Hour);
            s.Day = (int)(now / WorldTime.DayLength);
            Set(em, s);
            bool ok = kind switch
            {
                WorldEventKind.Eruption => Eruption.Prepare(em, now),
                WorldEventKind.Surge => Surge.Prepare(em, now),
                WorldEventKind.WanderingDragon => WanderingDragon.Prepare(em, now),
                WorldEventKind.Migration => Migration.Prepare(em, now),
                WorldEventKind.Meteors => Meteors.Prepare(em, now),
                _ => false,
            };
            s = Of(em);
            if (!ok)
            {
                // Não coube no mundo (sem lugar): nada acontece, e o relógio volta a correr.
                s.Kind = WorldEventKind.None;
                s.Phase = WorldEventPhase.Idle;
                s.Gap = WorldTime.DayLength;
                Set(em, s);
                return;
            }
            s.Unknown = !RegionKnown(em, s.Where);
            Set(em, s);
            Alerts.Warn(em, Warning(em, s, now), Cell(em, s.Where));
        }

        static void Advance(EntityManager em, double now)
        {
            for (int guard = 0; guard < 8; guard++)
            {
                WorldEventState s = Of(em);
                if (s.Phase == WorldEventPhase.Idle) return;
                // As horas e os dias que passaram (um salto de tempo conta um a um).
                int hour = (int)(now / Hour), day = (int)(now / WorldTime.DayLength);
                bool newHour = hour != s.Hour, newDay = day != s.Day;
                int days = math.max(0, day - s.Day);
                s.Hour = hour;
                s.Day = day;
                Set(em, s);
                switch (s.Phase)
                {
                    case WorldEventPhase.Signs:
                        Signs(em, s.Kind, now, newHour, newDay);
                        if (now < Of(em).EventAt) return;
                        s = Of(em);
                        s.Phase = WorldEventPhase.Event;
                        Set(em, s);
                        Start(em, s.Kind, now);
                        continue;
                    case WorldEventPhase.Event:
                        for (int d = 0; d < days; d++) Daily(em, s.Kind, now);
                        if (!During(em, s.Kind, now, newHour)) return; // ainda acontecendo
                        s = Of(em);
                        if (s.Phase != WorldEventPhase.Event) continue;
                        s.Phase = WorldEventPhase.After;
                        s.EventEnds = now;
                        Set(em, s);
                        End(em, s.Kind, now);
                        continue;
                    case WorldEventPhase.After:
                        for (int d = 0; d < days; d++) Daily(em, s.Kind, now);
                        if (!Remains(em, s.Kind, now, newHour)) return;
                        Finish(em, now);
                        return;
                }
            }
        }

        /// <summary>O que ficou acabou (ou não tem prazo): o relógio volta a correr do zero.</summary>
        public static void Finish(EntityManager em, double now)
        {
            WorldEventState s = Of(em);
            if (s.Phase == WorldEventPhase.Idle) return;
            s.Last = s.Kind;
            s.Kind = WorldEventKind.None;
            s.Phase = WorldEventPhase.Idle;
            s.Gap = GapDays(em, s.Count) * WorldTime.DayLength;
            s.Counted = now;
            s.Forced = false;
            Set(em, s);
        }

        static void Signs(EntityManager em, WorldEventKind kind, double now, bool newHour, bool newDay)
        {
            switch (kind)
            {
                case WorldEventKind.Eruption: Eruption.Signs(em, now, newHour, newDay); break;
                case WorldEventKind.Surge: Surge.Signs(em, now, newHour, newDay); break;
                case WorldEventKind.WanderingDragon: WanderingDragon.Signs(em, now, newHour, newDay); break;
                case WorldEventKind.Migration: Migration.Signs(em, now, newHour, newDay); break;
                case WorldEventKind.Meteors: Meteors.Signs(em, now, newHour, newDay); break;
            }
        }

        static void Start(EntityManager em, WorldEventKind kind, double now)
        {
            switch (kind)
            {
                case WorldEventKind.Eruption: Eruption.Start(em, now); break;
                case WorldEventKind.Surge: Surge.Start(em, now); break;
                case WorldEventKind.WanderingDragon: WanderingDragon.Start(em, now); break;
                case WorldEventKind.Migration: Migration.Start(em, now); break;
                case WorldEventKind.Meteors: Meteors.Start(em, now); break;
            }
        }

        static void Daily(EntityManager em, WorldEventKind kind, double now)
        {
            switch (kind)
            {
                case WorldEventKind.Surge: Surge.Daily(em, now); break;
                case WorldEventKind.WanderingDragon: WanderingDragon.Daily(em, now); break;
            }
        }

        /// <summary>O evento acontecendo; true quando acabou.</summary>
        static bool During(EntityManager em, WorldEventKind kind, double now, bool newHour) => kind switch
        {
            WorldEventKind.Eruption => Eruption.During(em, now, newHour),
            WorldEventKind.Surge => Surge.During(em, now, newHour),
            WorldEventKind.WanderingDragon => WanderingDragon.During(em, now),
            WorldEventKind.Migration => Migration.During(em, now),
            WorldEventKind.Meteors => Meteors.During(em, now),
            _ => true,
        };

        static void End(EntityManager em, WorldEventKind kind, double now)
        {
            switch (kind)
            {
                case WorldEventKind.Eruption: Eruption.End(em, now); break;
                case WorldEventKind.Surge: Surge.End(em, now); break;
                case WorldEventKind.WanderingDragon: WanderingDragon.End(em, now); break;
                case WorldEventKind.Migration: Migration.End(em, now); break;
                case WorldEventKind.Meteors: Meteors.End(em, now); break;
            }
        }

        /// <summary>O que ficou com prazo; true quando acabou.</summary>
        static bool Remains(EntityManager em, WorldEventKind kind, double now, bool newHour) => kind switch
        {
            WorldEventKind.Eruption => Eruption.Remains(em, now, newHour),
            WorldEventKind.Surge => Surge.Remains(em, now),
            WorldEventKind.WanderingDragon => WanderingDragon.Remains(em, now),
            WorldEventKind.Meteors => Meteors.Remains(em, now),
            _ => true,
        };

        // ------------------------------------------------------------------ o aviso

        public static string Name(WorldEventKind kind) => kind switch
        {
            WorldEventKind.Eruption => "Erupção",
            WorldEventKind.Surge => "Surto de corrupção",
            WorldEventKind.WanderingDragon => "Dragão errante",
            WorldEventKind.Migration => "Migração orc",
            WorldEventKind.Meteors => "Chuva de meteoros",
            _ => "",
        };

        /// <summary>A direção e a distância de um ponto a partir do estandarte ("a nordeste, 900 blocos").</summary>
        public static string Direction(EntityManager em, float2 where)
        {
            float2 from = (float2)Banners.HomeCell(em).xz;
            float2 d = where - from;
            float dist = math.length(d);
            if (dist < 1f) return "aqui";
            // +z é o norte (como os paredões gelados de H4-3).
            float a = math.degrees(math.atan2(d.x, d.y));
            if (a < 0f) a += 360f;
            string[] names = { "a norte", "a nordeste", "a leste", "a sudeste", "a sul", "a sudoeste", "a oeste", "a noroeste" };
            string dir = names[(int)math.round(a / 45f) % 8];
            return $"{dir}, {math.round(dist / 10f) * 10f:0} blocos";
        }

        static bool RegionKnown(EntityManager em, float2 where)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<KnownRegion>(colony)) return true; // mundo sem regiões (testes): conhecido
            return Journeys.Known(em, colony, Regions.Of((int2)math.floor(where)));
        }

        public static int3 Cell(EntityManager em, float2 where)
        {
            int2 c = (int2)math.floor(where);
            return new int3(c.x, TerrainGenerator.Column(c.x, c.y, VoxelWorldBootstrap.TerrainContextOf(em)).Surface + 1, c.y); // com o cone do vulcão
        }

        public static int DaysTo(double now, double at) => (int)math.max(0.0, math.ceil((at - now) / WorldTime.DayLength - 0.001));

        /// <summary>O aviso com pausa: o quê, em quantos dias e onde (o que os moradores viram, se a região é desconhecida).</summary>
        public static string Warning(EntityManager em, in WorldEventState s, double now)
        {
            int days = DaysTo(now, s.EventAt);
            string when = days <= 1 ? "em 1 dia" : $"em {days} dias";
            string where = Direction(em, s.Where);
            if (s.Unknown)
            {
                string seen = s.Kind switch
                {
                    WorldEventKind.Eruption => "Fumaça escura no horizonte",
                    WorldEventKind.Surge => "A terra escurece longe daqui",
                    WorldEventKind.WanderingDragon => "Bandos de aves voando no mesmo rumo",
                    WorldEventKind.Migration => "Orcs estranhos na borda do mundo",
                    _ => "Estrelas cadentes no céu",
                };
                return $"{seen}, {where}. Algo vem {when}.";
            }
            return $"{Name(s.Kind)} {when}: {Place(em, s)}, {where}.";
        }

        static string Place(EntityManager em, in WorldEventState s) => s.Kind switch
        {
            WorldEventKind.Eruption => "o vulcão",
            WorldEventKind.Surge => Surge.SeedMode(em) ? "uma semente da corrupção" : "o pântano",
            WorldEventKind.WanderingDragon => "um segundo dragão",
            WorldEventKind.Migration => "um clã orc",
            _ => "quedas pelo mundo",
        };

        /// <summary>A linha de evento no HUD: o nome, a fase em poucas palavras e a contagem.</summary>
        public static string Line(EntityManager em, double now)
        {
            WorldEventState s = Of(em);
            if (s.Phase == WorldEventPhase.Idle) return null;
            string name = Name(s.Kind);
            switch (s.Phase)
            {
                case WorldEventPhase.Signs:
                    int d = DaysTo(now, s.EventAt);
                    return d <= 1 ? $"{name} em 1 dia" : $"{name} em {d} dias";
                case WorldEventPhase.Event:
                    return s.Kind switch
                    {
                        WorldEventKind.Eruption => $"{name}: {DaysTo(now, s.EventAt + WorldEventRules.EruptionDays * WorldTime.DayLength)} d",
                        WorldEventKind.Surge => Surge.EventLine(em, now),
                        WorldEventKind.WanderingDragon => $"{name}: {DaysTo(now, s.EventAt + WorldEventRules.WandererDays * WorldTime.DayLength)} d",
                        WorldEventKind.Migration => Migration.EventLine(em, now),
                        _ => $"{name}: esta noite",
                    };
                default:
                    return s.Kind switch
                    {
                        WorldEventKind.Eruption => $"Cinza: {DaysTo(now, Eruption.AshUntil(em))} d",
                        WorldEventKind.Surge => "A mancha recua",
                        WorldEventKind.WanderingDragon => $"Presas a metade: {DaysTo(now, s.AfterEnds)} d",
                        WorldEventKind.Meteors => Meteors.AfterLine(em, now),
                        _ => name,
                    };
            }
        }
    }

    /// <summary>
    /// O sistema dos eventos mundiais: uma vez por segundo de jogo (nada por quadro além do que o
    /// evento ativo pede: o dragão errante e o clã andam a cada segundo).
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class WorldEventSystem : SystemBase
    {
        double _next = double.MinValue;
        /// <summary>O custo do último segundo (ms) e o pior visto: o grupo desempenho lê.</summary>
        public static double LastMs, WorstMs;

        protected override void OnCreate()
        {
            RequireForUpdate<ColonyClock>();
            RequireForUpdate<VoxelWorldConfig>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<WorldTime>(colony)) return;
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            if (now < _next && now > _next - 2.0)
            {
                if (Eruption.LoadedPending) Eruption.Watch(em, now, WorldEventRules.FieldPointsPerFrame);
                return;
            }
            _next = now + 1.0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            WorldEvents.Second(em, now);
            LastMs = clock.Elapsed.TotalMilliseconds;
            WorstMs = math.max(WorstMs, LastMs);
        }
    }
}
