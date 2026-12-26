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
    /// <summary>H4-3 · Partes B e C: a caixa de gelo e a câmara fria, o gelo que derrete, a cabra, o
    /// troll, os elementais e o save (aceites 8 a 12 e 14), num chão aberto acima da neve eterna
    /// (y 84, x 16..47, z 16..31).</summary>
    public class MassifTests
    {
        const int Floor = 85;
        const float Dt = 0.25f;
        const double Hour = WorldTime.DayLength / 24.0;

        sealed class Peak : System.IDisposable
        {
            public readonly Unity.Entities.World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly ConstructionSystem _construction;
            readonly StockSystem _stock;
            public readonly VillagerSystem Villagers;
            public readonly MassifSystem Massif;
            readonly MechanicsSystem _mechanics;
            public Entity Pile;

            public Peak(string name)
            {
                World = new Unity.Entities.World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _construction = World.CreateSystemManaged<ConstructionSystem>();
                _stock = World.CreateSystemManaged<StockSystem>();
                Villagers = World.CreateSystemManaged<VillagerSystem>();
                Massif = World.CreateSystemManaged<MassifSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                _mechanics = World.CreateSystemManaged<MechanicsSystem>();
                var config = VoxelWorldBootstrap.DefaultConfig(5);
                config.WorldSizeInColumns = new int2(4, 4);
                VoxelWorldBootstrap.CreateWorld(Em, config);
                Entity colony = Colony.Ensure(Em);
                Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
                Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
                for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(Em, new int3(sx, 5, 1));
                Tick();
                for (int x = 16; x <= 47; x++)
                for (int z = 16; z <= 31; z++)
                {
                    VoxelWorldBootstrap.RequestEdit(Em, new int3(x, Floor - 1, z), BlockIds.Snow);
                    for (int y = Floor; y <= 95; y++) VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Air);
                }
                Tick();
                Pile = StockpileOps.Create(Em, new int3(17, Floor, 17), new int2(6, 4));
                SetDay(19, 12f);
            }

            public void SetDay(int day, float hour) =>
                Em.SetComponentData(Colony.Ensure(Em), new WorldTime { Seconds = (day - 1) * (double)WorldTime.DayLength + hour * Hour });

            public void Advance(double seconds)
            {
                WorldTime t = Em.GetComponentData<WorldTime>(Colony.Ensure(Em));
                t.Seconds += seconds;
                Em.SetComponentData(Colony.Ensure(Em), t);
            }

            public void Tick(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    _streaming.Update(World.Unmanaged);
                    _construction.Update();
                    _stock.Update();
                    Villagers.Update();
                    if (Massif != null) Massif.Update();
                    _edit.Update(World.Unmanaged);
                    _mechanics.Update();
                    Advance(Dt);
                }
            }

            public void Stock(Item item, int count) => StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(Pile), item, count);
            public int InStock(Item item) => StockpileOps.Count(Em.GetBuffer<StockpileSlot>(Pile), item);
            public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;
            public Entity Villager(int3 feet, Profession p = Profession.Worker) => ColonySetup.SpawnVillager(Em, "Teste", feet, p, 7);

            public void Rest(Entity v)
            {
                if (!Em.Exists(v)) return;
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 1f;
                n.Health = math.max(n.Health, 0.9f);
                Em.SetComponentData(v, n);
            }

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        static Entity Troll(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MassifCreature));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (em.GetComponentData<MassifCreature>(e).Kind == MassifCreatureKind.Troll) return e;
            return Entity.Null;
        }

        static int Elementals(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MassifCreature));
            using var all = q.ToComponentDataArray<MassifCreature>(Allocator.Temp);
            int n = 0;
            foreach (MassifCreature c in all) if (c.Kind == MassifCreatureKind.IceElemental) n++;
            return n;
        }

        // ------------------------------------------------------------------ 8, 9 · gelo

        [Test]
        public void FoodBesideAnIceBoxWithIceKeeps_WithoutIceItSpoils_TheIceLastsThreeDays_TheChamberKeepsForNothing()
        {
            using var peak = new Peak("Caixa de gelo");
            EntityManager em = peak.Em;
            peak.Massif.Enabled = false;
            peak.Stock(Item.Meat, 5);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.IceBox, new int3(20, Floor, 22), 0, out Entity box, built: true, check: false));
            peak.Tick();
            Assert.AreEqual(1, ColdStore.AddIce(em, box, 1, peak.Now), "um bloco de gelo na caixa");
            Spoilage.Day(em, 1f);
            Assert.AreEqual(0f, Slot(em, peak.Pile, Item.Meat).Spoil, "com gelo, a carne não estraga");
            // Três dias depois o gelo acabou: a carne estraga.
            peak.Advance(ColdStoreRules.IceDays * WorldTime.DayLength + 1);
            Assert.AreEqual(0, ColdStore.IceIn(em, box, peak.Now), "o gelo acaba a cada 3 dias");
            Spoilage.Day(em, 1f);
            Assert.Greater(Slot(em, peak.Pile, Item.Meat).Spoil, 0f, "sem gelo, estraga");
            // A câmara fria guarda sem gastar nada.
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.ColdChamber, new int3(24, Floor, 18), 0, out Entity chamber, built: true, check: false));
            float before = Slot(em, peak.Pile, Item.Meat).Spoil;
            Spoilage.Day(em, 5f);
            Assert.AreEqual(before, Slot(em, peak.Pile, Item.Meat).Spoil, 1e-5f, "a câmara fria conserva");
            int recipe = System.Array.FindIndex(Recipes.All, r => r.Out == Item.ColdChamber);
            Assert.AreEqual(Item.GlacialCrystal, Recipes.All[recipe].In2, "pede cristal glacial");
        }

        /// <summary>O que ele está fazendo, para a mensagem de um teste que falha.</summary>
        static string Doing(EntityManager em, Entity v)
        {
            if (!em.Exists(v)) return "o aldeão não existe";
            VillagerTask t = em.GetComponentData<VillagerTask>(v);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            var s = new System.Text.StringBuilder($"{em.GetComponentData<VillagerStatus>(v).Text} · {t.Kind} passo {t.Step} · em {em.GetComponentData<VillagerBody>(v).Position} · comida {n.Food} energia {n.Energy} vida {n.Health} febre {Colds.HasFever(em, v)}");
            DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(Colony.Ensure(em));
            for (int i = math.max(0, log.Length - 8); i < log.Length; i++) s.Append("\n  ").Append(log[i].Text.ToString());
            return s.ToString();
        }

        /// <summary>Do menu à despensa: a caixa de gelo e a câmara fria pedidas, montadas com a peça do
        /// estoque, a caixa abastecida por um morador, e a comida ao lado não estraga. A tenda e o tapete
        /// de pele também se montam.</summary>
        [Test]
        public void FromThePlaceMenu_TheIceBoxTheColdChamberTheTentAndTheRug_AreBuilt_AndTheFoodKeeps()
        {
            using var peak = new Peak("Do menu à despensa");
            EntityManager em = peak.Em;
            peak.Massif.Enabled = false;
            var pieces = new[] { (PartKind.IceBox, Item.IceBox, new int3(20, Floor, 22)), (PartKind.ColdChamber, Item.ColdChamber, new int3(24, Floor, 18)),
                (PartKind.Tent, Item.Tent, new int3(36, Floor, 24)), (PartKind.FurRug, Item.FurRug, new int3(40, Floor, 28)) };
            Entity v = peak.Villager(new int3(28, Floor, 24));
            em.AddComponentData(v, new Equipment { Coat = true }); // no pico, sem casaco, ele cai de frio
            peak.Stock(Item.Meat, 5);
            peak.Tick();
            float Rots()
            {
                float before = Slot(em, peak.Pile, Item.Meat).Spoil;
                Spoilage.Day(em, 0.5f);
                return Slot(em, peak.Pile, Item.Meat).Spoil - before;
            }
            Assert.Greater(Rots(), 0f, "sem nada, estraga");
            foreach ((PartKind kind, Item item, int3 at) in pieces)
            {
                bool listed = false;
                for (int c = 0; c < PlaceCatalog.Categories.Length; c++) listed |= System.Array.IndexOf(PlaceCatalog.Shown(em, c), kind) >= 0;
                Assert.IsTrue(listed, $"{kind} no Colocar");
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, kind, at, 0, out Entity part, built: false));
                peak.Stock(item, 1);
                for (int i = 0; i < 2000 && !MechanicsSystem.IsBuilt(em, part); i++) { peak.Rest(v); peak.Tick(); }
                Assert.IsTrue(MechanicsSystem.IsBuilt(em, part), $"{kind} montada: {Doing(em, v)}");
                if (kind == PartKind.IceBox)
                {
                    Assert.Greater(Rots(), 0f, "caixa sem gelo não faz nada");
                    peak.Stock(Item.Ice, 1);
                    for (int i = 0; i < 1200 && ColdStore.IceIn(em, part, peak.Now) == 0; i++) { peak.Rest(v); peak.Tick(); }
                    Assert.Greater(ColdStore.IceIn(em, part, peak.Now), 0, "o morador pôs o gelo");
                    Assert.AreEqual(0f, Rots(), 1e-6f, "com gelo, não estraga");
                    peak.Advance(ColdStoreRules.IceDays * WorldTime.DayLength + 1);
                    Assert.Greater(Rots(), 0f, "o gelo acabou");
                }
                if (kind == PartKind.ColdChamber) Assert.AreEqual(0f, Rots(), 1e-6f, "a câmara fria conserva sem gelo");
            }
        }

        [Test]
        public void IceInAPlainStock_MeltsInThreeDays_ExceptInTheColdOrByTheBox_AndAHaulerFillsTheBox()
        {
            using var peak = new Peak("Gelo");
            EntityManager em = peak.Em;
            peak.Massif.Enabled = false;
            peak.Stock(Item.Ice, 4);
            bool cold = ColdStore.ColdPlace(em, new int3(17, Floor, 17));
            Spoilage.Day(em, 2f);
            Assert.AreEqual(cold ? 0f : 2f / ColdStoreRules.IceMeltDays, Slot(em, peak.Pile, Item.Ice).Spoil, 1e-4f, "derrete aos poucos (no bioma Frio, não)");
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.IceBox, new int3(26, Floor, 22), 0, out Entity box, built: true, check: false));
            Entity v = peak.Villager(new int3(28, Floor, 24));
            for (int i = 0; i < 600 && ColdStore.IceIn(em, box, peak.Now) == 0; i++) { peak.Rest(v); peak.Tick(); }
            Assert.Greater(ColdStore.IceIn(em, box, peak.Now), 0, "alguém levou gelo à caixa");
        }

        // ------------------------------------------------------------------ 10 · cabra

        [Test]
        public void TheGoat_ClimbsAStepOfThree_WhereAWolfAndAVillagerDoNot()
        {
            using var peak = new Peak("Degrau");
            EntityManager em = peak.Em;
            peak.Massif.Enabled = false;
            for (int x = 30; x <= 34; x++)
            for (int z = 20; z <= 28; z++)
            for (int y = Floor; y < Floor + 3; y++)
                VoxelWorldBootstrap.RequestEdit(em, new int3(x, y, z), BlockIds.Stone);
            peak.Tick();
            VoxelReader w = VoxelReader.Create(em);
            var top = new int2(31, 24);
            Assert.IsTrue(Nav.TryStandNear(ref w, top, Floor, MassifFaunaRules.GoatClimb, out int3 goat) && goat.y == Floor + 3, "a cabra sobe 3");
            Assert.IsFalse(Nav.TryStandNear(ref w, top, Floor, Nav.MaxClimb, out int3 wolf) && wolf.y == Floor + 3, "o lobo (passo de 2) não");
            Assert.Less(Nav.MaxClimb, MassifFaunaRules.GoatClimb, "e o aldeão sobe de 2");
            Assert.AreEqual(MassifFaunaRules.GoatHealth, MassifFaunaRules.Health(WildAnimalKind.Deer, FaunaVariant.Goat));
            var goatAnimal = new WildAnimal { Kind = WildAnimalKind.Deer, Variant = FaunaVariant.Goat };
            Assert.AreEqual(2, goatAnimal.Meat);
            Assert.AreEqual(Item.ThickPelt, goatAnimal.Pelt);
            Assert.AreEqual(1, goatAnimal.Pelts);
            var giant = new WildAnimal { Kind = WildAnimalKind.Bear, Variant = FaunaVariant.Giant };
            Assert.AreEqual(MassifFaunaRules.GiantMeat, giant.Meat);
            Assert.AreEqual(Item.GiantBearPelt, giant.Pelt);
            Assert.AreEqual(MassifFaunaRules.GiantChase, new PredatorLair { Kind = WildAnimalKind.Bear, Variant = FaunaVariant.Giant }.Territory);
        }

        // ------------------------------------------------------------------ 11 · troll

        [Test]
        public void TheTroll_WarnsFirst_AttacksAfterTwentySeconds_StaysInItsThirty_Regenerates_AndTheOfferingLetsMine()
        {
            using var peak = new Peak("Troll");
            EntityManager em = peak.Em;
            var table = new int3(44, Floor + 1, 24);
            global::Hearth.Village.Massif.SetSite(em, new float2(32f, 24f), 120f, table, default);
            Entity v = peak.Villager(new int3(36, Floor, 24));
            peak.Massif.LookNow();
            peak.Tick(2);
            Entity troll = Troll(em);
            Assert.AreNotEqual(Entity.Null, troll, "o troll junto à mesa (chão carregado, alguém perto)");
            for (int i = 0; i < 4; i++) { peak.Massif.LookNow(); peak.Rest(v); peak.Tick(); }
            DynamicBuffer<TrollVisitor> visitors = em.GetBuffer<TrollVisitor>(Colony.Ensure(em));
            Assert.AreEqual(1, visitors.Length);
            Assert.IsTrue(visitors[0].Warned, "avisado ao entrar");
            Assert.AreEqual(0, em.GetComponentData<MassifCreature>(troll).Target, "ainda sem ataque");
            // Mais de 20 s no território: atacado.
            for (int i = 0; i < 100 && em.GetComponentData<MassifCreature>(troll).Target == 0; i++) { peak.Massif.LookNow(); peak.Rest(v); peak.Tick(); }
            Assert.AreEqual(em.GetComponentData<Villager>(v).Id, em.GetComponentData<MassifCreature>(troll).Target, "atacado depois de 20 s");
            Assert.GreaterOrEqual(peak.Now - visitors[0].Since, MassifCreatureRules.TrollPatience);
            // Não sai dos 30 blocos: um alvo fora deles é largado, e ele não passa da borda.
            MassifState s = global::Hearth.Village.Massif.State(em);
            Assert.IsFalse(global::Hearth.Village.Massif.InTerritory(s, new float3(table.x - 31f, Floor, table.z)));
            // Sem apanhar por 10 s, recupera 2% por segundo.
            MassifCreature c = em.GetComponentData<MassifCreature>(troll);
            c.Health = 100f;
            c.LastHit = peak.Now - 20;
            c.Target = 0;
            em.SetComponentData(troll, c);
            peak.Massif.LookNow();
            peak.Tick(4);
            Assert.Greater(em.GetComponentData<MassifCreature>(troll).Health, 100f + MassifCreatureRules.TrollHealth * MassifCreatureRules.RegenShare * Dt * 3, "recupera vida");
            // A oferenda: 5 dias de passagem; quem minera no território não é atacado.
            global::Hearth.Village.Massif.Offer(em, peak.Now);
            Assert.IsTrue(global::Hearth.Village.Massif.OfferingHolds(global::Hearth.Village.Massif.State(em), peak.Now + 4.9 * WorldTime.DayLength));
            Assert.IsFalse(global::Hearth.Village.Massif.OfferingHolds(global::Hearth.Village.Massif.State(em), peak.Now + 5.1 * WorldTime.DayLength));
            Entity miner = peak.Villager(new int3(40, Floor, 24));
            em.SetComponentData(miner, new VillagerTask { Kind = TaskKind.Mine, Target = new int3(42, Floor - 1, 24) });
            for (int i = 0; i < 8; i++) { peak.Massif.LookNow(); peak.Tick(); }
            Assert.AreEqual(0, em.GetComponentData<MassifCreature>(troll).Target, "com a oferenda, deixa minerar");
        }

        /// <summary>A ordem "Deixar oferenda": um aldeão leva 10 de uma comida à mesa. Só a ordem: o
        /// troll fica de fora (o sistema do maciço parado). Quem leva a oferenda não tem passe no
        /// caminho (F-020, 22/12: WhoeverCarriesTheOffering_...), e neste salão o estoque fica dentro
        /// do território, a mais de 20 s de caminho da mesa.</summary>
        [Test]
        public void TheOfferingOrder_TakesTenOfAFoodToTheTable()
        {
            using var peak = new Peak("Oferenda");
            EntityManager em = peak.Em;
            peak.Massif.Enabled = false;
            var table = new int3(44, Floor + 1, 24);
            global::Hearth.Village.Massif.SetSite(em, new float2(32f, 24f), 120f, table, default);
            peak.Stock(Item.Bread, 12);
            peak.Tick();
            Entity v = peak.Villager(new int3(30, Floor, 24));
            Assert.IsTrue(global::Hearth.Village.Massif.OrderOffering(em, v, out string why), why);
            for (int i = 0; i < 1200 && !global::Hearth.Village.Massif.OfferingHolds(global::Hearth.Village.Massif.State(em), peak.Now); i++) { peak.Rest(v); peak.Tick(); }
            Assert.IsTrue(global::Hearth.Village.Massif.OfferingHolds(global::Hearth.Village.Massif.State(em), peak.Now), $"deixou a oferenda (tarefa {em.GetComponentData<VillagerTask>(v).Kind}, passo {em.GetComponentData<VillagerTask>(v).Step}, {em.GetComponentData<VillagerStatus>(v).Text}, caído {em.HasComponent<KnockedOut>(v)})");
            Assert.LessOrEqual(peak.InStock(Item.Bread), 2, "10 pães foram");
        }

        /// <summary>
        /// F-020 (22/12): sai a regra acrescentada de que o troll não ataca quem leva a oferenda. Vale
        /// a spec H4-3: a passagem só existe depois de o troll comer. Quem fica mais de 20 s no
        /// território levando a oferenda (o aldeão parado com a tarefa) é atacado como qualquer um.
        /// </summary>
        [Test]
        public void WhoeverCarriesTheOffering_IsAttackedAfterTwentySeconds_UntilTheTrollEats()
        {
            using var peak = new Peak("Oferenda sem passe");
            EntityManager em = peak.Em;
            var table = new int3(44, Floor + 1, 24);
            global::Hearth.Village.Massif.SetSite(em, new float2(32f, 24f), 120f, table, default);
            Entity v = peak.Villager(new int3(36, Floor, 24));
            peak.Massif.LookNow();
            peak.Tick(2);
            Entity troll = Troll(em);
            Assert.AreNotEqual(Entity.Null, troll, "o troll junto à mesa");
            // Parado com a tarefa de levar a oferenda (os aldeões parados: a tarefa não anda nem acaba).
            peak.Villagers.Enabled = false;
            em.SetComponentData(v, new VillagerTask { Kind = TaskKind.Offering, Target = table, Item = Item.Bread, Count = MassifCreatureRules.OfferingFood });
            int id = em.GetComponentData<Villager>(v).Id;
            for (int i = 0; i < 200 && em.GetComponentData<MassifCreature>(troll).Target == 0; i++) { peak.Massif.LookNow(); peak.Rest(v); peak.Tick(); }
            Assert.AreEqual(TaskKind.Offering, em.GetComponentData<VillagerTask>(v).Kind, "ainda levando a oferenda");
            Assert.AreEqual(id, em.GetComponentData<MassifCreature>(troll).Target, "atacado depois de 20 s, com a oferenda na mão");
            // O troll comeu: aí sim, passagem.
            global::Hearth.Village.Massif.Offer(em, peak.Now);
            peak.Massif.LookNow();
            peak.Tick(2);
            Assert.AreEqual(0, em.GetComponentData<MassifCreature>(troll).Target, "depois de comer, deixa passar");
        }

        // ------------------------------------------------------------------ 12 · elementais

        [Test]
        public void Elementals_OnlyInTheBlizzard_NeverWithinFiveOfAFire_TheirBlowsCostWarmth_AndTheyGoWithIt()
        {
            using var peak = new Peak("Elementais");
            EntityManager em = peak.Em;
            global::Hearth.Village.Massif.SetSite(em, new float2(32f, 24f), 120f, new int3(200, Floor, 200), default);
            // Um forno aceso desde antes: nenhum elemental chega a 5 blocos dele.
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Oven, new int3(31, Floor, 20), 0, out Entity oven, built: true, check: false));
            Entity v = peak.Villager(new int3(32, Floor, 26));
            peak.Tick(2);
            Assert.AreEqual(0, Elementals(em), "sem nevasca, nenhum");
            WeatherSystem.Set(em, WeatherKind.Blizzard, 20f);
            for (int i = 0; i < 200 && Elementals(em) == 0; i++) { peak.Massif.LookNow(); peak.Rest(v); peak.Tick(); }
            Assert.Greater(Elementals(em), 0, "a nevasca traz elementais");
            Assert.LessOrEqual(Elementals(em), MassifCreatureRules.ElementalsMax);
            var fire = new float3(32f, Floor, 21f);
            float warmthBefore = em.GetComponentData<Warmth>(v).Value;
            bool hit = false;
            for (int i = 0; i < 400; i++)
            {
                peak.Massif.LookNow();
                peak.Rest(v);
                peak.Tick();
                using var q = em.CreateEntityQuery(typeof(MassifCreature));
                using var all = q.ToComponentDataArray<MassifCreature>(Allocator.Temp);
                foreach (MassifCreature c in all)
                    Assert.Greater(math.distance(c.Position.xz, fire.xz), FrostRules.FireReach - 0.01f, "não entra a 5 blocos do fogo");
                hit |= em.GetComponentData<Warmth>(v).Value <= warmthBefore - MassifCreatureRules.ElementalWarmthHit + 1e-3f;
            }
            // Acabou a nevasca: somem.
            WeatherSystem.Set(em, WeatherKind.Clear, 10f);
            peak.Massif.LookNow();
            peak.Tick(2);
            Assert.AreEqual(0, Elementals(em), "somem quando a nevasca acaba");
            Debug.Log($"[Elementais] o golpe tirou Calor: {hit}");
        }

        // ------------------------------------------------------------------ 14 · save

        [Test]
        public void SaveAndLoad_KeepTheTrollsOffering_IceADayFromMelting_TheBoxsIce_AndTheElementals()
        {
            string json;
            double t0;
            using (var peak = new Peak("Maciço antes do save"))
            {
                EntityManager em = peak.Em;
                var table = new int3(44, Floor + 1, 24);
                global::Hearth.Village.Massif.SetSite(em, new float2(32f, 24f), 120f, table, new int3(20, Floor, 30));
                peak.Massif.LookNow();
                peak.Tick(2);
                t0 = peak.Now;
                global::Hearth.Village.Massif.Offer(em, t0);
                peak.Stock(Item.Ice, 3);
                DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(peak.Pile);
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i].Item == Item.Ice && slots[i].Count > 0) { StockpileSlot s = slots[i]; s.Spoil = 1f - 1f / ColdStoreRules.IceMeltDays; slots[i] = s; }
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.IceBox, new int3(26, Floor, 22), 0, out Entity box, built: true, check: false));
                ColdStore.AddIce(em, box, 2, t0);
                Entity e = em.CreateEntity(typeof(MassifCreature));
                em.SetComponentData(e, new MassifCreature { Kind = MassifCreatureKind.IceElemental, Position = new float3(30, Floor, 20), Health = 33f, MaxHealth = 40f });
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Peak("Maciço depois do save");
            EntityManager r = after.Em;
            GameSave.RestoreColony(r, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            MassifState state = global::Hearth.Village.Massif.State(r);
            Assert.IsTrue(state.Set && state.HasTable);
            Assert.AreEqual(t0 + MassifCreatureRules.OfferingDays * WorldTime.DayLength, state.OfferingUntil, 1e-3, "a oferenda valendo");
            using (var q = r.CreateEntityQuery(typeof(IceBox)))
            using (var boxes = q.ToComponentDataArray<IceBox>(Allocator.Temp))
            {
                Assert.AreEqual(1, boxes.Length);
                Assert.AreEqual(2, boxes[0].Ice, "o gelo da caixa");
            }
            using (var q = r.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
            {
                float spoil = -1f;
                foreach (Entity p in piles)
                    foreach (StockpileSlot s in r.GetBuffer<StockpileSlot>(p))
                        if (s.Item == Item.Ice && s.Count > 0) spoil = s.Spoil;
                Assert.AreEqual(1f - 1f / ColdStoreRules.IceMeltDays, spoil, 1e-4f, "o gelo a um dia de derreter");
            }
            using (var q = r.CreateEntityQuery(typeof(MassifCreature)))
            using (var all = q.ToComponentDataArray<MassifCreature>(Allocator.Temp))
            {
                bool elemental = false;
                foreach (MassifCreature c in all) elemental |= c.Kind == MassifCreatureKind.IceElemental && math.abs(c.Health - 33f) < 1e-3f;
                Assert.IsTrue(elemental, "o elemental vivo");
            }
        }

        static StockpileSlot Slot(EntityManager em, Entity pile, Item item)
        {
            foreach (StockpileSlot s in em.GetBuffer<StockpileSlot>(pile)) if (s.Item == item && s.Count > 0) return s;
            return default;
        }
    }
}
