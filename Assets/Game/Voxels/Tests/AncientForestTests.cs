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
    /// <summary>H4-5 · floresta ancestral e o Druida, num mundo de teste com a floresta pelo gancho dos
    /// testes (centro 384, 384, raio 150): Favor, derrubar, galhos, guardiões, perder-se, seiva, receitas,
    /// pacto da guarda, o rito, o Vigor, as formas, os poderes, calar e o save (aceites 2 a 17).</summary>
    public class AncientForestTests
    {
        const ulong Seed = 11;
        const int Columns = 48;
        const float Dt = 0.25f;
        static readonly float3 TestForest = new float3(384f, 384f, 150f);

        internal sealed class Forest : System.IDisposable
        {
            public readonly World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly ConstructionSystem _construction;
            readonly StockSystem _stock;
            public readonly VillagerSystem Villagers;
            readonly MechanicsSystem _mechanics;
            public readonly AncientForestSystem System;
            public readonly VoxelWorldConfig Config;
            public bool RunVillagers = true;

            public Forest(string name, float dt = Dt)
            {
                World = new World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _construction = World.CreateSystemManaged<ConstructionSystem>();
                _stock = World.CreateSystemManaged<StockSystem>();
                Villagers = World.CreateSystemManaged<VillagerSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                _mechanics = World.CreateSystemManaged<MechanicsSystem>();
                System = World.CreateSystemManaged<AncientForestSystem>();
                Config = VoxelWorldBootstrap.ConfigForTest(Seed, Columns);
                AncientGroveTest.Forest = TestForest;
                try { VoxelWorldBootstrap.CreateWorld(Em, Config); }
                finally { AncientGroveTest.Forest = null; }
                Entity colony = Colony.Ensure(Em);
                Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = dt, TimeScale = 1f });
                Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
                SetHour(2, 10f);
                AncientForests.Place(Em, Now);
            }

            public WorldMap Map => VoxelWorldBootstrap.TerrainContextOf(Em).Map;
            public TerrainContext Ctx => VoxelWorldBootstrap.TerrainContextOf(Em);
            public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;

            public void SetHour(int day, float hour) =>
                Em.SetComponentData(Colony.Ensure(Em), new WorldTime { Seconds = day * (double)WorldTime.DayLength + hour * WorldTime.DayLength / 24f });

            public int Favor
            {
                get => AncientForests.Of(Em).Favor;
                set
                {
                    ForestState s = AncientForests.Of(Em);
                    s.Favor = value;
                    s.Mood = AncientForests.MoodOf(value);
                    s.Known = true;
                    AncientForests.Set(Em, s);
                }
            }

            /// <summary>Carrega o chão em volta de um ponto, e a altura inteira das árvores ancestrais.</summary>
            public void Load(float2 at, int radius)
            {
                int2 lo = (int2)math.floor((at - radius) / 16f), hi = (int2)math.floor((at + radius) / 16f);
                VoxelWorldBootstrap.RequestLoadAroundSurface(Em, Config, lo, hi, 1);
                Tick();
                int top = 0;
                foreach (AncientTree t in Map.AncientTrees) top = math.max(top, t.Highest);
                for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    int ground = TerrainGenerator.Column(x * 16 + 8, z * 16 + 8, Ctx).Surface;
                    for (int y = ground / 16 - 1; y <= (top + 2) / 16; y++)
                    {
                        var c = new int3(x, y, z);
                        if (VoxelMath.IsSubchunkInWorld(c, Config)) VoxelWorldBootstrap.RequestLoad(Em, c);
                    }
                }
                Tick(2);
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

            /// <summary>Os pés de quem fica perto de uma coluna (chão carregado).</summary>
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
                Rest(v);
                return v;
            }

            public void Rest(Entity v)
            {
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 1f;
                Em.SetComponentData(v, n);
            }

            public Entity Pile(int3 min)
            {
                Entity pile = StockpileOps.Create(Em, min, new int2(3, 3));
                return pile;
            }

            /// <summary>Uma árvore ancestral (não a mãe) longe de todos os guardiões (nenhum vem atrás do lenhador).</summary>
            public int QuietTree(float far = 45f)
            {
                WorldMap map = Map;
                var homes = new List<float3>();
                foreach (ForestGuardian g in Em.GetBuffer<ForestGuardian>(Colony.Ensure(Em))) homes.Add(g.Home);
                for (int i = 1; i < map.AncientTrees.Length; i++)
                {
                    bool quiet = true;
                    foreach (float3 h in homes) quiet &= math.distance(h.xz, map.AncientTrees[i].Centre) > far;
                    if (quiet) return i;
                }
                Assert.Fail("nenhuma árvore longe dos guardiões");
                return -1;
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

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        static int RecipeOf(Item out_) => System.Array.FindIndex(Recipes.All, r => r.Out == out_);

        // ------------------------------------------------------------------ Favor

        [Test]
        public void Favor_TheActsOfTheTable_TheBands_AndTheDailyStepBackToZero()
        {
            using var f = new Forest("Favor");
            EntityManager em = f.Em;
            Assert.IsTrue(AncientForests.Exists(em));
            Assert.AreEqual(0, f.Favor);
            Assert.IsFalse(AncientForests.Of(em).Known, "o Favor só se conhece falando com o espírito");
            Assert.AreEqual(ForestMood.Hostile, AncientForests.MoodOf(-40));
            Assert.AreEqual(ForestMood.Wary, AncientForests.MoodOf(-39));
            Assert.AreEqual(ForestMood.Wary, AncientForests.MoodOf(-10));
            Assert.AreEqual(ForestMood.Indifferent, AncientForests.MoodOf(-9));
            Assert.AreEqual(ForestMood.Indifferent, AncientForests.MoodOf(39));
            Assert.AreEqual(ForestMood.Friendly, AncientForests.MoodOf(40));
            Assert.AreEqual(ForestMood.Guardian, AncientForests.MoodOf(80));

            // Plantar dentro da floresta: +1, até +3 por dia.
            float3 inside = new float3(TestForest.x, 0f, TestForest.y);
            for (int i = 0; i < 5; i++) AncientForests.Planted(em, inside, 3);
            Assert.AreEqual(3, f.Favor, "+3 no dia, não mais");
            AncientForests.Planted(em, inside, 4);
            Assert.AreEqual(4, f.Favor, "outro dia, outro +1");
            AncientForests.Planted(em, new float3(10f, 0f, 10f), 4);
            Assert.AreEqual(4, f.Favor, "fora da floresta não conta");
            AncientForests.FelledCommon(em, inside);
            Assert.AreEqual(2, f.Favor, "árvore comum dentro: −2");
            AncientForests.AnimalKilled(em, WildAnimalKind.Deer, inside);
            Assert.AreEqual(1, f.Favor, "caçar dentro: −1");
            int deer = AncientForests.Of(em).WhiteDeer;
            AncientForests.AnimalKilled(em, WildAnimalKind.WhiteDeer, inside);
            Assert.AreEqual(-9, f.Favor, "cervo-branco: −10");
            Assert.AreEqual(deer - 1, AncientForests.Of(em).WhiteDeer);
            AncientForests.FoeKilled(em, inside);
            Assert.AreEqual(-6, f.Favor, "orc morto dentro: +3");
            AncientForests.Burned(em, 5);
            AncientForests.Burned(em, 5);
            Assert.AreEqual(-26, f.Favor, "lava (H4-6): −20 por dia, uma vez no dia");
            AncientForests.HeartKilled(em);
            AncientForests.HeartKilled(em);
            Assert.AreEqual(4, f.Favor, "o coração da corrupção (H4-4): +30, uma vez");
            AncientForests.Change(em, 500, null);
            Assert.AreEqual(ForestRules.FavorMax, f.Favor, "teto de 100");

            // Um dia depois, um ponto na direção de 0.
            f.RunVillagers = false;
            f.Favor = 10;
            f.Tick();
            f.SetHour(3, 10f);
            f.Tick();
            Assert.AreEqual(9, f.Favor, "volta 1 por dia");
            f.Favor = -10;
            f.SetHour(4, 10f);
            f.Tick();
            Assert.AreEqual(-9, f.Favor, "de baixo também");
        }

        // ------------------------------------------------------------------ 2 · derrubar e galhos

        [Test]
        public void FellingAnAncientTree_TakesTenTimesAsLong_GivesFortyToEighty_AndCostsFifteen()
        {
            using var f = new Forest("Derrubar");
            EntityManager em = f.Em;
            int tree = f.QuietTree();
            AncientTree t = f.Map.AncientTrees[tree];
            f.Load(t.Centre, 40);
            int3 foot = AncientGrove.Foot(t);
            VoxelReader w = f.Reader;
            Assert.AreEqual(BlockIds.AncientWood, w.Block(foot), "o pé do tronco");
            int2 mid = t.Corner + t.Trunk / 2;
            Assert.AreEqual(BlockIds.AncientWood, w.Block(new int3(mid.x, t.Top, mid.y)), "o topo do tronco carregado");
            Colony.AddToStock(em, Item.Log, 20); // sem procurar lenha sozinho
            Entity v = f.Villager(f.Feet(t.Centre + new float2(-(t.Trunk * 0.5f + 9f), 0f)));
            em.GetBuffer<HarvestOrder>(Colony.Ensure(em)).Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = foot });
            double start = f.Now;
            for (int i = 0; i < 2400 && f.Reader.Block(foot) == BlockIds.AncientWood; i++)
            {
                f.Tick();
                f.Rest(v);
            }
            Assert.AreNotEqual(BlockIds.AncientWood, f.Reader.Block(foot), "derrubada");
            Assert.GreaterOrEqual(f.Now - start, 6f * ForestRules.FellTimes * 0.8f, "dez vezes o tempo de uma comum");
            Assert.AreEqual(BlockIds.Air, f.Reader.Block(new int3(mid.x, t.Top, mid.y)), "o tronco inteiro sai");
            Assert.AreEqual(BlockIds.Air, f.Reader.Block(new int3(mid.x, t.Top + 1, mid.y)), "a copa também");
            f.Tick(4);
            int logs = f.Count(Item.AncientLog, t.Centre, 30f);
            Assert.That(logs, Is.InRange(ForestRules.AncientLogsMin, ForestRules.AncientLogsMax), "de 40 a 80 toras");
            Assert.AreEqual(VillagerSystem.AncientLogs(t), logs, "pelo tamanho");
            Assert.AreEqual(ForestRules.FellAncient, f.Favor, "−15 de Favor");
            Assert.IsTrue(em.GetBuffer<AncientTreeState>(Colony.Ensure(em))[tree].Felled, "fica derrubada");
        }

        [Test]
        public void FallenBranches_TwoToFourADay_ButNoneWhenHostile()
        {
            using var f = new Forest("Galhos");
            f.RunVillagers = false;
            f.Tick();
            float2 c = f.Map.Forest.Centre;
            float r = f.Map.Forest.Radius;
            f.SetHour(3, 10f);
            f.Tick();
            int day1 = f.Count(Item.AncientLog, c, r);
            Assert.That(day1, Is.InRange(ForestRules.BranchesMin, ForestRules.BranchesMax), "galhos caídos num dia");
            f.SetHour(4, 10f);
            f.Tick();
            int day2 = f.Count(Item.AncientLog, c, r) - day1;
            Assert.That(day2, Is.InRange(ForestRules.BranchesMin, ForestRules.BranchesMax), "e no outro");
            f.Favor = -60;
            int before = f.Count(Item.AncientLog, c, r);
            f.SetHour(5, 10f);
            f.Tick();
            Assert.AreEqual(before, f.Count(Item.AncientLog, c, r), "Hostil: nenhum galho");
        }

        // ------------------------------------------------------------------ 3 · guardiões

        static (Forest F, Entity V, float3 Home) NearAGuardian(string name, int favor, float dt = Dt)
        {
            var f = new Forest(name, dt);
            f.RunVillagers = false;
            f.Favor = favor;
            ForestGuardian g = f.Em.GetBuffer<ForestGuardian>(Colony.Ensure(f.Em))[0];
            f.Load(g.Home.xz, 24);
            f.Tick(2);
            float2 at = g.Home.xz + new float2(6f, 0f);
            if (!f.Map.Forest.Contains(at)) at = g.Home.xz - new float2(6f, 0f);
            Entity v = f.Villager(f.Feet(at));
            return (f, v, g.Home);
        }

        static List<ForestCreature> Guardians(EntityManager em)
        {
            var list = new List<ForestCreature>();
            using var q = em.CreateEntityQuery(typeof(ForestCreature));
            using var all = q.ToComponentDataArray<ForestCreature>(Allocator.Temp);
            foreach (ForestCreature c in all) if (c.Kind == ForestCreatureKind.Guardian) list.Add(c);
            return list;
        }

        [Test]
        public void Wary_AGuardianKnocksTheToolFromTheCutter_WithoutHurting()
        {
            var (f, v, _) = NearAGuardian("Arisca", -20);
            using (f)
            {
                EntityManager em = f.Em;
                Assert.AreEqual(1, Guardians(em).Count, "o guardião tem corpo no chão carregado");
                Assert.IsFalse(Guardians(em)[0].Awake, "parado como árvore");
                float health = em.GetComponentData<VillagerNeeds>(v).Health;
                em.SetComponentData(v, new VillagerTask { Kind = TaskKind.Chop, Target = em.GetComponentData<VillagerBody>(v).Feet + new int3(2, 0, 0) });
                for (int i = 0; i < 400 && !em.HasComponent<Disarmed>(v); i++) f.Tick();
                Assert.IsTrue(em.HasComponent<Disarmed>(v), "a ferramenta no chão");
                Assert.IsTrue(em.HasComponent<LostInForest>(v) && em.GetComponentData<LostInForest>(v).Escorted, "levado até a borda");
                Assert.AreEqual(health, em.GetComponentData<VillagerNeeds>(v).Health, 1e-4f, "sem ferir");
                Assert.IsFalse(em.HasComponent<KnockedOut>(v));
            }
        }

        [Test]
        public void Hostile_AGuardianAttacksAnyoneInTheForest()
        {
            var (f, v, _) = NearAGuardian("Hostil", -60);
            using (f)
            {
                EntityManager em = f.Em;
                float health = em.GetComponentData<VillagerNeeds>(v).Health;
                for (int i = 0; i < 400 && em.GetComponentData<VillagerNeeds>(v).Health >= health; i++) f.Tick();
                Assert.Less(em.GetComponentData<VillagerNeeds>(v).Health, health, "ataca");
                Assert.IsTrue(Guardians(em)[0].Awake);
            }
        }

        [Test]
        public void Indifferent_TheGuardianStaysStill_ButFightsWhoeverStrikesIt_AndDyingCostsTwenty()
        {
            var (f, v, _) = NearAGuardian("Indiferente", 0);
            using (f)
            {
                EntityManager em = f.Em;
                float health = em.GetComponentData<VillagerNeeds>(v).Health;
                f.Tick(80);
                Assert.AreEqual(health, em.GetComponentData<VillagerNeeds>(v).Health, 1e-4f, "nada contra quem só passa");
                Assert.IsFalse(Guardians(em)[0].Awake);
                // Um guarda o ataca: ele revida; morto, −20 e 20 toras ancestrais.
                using (var q = em.CreateEntityQuery(typeof(ForestCreature)))
                using (var all = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity e in all)
                    {
                        ForestCreature c = em.GetComponentData<ForestCreature>(e);
                        c.Awake = true;
                        c.HurtBy = v;
                        c.Health = 2f;
                        em.SetComponentData(e, c);
                    }
                Villager who = em.GetComponentData<Villager>(v);
                who.Profession = Profession.Guard;
                em.SetComponentData(v, who);
                for (int i = 0; i < 400 && Guardians(em).Count > 0; i++) f.Tick();
                Assert.AreEqual(0, Guardians(em).Count, "o guardião caiu");
                Assert.IsFalse(em.GetBuffer<ForestGuardian>(Colony.Ensure(em))[0].Alive, "não volta sozinho");
                Assert.AreEqual(ForestRules.KillGuardian, f.Favor, "−20");
                Assert.GreaterOrEqual(f.Count(Item.AncientLog, em.GetComponentData<VillagerBody>(v).Position.xz, 12f), ForestRules.GuardianLogs, "as toras do guardião");
            }
        }

        // ------------------------------------------------------------------ 4 · perder-se

        [Test]
        public void Hostile_AVillagerInTheForest_GetsLostWithinHours()
        {
            // Uma hora de jogo por passo (só o sistema da floresta).
            using var f = new Forest("Perdido", dt: WorldTime.DayLength / 24f);
            f.RunVillagers = false;
            f.Favor = -60;
            int tree = f.QuietTree(60f);
            AncientTree t = f.Map.AncientTrees[tree];
            f.Load(t.Centre, 24);
            Entity v = f.Villager(f.Feet(t.Centre + new float2(t.Trunk + 10f, 0f)));
            int hours = 0;
            for (; hours < 30 && !f.Em.HasComponent<LostInForest>(v); hours++) f.Tick();
            Debug.Log($"[floresta] perdido em {hours} horas");
            Assert.IsTrue(f.Em.HasComponent<LostInForest>(v), "perdido");
            Assert.LessOrEqual(hours, 30);
            Assert.IsFalse(f.Em.GetComponentData<LostInForest>(v).Escorted);
            Assert.IsFalse(f.Map.Forest.Contains(f.Em.GetComponentData<LostInForest>(v).Exit.xz), "a saída fica fora");
        }

        // ------------------------------------------------------------------ 5 · seiva, 6 · receitas

        [Test]
        public void Sap_CostsFiveWithFavorThirty_NothingWithForty_AndATreeGivesEveryThreeDays()
        {
            using var f = new Forest("Seiva");
            EntityManager em = f.Em;
            f.Favor = 30;
            Assert.IsNull(AncientForests.CannotTap(em, 1, f.Now));
            AncientForests.Tapped(em, 1, f.Now);
            Assert.AreEqual(25, f.Favor, "com 30: −5");
            Assert.IsNotNull(AncientForests.CannotTap(em, 1, f.Now + WorldTime.DayLength), "a mesma árvore só daqui a 3 dias");
            Assert.IsNull(AncientForests.CannotTap(em, 1, f.Now + 3 * WorldTime.DayLength));
            f.Favor = 40;
            AncientForests.Tapped(em, 2, f.Now);
            Assert.AreEqual(40, f.Favor, "com 40: de graça");
            Assert.IsTrue(AncientForests.OrderSap(em, new float3(f.Map.Forest.Centre.x, 0, f.Map.Forest.Centre.y), out string why), why);
            Assert.AreEqual(1, em.GetBuffer<SapOrder>(Colony.Ensure(em)).Length, "o pedido de seiva espera alguém");
        }

        [Test]
        public void TheSpiritsRecipes_AreNotAtTheBench_UntilTaught_AtFortyAndSixty()
        {
            using var f = new Forest("Receitas");
            EntityManager em = f.Em;
            DeepKnowledge.Set(em, new DeepFinds { TabletsOut = 2, TabletsIn = 2 });
            int tea = RecipeOf(Item.MoonTea), balm = RecipeOf(Item.SapBalm);
            Assert.IsFalse(Recipes.ForVillage(em, tea), "o chá não aparece");
            Assert.IsFalse(Recipes.ForVillage(em, balm), "nem o bálsamo");
            StringAssert.Contains("espírito", Recipes.Missing(em, tea));
            Entity v = em.CreateEntity(typeof(Villager));
            f.Favor = 39;
            string answer = AncientForests.Answer(em, v, new SpiritOrder { Ask = SpiritAsk.Recipe }, f.Now, out _);
            StringAssert.Contains("Ainda não ensina", answer);
            Assert.IsFalse(Recipes.ForVillage(em, tea));
            f.Favor = 40;
            AncientForests.Answer(em, v, new SpiritOrder { Ask = SpiritAsk.Recipe }, f.Now, out _);
            Assert.IsTrue(Recipes.ForVillage(em, tea), "com 40, o chá da lua");
            AncientForests.Answer(em, v, new SpiritOrder { Ask = SpiritAsk.Recipe }, f.Now, out _);
            Assert.IsFalse(Recipes.ForVillage(em, balm), "o bálsamo pede 60");
            f.Favor = 60;
            AncientForests.Answer(em, v, new SpiritOrder { Ask = SpiritAsk.Recipe }, f.Now, out _);
            Assert.IsTrue(Recipes.ForVillage(em, balm), "com 60, o bálsamo");
            Assert.IsTrue(Recipes.All[tea].Alchemy && Recipes.All[tea].Station == PartKind.AlchemyBench && Recipes.All[tea].Profession == Profession.Alchemist);
            Assert.IsTrue(Alchemy.Of(Item.MoonTea, out Potion p1) && p1 == Potion.MoonTea && Alchemy.ItemOf(Potion.MoonTea) == Item.MoonTea);
            Assert.IsTrue(Alchemy.Of(Item.SapBalm, out Potion p2) && p2 == Potion.SapBalm && Alchemy.ItemOf(Potion.SapBalm) == Item.SapBalm);
            Assert.IsTrue(Alchemy.Of(Item.Fertilizer, out Potion p3) && p3 == Potion.Fertilizer, "as da H4-2 seguem no lugar");

            // A muda com 60 (uma vez), e o pacto com 40.
            string sapling = AncientForests.Answer(em, v, new SpiritOrder { Ask = SpiritAsk.Sapling }, f.Now, out Item gift);
            Assert.AreEqual(Item.AncientSapling, gift, sapling);
            AncientForests.Answer(em, v, new SpiritOrder { Ask = SpiritAsk.Sapling }, f.Now, out gift);
            Assert.AreNotEqual(Item.AncientSapling, gift, "a segunda só em Guardiã, depois de 20 dias");
        }

        // ------------------------------------------------------------------ 7 · pacto da guarda

        [Test]
        public void GuardPact_AGuardianComesToFightAtTheVillage_AndFellingABigTreeBreaksIt()
        {
            using var f = new Forest("Pacto");
            f.RunVillagers = false;
            EntityManager em = f.Em;
            Entity colony = Colony.Ensure(em);
            f.Favor = 45;
            Entity talker = em.CreateEntity(typeof(Villager));
            StringAssert.Contains("firmado", AncientForests.Answer(em, talker, new SpiritOrder { Ask = SpiritAsk.PactGuard }, f.Now, out _));
            Assert.IsTrue(AncientForests.Of(em).PactGuard);
            // A vila a 150 blocos da borda, em terra.
            float2 banner = default;
            bool found = false;
            for (int k = 0; k < 8 && !found; k++)
            {
                float a = k * math.PI / 4f;
                float2 p = f.Map.Forest.Centre + new float2(math.cos(a), math.sin(a)) * (f.Map.Forest.Radius + 150f);
                if (math.any(p < 24f) || math.any(p > Columns * 16 - 24)) continue;
                TerrainColumn c = TerrainGenerator.Column((int)p.x, (int)p.y, f.Ctx);
                if (c.HasWater || c.Rocky) continue;
                banner = p;
                found = true;
            }
            Assert.IsTrue(found, "um lugar para a vila a 150 da borda");
            f.Load(banner, 20);
            int3 bannerCell = f.Feet(banner);
            em.AddComponentData(colony, new ColonyBanner { Cell = bannerCell });
            em.AddComponentData(colony, new RaidWarning { ArriveAt = f.Now + 600, Strength = 1 });
            Entity orc = em.CreateEntity(typeof(Raider));
            int3 orcFeet = f.Feet(banner + new float2(5f, 0f));
            em.SetComponentData(orc, new Raider { Kind = RaiderKind.Raider, State = RaiderState.Approach, Position = VillagerBody.Centre(orcFeet), Health = 10f, MaxHealth = 10f });
            f.Tick(2);
            ForestGuardian g = default;
            foreach (ForestGuardian x in em.GetBuffer<ForestGuardian>(colony)) if (x.Away) g = x;
            Assert.IsTrue(g.Away, "um guardião sai da floresta");
            Assert.Greater(g.Arrives, f.Now, "e leva o tempo da viagem");
            for (int i = 0; i < 2400 && em.GetComponentData<Raider>(orc).Health >= 10f; i++) f.Tick();
            Assert.Less(em.GetComponentData<Raider>(orc).Health, 10f, "o guardião luta ao lado da vila");
            List<ForestCreature> bodies = Guardians(em);
            Assert.IsTrue(bodies.Exists(c => c.Pact), "com corpo na vila");

            // Derrubar uma árvore ancestral quebra o pacto: −15 e −50.
            int before = f.Favor;
            AncientForests.FelledAncient(em, 2);
            Assert.AreEqual(before + ForestRules.FellAncient + ForestRules.BreakGuardPact, f.Favor);
            Assert.IsFalse(AncientForests.Of(em).PactGuard, "o pacto acabou");
            em.DestroyEntity(orc);
            em.RemoveComponent<RaidWarning>(colony);
            f.Tick(4);
            bool back = false;
            foreach (ForestGuardian x in em.GetBuffer<ForestGuardian>(colony)) back |= x.Away && x.Returning;
            Assert.IsTrue(back, "o guardião que estava fora volta");
        }

        [Test]
        public void GuardPact_AlsoDefendsAnOutpostWithTheBandInIt()
        {
            using var f = new Forest("PactoPosto");
            f.RunVillagers = false;
            EntityManager em = f.Em;
            Entity colony = Colony.Ensure(em);
            f.Favor = 45;
            Entity talker = em.CreateEntity(typeof(Villager));
            AncientForests.Answer(em, talker, new SpiritOrder { Ask = SpiritAsk.PactGuard }, f.Now, out _);
            Assert.IsTrue(AncientForests.Of(em).PactGuard);
            // A vila longe (fora do alcance do pacto, sem aviso); o posto a 120 blocos da borda, com o bando nele.
            em.AddComponentData(colony, new ColonyBanner { Cell = new int3(8, 40, 8) });
            float2 site = default;
            bool found = false;
            for (int k = 0; k < 8 && !found; k++)
            {
                float a = k * math.PI / 4f;
                float2 p = f.Map.Forest.Centre + new float2(math.cos(a), math.sin(a)) * (f.Map.Forest.Radius + 120f);
                if (math.any(p < 24f) || math.any(p > Columns * 16 - 24)) continue;
                TerrainColumn c = TerrainGenerator.Column((int)p.x, (int)p.y, f.Ctx);
                if (c.HasWater || c.Rocky) continue;
                site = p;
                found = true;
            }
            Assert.IsTrue(found, "um lugar para o posto a 120 da borda");
            Assume.That(math.distance(new float2(8f, 8f), f.Map.Forest.Centre) - f.Map.Forest.Radius > ForestRules.GuardPactReach, "a vila fora do alcance");
            f.Load(site, 20);
            int3 siteCell = f.Feet(site);
            Entity post = em.CreateEntity(typeof(Outpost));
            em.AddBuffer<OutpostCargo>(post);
            em.SetComponentData(post, new Outpost { Site = siteCell, Gate = siteCell, CartCell = siteCell, Phase = OutpostPhase.Founded });
            em.AddComponentData(colony, new PostBand { Site = siteCell, Start = 1, Arrived = true });
            Entity orc = em.CreateEntity(typeof(Raider), typeof(PostRaider));
            int3 orcFeet = f.Feet(site + new float2(5f, 0f));
            em.SetComponentData(orc, new Raider { Kind = RaiderKind.Raider, State = RaiderState.Approach, Position = VillagerBody.Centre(orcFeet), Health = 10f, MaxHealth = 10f });
            em.SetComponentData(orc, new PostRaider { Site = siteCell });
            f.Tick(2);
            ForestGuardian g = default;
            foreach (ForestGuardian x in em.GetBuffer<ForestGuardian>(colony)) if (x.Away) g = x;
            Assert.IsTrue(g.Away, "um guardião sai da floresta para o posto");
            Assert.AreEqual(((float3)siteCell).xz, g.AwayAt.xz, "vai ao marco do posto");
            for (int i = 0; i < 2400 && em.GetComponentData<Raider>(orc).Health >= 10f; i++) f.Tick();
            Assert.Less(em.GetComponentData<Raider>(orc).Health, 10f, "o guardião luta no posto");
        }

        // ------------------------------------------------------------------ 8 · lava (gancho de H4-6)

        /// <summary>H4 (H4-5 com H4-6 juntas): o ponto único do fogo (<see cref="Fire.Burned"/>) liga o
        /// Favor: árvore queimada dentro da floresta, −20 uma vez no dia; fora dela, ou madeira que não é
        /// árvore, nada.</summary>
        [Test]
        public void FireBurningATreeInTheForest_CostsTwentyFavorOnceADay()
        {
            using var f = new Forest("FireFavor");
            EntityManager em = f.Em;
            f.Favor = 0;
            var inside = new int3((int)TestForest.x, 10, (int)TestForest.y);
            Fire.Burned(em, inside, BlockIds.Planks, default, false);
            Assert.AreEqual(0, f.Favor, "tábua queimada não é árvore");
            Fire.Burned(em, inside, BlockIds.Log, default, false);
            Assert.AreEqual(ForestRules.LavaPerDay, f.Favor, "tronco queimado dentro da floresta: −20");
            Fire.Burned(em, inside + new int3(1, 1, 0), BlockIds.OakLeaves, default, false);
            Assert.AreEqual(ForestRules.LavaPerDay, f.Favor, "uma vez no dia");
            f.SetHour(3, 10f);
            Fire.Burned(em, new int3(10, 10, 10), BlockIds.Log, default, false);
            Assert.AreEqual(ForestRules.LavaPerDay, f.Favor, "fora da floresta não conta");
            Fire.Burned(em, inside, BlockIds.PineLeaves, default, false);
            Assert.AreEqual(2 * ForestRules.LavaPerDay, f.Favor, "outro dia, outro −20");
        }

        [Test]
        public void AncientWood_DoesNotBurn_AndItsDoorsHoldTwiceAsLong()
        {
            Assert.IsTrue(AncientForests.Fireproof(BlockIds.AncientPlanks));
            Assert.IsTrue(AncientForests.Fireproof(BlockIds.AncientWood));
            Assert.IsFalse(AncientForests.Fireproof(BlockIds.Planks));
            Assert.IsTrue(Colony.CostOf(BlockIds.AncientPlanks, out Item item) && item == Item.AncientLog, "o bloco custa tora ancestral");
            byte plain = PartStyles.Door(0, 0), ancient = PartStyles.Ancient(plain);
            Assert.AreEqual(PartCatalog.ForceSeconds(PartKind.Door) * 2f, PartCatalog.ForceSeconds(PartKind.Door, ancient));
            Assert.AreEqual(PartCatalog.ForceSeconds(PartKind.Gate) * 2f, PartCatalog.ForceSeconds(PartKind.Gate, PartStyles.Ancient(0)));
            byte both = PartStyles.Ancient(PartStyles.Door(0, PartStyles.ReinforcedLeaf));
            Assert.AreEqual(PartCatalog.ForceSeconds(PartKind.Door) * 4f, PartCatalog.ForceSeconds(PartKind.Door, both), "acumula com a reforçada");
            Assert.AreEqual(PartStyles.ReinforcedLeaf, PartStyles.Leaf(both), "o desenho da folha fica");
        }

        // ------------------------------------------------------------------ 9 · o Druida

        static Entity Adult(Forest f, float2 at)
        {
            Entity v = f.Villager(f.Feet(at));
            return v;
        }

        [Test]
        public void TheDruid_RefusedAtSeventyNine_TheThreeDayRiteAtEighty_MakesOne_AndOnlyOne()
        {
            using var f = new Forest("Rito", dt: 60f);
            f.RunVillagers = false;
            EntityManager em = f.Em;
            int3 spirit = f.Map.Forest.Spirit;
            f.Load(((float3)spirit).xz, 24);
            Entity pile = f.Pile(f.Feet(((float3)spirit).xz + new float2(4f, 4f)) - new int3(0, 1, 0));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.AncientLog, 4);
            f.Tick();
            Entity v = Adult(f, ((float3)spirit).xz);
            f.Favor = 79;
            string refused = AncientForests.Answer(em, v, new SpiritOrder { Ask = SpiritAsk.Druid }, f.Now, out _);
            StringAssert.Contains("Recusa", refused);
            Assert.IsFalse(AncientForestSystem.BeginRite(em, v, ForestRules.RiteFood, f.Now, out _), "com 79 não");
            f.Favor = 80;
            Assert.IsNull(AncientForests.Answer(em, v, new SpiritOrder { Ask = SpiritAsk.Druid }, f.Now, out _), "com 80, aceita");
            Assert.IsFalse(AncientForestSystem.BeginRite(em, v, 3, f.Now, out string hungry), "sem a comida, não");
            StringAssert.Contains("comida", hungry);
            Assert.IsTrue(AncientForestSystem.BeginRite(em, v, ForestRules.RiteFood, f.Now, out string why), why);
            Assert.AreEqual(2, StockpileOps.Count(em.GetBuffer<StockpileSlot>(pile), Item.AncientLog), "as toras do cajado");
            double start = f.Now;
            for (int i = 0; i < 24 * 2; i++) f.Tick();
            Assert.IsFalse(Druids.Is(em, v), "no segundo dia ainda não");
            for (int i = 0; i < 24 * 2 && !Druids.Is(em, v); i++) f.Tick();
            Assert.IsTrue(Druids.Is(em, v), "três dias depois, Druida");
            Assert.GreaterOrEqual(f.Now - start, ForestRules.RiteDays * WorldTime.DayLength - 1);
            Assert.AreEqual(Profession.Druid, em.GetComponentData<Villager>(v).Profession);
            Assert.IsNotNull(Professions.Requirement(Profession.Druid, em.GetComponentData<Villager>(em.CreateEntity(typeof(Villager))), default), "não se escolhe na ficha");
            Assert.IsFalse(Professions.Tool(Profession.Druid, out _), "nem se pega com ferramenta");
            Entity other = Adult(f, ((float3)spirit).xz + new float2(2f, 0f));
            StringAssert.Contains("já tem um Druida", AncientForests.Answer(em, other, new SpiritOrder { Ask = SpiritAsk.Druid }, f.Now, out _));
            Assert.AreEqual(1, Druids.Count(em), "um só");
        }

        [Test]
        public void TheRite_FailsIfTheForestTurnsHostile_AndCanBeTriedAgainInFiveDays()
        {
            using var f = new Forest("Rito falha", dt: 60f);
            f.RunVillagers = false;
            EntityManager em = f.Em;
            int3 spirit = f.Map.Forest.Spirit;
            f.Load(((float3)spirit).xz, 20);
            Entity pile = f.Pile(f.Feet(((float3)spirit).xz + new float2(4f, 4f)) - new int3(0, 1, 0));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.AncientLog, 2);
            f.Tick();
            Entity v = Adult(f, ((float3)spirit).xz);
            f.Favor = 85;
            Assert.IsTrue(AncientForestSystem.BeginRite(em, v, ForestRules.RiteFood, f.Now, out string why), why);
            f.Tick(2);
            f.Favor = -50;
            f.Tick(2);
            Assert.IsFalse(em.HasComponent<InRite>(v), "o rito falhou");
            Assert.IsFalse(Druids.Is(em, v));
            f.Favor = 85;
            StringAssert.Contains("falhou há pouco", AncientForests.CannotAsk(em, SpiritAsk.Druid, v) ?? "");
        }

        /// <summary>O cajado de quem morreu: no chão perto dele; em 3 dias volta para a árvore-mãe (no save também),
        /// e o próximo Druida o recebe no rito, sem gastar toras. Recolhido ao estoque, sai de lá.</summary>
        [Test]
        public void TheDeadDruidsStaff_FallsNearby_GoesBackToTheMotherTreeInThreeDays_AndTheNextOneReceivesIt()
        {
            using var f = new Forest("Cajado", dt: 60f);
            f.RunVillagers = false;
            EntityManager em = f.Em;
            int3 spirit = f.Map.Forest.Spirit;
            f.Load(((float3)spirit).xz, 20);
            Entity v = Adult(f, ((float3)spirit).xz);
            Druids.Make(em, v);
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            int OnGround()
            {
                int n = 0;
                using var q = em.CreateEntityQuery(typeof(GroundItem));
                using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
                foreach (GroundItem g in all) if (g.Item == Item.DruidStaff && math.distance((float3)g.Cell, (float3)feet) < 4f) n += g.Count;
                return n;
            }
            Defense.Die(em, v, "de febre, sem tratamento");
            Assert.AreEqual(1, OnGround(), "o cajado no chão, perto dele");
            for (int i = 0; i < 24 * 2; i++) f.Tick();
            Assert.AreEqual(1, OnGround(), "dois dias: ainda lá");
            for (int i = 0; i < 26; i++) f.Tick();
            Assert.AreEqual(0, OnGround(), "três dias: voltou para a árvore-mãe");
            Assert.AreEqual(1, AncientForests.Of(em).StaffsKept);
            var save = UnityEngine.JsonUtility.FromJson<ForestSave>(UnityEngine.JsonUtility.ToJson(ForestSave.Capture(em)));
            ForestSave.Restore(em, save);
            Assert.AreEqual(1, AncientForests.Of(em).StaffsKept, "no save");
            // O próximo, passado o luto da floresta: nenhuma tora no estoque.
            ForestState s = AncientForests.Of(em);
            s.DruidId = 0;
            s.DruidAgainFrom = 0;
            AncientForests.Set(em, s);
            f.Favor = 85;
            Entity next = Adult(f, ((float3)spirit).xz);
            Assert.IsNull(AncientForests.CannotAsk(em, SpiritAsk.Druid, next), "o cajado está à espera: não pede toras");
            Assert.IsTrue(AncientForestSystem.BeginRite(em, next, ForestRules.RiteFood, f.Now, out string why), why);
            Assert.AreEqual(0, AncientForests.Of(em).StaffsKept, "separado para ele");
            f.Favor = -50;
            f.Tick(2);
            Assert.AreEqual(1, AncientForests.Of(em).StaffsKept, "o rito falhou: a árvore-mãe o guarda");
            s = AncientForests.Of(em);
            s.RiteRetryFrom = 0;
            AncientForests.Set(em, s);
            f.Favor = 85;
            Assert.IsTrue(AncientForestSystem.BeginRite(em, next, ForestRules.RiteFood, f.Now, out why), why);
            for (int i = 0; i < 24 * 4 && !Druids.Is(em, next); i++) f.Tick();
            Assert.IsTrue(Druids.Is(em, next), "Druida, com o cajado do anterior");
            Assert.AreEqual(0, AncientForests.Of(em).StaffsKept);
        }

        // ------------------------------------------------------------------ 10 · Vigor

        [Test]
        public void Vigor_RenewsOnlyInTheForest_OrAtTheGroveWithTheAncientSaplingGrown()
        {
            using var f = new Forest("Vigor");
            f.RunVillagers = false;
            EntityManager em = f.Em;
            int tree = f.QuietTree(30f);
            float2 inside = f.Map.AncientTrees[tree].Centre + new float2(f.Map.AncientTrees[tree].Trunk + 8f, 0f);
            f.Load(inside, 16);
            Entity v = Adult(f, inside);
            Druids.Make(em, v);
            Druid d = em.GetComponentData<Druid>(v);
            d.Vigor = 30f;
            em.SetComponentData(v, d);
            Druids.Tick(em, v, 1f, false);
            Assert.AreEqual(40f, em.GetComponentData<Druid>(v).Vigor, 1e-3f, "10 por hora na floresta");

            // Fora da floresta, em casa: sem o bosque, nada.
            float2 home = new float2(60f, 60f);
            Assert.IsFalse(f.Map.Forest.Contains(home));
            f.Load(home, 16);
            int3 feet = f.Feet(home);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            body.Position = VillagerBody.Centre(feet);
            em.SetComponentData(v, body);
            // (o carregamento roda o sistema uns segundos com ele ainda na floresta: parte daqui)
            d = em.GetComponentData<Druid>(v);
            d.Vigor = 40f;
            em.SetComponentData(v, d);
            Druids.Tick(em, v, 1f, false);
            Assert.AreEqual(40f, em.GetComponentData<Druid>(v).Vigor, 1e-3f, "fora, não refaz");

            // O bosque: a pedra de pé, 6 árvores vivas a 10 blocos, uma a muda ancestral crescida.
            int3 stone = feet + new int3(3, 0, 0);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.StandingStone, stone, 0, out Entity _, built: true, check: false));
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<PlantedTree> planted = em.HasBuffer<PlantedTree>(colony) ? em.GetBuffer<PlantedTree>(colony) : em.AddBuffer<PlantedTree>(colony);
            for (int i = 0; i < 5; i++)
                planted.Add(new PlantedTree { Tree = new TreeSite { Kind = TreeKind.Oak, Size = TreeSize.Small, Base = stone + new int3(-4 + 2 * i, 0, 5) }, Stage = 0 });
            Druids.Tick(em, v, 1f, false);
            Assert.AreEqual(40f, em.GetComponentData<Druid>(v).Vigor, 1e-3f, "sem a muda ancestral crescida, não é bosque");
            AncientSaplings.Plant(em, stone + new int3(0, 0, -5));
            DynamicBuffer<AncientSapling> saplings = em.GetBuffer<AncientSapling>(colony);
            AncientSapling a = saplings[0];
            a.Stage = AncientSaplings.Grown;
            a.Days = ForestRules.SaplingGrowDays;
            saplings[0] = a;
            Assert.IsTrue(Druids.NearGrove(em, body.Position));
            Druids.Tick(em, v, 1f, false);
            Assert.AreEqual(50f, em.GetComponentData<Druid>(v).Vigor, 1e-3f, "no bosque, refaz");
        }

        // ------------------------------------------------------------------ 11 · lobo

        [Test]
        public void WolfForm_FightsWithFour_SpendsFiveAnHour_AndAtZeroIsAPersonAgain()
        {
            using var f = new Forest("Lobo");
            EntityManager em = f.Em;
            f.Load(f.Map.Forest.Centre + new float2(40f, 0f), 12);
            Entity v = Adult(f, f.Map.Forest.Centre + new float2(40f, 0f));
            Druids.Make(em, v);
            Assert.IsNull(Druids.Cannot(em, v, DruidPower.Wolf, false));
            Druids.Become(em, v, DruidForm.Wolf);
            Druid d = em.GetComponentData<Druid>(v);
            Assert.AreEqual(ForestRules.VigorStart - ForestRules.WolfCost, d.Vigor, 1e-3f, "20 para virar");
            Assert.AreEqual(ForestRules.WolfAttack, Druids.Attack(em, v, Profession.Druid, false), "ataque 4");
            Assert.AreEqual(ForestRules.WolfHealth, Druids.HealthFactor(em, v), "vida ×1,5");
            Assert.IsTrue(Druids.Fights(em, v), "luta");
            Assert.Greater(Druids.WalkFactor(em, v), 1f, "passo rápido");
            StringAssert.Contains("forma de bicho", Druids.Cannot(em, v, DruidPower.Grow, false), "não usa outros poderes");
            d.Vigor = 10f;
            em.SetComponentData(v, d);
            Druids.Tick(em, v, 1f, false);
            Assert.AreEqual(5f, em.GetComponentData<Druid>(v).Vigor, 1e-3f, "5 por hora");
            Druids.Tick(em, v, 1f, false);
            Assert.AreEqual(DruidForm.Human, em.GetComponentData<Druid>(v).Form, "a zero, gente de novo");
            Druids.Become(em, v, DruidForm.Bear);
            Assert.AreEqual(ForestRules.BearAttack, Druids.Attack(em, v, Profession.Druid, false));
            Assert.AreEqual(ForestRules.BearDefense, Druids.DefenseOf(em, v, Profession.Druid, default));
            Assert.AreEqual(ForestRules.BearHealth, Druids.HealthFactor(em, v));
            Assert.Less(Druids.WalkFactor(em, v), 1f, "o urso é lento");
        }

        // ------------------------------------------------------------------ 12 · coruja

        [Test]
        public void OwlForm_FliesOverAWall_OutOfReach_AndAnOrcBandItPassesIsOnTheMap()
        {
            using var f = new Forest("Coruja");
            EntityManager em = f.Em;
            float2 start = new float2(120f, 120f);
            f.Load(start + new float2(16f, 0f), 30);
            int3 feet = f.Feet(start);
            Entity v = f.Villager(feet);
            Druids.Make(em, v);
            f.SetHour(3, 23f);
            Assert.IsNotNull(Druids.Cannot(em, v, DruidPower.Owl, true), "o Aprendiz ainda não sabe a coruja");
            Hearth.Village.Villager owl = em.GetComponentData<Hearth.Village.Villager>(v);
            owl.Experience = TradeLevels.ExperiencedAt;
            em.SetComponentData(v, owl);
            Assert.IsNull(Druids.Cannot(em, v, DruidPower.Owl, true));
            StringAssert.Contains("noite", Druids.Cannot(em, v, DruidPower.Owl, false), "só à noite");
            // Um muro de pedra de 6 de altura atravessado no caminho.
            int3 wall = f.Feet(start + new float2(10f, 0f));
            for (int z = -6; z <= 6; z++)
            for (int y = 0; y < 6; y++)
                VoxelWorldBootstrap.RequestEdit(em, wall + new int3(0, y, z), BlockIds.StoneBrick);
            // Um orc parado além do muro.
            int3 orcFeet = f.Feet(start + new float2(24f, 0f));
            Entity orc = em.CreateEntity(typeof(Raider));
            em.SetComponentData(orc, new Raider { Kind = RaiderKind.Raider, State = RaiderState.Approach, Position = VillagerBody.Centre(orcFeet), Health = 10f, MaxHealth = 10f });
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<KnownRegion>(colony)) em.AddBuffer<KnownRegion>(colony);
            f.Tick();
            Druids.Become(em, v, DruidForm.Owl);
            Druid d = em.GetComponentData<Druid>(v);
            d.OwlGoal = VillagerBody.Centre(orcFeet + new int3(6, 0, 0));
            d.OwlGoing = true;
            em.SetComponentData(v, d);
            bool overWall = false;
            float lowest = float.MaxValue;
            for (int i = 0; i < 200 && em.GetComponentData<Druid>(v).OwlGoing; i++)
            {
                f.Tick();
                f.Rest(v);
                float3 at = em.GetComponentData<VillagerBody>(v).Position;
                if (math.abs(at.x - (wall.x + 0.5f)) < 1f) { overWall = true; lowest = math.min(lowest, at.y); }
            }
            float3 end = em.GetComponentData<VillagerBody>(v).Position;
            Assert.IsTrue(overWall, "passou por cima do muro");
            Assert.Greater(lowest, wall.y + 6, "acima do muro");
            Assert.Greater(end.x, orcFeet.x, "chegou do outro lado, sem caminho");
            Assert.Greater(end.y - orcFeet.y, Combat.MeleeReach + 6f, "fora do alcance de quem está no chão");
            Assert.IsTrue(Journeys.Known(em, colony, Regions.Of(orcFeet.xz)), "o bando sobrevoado fica no mapa");
            // Amanhece: pousa no chão firme.
            Druids.Tick(em, v, 0.1f, false);
            Assert.AreEqual(DruidForm.Human, em.GetComponentData<Druid>(v).Form);
            VoxelReader w = f.Reader;
            Assert.IsTrue(Nav.IsStandable(ref w, em.GetComponentData<VillagerBody>(v).Feet), "pousou");
        }

        // ------------------------------------------------------------------ 13 · crescer e acalmar, 14 · curar a terra, 16 · nada em máquina

        [Test]
        public void Grow_AdvancesAFieldAStage_CalmMakesABearLetGo_NotAnOrc_HealLandWaitsForTheSwamp_AndNoMachineIsTouched()
        {
            using var f = new Forest("Poderes");
            EntityManager em = f.Em;
            Entity field = em.CreateEntity(typeof(Field), typeof(FieldCell));
            em.SetComponentData(field, new Field { Min = new int3(40, 0, 40), Size = new int2(4, 3), Crop = Crop.Wheat });
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(field);
            for (int i = 0; i < 12; i++) cells.Add(new FieldCell { Stage = CropStage.Growing, Growth = 0.1f });
            Assert.AreEqual(ForestRules.GrowCells, Druids.GrowField(em, field), "até 9 blocos");
            int advanced = 0;
            foreach (FieldCell c in em.GetBuffer<FieldCell>(field)) if (c.Growth >= 0.3f - 1e-4f) advanced++;
            Assert.AreEqual(9, advanced, "um estágio");
            Druids.GrowField(em, field);
            Druids.GrowField(em, field);
            int ripe = 0;
            foreach (FieldCell c in em.GetBuffer<FieldCell>(field)) if (c.Stage == CropStage.Ripe) ripe++;
            Assert.Greater(ripe, 0, "três estágios depois, madura");

            // Numa muda: vira árvore.
            Entity colony = Colony.Ensure(em);
            Saplings.Plant(em, colony, new int3(50, 0, 50));
            Assert.IsTrue(Druids.GrowSapling(em, new int3(50, 0, 50)));
            Assert.GreaterOrEqual(em.GetBuffer<PlantedTree>(colony)[0].Days, Saplings.LargeAfter);

            // Acalmar: o urso para e vai embora; o orc e o guardião não.
            Entity bear = em.CreateEntity(typeof(WildAnimal));
            em.SetComponentData(bear, new WildAnimal { Kind = WildAnimalKind.Bear, State = WildAnimalState.Hunt, Health = 24f, MaxHealth = 24f });
            Assert.IsNull(Druids.CalmTarget(em, bear));
            Druids.Calm(em, bear, f.Now);
            Assert.IsTrue(Druids.Calmed(em.GetComponentData<WildAnimal>(bear), f.Now), "acalmado");
            Assert.AreEqual(WildAnimalState.Roam, em.GetComponentData<WildAnimal>(bear).State, "largou o alvo");
            Assert.IsFalse(Druids.Calmed(em.GetComponentData<WildAnimal>(bear), f.Now + ForestRules.CalmSeconds + 1), "por um tempo");
            Entity orc = em.CreateEntity(typeof(Raider));
            StringAssert.Contains("orcs", Druids.CalmTarget(em, orc));
            Entity guardian = em.CreateEntity(typeof(ForestCreature));
            Assert.IsNotNull(Druids.CalmTarget(em, guardian));

            // Curar a terra espera o pântano (H4-4).
            Entity v = em.CreateEntity(typeof(Villager), typeof(VillagerBody));
            em.AddComponentData(v, new Druid { Vigor = 100f });
            StringAssert.Contains("não tem pântano", Druids.Cannot(em, v, DruidPower.HealLand, true));

            // Nenhum poder muda máquina, oficina ou receita.
            int recipes = Recipes.All.Length;
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Workbench, new int3(60, 0, 60), 0, out Entity bench, built: true, check: false));
            Assert.AreEqual(0, Druids.GrowField(em, bench), "a oficina não cresce");
            Assert.IsNotNull(Druids.CalmTarget(em, bench), "nem se acalma");
            Assert.AreEqual(recipes, Recipes.All.Length);
        }

        // ------------------------------------------------------------------ 15 · calado

        [Test]
        public void BelowZero_TheDruidFallsSilent_UntilTheFavorIsBackAtForty()
        {
            using var f = new Forest("Calado");
            EntityManager em = f.Em;
            f.Load(f.Map.Forest.Centre + new float2(40f, 0f), 12);
            Entity v = Adult(f, f.Map.Forest.Centre + new float2(40f, 0f));
            Druids.Make(em, v);
            f.Favor = 10;
            Druids.Become(em, v, DruidForm.Wolf);
            AncientForests.Change(em, -15, null);
            Druid d = em.GetComponentData<Druid>(v);
            Assert.IsTrue(d.Silenced, "calado");
            Assert.AreEqual(DruidForm.Human, d.Form, "volta a ser gente");
            StringAssert.Contains("calado", Druids.Cannot(em, v, DruidPower.Wolf, false));
            float vigor = d.Vigor;
            Druids.Tick(em, v, 1f, false);
            Assert.AreEqual(vigor, em.GetComponentData<Druid>(v).Vigor, 1e-3f, "Vigor parado");
            AncientForests.Change(em, 44, null);
            Assert.IsTrue(em.GetComponentData<Druid>(v).Silenced, "com 39 ainda calado");
            AncientForests.Change(em, 1, null);
            Assert.IsFalse(em.GetComponentData<Druid>(v).Silenced, "com 40, volta");
        }

        // ------------------------------------------------------------------ a muda ancestral na vila

        [Test]
        public void TheAncientSapling_GrowsInTwentyDays_ItsShadeHelpsCropsAndMood_AndFellingItCostsThirty()
        {
            using var f = new Forest("Muda", dt: 60f);
            f.RunVillagers = false;
            EntityManager em = f.Em;
            float2 home = new float2(60f, 60f);
            f.Load(home, 16);
            int3 spot = f.Feet(home);
            AncientSaplings.Plant(em, spot);
            f.Tick();
            Entity colony = Colony.Ensure(em);
            Assert.AreEqual(0, em.GetBuffer<AncientSapling>(colony)[0].Stage, "primeiro estágio");
            for (int i = 0; i < 24 * 12; i++) f.Tick();
            int stage12 = em.GetBuffer<AncientSapling>(colony)[0].Stage;
            Assert.That(stage12, Is.InRange(1, 2), "no dia 12, no meio");
            for (int i = 0; i < 24 * 9; i++) f.Tick();
            Assert.AreEqual(AncientSaplings.Grown, em.GetBuffer<AncientSapling>(colony)[0].Stage, "em 20 dias, crescida");
            f.Tick(2);
            Assert.AreEqual(BlockIds.AncientWood, f.Reader.Block(spot + new int3(0, 13, 0)), "14 de altura");
            Assert.AreEqual(BlockIds.AncientWood, f.Reader.Block(spot + new int3(1, 0, 1)), "2 × 2");
            Assert.IsTrue(AncientSaplings.ShadeNear(em, (float3)spot + new float3(4, 0, 0), ForestRules.ShadeReach));
            Entity v = f.Villager(f.Feet(home + new float2(3f, 0f)));
            f.Tick();
            Assert.IsTrue(Thoughts.Has(em.GetBuffer<Thought>(v), ThoughtKind.ShadeOfOldTree), "Sombra da árvore antiga");
            Assert.AreEqual(3, Thoughts.Value(ThoughtKind.ShadeOfOldTree));
            f.Favor = 0;
            // Derrubada: −30.
            for (int y = 0; y < 16; y++)
            for (int dz = 0; dz <= 1; dz++)
            for (int dx = 0; dx <= 1; dx++)
                VoxelWorldBootstrap.RequestEdit(em, spot + new int3(dx, y, dz), BlockIds.Air);
            f.Tick(2);
            Assert.AreEqual(ForestRules.FellAncientSapling, f.Favor, "−30");
            Assert.AreEqual(0, em.GetBuffer<AncientSapling>(colony).Length);
        }

        // ------------------------------------------------------------------ 17 · save

        [Test]
        public void SaveAndLoad_KeepTheFavorAndPacts_TheRiteOnItsSecondDay_ABearDruidWithThirty_AGuardianAwayAndASaplingOnDayTwelve()
        {
            string json;
            double riteStart, arrives;
            using (var f = new Forest("Antes do save"))
            {
                f.RunVillagers = false;
                EntityManager em = f.Em;
                Entity colony = Colony.Ensure(em);
                f.Favor = 85;
                ForestState s = AncientForests.Of(em);
                s.PactGuard = true;
                s.PactBranches = true;
                s.BranchesDue = f.Now + 100;
                s.Taught = 3;
                s.SaplingGiven = true;
                s.OfferDay = 7;
                AncientForests.Set(em, s);
                f.Load(f.Map.Forest.Centre + new float2(40f, 0f), 12);
                Entity rite = Adult(f, f.Map.Forest.Centre + new float2(40f, 0f));
                riteStart = f.Now - 1.5 * WorldTime.DayLength;
                em.AddComponentData(rite, new InRite { Start = riteStart, HealthAtStart = 1f });
                s = AncientForests.Of(em);
                s.RiteId = em.GetComponentData<Villager>(rite).Id;
                s.RiteStart = riteStart;
                s.RiteFood = 4;
                AncientForests.Set(em, s);
                Entity druid = Adult(f, f.Map.Forest.Centre + new float2(42f, 0f));
                Druids.Make(em, druid);
                Druids.Become(em, druid, DruidForm.Bear);
                Druid d = em.GetComponentData<Druid>(druid);
                d.Vigor = 30f;
                em.SetComponentData(druid, d);
                Spells.SetMode(em, druid, Spell.Calm, SpellMode.Auto);
                Spells.SetReserve(em, druid, 50f);
                DynamicBuffer<ForestGuardian> guards = em.GetBuffer<ForestGuardian>(colony);
                ForestGuardian g = guards[0];
                g.Away = true;
                g.AwayAt = new float3(10, 5, 10);
                g.Arrives = arrives = f.Now + 50;
                g.Health = 70f;
                guards[0] = g;
                AncientSaplings.Plant(em, new int3(60, 5, 60));
                DynamicBuffer<AncientSapling> saplings = em.GetBuffer<AncientSapling>(colony);
                AncientSapling a = saplings[0];
                a.Days = 12f;
                a.Stage = AncientSaplings.StageFor(12f);
                saplings[0] = a;
                AncientForests.Tapped(em, 3, f.Now);
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Forest("Depois do save");
            EntityManager r = after.Em;
            GameSave.RestoreColony(r, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            ForestState back = AncientForests.Of(r);
            Assert.AreEqual(85, back.Favor);
            Assert.IsTrue(back.Known && back.PactGuard && back.PactBranches && back.SaplingGiven);
            Assert.AreEqual(3, back.Taught);
            Assert.AreEqual(7, back.OfferDay);
            Assert.AreEqual(riteStart, back.RiteStart, 1e-3);
            Assert.AreEqual(4, back.RiteFood);
            Entity colonyR = Colony.Ensure(r);
            Assert.IsNotNull(AncientForests.CannotTap(r, 3, back.LastDay * (double)WorldTime.DayLength), "a árvore sangrada lembra");
            using (var q = r.CreateEntityQuery(typeof(InRite)))
            using (var rites = q.ToComponentDataArray<InRite>(Allocator.Temp))
            {
                Assert.AreEqual(1, rites.Length, "o rito no segundo dia");
                Assert.AreEqual(riteStart, rites[0].Start, 1e-3);
            }
            using (var q = r.CreateEntityQuery(typeof(Druid)))
            using (var druids = q.ToComponentDataArray<Druid>(Allocator.Temp))
            {
                Assert.AreEqual(1, druids.Length);
                Assert.AreEqual(DruidForm.Bear, druids[0].Form, "em forma de urso");
                Assert.AreEqual(30f, druids[0].Vigor, 1e-3f, "com Vigor 30");
            }
            using (var q = r.CreateEntityQuery(typeof(Druid), typeof(Spellbook)))
            {
                Spellbook book = q.GetSingleton<Spellbook>();
                Assert.AreEqual(SpellMode.Auto, book.Mode(Spell.Calm), "o modo que o jogador pôs");
                Assert.AreEqual(50f, book.Reserve, 1e-3f, "a reserva");
            }
            ForestGuardian away = r.GetBuffer<ForestGuardian>(colonyR)[0];
            Assert.IsTrue(away.Away, "o guardião fora por pacto");
            Assert.AreEqual(arrives, away.Arrives, 1e-3);
            Assert.AreEqual(70f, away.Health, 1e-3f);
            AncientSapling sap = r.GetBuffer<AncientSapling>(colonyR)[0];
            Assert.AreEqual(12f, sap.Days, 1e-3f, "a muda no dia 12");
            Assert.AreEqual(AncientSaplings.StageFor(12f), sap.Stage);
        }

        // ------------------------------------------------------------------ arte H4 · o espírito de cada floresta

        [Test]
        public void TheForestSpirit_IsTheForestsOwn_TheSameWorldAlwaysGivesIt_AllThreeAcrossSeeds_AndTheSaveKeepsIt()
        {
            // Os três bichos aparecem ao longo das sementes, num mesmo lugar e em lugares diferentes.
            var seen = new HashSet<ForestSpiritKind>();
            for (ulong seed = 1; seed <= 60; seed++) seen.Add(AncientForests.SpiritKindOf(seed, TestForest.xy, TestForest.z));
            Assert.AreEqual(3, seen.Count, "cervo, urso e lobo ao longo das sementes");
            seen.Clear();
            for (int k = 0; k < 60; k++) seen.Add(AncientForests.SpiritKindOf(Seed, new float2(200f + k * 37f, 900f - k * 11f), 150f));
            Assert.AreEqual(3, seen.Count, "e ao longo dos lugares da floresta");

            ForestSpiritKind first, other;
            string json;
            using (var f = new Forest("Espírito"))
            {
                first = AncientForests.Of(f.Em).Spirit;
                Assert.AreEqual(AncientForests.SpiritKindOf(Seed, TestForest.xy, TestForest.z), first, "o da semente e do lugar");
                Assert.AreEqual(first, AncientForests.SpiritKind(f.Em));
                // O save guarda o que está no estado (não o recalcula): troca-se antes de salvar.
                ForestState s = AncientForests.Of(f.Em);
                other = (ForestSpiritKind)(((int)first + 1) % 3);
                s.Spirit = other;
                AncientForests.Set(f.Em, s);
                json = JsonUtility.ToJson(ForestSave.Capture(f.Em));
            }
            using (var again = new Forest("O mesmo mundo"))
                Assert.AreEqual(first, AncientForests.Of(again.Em).Spirit, "o mesmo mundo, o mesmo espírito");
            using var after = new Forest("Depois do save");
            ForestSave.Restore(after.Em, JsonUtility.FromJson<ForestSave>(json));
            Assert.AreEqual(other, AncientForests.Of(after.Em).Spirit, "o save traz o espírito");
            Assert.AreEqual(other, AncientForests.SpiritKind(after.Em));
        }
    }
}
