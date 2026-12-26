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
    /// O que um grupo busca na pilha antes de partir quando algo dá errado (lacunas M-003 a M-005):
    /// falta o item, não há caminho, alguém não pode ir, a comida acaba e se troca por outra, a dose de
    /// cura, e de qual estoque sai. Em todos, a conta total de cada item é a mesma antes e depois.
    /// </summary>
    public partial class TravelTests
    {
        /// <summary>Tudo o que há de um item: nas pilhas, no chão, nas mãos, nos farnéis, nas poções levadas e nas tendas.</summary>
        static int Everywhere(EntityManager em, Item item)
        {
            int n = 0;
            using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in all) n += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p), item);
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
            using (var q = em.CreateEntityQuery(typeof(Carrying)))
            using (var all = q.ToComponentDataArray<Carrying>(Allocator.Temp))
                foreach (Carrying c in all) if (c.Item == item) n += c.Count;
            using (var q = em.CreateEntityQuery(typeof(Lunch)))
            using (var all = q.ToComponentDataArray<Lunch>(Allocator.Temp))
                foreach (Lunch l in all) if (l.Food == item) n += l.Count;
            using (var q = em.CreateEntityQuery(typeof(CarriedPotion)))
            using (var all = q.ToComponentDataArray<CarriedPotion>(Allocator.Temp))
                foreach (CarriedPotion c in all) if (Alchemy.ItemOf(c.Kind) == item) n += c.Count;
            using (var q = em.CreateEntityQuery(typeof(TravelTent)))
            using (var all = q.ToComponentDataArray<TravelTent>(Allocator.Temp))
                foreach (TravelTent t in all) n += item == Item.Tent ? 1 : item == Item.Log ? t.Logs : 0;
            return n;
        }

        static int InPiles(EntityManager em, Item item, Entity place)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in Settlements.PilesOf(em, all, place)) n += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p), item);
            return n;
        }

        /// <summary>Tira um item de todas as pilhas (o estoque acabou, ou é outro neste teste).</summary>
        static void Clear(EntityManager em, Item item)
        {
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in all) StockpileOps.Withdraw(em.GetBuffer<StockpileSlot>(p), item, 9999);
        }

        static bool LogSays(EntityManager em, string part)
        {
            foreach (ColonyMessage m in em.GetBuffer<ColonyMessage>(Colony.Ensure(em)))
                if (m.Text.ToString().Contains(part)) return true;
            return false;
        }

        const double GameHour = WorldTime.DayLength / 24.0;

        /// <summary>A vila sem comida, poção, tenda nem toras, e uma pilha nova perto do estandarte.</summary>
        Entity BareVillage()
        {
            _w.Village();
            foreach (Item f in ItemCatalog.Foods) Clear(Em, f);
            foreach (Item i in new[] { Item.HealingPotion, Item.Tent, Item.Log }) Clear(Em, i);
            Entity pile = StockpileOps.Create(Em, _w.Banner + new int3(1, 0, -14), new int2(3, 2));
            _w.Tick(2);
            return pile;
        }

        void Put(Entity pile, Item item, int count) => StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), item, count);

        Entity Someone(int back, Profession job, uint look)
        {
            VoxelReader reader = VoxelReader.Create(Em);
            Assert.IsTrue(Nav.TryStandNear(ref reader, _w.Banner.xz + new int2(-2, back), _w.Banner.y, 6, out int3 at));
            return _w.Villager(at, job, look);
        }

        /// <summary>Um cartógrafo e um acompanhante mais longe da pilha.</summary>
        List<Entity> CartographerAndOne()
        {
            Entity c = Someone(-10, Profession.Cartographer, 21), w = Someone(2, Profession.Worker, 22);
            Journeys.SetCompanion(Em, w, true);
            return new List<Entity> { c, w };
        }

        void Frames(List<Entity> people, int frames, System.Func<bool> until = null)
        {
            for (int i = 0; i < frames && (until == null || !until()); i++)
            {
                foreach (Entity v in people) if (Em.Exists(v)) _w.Rested(v);
                _w.Tick();
            }
        }

        Entity GroupOf(Entity v) => Em.HasComponent<OnJourney>(v) ? Em.GetComponentData<OnJourney>(v).Group : Entity.Null;

        Entity Depart(List<Entity> people, bool expected = true)
        {
            bool sent = Journeys.Send(Em, people[0], new int2(0, -1), _w.FarFeet, out string why);
            Assert.AreEqual(expected, sent, why);
            return GroupOf(people[0]);
        }

        /// <summary>O grupo desistiu: ninguém preso, nada reservado, nada no bolso, e nenhum item a mais nem a menos.</summary>
        void AssertGaveUp(List<Entity> people, Entity group, Dictionary<Item, int> before, Entity place)
        {
            Assert.IsFalse(Em.Exists(group), "o grupo se desfez");
            _w.Tick(3);
            foreach (Entity v in people)
            {
                Assert.IsFalse(Em.HasComponent<OnJourney>(v), "ninguém preso na viagem");
                Assert.AreNotEqual(TaskKind.PackForJourney, Em.GetComponentData<VillagerTask>(v).Kind, "nem na busca");
                Assert.AreEqual(0, Em.GetComponentData<Lunch>(v).Count, "as provisões não ficam no bolso");
            }
            foreach (var pair in before)
            {
                Assert.AreEqual(0, TravelPacks.Pending(Em, pair.Key, place), $"{pair.Key}: nada reservado");
                Assert.AreEqual(pair.Value, Everywhere(Em, pair.Key), $"{pair.Key}: a conta total");
            }
            using var q = Em.CreateEntityQuery(typeof(ExpeditionParty));
            Assert.IsTrue(q.IsEmpty, "e a expedição acabou");
        }

        Dictionary<Item, int> Totals(params Item[] items)
        {
            var d = new Dictionary<Item, int>();
            foreach (Item i in items) d[i] = Everywhere(Em, i);
            return d;
        }

        /// <summary>
        /// O resto da comida some do estoque com um já servido: o outro espera, e depois de duas horas de
        /// jogo o grupo desiste. O pão que o primeiro tinha no farnel volta ao chão ou ao estoque.
        /// </summary>
        [Test]
        public void MissingProvisions_TheGroupGivesUpAfterTwoHours_AndWhatWasFetchedComesBack()
        {
            Entity pile = BareVillage();
            Put(pile, Item.Bread, 2);
            // Há carne, toda reservada por outro grupo: não serve para trocar (e ninguém sai para colher frutas).
            Put(pile, Item.Meat, 5);
            Entity other = Em.CreateEntity();
            TravelPacks.Add(Em, other, Entity.Null, Settlements.Village(Em), Item.Meat, 5, PackInto.Lunch);
            _w.Tick(2);
            List<Entity> people = CartographerAndOne();
            Entity group = Depart(people);
            Assert.AreEqual(2, TravelPacks.Pending(Em, Item.Bread), "um pão para cada um");
            int Served() { int n = 0; foreach (Entity v in people) n += Em.GetComponentData<Lunch>(v).Count; return n; }
            Frames(people, 600, () => Served() > 0);
            Assert.AreEqual(1, Served(), "o primeiro tem o pão dele");
            Assert.AreEqual(1, StockpileOps.Withdraw(Em.GetBuffer<StockpileSlot>(pile), Item.Bread, 9), "o outro pão some do estoque (alguém comeu)");
            Dictionary<Item, int> before = Totals(Item.Bread);
            Assert.AreEqual(1, before[Item.Bread]);

            double start = _w.Now;
            Frames(people, 2000, () => _w.Now - start > 1.5 * GameHour);
            Assert.IsTrue(Em.Exists(group), "uma hora e meia depois, ainda espera");
            Assert.AreEqual(1, TravelPacks.Pending(Em, Item.Bread), "com o que falta reservado");
            Frames(people, 2000, () => !Em.Exists(group) || _w.Now - start > 3 * GameHour);
            AssertGaveUp(people, group, before, Settlements.Village(Em));
            Assert.AreEqual(5, StockpileOps.Count(Em.GetBuffer<StockpileSlot>(pile), Item.Meat), "a carne do outro grupo ninguém tocou");
            Assert.IsTrue(LogSays(Em, "não partiu: falta"), "com o motivo no diário");
        }

        /// <summary>A pilha cercada: ninguém chega a ela. O grupo espera duas horas e desiste; a comida continua lá.</summary>
        [Test]
        public void APileWithNoWayToIt_TheGroupGivesUp_AndTheFoodStaysThere()
        {
            Entity pile = BareVillage();
            Put(pile, Item.Bread, 2);
            int3 min = _w.Banner + new int3(1, 0, -14);
            for (int x = -1; x <= 3; x++)
            for (int z = -1; z <= 2; z++)
            {
                if (x >= 0 && x < 3 && z >= 0 && z < 2) continue;
                for (int y = 0; y < 5; y++) VoxelWorldBootstrap.RequestEdit(Em, min + new int3(x, y, z), BlockIds.Stone);
            }
            _w.Tick(4);
            List<Entity> people = CartographerAndOne();
            Entity group = Depart(people);
            Dictionary<Item, int> before = Totals(Item.Bread);
            double start = _w.Now;
            Frames(people, 2400, () => !Em.Exists(group) || _w.Now - start > 4 * GameHour);
            Assert.GreaterOrEqual(_w.Now - start, 1.9 * GameHour, "não desistiu antes da hora");
            AssertGaveUp(people, group, before, Settlements.Village(Em));
            Assert.AreEqual(2, StockpileOps.Count(Em.GetBuffer<StockpileSlot>(pile), Item.Bread), "a comida ficou na pilha");
            Assert.IsTrue(LogSays(Em, "sem caminho até o estoque"), "com o motivo no diário");
        }

        /// <summary>
        /// O pão reservado acaba no meio da busca: ele leva carne no lugar, a parte inteira, e o pão que já
        /// tinha pegado volta ao chão ou ao estoque. Nenhum pão vira carne.
        /// </summary>
        [Test]
        public void WhenTheFoodRunsOut_AnotherIsTakenForTheWholeShare_AndNeitherChangesIntoTheOther()
        {
            Entity pile = BareVillage();
            Put(pile, Item.Bread, 6);
            Put(pile, Item.Meat, 4);
            _w.Tick(2);
            var people = new List<Entity> { Someone(-6, Profession.Cartographer, 23) };
            Entity group = Depart(people);
            // Uma parte de três dias, com um pão só na pilha.
            Assert.IsTrue(TravelPacks.Next(Em, group, people[0], out int index, out TravelPack pack));
            Assert.AreEqual(Item.Bread, pack.Item, "a comida mais farta");
            pack.Count = 3;
            TravelPacks.Set(Em, group, index, pack);
            StockpileOps.Withdraw(Em.GetBuffer<StockpileSlot>(pile), Item.Bread, 5);
            Dictionary<Item, int> before = Totals(Item.Bread, Item.Meat);
            Assert.AreEqual(1, before[Item.Bread]);
            Assert.AreEqual(4, before[Item.Meat]);
            bool bread = false;
            Frames(people, 1200, () =>
            {
                Lunch l = Em.GetComponentData<Lunch>(people[0]);
                bread |= l.Food == Item.Bread && l.Count == 1;
                Assert.AreEqual(1, Everywhere(Em, Item.Bread), "o pão, a cada quadro");
                Assert.AreEqual(4, Everywhere(Em, Item.Meat), "a carne, a cada quadro");
                return !TravelPacks.Packing(Em, group, people[0]);
            });
            Assert.IsTrue(bread, "pegou primeiro o pão que havia");
            Lunch lunch = Em.GetComponentData<Lunch>(people[0]);
            Assert.AreEqual(Item.Meat, lunch.Food, "e trocou pela carne");
            Assert.AreEqual(3, lunch.Count, "a parte inteira");
            foreach (var pair in before) Assert.AreEqual(pair.Value, Everywhere(Em, pair.Key), $"{pair.Key}: a conta total");
        }

        /// <summary>
        /// H4-2: a dose de cura também se busca na pilha, só acima da reserva da vila; salva no meio da busca
        /// e carregada, nenhuma some nem dobra.
        /// </summary>
        [Test]
        public void TheHealingDose_IsFetchedFromThePile_LeavingTheReserve_AlsoAcrossASave()
        {
            Entity pile = BareVillage();
            Put(pile, Item.Bread, 6);
            Put(pile, Item.HealingPotion, 2);
            Alchemy.SetReserve(Em, Potion.Healing, 1);
            _w.Tick(2);
            List<Entity> people = CartographerAndOne();
            Entity group = Depart(people);
            Assert.AreEqual(2, StockpileOps.Count(Em.GetBuffer<StockpileSlot>(pile), Item.HealingPotion), "nada sai do estoque na partida");
            Assert.AreEqual(1, TravelPacks.Pending(Em, Item.HealingPotion), "uma acima da reserva");
            foreach (Entity v in people) Assert.IsFalse(Em.HasComponent<CarriedPotion>(v));
            Frames(people, 6);
            Assert.AreEqual(2, Everywhere(Em, Item.HealingPotion));
            var ids = new List<int>();
            foreach (Entity v in people) ids.Add(Em.GetComponentData<Villager>(v).Id);
            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));

            TearDown();
            SetUp();
            GameSave.RestoreColony(Em, dto);
            Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            StreamAnchors.SetCamera(Em, _w.Column(_w.Banner.xz), 4);
            var again = new List<Entity>();
            foreach (int id in ids) again.Add(ColonyLog.Find(Em, id));
            Assert.AreEqual(2, Everywhere(Em, Item.HealingPotion), "o save não perde nem dobra dose");
            Entity g = GroupOf(again[0]);
            Frames(again, 1600, () => !TravelPacks.Packing(Em, g, again[0]) && !TravelPacks.Packing(Em, g, again[1]));
            int carried = 0;
            foreach (Entity v in again) carried += Em.HasComponent<CarriedPotion>(v) ? Em.GetComponentData<CarriedPotion>(v).Count : 0;
            Assert.AreEqual(1, carried, "um deles leva a dose");
            Assert.AreEqual(1, InPiles(Em, Item.HealingPotion, Settlements.Village(Em)), "e a reserva ficou na pilha");
            Assert.AreEqual(2, Everywhere(Em, Item.HealingPotion));
        }

        public enum Hindrance { Fever, Captive, KnockedOut }

        /// <summary>
        /// Alguém do grupo impedido (de cama com febre, com os orcs, caído) por mais de duas horas de jogo: o
        /// grupo desiste e diz por quê, as reservas são soltas e o que já foi buscado volta.
        /// </summary>
        [Test]
        public void AMemberWhoCannotGo_ForTwoHours_TheGroupGivesUp_AndSaysWhy([Values] Hindrance what)
        {
            Entity pile = BareVillage();
            Put(pile, Item.Bread, 2);
            Put(pile, Item.Tent, 1);
            Put(pile, Item.Log, 2);
            _w.Tick(2);
            // Caído, alguém de pé o carregaria: aí ele parte sozinho.
            List<Entity> people = what == Hindrance.KnockedOut ? new List<Entity> { Someone(-2, Profession.Cartographer, 24) } : CartographerAndOne();
            Entity group = Depart(people);
            Dictionary<Item, int> before = Totals(Item.Bread, Item.Tent, Item.Log);
            Entity held = people[people.Count - 1];
            if (what == Hindrance.Fever) Em.AddComponentData(held, Colds.Fever(Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Day));
            else if (what == Hindrance.Captive) Em.AddComponentData(held, new Captive { KillAt = double.MaxValue, AtCamp = true, Warned = true });
            else Em.AddComponentData(held, new KnockedOut { DiesAt = double.MaxValue });
            double start = _w.Now;
            Frames(people, 2400, () => !Em.Exists(group) || _w.Now - start > 1.5 * GameHour);
            Assert.IsTrue(Em.Exists(group), "uma hora e meia depois, ainda espera");
            if (what != Hindrance.KnockedOut) Assert.AreEqual(1, TravelPacks.Pending(Em, Item.Bread), "o pão dele ainda reservado");
            Frames(people, 2400, () => !Em.Exists(group) || _w.Now - start > 3 * GameHour);
            Assert.GreaterOrEqual(_w.Now - start, 1.9 * GameHour);
            AssertGaveUp(people, group, before, Settlements.Village(Em));
            Assert.IsTrue(LogSays(Em, what switch
            {
                Hindrance.Fever => "está de cama, com febre",
                Hindrance.Captive => "está com os orcs",
                _ => "está caído",
            }), "com o motivo no diário");
        }

        /// <summary>Dormir não é estar impedido: quem dorme a noite acorda, busca o que falta e o grupo parte.</summary>
        [Test]
        public void SleepingTheNight_IsNotBeingHeld_TheGroupWaitsAndGoes()
        {
            Entity pile = BareVillage();
            Put(pile, Item.Bread, 3);
            _w.SetNow(22 * GameHour);
            _w.Tick(2);
            var people = new List<Entity> { Someone(-2, Profession.Cartographer, 25) };
            VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(people[0]);
            n.Energy = 0.05f;
            Em.SetComponentData(people[0], n);
            for (int i = 0; i < 200 && Em.GetComponentData<VillagerTask>(people[0]).Kind != TaskKind.Sleep; i++) _w.Tick();
            Assert.AreEqual(TaskKind.Sleep, Em.GetComponentData<VillagerTask>(people[0]).Kind);
            Entity group = Depart(people);
            double start = _w.Now, slept = 0;
            for (int i = 0; i < 6000 && Em.Exists(group) && !Em.HasComponent<Travelling>(people[0]); i++)
            {
                n = Em.GetComponentData<VillagerNeeds>(people[0]);
                n.Food = 1f;
                Em.SetComponentData(people[0], n);
                _w.Tick();
                if (Em.GetComponentData<VillagerTask>(people[0]).Kind == TaskKind.Sleep) slept = _w.Now - start;
            }
            Assert.Greater(slept, 2 * GameHour, "dormiu mais que o prazo de quem está impedido");
            Assert.IsTrue(Em.HasComponent<Travelling>(people[0]), "e mesmo assim partiu");
            Assert.AreEqual(3, Everywhere(Em, Item.Bread));
        }

        /// <summary>
        /// A conta é a do assentamento de onde partem (posto ou cidade): com a comida e a tenda só na vila, a
        /// expedição que sai de lá não parte e diz o que falta; com elas só em casa, parte com as de casa, e a
        /// troca de comida também é com a de casa. O estoque da vila não muda.
        /// </summary>
        [Test]
        public void AnExpeditionFromAPost_CountsAndTakesOnlyThePostsStock([Values(false, true)] bool city)
        {
            Entity villagePile = BareVillage();
            Put(villagePile, Item.Bread, 10);
            Put(villagePile, Item.Tent, 1);
            Put(villagePile, Item.Log, 4);
            Entity post = Settlements.Found(Em, _w.FarFeet);
            Assert.AreNotEqual(Entity.Null, post);
            if (city) Settlements.SetCity(Em, post, true);
            _w.Tick(160);
            Entity village = Settlements.Village(Em);
            var far = new int3(_w.Banner.x, _w.Banner.y, _w.Far.y);
            Entity c = _w.Villager(far + new int3(0, 0, 4), Profession.Cartographer, 26);
            Settlements.SetHome(Em, c, post);
            var people = new List<Entity> { c };
            Assert.AreEqual(post, TravelPacks.PlaceOf(Em, c));
            Assert.IsFalse(Journeys.Send(Em, c, new int2(0, 1), _w.Along(120), out string why), "a comida da vila não conta aqui");
            StringAssert.Contains("faltam", why);
            Assert.IsFalse(Em.HasComponent<OnJourney>(c));

            Entity pile = StockpileOps.Create(Em, far + new int3(-3, 0, 2), new int2(3, 2));
            Put(pile, Item.Bread, 1);
            Put(pile, Item.Tent, 1);
            Put(pile, Item.Log, 2);
            Clear(Em, Item.Meat);
            _w.Tick(2);
            Dictionary<Item, int> before = Totals(Item.Bread, Item.Tent, Item.Log, Item.Meat);
            Assert.IsTrue(Journeys.Send(Em, c, new int2(0, 1), _w.Along(120), out why), why);
            Entity group = GroupOf(c);
            Assert.AreEqual(1, TravelPacks.Pending(Em, Item.Bread, post), "reservado em casa");
            Assert.AreEqual(0, TravelPacks.Pending(Em, Item.Bread, village), "e não na vila");
            Assert.AreEqual(10, TravelPacks.Free(Em, Item.Bread, village));
            // O pão de casa acaba e há carne ali: a troca é com a de casa, não com o pão farto da vila.
            Assert.AreEqual(1, StockpileOps.Withdraw(Em.GetBuffer<StockpileSlot>(pile), Item.Bread, 1));
            Put(pile, Item.Meat, 2);
            before[Item.Bread]--;
            before[Item.Meat] += 2;
            Frames(people, 1600, () => !TravelPacks.Packing(Em, group, c));
            Assert.IsFalse(TravelPacks.Packing(Em, group, c), "buscou tudo");
            Assert.IsTrue(Em.Exists(group));
            Assert.AreEqual(Item.Meat, Em.GetComponentData<Lunch>(c).Food);
            Assert.IsTrue(Em.HasComponent<TravelTent>(group), "e a tenda de casa");
            Assert.AreEqual(0, InPiles(Em, Item.Tent, post));
            Assert.AreEqual(10, InPiles(Em, Item.Bread, village), "o estoque da vila não muda");
            Assert.AreEqual(1, InPiles(Em, Item.Tent, village));
            Assert.AreEqual(4, InPiles(Em, Item.Log, village));
            foreach (var pair in before) Assert.AreEqual(pair.Value, Everywhere(Em, pair.Key), $"{pair.Key}: a conta total");
        }

        /// <summary>
        /// As toras da escada também: num posto ou numa cidade, as da vila não contam (o grupo não parte e diz
        /// quantas faltam) e as de casa bastam. No meio da busca, um save guarda de que estoque elas saem.
        /// </summary>
        [Test]
        public void TheLadderLogs_ComeFromThePlaceTheyLeave([Values(false, true)] bool city)
        {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aconchego-travel-pack-post-" + city);
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            int id;
            var centre = new int3(24, Hall.Floor, 24);
            try
            {
                using (var hall = new Hall("TravelTests.PackPost"))
                {
                    EntityManager em = hall.Em;
                    Entity post = Settlements.Found(em, centre);
                    if (city) Settlements.SetCity(em, post, true);
                    Entity villagePile = StockpileOps.Create(em, new int3(400, Hall.Floor, 400), new int2(2, 2));
                    StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(villagePile), Item.Log, 9);
                    Entity v = hall.Villager(Below, 47);
                    Settlements.SetHome(em, v, post);
                    id = em.GetComponentData<Villager>(v).Id;
                    hall.Tick(2);
                    Assert.AreEqual(9, TravelPacks.Free(em, Item.Log, Settlements.Village(em)));
                    Assert.IsFalse(Travel.Send(em, new List<Entity> { v }, Above, TravelFaction.Village, "a borda", TravelErrand.Home, out _, out string why), "as toras da vila não servem");
                    Assert.AreEqual("faltam 2 toras para a escada", why);
                    Assert.IsFalse(em.HasComponent<OnJourney>(v));
                    StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(hall.Pile), Item.Log, 2);
                    hall.Tick(2);
                    Assert.IsTrue(Travel.Send(em, new List<Entity> { v }, Above, TravelFaction.Village, "a borda", TravelErrand.Home, out Entity group, out why), why);
                    Assert.AreEqual(2, TravelPacks.Pending(em, Item.Log, post));
                    Assert.AreEqual(9, TravelPacks.Free(em, Item.Log, Settlements.Village(em)), "nada reservado na vila");
                    GameSave.Save(em, folder);
                }
                using var loaded = new Hall("TravelTests.PackPostLoad", create: false);
                GameSave.ColonyDto dto = GameSave.BeginLoad(loaded.Em, folder);
                loaded.Load();
                GameSave.RestoreColony(loaded.Em, dto);
                loaded.Clock();
                Entity home = Settlements.Of(loaded.Em, (float3)centre), town = Settlements.Village(loaded.Em);
                Assert.AreNotEqual(town, home);
                Entity again = ColonyLog.Find(loaded.Em, id);
                Entity g = loaded.Em.GetComponentData<OnJourney>(again).Group;
                Assert.AreEqual(2, TravelPacks.Pending(loaded.Em, Item.Log, home), "o save guardou de onde saem");
                Assert.IsTrue(loaded.Fetched(again, g), "buscou");
                Assert.AreEqual(2, loaded.Carried(again));
                Assert.AreEqual(0, InPiles(loaded.Em, Item.Log, home), "as de casa");
                Assert.AreEqual(9, InPiles(loaded.Em, Item.Log, town), "as da vila não mudam");
                Assert.AreEqual(11, Everywhere(loaded.Em, Item.Log));
            }
            finally
            {
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            }
        }

        /// <summary>Longe de casa (a volta de um acampamento, por exemplo) não há pilha onde buscar: a tenda da vila
        /// não é reservada e o grupo parte sem esperar por ela.</summary>
        [Test]
        public void AGroupLeavingFarFromHome_DoesNotWaitForTheVillagesTent()
        {
            Entity pile = BareVillage();
            Put(pile, Item.Tent, 1);
            _w.Tick(2);
            Entity v = _w.Villager(_w.Along(200), Profession.Worker, 27);
            Assert.AreEqual(Entity.Null, TravelPacks.PlaceOf(Em, v));
            Assert.IsTrue(Travel.Send(Em, new List<Entity> { v }, _w.Banner, TravelFaction.Village, "a vila", TravelErrand.Home, out Entity group, out string why), why);
            Assert.IsFalse(TravelPacks.Packing(Em, group, v));
            Assert.AreEqual(1, TravelPacks.Free(Em, Item.Tent));
            Frames(new List<Entity> { v }, 40, () => Em.HasComponent<Travelling>(v));
            Assert.IsTrue(Em.HasComponent<Travelling>(v), "na estrada logo");
        }
    }
}
