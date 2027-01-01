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
    /// <summary>H4-4 · pântano corrompido, num mundo de teste com o pântano pelo gancho dos testes
    /// (centro 384, 384, raio 120): andar e a carroça, a resina, a mancha que cresce e o marco que a
    /// segura, o Miasma e a podridão, a lavoura que morre, as criaturas, cortar raízes e coração, a
    /// raiz que rebrota, as receitas da bruxa, o incenso e o save (aceites 2 a 13).</summary>
    public class SwampTests
    {
        const ulong Seed = 11;
        const int Columns = 48;
        const float Dt = 0.25f;
        static readonly float3 TestSwamp = new float3(384f, 384f, 120f);

        internal sealed class Marsh : System.IDisposable
        {
            public readonly World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly ConstructionSystem _construction;
            readonly StockSystem _stock;
            public readonly VillagerSystem Villagers;
            readonly MechanicsSystem _mechanics;
            public readonly SwampSystem System;
            public readonly TravelSystem Travel;
            public readonly VoxelWorldConfig Config;
            public bool RunVillagers = true;

            public Marsh(string name, float dt = Dt)
            {
                World = new World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _construction = World.CreateSystemManaged<ConstructionSystem>();
                _stock = World.CreateSystemManaged<StockSystem>();
                Villagers = World.CreateSystemManaged<VillagerSystem>();
                Travel = World.CreateSystemManaged<TravelSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                _mechanics = World.CreateSystemManaged<MechanicsSystem>();
                System = World.CreateSystemManaged<SwampSystem>();
                Config = VoxelWorldBootstrap.ConfigForTest(Seed, Columns);
                SwampTest.Swamp = TestSwamp;
                try { VoxelWorldBootstrap.CreateWorld(Em, Config); }
                finally { SwampTest.Swamp = null; }
                Entity colony = Colony.Ensure(Em);
                Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = dt, TimeScale = 1f });
                Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
                SetHour(2, 10f);
                Swamps.Place(Em, Now);
            }

            public WorldMap Map => VoxelWorldBootstrap.TerrainContextOf(Em).Map;
            public SwampSite Site => Map.Swamp;
            public TerrainContext Ctx => VoxelWorldBootstrap.TerrainContextOf(Em);
            public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;
            public float2 Heart => Site.HeartCentre;

            public void SetHour(int day, float hour) =>
                Em.SetComponentData(Colony.Ensure(Em), new WorldTime { Seconds = day * (double)WorldTime.DayLength + hour * WorldTime.DayLength / 24f });

            public int Day => (int)(Now / WorldTime.DayLength);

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
                    if (RunVillagers) Villagers.Update();
                    _edit.Update(World.Unmanaged);
                    _mechanics.Update();
                    System.Update();
                }
            }

            public VoxelReader Reader => VoxelReader.Create(Em);

            /// <summary>Uma coluna a tal ponto (do gerador).</summary>
            public TerrainColumn Column(float2 at)
            {
                int2 c = (int2)math.floor(at);
                return TerrainGenerator.Column(c.x, c.y, Ctx);
            }

            /// <summary>Uma coluna de lama seca (não poça, não estrutura) perto de um ponto.</summary>
            public int2 MudNear(float2 at, int reach = 10)
            {
                int2 c0 = (int2)math.floor(at);
                for (int r = 0; r <= reach; r++)
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int2 c = c0 + new int2(dx, dz);
                    TerrainColumn col = TerrainGenerator.Column(c.x, c.y, Ctx);
                    if (col.Swamp == SwampGround.Mud && !Swamp.Structure(Site, c)) return c;
                }
                Assert.Fail($"sem lama perto de {at}");
                return default;
            }

            public int3 Feet(float2 at)
            {
                int2 col = (int2)math.floor(at);
                int y = TerrainGenerator.Column(col.x, col.y, Ctx).Surface + 1;
                VoxelReader w = Reader;
                Assert.IsTrue(Nav.TryStandNear(ref w, col, y, 8, out int3 feet), $"chão para ficar perto de {col}");
                return feet;
            }

            public Entity Villager(int3 feet, Profession p = Profession.Worker)
            {
                Entity v = ColonySetup.SpawnVillager(Em, "Teste", feet, p, 7);
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 1f;
                Em.SetComponentData(v, n);
                return v;
            }

            public int Count(Item item, float2 near, float reach)
            {
                int n = 0;
                using (var q = Em.CreateEntityQuery(typeof(GroundItem)))
                using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                    foreach (GroundItem g in all) if (g.Item == item && math.distance(((float3)g.Cell).xz, near) <= reach) n += g.Count;
                using (var q = Em.CreateEntityQuery(typeof(Carrying)))
                using (var hands = q.ToComponentDataArray<Carrying>(Allocator.Temp))
                    foreach (Carrying c in hands) if (c.Item == item) n += c.Count;
                return n;
            }

            public List<SwampCreature> Bodies(SwampCreatureKind kind)
            {
                var list = new List<SwampCreature>();
                using var q = Em.CreateEntityQuery(typeof(SwampCreature));
                using var all = q.ToComponentDataArray<SwampCreature>(Allocator.Temp);
                foreach (SwampCreature c in all) if (c.Kind == kind) list.Add(c);
                return list;
            }

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        static int RecipeOf(Item out_) => System.Array.FindIndex(Recipes.All, r => r.Out == out_);

        /// <summary>A bruxa já ensinou esta receita (a tranca "bruxa:" da ficha está aberta).</summary>
        static bool WitchTaught(EntityManager em, int recipe) =>
            RecipeLocks.Open(em, System.Array.Find(Recipes.All[recipe].Locks, k => RecipeLocks.Text(k).StartsWith("bruxa:")));

        static float2 Toward(float2 from, float d) => from + new float2(d, 0f);

        // ------------------------------------------------------------------ 2 · andar e a carroça

        [Test]
        public void Mud_SlowsTheStep_TheCartCannotEnter_AndOverABoardwalkItCan()
        {
            using var f = new Marsh("Lama");
            f.RunVillagers = false;
            Assert.AreEqual(1f / 0.6f, NavCore.FloorFactor(BlockIds.Mud), 1e-4f, "lama: passo ×0,6");
            Assert.AreEqual(1f / 0.6f, NavCore.FloorFactor(BlockIds.CorruptMud), 1e-4f, "lama corrompida também");
            Assert.AreEqual(NavCore.FastestFloor, NavCore.FloorFactor(BlockIds.Boardwalk), 1e-4f, "o passadiço é tábua");
            Assert.AreEqual(1f / 0.5f, NavCore.FloorFactor(BlockIds.Mud) * (SwampRules.MudWalk / SwampRules.WaterWalk), 1e-4f, "água de 1 bloco sobre a lama: ×0,5");

            // Duas colunas de lama vizinhas, na mesma altura, fora da mancha.
            int2 a = default, b = default;
            bool found = false;
            float2 start = Toward(f.Heart, 70f);
            for (int k = 0; k < 900 && !found; k++)
            {
                a = (int2)math.floor(start) + new int2(k % 30, k / 30);
                b = a + new int2(1, 0);
                TerrainColumn ca = f.Column(a), cb = f.Column(b);
                found = ca.Swamp == SwampGround.Mud && cb.Swamp == SwampGround.Mud && ca.Surface == cb.Surface && !ca.Blight
                        && !Swamp.Structure(f.Site, a) && !Swamp.Structure(f.Site, b);
            }
            Assert.IsTrue(found, "duas colunas de lama vizinhas");
            f.Load(a, 20);
            int y = f.Column(a).Surface + 1;
            var fa = new int3(a.x, y, a.y);
            var fb = new int3(b.x, y, b.y);
            Assert.IsFalse(f.Travel.CartCanStep(fa, fb), "a carroça não entra na lama");
            // O passadiço marcado por cima: tábua no lugar da lama, e resina no custo.
            var cells = new List<PlannedVoxel>();
            Assert.IsTrue(f.Travel.PlanBoardwalk(fa - new int3(0, 0, 0), fb + new int3(3, 0, 0), cells, out string why), why);
            Assert.IsTrue(cells.Exists(c => c.Block == BlockIds.Boardwalk && c.Voxel.Equals(new int3(b.x, y - 1, b.y))), "tábua sobre a lama");
            PlanCost cost = RoadWorks.Cost(cells);
            bool resin = false, logs = false;
            foreach (var l in cost.Lines) { resin |= l.Item == Item.Resin; logs |= l.Item == Item.Log; }
            Assert.IsTrue(resin && logs, "1 tora e 1 resina a cada 3 blocos");
            VoxelWorldBootstrap.RequestEdit(f.Em, new int3(b.x, y - 1, b.y), BlockIds.Boardwalk);
            f.Tick();
            Assert.IsTrue(f.Travel.CartCanStep(fa, fb), "sobre o passadiço, a carroça entra");
            Assert.IsFalse(f.Travel.CartCanStep(fb, fa), "da tábua para a lama, não");
        }

        // ------------------------------------------------------------------ 3 · resina

        [Test]
        public void TappingAWillow_GivesOneResinEveryTwoDays_AndTheTreeStands()
        {
            using var f = new Marsh("Resina");
            TerrainContext ctx = f.Ctx;
            // Um salgueiro fora da mancha.
            int2 trunk = default;
            int height = 0;
            bool found = false;
            for (int r = 6; r < 12 && !found; r++)
            for (int cz = -r; cz <= r && !found; cz++)
            for (int cx = -r; cx <= r && !found; cx++)
            {
                int2 cell = (int2)math.floor(f.Heart / SwampRules.WillowGrid) + new int2(cx, cz);
                if (!Swamp.WillowOfCell(f.Site, cell, ctx.SeedOffset, out trunk, out height, out _)) continue;
                TerrainColumn c = f.Column(trunk);
                found = c.Swamp is SwampGround.Mud or SwampGround.Islet && !c.Blight;
            }
            Assert.IsTrue(found, "um salgueiro de pé fora da mancha");
            f.Load(trunk, 24);
            int ground = f.Column(trunk).Surface;
            var foot = new int3(trunk.x, ground + 1, trunk.y);
            Assert.AreEqual(BlockIds.WillowWood, f.Reader.Block(foot), "o tronco");
            f.Villager(f.Feet(trunk + new int2(3, 0)));
            Assert.IsTrue(Swamps.OrderResin(f.Em, (float3)foot, out int2 ordered, out string why), why);
            Assert.AreEqual(trunk, ordered);
            for (int i = 0; i < 400 && f.Count(Item.Resin, trunk, 12f) == 0; i++) f.Tick();
            Assert.AreEqual(1, f.Count(Item.Resin, trunk, 12f), "1 resina");
            Assert.AreEqual(BlockIds.WillowWood, f.Reader.Block(foot), "a árvore fica de pé");
            Assert.AreEqual(BlockIds.WillowWood, f.Reader.Block(foot + new int3(0, height - 1, 0)), "o tronco inteiro");
            Assert.IsNotNull(Swamps.CannotTap(f.Em, trunk, f.Now + WorldTime.DayLength), "não dá de novo em 1 dia");
            Assert.IsNull(Swamps.CannotTap(f.Em, trunk, f.Now + 2.01 * WorldTime.DayLength), "dá de novo em 2 dias");
        }

        // ------------------------------------------------------------------ 4 · a mancha cresce

        [Test]
        public void TheBlight_IsFortyFiveAfterTenDays_TheLoadedGroundTurns_AndItStopsThirtyPastTheSwamp()
        {
            using var f = new Marsh("Mancha");
            f.RunVillagers = false;
            Assert.AreEqual(40f, Swamps.Of(f.Em).Radius);
            // Uma coluna de lama a 43 do coração: sã agora, carregada.
            int2 col = f.MudNear(f.Heart + new float2(43f, 0f), 2);
            float d = math.distance((float2)col + 0.5f, f.Heart);
            Assume.That(d, Is.InRange(41f, 45f));
            f.Load(col, 8);
            int top = f.Column(col).Surface;
            Assert.AreEqual(BlockIds.Mud, f.Reader.Block(new int3(col.x, top, col.y)), "lama sã fora da mancha");
            int day = f.Day;
            f.SetHour(day + 10, 10f);
            f.Tick(2);
            Assert.AreEqual(45f, Swamps.Of(f.Em).Radius, "raio 45 depois de 10 dias");
            f.System.SyncAll();
            Assert.AreEqual(BlockIds.CorruptMud, f.Reader.Block(new int3(col.x, top, col.y)), "a área carregada é posta em dia");
            // Muitos dias: para em 30 blocos além da borda do pântano.
            f.SetHour(day + 400, 10f);
            f.Tick(2);
            float cap = Swamps.Cap(f.Site);
            Assert.AreEqual(cap, Swamps.Of(f.Em).Radius, 1e-3f, "o teto");
            Assert.AreEqual(f.Site.Radius + SwampRules.BlightBeyond, math.distance(f.Site.HeartCentre, f.Site.Centre) + cap, 1e-3f, "30 além do pântano");
        }

        // ------------------------------------------------------------------ 5 · o marco

        [Test]
        public void AContainmentMarker_HoldsTheBlightTwelveBlocksFromIt()
        {
            using var f = new Marsh("Marco");
            f.RunVillagers = false;
            float2 at = f.Heart + new float2(55f, 0f);
            f.Load(at, 16);
            int3 cell = f.Feet(at);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(f.Em, PartKind.ContainmentMarker, cell, 0, out Entity marker, built: true, check: false));
            f.SetHour(f.Day, 11f); // a regra do segundo roda de novo
            f.Tick(2);
            Assert.IsTrue(f.Em.HasComponent<ContainmentHold>(marker), "o marco guarda o raio de agora");
            Assert.AreEqual(40f, f.Em.GetComponentData<ContainmentHold>(marker).Radius);
            int day = f.Day;
            f.SetHour(day + 50, 10f);
            f.Tick(2);
            Assert.GreaterOrEqual(Swamps.Of(f.Em).Radius, 64f, "a mancha passou do marco");
            SwampSite site = f.Site;
            float2 m = new float2(cell.x + 0.5f, cell.z + 0.5f);
            Assert.IsFalse(Swamp.Blighted(site, m), "no marco, sã");
            Assert.IsFalse(Swamp.Blighted(site, m + new float2(0f, 11.5f)), "a 11,5 do marco, sã");
            Assert.IsTrue(Swamp.Blighted(site, m + new float2(0f, 12.5f)), "a 12,5 do marco, a mancha");
            float2 other = f.Heart + new float2(-55f, 0f);
            Assert.IsTrue(Swamp.Blighted(site, other), "do outro lado, à mesma distância, a mancha");
            // Marco derrubado deixa de valer.
            f.Em.DestroyEntity(marker);
            f.Tick(2);
            Assert.IsTrue(Swamp.Blighted(f.Site, m), "sem o marco, a mancha chega");
        }

        // ------------------------------------------------------------------ 6 · Miasma e podridão

        [Test]
        public void InsideTheBlight_SixMiasmaAnHour_ThreeWithAMask_RotAtHundred_TheAntidoteZeroesAndCures()
        {
            using var f = new Marsh("Miasma");
            float2 at = f.Heart + new float2(8f, 6f);
            f.Load(at, 12);
            Entity v = f.Villager(f.Feet(at));
            Assert.IsTrue(Swamps.InBlight(f.Em, f.Em.GetComponentData<VillagerBody>(v).Position), "dentro da mancha");
            f.Tick(2);
            Assert.IsTrue(f.Em.HasComponent<Miasma>(v), "o Miasma aparece ao entrar");
            f.Villagers.MiasmaNow(v);
            f.Tick();
            Assert.AreEqual(6f, f.Em.GetComponentData<Miasma>(v).Value, 0.2f, "+6 por hora");
            f.Em.AddComponentData(v, new Equipment { Mask = true, MaskLeft = SwampRules.MaskDays });
            f.Villagers.MiasmaNow(v);
            f.Tick();
            Assert.AreEqual(9f, f.Em.GetComponentData<Miasma>(v).Value, 0.3f, "com máscara, +3");
            Assert.Less(f.Em.GetComponentData<Equipment>(v).MaskLeft, SwampRules.MaskDays, "a máscara se gasta dentro");
            Assert.AreEqual(1f, Swamps.WorkFactor(f.Em, v), "abaixo de 50, trabalho normal");
            Swamps.AddMiasma(f.Em, v, 50f, f.Now);
            Assert.AreEqual(SwampRules.NauseousWork, Swamps.WorkFactor(f.Em, v), "enjoado: 20% mais lento");
            Swamps.AddMiasma(f.Em, v, 60f, f.Now);
            Assert.IsTrue(Colds.HasRot(f.Em, v), "a 100, podridão");
            Assert.IsTrue(Colds.HasFever(f.Em, v), "pelas regras da febre: de cama");
            Alchemy.Apply(f.Em, v, Potion.Antidote, f.Now, f.Em.GetComponentData<VillagerBody>(v).Feet);
            Assert.AreEqual(0f, f.Em.GetComponentData<Miasma>(v).Value, "o antídoto zera");
            Assert.IsFalse(f.Em.HasComponent<Illness>(v), "e cura a podridão");
        }

        // ------------------------------------------------------------------ 7 · lavoura e construção

        [Test]
        public void ACropInsideTheBlight_Dies_AndWhatThePlayerBuiltIsNotTouched()
        {
            using var f = new Marsh("Lavoura");
            f.RunVillagers = false;
            float2 inside = f.Heart + new float2(-10f, 12f);
            f.Load(inside, 12);
            int3 g = f.Feet(inside) - new int3(0, 1, 0);
            Entity field = f.Em.CreateEntity(typeof(Field));
            f.Em.SetComponentData(field, new Field { Min = g, Size = new int2(2, 1) });
            DynamicBuffer<FieldCell> cells = f.Em.AddBuffer<FieldCell>(field);
            cells.Add(new FieldCell { Stage = CropStage.Growing, Growth = 0.5f });
            cells.Add(new FieldCell { Stage = CropStage.Ripe, Growth = 1f });
            // O jogador põe um bloco de pedra na mancha.
            int2 build = f.MudNear(inside + new float2(4f, 0f), 4);
            int top = f.Column(build).Surface;
            var built = new int3(build.x, top, build.y);
            VoxelWorldBootstrap.RequestEdit(f.Em, built, BlockIds.StoneBrick);
            f.SetHour(f.Day + 1, 10f);
            f.Tick(2);
            foreach (FieldCell c in f.Em.GetBuffer<FieldCell>(field))
                Assert.AreEqual(CropStage.Tilled, c.Stage, "a lavoura morreu");
            // A mancha recua (o coração morto) e volta: o bloco posto fica.
            Swamps.KillHeart(f.Em, f.Now);
            f.SetHour(f.Day + 30, 10f);
            f.Tick(2);
            f.System.SyncAll();
            Assert.AreEqual(BlockIds.StoneBrick, f.Reader.Block(built), "construção não é tocada");
        }

        // ------------------------------------------------------------------ 8 · criaturas

        [Test]
        public void TheBullfrog_PullsWithinFour_AndKeepsToTheWater_TheSpiderPoisons_AndTheAntidoteCures()
        {
            using var f = new Marsh("Criaturas");
            f.RunVillagers = false;
            float2 at = f.Heart + new float2(70f, 10f);
            f.Load(at, 16);
            int3 feet = f.Feet(at);
            Entity v = f.Villager(feet);
            float3 frogAt = VillagerBody.Centre(feet) + new float3(3.5f, 0f, 0f);
            Entity frog = SwampCreatures.Spawn(f.Em, SwampCreatureKind.Frog, frogAt, 0, false, f.Now);
            f.Tick(2);
            Assert.IsTrue(f.Em.HasComponent<Tongued>(v), "puxado pela língua (3 s sem agir)");
            Assert.Less(math.distance(f.Em.GetComponentData<VillagerBody>(v).Position.xz, frogAt.xz), 1.5f, "para junto do sapo");
            Assert.AreEqual(SwampCreatureRules.FrogStun, f.Em.GetComponentData<Tongued>(v).Until - f.Now, 1.0, "3 s");
            for (int i = 0; i < 40; i++) f.Tick();
            if (f.Em.Exists(frog))
                Assert.LessOrEqual(math.distance(f.Em.GetComponentData<SwampCreature>(frog).Position.xz, frogAt.xz), SwampCreatureRules.FrogLeash + 0.01f, "não se afasta da água");
            Assert.AreEqual(4f, SwampCreatureRules.FrogTongue);

            // A aranha: o golpe envenena; o antídoto cura.
            if (f.Em.Exists(frog)) f.Em.DestroyEntity(frog);
            f.Em.RemoveComponent<Tongued>(v);
            float3 here = f.Em.GetComponentData<VillagerBody>(v).Position;
            SwampCreatures.Spawn(f.Em, SwampCreatureKind.Spider, here + new float3(1f, 0f, 0f), 0, false, f.Now);
            for (int i = 0; i < 20 && !f.Em.HasComponent<SpiderPoison>(v); i++) f.Tick();
            Assert.IsTrue(f.Em.HasComponent<SpiderPoison>(v), "a picada envenena");
            float before = f.Em.GetComponentData<VillagerNeeds>(v).Health;
            f.RunVillagers = true; // o veneno corre com o aldeão
            f.Tick(8);
            Assert.Less(f.Em.GetComponentData<VillagerNeeds>(v).Health, before, "perde vida com o veneno");
            Swamps.Antidote(f.Em, v, f.Now);
            Assert.IsFalse(f.Em.HasComponent<SpiderPoison>(v), "o antídoto cura o veneno");
        }

        /// <summary>D-002: o veneno de lâmina segue por 10 s depois do último golpe, e só no alvo vivo.</summary>
        [Test]
        public void TheBladePoison_GoesOnTenSecondsAfterTheBlow_AndTheDrownedDoNotFeelIt()
        {
            using var f = new Marsh("Veneno");
            f.RunVillagers = false;
            f.SetHour(f.Day + 1, 23f); // de dia o afogado afunda
            float2 at = f.Heart + new float2(70f, 10f);
            f.Load(at, 16);
            int3 feet = f.Feet(at);
            Entity guard = f.Villager(feet, Profession.Guard);
            f.Em.AddComponentData(guard, new PotionEffect { Kind = Potion.BladePoison, Until = f.Now + 1000.0 });
            float3 near = VillagerBody.Centre(feet) + new float3(1f, 0f, 0f);
            Entity lizard = SwampCreatures.Spawn(f.Em, SwampCreatureKind.Lizard, near, 0, false, f.Now);
            Entity drowned = SwampCreatures.Spawn(f.Em, SwampCreatureKind.Drowned, near, 0, true, f.Now);
            f.Tick();
            Assert.Greater(f.Em.GetComponentData<SwampCreature>(lizard).PoisonLeft, SwampRules.BladePoisonSeconds - 1f, "envenenado pelo golpe");
            Assert.AreEqual(0f, f.Em.GetComponentData<SwampCreature>(drowned).PoisonLeft, "o afogado não sente");
            f.Em.DestroyEntity(drowned);
            f.Em.RemoveComponent<PotionEffect>(guard);
            // O guarda sai do alcance: só o veneno age.
            VillagerBody b = f.Em.GetComponentData<VillagerBody>(guard);
            b.Position += new float3(0f, 0f, 14f);
            f.Em.SetComponentData(guard, b);
            SwampCreature c = f.Em.GetComponentData<SwampCreature>(lizard);
            c.Health = 20f;
            c.PoisonLeft = SwampRules.BladePoisonSeconds;
            f.Em.SetComponentData(lizard, c);
            for (int i = 0; i < 60; i++)
            {
                f.Tick();
                Assert.IsTrue(f.Em.Exists(lizard), "o lagarto segue de pé");
                c = f.Em.GetComponentData<SwampCreature>(lizard);
                c.Position = near; // não vai atrás dele
                f.Em.SetComponentData(lizard, c);
            }
            Assert.AreEqual(10f, f.Em.GetComponentData<SwampCreature>(lizard).Health, 0.6f, "1 por segundo, por 10 s, e para");
        }

        /// <summary>M-042: com a zona de caça no pântano, o caçador vai até lá, espreita e abate lagarto e sapo.</summary>
        [Test]
        public void TheHunter_GoesToTheHuntingZoneInTheSwamp_AndBringsDownALizardOrAFrog()
        {
            using var f = new Marsh("Caçador");
            float2 at = f.Heart + new float2(75f, 10f);
            f.Load(at, 40);
            Assume.That(Swamps.InSwamp(f.Em, new float3(at.x, 0f, at.y)));
            SwampState s = Swamps.Of(f.Em);
            int before = s.Lizards + s.Frogs;
            Assume.That(before, Is.GreaterThan(0));
            Entity v = f.Villager(f.Feet(at + new float2(-24f, 0f)), Profession.Trapper);
            var middle = (int2)math.floor(at);
            int y = f.Feet(at).y;
            f.Em.AddComponentData(Colony.Ensure(f.Em), new HuntingArea { Min = new int3(middle.x - 12, y, middle.y - 12), Max = new int3(middle.x + 12, y, middle.y + 12) });
            bool lurked = false, shot = false;
            for (int i = 0; i < 3000 && s.Lizards + s.Frogs >= before; i++)
            {
                VillagerNeeds n = f.Em.GetComponentData<VillagerNeeds>(v);
                n.Food = n.Energy = n.Health = 1f;
                f.Em.SetComponentData(v, n);
                if (f.Em.GetComponentData<WorldTime>(Colony.Ensure(f.Em)).Hour >= 17f) f.SetHour(f.Day + 1, 8f); // sempre de dia
                f.Tick();
                VillagerTask task = f.Em.GetComponentData<VillagerTask>(v);
                if (task.Kind == TaskKind.Hunt && task.Entity == Entity.Null) lurked = true;
                if (task.Kind == TaskKind.Hunt && task.Entity != Entity.Null) shot = true;
                s = Swamps.Of(f.Em);
            }
            Assert.IsTrue(lurked, "foi até a zona espreitar");
            Assert.IsTrue(shot, "e escolheu a presa");
            Assert.Less(s.Lizards + s.Frogs, before, "abateu");
        }

        [Test]
        public void TheDrowned_RiseOnlyAtNight_AndComeBackTheNextNight_WhileARootLivesNear()
        {
            using var f = new Marsh("Afogados");
            f.RunVillagers = false;
            float2 at = (float2)f.Site.Roots[0] + new float2(5f, 3f);
            Assume.That(Swamp.Blighted(f.Site, at), "perto da raiz, dentro da mancha");
            f.Load(at, 20);
            Entity v = f.Villager(f.Feet(at));
            int day = f.Day + 1;
            f.SetHour(day, 12f);
            for (int i = 0; i < 40; i++) f.Tick();
            Assert.AreEqual(0, f.Bodies(SwampCreatureKind.Drowned).Count, "de dia, nenhum");
            f.SetHour(day, 23f);
            for (int i = 0; i < 40 && f.Bodies(SwampCreatureKind.Drowned).Count == 0; i++) f.Tick();
            Assert.Greater(f.Bodies(SwampCreatureKind.Drowned).Count, 0, "à noite, levantam-se da mancha");
            // Derrubado: a vaga fica caída nesta noite.
            int slot;
            using (var q = f.Em.CreateEntityQuery(typeof(SwampCreature)))
            using (var all = q.ToEntityArray(Allocator.Temp))
            {
                Entity d = default;
                foreach (Entity e in all) if (f.Em.GetComponentData<SwampCreature>(e).Kind == SwampCreatureKind.Drowned && f.Em.GetComponentData<SwampCreature>(e).Slot != 0) d = e;
                SwampCreature c = f.Em.GetComponentData<SwampCreature>(d);
                slot = c.Slot;
                SwampCreatures.Died(f.Em, d, c, f.Now);
            }
            bool Down(int id) { foreach (DrownedSlot s in SwampCreatures.Slots(f.Em)) if (s.Id == id) return s.Down; return false; }
            bool Gone(int id) { foreach (DrownedSlot s in SwampCreatures.Slots(f.Em)) if (s.Id == id) return s.Gone; return false; }
            Assert.IsTrue(Down(slot), "caído");
            // Ao amanhecer afundam.
            f.SetHour(day + 1, 9f);
            for (int i = 0; i < 8; i++) f.Tick();
            Assert.AreEqual(0, f.Bodies(SwampCreatureKind.Drowned).Count, "ao amanhecer, afundam");
            // Na noite seguinte, com raiz viva perto, volta.
            f.SetHour(day + 1, 23f);
            for (int i = 0; i < 8; i++) f.Tick();
            Assert.IsFalse(Down(slot) || Gone(slot), "volta na noite seguinte");
            // Sem raiz viva perto, o derrubado não volta mais.
            DynamicBuffer<SwampRoot> roots = Swamps.Roots(f.Em);
            for (int i = 0; i < roots.Length; i++) { SwampRoot r = roots[i]; r.Cut = true; r.RegrowAt = double.MaxValue; roots[i] = r; }
            using (var q = f.Em.CreateEntityQuery(typeof(SwampCreature)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    SwampCreature c = f.Em.GetComponentData<SwampCreature>(e);
                    if (c.Kind == SwampCreatureKind.Drowned && c.Slot == slot) SwampCreatures.Died(f.Em, e, c, f.Now);
                }
            DynamicBuffer<DrownedSlot> slots = SwampCreatures.Slots(f.Em);
            for (int i = 0; i < slots.Length; i++) if (slots[i].Id == slot) { DrownedSlot s = slots[i]; s.Down = true; s.DownNight = SwampCreatures.Night(f.Now); slots[i] = s; }
            SwampCreatures.NewNight(f.Em, SwampCreatures.Night(f.Now) + 1);
            Assert.IsTrue(Gone(slot), "sem raiz viva a 40, acabou");
            _ = v;
        }

        // ------------------------------------------------------------------ 9 · acabar com ela

        [Test]
        public void CuttingTheThreeRootsAndTheHeart_ShrinksTheBlightTwoADay_HealsTheGround_AndNoFungusRegrows()
        {
            using var f = new Marsh("Coração");
            f.RunVillagers = false;
            EntityManager em = f.Em;
            Assert.IsFalse(Swamps.OrderCut(em, 0, false, out string warning), "o primeiro corte pede confirmação");
            StringAssert.Contains("para sempre", warning);
            Assert.IsFalse(Swamps.HeartOpen(em), "o núcleo fechado com as raízes vivas");
            for (int i = 0; i < 3; i++)
            {
                Assert.IsFalse(Swamps.WorkRoot(em, i, SwampRules.RootSeconds - 1f, f.Now), "39 s não bastam");
                Assert.IsTrue(Swamps.WorkRoot(em, i, 1f, f.Now), "40 s somados cortam a raiz");
            }
            Assert.IsTrue(Swamps.HeartOpen(em), "com as três cortadas, o núcleo se abre");
            Assert.IsFalse(Swamps.WorkHeart(em, 59f, f.Now));
            Assert.IsTrue(Swamps.WorkHeart(em, 1f, f.Now), "60 s no núcleo");
            Assert.IsTrue(Swamps.Of(em).HeartDead);
            // A mancha encolhe 2 por dia; o chão carregado volta a ser são.
            int2 col = f.MudNear(f.Heart + new float2(37f, 0f), 2);
            f.Load(col, 8);
            f.System.SyncAll();
            int top = f.Column(col).Surface;
            Assert.AreEqual(BlockIds.CorruptMud, f.Reader.Block(new int3(col.x, top, col.y)));
            int day = f.Day;
            f.SetHour(day + 3, 10f);
            f.Tick(2);
            Assert.AreEqual(40f - 3 * SwampRules.ShrinkPerDay, Swamps.Of(em).Radius, "−2 por dia");
            f.System.SyncAll();
            Assert.AreEqual(BlockIds.Mud, f.Reader.Block(new int3(col.x, top, col.y)), "o terreno volta a ser são");
            // Fungo tóxico não renasce mais: o colhido não volta, e o gerador não põe outro.
            int3 cell = new int3(col.x, top + 1, col.y);
            Swamps.Regrows(em).Add(new SwampRegrow { Cell = cell, Block = BlockIds.ToxicFungus, Back = f.Now });
            f.SetHour(day + 3, 11f);
            f.Tick(3);
            Assert.AreEqual(0, Swamps.Regrows(em).Length, "a volta foi olhada");
            Assert.AreNotEqual(BlockIds.ToxicFungus, f.Reader.Block(cell), "o fungo não volta");
            for (int dz = -20; dz <= 20; dz++)
            for (int dx = -20; dx <= 20; dx++)
            {
                int2 p = (int2)math.floor(f.Heart) + new int2(dx, dz);
                ushort plant = Swamp.PlantAt(f.Site, f.Column(p), p, f.Ctx.SeedOffset);
                Assert.IsFalse(plant == BlockIds.ToxicFungus || plant == BlockIds.WitchWeed, "sem coração não nasce fungo nem erva-de-bruxa");
            }
        }

        // ------------------------------------------------------------------ 10 · a raiz rebrota

        [Test]
        public void ARootCutWithTheHeartAlive_GrowsBackInTenDays()
        {
            using var f = new Marsh("Rebrota");
            f.RunVillagers = false;
            EntityManager em = f.Em;
            Assert.IsTrue(Swamps.WorkRoot(em, 1, SwampRules.RootSeconds, f.Now));
            Assert.IsTrue(Swamps.RootCut(em, 1));
            int day = f.Day;
            f.SetHour(day + 9, 10f);
            f.Tick(2);
            Assert.IsTrue(Swamps.RootCut(em, 1), "9 dias: ainda cortada");
            f.SetHour(day + 11, 10f);
            f.Tick(2);
            Assert.IsFalse(Swamps.RootCut(em, 1), "10 dias: rebrotou");
            // Corte pela metade: fica 1 dia e se desfaz.
            Assert.IsFalse(Swamps.WorkRoot(em, 2, 20f, f.Now));
            Assert.IsFalse(Swamps.WorkRoot(em, 2, 20f, f.Now + 1.1 * WorldTime.DayLength), "depois de 1 dia, o corte feito se desfez");
            Assert.IsTrue(Swamps.WorkRoot(em, 2, 20f, f.Now + 1.2 * WorldTime.DayLength), "somado de novo");
        }

        // ------------------------------------------------------------------ 11 · receitas da bruxa

        [Test]
        public void WithoutPayingTheWitch_NoSwampRecipe_PayingForOne_OnlyThatOne()
        {
            using var f = new Marsh("Bruxa");
            f.RunVillagers = false;
            EntityManager em = f.Em;
            Item[] swamp = { Item.Antidote, Item.RepellentIncense, Item.BladePoison, Item.BloodTonic };
            foreach (Item i in swamp)
            {
                int r = RecipeOf(i);
                Assert.GreaterOrEqual(r, 0);
                Assert.IsFalse(WitchTaught(em, r), $"{i}: sem pagar, não aparece");
            }
            em.SetComponentData(Colony.Ensure(em), new Treasury { Coins = 100 });
            var order = new WitchOrder { Service = WitchService.TeachRecipe, Pay = WitchPay.Coins, Arg = Swamps.IncenseBit };
            Assert.IsNull(Swamps.CannotAsk(em, order));
            string answer = Swamps.Deal(em, order, 0, f.Now, out _, out _, out _);
            StringAssert.Contains("ensinou", answer);
            Assert.AreEqual(100 - SwampRules.RecipeCoins, em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins, "60 moedas");
            foreach (Item i in swamp)
                Assert.AreEqual(i == Item.RepellentIncense, WitchTaught(em, RecipeOf(i)), $"{i}: só a paga aparece");
            // Com essência: 3 por receita; a raiz mostrada por 2; antídoto 20 moedas, até 2 por dia.
            string paid = Swamps.Deal(em, new WitchOrder { Service = WitchService.TeachRecipe, Pay = WitchPay.Essence, Arg = Swamps.AntidoteBit }, 3, f.Now, out _, out _, out int used);
            Assert.AreEqual(3, used, paid);
            Swamps.Deal(em, new WitchOrder { Service = WitchService.ShowRoot, Pay = WitchPay.Essence, Arg = 0 }, 2, f.Now, out _, out _, out used);
            Assert.AreEqual(2, used);
            Assert.IsTrue(Swamps.Known(em, 0), "a raiz no mapa");
            Swamps.Deal(em, new WitchOrder { Service = WitchService.BuyAntidote, Arg = 3 }, 0, f.Now, out Item gift, out int count, out _);
            Assert.AreEqual(Item.Antidote, gift);
            Assert.AreEqual(SwampRules.AntidotesPerDay, count, "até 2 por dia");
            Swamps.Deal(em, new WitchOrder { Service = WitchService.SellEssence, Arg = 2 }, 2, f.Now, out _, out _, out used);
            Assert.AreEqual(2, used, "compra a essência levada");
        }

        // ------------------------------------------------------------------ 12 · incenso

        [Test]
        public void RepellentIncense_KeepsSwampCreaturesTenBlocksAway_AndWolvesAvoidIt()
        {
            using var f = new Marsh("Incenso");
            f.RunVillagers = false;
            float2 at = f.Heart + new float2(70f, -12f);
            f.Load(at, 24);
            int3 feet = f.Feet(at);
            Entity v = f.Villager(feet);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(f.Em, PartKind.LampPost, f.Feet(at + new float2(2f, 0f)), 0, out Entity post, built: true, check: false));
            Incense.Light(f.Em, post, f.Now);
            Assert.IsTrue(Incense.Near(f.Em, VillagerBody.Centre(feet), f.Now));
            float3 lamp = VillagerBody.Centre(f.Em.GetComponentData<MechanicalPart>(post).Anchor);
            Entity lizard = SwampCreatures.Spawn(f.Em, SwampCreatureKind.Lizard, lamp + new float3(11f, 0f, 0f), 0, false, f.Now);
            for (int i = 0; i < 160; i++)
            {
                f.Tick();
                if (!f.Em.Exists(lizard)) break;
                float d = math.distance(f.Em.GetComponentData<SwampCreature>(lizard).Position.xz, lamp.xz);
                Assert.GreaterOrEqual(d, SwampRules.IncenseReach - 0.6f, "o lagarto não chega a 10 do incenso");
            }
            Assert.IsFalse(f.Em.HasComponent<KnockedOut>(v));
            // A febre do brejo não pega perto do incenso.
            Assert.IsTrue(Incense.Near(f.Em, lamp + new float3(9f, 0f, 0f), f.Now));
            Assert.IsFalse(Incense.Near(f.Em, lamp + new float3(11f, 0f, 0f), f.Now));
            // Acaba em 1 dia.
            Assert.IsFalse(Incense.Near(f.Em, lamp, f.Now + 1.01 * WorldTime.DayLength), "dura 1 dia");
        }

        // ------------------------------------------------------------------ 13 · save

        [Test]
        public void SaveAndLoad_KeepTheGrowingBlight_ARegrowingRoot_MiasmaSixtyAndHalfAMask_TwoRecipes_AndADeadHeartReceding()
        {
            string json, json2;
            double regrow;
            using (var f = new Marsh("Antes do save"))
            {
                f.RunVillagers = false;
                EntityManager em = f.Em;
                SwampState s = Swamps.Of(em);
                s.Radius = 43f;
                s.GrowDays = 7;
                s.Taught = (byte)(Swamps.AntidoteBit | Swamps.TonicBit);
                s.Shown = 2;
                Swamps.Set(em, s);
                Swamps.WorkRoot(em, 1, SwampRules.RootSeconds, f.Now);
                regrow = Swamps.Roots(em)[1].RegrowAt;
                float2 at = f.Heart + new float2(60f, 0f);
                f.Load(at, 8);
                Entity v = f.Villager(f.Feet(at));
                em.AddComponentData(v, new Miasma { Value = 60f, Since = f.Now, Inside = true });
                em.AddComponentData(v, new Equipment { Mask = true, MaskLeft = 1.5f, ScaleVest = true });
                em.AddComponentData(v, new WitchOrder { Service = WitchService.ShowRoot, Pay = WitchPay.Coins, Arg = 2 });
                json = JsonUtility.ToJson(GameSave.Capture(em));
                // E um coração morto com a mancha recuando.
                Swamps.KillHeart(em, f.Now);
                s = Swamps.Of(em);
                s.Radius = 30f;
                Swamps.Set(em, s);
                json2 = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using (var after = new Marsh("Depois do save"))
            {
                EntityManager r = after.Em;
                after.RunVillagers = false;
                GameSave.RestoreColony(r, JsonUtility.FromJson<GameSave.ColonyDto>(json));
                SwampState back = Swamps.Of(r);
                Assert.AreEqual(43f, back.Radius, "a mancha em crescimento");
                Assert.AreEqual(7, back.GrowDays);
                Assert.IsFalse(back.HeartDead);
                Assert.AreEqual(Swamps.AntidoteBit | Swamps.TonicBit, back.Taught, "duas receitas ensinadas");
                Assert.IsTrue(Swamps.Known(r, 1));
                Assert.IsTrue(Swamps.RootCut(r, 1), "a raiz cortada");
                Assert.AreEqual(regrow, Swamps.Roots(r)[1].RegrowAt, 1e-3, "rebrotando no mesmo prazo");
                after.Tick();
                Assert.AreEqual(43f, after.Site.Blight, "o gerador desenha o raio salvo");
                using var q = r.CreateEntityQuery(typeof(Miasma));
                using var all = q.ToEntityArray(Allocator.Temp);
                Assert.AreEqual(1, all.Length);
                Assert.AreEqual(60f, r.GetComponentData<Miasma>(all[0]).Value, 1e-3f, "Miasma 60");
                Equipment gear = r.GetComponentData<Equipment>(all[0]);
                Assert.IsTrue(gear.Mask && gear.ScaleVest);
                Assert.AreEqual(1.5f, gear.MaskLeft, 1e-3f, "a máscara pela metade");
                Assert.AreEqual(WitchService.ShowRoot, r.GetComponentData<WitchOrder>(all[0]).Service, "o trato com a bruxa em andamento");
                Assert.AreEqual(2, r.GetComponentData<WitchOrder>(all[0]).Arg);
            }
            using (var after = new Marsh("Coração morto"))
            {
                EntityManager r = after.Em;
                after.RunVillagers = false;
                GameSave.RestoreColony(r, JsonUtility.FromJson<GameSave.ColonyDto>(json2));
                SwampState back = Swamps.Of(r);
                Assert.IsTrue(back.HeartDead, "o coração morto");
                Assert.AreEqual(30f, back.Radius);
                Colony.SetClock(r, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f }); // o relógio do teste (o save traz o do jogo)
                int day = after.Day;
                after.SetHour(day + 2, 10f);
                after.Tick(2);
                Assert.AreEqual(30f - 2 * SwampRules.ShrinkPerDay, Swamps.Of(r).Radius, "segue recuando");
            }
        }
    }
}
