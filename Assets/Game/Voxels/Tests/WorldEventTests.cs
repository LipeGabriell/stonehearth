using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// H4-7 · eventos mundiais (aceites 1 a 13): o relógio (cidade ou dia 60, um por vez, 25 a 40
    /// dias), as três fases e o aviso (o astrolábio adianta 2 dias), a erupção (bocas, caminho da
    /// lava, madeira e pedra, cinza, veios, o campo de basalto que vem ao carregar), o surto com o
    /// coração vivo (passa do teto, afogados além da borda, água rio abaixo, a raiz que encerra) e a
    /// semente (cortada some, deixada vira coração), o dragão errante (fica com o ninho vazio; com o
    /// ninho ocupado, a luta e os 50 de Ira), a migração (2 a 4 dias, dispersa sem acampamento, nunca
    /// três), os meteoros (3 a 6, longe de assentamentos, ferro-do-céu, o bando orc em 2 dias), o
    /// estilhaço no catalisador, a Pacífica, e o save em cada fase dos cinco.
    /// </summary>
    public class WorldEventTests
    {
        const ulong Seed = 11;
        const int Columns = 48;
        const float Dt = 0.5f;
        static readonly float2 BannerAt = new float2(384f, 384f);

        internal sealed class Land : System.IDisposable
        {
            public readonly World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly ConstructionSystem _construction;
            readonly StockSystem _stock;
            readonly MechanicsSystem _mechanics;
            public readonly VoxelWorldConfig Config;
            public int3 Banner;

            public Land(string name, float2? volcano = null)
            {
                World = new World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _construction = World.CreateSystemManaged<ConstructionSystem>();
                _stock = World.CreateSystemManaged<StockSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                _mechanics = World.CreateSystemManaged<MechanicsSystem>();
                Config = VoxelWorldBootstrap.ConfigForTest(Seed, Columns);
                VoxelWorldBootstrap.CreateWorld(Em, Config);
                Entity colony = Colony.Ensure(Em);
                Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
                Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
                if (volcano.HasValue) SetVolcano(volcano.Value);
                int2 b = (int2)math.floor(BannerAt);
                Banner = new int3(b.x, TerrainGenerator.SurfaceHeight(b.x, b.y, Ctx) + 1, b.y);
                Em.AddComponentData(colony, new ColonyBanner { Cell = Banner });
                SetDay(2, 9f);
            }

            /// <summary>Um vulcão posto à mão (sem a planta do mundo): o cone, o território e o ninho.</summary>
            void SetVolcano(float2 c)
            {
                using var q = Em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
                Entity e = q.GetSingletonEntity();
                WorldMapData data = Em.GetComponentData<WorldMapData>(e);
                int baseY = (int)math.round(data.Map.HeightAt(c));
                int peak = baseY + 60;
                data.Map.Volcano = new VolcanoSite
                {
                    Has = true, Centre = c, BaseRadius = 50f, Territory = 120f, BaseY = baseY, PeakY = peak, CraterRadius = 14f,
                    CraterFloor = peak - VolcanoRules.CraterDepth, RimLow = peak - VolcanoRules.NotchDepth, LakeTop = peak - VolcanoRules.NotchDepth - 1,
                    Notch = new float2(1f, 0f), Vent = new int3((int)c.x, peak - VolcanoRules.CraterDepth + 1, (int)c.y),
                    Nest = new int3((int)c.x, baseY + 2, (int)c.y), NestRadius = 16f, NestHeight = 10,
                };
                Em.SetComponentData(e, data);
            }

            public WorldMap Map => VoxelWorldBootstrap.TerrainContextOf(Em).Map;
            public TerrainContext Ctx => VoxelWorldBootstrap.TerrainContextOf(Em);
            public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;

            public void SetDay(int day, float hour) =>
                Em.SetComponentData(Colony.Ensure(Em), new WorldTime { Seconds = (day - 1) * (double)WorldTime.DayLength + hour * WorldTime.DayLength / 24f });

            public void Advance(double seconds)
            {
                WorldTime t = Em.GetComponentData<WorldTime>(Colony.Ensure(Em));
                t.Seconds += seconds;
                Em.SetComponentData(Colony.Ensure(Em), t);
            }

            /// <summary>Anda o relógio em passos de uma hora, com o segundo dos eventos a cada passo.</summary>
            public void Hours(float hours)
            {
                double step = WorldTime.DayLength / 24.0;
                for (float h = 0; h < hours; h += 1f) { Advance(step); WorldEvents.Second(Em, Now); }
            }

            public void Days(float days) => Hours(days * 24f);

            public void Load(float2 at, int radius)
            {
                int2 lo = (int2)math.floor((at - radius) / 16f), hi = (int2)math.floor((at + radius) / 16f);
                VoxelWorldBootstrap.RequestLoadAroundSurface(Em, Config, lo, hi, 1);
                Tick(3);
            }

            public void Tick(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    _streaming.Update(World.Unmanaged);
                    _construction.Update();
                    _stock.Update();
                    _edit.Update(World.Unmanaged);
                    _mechanics.Update();
                }
            }

            public VoxelReader Reader => VoxelReader.Create(Em);

            public int Top(int2 col)
            {
                VoxelReader w = Reader;
                int around = TerrainGenerator.SurfaceHeight(col.x, col.y, Ctx);
                for (int y = around + 20; y >= around - 24; y--)
                {
                    ushort b = w.Block(new int3(col.x, y, col.y));
                    if (Exploration.IsNaturalGround(b) || b == BlockIds.Basalt) return y;
                }
                return int.MinValue;
            }

            public Entity Town(string name, int2 at)
            {
                Entity t = Em.CreateEntity(typeof(Town), typeof(TownDiplomacy));
                Em.SetComponentData(t, new Town { Name = name, Known = true, Location = at, Population = 30, Relation = 0.4f, NextTrader = 1e9, NextDay = 1e9 });
                return t;
            }

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        static double Day => WorldTime.DayLength;

        static string Json(EntityManager em) => JsonUtility.ToJson(GameSave.Capture(em));

        static void Restore(EntityManager em, string json) => GameSave.RestoreColony(em, JsonUtility.FromJson<GameSave.ColonyDto>(json));

        // ------------------------------------------------------------------ 1 · quando

        [Test]
        public void Events_WaitForTheCityOrDay60_OneAtATime_AndTheGapIs25To40Days()
        {
            using var land = new Land("Quando");
            EntityManager em = land.Em;
            WorldEvents.Second(em, land.Now);
            WorldEventState s = WorldEvents.Of(em);
            Assert.IsTrue(s.Started);
            Assert.That(s.Gap / Day, Is.InRange(WorldEventRules.GapMinDays, WorldEventRules.GapMaxDays), "o primeiro intervalo também");
            s.Gap = 0;
            WorldEvents.Set(em, s);
            land.Hours(2f);
            Assert.AreEqual(WorldEventPhase.Idle, WorldEvents.Of(em).Phase, "dia 2, aldeia: nada ainda");
            // A capital em Cidade: pode.
            em.AddComponentData(Colony.Ensure(em), new ColonyRank { Rank = TownRanks.City });
            land.Hours(1f);
            Assert.AreEqual(WorldEventPhase.Signs, WorldEvents.Of(em).Phase, "Cidade: o primeiro evento começa");
            Assert.IsFalse(WorldEvents.Force(em, WorldEventKind.Meteors, land.Now), "um por vez");
            // Sem Cidade, o dia 60 também libera.
            using var later = new Land("Dia 60");
            WorldEvents.Second(later.Em, later.Now);
            WorldEventState l = WorldEvents.Of(later.Em);
            l.Gap = 0;
            WorldEvents.Set(later.Em, l);
            later.SetDay(WorldEventRules.FirstDay, 12f);
            later.Hours(1f);
            Assert.AreEqual(WorldEventPhase.Idle, WorldEvents.Of(later.Em).Phase, "no dia 60, ainda não");
            later.SetDay(WorldEventRules.FirstDay + 1, 12f);
            later.Hours(1f);
            Assert.AreEqual(WorldEventPhase.Signs, WorldEvents.Of(later.Em).Phase, "depois do dia 60");
            for (int i = 0; i < 40; i++)
                Assert.That(WorldEvents.GapDays(em, i), Is.InRange(WorldEventRules.GapMinDays, WorldEventRules.GapMaxDays));
            Defense.SetRules(em, new DefenseRules { Difficulty = Difficulty.Challenging });
            for (int i = 0; i < 40; i++)
                Assert.That(WorldEvents.GapDays(em, i), Is.InRange(WorldEventRules.GapMinDaysHard, WorldEventRules.GapMaxDaysHard), "Desafiador: 18 a 28");
        }

        // ------------------------------------------------------------------ 2 · as três fases e o aviso

        [Test]
        public void EveryEvent_GoesThroughSignsEventAndAfter_TheWarningSaysWhatAndWhen_AndTheAstrolabeBringsItTwoDaysEarlier()
        {
            using var land = new Land("Fases");
            EntityManager em = land.Em;
            land.SetDay(70, 9f);
            double start = land.Now;
            Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.Migration, start));
            WorldEventState s = WorldEvents.Of(em);
            Assert.AreEqual(WorldEventPhase.Signs, s.Phase);
            Assert.AreEqual(WorldEventRules.SignDays * Day, s.EventAt - start, 1.0, "3 dias de sinais");
            string warning = WorldEvents.Warning(em, s, start);
            StringAssert.Contains("Migração orc", warning);
            StringAssert.Contains("em 3 dias", warning);
            StringAssert.Contains("Migração orc em 3 dias", WorldEvents.Line(em, start), "a linha de evento");
            land.Days(3.1f);
            Assert.AreEqual(WorldEventPhase.Event, WorldEvents.Of(em).Phase, "o evento");
            land.Days(WorldEventRules.ClanDaysMax + 0.5f);
            Assert.AreEqual(WorldEventPhase.Idle, WorldEvents.Of(em).Phase, "chegou: o que ficou (o acampamento) é para sempre, e o relógio volta");
            Assert.IsTrue(Migration.ClanCampStands(em), "o que ficou: o segundo acampamento");

            // O astrolábio (pronto, a céu aberto): os sinais chegam 2 dias antes; a previsão mostra 3 dias.
            Assert.AreEqual(WorldEventRules.ForecastDays, WorldEvents.ForecastDays(em));
            land.Load(BannerAt + new float2(20f, 0f), 16);
            int2 col = (int2)math.floor(BannerAt + new float2(20f, 0f));
            var cell = new int3(col.x, land.Top(col) + 1, col.y);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Astrolabe, cell, 0, out Entity astrolabe, built: true, check: false));
            Assert.IsTrue(WorldEvents.HasAstrolabe(em));
            Assert.AreEqual(WorldEventRules.ForecastDaysAstrolabe, WorldEvents.ForecastDays(em));
            Assert.AreEqual(WorldEventRules.SignDays + WorldEventRules.AstrolabeEarlierDays, WorldEvents.SignDays(em));
            double again = land.Now;
            Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.Meteors, again));
            Assert.GreaterOrEqual(WorldEvents.Of(em).EventAt - again, (WorldEventRules.SignDays + WorldEventRules.AstrolabeEarlierDays) * Day - 1.0, "2 dias antes");
            Assert.AreEqual(PlaceError.NeedsSky, WorldEvents.CanPlaceAstrolabe(em, cell + new int3(0, -3, 0), 0), "debaixo da terra, não");
            Defense.SetRules(em, new DefenseRules { Difficulty = Difficulty.Challenging });
            Assert.AreEqual(WorldEventRules.SignDaysHard + WorldEventRules.AstrolabeEarlierDays, WorldEvents.SignDays(em), "Desafiador: 2 dias (mais os 2 do astrolábio)");
        }

        // ------------------------------------------------------------------ 3 · erupção

        static readonly float2 Volcano = new float2(380f, 380f);

        static Land Erupting(string name, out double eventAt)
        {
            var land = new Land(name, Volcano);
            land.SetDay(70, 6f);
            Dragon.State(land.Em); // o dragão do vulcão (posto pelo mapa)
            Assert.IsTrue(WorldEvents.Force(land.Em, WorldEventKind.Eruption, land.Now));
            eventAt = WorldEvents.Of(land.Em).EventAt;
            return land;
        }

        /// <summary>Pontos de um caminho fora da base do cone (um por bloco), e se ele acabou no mar.</summary>
        static void Path(Land land, byte vent, out int beyond, out bool sea, out LavaFlowPoint far)
        {
            beyond = 0;
            sea = false;
            far = default;
            foreach (LavaFlowPoint p in Eruption.Flow(land.Em))
            {
                if (p.Vent != vent) continue;
                if (math.distance((float2)p.Column + 0.5f, Volcano) > land.Map.Volcano.BaseRadius) { beyond++; far = p; }
            }
            // Acabou antes no mar (basalto ali) ou na borda do mundo de teste (768 blocos).
            float2 world = (float2)(land.Map.Size * WorldMap.CellSize);
            sea = far.Along > 0 && (land.Map.HeightAt((float2)far.Column) < WorldMap.SeaLevel + 1f
                || math.any((float2)far.Column < 4f) || math.any((float2)far.Column > world - 4f));
        }

        [Test]
        public void AnEruption_OpensTwoToFourVents_TheLavaGoesDownTheValley250To400Blocks_WoodBurnsStoneStays_AshHalvesGrowth_AndNewVeinsComeWithIgneousCrystal()
        {
            using Land land = Erupting("Erupção", out double eventAt);
            EntityManager em = land.Em;
            int vents = Eruption.Vents(em).Length;
            Assert.That(vents, Is.InRange(WorldEventRules.VentsMin, WorldEventRules.VentsMax), "de 2 a 4 bocas");
            for (byte v = 0; v < vents; v++)
            {
                Path(land, v, out int beyond, out bool sea, out _);
                if (!sea) Assert.That(beyond, Is.InRange((int)WorldEventRules.FlowMin - 4, (int)WorldEventRules.FlowMax + 4), $"a lava da boca {v} esfria entre 250 e 400 da base");
                else Assert.Greater(beyond, 0, "chegou ao mar");
            }
            // Um ponto do caminho já carregado antes da frente chegar: madeira em cima queima, o muro de pedra fica.
            LavaFlowPoint target = default;
            foreach (LavaFlowPoint p in Eruption.Flow(em))
                if (p.Vent == 0 && math.distance((float2)p.Column, Volcano) > land.Map.Volcano.BaseRadius + 40f) { target = p; break; }
            land.Load((float2)target.Column, 8);
            int top = land.Top(target.Column);
            Assert.Greater(top, int.MinValue);
            var wood = new int3(target.Column.x, top + 1, target.Column.y);
            var wall = new int3(target.Column.x + 1, land.Top(target.Column + new int2(1, 0)) + 1, target.Column.y);
            Assert.IsFalse(Exploration.IsNaturalGround(BlockIds.StoneBrick), "o muro é construído");
            VoxelWorldBootstrap.RequestEdit(em, wood, BlockIds.Log);
            VoxelWorldBootstrap.RequestEdit(em, wall, BlockIds.StoneBrick);
            land.Tick();
            int burned = Fire.TreesBurned;
            land.SetDay(70, 6f);
            land.Advance(eventAt - land.Now);
            land.Days(WorldEventRules.EruptionDays + 0.2f);
            land.Tick(2);
            Assert.AreEqual(WorldEventPhase.After, WorldEvents.Of(em).Phase, "acabou a erupção; a cinza fica");
            VoxelReader w = land.Reader;
            Assert.AreEqual(BlockIds.Basalt, w.Block(new int3(target.Column.x, top, target.Column.y)), "o campo de basalto");
            Assert.AreEqual(BlockIds.Air, w.Block(wood), "a madeira no caminho queimou");
            Assert.AreEqual(BlockIds.StoneBrick, w.Block(wall), "a pedra não");
            Assert.Greater(Fire.TreesBurned, burned, "pelo ponto único do fogo");
            // A cinza: num raio de 700, a lavoura cresce pela metade por 5 dias.
            Assert.IsFalse(Eruption.SlowsCrops(em, eventAt + WorldEventRules.AshSlowDays * Day + 1.0, out _), "depois de 5 dias, não");
            Assert.IsTrue(Eruption.SlowsCrops(em, eventAt + Day, out float2 at));
            Assert.AreEqual(Volcano, at);
            Assert.IsTrue(Eruption.Ash(em, Volcano + new float2(690f, 0f), eventAt + Day), "a 690, cinza");
            Assert.IsFalse(Eruption.Ash(em, Volcano + new float2(710f, 0f), eventAt + Day), "a 710, não");
            // Os veios novos: de 3 a 6, 1 ou 2 de cristal ígneo.
            DynamicBuffer<EruptionVein> veins = Eruption.Veins(em);
            Assert.That(veins.Length, Is.InRange(WorldEventRules.VeinsMin, WorldEventRules.VeinsMax));
            int crystals = 0;
            foreach (EruptionVein v in veins) if (v.Block == BlockIds.IgneousCrystal) crystals++;
            Assert.That(crystals, Is.InRange(WorldEventRules.CrystalVeinsMin, WorldEventRules.CrystalVeinsMax), "o cristal ígneo volta a existir");
            // A cinza some em 10 dias: o evento acaba.
            land.Days(WorldEventRules.AshDays);
            Assert.AreEqual(WorldEventPhase.Idle, WorldEvents.Of(em).Phase);
        }

        [Test]
        public void AshOverAField_HalvesItsGrowth_AndAfterwardsTheBedGrowsAQuarterFaster()
        {
            using var hall = new Land("Cinza na lavoura");
            EntityManager em = hall.Em;
            var villagers = hall.World.CreateSystemManaged<VillagerSystem>();
            hall.Load(BannerAt, 16);
            int2 c = (int2)math.floor(BannerAt);
            int y = hall.Top(c);
            Entity field = em.CreateEntity(typeof(Field), typeof(FieldCell));
            em.SetComponentData(field, new Field { Min = new int3(c.x, y, c.y), Size = new int2(2, 1), Crop = Crop.Wheat });
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(field);
            cells.Add(new FieldCell { Stage = CropStage.Growing });
            cells.Add(new FieldCell { Stage = CropStage.Growing });
            Entity v = ColonySetup.SpawnVillager(em, "Teste", new int3(c.x + 3, y + 1, c.y + 3), Profession.Worker, 7);
            hall.SetDay(8, 10f); // primavera
            // A cinza com o vulcão a 690 da primeira célula: a segunda (a 691) também; pomos o centro entre elas.
            Eruption.Set(em, new EruptionState { Volcano = new float2(c.x - 699.5f, c.y + 0.5f), AshSlowUntil = hall.Now + 5 * Day, AshUntil = hall.Now + 10 * Day });
            for (int i = 0; i < 40; i++) { villagers.Update(); hall.Advance(Dt); }
            cells = em.GetBuffer<FieldCell>(field);
            Assert.Greater(cells[1].Growth, 0f);
            Assert.AreEqual(WorldEventRules.AshGrowth, cells[0].Growth / cells[1].Growth, 1e-3f, "sob a cinza, metade");
            // Depois: o canteiro que ficou sob a cinza, 25% mais rápido na colheita seguinte.
            Eruption.Set(em, new EruptionState { Volcano = new float2(-5000f, 0f) });
            cells = em.GetBuffer<FieldCell>(field);
            for (int i = 0; i < 2; i++) { FieldCell f = cells[i]; f.Growth = 0f; f.Ashen = i == 0; cells[i] = f; }
            for (int i = 0; i < 40; i++) { villagers.Update(); hall.Advance(Dt); }
            cells = em.GetBuffer<FieldCell>(field);
            Assert.AreEqual(WorldEventRules.AshBonus, cells[0].Growth / cells[1].Growth, 1e-3f, "25% mais rápido");
            _ = v;
        }

        // ------------------------------------------------------------------ 4 · o campo de basalto ao carregar

        [Test]
        public void AnAreaUnloadedDuringTheEruption_AlreadyHasTheBasaltFieldWhenItLoads()
        {
            using Land land = Erupting("Basalto ao carregar", out double eventAt);
            EntityManager em = land.Em;
            land.Advance(eventAt - land.Now);
            land.Days(WorldEventRules.EruptionDays + 0.2f);
            LavaFlowPoint target = default;
            foreach (LavaFlowPoint p in Eruption.Flow(em))
                if (p.Vent == 0 && math.distance((float2)p.Column, Volcano) > land.Map.Volcano.BaseRadius + 80f) { target = p; break; }
            Assert.IsTrue(target.Reached, "a frente passou");
            Assert.IsFalse(target.Applied, "descarregado: o campo ainda não está no chão");
            land.Load((float2)target.Column, 8);
            for (int s = 0; s < 10; s++) { land.Advance(1.0); WorldEvents.Second(em, land.Now); }
            land.Tick(2);
            int top = land.Top(target.Column);
            Assert.AreEqual(BlockIds.Basalt, land.Reader.Block(new int3(target.Column.x, top, target.Column.y)), "já tem o campo de basalto");
        }

        // ------------------------------------------------------------------ 5 · surto com o coração vivo

        [Test]
        public void ASurgeWithALiveHeart_PassesTheCap_DrownedRoam60Beyond_RiverWaterDownstreamIsTainted_AndCuttingARootEndsIt()
        {
            using var m = new SwampTests.Marsh("Surto");
            EntityManager em = m.Em;
            m.RunVillagers = false;
            SwampSite site = m.Site;
            float cap = Swamps.Cap(site);
            // A mancha perto do teto: o surto passa dele.
            SwampState near = Swamps.Of(em);
            near.Radius = cap - 2f;
            Swamps.Set(em, near);
            Swamps.Apply(em);
            Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.Surge, m.Now));
            Assert.IsFalse(Surge.SeedMode(em));
            float before = Swamps.Of(em).Radius;
            // Os sinais: a borda pulsa (2 para fora, 2 para dentro).
            for (int d = 0; d < 3; d++)
            {
                m.SetHour(m.Day + 1, 11f);
                m.Tick();
                Assert.AreEqual(2f, math.abs(Swamps.Of(em).Radius - before), 1e-3f, "o pulso");
                WorldEvents.Second(em, m.Now);
            }
            Assert.AreEqual(WorldEventPhase.Event, WorldEvents.Of(em).Phase, "3 dias de sinais");
            Assert.IsTrue(Surge.Surging(em));
            for (int d = 0; d < 5; d++) { m.SetHour(m.Day + 1, 12f); m.Tick(); WorldEvents.Second(em, m.Now); }
            site = Swamps.Site(em);
            float radius = Swamps.Of(em).Radius;
            Assert.AreEqual(before + WorldEventRules.SurgeGrowth * 5, radius, 0.01f, "4 por dia");
            Assert.Greater(radius, cap, "passa do teto");
            Assert.LessOrEqual(radius, cap + WorldEventRules.SurgeBeyond);
            Assert.AreEqual(Swamps.Cap(site) + WorldEventRules.SurgeBeyond >= radius, true);
            // Afogados até 60 além da borda.
            float2 dir = new float2(1f, 0f);
            Assert.IsTrue(Surge.MayRoam(site, site.HeartCentre + dir * (radius + 50f), WorldEventRules.DrownedBeyond), "a 50 da borda");
            Assert.IsFalse(Surge.MayRoam(site, site.HeartCentre + dir * (radius + 70f), WorldEventRules.DrownedBeyond), "a 70, não");
            Assert.IsFalse(Surge.MayRoam(site, site.HeartCentre + dir * (radius + 50f), 0f), "fora do surto, só na mancha");
            // A água rio abaixo: uma célula de rio na mancha contamina as de baixo (até 500).
            WorldMap map = m.Map;
            int river = -1;
            float best = float.MaxValue;
            for (int i = 0; i < map.Height.Length; i++)
            {
                if (!map.IsRiver(i)) continue;
                float d = math.distance(WorldMap.CellCentre(map.CellOfIndex(i)), site.HeartCentre);
                if (d < best) { best = d; river = i; }
            }
            Assert.GreaterOrEqual(river, 0, "há rio no mundo de teste");
            SwampState s = Swamps.Of(em);
            s.Radius = math.max(s.Radius, best + 4f);
            Swamps.Set(em, s);
            Swamps.Apply(em);
            Surge.Contaminate(em);
            site = Swamps.Site(em);
            int below = map.Downstream[river];
            float walked = 0f;
            int outside = -1;
            while (below >= 0 && walked < 400f && !map.IsSea(below))
            {
                if (!Swamp.Blighted(site, WorldMap.CellCentre(map.CellOfIndex(below)))) { outside = below; break; }
                below = map.Downstream[below];
                walked += WorldMap.CellSize;
            }
            if (outside >= 0)
                Assert.IsTrue(Surge.Contaminated(em, WorldMap.CellCentre(map.CellOfIndex(outside))), "rio abaixo, fora da mancha: contaminada (o canteiro regado com ela morre; não se pesca)");
            Assert.IsFalse(Surge.Contaminated(em, site.HeartCentre + new float2(9999f, 9999f)), "longe, limpa");
            // Cortar uma raiz encerra o surto na hora.
            Swamps.WorkRoot(em, 0, SwampRules.RootSeconds, m.Now);
            WorldEvents.Second(em, m.Now);
            Assert.AreEqual(WorldEventPhase.After, WorldEvents.Of(em).Phase, "a raiz cortada encerrou o surto");
            Assert.IsFalse(Surge.Surging(em));
            Assert.IsFalse(Surge.Contaminated(em, WorldMap.CellCentre(map.CellOfIndex(river))), "acabou: a água volta");
            Assert.GreaterOrEqual(Swamps.Site(em).Withered, radius, "a madeira morta até onde chegou");
            // Depois: recua 2 por dia até o teto.
            float r0 = Swamps.Of(em).Radius;
            m.SetHour(m.Day + 1, 12f);
            m.Tick();
            if (r0 > Swamps.Cap(Swamps.Site(em))) Assert.AreEqual(r0 - WorldEventRules.SurgeRecede, Swamps.Of(em).Radius, 0.01f);
        }

        // ------------------------------------------------------------------ 6 · a semente da corrupção

        static void SeedBorn(SwampTests.Marsh m)
        {
            EntityManager em = m.Em;
            Swamps.KillHeart(em, m.Now);
            Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.Surge, m.Now));
            Assert.IsTrue(Surge.SeedMode(em), "coração morto: a semente");
            SurgeState g = Surge.Of(em);
            Assert.GreaterOrEqual(math.length(g.SeedAt), WorldEventRules.SeedFromCradle - 1f, "a pelo menos 300 do berço");
            Assert.AreEqual(WorldEventRules.SeedSignRadius, g.SeedRadius, "os sinais: a grama escurece num círculo de 6");
            Assert.IsFalse(g.SeedCore);
            m.SetHour(m.Day + 4, 12f);
            WorldEvents.Second(em, m.Now);
            g = Surge.Of(em);
            Assert.IsTrue(g.SeedCore, "nasceu a semente");
            Assert.AreEqual(WorldEventRules.SeedRadius, g.SeedRadius);
            Assert.IsTrue(Swamp.Blighted(Swamps.Site(em), g.SeedAt), "a mancha dela, raio 15");
            Assert.IsTrue(Swamp.SeedStands(Swamps.Site(em)));
        }

        [Test]
        public void ASeedOfCorruption_IsBorn_CutIn60SecondsItGoes_LeftFor15DaysItBecomesAHeartWithThreeRoots()
        {
            using (var m = new SwampTests.Marsh("Semente cortada"))
            {
                EntityManager em = m.Em;
                m.RunVillagers = false;
                SeedBorn(m);
                SurgeState g = Surge.Of(em);
                Entity town = em.CreateEntity(typeof(Town), typeof(TownDiplomacy));
                em.SetComponentData(town, new Town { Name = "Vau", Known = true, Location = (int2)g.SeedAt + 100, Relation = 0.1f });
                em.SetComponentData(town, new TownDiplomacy { Temper = Temperament.Cautious });
                g.SeedTown = town;
                Surge.Set(em, g);
                Assert.IsTrue(Surge.OrderSeedCut(em, out _));
                Assert.IsFalse(Surge.WorkSeed(em, WorldEventRules.SeedSeconds - 1f, m.Now), "59 s: ainda não");
                Assert.IsTrue(Surge.WorkSeed(em, 1f, m.Now), "60 s de machado");
                Assert.IsFalse(Surge.SeedAlive(em));
                Assert.IsFalse(Swamp.Blighted(Swamps.Site(em), g.SeedAt), "some, com a mancha dela");
                Assert.AreEqual(0.1f + WorldEventRules.SeedHelpRelation, em.GetComponentData<Town>(town).Relation, 1e-3f, "a vila que pediu ajuda: +0,20");
                WorldEvents.Second(em, m.Now);
                Assert.AreEqual(WorldEventPhase.Idle, WorldEvents.Of(em).Phase);
            }
            using (var m = new SwampTests.Marsh("Semente deixada"))
            {
                EntityManager em = m.Em;
                m.RunVillagers = false;
                SeedBorn(m);
                float2 seed = Surge.Of(em).SeedAt;
                for (int d = 0; d < (int)WorldEventRules.SeedHeartDays + 1; d++) { m.SetHour(m.Day + 1, 12f); WorldEvents.Second(em, m.Now); }
                SwampState s = Swamps.Of(em);
                SwampSite site = Swamps.Site(em);
                Assert.IsFalse(s.HeartDead, "virou um coração");
                Assert.IsTrue(site.HeartMoved);
                Assert.Less(math.distance(site.HeartCentre, seed), 3f, "onde estava a semente");
                Assert.AreEqual(3, site.Roots.Length, "com três raízes");
                Assert.AreEqual(3, Swamps.Roots(em).Length);
                foreach (SwampRoot r in Swamps.Roots(em)) Assert.IsFalse(r.Cut);
                Assert.IsTrue(Swamp.Blighted(site, site.HeartCentre), "com a mancha dele");
                Assert.AreEqual(WorldEventRules.MovedHeartCap, Swamps.Cap(site), "o teto do coração novo");
                Assert.IsFalse(Surge.SeedAlive(em));
            }
        }

        // ------------------------------------------------------------------ 7 e 8 · o dragão errante

        static void Wander(Land land, int days)
        {
            WorldEventState s = WorldEvents.Of(land.Em);
            if (land.Now < s.EventAt) land.Advance(s.EventAt - land.Now);
            land.Hours(days * 24f);
        }

        [Test]
        public void AWanderingDragon_WithTheNestEmpty_TakesTheNest_AndOrcPatrolsLeaveTheTerritory()
        {
            using var land = new Land("Ninho vazio", Volcano);
            EntityManager em = land.Em;
            land.SetDay(70, 6f);
            DragonData old = Dragon.State(em);
            Dragon.Vanquish(em, ref old, died: false);
            Dragon.Save(em, old);
            Assert.IsFalse(Dragon.State(em).Alive, "o vulcão está vazio");
            // Uma patrulha orc andando por pontos que estão no território.
            Entity party = em.CreateEntity(typeof(PatrolParty), typeof(OrcWaypoint));
            em.SetComponentData(party, new PatrolParty { State = PatrolState.Walking });
            em.GetBuffer<OrcWaypoint>(party).Add(new OrcWaypoint { Cell = new int3((int)Volcano.x + 30, 0, (int)Volcano.y) });
            Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.WanderingDragon, land.Now));
            string name = WanderingDragon.Of(em).Name.ToString();
            Wander(land, 3);
            DragonData d = Dragon.State(em);
            Assert.IsTrue(d.Alive, "o errante ficou com o ninho");
            Assert.AreEqual(name, d.Name.ToString(), "é o dragão do vulcão agora");
            Assert.AreEqual(WorldEventRules.NewGold, Count(em, Item.GoldBar), "tesouro novo e menor");
            Assert.AreEqual(WorldEventRules.NewCores, Count(em, Item.IgneousCore));
            Assert.IsTrue(Dragon.InTerritory(em, new float3(Volcano.x + 30, 0, Volcano.y)), "o território vale de novo");
            Assert.AreEqual(PatrolState.Returning, em.GetComponentData<PatrolParty>(party).State, "a patrulha sai do território");
            Assert.IsTrue(WanderingDragon.Of(em).TookNest);
        }

        /// <summary>A balista que derruba o errante também o faz atacar: ele tem de ficar os 60 s no chão antes, e não
        /// voltar ao ar no segundo seguinte.</summary>
        [Test]
        public void AWanderingDragonBroughtDown_StaysOnTheGroundForAMinute_AndOnlyThenAttacks()
        {
            using var land = new Land("Errante caido", Volcano);
            EntityManager em = land.Em;
            land.SetDay(70, 6f);
            Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.WanderingDragon, land.Now));
            Wander(land, 0);
            double now = WorldEvents.Of(em).EventAt + 10.0;
            WanderingDragon.During(em, now);
            WandererData d = WanderingDragon.Of(em);
            Assert.IsTrue(d.InAir, "em viagem");
            WanderingDragon.BallistaHit(em, ref d, DragonRules.FallDamage, d.Position, now);
            d.Raiding = true;
            d.Target = d.Position;
            WanderingDragon.Save(em, d);
            Assert.IsTrue(d.Grounded && !d.InAir, "caído, e não no ar");
            for (int s = 1; s < (int)DragonRules.FallSeconds; s++)
            {
                WanderingDragon.During(em, now + s);
                d = WanderingDragon.Of(em);
                Assert.IsTrue(d.Grounded && !d.InAir, $"no chão aos {s} s");
                Assert.AreEqual(0, d.Passes, "sem ataque");
            }
            WanderingDragon.During(em, now + DragonRules.FallSeconds + 0.5);
            WanderingDragon.During(em, now + DragonRules.FallSeconds + 1.5);
            Assert.IsTrue(WanderingDragon.Of(em).InAir, "e volta ao ar, para atacar");
        }

        static int Count(EntityManager em, Item item)
        {
            int n = 0;
            foreach (DragonTreasure t in em.GetBuffer<DragonTreasure>(Colony.Ensure(em))) if (t.Item == item) n += t.Count;
            return n;
        }

        [Test]
        public void AWanderingDragon_WithTheNestTaken_FightsOnTheThirdDay_LeavesOnTheFourth_AndTheVolcanoDragonKeeps50Ire()
        {
            using var land = new Land("Ninho ocupado", Volcano);
            EntityManager em = land.Em;
            land.SetDay(70, 6f);
            DragonData v = Dragon.State(em);
            Assert.IsTrue(v.Alive);
            v.Ire = 0f;
            Dragon.Save(em, v);
            Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.WanderingDragon, land.Now));
            Wander(land, 3);
            Assert.IsTrue(WanderingDragon.Of(em).Fought, "a luta no ar sobre o vulcão no terceiro dia");
            Assert.IsTrue(Dragon.State(em).Alive, "nenhum morre");
            Assert.IsFalse(WanderingDragon.Of(em).Gone);
            Assert.GreaterOrEqual(Dragon.State(em).Ire, WorldEventRules.VolcanoIreAfter);
            Wander(land, 1);
            Assert.IsTrue(WanderingDragon.Of(em).Gone, "foi embora no quarto dia");
            Assert.IsFalse(WanderingDragon.Of(em).TookNest);
            Assert.AreEqual(WorldEventPhase.After, WorldEvents.Of(em).Phase, "as presas ficam à metade");
            // Os 5 dias de Ira 50: mesmo que caia, volta a 50.
            v = Dragon.State(em);
            v.Ire = 5f;
            Dragon.Save(em, v);
            WorldEvents.Second(em, land.Now);
            Assert.AreEqual(WorldEventRules.VolcanoIreAfter, Dragon.State(em).Ire, 1e-3f);
            land.Days(WorldEventRules.VolcanoIreDays);
            v = Dragon.State(em);
            v.Ire = 5f;
            Dragon.Save(em, v);
            WorldEvents.Second(em, land.Now);
            Assert.AreEqual(5f, Dragon.State(em).Ire, 1e-3f, "passados os 5 dias, não");
        }

        // ------------------------------------------------------------------ 9 · migração

        /// <summary>F-001 (22/12): o clã sobe só 2 blocos, como os aldeões: durante os sinais a rota a pé
        /// toma o lugar da linha traçada, da borda ao lugar, sem degrau maior que isso.</summary>
        [Test]
        public void TheClansRoad_IsWalked_WithNoStepHigherThanTwo()
        {
            using var land = new Land("Migração a pé");
            EntityManager em = land.Em;
            TravelSystem travel = land.World.CreateSystemManaged<TravelSystem>();
            travel.PlanAtOnce = true;
            land.SetDay(70, 6f);
            Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.Migration, land.Now));
            for (int i = 0; i < 400 && !Migration.Of(em).Planned && Migration.Of(em).Tries < Migration.Of(em).MostTries; i++) WorldEvents.Second(em, land.Now);
            MigrationState m = Migration.Of(em);
            Assert.IsTrue(m.Planned, $"uma rota a pé ({m.Tries} tentativas)");
            Debug.Log($"[Migração] rota a pé na tentativa {m.Tries + 1}, {m.Length:0} blocos");
            DynamicBuffer<ClanRoute> route = Migration.Route(em);
            Assert.AreEqual(m.Edge, route[0].Cell.xz, "da borda");
            Assert.AreEqual(m.Destination, route[route.Length - 1].Cell.xz, "ao lugar");
            Assert.IsTrue(!m.LastResort || m.Isolated, "um lugar de onde o bando chega à vila a pé (ou o relevo isola a vila)");
            for (int i = 0; i + 1 < route.Length; i++)
                Assert.LessOrEqual(math.abs(route[i + 1].Cell.y - route[i].Cell.y), CharacterScale.MaxClimb, $"degrau em {route[i].Cell}");
        }

        [Test]
        public void AMigration_Travels2To4Days_InterceptedAndDispersedLeavesNoCampAndTheCarts_NotInterceptedMakesTwoCampsNeverThree()
        {
            using (var land = new Land("Migração"))
            {
                EntityManager em = land.Em;
                land.SetDay(70, 6f);
                Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.Migration, land.Now));
                MigrationState m = Migration.Of(em);
                Assert.That(m.Days, Is.InRange(WorldEventRules.ClanDaysMin, WorldEventRules.ClanDaysMax), "de 2 a 4 dias");
                Assert.That(m.Start, Is.InRange(WorldEventRules.ClanMin, WorldEventRules.ClanMax));
                Assert.AreEqual(WorldEventRules.ClanCarts, m.Carts);
                land.Days(WorldEventRules.SignDays + 0.05f);
                Assert.AreEqual(WorldEventPhase.Event, WorldEvents.Of(em).Phase);
                land.Days(m.Days - 0.2f);
                Assert.IsFalse(Migration.ClanCampStands(em), "ainda viajando");
                land.Days(0.5f);
                Assert.IsTrue(Migration.ClanCampStands(em), "chegou: o segundo acampamento");
                Migration.ClanCamp(em, out OrcCamp camp);
                Assert.AreEqual(m.Start, camp.Warriors, "com os guerreiros que chegaram");
                Assert.AreNotEqual(ClanId.None, camp.Clan, "com a identidade do clã");
                Assert.IsTrue(camp.Far && camp.CampId != 0, "um acampamento comum, longe da vila");
                Assert.IsFalse(WorldEvents.Possible(em).Contains(WorldEventKind.Migration), "com dois acampamentos, não é sorteada");
                // Forçada de novo, nunca três.
                land.Days(1f);
                Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.Migration, land.Now));
                land.Days(WorldEventRules.SignDays + WorldEventRules.ClanDaysMax + 0.5f);
                using var q = em.CreateEntityQuery(typeof(OrcCamp));
                Assert.AreEqual(1, q.CalculateEntityCount(), "nunca três");
            }
            using (var land = new Land("Migração dispersa"))
            {
                EntityManager em = land.Em;
                land.SetDay(70, 6f);
                Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.Migration, land.Now));
                land.Days(WorldEventRules.SignDays + 0.5f);
                MigrationState m = Migration.Of(em);
                m.Fallen = (m.Start + 1) / 2; // metade morta na interceptação
                Migration.Set(em, m);
                WorldEvents.Second(em, land.Now);
                Assert.IsTrue(Migration.Of(em).Dispersed, "disperso");
                land.Days(WorldEventRules.ClanDaysMax);
                Assert.IsFalse(Migration.ClanCampStands(em), "sem acampamento novo");
                int food = 0, iron = 0;
                using var q = em.CreateEntityQuery(typeof(GroundItem));
                using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
                foreach (GroundItem g in all) { if (g.Item == Item.Bread) food += g.Count; if (g.Item == Item.IronBar) iron += g.Count; }
                Assert.AreEqual(WorldEventRules.CartFood, food, "as carroças ficam com a carga");
                Assert.AreEqual(WorldEventRules.CartIron, iron);
            }
        }

        // ------------------------------------------------------------------ 10 · meteoros

        /// <summary>Cenas, defeito 15: "pular fase" (F9) nos sinais e de novo na chuva: o relógio vai até a noite
        /// marcada, as quedas acontecem nela, e o evento segue para o que ficou.</summary>
        [Test]
        public void SkippingAPhase_MakesTheMeteorsFall()
        {
            using var land = new Land("Pular fase");
            EntityManager em = land.Em;
            Assert.AreEqual(land.Now, WorldEvents.SkipPhase(em, land.Now), "sem evento, nada muda");
            Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.Meteors, land.Now));
            double night = WorldEvents.Of(em).EventAt;
            WorldEvents.SkipPhase(em, land.Now);
            Assert.AreEqual(WorldEventPhase.Event, WorldEvents.Of(em).Phase);
            Assert.AreEqual(night, land.Now, 1e-3, "o relógio foi até a noite da chuva");
            WorldEvents.SkipPhase(em, land.Now);
            foreach (MeteorCrater c in Meteors.Craters(em)) Assert.IsTrue(c.Fallen, "todas caíram");
            Assert.AreNotEqual(WorldEventPhase.Event, WorldEvents.Of(em).Phase, "a chuva acabou");
            for (int i = 0; i < 60 && WorldEvents.Of(em).Phase != WorldEventPhase.Idle; i++) WorldEvents.SkipPhase(em, land.Now);
            Assert.AreEqual(WorldEventPhase.Idle, WorldEvents.Of(em).Phase, "e o evento acaba");
        }

        [Test]
        public void AMeteorShower_Drops3To6_NoneWithin80OfASettlement_EachCraterHasSkyIron_AndAnOrcBandTakesTheNearestIn2Days()
        {
            using var land = new Land("Meteoros");
            EntityManager em = land.Em;
            land.SetDay(70, 6f);
            land.Town("Vau", new int2(600, 200));
            Entity colony = Colony.Ensure(em);
            var camp = new int2(150, 600);
            OrcCamps.Put(em, new OrcCamp { Location = camp, Center = new int3(camp.x, 0, camp.y), Built = true, Started = true, Supply = 30f, Warriors = 6, ChiefAlive = true });
            Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.Meteors, land.Now));
            DynamicBuffer<MeteorCrater> craters = Meteors.Craters(em);
            Assert.That(craters.Length, Is.InRange(3, 6));
            var roll = Unity.Mathematics.Random.CreateFromIndex(1);
            Assert.AreEqual(WorldEventRules.MeteorsSmall, Meteors.CountFor(WorldSize.Small, ref roll), "Pequeno: 3");
            for (int i = 0; i < 20; i++) Assert.That(Meteors.CountFor(WorldSize.Large, ref roll), Is.InRange(WorldEventRules.MeteorsLargeMin, WorldEventRules.MeteorsLargeMax), "Grande: 5 ou 6");
            List<float2> keep = Meteors.Keep(em);
            foreach (MeteorCrater c in craters)
            {
                Assert.GreaterOrEqual(Meteors.Nearest(keep, (float2)c.Column), WorldEventRules.MeteorKeepAway, "nenhum a menos de 80 de um assentamento ou vila");
                Assert.That(c.OreStart, Is.InRange(WorldEventRules.OreMin, WorldEventRules.OreMax), "cada cratera tem ferro-do-céu");
            }
            Assert.IsFalse(WorldEvents.SkyIronKnown(em));
            WorldEventState s = WorldEvents.Of(em);
            land.Advance(s.EventAt - land.Now);
            land.Hours(WorldEventRules.FallHours + 2f);
            craters = Meteors.Craters(em);
            foreach (MeteorCrater c in craters) Assert.IsTrue(c.Fallen);
            Assert.IsTrue(WorldEvents.SkyIronKnown(em), "o ferro-do-céu existe: as receitas aparecem");
            Assert.IsTrue(Recipes.ForVillage(em, RecipeOf(Item.Astrolabe)), "o astrolábio só depois da primeira chuva");
            // A cratera mais perto do acampamento: o bando orc chega em 2 dias.
            int nearest = -1;
            float best = float.MaxValue;
            for (int i = 0; i < craters.Length; i++)
            {
                float d = math.distance((float2)craters[i].Column, (float2)camp);
                if (d < best) { best = d; nearest = i; }
            }
            Assert.Greater(Meteors.Craters(em)[nearest].OrcsAt, 0.0);
            Assert.AreEqual(Meteors.Craters(em)[nearest].FallAt + WorldEventRules.OrcDays * Day, Meteors.Craters(em)[nearest].OrcsAt, 1.0);
            // Carregada, a cratera é cavada com o nódulo no fundo.
            MeteorCrater carved = Meteors.Craters(em)[nearest];
            land.Load((float2)carved.Column, 16);
            WorldEvents.Second(em, land.Now);
            land.Tick(2);
            carved = Meteors.Craters(em)[nearest];
            Assert.IsTrue(carved.Carved, "a cratera no chão");
            int sky = 0;
            foreach (MeteorOre o in Meteors.Ores(em)) if (o.Crater == nearest && land.Reader.Block(o.Cell) == BlockIds.SkyIron) sky++;
            Assert.AreEqual(carved.OreStart, sky, "o nódulo de ferro-do-céu");
            float supply = OrcCamps.FrontCamp(em).Supply;
            land.Days(WorldEventRules.OrcDays);
            land.Tick(2);
            carved = Meteors.Craters(em)[nearest];
            Assert.AreEqual(0, carved.Ore, "ninguém foi: os orcs levaram o minério");
            Assert.AreEqual(CraterTaker.Orcs, carved.Taken);
            Assert.AreEqual(supply + WorldEventRules.OrcSupply, OrcCamps.FrontCamp(em).Supply, 1e-3f, "Suprimento +20");
            sky = 0;
            foreach (MeteorOre o in Meteors.Ores(em)) if (o.Crater == nearest) sky++;
            Assert.AreEqual(0, sky);
        }

        static int RecipeOf(Item item)
        {
            for (int i = 0; i < Recipes.All.Length; i++) if (Recipes.All[i].Out == item) return i;
            return -1;
        }

        // ------------------------------------------------------------------ 11 · o estilhaço

        [Test]
        public void AStarShard_TakesTheIgneousCoresPlaceInTheCatalyst_OrSellsFor300()
        {
            bool found = false;
            foreach (RecipeDef r in Recipes.All)
            {
                if (r.Out != Item.Catalyst || r.In1 != Item.StarShard) continue;
                found = true;
                Assert.AreEqual(Profession.Alchemist, r.Profession);
                Assert.AreEqual(PartKind.AlchemyBench, r.Station);
                Assert.AreEqual(MageRules.CatalystCores, r.N1, "um estilhaço por núcleo");
                Assert.AreEqual(Item.IgneousCrystal, r.In2);
                Assert.AreEqual(MageRules.CatalystCrystals, r.N2);
            }
            Assert.IsTrue(found, "o catalisador com o estilhaço");
            Assert.AreEqual(300, ItemCatalog.Value(Item.StarShard), "ou vende por 300");
            // A lâmina estelar: a espada do Guarda, ataque 6,5.
            Assert.AreEqual(6.5f, WorldEventRules.StarBladeAttack);
            Assert.Greater(WorldEventRules.StarBladeAttack, Combat.Attack(Profession.Guard, true));
        }

        // ------------------------------------------------------------------ 12 · Pacífica

        [Test]
        public void OnPeaceful_OnlyMeteorShowersHappen_AndTheRaceIsWithNeighboursOnly()
        {
            using var land = new Land("Pacífica", Volcano);
            EntityManager em = land.Em;
            Defense.SetRules(em, new DefenseRules { Difficulty = Difficulty.Peaceful });
            CollectionAssert.AreEqual(new[] { WorldEventKind.Meteors }, WorldEvents.Possible(em), "só chuva de meteoros");
            land.SetDay(70, 6f);
            OrcCamps.Put(em, new OrcCamp { Location = new int2(150, 600), Built = true, Started = true, Supply = 30f, Warriors = 6 });
            Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.Meteors, land.Now));
            land.Advance(WorldEvents.Of(em).EventAt - land.Now);
            land.Hours(WorldEventRules.FallHours + 2f);
            foreach (MeteorCrater c in Meteors.Craters(em)) Assert.AreEqual(0.0, c.OrcsAt, "sem orcs na corrida");
        }

        // ------------------------------------------------------------------ 13 · save em cada fase

        static void Same(WorldEventState a, WorldEventState b, string what)
        {
            Assert.AreEqual(a.Kind, b.Kind, what);
            Assert.AreEqual(a.Phase, b.Phase, what);
            Assert.AreEqual(a.EventAt, b.EventAt, 1e-6, what);
            Assert.AreEqual(a.Count, b.Count, what);
            Assert.AreEqual(a.Gap, b.Gap, 1e-6, what);
            Assert.AreEqual(a.SkyIron, b.SkyIron, what);
        }

        [Test]
        public void TheSave_RoundTripsEveryPhaseOfEveryEvent()
        {
            // Erupção, dragão errante, migração e meteoros (no mundo com o vulcão).
            foreach (WorldEventKind kind in new[] { WorldEventKind.Eruption, WorldEventKind.WanderingDragon, WorldEventKind.Migration, WorldEventKind.Meteors })
            {
                var saves = new List<(string json, WorldEventState s, string tag)>();
                var checks = new List<System.Action<EntityManager>>();
                using (var land = new Land("Save " + kind, Volcano))
                {
                    EntityManager em = land.Em;
                    land.SetDay(70, 6f);
                    land.Town("Vau", new int2(600, 200)); // a corrida aos meteoros tem os vizinhos (o que ficou dura 3 dias)
                    Dragon.State(em);
                    Assert.IsTrue(WorldEvents.Force(em, kind, land.Now));
                    land.Hours(5f);
                    saves.Add((Json(em), WorldEvents.Of(em), "sinais"));
                    checks.Add(Check(em, kind));
                    land.Advance(WorldEvents.Of(em).EventAt - land.Now);
                    land.Hours(kind == WorldEventKind.Meteors ? 3f : 30f);
                    Assert.AreEqual(WorldEventPhase.Event, WorldEvents.Of(em).Phase, kind + ": no meio do evento");
                    saves.Add((Json(em), WorldEvents.Of(em), "evento"));
                    checks.Add(Check(em, kind));
                    for (int i = 0; i < 24 * 8 && WorldEvents.Of(em).Phase == WorldEventPhase.Event; i++) land.Hours(1f);
                    if (WorldEvents.Of(em).Phase == WorldEventPhase.After)
                    {
                        saves.Add((Json(em), WorldEvents.Of(em), "o que ficou"));
                        checks.Add(Check(em, kind));
                    }
                    else
                    {
                        // A migração não tem "depois" com prazo: o que ficou é o acampamento, para sempre.
                        Assert.AreEqual(WorldEventKind.Migration, kind, "só a migração vai direto ao fim");
                        saves.Add((Json(em), WorldEvents.Of(em), "o que ficou"));
                        checks.Add(Check(em, kind));
                    }
                }
                for (int i = 0; i < saves.Count; i++)
                {
                    using var after = new Land($"Depois {kind} {i}", Volcano);
                    Restore(after.Em, saves[i].json);
                    Same(saves[i].s, WorldEvents.Of(after.Em), $"{kind} · {saves[i].tag}");
                    checks[i](after.Em);
                    // E continua do mesmo ponto: um segundo depois, nada quebra.
                    WorldEvents.Second(after.Em, after.Em.GetComponentData<WorldTime>(Colony.Ensure(after.Em)).Seconds + 1.0);
                }
            }
            // Surto (coração vivo) e semente (coração morto), no pântano.
            foreach (bool seed in new[] { false, true })
            {
                var saves = new List<(string json, WorldEventState s, SurgeState g, float radius)>();
                using (var m = new SwampTests.Marsh(seed ? "Save semente" : "Save surto"))
                {
                    EntityManager em = m.Em;
                    m.RunVillagers = false;
                    if (seed) Swamps.KillHeart(em, m.Now);
                    Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.Surge, m.Now));
                    saves.Add((Json(em), WorldEvents.Of(em), Surge.Of(em), Swamps.Of(em).Radius));
                    m.SetHour(m.Day + 4, 12f);
                    m.Tick();
                    WorldEvents.Second(em, m.Now);
                    m.SetHour(m.Day + 1, 12f);
                    m.Tick();
                    WorldEvents.Second(em, m.Now);
                    Assert.AreEqual(WorldEventPhase.Event, WorldEvents.Of(em).Phase);
                    saves.Add((Json(em), WorldEvents.Of(em), Surge.Of(em), Swamps.Of(em).Radius));
                    if (!seed)
                    {
                        Swamps.WorkRoot(em, 1, SwampRules.RootSeconds, m.Now);
                        WorldEvents.Second(em, m.Now);
                        Assert.AreEqual(WorldEventPhase.After, WorldEvents.Of(em).Phase);
                        saves.Add((Json(em), WorldEvents.Of(em), Surge.Of(em), Swamps.Of(em).Radius));
                    }
                }
                foreach (var save in saves)
                {
                    using var after = new SwampTests.Marsh("Depois do surto");
                    after.RunVillagers = false;
                    Restore(after.Em, save.json);
                    Same(save.s, WorldEvents.Of(after.Em), "surto");
                    SurgeState g = Surge.Of(after.Em);
                    Assert.AreEqual(save.g.Seed, g.Seed);
                    Assert.AreEqual(save.g.Surging, g.Surging);
                    Assert.AreEqual(save.g.Receding, g.Receding);
                    Assert.AreEqual(save.g.SeedAt, g.SeedAt);
                    Assert.AreEqual(save.g.SeedRadius, g.SeedRadius);
                    Assert.AreEqual(save.g.SeedCore, g.SeedCore);
                    Assert.AreEqual(save.g.Withered, g.Withered);
                    Assert.AreEqual(save.radius, Swamps.Of(after.Em).Radius, 1e-3f);
                    Assert.AreEqual(save.g.SeedAlive && save.g.SeedCore, Swamp.SeedStands(Swamps.Site(after.Em)), "a semente no mapa do gerador");
                }
            }
        }

        /// <summary>O que um evento tem no save, conferido depois de carregar.</summary>
        static System.Action<EntityManager> Check(EntityManager em, WorldEventKind kind)
        {
            switch (kind)
            {
                case WorldEventKind.Eruption:
                {
                    int vents = Eruption.Vents(em).Length, flow = Eruption.Flow(em).Length, veins = Eruption.Veins(em).Length;
                    EruptionState e = Eruption.Of(em);
                    int reached = 0;
                    foreach (LavaFlowPoint p in Eruption.Flow(em)) if (p.Reached) reached++;
                    return r =>
                    {
                        Assert.AreEqual(vents, Eruption.Vents(r).Length, "as bocas");
                        Assert.AreEqual(flow, Eruption.Flow(r).Length, "o caminho da lava");
                        Assert.AreEqual(veins, Eruption.Veins(r).Length, "os veios");
                        Assert.AreEqual(e.AshUntil, Eruption.Of(r).AshUntil, 1e-6, "a cinza e o prazo");
                        int back = 0;
                        foreach (LavaFlowPoint p in Eruption.Flow(r)) if (p.Reached) back++;
                        Assert.AreEqual(reached, back, "a frente");
                    };
                }
                case WorldEventKind.WanderingDragon:
                {
                    WandererData d = WanderingDragon.Of(em);
                    int stops = WanderingDragon.Stops(em).Length, regions = WanderingDragon.Regions(em).Length;
                    return r =>
                    {
                        WandererData b = WanderingDragon.Of(r);
                        Assert.AreEqual(d.Name.ToString(), b.Name.ToString());
                        Assert.AreEqual(d.Health, b.Health, 1e-3f, "a vida");
                        Assert.AreEqual(d.Leg, b.Leg, "o caminho e o pouso");
                        Assert.AreEqual(d.Gone, b.Gone);
                        Assert.AreEqual(d.Fought, b.Fought);
                        Assert.AreEqual(d.TookNest, b.TookNest, "se ficou com o ninho");
                        Assert.AreEqual(stops, WanderingDragon.Stops(r).Length);
                        Assert.AreEqual(regions, WanderingDragon.Regions(r).Length);
                    };
                }
                case WorldEventKind.Migration:
                {
                    MigrationState m = Migration.Of(em);
                    int route = Migration.Route(em).Length;
                    bool camp = Migration.ClanCamp(em, out OrcCamp c);
                    return r =>
                    {
                        MigrationState b = Migration.Of(r);
                        Assert.AreEqual(m.Start, b.Start, "a gente");
                        Assert.AreEqual(m.Carts, b.Carts, "as carroças");
                        Assert.AreEqual(m.Days, b.Days, 1e-4f);
                        Assert.AreEqual(m.Destination, b.Destination);
                        Assert.AreEqual(route, Migration.Route(r).Length, "o caminho");
                        Assert.AreEqual(camp, Migration.ClanCamp(r, out OrcCamp bc), "o segundo acampamento");
                        if (camp) { Assert.AreEqual(c.Warriors, bc.Warriors); Assert.AreEqual(c.Alert, bc.Alert, 1e-3f); Assert.AreEqual(c.Clan, bc.Clan); }
                    };
                }
                default:
                {
                    var craters = new List<MeteorCrater>();
                    foreach (MeteorCrater c in Meteors.Craters(em)) craters.Add(c);
                    return r =>
                    {
                        DynamicBuffer<MeteorCrater> back = Meteors.Craters(r);
                        Assert.AreEqual(craters.Count, back.Length, "as crateras");
                        for (int i = 0; i < craters.Count; i++)
                        {
                            Assert.AreEqual(craters[i].Column, back[i].Column, "o lugar");
                            Assert.AreEqual(craters[i].Ore, back[i].Ore, "o que resta");
                            Assert.AreEqual(craters[i].Fallen, back[i].Fallen);
                            Assert.AreEqual(craters[i].OrcsAt, back[i].OrcsAt, 1e-6, "quem está a caminho");
                            Assert.AreEqual(craters[i].TownAt, back[i].TownAt, 1e-6);
                        }
                    };
                }
            }
        }
    }

    /// <summary>H4-7 no grupo desempenho: o segundo dos eventos com o evento mais pesado ativo (a erupção
    /// pondo o campo de basalto no chão de uma área que acabou de carregar).</summary>
    public class WorldEventPerformanceTests
    {
        [Test]
        public void TheHeaviestEvent_TheEruptionLayingItsBasaltField_StaysWithinAFewMillisecondsASecond()
        {
            using var land = new WorldEventTests.Land("Desempenho dos eventos", new float2(380f, 380f));
            EntityManager em = land.Em;
            land.SetDay(70, 6f);
            Dragon.State(em);
            Assert.IsTrue(WorldEvents.Force(em, WorldEventKind.Eruption, land.Now));
            land.Advance(WorldEvents.Of(em).EventAt - land.Now);
            land.Hours(30f);
            // Uma área do caminho carregada agora: os pontos alcançados vão ao chão, 4 por segundo (e um por quadro entre eles, fora daqui).
            LavaFlowPoint target = default;
            foreach (LavaFlowPoint p in Eruption.Flow(em)) if (p.Reached && math.distance((float2)p.Column, new float2(380f, 380f)) > 100f) { target = p; break; }
            land.Load((float2)target.Column, 48);
            var times = new List<double>();
            for (int i = 0; i < 30; i++)
            {
                land.Advance(1.0);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                WorldEvents.Second(em, land.Now);
                times.Add(clock.Elapsed.TotalMilliseconds);
                land.Tick();
            }
            times.Sort();
            double median = times[times.Count / 2], worst = times[times.Count - 1];
            Debug.Log($"[WorldEvents] segundo dos eventos com a erupção ativa: mediana {median:0.00} ms, pior {worst:0.00} ms (o campo de basalto entrando)");
            Assert.Less(median, 20.0, "o segundo dos eventos é barato");
        }
    }
}
