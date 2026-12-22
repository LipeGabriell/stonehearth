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
    /// Lote 1 de specs/MECANICAS-APROVADAS-ASTRA.md (Ofícios e fabricação): os cinco níveis,
    /// a qualidade separada do material, a autoria da peça e o pedido Automático ou de um artesão.
    /// Num salão cavado na rocha (x 16..47, z 16..31, y -124..-113), como os da alquimia.
    /// </summary>
    public class OficiosTests
    {
        const int Floor = -124;
        static readonly int3 HallMin = new int3(16, Floor, 16);
        static readonly int3 HallMax = new int3(47, -113, 31);
        const float Dt = 0.25f;

        sealed class Hall : System.IDisposable
        {
            public readonly Unity.Entities.World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly ConstructionSystem _construction;
            readonly StockSystem _stock;
            public readonly VillagerSystem Villagers;
            readonly MechanicsSystem _mechanics;
            public Entity Pile;

            public Hall(string name)
            {
                World = new Unity.Entities.World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _construction = World.CreateSystemManaged<ConstructionSystem>();
                _stock = World.CreateSystemManaged<StockSystem>();
                Villagers = World.CreateSystemManaged<VillagerSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                _mechanics = World.CreateSystemManaged<MechanicsSystem>();
                var config = VoxelWorldBootstrap.DefaultConfig(5);
                config.WorldSizeInColumns = new int2(4, 4);
                VoxelWorldBootstrap.CreateWorld(Em, config);
                Entity colony = Colony.Ensure(Em);
                Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
                Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
                for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(Em, new int3(sx, -8, 1));
                Tick();
                for (int x = HallMin.x; x <= HallMax.x; x++)
                for (int y = HallMin.y; y <= HallMax.y; y++)
                for (int z = HallMin.z; z <= HallMax.z; z++)
                    VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Air);
                Tick();
                Pile = StockpileOps.Create(Em, new int3(17, Floor, 17), new int2(6, 4));
                Em.SetComponentData(colony, new WorldTime { Seconds = 2 * (double)WorldTime.DayLength + 10f * WorldTime.DayLength / 24f });
            }

            public void Tick(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    _streaming.Update(World.Unmanaged);
                    _construction.Update();
                    _stock.Update();
                    Villagers.Update();
                    _edit.Update(World.Unmanaged);
                    _mechanics.Update();
                }
            }

            public void Stock(Item item, int count) => StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(Pile), item, count);
            public int InStock(Item item) => StockpileOps.Count(Em.GetBuffer<StockpileSlot>(Pile), item);
            public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;

            public Entity Villager(int3 feet, Profession p = Profession.Worker, string name = "Teste") => ColonySetup.SpawnVillager(Em, name, feet, p, 7);

            public void SetXp(Entity v, int xp)
            {
                Villager who = Em.GetComponentData<Villager>(v);
                who.Experience = xp;
                Em.SetComponentData(v, who);
            }

            public void Rest(Entity v)
            {
                if (!Em.Exists(v)) return;
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 1f;
                Em.SetComponentData(v, n);
            }

            /// <summary>Itens no chão, nas mãos e no estoque.</summary>
            public int Anywhere(Item item)
            {
                int n = InStock(item);
                using var q = Em.CreateEntityQuery(typeof(GroundItem));
                using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
                foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
                using var vq = Em.CreateEntityQuery(typeof(Carrying));
                using var hands = vq.ToComponentDataArray<Carrying>(Allocator.Temp);
                foreach (Carrying c in hands) if (c.Item == item) n += c.Count;
                return n;
            }

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        static int RecipeOf(Item out_) => System.Array.FindIndex(Recipes.All, r => r.Out == out_);

        // ------------------------------------------------------------------ A · cinco níveis

        [Test]
        public void FiveLevels_ForEveryTrade_ByAccumulatedExperience()
        {
            int[] at = { 0, 200, 600, 1500, 3500 };
            string[] names = { "aprendiz", "praticante", "experiente", "especialista", "mestre" };
            for (int level = 0; level < TradeLevels.Count; level++)
            {
                Assert.AreEqual(at[level], TradeLevels.XpAt(level));
                Assert.AreEqual(level, Professions.Level(at[level]), $"{names[level]} começa em {at[level]}");
                if (level > 0) Assert.AreEqual(level - 1, Professions.Level(at[level] - 1), "um ponto antes é o nível de baixo");
                Assert.AreEqual(names[level], TradeLevels.Name(level));
                Assert.AreEqual(level + 1 < TradeLevels.Count ? at[level + 1] : 0, TradeLevels.Next(at[level]));
            }
            Assert.AreEqual(TradeLevels.Master, Professions.Level(60000), "não passa do Mestre");
        }

        [Test]
        public void SwitchingTrade_KeepsTheExperienceOfEachTrade_AndTheLevelComesFromIt()
        {
            var v = new Hearth.Village.Villager { Profession = Profession.Smith, Experience = 1600 };
            var kept = new TradeExperience();
            TradeExperience.Switch(ref v, ref kept, Profession.Guard);
            Assert.AreEqual(0, v.Experience, "começa do zero no ofício novo");
            Assert.AreEqual(TradeLevels.Apprentice, Professions.Level(v.Experience));
            v.Experience = 3600;
            TradeExperience.Switch(ref v, ref kept, Profession.Smith);
            Assert.AreEqual(1600, v.Experience, "a forja volta com o que tinha");
            Assert.AreEqual(TradeLevels.Specialist, Professions.Level(v.Experience));
            Assert.AreEqual(3600, kept.Get(Profession.Guard), "e o que ganhou de guarda fica guardado");
            Assert.AreEqual(TradeLevels.Master, Professions.Level(kept.Get(Profession.Guard)));
        }

        [Test]
        public void MilitaryAndCivilTrades_GoThroughTheFiveLevels_WithTheBenefitsOfBefore()
        {
            // Promoções: os limiares de antes (200 e 600), com o nome novo.
            var guard = new Hearth.Village.Villager { Profession = Profession.Guard, Experience = 599 };
            StringAssert.Contains("guarda experiente", Professions.Requirement(Profession.Knight, guard, default));
            guard.Experience = 600;
            Assert.IsNull(Professions.Requirement(Profession.Knight, guard, default), "cavaleiro: guarda Experiente");
            var farmer = new Hearth.Village.Villager { Profession = Profession.Farmer, Experience = 199 };
            StringAssert.Contains("praticante", Professions.Requirement(Profession.Cook, farmer, default));
            farmer.Experience = 200;
            Assert.IsNull(Professions.Requirement(Profession.Cook, farmer, default), "cozinheiro: fazendeiro Praticante");
            Assert.IsFalse(Professions.BetterWeapon(Profession.Archer, TradeLevels.ExperiencedAt - 1, out _));
            Assert.IsTrue(Professions.BetterWeapon(Profession.Archer, TradeLevels.ExperiencedAt, out _), "a besta do arqueiro Experiente");

            // Degraus que já existiam: nunca baixam e o Mestre fica no melhor de antes.
            int[] engineer = { 0, 1, 2, 3, 3 };
            int[] militia = { 0, 1, 2, 3, 3 };
            int[] handling = { 0, 1, 2, 2, 2 };
            for (int level = 0; level < TradeLevels.Count; level++)
            {
                int xp = TradeLevels.XpAt(level);
                Assert.AreEqual(engineer[level], EngineerRules.Rank(xp), $"engenheiro {TradeLevels.Name(level)}");
                Assert.AreEqual(militia[level], Militia.Rank(xp), $"milícia {TradeLevels.Name(level)}");
                Assert.AreEqual(handling[level], TradeLevels.Handling(xp));
                Assert.AreEqual(math.min(2, level), TradeLevels.Furniture(level), "os móveis seguem a regra de antes");
            }
            // A receita que pedia a faixa 2 pede Experiente; a que pedia a 1, Praticante.
            Assert.AreEqual(TradeLevels.Experienced, Recipes.All[RecipeOf(Item.Sword)].MinLevel);
            Assert.AreEqual(TradeLevels.Practitioner, Recipes.All[RecipeOf(Item.IronPickaxe)].MinLevel);
        }

        [Test]
        public void TheGuardsExperience_FromTheMilitia_ClimbsTheLevels()
        {
            using var hall = new Hall("Milícia");
            EntityManager em = hall.Em;
            Entity v = hall.Villager(new int3(30, Floor, 24));
            int[] ranks = new int[TradeLevels.Count];
            for (int level = 1; level < TradeLevels.Count; level++)
            {
                int need = TradeLevels.XpAt(level) - Militia.GuardExperience(em, v);
                Militia.Practise(em, v, need / MilitiaRules.PracticePerSecond + 0.01f, Entity.Null);
                Assert.AreEqual(level, Professions.Level(Militia.GuardExperience(em, v)), $"guarda {TradeLevels.Name(level)}");
                ranks[level] = Militia.Rank(Militia.GuardExperience(em, v));
            }
            for (int level = 1; level < TradeLevels.Count; level++) Assert.GreaterOrEqual(ranks[level], ranks[level - 1]);
        }

        [Test]
        public void TheLevels_SurviveSavingAndLoading()
        {
            string json;
            int id;
            using (var hall = new Hall("Níveis antes"))
            {
                EntityManager em = hall.Em;
                Entity v = hall.Villager(new int3(30, Floor, 24), Profession.Smith, "Brita");
                id = em.GetComponentData<Hearth.Village.Villager>(v).Id;
                hall.SetXp(v, 3600);
                TradeExperience kept = em.GetComponentData<TradeExperience>(v);
                kept.Set(Profession.Guard, 1500);
                kept.Set(Profession.Carpenter, 250);
                em.SetComponentData(v, kept);
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Hall("Níveis depois");
            GameSave.RestoreColony(after.Em, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            Entity back = ColonyLog.Find(after.Em, id);
            Assert.AreNotEqual(Entity.Null, back);
            Hearth.Village.Villager who = after.Em.GetComponentData<Hearth.Village.Villager>(back);
            Assert.AreEqual(Profession.Smith, who.Profession);
            Assert.AreEqual(TradeLevels.Master, Professions.Level(who.Experience));
            TradeExperience restored = after.Em.GetComponentData<TradeExperience>(back);
            Assert.AreEqual(TradeLevels.Specialist, Professions.Level(restored.Get(Profession.Guard)));
            Assert.AreEqual(TradeLevels.Practitioner, Professions.Level(restored.Get(Profession.Carpenter)));
        }
    }
}
