using System.Collections.Generic;
using System.IO;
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
    /// <summary>H4-1, Partes B a D, num salão profundo gerado de verdade (com ninho e ruína):
    /// luz, vela, rastejante, sentinela, ruína, tábuas, relíquia e o save (aceites 3 a 14).</summary>
    public class DeepCaveTests
    {
        const int Columns = 48;
        const float Dt = 0.25f;
        static ulong s_seed;
        static int s_hall = -1;

        /// <summary>A primeira semente cujo mundo de teste tem um salão profundo com ninho e ruína.</summary>
        internal static void FindHall()
        {
            if (s_hall >= 0) return;
            for (ulong seed = 1; seed < 200; seed++)
            {
                using var map = WorldMap.Create(seed, new int2(Columns * 16), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
                for (int i = 0; i < map.DeepHalls.Length; i++)
                {
                    DeepHall h = map.DeepHalls[i];
                    if (!h.HasRuin || !h.HasNest || h.Upper < 0) continue;
                    s_seed = seed;
                    s_hall = i;
                    Debug.Log($"[deep] semente {seed}, salão {i} em {h.Centre}, chão {h.Floor}, ninho {h.Nest}, porta {h.RuinDoor}");
                    return;
                }
            }
            Assert.Fail("nenhuma semente com salão profundo de ninho e ruína");
        }

        internal sealed class Deep : System.IDisposable
        {
            public readonly World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            public readonly ConstructionSystem Construction;
            public readonly StockSystem Stock;
            public readonly VillagerSystem Villagers;
            public readonly MechanicsSystem Mechanics;
            public readonly DeepCaveSystem Caves;
            public bool RunVillagers = true;
            public DeepHall Hall;
            public int HallIndex;
            public TerrainContext Ctx;

            public Deep(string name)
            {
                FindHall();
                World = new World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                Construction = World.CreateSystemManaged<ConstructionSystem>();
                Stock = World.CreateSystemManaged<StockSystem>();
                Villagers = World.CreateSystemManaged<VillagerSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                Mechanics = World.CreateSystemManaged<MechanicsSystem>();
                Caves = World.CreateSystemManaged<DeepCaveSystem>();
            }

            public void Create()
            {
                VoxelWorldConfig config = VoxelWorldBootstrap.ConfigForTest(s_seed, Columns);
                VoxelWorldBootstrap.CreateWorld(Em, config);
                Setup(config);
            }

            public void Setup(in VoxelWorldConfig config)
            {
                Ctx = VoxelWorldBootstrap.TerrainContextOf(Em);
                HallIndex = s_hall;
                Hall = Ctx.Map.DeepHalls[s_hall];
                Entity colony = Colony.Ensure(Em);
                Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
                if (!Em.HasComponent<ColonyRules>(colony)) Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
                Load(config);
            }

            public void Load(in VoxelWorldConfig config)
            {
                float reach = Hall.Reach * 1.3f;
                int2 lo = (int2)math.floor((Hall.Centre - reach) / 16f), hi = (int2)math.floor((Hall.Centre + reach) / 16f);
                VoxelWorldBootstrap.RequestLoadAroundSurface(Em, config, lo, hi, 1);
                Tick();
            }

            public void Unload(in VoxelWorldConfig config)
            {
                float reach = Hall.Reach * 1.3f;
                int2 lo = (int2)math.floor((Hall.Centre - reach) / 16f), hi = (int2)math.floor((Hall.Centre + reach) / 16f);
                for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                for (int y = config.MinY / 16; y < config.MaxY / 16; y++)
                    VoxelWorldBootstrap.RequestUnload(Em, new int3(x, y, z));
                Tick();
            }

            public void Tick(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    _streaming.Update(World.Unmanaged);
                    Construction.Update();
                    Stock.Update();
                    if (RunVillagers) Villagers.Update();
                    _edit.Update(World.Unmanaged);
                    Mechanics.Update();
                    Caves.Update();
                }
            }

            public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;

            public VoxelReader Reader => VoxelReader.Create(Em);

            /// <summary>Os pés no chão do salão numa coluna (null: parede, água ou fora).</summary>
            public int3? Floor(int2 column)
            {
                TerrainColumn c = TerrainGenerator.Column(column.x, column.y, Ctx);
                if (!c.HasDeep) return null;
                var feet = new int3(column.x, c.DeepFloor + 1, column.y);
                VoxelReader w = Reader;
                if (!w.IsLoaded(feet) || !Nav.IsStandable(ref w, feet) || w.Water(feet) > 0 || w.Water(feet - new int3(0, 1, 0)) > 0) return null;
                if (DeepHalls.At(Ctx.Map, VillagerBody.Centre(feet)) != HallIndex) return null;
                return feet;
            }

            /// <summary>Um lugar no escuro do salão, longe de cristal, cogumelo luminoso, ninho e ruína.</summary>
            public int3 DarkSpot(float minFromGlow = 12f, int skip = 0)
            {
                Caves.Light.Refresh(Em, Now, force: true);
                VoxelReader w = Reader;
                int r = (int)(Hall.Reach * 0.7f);
                for (int dz = -r; dz <= r; dz += 2)
                for (int dx = -r; dx <= r; dx += 2)
                {
                    int2 col = (int2)math.floor(Hall.Centre) + new int2(dx, dz);
                    int3? feet = Floor(col);
                    if (!feet.HasValue) continue;
                    bool far = true;
                    foreach (int3 g in Caves.Light.Glowing) if (math.distance((float3)g, (float3)feet.Value) < minFromGlow) far = false;
                    if (Hall.HasNest && math.distance((float3)Hall.Nest, (float3)feet.Value) < 10f) far = false;
                    if (Hall.HasRuin && math.distance((float2)Hall.RuinCorner + 4f, (float2)feet.Value.xz) < 10f) far = false;
                    if (!far || Caves.Light.IsLit(Em, ref w, feet.Value)) continue;
                    if (skip-- > 0) continue;
                    return feet.Value;
                }
                Assert.Fail("nenhum lugar escuro no salão");
                return default;
            }

            public DeepHallState State
            {
                get { Assert.IsTrue(DeepHalls.Find(Em, HallIndex, out DeepHallState s)); return s; }
                set => DeepHalls.Set(Em, value);
            }

            public List<(Entity E, DeepCreature C)> Creatures(DeepCreatureKind kind)
            {
                var list = new List<(Entity, DeepCreature)>();
                using var q = Em.CreateEntityQuery(typeof(DeepCreature));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                {
                    DeepCreature c = Em.GetComponentData<DeepCreature>(e);
                    if (c.Kind == kind && c.Hall == HallIndex) list.Add((e, c));
                }
                return list;
            }

            public void Dispose() => World.Dispose();
        }

        internal static void Rest(EntityManager em, Entity v)
        {
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Food = 1f;
            n.Energy = 1f;
            em.SetComponentData(v, n);
        }

        /// <summary>Aceite 1, a pé de verdade: do pé da fenda no salão profundo até a boca dela no
        /// salão de cima há caminho para um aldeão (a busca de caminho do jogo, no terreno gerado).</summary>
        [Test]
        public void TheFissure_IsWalkable_FromTheDeepHallToTheOneAbove()
        {
            using var deep = new Deep("Fenda");
            deep.RunVillagers = false;
            deep.Create();
            EntityManager em = deep.Em;
            VoxelWorldConfig config;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig))) config = q.GetSingleton<VoxelWorldConfig>();
            WorldMap map = deep.Ctx.Map;
            Assert.IsTrue(DeepCaveSystem.Mouth(map, deep.HallIndex, out float3 mouth) || deep.Hall.Upper < 0, "a fenda tem boca");
            if (deep.Hall.Upper < 0) Assert.Inconclusive("este salão se liga só a outro profundo");
            float2 lo = math.min(mouth.xz, deep.Hall.Centre), hi = math.max(mouth.xz, deep.Hall.Centre);
            foreach (DeepTunnel t in map.DeepTunnels)
                if (t.Fissure && t.HallB == deep.HallIndex) { lo = math.min(lo, math.min(t.A, t.B)); hi = math.max(hi, math.max(t.A, t.B)); }
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, (int2)math.floor((lo - 16f) / 16f), (int2)math.floor((hi + 16f) / 16f), 1);
            deep.Tick(2);
            VoxelReader w = deep.Reader;
            Assert.IsTrue(Nav.TryStandNear(ref w, (int2)math.floor(mouth.xz), (int)mouth.y, 4, out int3 top), "chão na boca da fenda");
            Assert.IsTrue(Nav.TryStandNear(ref w, deep.Hall.Entry.xz, deep.Hall.Entry.y, 4, out int3 bottom), "chão no pé da fenda");
            var path = new List<int3>();
            bool found = Nav.FindPath(ref w, bottom, new List<int3> { top }, path, 200000);
            Debug.Log($"[deep] fenda de {bottom} a {top}: {(found ? path.Count + " passos" : "sem caminho")}");
            Assert.IsTrue(found, "sobe-se a pé do salão profundo ao de cima");
        }

        // ------------------------------------------------------------------ B · luz

        /// <summary>Aceite 3: a 6 blocos de uma lamparina com linha livre, claro; atrás de uma parede, não.</summary>
        [Test]
        public void ALamp_LightsSixBlocksAway_ButNotBehindAWall()
        {
            using var deep = new Deep("Lamparina no fundo");
            deep.RunVillagers = false;
            deep.Create();
            EntityManager em = deep.Em;
            int3 lamp = deep.DarkSpot();
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Lamp, lamp, 0, out _, built: true, check: false));
            deep.Caves.Light.Refresh(em, deep.Now, force: true);
            VoxelReader w = deep.Reader;
            Assert.IsTrue(deep.Caves.Light.InCave(em, ref w, lamp), "o salão profundo é caverna");
            // Um ponto a 6 blocos, no mesmo chão, com linha livre.
            int3 lit = default;
            bool found = false;
            float3 source = (float3)lamp + new float3(0.5f, 1.2f, 0.5f);
            for (int a = 0; a < 16 && !found; a++)
            {
                float ang = a * math.PI / 8f;
                int2 col = lamp.xz + (int2)math.round(new float2(math.cos(ang), math.sin(ang)) * 6f);
                int3? feet = deep.Floor(col);
                if (!feet.HasValue || math.abs(feet.Value.y - lamp.y) > 1) continue;
                if (math.distance(source, VillagerBody.Centre(feet.Value) + new float3(0, 1, 0)) > CaveRules.LampRadius) continue;
                if (!DeepLight.Clear(ref w, source, VillagerBody.Centre(feet.Value) + new float3(0, 1, 0), lamp)) continue;
                lit = feet.Value;
                found = true;
            }
            Assert.IsTrue(found, "há chão a 6 blocos da lamparina");
            Assert.IsTrue(deep.Caves.Light.IsLit(em, ref w, lit), "a 6 blocos, com linha livre: no claro");

            // Uma parede de pedra entre os dois.
            int3 mid = (lamp + lit) / 2;
            for (int dy = -1; dy <= 4; dy++)
            for (int s = -2; s <= 2; s++)
            {
                int2 side = math.abs(lit.x - lamp.x) > math.abs(lit.z - lamp.z) ? new int2(0, s) : new int2(s, 0);
                int3 cell = new int3(mid.x + side.x, mid.y + dy, mid.z + side.y);
                if (!cell.Equals(lamp) && !cell.Equals(lit)) VoxelWorldBootstrap.RequestEdit(em, cell, BlockIds.Stone);
            }
            deep.Tick();
            deep.Caves.Light.Forget();
            deep.Caves.Light.Refresh(em, deep.Now, force: true);
            w = deep.Reader;
            Assert.IsFalse(deep.Caves.Light.IsLit(em, ref w, lit), "atrás de uma parede: no escuro");
        }

        /// <summary>Aceite 4: quem entra na caverna pega uma vela se houver; sem vela, entra e trabalha 30% mais devagar.</summary>
        [Test]
        public void AVillagerInTheCave_TakesACandle_WithoutOneWorksSlower()
        {
            using var deep = new Deep("Vela");
            deep.Create();
            EntityManager em = deep.Em;
            int3 spot = deep.DarkSpot();
            Entity pile = StockpileOps.Create(em, spot, new int2(1, 1));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Candle, 1);
            int3 beside = deep.Floor(spot.xz + new int2(2, 0)) ?? deep.Floor(spot.xz + new int2(-2, 0)) ?? deep.Floor(spot.xz + new int2(0, 2)) ?? spot;
            Entity v = ColonySetup.SpawnVillager(em, "Mineira", beside, Profession.Worker, 3);
            Rest(em, v);
            for (int i = 0; i < 400 && !em.HasComponent<Candle>(v); i++) { deep.Tick(); Rest(em, v); }
            if (!em.HasComponent<Candle>(v))
                Debug.Log($"[deep] sem vela: tarefa {em.GetComponentData<VillagerTask>(v).Kind}, quer vela {em.HasComponent<CandleWanted>(v)}, no estoque {Colony.Stock(em).Get(Item.Candle)}, pés {em.GetComponentData<VillagerBody>(v).Feet}");
            Assert.IsTrue(em.HasComponent<Candle>(v), "pegou uma vela do estoque");
            deep.Tick(4);
            Assert.IsTrue(em.GetComponentData<Candle>(v).Lit, "acesa na caverna");
            VoxelReader w = deep.Reader;
            Assert.IsFalse(deep.Caves.Light.InTheDark(em, ref w, v), "com a vela, no claro");

            // Sem vela no estoque: entra assim mesmo, e no escuro o trabalho anda 30% mais devagar.
            em.RemoveComponent<Candle>(v);
            deep.RunVillagers = false;
            deep.Tick(2);
            Entity other = ColonySetup.SpawnVillager(em, "Outro", deep.DarkSpot(), Profession.Worker, 4);
            Rest(em, other);
            deep.Caves.Light.Refresh(em, deep.Now, force: true);
            w = deep.Reader;
            Assert.IsTrue(deep.Caves.Light.InTheDark(em, ref w, other), "sem vela, no escuro");
            Debug.Log($"[deep] luz do sistema é a do teste: {ReferenceEquals(DeepLight.For(em), deep.Caves.Light)}; caverna nos pés: {deep.Caves.Light.InCave(em, ref w, em.GetComponentData<VillagerBody>(other).Feet)}");
            float dark = deep.Villagers.WorkSpeedNow(other);
            int3 feet = em.GetComponentData<VillagerBody>(other).Feet;
            int3 lampAt = deep.Floor(feet.xz + new int2(1, 0)) ?? deep.Floor(feet.xz + new int2(-1, 0)) ?? deep.Floor(feet.xz + new int2(0, 1)) ?? deep.Floor(feet.xz + new int2(0, -1)) ?? feet;
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Lamp, lampAt, 0, out _, built: true, check: false));
            deep.Caves.Light.Refresh(em, deep.Now, force: true);
            float lit = deep.Villagers.WorkSpeedNow(other);
            Debug.Log($"[deep] trabalho no escuro {dark:F3}, no claro {lit:F3}");
            Assert.AreEqual(CaveRules.DarkWork, dark / lit, 1e-3f, "30% mais devagar no escuro");
        }

        /// <summary>Aceite 6: a vela apaga depois de 10 s de luta corpo a corpo.</summary>
        [Test]
        public void ACandle_GoesOut_AfterTenSecondsOfMelee()
        {
            using var deep = new Deep("Vela na luta");
            deep.RunVillagers = false;
            deep.Create();
            EntityManager em = deep.Em;
            Entity v = ColonySetup.SpawnVillager(em, "Guarda", deep.DarkSpot(), Profession.Guard, 5);
            em.AddComponentData(v, new Candle { Left = 1f });
            deep.Tick(4);
            Assert.IsTrue(em.GetComponentData<Candle>(v).Lit);
            for (float t = 0f; t < 9f; t += Dt)
            {
                DeepCaveSystem.Melee(em, v, deep.Now, Dt);
                deep.Tick();
            }
            Assert.IsTrue(em.HasComponent<Candle>(v) && em.GetComponentData<Candle>(v).Lit, "9 s de luta: ainda acesa");
            for (float t = 0f; t < 2f; t += Dt)
            {
                DeepCaveSystem.Melee(em, v, deep.Now, Dt);
                deep.Tick();
            }
            Assert.IsFalse(em.HasComponent<Candle>(v), "passados 10 s, apagou");
        }

        // ------------------------------------------------------------------ C · rastejante e ninho

        /// <summary>Aceite 5: o rastejante ataca quem está no escuro e para na borda do claro quando
        /// ele entra na luz de uma lamparina; em 10 minutos nunca pisa no claro.</summary>
        [Test]
        public void ACrawler_AttacksInTheDark_AndNeverStepsIntoTheLight()
        {
            using var deep = new Deep("Rastejante");
            deep.RunVillagers = false;
            deep.Create();
            EntityManager em = deep.Em;
            deep.Tick(8);
            DeepHallState s = deep.State;
            s.Crawlers = 1;
            deep.State = s;
            // Um só rastejante, perto de quem está no escuro.
            foreach (var (e, _) in deep.Creatures(DeepCreatureKind.Crawler)) em.DestroyEntity(e);
            deep.Tick(8);
            var crawlers = deep.Creatures(DeepCreatureKind.Crawler);
            Assert.AreEqual(1, crawlers.Count, "o salão carregado tem o corpo do rastejante");
            int3 spot = deep.DarkSpot(minFromGlow: 8f);
            Entity v = ColonySetup.SpawnVillager(em, "Andarilho", spot, Profession.Worker, 6);
            Rest(em, v);
            DeepCreature c = crawlers[0].C;
            int3? near = deep.Floor(spot.xz + new int2(6, 0)) ?? deep.Floor(spot.xz + new int2(-6, 0)) ?? deep.Floor(spot.xz + new int2(0, 6));
            Assert.IsTrue(near.HasValue);
            c.Position = VillagerBody.Centre(near.Value);
            em.SetComponentData(crawlers[0].E, c);
            float before = em.GetComponentData<VillagerNeeds>(v).Health;
            for (int i = 0; i < 80; i++) deep.Tick();
            Assert.Less(em.GetComponentData<VillagerNeeds>(v).Health, before, "mordido no escuro");

            // Uma lamparina ao lado: no claro, o rastejante desiste e fica na borda.
            VillagerNeeds healed = em.GetComponentData<VillagerNeeds>(v);
            healed.Health = 1f;
            em.SetComponentData(v, healed);
            if (em.HasComponent<KnockedOut>(v)) em.RemoveComponent<KnockedOut>(v);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Lamp, spot + new int3(0, 0, 1), 0, out _, built: true, check: false));
            deep.Caves.Light.Refresh(em, deep.Now, force: true);
            int litSteps = 0, ticks = (int)(600f / Dt);
            float closest = float.MaxValue;
            // Os primeiros 10 s: a luz chegou até ele (não foi ele que pisou nela); ele sai.
            deep.Tick(40);
            for (int i = 0; i < ticks; i++)
            {
                deep.Tick();
                var now = deep.Creatures(DeepCreatureKind.Crawler);
                if (now.Count == 0) continue;
                VoxelReader w = deep.Reader;
                int3 feet = (int3)math.floor(now[0].C.Position + new float3(0f, 0.01f, 0f));
                if (deep.Caves.Light.IsLit(em, ref w, feet)) litSteps++;
                closest = math.min(closest, math.distance(now[0].C.Position, em.GetComponentData<VillagerBody>(v).Position));
            }
            Debug.Log($"[deep] rastejante: {litSteps} passos no claro em 10 min; mais perto do aldeão no claro: {closest:F1}");
            Assert.AreEqual(0, litSteps, "nunca pisa no claro");
            Assert.Greater(closest, Combat.MeleeReach, "não alcança quem está no claro");
        }

        /// <summary>Aceite 7: com o ninho destruído, a conta de rastejantes do salão não sobe mais;
        /// de pé, repõe um por dia.</summary>
        [Test]
        public void ADestroyedNest_StopsTheCrawlersComingBack()
        {
            using var deep = new Deep("Ninho");
            deep.RunVillagers = false;
            deep.Create();
            EntityManager em = deep.Em;
            deep.Tick(8);
            DeepHallState s = deep.State;
            s.Crawlers = 1;
            s.NextRefill = deep.Now + 2;
            deep.State = s;
            deep.Tick(16);
            Assert.AreEqual(2, deep.State.Crawlers, "de pé, o ninho repõe um");

            for (int dz = 0; dz <= 1; dz++)
            for (int dx = 0; dx <= 1; dx++)
                VoxelWorldBootstrap.RequestEdit(em, deep.Hall.Nest + new int3(dx, 0, dz), BlockIds.Air);
            deep.Tick(8);
            Assert.IsFalse(deep.State.Nest, "o ninho caiu");
            int count = deep.State.Crawlers;
            WorldTime time = em.GetComponentData<WorldTime>(Colony.Ensure(em));
            time.Seconds += 3 * WorldTime.DayLength;
            em.SetComponentData(Colony.Ensure(em), time);
            deep.Tick(16);
            Assert.AreEqual(count, deep.State.Crawlers, "sem ninho, a conta não sobe");
        }

        /// <summary>Aceite 12: com o salão descarregado e recarregado, os rastejantes, o ninho e a sentinela são os mesmos.</summary>
        [Test]
        public void UnloadingTheHall_KeepsItsNumbers()
        {
            using var deep = new Deep("Descarga");
            deep.RunVillagers = false;
            deep.Create();
            EntityManager em = deep.Em;
            VoxelWorldConfig config;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig))) config = q.GetSingleton<VoxelWorldConfig>();
            deep.Tick(8);
            DeepHallState s = deep.State;
            s.Crawlers = 3;
            s.Sentinel = SentinelState.Awake;
            s.RuinOpen = true;
            deep.State = s;
            deep.Tick(8);
            Assert.AreEqual(3, deep.Creatures(DeepCreatureKind.Crawler).Count);
            var sentinel = deep.Creatures(DeepCreatureKind.Sentinel);
            Assert.AreEqual(1, sentinel.Count);
            DeepCreature hurt = sentinel[0].C;
            hurt.Health = 50f;
            em.SetComponentData(sentinel[0].E, hurt);

            deep.Unload(config);
            deep.Tick(8);
            Assert.AreEqual(0, deep.Creatures(DeepCreatureKind.Crawler).Count, "sem terreno, sem corpo");
            Assert.AreEqual(0, deep.Creatures(DeepCreatureKind.Sentinel).Count);
            Assert.AreEqual(3, deep.State.Crawlers);
            Assert.AreEqual(50f, deep.State.SentinelHealth, 1e-3f);

            deep.Load(config);
            deep.Tick(8);
            Assert.AreEqual(3, deep.Creatures(DeepCreatureKind.Crawler).Count, "voltam pelos números");
            Assert.IsTrue(deep.State.Nest);
            sentinel = deep.Creatures(DeepCreatureKind.Sentinel);
            Assert.AreEqual(1, sentinel.Count);
            Assert.AreEqual(50f, sentinel[0].C.Health, 1e-3f, "a sentinela com a mesma vida");
        }

        // ------------------------------------------------------------------ D · cristal, ruína, tábuas

        /// <summary>Aceite 8: a picareta comum não tira cristal, e o bloco diz o motivo; a de ferro tira.</summary>
        [Test]
        public void Crystal_NeedsAnIronPickaxe()
        {
            using var deep = new Deep("Cristal");
            deep.Create();
            EntityManager em = deep.Em;
            VoxelReader w = deep.Reader;
            // Um cristal no chão do salão, ao alcance de quem fica ao lado.
            int3 crystal = default, stand = default;
            bool found = false;
            using (var keys = deep.Ctx.Map.DeepProps.GetKeyArray(Allocator.Temp))
                foreach (int3 k in keys)
                {
                    if (found || deep.Ctx.Map.DeepProps[k] != BlockIds.Crystal || w.Block(k) != BlockIds.Crystal) continue;
                    for (int d = 0; d < 4 && !found; d++)
                    {
                        int3 side = k + (d == 0 ? new int3(1, 0, 0) : d == 1 ? new int3(-1, 0, 0) : d == 2 ? new int3(0, 0, 1) : new int3(0, 0, -1));
                        if (Nav.IsStandable(ref w, side) && w.Water(side) == 0 && DeepHalls.At(deep.Ctx.Map, VillagerBody.Centre(side)) == deep.HallIndex)
                        {
                            crystal = k; stand = side; found = true;
                        }
                    }
                }
            Assert.IsTrue(found, "um cristal ao alcance");
            Entity miner = ColonySetup.SpawnVillager(em, "Mineiro", stand, Profession.Worker, 8);
            Rest(em, miner);
            em.AddComponentData(miner, new Candle { Left = 1f });
            Assert.IsTrue(ConstructionApi.SubmitDigCells(em, new[] { crystal }, out Entity site).Ok);
            for (int i = 0; i < 120; i++) { deep.Tick(); Rest(em, miner); }
            Assert.AreEqual(BlockIds.Crystal, deep.Reader.Block(crystal), "a picareta comum não tira");
            Assert.AreEqual(BlockReason.NeedsIronPickaxe, em.GetComponentData<ConstructionSite>(site).Reason, "o bloco diz o motivo");

            ToolGrade tools = em.HasComponent<ToolGrade>(miner) ? em.GetComponentData<ToolGrade>(miner) : default;
            tools.IronPickaxe = true;
            if (em.HasComponent<ToolGrade>(miner)) em.SetComponentData(miner, tools); else em.AddComponentData(miner, tools);
            for (int i = 0; i < 200 && deep.Reader.Block(crystal) == BlockIds.Crystal; i++) { deep.Tick(); Rest(em, miner); }
            Assert.AreNotEqual(BlockIds.Crystal, deep.Reader.Block(crystal), "a de ferro tira");
            int dropped = 0;
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var items = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in items) if (g.Item == Item.Crystal) dropped += g.Count;
            dropped += em.GetComponentData<Carrying>(miner).Item == Item.Crystal ? em.GetComponentData<Carrying>(miner).Count : 0;
            Assert.AreEqual(1, dropped, "um bloco, um cristal");
        }

        /// <summary>Aceite 9: abrir a porta acorda a sentinela; ela não sai do salão; morta, deixa o
        /// coração de pedra. A arca dá a relíquia e a tábua.</summary>
        [Test]
        public void OpeningTheRuin_WakesTheSentinel_WhoStaysInTheHall()
        {
            using var deep = new Deep("Ruína");
            deep.RunVillagers = false;
            deep.Create();
            EntityManager em = deep.Em;
            deep.Tick(8);
            var sentinel = deep.Creatures(DeepCreatureKind.Sentinel);
            Assert.AreEqual(1, sentinel.Count, "a sentinela dorme junto à arca");
            Assert.AreEqual(SentinelState.Dormant, deep.State.Sentinel);

            VoxelWorldBootstrap.RequestEdit(em, deep.Hall.RuinDoor, BlockIds.Air);
            VoxelWorldBootstrap.RequestEdit(em, deep.Hall.RuinDoor + new int3(0, 1, 0), BlockIds.Air);
            deep.Tick(8);
            Assert.IsTrue(deep.State.RuinOpen, "a porta cedeu");
            Assert.AreEqual(SentinelState.Awake, deep.State.Sentinel, "e a sentinela acordou");
            int relics = 0, tablets = 0;
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var items = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in items)
                {
                    if (g.Item == Item.Relic) relics += g.Count;
                    if (g.Item == Item.Tablet) tablets += g.Count;
                }
            Assert.AreEqual(1, relics, "uma relíquia");
            Assert.AreEqual(1, tablets, "e uma tábua");

            // Alguém no salão: ela vai atrás, sem nunca sair dele.
            Entity v = ColonySetup.SpawnVillager(em, "Isca", deep.DarkSpot(minFromGlow: 0f), Profession.Worker, 9);
            Rest(em, v);
            int outside = 0;
            for (int i = 0; i < 400; i++)
            {
                deep.Tick();
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                n.Health = 1f;
                em.SetComponentData(v, n);
                if (em.HasComponent<KnockedOut>(v)) em.RemoveComponent<KnockedOut>(v);
                foreach (var (_, c) in deep.Creatures(DeepCreatureKind.Sentinel))
                    if (DeepHalls.At(deep.Ctx.Map, c.Position) != deep.HallIndex) outside++;
            }
            Assert.AreEqual(0, outside, "a sentinela não sai do salão");

            sentinel = deep.Creatures(DeepCreatureKind.Sentinel);
            DeepCreature dying = sentinel[0].C;
            dying.Health = 0f;
            em.SetComponentData(sentinel[0].E, dying);
            deep.Tick(2);
            Assert.AreEqual(SentinelState.Dead, deep.State.Sentinel);
            int hearts = 0;
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var items = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in items) if (g.Item == Item.StoneHeart) hearts += g.Count;
            Assert.AreEqual(1, hearts, "o coração de pedra");
        }

        /// <summary>Aceite 10: a primeira tábua no estoque libera o lampião de cristal; a segunda, a
        /// bancada de alquimia; da sétima ruína em diante só há relíquia.</summary>
        [Test]
        public void Tablets_UnlockInTheirOrder_AndTheSeventhRuinHasOnlyARelic()
        {
            using var deep = new Deep("Tábuas");
            deep.RunVillagers = false;
            deep.Create();
            EntityManager em = deep.Em;
            int lamp = -1;
            for (int i = 0; i < Recipes.All.Length; i++) if (Recipes.All[i].Out == Item.CrystalLamp) lamp = i;
            Assert.IsFalse(Recipes.ForVillage(em, lamp), "o lampião pede a tábua");
            StringAssert.Contains("ruína", Recipes.Missing(em, lamp));

            Entity pile = StockpileOps.Create(em, deep.DarkSpot(), new int2(1, 1));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Tablet, 1);
            deep.Tick(8);
            Assert.AreEqual(1, DeepKnowledge.Of(em).TabletsIn);
            Assert.IsTrue(Recipes.ForVillage(em, lamp), "a primeira libera o lampião");
            Assert.IsFalse(DeepKnowledge.AlchemyUnlocked(em));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Tablet, 1);
            deep.Tick(8);
            Assert.IsTrue(DeepKnowledge.AlchemyUnlocked(em), "a segunda, a alquimia");

            // Seis tábuas já saíram de arcas: esta ruína só tem relíquia.
            DeepFinds finds = DeepKnowledge.Of(em);
            finds.TabletsOut = CaveRules.Tablets;
            DeepKnowledge.Set(em, finds);
            VoxelWorldBootstrap.RequestEdit(em, deep.Hall.RuinDoor, BlockIds.Air);
            VoxelWorldBootstrap.RequestEdit(em, deep.Hall.RuinDoor + new int3(0, 1, 0), BlockIds.Air);
            deep.Tick(8);
            int relics = 0, tablets = 0;
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var items = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in items)
                {
                    if (g.Item == Item.Relic) relics += g.Count;
                    if (g.Item == Item.Tablet) tablets += g.Count;
                }
            Assert.AreEqual(1, relics);
            Assert.AreEqual(0, tablets, "da sétima em diante, só relíquia");
        }

        /// <summary>Aceite 11: uma relíquia no pedestal soma 30 pontos ao rank.</summary>
        [Test]
        public void ARelicOnAPedestal_AddsThirtyToTheRank()
        {
            using var deep = new Deep("Pedestal");
            deep.RunVillagers = false;
            deep.Create();
            EntityManager em = deep.Em;
            int3 at = deep.DarkSpot();
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Pedestal, at, 0, out Entity pedestal, built: true, check: false));
            int before = TownScore.Compute(em).Total;
            em.AddComponentData(pedestal, new RelicShown { Look = 2 });
            TownScore after = TownScore.Compute(em);
            Assert.AreEqual(CaveRules.PedestalRank, after.FromRelics);
            Assert.AreEqual(before + CaveRules.PedestalRank, after.Total);
        }

        /// <summary>Aceite 13: a conta de luz com 40 fontes num salão, no quadro em que é refeita, não
        /// passa de 0,3 ms (mediana de 20 vezes). A conta é preguiçosa: refazer é juntar as fontes e o índice; cada pergunta depois disso é medida e mostrada à parte.</summary>
        [Test]
        public void TheLightCount_WithFortySources_StaysUnderAThirdOfAMillisecond()
        {
            using var deep = new Deep("Custo da luz");
            deep.RunVillagers = false;
            deep.Create();
            EntityManager em = deep.Em;
            var spots = new List<int3>();
            int r = (int)(deep.Hall.Reach * 0.8f);
            for (int dz = -r; dz <= r && spots.Count < 40; dz += 3)
            for (int dx = -r; dx <= r && spots.Count < 40; dx += 3)
            {
                int3? f = deep.Floor((int2)math.floor(deep.Hall.Centre) + new int2(dx, dz));
                if (f.HasValue) spots.Add(f.Value);
            }
            Assert.GreaterOrEqual(spots.Count, 40, "40 lugares para as fontes");
            var parts = new List<Entity>();
            foreach (int3 s in spots)
            {
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Lamp, s, 0, out Entity p, built: true, check: false));
                parts.Add(p);
            }
            var times = new List<double>();
            var asks = new List<double>();
            var clock = new System.Diagnostics.Stopwatch();
            for (int round = 0; round < 21; round++)
            {
                // Uma fonte anda: a conta é refeita.
                MechanicalPart moved = em.GetComponentData<MechanicalPart>(parts[round % parts.Count]);
                moved.Anchor += new int3(0, 0, round % 2 == 0 ? 1 : -1);
                em.SetComponentData(parts[round % parts.Count], moved);
                VoxelReader w = deep.Reader;
                clock.Restart();
                deep.Caves.Light.Refresh(em, ref w, deep.Now + round, force: true);
                clock.Stop();
                if (round > 0) times.Add(clock.Elapsed.TotalMilliseconds);
                // E as perguntas do quadro: quem está no salão (12 lugares).
                clock.Restart();
                for (int k = 0; k < 12; k++) deep.Caves.Light.IsLit(em, ref w, spots[(k * 7 + round) % spots.Count]);
                clock.Stop();
                if (round > 0) asks.Add(clock.Elapsed.TotalMilliseconds / 12.0);
            }
            times.Sort();
            asks.Sort();
            double median = times[times.Count / 2];
            Debug.Log($"[deep] conta de luz com {deep.Caves.Light.Sources} fontes: refeita em {median:F3} ms (mediana; pior {times[times.Count - 1]:F3}); cada pergunta depois dela {asks[asks.Count / 2]:F4} ms");
            Assert.Less(median, 0.3, "refazer a conta: até 0,3 ms");
        }

        /// <summary>Aceite 14: ida e volta no save: salão com ninho e 3 rastejantes; ruína aberta com
        /// a sentinela ferida; aldeão com vela pela metade; duas tábuas achadas; relíquia no pedestal.</summary>
        [Test]
        public void DeepCaves_RoundTrip()
        {
            string folder = Path.Combine(Path.GetTempPath(), "aconchego-deep-" + System.Guid.NewGuid().ToString("N"));
            int3 spot;
            try
            {
                using (var deep = new Deep("Antes do save"))
                {
                    deep.RunVillagers = false;
                    deep.Create();
                    EntityManager em = deep.Em;
                    deep.Tick(8);
                    DeepHallState s = deep.State;
                    s.Crawlers = 3;
                    s.Found = true;
                    deep.State = s;
                    VoxelWorldBootstrap.RequestEdit(em, deep.Hall.RuinDoor, BlockIds.Air);
                    VoxelWorldBootstrap.RequestEdit(em, deep.Hall.RuinDoor + new int3(0, 1, 0), BlockIds.Air);
                    deep.Tick(8);
                    var sentinel = deep.Creatures(DeepCreatureKind.Sentinel);
                    DeepCreature hurt = sentinel[0].C;
                    hurt.Health = 33f;
                    em.SetComponentData(sentinel[0].E, hurt);
                    spot = deep.DarkSpot();
                    Entity v = ColonySetup.SpawnVillager(em, "Com vela", spot, Profession.Worker, 10);
                    em.AddComponentData(v, new Candle { Left = 0.5f, Lit = true });
                    DeepKnowledge.Set(em, new DeepFinds { TabletsOut = 2, TabletsIn = 2, CrawlerSeen = true });
                    Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Pedestal, spot + new int3(2, 0, 0), 0, out Entity pedestal, built: true, check: false));
                    em.AddComponentData(pedestal, new RelicShown { Look = 4 });
                    GameSave.Save(em, folder);
                }

                using var after = new Deep("Depois do save");
                after.RunVillagers = false;
                EntityManager restored = after.Em;
                GameSave.ColonyDto dto = GameSave.BeginLoad(restored, folder);
                using (var q = restored.CreateEntityQuery(typeof(VoxelWorldConfig)))
                    after.Setup(q.GetSingleton<VoxelWorldConfig>());
                GameSave.RestoreColony(restored, dto);
                Colony.SetClock(restored, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
                DeepHallState r = after.State;
                Assert.AreEqual(3, r.Crawlers);
                Assert.IsTrue(r.Nest && r.Found && r.RuinOpen);
                Assert.AreEqual(SentinelState.Awake, r.Sentinel);
                Assert.AreEqual(33f, r.SentinelHealth, 1e-3f, "a sentinela ferida");
                Assert.AreEqual(2, DeepKnowledge.Of(restored).TabletsIn);
                Assert.IsTrue(DeepKnowledge.AlchemyUnlocked(restored));
                Assert.IsTrue(DeepKnowledge.Of(restored).CrawlerSeen);
                using (var q = restored.CreateEntityQuery(typeof(Candle)))
                using (var candles = q.ToComponentDataArray<Candle>(Allocator.Temp))
                {
                    Assert.AreEqual(1, candles.Length);
                    Assert.AreEqual(0.5f, candles[0].Left, 1e-4f, "a vela pela metade");
                }
                Assert.AreEqual(1, DeepCaveSystem.RelicsShown(restored), "a relíquia no pedestal");
                after.Tick(8);
                Assert.AreEqual(3, after.Creatures(DeepCreatureKind.Crawler).Count, "os corpos voltam");
                Assert.AreEqual(33f, after.Creatures(DeepCreatureKind.Sentinel)[0].C.Health, 1e-3f);
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
    /// <summary>H4-1, custo por quadro (grupo desempenho): 12 aldeões num salão profundo com quatro
    /// rastejantes e a sentinela acordada; o sistema das cavernas medido sozinho, 600 quadros.</summary>
    public class DeepCavePerformanceTests
    {
        [Test]
        public void TwelveVillagersInADeepHall_TheCaveSystemStaysCheap()
        {
            using var deep = new DeepCaveTests.Deep("Custo das cavernas");
            deep.Create();
            EntityManager em = deep.Em;
            deep.Tick(8);
            DeepHallState s = deep.State;
            s.Crawlers = 4;
            s.RuinOpen = true;
            s.Sentinel = SentinelState.Awake;
            deep.State = s;
            var people = new List<Entity>();
            for (int i = 0; i < 12; i++)
            {
                Entity v = ColonySetup.SpawnVillager(em, "Mineiro " + i, deep.DarkSpot(minFromGlow: 0f, skip: i), i % 3 == 0 ? Profession.Guard : Profession.Worker, (uint)(20 + i));
                if (i % 2 == 0) em.AddComponentData(v, new Candle { Left = 1f });
                people.Add(v);
            }
            deep.Tick(20);
            var times = new List<double>();
            var clock = new System.Diagnostics.Stopwatch();
            for (int frame = 0; frame < 600; frame++)
            {
                foreach (Entity v in people)
                {
                    DeepCaveTests.Rest(em, v);
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                    n.Health = 1f;
                    em.SetComponentData(v, n);
                    if (em.HasComponent<KnockedOut>(v)) em.RemoveComponent<KnockedOut>(v);
                }
                deep.RunVillagers = true;
                deep.Tick();
                clock.Restart();
                deep.Caves.Update();
                clock.Stop();
                times.Add(clock.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            double median = times[times.Count / 2], p95 = times[(int)(times.Count * 0.95)];
            Debug.Log($"[deep] sistema das cavernas com 12 aldeões, {deep.Creatures(DeepCreatureKind.Crawler).Count} rastejantes e a sentinela: mediana {median:F3} ms, 95% {p95:F3} ms, pior {times[times.Count - 1]:F3} ms");
            Assert.Less(median, 1.0, "mediana abaixo de 1 ms por quadro");
        }
    }
}
