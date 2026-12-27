using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Os erros da seção 6 de BASE-6 (e três do mapa de otimização), cada um com o teste que falhava antes
    /// do conserto. Só usa o que já existia antes deles, para poder rodar no código velho; o que é novo está
    /// em ErrosDeConteudoRegrasTests, e o que é de tela em ErrosDeConteudoTelas.
    /// </summary>
    public class ErrosDeConteudoTests
    {
        const int Floor = -124;
        static readonly int3 HallMin = new int3(16, Floor, 16);
        static readonly int3 HallMax = new int3(47, -113, 31);
        const float Dt = 0.25f;
        const double Hour = WorldTime.DayLength / 24.0;

        /// <summary>Um salão fechado na rocha, com um estoque.</summary>
        internal sealed class Hall : System.IDisposable
        {
            public readonly World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly ConstructionSystem _construction;
            readonly StockSystem _stock;
            public readonly VillagerSystem Villagers;
            readonly MechanicsSystem _mechanics;
            public readonly Entity Pile;

            public Hall(string name)
            {
                World = new World(name);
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
                Fill(HallMin, HallMax, BlockIds.Air);
                Pile = StockpileOps.Create(Em, new int3(17, Floor, 17), new int2(6, 4));
                // Verão, dez da manhã.
                Em.SetComponentData(colony, new WorldTime { Seconds = 7 * (double)WorldTime.DayLength + 10 * Hour });
            }

            public void Fill(int3 min, int3 max, ushort block)
            {
                for (int x = min.x; x <= max.x; x++)
                for (int y = min.y; y <= max.y; y++)
                for (int z = min.z; z <= max.z; z++)
                    VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), block);
                Tick();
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
            public Entity Villager(int3 feet, Profession p = Profession.Worker, uint look = 7) => ColonySetup.SpawnVillager(Em, "Teste", feet, p, look);

            public void Rest(Entity v, float food = 1f)
            {
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = food;
                n.Energy = 1f;
                n.Health = 1f;
                Em.SetComponentData(v, n);
            }

            /// <summary>No estoque, no chão e nas mãos.</summary>
            public int Loose(Item item)
            {
                int n = InStock(item);
                using var q = Em.CreateEntityQuery(typeof(GroundItem));
                using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
                foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
                using var hq = Em.CreateEntityQuery(typeof(Carrying));
                using var hands = hq.ToComponentDataArray<Carrying>(Allocator.Temp);
                foreach (Carrying c in hands) if (c.Item == item) n += c.Count;
                return n;
            }

            /// <summary>O frio que esta pessoa sente, posto à mão (sem esperar o tempo).</summary>
            public void Cold(Entity v, int level)
            {
                Warmth w = Em.HasComponent<Warmth>(v) ? Em.GetComponentData<Warmth>(v) : default;
                w.Value = 100f;
                w.Level = (sbyte)level;
                w.Felt = (sbyte)Frost.Felt(level, Frost.Protection(Em, v));
                w.Since = Now;
                if (Em.HasComponent<Warmth>(v)) Em.SetComponentData(v, w);
                else Em.AddComponentData(v, w);
            }

            public Equipment Gear(Entity v) => Em.HasComponent<Equipment>(v) ? Em.GetComponentData<Equipment>(v) : default;

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        static readonly Item[] Body = { Item.Vest, Item.FurCoat, Item.SalamanderSuit, Item.ScaleArmor, Item.ScaleVest };

        static bool Wears(in Equipment g, Item item) => item switch
        {
            Item.Vest => g.Vest, Item.FurCoat => g.Coat, Item.SalamanderSuit => g.Suit, Item.ScaleArmor => g.Scales, _ => g.ScaleVest,
        };

        static Equipment Dressed(Item item) => new Equipment
        {
            Vest = item == Item.Vest, Coat = item == Item.FurCoat, Suit = item == Item.SalamanderSuit, Scales = item == Item.ScaleArmor, ScaleVest = item == Item.ScaleVest,
        };

        static int Worn(in Equipment g)
        {
            int n = 0;
            foreach (Item i in Body) if (Wears(g, i)) n++;
            return n;
        }

        // ------------------------------------------------------------------ E1 e E2 · a roupa

        [TestCase(Item.ScaleArmor)]
        [TestCase(Item.ScaleVest)]
        [TestCase(Item.SalamanderSuit)]
        public void E1_WhoIsCold_NeverSpendsAVestWithoutWearingIt(Item on)
        {
            using var hall = new Hall("E1 " + on);
            EntityManager em = hall.Em;
            Entity v = hall.Villager(new int3(24, Floor, 24));
            em.AddComponentData(v, Dressed(on));
            hall.Stock(Item.Vest, 3);
            hall.Tick(2);
            for (int i = 0; i < 1600; i++) { hall.Rest(v); hall.Cold(v, 1); hall.Tick(); }
            Equipment gear = hall.Gear(v);
            Assert.AreEqual(3, hall.Loose(Item.Vest) + (gear.Vest ? 1 : 0), "os três coletes ainda existem");
            Assert.AreEqual(1, hall.Loose(on) + (Wears(gear, on) ? 1 : 0), "e a roupa de antes também");
            Assert.AreEqual(1, Worn(gear), "uma roupa só no corpo");
        }

        [Test]
        public void E2_OneGarmentOnTheBody_ForEveryPair_AndTheOldOneGoesBackWithItsQualityAndMaker()
        {
            using var hall = new Hall("E2");
            EntityManager em = hall.Em;
            Entity home = Settlements.Village(em);
            Entity v = hall.Villager(new int3(20, Floor, 24));
            em.AddComponentData(v, new Equipment());
            hall.Tick(2);
            var wrong = new List<string>();
            foreach (Item old in Body)
                foreach (Item next in Body)
                {
                    if (old == next) continue;
                    em.SetComponentData(v, Dressed(old));
                    em.GetBuffer<Piece>(v).Clear();
                    em.GetBuffer<Piece>(home).Clear();
                    Pieces.Add(em, v, new Piece { Item = old, Quality = CraftQuality.Epic, MakerId = 77, MakerName = "Nina", Signed = 1, Count = 1 });
                    hall.Stock(next, 1);
                    hall.Tick(1);
                    em.SetComponentData(v, new VillagerTask { Kind = TaskKind.Equip, Item = next, Count = 1 });
                    for (int i = 0; i < 400 && !Wears(hall.Gear(v), next); i++) { hall.Rest(v); hall.Tick(); }
                    Equipment gear = hall.Gear(v);
                    string pair = $"{old} e depois {next}";
                    if (!Wears(gear, next)) wrong.Add(pair + ": não vestiu a nova");
                    if (Worn(gear) != 1) wrong.Add($"{pair}: {Worn(gear)} roupas no corpo");
                    if (hall.Loose(old) != 1) wrong.Add($"{pair}: {hall.Loose(old)} da antiga de volta");
                    bool signed = false;
                    foreach (Piece p in Pieces.Of(em, home)) signed |= p.Item == old && p.Quality == CraftQuality.Epic && p.MakerId == 77;
                    if (!signed) wrong.Add(pair + ": a qualidade e o autor da antiga não voltaram");
                    // Limpa para o próximo par.
                    using (var q = em.CreateEntityQuery(typeof(GroundItem))) em.DestroyEntity(q);
                    em.SetComponentData(v, new Carrying());
                    DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(hall.Pile);
                    foreach (Item i in Body) StockpileOps.Withdraw(slots, i, 99);
                    em.SetComponentData(v, new VillagerTask());
                }
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }

        [Test]
        public void E2_TheCartographersVest_TakesTheCoatOff_AndTheCoatIsNotLost()
        {
            using var hall = new Hall("E2 cartógrafo");
            EntityManager em = hall.Em;
            Entity v = hall.Villager(new int3(24, Floor, 24), Profession.Cartographer);
            em.AddComponentData(v, new Equipment { Coat = true });
            hall.Stock(Item.Vest, 1);
            em.SetComponentData(v, new VillagerTask());
            Assert.IsTrue(RegionalDiscovery.EquipVest(em, v, out string why), why);
            Equipment gear = hall.Gear(v);
            Assert.IsTrue(gear.Vest);
            Assert.IsFalse(gear.Coat, "uma roupa só");
            Assert.AreEqual(1, hall.Loose(Item.FurCoat), "o casaco voltou");
        }

        [Test]
        public void E2_InTheCold_ThenInPeace_TheFighterChangesOnlyWhenTheDangerLasts()
        {
            using var hall = new Hall("E2 perigo");
            EntityManager em = hall.Em;
            Entity v = hall.Villager(new int3(20, Floor, 24), Profession.Guard);
            em.AddComponentData(v, new Equipment { Helmet = true, Scales = true });
            hall.Stock(Item.FurCoat, 1);
            Entity hauler = hall.Villager(new int3(24, Floor, 24), look: 9); // quem leva ao estoque a roupa tirada
            void Live(double hours, int level) { for (double end = hall.Now + hours * Hour; hall.Now < end;) { hall.Rest(v); hall.Rest(hauler); hall.Cold(v, level); hall.Tick(); } }
            Live(3, 1);
            Assert.IsTrue(hall.Gear(v).Coat, "o frio dura: o casaco");
            Assert.AreEqual(1, Worn(hall.Gear(v)));
            Live(4, 0);
            Assert.IsTrue(hall.Gear(v).Coat, "quatro horas sem frio não bastam para trocar");
            // Um dia entrando e saindo do frio a cada hora: nada de troca.
            int changes = 0;
            bool coat = true;
            for (int h = 0; h < 24; h++)
            {
                Live(1, h % 2);
                if (hall.Gear(v).Coat != coat) { coat = !coat; changes++; }
            }
            Assert.LessOrEqual(changes, 1, "não fica trocando toda hora");
            Live(16, 0);
            Assert.IsTrue(hall.Gear(v).Scales, "passado o frio, a armadura de quem luta");
            Assert.AreEqual(1, Worn(hall.Gear(v)));
            Assert.AreEqual(1, hall.Loose(Item.FurCoat));
        }

        [Test]
        public void E2_WhatIsTakenOffOnTopOfTheStock_IsStoredAgain()
        {
            using var hall = new Hall("E2 em cima do estoque");
            hall.Villager(new int3(24, Floor, 24));
            StockpileOps.Drop(hall.Em, Item.ScaleArmor, 1, new int3(18, Floor, 18)); // uma célula do próprio estoque
            for (int i = 0; i < 400 && hall.InStock(Item.ScaleArmor) == 0; i++) hall.Tick();
            Assert.AreEqual(1, hall.InStock(Item.ScaleArmor), "o que cai dentro do estoque é guardado, e volta a contar");
        }

        [Test]
        public void E2_InAnAttack_TheArmourWins_EvenInTheCold()
        {
            using var hall = new Hall("E2 ataque");
            EntityManager em = hall.Em;
            Entity v = hall.Villager(new int3(20, Floor, 24), Profession.Guard);
            em.AddComponentData(v, new Equipment { Helmet = true, Coat = true });
            hall.Stock(Item.ScaleArmor, 1);
            for (int i = 0; i < 200; i++) { hall.Rest(v); hall.Cold(v, 1); hall.Tick(); }
            Assert.IsTrue(hall.Gear(v).Coat, "no frio e em paz, o casaco");
            DefenseRules rules = Defense.Rules(em);
            rules.Alert = true;
            Defense.SetRules(em, rules);
            for (int i = 0; i < 200 && !hall.Gear(v).Scales; i++) { hall.Rest(v); hall.Cold(v, 1); hall.Tick(); }
            Assert.IsTrue(hall.Gear(v).Scales, "no alerta, a armadura, sem esperar");
            Assert.AreEqual(1, Worn(hall.Gear(v)));
        }

        // ------------------------------------------------------------------ E4 e E5 · a doença

        [Test]
        public void E5_FeverAndRot_HaveTheirOwnThought_NotTheColds()
        {
            using var hall = new Hall("E5");
            EntityManager em = hall.Em;
            Entity fever = hall.Villager(new int3(24, Floor, 24)), rot = hall.Villager(new int3(28, Floor, 24), look: 8), cold = hall.Villager(new int3(32, Floor, 24), look: 9);
            int day = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            em.AddComponentData(fever, Colds.Fever(day));
            Illness rotten = Colds.Fever(day);
            rotten.Kind = IllnessKind.Rot;
            em.AddComponentData(rot, rotten);
            em.AddComponentData(cold, Colds.Cold(hall.Now));
            hall.Tick(3);
            string Of(Entity v)
            {
                var names = new List<string>();
                foreach (Thought t in em.GetBuffer<Thought>(v)) names.Add(Thoughts.Name(t.Kind));
                return string.Join("; ", names);
            }
            StringAssert.Contains("Está resfriado", Of(cold));
            StringAssert.DoesNotContain("resfriado", Of(fever));
            StringAssert.Contains("febre", Of(fever));
            StringAssert.DoesNotContain("resfriado", Of(rot));
            StringAssert.Contains("podridão", Of(rot));
            Colds.Recover(em, rot, hall.Now);
            hall.Tick(2);
            StringAssert.DoesNotContain("podridão", Of(rot), "curado, o pensamento sai");
        }

        // ------------------------------------------------------------------ E7 · as falas

        [Test]
        public void E7_EveryThought_HasALineOfItsOwnKind_ShortAndWhole()
        {
            var wrong = new List<string>();
            foreach (ThoughtKind kind in System.Enum.GetValues(typeof(ThoughtKind)))
            {
                if (kind == ThoughtKind.None) continue;
                string said = Thoughts.Comment(kind);
                if (string.IsNullOrEmpty(Thoughts.Name(kind))) wrong.Add($"{kind}: sem nome");
                if (string.IsNullOrEmpty(said)) { wrong.Add($"{kind}: sem fala"); continue; }
                if (said.Contains("dia calmo")) wrong.Add($"{kind} ({Thoughts.Value(kind)}): {said}");
                if (!char.IsUpper(said[0]) || !".!?".Contains(said[said.Length - 1])) wrong.Add($"{kind}: frase incompleta: {said}");
                if (said.Length > 80 || said.Contains("—") || said.Contains("(a)")) wrong.Add($"{kind}: {said}");
            }
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }

        // ------------------------------------------------------------------ E10 · a lava

        [Test]
        public void E10_OreMetalAndDragonScale_SurviveTheLava_AndWhatIsMadeOfTheScaleToo()
        {
            var wrong = new List<string>();
            foreach (Item item in System.Enum.GetValues(typeof(Item)))
            {
                string id = item.ToString();
                if ((id.EndsWith("Ore") || id.EndsWith("Bar")) && !LavaFireSystem.Survives(item)) wrong.Add($"{ItemCatalog.Name(item)} queima");
            }
            if (!LavaFireSystem.Survives(Item.DragonScale)) wrong.Add("escama de dragão queima");
            foreach (RecipeDef r in Recipes.All)
                if ((r.In1 == Item.DragonScale || (r.N2 > 0 && r.In2 == Item.DragonScale)) && !LavaFireSystem.Survives(r.Out)) wrong.Add($"{r.Name} queima");
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
            Assert.IsFalse(LavaFireSystem.Survives(Item.Log), "a madeira queima");
            Assert.IsFalse(LavaFireSystem.Survives(Item.Cloth), "o tecido também");
        }

        // ------------------------------------------------------------------ E11 e E12 · o texto é só para ler

        static IEnumerable<string> Sources(string folder)
        {
            foreach (string f in Directory.GetFiles(Path.Combine(UnityEngine.Application.dataPath, "Game", folder), "*.cs", SearchOption.AllDirectories))
            {
                string p = f.Replace('\\', '/');
                if (p.Contains("/Tests/") || p.Contains("/Debug/") || p.Contains("/Editor/")) continue;
                yield return p;
            }
        }

        [Test]
        public void E12_NoRuleReadsTheTextThePlayerReads()
        {
            // Um texto mostrado (motivo, mensagem, estado, nome) comparado com uma frase escrita no código.
            var rules = new[]
            {
                new Regex(@"\.(Text|Why|Blocked|Missing|Status)\.ToString\(\)\s*(\.\s*(Contains|StartsWith|EndsWith|IndexOf)\s*\(\s*\$?""|[!=]=\s*\$?"")"),
                new Regex(@"\b(why|answer|line|reason|message|text|status|said|no)\s*\??\.\s*(Contains|StartsWith|EndsWith)\s*\(\s*\$?""[A-Za-zÀ-ú]"),
                new Regex(@"\b(why|answer|line|reason|message|status|said)\s*[!=]=\s*""[A-Za-zÀ-ú]"),
                new Regex(@"\.(Name|Status|Describe|ReasonText)\([^()]*\)\s*(\.\s*(Contains|StartsWith)\s*\(\s*""|[!=]=\s*"")"),
            };
            var found = new List<string>();
            foreach (string folder in new[] { "Voxels", "Client" })
                foreach (string file in Sources(folder))
                {
                    string[] lines = File.ReadAllLines(file);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string code = lines[i].TrimStart();
                        if (code.StartsWith("//")) continue;
                        foreach (Regex r in rules)
                            if (r.IsMatch(code)) { found.Add($"{Path.GetFileName(file)}:{i + 1}: {code}"); break; }
                    }
                }
            Assert.IsEmpty(found, "Regra presa a uma frase: use um código (enum), a frase é só para ler.\n" + string.Join("\n", found));
        }

        [Test]
        public void E11_TheMenuNamesNoTradeThatDoesNotExist()
        {
            var gone = new Regex(@"\b(oleiro|oleiros|apicultor)\b", RegexOptions.IgnoreCase);
            var found = new List<string>();
            foreach (string folder in new[] { "Voxels", "Client" })
                foreach (string file in Sources(folder))
                {
                    if (file.EndsWith("GameUI.RecipeTree.cs")) continue; // "Como fazer": consertado no ramo do acesso (ItemSources)
                    foreach (string l in File.ReadAllLines(file))
                    {
                        string code = l.TrimStart();
                        if (code.StartsWith("//")) continue;
                        foreach (Match m in Regex.Matches(code, "\"[^\"]*\""))
                        {
                            string said = Regex.Replace(m.Value, "forno de oleiro", "", RegexOptions.IgnoreCase); // o nome da peça fica
                            if (gone.IsMatch(said)) found.Add($"{Path.GetFileName(file)}: {m.Value}");
                        }
                    }
                }
            Assert.IsEmpty(found, string.Join("\n", found));
        }

        // ------------------------------------------------------------------ E13 · as reservas de poção

        [Test]
        public void E13_TheReserveList_HoldsAnyPotionNumber_AndGoesThroughTheSave()
        {
            using var hall = new Hall("E13");
            EntityManager em = hall.Em;
            // Números além dos de hoje: o que uma poção nova vai usar.
            for (int p = 0; p < 40; p++) Alchemy.SetReserve(em, (Potion)p, p + 1);
            for (int p = 0; p < 40; p++) Assert.AreEqual(p + 1, Alchemy.Reserve(em, (Potion)p), $"a poção de número {p}");
            Assert.AreEqual(PotionRule.Healer, Alchemy.Rule(em, Potion.Healing), "a regra de cada uma continua a padrão");
            Alchemy.SetRule(em, Potion.Antidote, PotionRule.EnterBlight);
            Assert.AreEqual(PotionRule.EnterBlight, Alchemy.Rule(em, Potion.Antidote));
            Assert.AreEqual(11, Alchemy.Reserve(em, Potion.Antidote), "e a reserva não muda com ela");
        }

        // ------------------------------------------------------------------ E14 · o peixe cru

        [Test]
        public void E14_RawFishIsEaten_ButOnlyWithNothingElse()
        {
            using var hall = new Hall("E14");
            EntityManager em = hall.Em;
            Entity v = hall.Villager(new int3(24, Floor, 24));
            hall.Stock(Item.Fish, 2);
            hall.Stock(Item.Meat, 1);
            hall.Stock(Item.Turnip, 6);
            hall.Tick(2);
            void Eat(System.Func<bool> until) { for (int i = 0; i < 4000 && !until(); i++) { hall.Rest(v, 0.1f); hall.Tick(); } }
            Eat(() => hall.InStock(Item.Turnip) == 0);
            Assert.AreEqual(0, hall.InStock(Item.Turnip), "o nabo primeiro, mesmo repetido");
            Assert.AreEqual(2, hall.Loose(Item.Fish), "com outra comida, ninguém come peixe cru");
            Assert.AreEqual(1, hall.Loose(Item.Meat), "nem carne crua");
            Eat(() => hall.Loose(Item.Fish) == 0);
            Assert.AreEqual(0, hall.Loose(Item.Fish), "sem mais nada, come o peixe");
        }

        // ------------------------------------------------------------------ F8 e A1 · a obra sem acesso

        [Test]
        public void F8_ASiteNobodyCanReach_KeepsTheMaterialInTheStock_SaysWhy_AndIsBuiltWhenTheGroundChanges()
        {
            using var hall = new Hall("F8");
            EntityManager em = hall.Em;
            // Um fosso fundo corta o salão de lado a lado: do outro lado não se chega.
            int3 a = new int3(32, Floor - 8, 16), b = new int3(37, Floor - 1, 31);
            hall.Fill(a, b, BlockIds.Air);
            var people = new List<Entity>();
            for (int i = 0; i < 5; i++) people.Add(hall.Villager(new int3(20 + i, Floor, 26), look: (uint)(20 + i)));
            hall.Stock(Item.Log, 20);
            hall.Tick(40); // as ilhas de chão ficam marcadas
            var plan = new NativeList<PlannedVoxel>(Allocator.Temp);
            for (int x = 42; x < 45; x++) plan.Add(new PlannedVoxel { Voxel = new int3(x, Floor, 24), Block = BlockIds.Planks });
            Assert.IsTrue(ConstructionApi.Submit(em, plan, out Entity site, builders: 0).Ok);
            plan.Dispose();
            void Live(int ticks) { for (int i = 0; i < ticks; i++) { foreach (Entity v in people) hall.Rest(v); hall.Tick(); } }
            Live(200); // a primeira tentativa de todos
            int trips = 0, searches = Nav.Searches;
            for (int i = 0; i < 800; i++)
            {
                foreach (Entity v in people) hall.Rest(v);
                hall.Tick();
                foreach (Entity v in people)
                {
                    VillagerTask t = em.GetComponentData<VillagerTask>(v);
                    if (t.Kind is TaskKind.Build or TaskKind.Scaffold && t.Entity == site) trips++;
                }
                ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                if (i % 100 == 50) Assert.AreEqual(BlockReason.Unreachable, s.Reason, "o motivo fica na ficha");
            }
            Assert.AreEqual(0, trips, "ninguém busca material para uma obra a que não se chega");
            Assert.AreEqual(20, hall.InStock(Item.Log), "as toras ficam no estoque, nenhuma no chão nem na mão");
            UnityEngine.Debug.Log($"[Medida] buscas de caminho em 200 s com 5 pessoas e a obra sem acesso: {Nav.Searches - searches}");
            // O fosso é tapado: a obra anda.
            hall.Fill(a, b, BlockIds.Stone);
            for (int i = 0; i < 4000 && em.Exists(site) && em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete; i++) Live(1);
            Assert.IsTrue(!em.Exists(site) || em.GetComponentData<ConstructionSite>(site).Status == SiteStatus.Complete, "com o chão refeito, a obra termina");
        }
    }
}
