using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// EXTRA-4: a pintura do mapa, os marcadores e o chamar de volta. Um teste por critério de aceite que não
    /// é de tela (os números nos comentários são os da spec); os de tela estão em MapScreenTests.
    /// </summary>
    public class MapTests
    {
        TravelWorld _w;
        CartSystem _carts;
        MapSightSystem _sight;
        MapPaintSystem _paint;
        SubchunkRenderSystem _render;
        OutpostSystem _posts;
        DiplomacySystem _diplomacy;
        EntityManager Em => _w.Em;
        Entity Home => Colony.Ensure(Em);

        [SetUp]
        public void SetUp()
        {
            _w = new TravelWorld("MapTests");
            _carts = _w.World.CreateSystemManaged<CartSystem>();
            _sight = _w.World.CreateSystemManaged<MapSightSystem>();
            _paint = _w.World.CreateSystemManaged<MapPaintSystem>();
            _paint.LookAtOnce = true;
            _render = null;
            _posts = null;
            _diplomacy = null;
        }

        [TearDown]
        public void TearDown() => _w?.Dispose();

        void Tick(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                _w.Tick();
                _carts.Update();
                _posts?.Update();
                _diplomacy?.Update();
                _sight.Update();
                _render?.Update();
                _paint.Update();
            }
        }

        void Until(System.Func<bool> done, int most, string what, params Entity[] rested)
        {
            for (int i = 0; i < most && !done(); i++)
            {
                foreach (Entity v in rested) if (Em.Exists(v)) _w.Rested(v);
                Tick();
            }
            Assert.IsTrue(done(), what);
        }

        TravelGroup T(Entity g) => Em.GetComponentData<TravelGroup>(g);
        int2 ColumnOf(int3 cell) => _w.Column(cell.xz);

        List<MapPin> Pins(MapLayers layers = MapLayers.All)
        {
            var pins = new List<MapPin>();
            MapPins.Collect(Em, layers, pins);
            return pins;
        }

        MapPin? PinOf(Entity target)
        {
            foreach (MapPin p in Pins()) if (p.Target == target) return p;
            return null;
        }

        int3 NaturalAlong(float min, float max)
        {
            for (float d = min; d <= max; d += 1f)
            {
                int3 c = _w.Along(d);
                if (math.abs(TerrainGenerator.SurfaceHeight(c.x, c.z, _w.Context) - (c.y - 1)) <= 2) return c;
            }
            Assert.Fail("no natural ground on the road");
            return default;
        }

        Entity Town(int3 at, float relation = 0.2f)
        {
            Entity town = Em.CreateEntity(typeof(Town), typeof(OutpostRoad), typeof(TownResident), typeof(Piece));
            Em.SetComponentData(town, new Town { Name = "Vau Claro", Known = true, Location = at.xz, NextTrader = 1e9, NextDay = 1e9, Relation = relation,
                RequestItem = Item.Bread, RequestCount = 4, RequestUntil = 1e9, RequestReward = 20, VillageLots = -1 });
            return town;
        }

        Entity Pile(Item item, int count)
        {
            Entity pile = StockpileOps.Create(Em, _w.Banner + new int3(-3, 0, 2), new int2(3, 3));
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), item, count);
            return pile;
        }

        /// <summary>Todo o pão que não está numa carroça: pilhas, chão e mãos.</summary>
        int Bread(out string where)
        {
            int piles = 0, ground = 0, hands = 0;
            using (var q = Em.CreateEntityQuery(typeof(StockpileSlot)))
            using (var all = q.ToEntityArray(Allocator.Temp)) foreach (Entity e in all) piles += StockpileOps.Count(Em.GetBuffer<StockpileSlot>(e), Item.Bread);
            using (var q = Em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp)) foreach (GroundItem i in all) if (i.Item == Item.Bread) ground += i.Count;
            using (var q = Em.CreateEntityQuery(typeof(Carrying)))
            using (var all = q.ToComponentDataArray<Carrying>(Allocator.Temp)) foreach (Carrying h in all) if (h.Item == Item.Bread) hands += h.Count;
            where = $"pilhas {piles}, chão {ground}, mãos {hands}";
            return piles + ground + hands;
        }

        bool Logged(string text)
        {
            foreach (ColonyMessage m in Em.GetBuffer<ColonyMessage>(Home)) if (m.Text.ToString().Contains(text)) return true;
            return false;
        }

        static GameSave.ColonyDto Through(EntityManager em) => JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(em)));

        // ------------------------------------------------------------------ a pintura

        /// <summary>Aceite 2 (e 8 de H3-5): a coluna nunca desenhada nem pisada não aparece; depois de a câmera
        /// passar, aparece, com a cor do bloco de cima. E a que alguém pisou viajando também.</summary>
        [Test]
        public void AColumnNobodySaw_StaysCovered_UntilTheCameraOrSomeoneGoesThere()
        {
            _render = _w.World.CreateSystemManaged<SubchunkRenderSystem>();
            _render.MaxMeshesPerUpdate = 256;
            _w.Village(view: 2);
            int3 near = _w.Banner, far = _w.Along(150);
            Until(() => _paint.Painted(ColumnOf(near)) && _paint.Waiting == 0, 600, "round the banner, painted");
            Assert.IsFalse(_paint.Painted(ColumnOf(far)), "never drawn: covered");
            Assert.AreEqual(0, _paint.At(far.xz));
            VoxelReader reader = VoxelReader.Create(Em);
            int2 xz = near.xz / MapRules.PaintCell * MapRules.PaintCell + MapRules.PaintCell / 2;
            ushort seen = _paint.At(xz);
            // A altura é guardada de dois em dois blocos: o de cima está nela ou um acima.
            int top = MapPaintSystem.HeightOf(seen);
            ushort TopBlock()
            {
                for (int y = top + 1; y >= top; y--)
                {
                    var at = new int3(xz.x, y, xz.y);
                    if (reader.Water(at) > 0) return BlockIds.Water;
                    if (reader.Block(at) != BlockIds.Air) return reader.Block(at);
                }
                return BlockIds.Air;
            }
            Assert.AreEqual(TopBlock(), MapPaintSystem.BlockOf(seen), "the top block there");

            StreamAnchors.SetCamera(Em, ColumnOf(far), 2);
            Until(() => _paint.Painted(ColumnOf(far)), 600, "the camera went there: painted");

            // Uma obra à vista muda a pintura; a pintura não refaz nada sem motivo.
            // Quieto: o que a câmera pediu acabou de carregar e de desenhar (a pintura vem atrás).
            int version = _paint.Version, quiet = 0;
            Until(() => { quiet = _paint.Version == version && _paint.Waiting == 0 ? quiet + 1 : 0; version = _paint.Version; return quiet > 40; }, 2000, "all loaded, the queue ends");
            Tick(20);
            Assert.AreEqual(version, _paint.Version, "nothing changed: nothing painted");
            int2 cell = far.xz / MapRules.PaintCell * MapRules.PaintCell + MapRules.PaintCell / 2;
            VoxelWorldBootstrap.RequestEdit(Em, new int3(cell.x, far.y, cell.y), BlockIds.Planks);
            Until(() => MapPaintSystem.BlockOf(_paint.At(cell)) == BlockIds.Planks, 60, "what was built shows");
        }

        /// <summary>Quem viaja pinta as colunas da rota por onde passou, e só elas, sem carregar nenhuma.</summary>
        [Test]
        public void ATraveller_PaintsTheColumnsOfTheRoadBehindThem()
        {
            StreamAnchors.SetCamera(Em, ColumnOf(_w.Banner), 2);
            Tick(40);
            int3 from = _w.Along(140);
            Entity v = _w.Villager(from);
            Entity g = _w.SendNow(new List<Entity> { v }, _w.FarFeet, TravelFaction.Village);
            Until(() => T(g).Progress > 70f, 3000, "half way", v);
            DynamicBuffer<TravelStep> route = Em.GetBuffer<TravelStep>(g);
            Assert.IsTrue(_paint.Painted(ColumnOf(route[50].Cell)), "walked: painted");
            Assert.IsFalse(_paint.Painted(ColumnOf(route[route.Length - 1].Cell)), "ahead: covered");
            Assert.IsFalse(_paint.Painted(ColumnOf(route[50].Cell) + new int2(4, 0)), "beside the road: covered");
            // A estrada velha é uma edição: a pintura do que não está carregado conta com ela.
            int3 road = route[50].Cell;
            Assert.AreEqual(road.y - 1, MapPaintSystem.HeightOf(_paint.At(road.xz)), 2.01f, "at the road's height");
        }

        /// <summary>Aceite 14: a pintura vai e volta no save, só as colunas vistas, célula por célula.</summary>
        [Test]
        public void ThePaintGoesThroughTheSave_OnlyTheColumnsSeen()
        {
            StreamAnchors.SetCamera(Em, ColumnOf(_w.Banner), 2);
            Tick(40);
            Entity v = _w.Villager(_w.Along(140));
            Entity g = _w.SendNow(new List<Entity> { v }, _w.FarFeet, TravelFaction.Village);
            Until(() => T(g).Progress > 60f, 3000, "on the way", v);
            int painted = 0;
            for (int z = 0; z < _w.Config.WorldSizeInColumns.y; z++)
            for (int x = 0; x < _w.Config.WorldSizeInColumns.x; x++) if (_paint.Painted(new int2(x, z))) painted++;
            Assert.Greater(painted, 3);
            GameSave.ColonyDto dto = Through(Em);
            Debug.Log($"[Medida] EXTRA-4: {painted} colunas pintadas em {(dto.mapPaint.cells.Length + dto.mapPaint.columns.Length) / 1024f:0.0} KB no save");
            using var back = new TravelWorld("MapTests.Paint");
            MapPaintSystem again = back.World.CreateSystemManaged<MapPaintSystem>();
            GameSave.RestoreColony(back.Em, dto);
            again.Update();
            CollectionAssert.AreEqual(_paint.Cells.ToArray(), again.Cells.ToArray(), "cell by cell");
        }

        // ------------------------------------------------------------------ os pinos

        /// <summary>Aceite 3 e 4: a carroça a 300 blocos tem um pino que avança; a 50% do caminho ele está a menos de
        /// 8 blocos da célula de Progress; traz o condutor, as pessoas, as horas que faltam e a palavra do estado.</summary>
        [Test]
        public void ACartOnTheRoad_HasAPinThatMoves_WithHoursAndState()
        {
            _w.Village();
            int3 from = _w.Along(5);
            Entity cart = Hearth.Village.Carts.Make(Em, from);
            Hearth.Village.Carts.Put(Em, cart, Item.Bread, 20);
            Entity driver = _w.Villager(from, Profession.Worker, 61);
            Assert.IsTrue(Hearth.Village.Carts.Go(Em, cart, _w.Along(298), new List<Entity> { driver }, Entity.Null, TravelErrand.None, "a ponta", out Entity g, out string why), why);
            Until(() => T(g).Progress > 5f, 400, "it left", driver);
            float early = PinOf(g).Value.Hours;
            int last = Em.GetBuffer<TravelStep>(g).Length - 1;
            Until(() => T(g).Progress >= last * 0.5f, 4000, "half way", driver);
            MapPin pin = PinOf(g).Value;
            int3 cell = Em.GetBuffer<TravelStep>(g)[(int)T(g).Progress].Cell;
            Assert.Less(math.distance(pin.At, VillagerBody.Centre(cell)), 8f, "on the road, at Progress");
            Assert.AreEqual(PinKind.Group, pin.Kind);
            Assert.AreEqual(PinTask.Cart, pin.Task);
            Assert.AreEqual(1, pin.People);
            Assert.AreEqual(Em.GetComponentData<Villager>(driver).Name.ToString(), pin.Name, "the driver's name");
            Assert.AreEqual("a caminho", MapPins.StateName(pin.State, pin.Stop));
            Assert.AreEqual(early * 0.5f, pin.Hours, early * 0.08f, "half the hours left");
            Assert.IsNull(PinOf(cart), "the cart in a group has no pin of its own");
            // As horas batem com as que ela leva mesmo.
            double at = _w.Now;
            Until(() => Em.HasComponent<CartArrived>(cart), 4000, "it got there", driver);
            double took = (_w.Now - at) / (WorldTime.DayLength / 24.0);
            Assert.AreEqual(took, pin.Hours, took * 0.1, "in the hours it said");
        }

        /// <summary>Aceite 4: dormindo, comendo, parado (com o motivo) e em luta aparecem na palavra do estado.</summary>
        [Test]
        public void TheStateIsOneWord_SleepingEatingStoppedFighting()
        {
            StreamAnchors.SetCamera(Em, _w.Column(_w.Banner.xz), 3);
            Tick(40);
            Entity v = _w.Villager(_w.Along(140));
            Entity g = _w.SendNow(new List<Entity> { v }, _w.FarFeet, TravelFaction.Village);
            Tick(4);
            void Is(string word, System.Func<TravelGroup, TravelGroup> change)
            {
                TravelGroup was = T(g);
                Em.SetComponentData(g, change(was));
                MapPin p = PinOf(g).Value;
                Assert.AreEqual(word, MapPins.StateName(p.State, p.Stop));
                Em.SetComponentData(g, was);
            }
            Is("a caminho", t => t);
            Is("dormindo", t => { t.Asleep = true; return t; });
            Is("comendo", t => { t.MealUntil = _w.Now + 3; return t; });
            Is("caminho cortado", t => { t.Blocked = true; return t; });
            Is("falta madeira", t => { t.Blocked = t.NoWood = true; return t; });
            Is("em luta", t => { t.State = TravelState.Meeting; return t; });
            Is("planejando", t => { t.Replanning = true; return t; });
            Is("voltando", t => { t.Homeward = true; return t; });
        }

        /// <summary>Aceite 5: o bando na estrada que ninguém viu não tem pino; visto por alguém, aparece onde foi visto,
        /// e some 2 horas depois da última vista. Sumido o bando, sai na hora.</summary>
        [Test]
        public void AnOrcBandNobodySaw_HasNoPin_SeenItAppears_AndFadesInTwoHours()
        {
            _w.Village();
            Entity orc = _w.Raids.Spawn(_w.Along(290), RaiderKind.Raider);
            Entity band = _w.SendNow(new List<Entity> { orc }, _w.Along(120), TravelFaction.Orcs, "a vila");
            Tick(20);
            Assert.IsNull(PinOf(band), "nobody saw it");
            // Alguém de pé perto da estrada, adiante dele.
            Entity eyes = _w.Villager(_w.Along(270), Profession.Worker, 33);
            Until(() => PinOf(band).HasValue, 600, "seen: a pin", eyes);
            MapPin pin = PinOf(band).Value;
            Assert.AreEqual(PinKind.Other, pin.Kind);
            Assert.AreEqual(PinTask.Raid, pin.Task);
            Assert.Less(math.distance(pin.At.xz, VillagerBody.Centre(_w.Along(270)).xz), MapRules.SightReach + 2f, "where it was seen");
            GameSave.ColonyDto dto = Through(Em);
            Em.DestroyEntity(eyes);
            Tick(8);
            float3 where = PinOf(band).Value.At;
            Tick(80);
            Assert.AreEqual(where, PinOf(band).Value.At, "nobody sees it now: the pin stays where it was last seen");
            _w.SetNow(_w.Now + MapRules.OtherFade + 10);
            Assert.IsNull(PinOf(band), "two hours later it is gone");

            using var back = new TravelWorld("MapTests.Seen");
            GameSave.RestoreColony(back.Em, dto);
            var pins = new List<MapPin>();
            MapPins.Collect(back.Em, MapLayers.All, pins);
            Assert.AreEqual(1, pins.FindAll(p => p.Kind == PinKind.Other).Count, "the last sighting goes through the save");
        }

        /// <summary>Aceite 11 e 14: a carroça sem condutor fora da vila tem pino fixo com o motivo e as pilhas, também
        /// depois do save; a estacionada na vila, não.</summary>
        [Test]
        public void ACartLeftOutside_HasAFixedPin_WithWhyAndItsPiles()
        {
            _w.Village();
            Entity home = Hearth.Village.Carts.Make(Em, _w.Along(4));
            Entity left = Hearth.Village.Carts.Make(Em, _w.Along(200));
            Hearth.Village.Carts.Put(Em, left, Item.Bread, 3 * OutpostRules.StackSize);
            Assert.IsNull(PinOf(home), "parked at the village: the village's");
            MapPin pin = PinOf(left).Value;
            Assert.AreEqual(PinKind.Cart, pin.Kind);
            Assert.AreEqual(3, pin.Count, "three piles stayed in it");
            Assert.AreEqual("sem condutor", MapPins.StateName(pin.State, pin.Stop));
            using var back = new TravelWorld("MapTests.LeftCart");
            back.Village();
            GameSave.RestoreColony(back.Em, Through(Em));
            var pins = new List<MapPin>();
            MapPins.Collect(back.Em, MapLayers.People, pins);
            Assert.AreEqual(1, pins.FindAll(p => p.Kind == PinKind.Cart && p.Count == 3).Count);
        }

        // ------------------------------------------------------------------ chamar de volta

        /// <summary>Aceite 7: a expedição chamada a caminho vira, volta sem pilhas, e as regiões andadas ficam conhecidas
        /// (as de adiante, não); salva antes de virar e voltando, dá no mesmo.</summary>
        [Test]
        public void AnExpeditionCalledBack_ComesHomeWithoutFinds_AndMapsWhatItWalked()
        {
            JourneyRules.ForceDanger = false;
            try
            {
                foreach (bool saved in new[] { false, true })
                {
                    if (saved) { TearDown(); SetUp(); }
                    _w.Village();
                    Pile(Item.Bread, 40);
                    VoxelReader reader = VoxelReader.Create(Em);
                    Assert.IsTrue(Nav.TryStandNear(ref reader, _w.Banner.xz + new int2(-2, 0), _w.Banner.y, 6, out int3 at));
                    Entity c = _w.Villager(at, Profession.Cartographer);
                    int id = Em.GetComponentData<Villager>(c).Id;
                    Tick(4);
                    Assert.IsTrue(Journeys.Send(Em, c, new int2(0, -1), _w.FarFeet, out string why), why);
                    Entity g = Em.GetComponentData<OnJourney>(c).Group;
                    Until(() => T(g).Progress > 160f, 4000, "on the way", c);
                    Assert.AreEqual(RecallLoss.Finds, Recalls.Loss(Em, g, out _));
                    int2 walked = Regions.Of(Em.GetBuffer<TravelStep>(g)[150].Cell.xz), ahead = Regions.Of(_w.FarFeet.xz);
                    Assert.AreNotEqual(walked, ahead);
                    Assert.IsTrue(Recalls.Order(Em, g));
                    Assert.IsTrue(T(g).Recalled, "called back, not turned yet");
                    TravelWorld w = _w;
                    if (saved)
                    {
                        GameSave.ColonyDto dto = Through(Em);
                        w = new TravelWorld("MapTests.Expedition");
                        GameSave.RestoreColony(w.Em, dto);
                        Colony.SetClock(w.Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
                        c = ColonyLog.Find(w.Em, id);
                        g = w.Em.GetComponentData<OnJourney>(c).Group;
                    }
                    try
                    {
                        w.Tick(2);
                        Assert.IsTrue(w.Em.GetComponentData<TravelGroup>(g).Homeward, "it turned round");
                        Assert.AreEqual(RecallBlock.Returning, Recalls.Blocked(w.Em, g), "already coming back");
                        for (int i = 0; i < 6000 && w.Em.HasComponent<OnJourney>(c); i++) { w.Rested(c); w.Tick(); }
                        w.Tick(4);
                        Assert.IsFalse(w.Em.HasComponent<OnJourney>(c), "home");
                        using (var q = w.Em.CreateEntityQuery(typeof(ExpeditionParty))) Assert.IsTrue(q.IsEmpty, "the expedition is over");
                        Assert.AreEqual(0, w.Em.GetComponentData<Carrying>(c).Count, "without finds");
                        Assert.IsTrue(Journeys.Known(w.Em, Colony.Ensure(w.Em), walked), "what it walked is on the map");
                        Assert.IsFalse(Journeys.Known(w.Em, Colony.Ensure(w.Em), ahead), "what it did not, is not");
                    }
                    finally { if (w != _w) w.Dispose(); }
                }
            }
            finally { JourneyRules.ForceDanger = null; }
        }

        /// <summary>Aceite 8: o emissário chamado de volta não entrega nada: a relação não muda; e o presente chamado de
        /// volta torna ao estoque, sem virar presente na entrega seguinte.</summary>
        [Test]
        public void AnEmissaryAndAGiftCalledBack_ChangeNothing_AndTheGiftComesHome()
        {
            _w.Village();
            Entity pile = Pile(Item.Bread, 10);
            Entity town = Town(NaturalAlong(200, 290), relation: 0.7f);
            Entity who = _w.Villager(_w.Banner + new int3(2, 0, 1), Profession.Worker, 21);
            Tick(4);
            float relation = Em.GetComponentData<Town>(town).Relation;
            Assert.IsTrue(Envoys.Send(Em, town, who, Proposal.Treaty, out string why), why);
            Entity g = Em.GetComponentData<OnJourney>(who).Group;
            Until(() => T(g).Progress > 120f, 4000, "on the way", who);
            Assert.AreEqual("a proposta não é entregue", Recalls.LossText(Recalls.Loss(Em, g, out _)));
            Assert.IsTrue(Recalls.Order(Em, g));
            Until(() => !Em.HasComponent<OnJourney>(who), 6000, "home", who);
            Assert.AreEqual(relation, Em.GetComponentData<Town>(town).Relation, 1e-4f, "the relation did not change");
            Assert.IsFalse(Em.GetComponentData<Town>(town).Treaty);

            Entity cart = Hearth.Village.Carts.Make(Em, Hearth.Village.Carts.ParkingSpot(Em));
            int before = Bread(out string stood);
            var diary = new System.Text.StringBuilder();
            foreach (ColonyMessage m in Em.GetBuffer<ColonyMessage>(Home)) diary.Append(m.Text.ToString()).Append(" / ");
            Debug.Log($"[Medida] EXTRA-4: antes do presente: {stood}; diário: {diary}");
            Assert.IsTrue(Trade.SendGift(Em, town, Item.Bread, 6, out why), why);
            Assert.AreEqual(before - 6, Bread(out string left), $"six in the cart ({stood} -> {left})");
            g = Em.GetComponentData<Cart>(cart).Group;
            Until(() => T(g).Progress > 60f, 4000, "the gift on the road", who);
            Assert.IsTrue(Trade.RecallCart(Em, town));
            Assert.IsTrue(Logged("foi chamada de volta"), "the diary says so");
            Until(() => !Em.GetComponentData<Town>(town).OnRoad, 6000, "the cart is back", who);
            Assert.AreEqual(relation, Em.GetComponentData<Town>(town).Relation, 1e-4f);
            Assert.AreEqual(0, Diplomacy.Of(Em, town).GiftCount, "the next delivery is not a gift");
            Assert.AreEqual(before, Bread(out string after), $"every loaf is home ({stood} -> {after})");
        }

        /// <summary>Casos de borda: planejando (ou ainda andando até a estrada), chamar de volta desfaz o envio e todos
        /// voltam ao trabalho; o que o jogo manda sozinho não pode ser chamado.</summary>
        [Test]
        public void CalledBackBeforeLeaving_TheSendingIsUndone_AndTheGamesOwnGroupsCannotBe()
        {
            _w.Village();
            _w.Travel.PlanAtOnce = false;
            Entity v = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 41);
            Tick(2);
            Assert.IsTrue(Hearth.Village.Travel.Send(Em, new List<Entity> { v }, _w.FarFeet, TravelFaction.Village, "lá", TravelErrand.None, out Entity g, out string why), why);
            Assert.AreEqual(TravelState.Planning, T(g).State);
            Assert.AreEqual(PinState.Planning, PinOf(g).Value.State, "planning: it has a pin where it waits");
            Assert.AreEqual(RecallBlock.None, Recalls.Blocked(Em, g), "planning does not block");
            Assert.IsTrue(Recalls.Order(Em, g));
            Assert.IsFalse(Em.Exists(g), "undone at once");
            Assert.IsFalse(Em.HasComponent<OnJourney>(v), "back to work");
            Tick(4);

            _w.Travel.PlanAtOnce = true;
            Assert.IsTrue(Hearth.Village.Travel.Send(Em, new List<Entity> { v }, _w.FarFeet, TravelFaction.Village, "lá", TravelErrand.None, out g, out why), why);
            Hearth.Village.Travel.ByGame(Em, g);
            Assert.AreEqual(RecallBlock.ByGame, Recalls.Blocked(Em, g));
            Assert.IsFalse(Recalls.Order(Em, g), "the game sent it");
        }

        // ------------------------------------------------------------------ o caminho da volta

        /// <summary>Aceite 12 e 13: um grupo que deu a volta por pontos e é chamado: a mesma rota é a que andou, ao
        /// contrário; a mais rápida chega antes, nas horas mostradas (10%). Sem desvio, só a mesma rota aparece.
        /// Salvo planejando a volta, recomeça do mesmo ponto.</summary>
        [Test, Timeout(900000)]
        public void CalledBackAfterADetour_TheFastestWayHomeArrivesFirst_InTheHoursShown()
        {
            float HoursHome(bool fast, bool save, out float shown, out bool offered)
            {
                using var r = new RouteWorld("MapTests.Detour");
                r.W.Village();
                int3 from = r.W.Along(140);
                Entity v = r.W.Villager(from, Profession.Worker, 11);
                var points = new List<int3> { r.Detour(170), r.Detour(280) };
                Entity g = Entity.Null;
                string why = null;
                Assert.IsTrue(Routes.With(r.Em, points, () => Hearth.Village.Travel.Send(r.Em, new List<Entity> { v }, r.W.FarFeet, TravelFaction.Village, "lá", TravelErrand.None, out g, out why)), why);
                for (int i = 0; i < 4000 && Routes.Passed(r.Em, g) < 2; i++) { r.W.Rested(v); r.W.Tick(); }
                for (int i = 0; i < 80; i++) { r.W.Rested(v); r.W.Tick(); } // já de volta à estrada, antes do fim
                var way = new TravelSystem.WayHome();
                r.W.Travel.AskWayHome(g);
                Assert.AreEqual(RouteAnswer.Found, r.W.Travel.WayHomeResult(g, way));
                offered = way.HasFast;
                shown = fast ? way.Fast : way.Same;
                int walked = (int)r.Em.GetComponentData<TravelGroup>(g).Progress;
                var before = new List<int3>();
                foreach (TravelStep s in r.Em.GetBuffer<TravelStep>(g)) if (before.Count <= walked) before.Add(s.Cell);
                Assert.IsTrue(Recalls.Order(r.Em, g, fast: fast));
                EntityManager em = r.Em;
                RouteWorld w = r, other = null;
                double start = r.W.Now;
                if (save)
                {
                    // A volta em planejamento: vira, e salva antes de a rota chegar.
                    r.W.Travel.PlanAtOnce = false;
                    r.W.Travel.Update();
                    Assert.IsTrue(em.GetComponentData<TravelGroup>(g).Replanning, "planning the way home");
                    int id = em.GetComponentData<Villager>(v).Id;
                    GameSave.ColonyDto dto = Through(em);
                    other = new RouteWorld("MapTests.Detour2");
                    GameSave.RestoreColony(other.Em, dto);
                    Colony.SetClock(other.Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
                    w = other;
                    em = w.Em;
                    v = ColonyLog.Find(em, id);
                    g = em.GetComponentData<OnJourney>(v).Group;
                    Assert.IsTrue(em.GetComponentData<TravelGroup>(g).Replanning && em.HasComponent<RouteFastReturn>(g), "still planning after the load");
                }
                else if (!fast)
                {
                    w.W.Tick();
                    before.Reverse();
                    var back = new List<int3>();
                    foreach (TravelStep s in em.GetBuffer<TravelStep>(g)) back.Add(s.Cell);
                    CollectionAssert.AreEqual(before, back, "the same road, the other way round");
                }
                for (int i = 0; i < 6000 && em.Exists(g) && em.HasComponent<Travelling>(v); i++) { w.W.Rested(v); w.W.Tick(); }
                float took = (float)(w.W.Now - start);
                Assert.Less(math.distance(em.GetComponentData<VillagerBody>(v).Position.xz, VillagerBody.Centre(from).xz), 70f, "where it had left from (or the village's edge)");
                other?.Dispose();
                return took;
            }
            float same = HoursHome(false, false, out float sameShown, out bool offered);
            Assert.IsTrue(offered, "the detour: a faster way is offered");
            float fastest = HoursHome(true, false, out float fastShown, out _);
            Debug.Log($"[Medida] EXTRA-4: volta pela mesma rota {same:0} s (mostrado {sameShown:0}); pela mais rápida {fastest:0} s (mostrado {fastShown:0})");
            Assert.Less(fastest, same - MapRules.SameRoute, "the fastest arrives first");
            Assert.AreEqual(sameShown, same, sameShown * 0.1f, "in the hours shown");
            Assert.AreEqual(fastShown, fastest, fastShown * 0.1f);
            float again = HoursHome(true, true, out _, out _);
            Assert.AreEqual(fastest, again, fastest * 0.1f, "and the same through a save");

            // Sem desvio (a estrada reta): a diferença não passa de 10 minutos, e só a mesma rota aparece.
            _w.Village();
            Entity s2 = _w.Villager(_w.Along(140), Profession.Worker, 12);
            Entity straight = _w.SendNow(new List<Entity> { s2 }, _w.FarFeet, TravelFaction.Village);
            Until(() => T(straight).Progress > 60f, 3000, "on the way", s2);
            var plain = new TravelSystem.WayHome();
            _w.Travel.AskWayHome(straight);
            Assert.AreEqual(RouteAnswer.Found, _w.Travel.WayHomeResult(straight, plain));
            Assert.IsFalse(plain.HasFast, "nothing faster: only the same road");
            Assert.Greater(plain.Same, 0f);
        }

        // ------------------------------------------------------------------ em luta

        /// <summary>Um grupo de tantos da vila e um bando que se cruzam na estrada, longe da vila, já no chão.</summary>
        Entity Fight(int people, out List<Entity> ours, out List<Entity> orcs, float health = 4000f)
        {
            _w.Village();
            ours = new List<Entity>();
            for (int i = 0; i < people; i++) ours.Add(_w.Villager(_w.Along(140), Profession.Worker, (uint)(20 + i)));
            Entity g = _w.SendNow(ours, _w.FarFeet, TravelFaction.Village, "a ponta");
            orcs = new List<Entity> { _w.Raids.Spawn(_w.Along(215), RaiderKind.Raider), _w.Raids.Spawn(_w.Along(216), RaiderKind.Raider) };
            foreach (Entity o in orcs)
            {
                Raider r = Em.GetComponentData<Raider>(o);
                r.Health = r.MaxHealth = health;
                Em.SetComponentData(o, r);
            }
            _w.SendNow(orcs, _w.Banner, TravelFaction.Orcs, "a vila");
            List<Entity> all = ours;
            Until(() => T(g).State == TravelState.Meeting && Em.GetComponentData<TravelMeeting>(T(g).Meeting).Ready, 2000, "they met", all.ToArray());
            return g;
        }

        void Fall(params Entity[] who) { foreach (Entity v in who) Defense.KnockDown(Em, v, _w.Now); }

        void Heal(IEnumerable<Entity> who)
        {
            foreach (Entity v in who)
            {
                if (!Em.Exists(v) || Em.HasComponent<KnockedOut>(v)) continue;
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Health = n.Food = n.Energy = 1f;
                Em.SetComponentData(v, n);
            }
        }

        /// <summary>Aceite 9 e 14: "voltar quando a luta acabar": ninguém larga a luta; acabado o encontro, o grupo vira
        /// sem novo clique, também se salvo no meio.</summary>
        [Test]
        public void InAFight_ReturnWhenItEnds_NobodyLeaves_AndTheyTurnByThemselves()
        {
            Entity g = Fight(3, out List<Entity> ours, out List<Entity> orcs);
            Assert.IsFalse(Recalls.AfterFight(Em, g));
            Assert.IsTrue(Recalls.Order(Em, g));
            Assert.IsTrue(Recalls.AfterFight(Em, g), "after the fight");
            Assert.AreEqual(RecallBlock.None, Recalls.Blocked(Em, g), "the other choice is still there");
            for (int i = 0; i < 20; i++) { Heal(ours); Tick(); }
            Assert.AreEqual(TravelState.Meeting, T(g).State, "nobody leaves");
            foreach (Entity v in ours) Assert.IsFalse(Em.HasComponent<Travelling>(v));

            GameSave.ColonyDto dto = Through(Em);
            var ids = new List<int>();
            foreach (Entity v in ours) ids.Add(Em.GetComponentData<Villager>(v).Id);
            using var back = new TravelWorld("MapTests.AfterFight");
            back.Village();
            GameSave.RestoreColony(back.Em, dto);
            Colony.SetClock(back.Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            foreach ((TravelWorld w, string where) in new[] { (_w, "here"), (back, "after the load") })
            {
                EntityManager em = w.Em;
                Entity first = w == _w ? ours[0] : ColonyLog.Find(em, ids[0]);
                Entity group = em.GetComponentData<OnJourney>(first).Group;
                Assert.IsTrue(Recalls.AfterFight(em, group), where);
                using (var q = em.CreateEntityQuery(typeof(Raider)))
                using (var all = q.ToEntityArray(Allocator.Temp)) foreach (Entity o in all) em.DestroyEntity(o); // a luta acaba
                bool turned = false;
                for (int i = 0; i < 1200 && !turned; i++)
                {
                    foreach (int id in ids) { Entity v = ColonyLog.Find(em, id); if (v != Entity.Null) w.Rested(v); }
                    w.Tick();
                    turned = em.Exists(group) && em.GetComponentData<TravelGroup>(group).Homeward && em.HasComponent<Travelling>(first);
                }
                Assert.IsTrue(turned, $"the encounter over, they turn round ({where})");
            }
        }

        /// <summary>Aceite 10: "voltar agora" com 3 de pé e 4 caídos: a opção mostra 1 que fica; 3 vão carregados, 1 fica;
        /// o grupo entra na estrada, e o mesmo bando não o prende de novo em 1 hora. Salvo na saída, continua.</summary>
        [Test]
        public void InAFight_ReturnNow_ThreeCarryThree_OneStays_AndTheBandDoesNotCatchThemForAnHour()
        {
            foreach (bool saved in new[] { false, true })
            {
                if (saved) { TearDown(); SetUp(); }
                Entity g = Fight(7, out List<Entity> ours, out _);
                Heal(ours);
                Fall(ours[3], ours[4], ours[5], ours[6]);
                Recalls.Fight f = Recalls.FightOf(Em, g);
                Assert.AreEqual(3, f.Standing);
                Assert.AreEqual(4, f.Down);
                Assert.AreEqual(1, f.Left, "one stays, it says");
                Assert.AreEqual(2, f.Foes);
                int3 spot = Em.GetComponentData<TravelMeeting>(T(g).Meeting).Cell;
                Assert.IsTrue(Recalls.Order(Em, g, leaveFight: true));
                Assert.AreEqual(6, Em.GetBuffer<TravelMember>(g).Length, "three and the three they carry");
                int left = 0;
                Entity stays = Entity.Null;
                for (int i = 3; i < 7; i++) if (!Em.HasComponent<OnJourney>(ours[i])) { left++; stays = ours[i]; }
                Assert.AreEqual(1, left);
                Assert.IsTrue(Em.HasComponent<Escaping>(g));
                TravelWorld w = _w;
                var ids = new List<int>();
                foreach (Entity v in ours) ids.Add(Em.GetComponentData<Villager>(v).Id);
                if (saved)
                {
                    GameSave.ColonyDto dto = Through(Em);
                    w = new TravelWorld("MapTests.Escape");
                    w.Village();
                    GameSave.RestoreColony(w.Em, dto);
                    Colony.SetClock(w.Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
                    ours = ids.ConvertAll(id => ColonyLog.Find(w.Em, id));
                    g = w.Em.GetComponentData<OnJourney>(ours[0]).Group;
                }
                EntityManager em = w.Em;
                try
                {
                    Assert.IsTrue(em.HasComponent<Escaping>(g), "on their way out");
                    bool OnRoad() { foreach (TravelMember m in em.GetBuffer<TravelMember>(g)) if (m.Stage != TravelStage.OnRoad) return false; return true; }
                    for (int i = 0; i < 600 && !OnRoad(); i++)
                    {
                        foreach (Entity v in ours)
                            if (em.Exists(v) && !em.HasComponent<KnockedOut>(v)) { VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v); n.Health = n.Food = n.Energy = 1f; em.SetComponentData(v, n); }
                        w.Tick();
                    }
                    Assert.IsTrue(OnRoad(), "all on the road");
                    Assert.AreEqual(6, em.GetBuffer<TravelMember>(g).Length, "with the three carried");
                    Assert.IsTrue(em.GetComponentData<TravelGroup>(g).Homeward);
                    int3 at = em.GetBuffer<TravelStep>(g)[(int)em.GetComponentData<TravelGroup>(g).Progress].Cell;
                    Assert.GreaterOrEqual(math.distance((float2)at.xz, (float2)spot.xz), MapRules.FleeChase - 1f, "clear of the fight");
                    double until = w.Now + MapRules.FleeGrace - 10;
                    for (int i = 0; i < 400 && w.Now < until && em.Exists(g); i++)
                    {
                        foreach (Entity v in ours) if (em.Exists(v)) { VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v); n.Food = n.Energy = 1f; em.SetComponentData(v, n); }
                        w.Tick();
                        if (em.Exists(g)) Assert.AreNotEqual(TravelState.Meeting, em.GetComponentData<TravelGroup>(g).State, "the same band does not stop them again");
                    }
                }
                finally { if (w != _w) w.Dispose(); }
            }
        }

        /// <summary>A carroça só sai da luta com o condutor de pé: com ele caído, a opção mostra que ela e as pilhas ficam, e
        /// o grupo sai a pé.</summary>
        [Test]
        public void InAFight_ReturnNow_WithTheDriverDown_TheCartStays()
        {
            _w.Village();
            int3 from = _w.Along(140);
            Entity cart = Hearth.Village.Carts.Make(Em, from);
            Hearth.Village.Carts.Put(Em, cart, Item.Bread, 3 * OutpostRules.StackSize);
            Entity driver = _w.Villager(from, Profession.Worker, 61), other = _w.Villager(from, Profession.Worker, 62);
            Assert.IsTrue(Hearth.Village.Carts.Go(Em, cart, _w.Along(292), new List<Entity> { driver, other }, Entity.Null, TravelErrand.None, "a ponta", out Entity g, out string why), why);
            Entity orc = _w.Raids.Spawn(_w.Along(215), RaiderKind.Raider);
            Raider r = Em.GetComponentData<Raider>(orc);
            r.Health = r.MaxHealth = 4000f;
            Em.SetComponentData(orc, r);
            _w.SendNow(new List<Entity> { orc }, _w.Banner, TravelFaction.Orcs, "a vila");
            Until(() => T(g).State == TravelState.Meeting && Em.GetComponentData<TravelMeeting>(T(g).Meeting).Ready, 2000, "they met", driver, other);
            Heal(new[] { driver, other });
            Assert.IsFalse(Recalls.FightOf(Em, g).CartStays, "the driver stands: the cart goes");
            Fall(driver);
            Recalls.Fight f = Recalls.FightOf(Em, g);
            Assert.IsTrue(f.CartStays);
            Assert.AreEqual(3, f.Piles, "three piles stay with it");
            int3 stood = Em.GetComponentData<Cart>(cart).Cell;
            Assert.IsTrue(Recalls.Order(Em, g, leaveFight: true));
            Assert.IsFalse(Em.HasComponent<TravelCart>(g), "on foot");
            Assert.AreEqual(Entity.Null, Em.GetComponentData<Cart>(cart).Group);
            Until(() => Em.HasComponent<Travelling>(other) && Em.HasComponent<Travelling>(driver), 600, "both on the road, one carrying the other", other);
            Assert.AreEqual(stood, Em.GetComponentData<Cart>(cart).Cell, "the cart where it stood");
            Assert.IsTrue(PinOf(cart).HasValue, "with a pin of its own");
            Fall(other);
            Assert.AreEqual(RecallBlock.Returning, Recalls.Blocked(Em, g));
        }

        // ------------------------------------------------------------------ a linha do posto

        /// <summary>A linha do posto chamada de volta: a carroça volta com a carga para a vila, a viagem não conta para a
        /// carta, e a linha só sai de novo no dia seguinte.</summary>
        [Test]
        public void AnOutpostsCartCalledBack_BringsTheLoadHome_AndDoesNotCount()
        {
            _posts = _w.World.CreateSystemManaged<OutpostSystem>();
            _w.Village();
            Entity pile = Pile(Item.Bread, 60);
            for (int i = 0; i < 3; i++) _w.Villager(_w.Banner + new int3(2 + i, 0, 0), Profession.Worker, (uint)(31 + i));
            Entity resident = _w.Villager(_w.FarFeet, Profession.Worker, 40);
            Entity post = Outposts.FoundForTests(Em, _w.FarFeet, new List<Entity> { resident });
            Outposts.SetFoodPerResident(Em, post, 8);
            Entity[] all;
            using (var q = Em.CreateEntityQuery(typeof(Villager))) all = q.ToEntityArray(Allocator.Temp).ToArray();
            Entity cart = Em.GetComponentData<Outpost>(post).Cart;
            Until(() => { Entity on = Em.GetComponentData<Cart>(cart).Group; return on != Entity.Null && Em.Exists(on) && T(on).Progress > 80f; }, 9000, "the line's cart is on its way", all);
            Entity g = Em.GetComponentData<Cart>(cart).Group;
            int cargo = OutpostSystem.CargoCount(Em, post);
            Assert.Greater(cargo, 0);
            Assert.AreEqual(RecallLoss.Line, Recalls.Loss(Em, g, out _));
            PostRecord before = Cities.Record(Em, post);
            Assert.IsTrue(Recalls.Order(Em, g));
            Until(() => OutpostSystem.CargoCount(Em, post) == 0 && Em.GetComponentData<Outpost>(post).Leg == CartLeg.Parked, 9000, "home and unloaded", all);
            Outpost p = Em.GetComponentData<Outpost>(post);
            Assert.AreEqual(CartEnd.Village, p.CartAt);
            Assert.AreEqual(before.Deliveries, Cities.Record(Em, post).Deliveries, "not a delivery");
            Assert.AreEqual(before.LastTrip, Cities.Record(Em, post).LastTrip, 1e-3, "nor a trip");
            for (int i = 0; i < 400; i++) { foreach (Entity v in all) if (Em.Exists(v)) _w.Rested(v); Tick(); }
            Assert.Less(_w.Now, p.HoldUntil);
            Assert.AreEqual(Entity.Null, Em.GetComponentData<Cart>(cart).Group, "the line waits a day");
            _w.SetNow(p.HoldUntil + 1);
            Until(() => Em.GetComponentData<Cart>(cart).Group != Entity.Null, 4000, "and then it leaves again", all);
        }
    }

    /// <summary>EXTRA-4, aceite 15: 100 aldeões e 10 grupos na estrada: os pinos (a 2 Hz) e a pintura (por evento)
    /// custam menos de 0,2 ms por quadro em média. O desenho do minimapa é medido no jogo (MapScreenTests).</summary>
    public class MapPerformanceTests
    {
        [Test]
        public void AHundredPeopleAndTenGroups_PinsAndPaint_UnderAFifthOfAMillisecondAFrame()
        {
            using var w = new TravelWorld("Mapa · desempenho");
            MapPaintSystem paint = w.World.CreateSystemManaged<MapPaintSystem>();
            paint.LookAtOnce = true;
            MapSightSystem sight = w.World.CreateSystemManaged<MapSightSystem>();
            w.Village();
            var travellers = new List<Entity>();
            for (int i = 0; i < 90; i++) w.Villager(w.Banner + new int3(i % 9 - 4, 0, 2 + i / 9 % 3), Profession.Worker, (uint)(100 + i));
            for (int i = 0; i < 10; i++)
            {
                Entity v = w.Villager(w.Along(140), Profession.Worker, (uint)(300 + i));
                travellers.Add(v);
                w.SendNow(new List<Entity> { v }, w.FarFeet, TravelFaction.Village);
            }
            var pins = new List<MapPin>();
            MapPins.Collect(w.Em, MapLayers.All, pins); // aquece
            paint.Update();
            var clock = new System.Diagnostics.Stopwatch();
            double pinMs = 0, paintMs = 0, sightMs = 0;
            const int frames = 600, perSecond = 60;
            for (int f = 0; f < frames; f++)
            {
                if (f % 15 == 0) { foreach (Entity v in travellers) w.Rested(v); w.Tick(); }
                clock.Restart(); paint.Update(); paintMs += clock.Elapsed.TotalMilliseconds;
                clock.Restart(); sight.Update(); sightMs += clock.Elapsed.TotalMilliseconds;
                if (f % (int)(perSecond * MapRules.PinRefresh) != 0) continue;
                clock.Restart(); MapPins.Collect(w.Em, MapLayers.All, pins); pinMs += clock.Elapsed.TotalMilliseconds;
            }
            Assert.GreaterOrEqual(pins.FindAll(p => p.Kind == PinKind.Group).Count, 10);
            double refresh = pinMs / (frames / (perSecond * MapRules.PinRefresh));
            Debug.Log($"[Medida] EXTRA-4: por quadro, pinos {pinMs / frames:0.000} ms ({refresh:0.00} ms a cada releitura), pintura {paintMs / frames:0.000} ms, quem vê {sightMs / frames:0.000} ms");
            Assert.Less((pinMs + paintMs + sightMs) / frames, 0.2, "ms a frame");
            Assert.Less(refresh, 3.0, "one refresh does not hold a frame");
        }
    }
}
