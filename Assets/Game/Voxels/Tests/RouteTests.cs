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
    /// O mundo das viagens (a estrada velha de 300 blocos, TravelWorld) com um desvio: uma faixa
    /// paralela 72 blocos a leste (outra coluna de regiões), ligada à estrada por três travessas.
    /// Os pontos ficam no desvio; a rota livre é a estrada.
    /// </summary>
    sealed class RouteWorld : System.IDisposable
    {
        public readonly TravelWorld W;
        public EntityManager Em => W.Em;
        public const int Offset = 72;
        public int Level => W.Banner.y;
        public int DetourX => W.Banner.x + Offset;

        public RouteWorld(string name)
        {
            W = new TravelWorld(name);
            int2 b = W.Banner.xz;
            Strip(new int2(DetourX, b.y - 60), new int2(DetourX, b.y - 290));
            foreach (int d in new[] { 60, 150, 290 }) Strip(new int2(b.x, b.y - d), new int2(DetourX, b.y - d));
            W.Tick();
        }

        /// <summary>Uma faixa nivelada de 5 de largura entre dois pontos na mesma linha (como a estrada do TravelWorld).</summary>
        void Strip(int2 a, int2 b, int half = 2)
        {
            int2 lo = math.min(a, b), hi = math.max(a, b);
            if (a.x == b.x) { lo.x -= half; hi.x += half; } else { lo.y -= half; hi.y += half; }
            for (int x = lo.x; x <= hi.x; x++)
            for (int z = lo.y; z <= hi.y; z++)
            {
                int surface = TerrainGenerator.SurfaceHeight(x, z, W.Context);
                for (int y = Level; y <= math.max(surface, Level) + 12; y++) VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Air);
                for (int y = surface + 1; y < Level; y++) VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Stone);
            }
        }

        /// <summary>Um ponto no desvio, tantos blocos ao sul do estandarte.</summary>
        public int3 Detour(int blocks) => new int3(DetourX, Level, W.Banner.z - blocks);

        public void Dispose() => W.Dispose();
    }

    /// <summary>Um salão fechado sob o chão (como o das carroças): para água, escada e carroça de perto.</summary>
    sealed class RouteHall : System.IDisposable
    {
        public const int Floor = -124, MinX = 16, MaxX = 63, MinZ = 16, MaxZ = 31, Top = -113, Z = 24;
        public readonly World World;
        public EntityManager Em => World.EntityManager;
        public readonly TravelSystem Travel;
        public readonly CartSystem Carts;
        readonly SystemHandle _streaming, _edit, _water;
        readonly SystemBase _construction, _stock, _villagers, _mechanics;
        public Entity Pile;

        public RouteHall(string name)
        {
            World = new World(name);
            World.CreateSystem<BlockRegistrySystem>();
            _streaming = World.CreateSystem<SubchunkStreamingSystem>();
            _construction = World.CreateSystemManaged<ConstructionSystem>();
            _stock = World.CreateSystemManaged<StockSystem>();
            _villagers = World.CreateSystemManaged<VillagerSystem>();
            Travel = World.CreateSystemManaged<TravelSystem>();
            Travel.PlanAtOnce = true;
            Carts = World.CreateSystemManaged<CartSystem>();
            _edit = World.CreateSystem<VoxelEditSystem>();
            _water = World.CreateSystem<WaterSimulationSystem>();
            _mechanics = World.CreateSystemManaged<MechanicsSystem>();
            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(14, 4);
            VoxelWorldBootstrap.CreateWorld(Em, config);
            for (int sx = 1; sx <= 3; sx++) VoxelWorldBootstrap.RequestLoad(Em, new int3(sx, -8, 1));
            Tick();
            Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            Entity colony = Colony.Ensure(Em);
            Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
            Em.AddComponentData(colony, new ColonyBanner { Cell = new int3(12 * 16 + 8, Floor, MinZ + 1) });
            for (int x = MinX; x <= MaxX; x++)
            for (int y = Floor; y <= Top; y++)
            for (int z = MinZ; z <= MaxZ; z++)
                VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Air);
            Tick();
            Pile = StockpileOps.Create(Em, new int3(MinX + 1, Floor, MinZ + 1), new int2(3, 3));
        }

        public void Tick(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                _streaming.Update(World.Unmanaged);
                _construction.Update();
                _stock.Update();
                _villagers.Update();
                Travel.Update();
                Carts.Update();
                _edit.Update(World.Unmanaged);
                _water.Update(World.Unmanaged);
                _mechanics.Update();
            }
        }

        public Entity Villager(int3 feet, uint look)
        {
            Entity v = ColonySetup.SpawnVillager(Em, "Rota", feet, Profession.Worker, look);
            Rest(v);
            return v;
        }

        public void Rest(Entity v)
        {
            VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
            n.Food = math.max(n.Food, 0.9f);
            n.Energy = 1f;
            Em.SetComponentData(v, n);
        }

        public void Fill(int3 min, int3 max, ushort block)
        {
            for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            for (int z = min.z; z <= max.z; z++)
                VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), block);
            Tick();
        }

        /// <summary>Um rio de água de dois de fundo cruzando o salão de lado a lado, de x0 a x1.</summary>
        public void River(int x0, int x1)
        {
            int3 min = new int3(x0, Floor - 2, MinZ), max = new int3(x1, Floor - 1, MaxZ);
            Fill(min, max, BlockIds.Air);
            for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            for (int z = min.z; z <= max.z; z++)
                VoxelWorldBootstrap.RequestWater(Em, new int3(x, y, z), Water.Max);
            Tick(4);
        }

        public static int3 At(int x, int dy = 0, int z = Z) => new int3(x, Floor + dy, z);

        public void Dispose() => World.Dispose();
    }

    /// <summary>
    /// EXTRA-2: a rota por pontos. Um teste por critério de aceite da spec (os números nos comentários
    /// são os dela), mais o save com a rota marcada, com o grupo no meio de um trecho e com os pontos
    /// mudados na estrada.
    /// </summary>
    public class RouteTests
    {
        static List<int3> RouteOf(EntityManager em, Entity group)
        {
            var list = new List<int3>();
            foreach (TravelStep s in em.GetBuffer<TravelStep>(group)) list.Add(s.Cell);
            return list;
        }

        static List<TravelVia> ViaOf(EntityManager em, Entity group)
        {
            var list = new List<TravelVia>();
            if (em.HasBuffer<TravelVia>(group)) foreach (TravelVia v in em.GetBuffer<TravelVia>(group)) list.Add(v);
            return list;
        }

        /// <summary>Os índices de cada ponto na rota, em ordem (-1: não está).</summary>
        static int[] Indices(List<int3> route, IList<int3> points)
        {
            var at = new int[points.Count];
            int from = 0;
            for (int k = 0; k < points.Count; k++)
            {
                at[k] = -1;
                for (int i = from; i < route.Count; i++) if (route[i].Equals(points[k])) { at[k] = i; from = i; break; }
            }
            return at;
        }

        static Entity SendBy(EntityManager em, List<Entity> members, int3 to, IReadOnlyList<int3> points, out string why,
            TravelFaction faction = TravelFaction.Village, TravelErrand errand = TravelErrand.None)
        {
            Entity group = Entity.Null;
            string no = null;
            bool sent = Routes.With(em, points, () => Hearth.Village.Travel.Send(em, members, to, faction, "o posto", errand, out group, out no));
            why = no;
            return sent ? group : Entity.Null;
        }

        /// <summary>Até o grupo passar de tantos pontos (o primeiro da fila), descansado.</summary>
        static void UntilPassed(TravelWorld w, Entity group, List<Entity> members, int passed, int most = 3000)
        {
            for (int i = 0; i < most && w.Em.Exists(group) && Routes.Passed(w.Em, group) < passed; i++)
            {
                foreach (Entity m in members) w.Rested(m);
                w.Tick();
            }
            Assert.IsTrue(w.Em.Exists(group), "still on the road");
            Assert.GreaterOrEqual(Routes.Passed(w.Em, group), passed, $"past point {passed}");
        }

        // ------------------------------------------------------------------ 1, 2

        /// <summary>Aceite 1: grupo a pé com 2 pontos a 300 blocos: a rota contém as células dos dois
        /// pontos, em ordem crescente de índice.</summary>
        [Test]
        public void TwoPoints_ThreeHundredBlocks_TheRouteHoldsBothInOrder()
        {
            using var r = new RouteWorld("Rota · dois pontos");
            r.W.Village();
            VoxelReader reader = VoxelReader.Create(r.Em);
            Assert.IsTrue(Nav.TryStandNear(ref reader, r.W.Banner.xz + new int2(-2, 0), r.W.Banner.y, 6, out int3 start));
            Entity v = r.W.Villager(start);
            var points = new List<int3> { r.Detour(120), r.Detour(250) };
            Entity group = SendBy(r.Em, new List<Entity> { v }, r.W.FarFeet, points, out string why);
            Assert.AreNotEqual(Entity.Null, group, why);
            List<int3> route = RouteOf(r.Em, group);
            int[] at = Indices(route, points);
            Assert.Greater(at[0], 0, "the first point is on the road");
            Assert.Greater(at[1], at[0], "and the second after it");
            List<TravelVia> via = ViaOf(r.Em, group);
            Assert.AreEqual(2, via.Count);
            Assert.AreEqual(at[0], via[0].Index, "where each point falls is kept");
            Assert.AreEqual(at[1], via[1].Index);
            Assert.AreEqual(r.W.FarFeet, route[route.Count - 1], "to where it goes");
            StringAssert.Contains("ponto 1 de 2", Hearth.Village.Travel.Status(r.Em, v));
        }

        /// <summary>Aceite 2: sem pontos, a rota é a de hoje, célula por célula (o mesmo planejador, o mesmo terreno).</summary>
        [Test]
        public void WithoutPoints_TheRouteIsTodays_CellByCell()
        {
            using var r = new RouteWorld("Rota · sem pontos");
            r.W.Village();
            int3 from = r.W.Along(140);
            var today = new List<int3>();
            Assert.IsTrue(r.W.Travel.RouteOnFoot(from, r.W.FarFeet, today, ladders: true));
            Entity a = r.W.Villager(from, Profession.Worker, 11);
            Entity plain = SendBy(r.Em, new List<Entity> { a }, r.W.FarFeet, null, out string why);
            Assert.AreNotEqual(Entity.Null, plain, why);
            Assert.IsFalse(r.Em.HasBuffer<TravelVia>(plain), "no points");
            CollectionAssert.AreEqual(today, RouteOf(r.Em, plain), "the route of today");
            Entity b = r.W.Villager(from, Profession.Worker, 12);
            Entity empty = SendBy(r.Em, new List<Entity> { b }, r.W.FarFeet, new List<int3>(), out why);
            Assert.AreNotEqual(Entity.Null, empty, why);
            CollectionAssert.AreEqual(today, RouteOf(r.Em, empty), "an empty list is no list");
        }

        // ------------------------------------------------------------------ 3, 4, 5

        /// <summary>Aceite 3: o ponto clicado em água funda vai para o chão de pé mais perto, a até 8
        /// blocos; sem chão, o cursor recusa e diz por quê. O planejador acha o mesmo chão.</summary>
        [Test]
        public void APointInDeepWater_GoesToTheNearestGround_WithinEight_OrIsRefused()
        {
            using var hall = new RouteHall("Rota · água");
            hall.River(30, 49);
            Assert.IsTrue(Routes.Snap(hall.Em, RouteHall.At(37), null, out int3 feet, out string why), why);
            Assert.AreEqual(29, feet.x, "the west bank, eight blocks off");
            Assert.AreEqual(RouteHall.Floor, feet.y);
            Assert.IsFalse(Routes.Snap(hall.Em, RouteHall.At(40), null, out _, out why), "ten blocks of water either way");
            Assert.AreEqual($"sem chão de pé a até {RouteRules.SnapReach} blocos", why);
            Assert.IsFalse(Routes.Snap(hall.Em, RouteHall.At(24), RouteHall.At(20), out _, out why), "too near the one before");
            StringAssert.Contains("a menos de 6 blocos", why);

            // O planejador, longe do cursor, faz o mesmo: o ponto na água vira a margem.
            Entity v = hall.Villager(RouteHall.At(20), 21);
            Entity group = Entity.Null;
            string no = null;
            Assert.IsTrue(Routes.With(hall.Em, new List<int3> { RouteHall.At(36) }, () =>
                Hearth.Village.Travel.Send(hall.Em, new List<Entity> { v }, RouteHall.At(26), TravelFaction.Village, "a margem", TravelErrand.None, out group, out no)), no);
            TravelVia point = ViaOf(hall.Em, group)[0];
            Assert.LessOrEqual(math.cmax(math.abs(point.Cell.xz - RouteHall.At(36).xz)), RouteRules.SnapReach, "within eight");
            Assert.Less(point.Cell.x, 30, "on dry ground");
            Assert.AreEqual(point.Cell, RouteOf(hall.Em, group)[point.Index]);
        }

        /// <summary>Aceite 4: um trecho sem caminho entre os pontos 2 e 3: o grupo não parte e diz qual; a
        /// ficha marca o trecho 2–3 com "sem caminho"; o caminho livre parte com a rota de hoje.</summary>
        [Test]
        public void NoWayBetweenPointsTwoAndThree_TheGroupDoesNotLeave_TheFreeRouteDoes()
        {
            using var r = new RouteWorld("Rota · sem caminho");
            r.W.Village();
            // O ponto 3 numa caixa de pedra fechada no desvio (de pé, mas sem entrada).
            int3 box = r.Detour(230);
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            for (int y = box.y; y <= box.y + CharacterScale.BodyCells; y++)
                if (dx != 0 || dz != 0 || y == box.y + CharacterScale.BodyCells)
                    VoxelWorldBootstrap.RequestEdit(r.Em, new int3(box.x + dx, y, box.z + dz), BlockIds.Stone);
            r.W.Tick();
            int3 from = r.W.Along(140);
            Entity v = r.W.Villager(from);
            var points = new List<int3> { r.Detour(170), r.Detour(200), box };
            Entity group = SendBy(r.Em, new List<Entity> { v }, r.W.FarFeet, points, out string why);
            Assert.AreEqual(Entity.Null, group, "it does not leave");
            Assert.AreEqual("trecho 2–3: sem caminho", why);
            Assert.IsFalse(r.Em.HasComponent<OnJourney>(v));

            var preview = new TravelSystem.RoutePreview();
            int ticket = r.W.Travel.Preview(from, r.W.FarFeet, points, cart: false);
            Assert.AreEqual(RouteAnswer.Found, r.W.Travel.PreviewResult(ticket, preview));
            Assert.AreEqual(4, preview.Stretches.Count);
            Assert.AreEqual(2, preview.Failed, "into the box and out of it");
            Assert.AreEqual("sem caminho", Routes.Why(preview.Stretches[2], cart: false), "the stretch 2–3");
            Assert.AreEqual(0, preview.Stretches[0].Found == 0 ? 1 : 0, "the first stretch is fine");
            Assert.AreEqual("2–3", Routes.StretchName(2, 3));
            Assert.AreNotEqual(0, preview.Stretches[1].Found, "the one before it is fine");
            Assert.IsTrue(preview.FreeFound);

            var today = new List<int3>();
            Assert.IsTrue(r.W.Travel.RouteOnFoot(from, r.W.FarFeet, today, ladders: true));
            Entity free = SendBy(r.Em, new List<Entity> { v }, r.W.FarFeet, null, out why); // "Usar o caminho livre"
            Assert.AreNotEqual(Entity.Null, free, why);
            CollectionAssert.AreEqual(today, RouteOf(r.Em, free), "with the route of today");
        }

        /// <summary>Aceite 5: carroça com um ponto do outro lado de um rio de 2 de fundo, sem ponte: a
        /// CartBarrier "falta ponte" fica na margem desse trecho, e a ficha diz o vão.</summary>
        [Test]
        public void ACartWithAPointOverARiver_MarksTheMissingBridgeOnThatStretch()
        {
            using var hall = new RouteHall("Rota · carroça e rio");
            hall.River(36, 39);
            int3 from = RouteHall.At(20), to = RouteHall.At(30);
            Entity cart = Hearth.Village.Carts.Make(hall.Em, from);
            Entity driver = hall.Villager(from, 22);
            var points = new List<int3> { RouteHall.At(52) };
            string why = null;
            Assert.IsFalse(Routes.With(hall.Em, points, () =>
                Hearth.Village.Carts.Go(hall.Em, cart, to, new List<Entity> { driver }, Entity.Null, TravelErrand.None, "a margem", out _, out why)));
            Assert.AreEqual("trecho saída–1: falta ponte", why);
            using (var q = hall.Em.CreateEntityQuery(typeof(CartBarrier)))
            {
                CartBarrier b = q.GetSingleton<CartBarrier>();
                Assert.IsTrue(b.Bridge, "a bridge is what is missing");
                Assert.AreEqual(35, b.Cell.x, "on the bank of that stretch");
            }
            var preview = new TravelSystem.RoutePreview();
            int ticket = hall.Travel.Preview(from, to, points, cart: true);
            Assert.AreEqual(RouteAnswer.Found, hall.Travel.PreviewResult(ticket, preview));
            Assert.AreEqual("falta ponte · vão de 4", Routes.Why(preview.Stretches[0], cart: true));
            Assert.AreEqual(2, preview.Failed, "there and back over the river");
        }

        // ------------------------------------------------------------------ 6, 7

        /// <summary>Aceite 6: a linha com caminho guardado: 3 viagens seguidas passam pelos mesmos pontos;
        /// apagado o caminho, a quarta usa a rota livre.</summary>
        [Test]
        public void ALineWithAKeptRoute_ThreeTripsPassThePoints_TheFourthIsFree()
        {
            using var hall = new RouteHall("Rota · linha");
            int3 a = RouteHall.At(20), b = RouteHall.At(56);
            int3 p1 = RouteHall.At(30, 0, 18), p2 = RouteHall.At(42, 0, 29);
            Entity town = hall.Em.CreateEntity(typeof(Town), typeof(OutpostRoad));
            hall.Em.SetComponentData(town, new Town { Name = "Vau Claro", Known = true, Location = b.xz, NextTrader = 1e9, NextDay = 1e9, VillageLots = -1 });
            Routes.Keep(hall.Em, town, new List<int3> { p1, p2 });
            Entity cart = Hearth.Village.Carts.Make(hall.Em, a);
            Entity driver = hall.Villager(a, 23);
            for (int trip = 0; trip < 4; trip++)
            {
                if (trip == 3) Routes.Forget(hall.Em, town);
                int3 to = trip % 2 == 0 ? b : a;
                Assert.IsTrue(Hearth.Village.Carts.Go(hall.Em, cart, to, new List<Entity> { driver }, town, TravelErrand.None, "Vau Claro", out Entity group, out string why), why);
                List<int3> route = RouteOf(hall.Em, group);
                // Na volta, os mesmos pontos ao contrário.
                int[] at = Indices(route, trip % 2 == 0 ? new List<int3> { p1, p2 } : new List<int3> { p2, p1 });
                if (trip < 3)
                {
                    Assert.IsTrue(at[0] > 0 && at[1] > at[0], $"trip {trip + 1} by the kept points");
                    Assert.AreEqual(2, ViaOf(hall.Em, group).Count);
                }
                else
                {
                    Assert.IsFalse(hall.Em.HasBuffer<TravelVia>(group), "the fourth: free");
                    Assert.IsFalse(route.Contains(p1) || route.Contains(p2), "not by the points");
                }
                for (int i = 0; i < 1200 && !hall.Em.HasComponent<CartArrived>(cart); i++) { hall.Rest(driver); hall.Tick(); }
                Assert.IsTrue(hall.Em.HasComponent<CartArrived>(cart), $"trip {trip + 1} arrived");
                hall.Em.RemoveComponent<CartArrived>(cart);
                hall.Tick(2);
            }
        }

        /// <summary>A escolha da volta (Felipe, 22/12): a entrega de carroça com a volta mais rápida vai pelos
        /// pontos e volta pela rota livre; sem a escolha, volta pelos mesmos pontos.</summary>
        [Test]
        public void TheReturnChosenFastest_ComesHomeByTheFreeRoute([Values(false, true)] bool fast)
        {
            using var r = new RouteWorld("Rota · volta");
            r.W.Village();
            Entity c = r.W.Villager(r.W.Along(140), Profession.Worker, 71);
            var points = new List<int3> { r.Detour(170), r.Detour(270) };
            Entity group = Entity.Null;
            string why = null;
            Assert.IsTrue(Routes.With(r.Em, points, () =>
                Hearth.Village.Travel.Send(r.Em, new List<Entity> { c }, r.W.Along(290), TravelFaction.Village, "a expedição", TravelErrand.Expedition, out group, out why), fast), why);
            Assert.AreEqual(fast, r.Em.HasComponent<RouteFastReturn>(group));
            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(r.Em)));
            Assert.AreEqual(fast, dto.travel[0].fastReturn, "the choice is saved");
            for (int i = 0; i < 3000 && r.Em.Exists(group) && !r.Em.GetComponentData<TravelGroup>(group).Homeward; i++) { r.W.Rested(c); r.W.Tick(); }
            Assert.IsTrue(r.Em.Exists(group) && r.Em.GetComponentData<TravelGroup>(group).Homeward, "turned for home at the destination");
            float3 at = r.Em.GetComponentData<VillagerBody>(c).Position;
            for (int i = 0; i < 6; i++) { r.W.Rested(c); r.W.Tick(); }
            Assert.LessOrEqual(math.distance(at.xz, r.Em.GetComponentData<VillagerBody>(c).Position.xz), 6 * (VillagerRules.WalkSpeed * TravelWorld.Dt) + math.SQRT2, "nobody jumps");
            TravelGroup t = r.Em.GetComponentData<TravelGroup>(group);
            Assert.IsFalse(t.Replanning || t.Blocked);
            List<int3> home = RouteOf(r.Em, group);
            Assert.AreEqual(r.W.Along(140), t.To, "home, where it left from");
            Assert.AreEqual(!fast, home.Contains(points[0]) && home.Contains(points[1]), fast ? "not by the points" : "by the same points");
            if (fast) Assert.Less(home.Count, 200, "the straight road: 150 blocks, not the way round");
        }

        // O aceite 7 (a volta do ataque pelos mesmos pontos) está em RouteAssaultTests (o salão do ataque).

        // ------------------------------------------------------------------ 8, 9, 10

        /// <summary>Aceite 8 (e regra 14): um fosso cavado no trecho entre os pontos 1 e 2: o grupo
        /// replaneja só até o ponto 2, e do ponto 2 ao fim a rota e os pontos continuam os mesmos.</summary>
        [Test]
        public void ADitchInTheSecondStretch_IsPlannedRoundOnlyToTheNextPoint()
        {
            using var r = new RouteWorld("Rota · fosso");
            r.W.Village();
            Entity v = r.W.Villager(r.W.Along(140));
            var points = new List<int3> { r.Detour(170), r.Detour(220), r.Detour(270) };
            Entity group = SendBy(r.Em, new List<Entity> { v }, r.W.FarFeet, points, out string why);
            Assert.AreNotEqual(Entity.Null, group, why);
            UntilPassed(r.W, group, new List<Entity> { v }, 1);
            List<int3> before = RouteOf(r.Em, group);
            List<TravelVia> was = ViaOf(r.Em, group);
            int tail = TravelSystem.TailOf(r.Em, group);

            // O fosso: três de fundo, atravessando o desvio, só uma faixa livre a leste.
            int z = r.Detour(195).z;
            var ditch = new HashSet<int2>();
            for (int x = r.DetourX - 2; x <= r.DetourX + 1; x++)
            {
                ditch.Add(new int2(x, z));
                for (int y = r.Level - 3; y <= r.Level - 1; y++) VoxelWorldBootstrap.RequestEdit(r.Em, new int3(x, y, z), BlockIds.Air);
            }
            r.W.Tick(8);
            TravelGroup t = r.Em.GetComponentData<TravelGroup>(group);
            Assert.IsFalse(t.Blocked, "a way round the ditch");
            List<int3> after = RouteOf(r.Em, group);
            List<TravelVia> now = ViaOf(r.Em, group);
            Assert.AreEqual(3, now.Count);
            for (int i = 0; i <= tail; i++) Assert.AreEqual(before[i], after[i], "the road walked stays");
            for (int k = 1; k < 3; k++) Assert.AreEqual(points[k], after[now[k].Index], $"point {k + 1} on the new road");
            for (int i = tail; i < now[1].Index; i++) Assert.IsFalse(ditch.Contains(after[i].xz), "round the ditch");
            Assert.AreEqual(before.Count - was[1].Index, after.Count - now[1].Index, "from point 2 on, the same length");
            for (int k = 0; was[1].Index + k < before.Count; k++)
                Assert.AreEqual(before[was[1].Index + k], after[now[1].Index + k], "from point 2 on, the same road");
            Assert.AreEqual(was[2].Index - was[1].Index, now[2].Index - now[1].Index);
        }

        /// <summary>Aceite 9 (regra 13): pontos mudados com o grupo na estrada: a nova rota sai da célula
        /// do último da fila, e nenhum membro muda de lugar mais que um passo num quadro.</summary>
        [Test]
        public void PointsChangedOnTheRoad_TheNewRouteStartsAtTheLastInLine_AndNobodyJumps()
        {
            using var r = new RouteWorld("Rota · mudar na estrada");
            r.W.Village();
            var members = new List<Entity>();
            for (int i = 0; i < 3; i++) members.Add(r.W.Villager(r.W.Along(140), Profession.Worker, (uint)(31 + i)));
            var points = new List<int3> { r.Detour(170), r.Detour(220), r.Detour(270) };
            Entity group = SendBy(r.Em, members, r.W.FarFeet, points, out string why);
            Assert.AreNotEqual(Entity.Null, group, why);
            UntilPassed(r.W, group, members, 1);
            r.W.Tick(6);
            List<int3> before = RouteOf(r.Em, group);
            TravelGroup t = r.Em.GetComponentData<TravelGroup>(group);
            int tail = TravelSystem.TailOf(r.Em, group), lead = (int)t.Progress;
            Assert.Greater(lead, tail, "a line of three on the road");
            var moved = new List<int3> { r.Detour(245) };
            Assert.IsTrue(Routes.Change(r.Em, group, moved, out why), why);

            var last = new Dictionary<Entity, float3>();
            foreach (Entity m in members) last[m] = r.Em.GetComponentData<VillagerBody>(m).Position;
            float most = 0f;
            for (int i = 0; i < 60; i++)
            {
                foreach (Entity m in members) r.W.Rested(m);
                r.W.Tick();
                foreach (Entity m in members)
                {
                    float3 p = r.Em.GetComponentData<VillagerBody>(m).Position;
                    most = math.max(most, math.distance(p.xz, last[m].xz));
                    last[m] = p;
                }
            }
            Assert.LessOrEqual(most, math.SQRT2 + VillagerRules.WalkSpeed * TravelWorld.Dt + 1e-3f, "nobody jumps");
            List<int3> after = RouteOf(r.Em, group);
            for (int i = 0; i <= lead; i++) Assert.AreEqual(before[i], after[i], "the road walked stays");
            int start = lead + (lead - tail);
            Assert.AreEqual(before[tail], after[start], "the new road starts where the last in line stood");
            List<TravelVia> via = ViaOf(r.Em, group);
            int3 newPoint = via[via.Count - 1].Cell;
            Assert.AreEqual(moved[0], newPoint);
            Assert.Greater(via[via.Count - 1].Index, start, "the new point ahead");
            Assert.AreEqual(newPoint, after[via[via.Count - 1].Index]);
            Assert.AreEqual(2, via.Count, "the point passed and the new one");
            Assert.AreEqual(points[0], via[0].Cell);
        }

        /// <summary>Aceite 10: com um trecho conhecido no caminho da rota livre e pontos que o contornam a
        /// mais de 16 blocos, Ambushes.RouteKnown dá falso para a rota por pontos (e verdadeiro para a livre).</summary>
        [Test]
        public void PointsRoundAKnownStretch_TheRouteIsNotKnown()
        {
            using var r = new RouteWorld("Rota · trecho conhecido");
            r.W.Village();
            Ambushes.Known(r.Em).Add(new OrcRoadKnown { Cell = r.W.Along(200), At = r.W.Now });
            Entity a = r.W.Villager(r.W.Along(140), Profession.Worker, 41);
            Entity free = SendBy(r.Em, new List<Entity> { a }, r.W.FarFeet, null, out string why);
            Assert.AreNotEqual(Entity.Null, free, why);
            Assert.IsTrue(Ambushes.RouteKnown(r.Em, r.Em.GetBuffer<TravelStep>(free)), "the free route is known");
            Entity b = r.W.Villager(r.W.Along(140), Profession.Worker, 42);
            Entity round = SendBy(r.Em, new List<Entity> { b }, r.W.FarFeet, new List<int3> { r.Detour(170), r.Detour(270) }, out why);
            Assert.AreNotEqual(Entity.Null, round, why);
            Assert.IsFalse(Ambushes.RouteKnown(r.Em, r.Em.GetBuffer<TravelStep>(round)), "the points keep it more than 16 away");
            var preview = new TravelSystem.RoutePreview();
            int ticket = r.W.Travel.Preview(r.W.Along(140), r.W.FarFeet, new List<int3> { r.Detour(170), r.Detour(270) }, cart: false);
            Assert.AreEqual(RouteAnswer.Found, r.W.Travel.PreviewResult(ticket, preview));
            Assert.IsTrue(preview.FreeKnown, "the sheet warns of the free route");
            Assert.IsFalse(preview.Known.Contains(true), "and not of the points");
            Assert.Greater(preview.Seconds, preview.FreeSeconds, "the way round takes longer");
        }

        // ------------------------------------------------------------------ 11, 12

        /// <summary>Aceite 11: as toras da escada de três trechos são somadas antes de partir. Faltando
        /// uma, o grupo não parte e diz "falta 1 tora para a escada".</summary>
        [Test]
        public void LadderLogsOfThreeStretches_AreAdded_OneShortAndItDoesNotLeave()
        {
            using var hall = new RouteHall("Rota · escadas");
            // Três degraus de 3 de altura atravessando o salão: um em cada trecho.
            for (int k = 1; k <= 3; k++) hall.Fill(new int3(16 + 8 * k, RouteHall.Floor, RouteHall.MinZ), new int3(RouteHall.MaxX, RouteHall.Floor + 3 * k - 1, RouteHall.MaxZ), BlockIds.Stone);
            int3 from = RouteHall.At(20), p1 = RouteHall.At(28, 3), p2 = RouteHall.At(36, 6), to = RouteHall.At(44, 9);
            Entity v = hall.Villager(from, 24);
            StockpileOps.Deposit(hall.Em.GetBuffer<StockpileSlot>(hall.Pile), Item.Log, 2);
            var points = new List<int3> { p1, p2 };
            string why = null;
            Assert.IsFalse(Routes.With(hall.Em, points, () =>
                Hearth.Village.Travel.Send(hall.Em, new List<Entity> { v }, to, TravelFaction.Village, "o alto", TravelErrand.None, out _, out why)));
            Assert.AreEqual("falta 1 tora para a escada", why);
            var preview = new TravelSystem.RoutePreview();
            int ticket = hall.Travel.Preview(from, to, points, cart: false);
            Assert.AreEqual(RouteAnswer.Found, hall.Travel.PreviewResult(ticket, preview));
            Assert.AreEqual(3, preview.Logs, "a log in each stretch");
            foreach (RouteStretch s in preview.Stretches) Assert.AreEqual(1, s.Logs);
            StockpileOps.Deposit(hall.Em.GetBuffer<StockpileSlot>(hall.Pile), Item.Log, 1);
            Entity group = Entity.Null;
            Assert.IsTrue(Routes.With(hall.Em, points, () =>
                Hearth.Village.Travel.Send(hall.Em, new List<Entity> { v }, to, TravelFaction.Village, "o alto", TravelErrand.None, out group, out why)), why);
            // Lacuna M-003: as três ficam reservadas, e quem vai as busca na pilha antes da estrada.
            Assert.AreEqual(3, TravelPacks.Pending(hall.Em, Item.Log), "three logs reserved");
            Assert.AreEqual(0, hall.Em.GetComponentData<Carrying>(v).Count, "none in hand yet");
            for (int i = 0; i < 1200 && TravelPacks.Packing(hall.Em, group, v); i++)
            {
                hall.Rest(v);
                hall.Tick();
            }
            Assert.IsFalse(TravelPacks.Packing(hall.Em, group, v), "fetched them");
            Carrying hand = hall.Em.GetComponentData<Carrying>(v);
            Assert.AreEqual(Item.Log, hand.Item);
            Assert.AreEqual(3, hand.Count, "three logs carried");
        }

        /// <summary>Aceite 12: a expedição com pontos: as regiões por onde os pontos passam ficam conhecidas na volta.</summary>
        [Test]
        public void AnExpeditionByPoints_MapsTheRegionsOfThePoints()
        {
            using var r = new RouteWorld("Rota · expedição");
            r.W.Village();
            VoxelReader reader = VoxelReader.Create(r.Em);
            Assert.IsTrue(Nav.TryStandNear(ref reader, r.W.Banner.xz + new int2(-2, 0), r.W.Banner.y, 6, out int3 at));
            Entity c = r.W.Villager(at, Profession.Cartographer);
            Entity colony = Colony.Ensure(r.Em);
            var points = new List<int3> { r.Detour(150), r.Detour(250) };
            int2 east = Regions.Of(points[0].xz);
            Assert.AreNotEqual(Regions.Of(r.W.Along(150).xz).x, east.x, "the detour is in another column of regions");
            Assert.IsFalse(Journeys.Known(r.Em, colony, east));
            string why = null;
            JourneyRules.ForceDanger = false; // sem perigo no caminho: o cartógrafo volta
            try
            {
            Assert.IsTrue(Routes.With(r.Em, points, () => Journeys.Send(r.Em, c, new int2(0, -1), r.W.FarFeet, out why)), why);
            for (int i = 0; i < 12000; i++)
            {
                r.W.Rested(c);
                r.W.Tick();
                using var q = r.Em.CreateEntityQuery(typeof(ExpeditionParty));
                if (q.IsEmpty) break; // a expedição acabou (em casa)
                ExpeditionParty e = q.GetSingleton<ExpeditionParty>();
                if (e.ExploreUntil > 0 && r.W.Now < e.ExploreUntil - 1) r.W.SetNow(e.ExploreUntil - 0.5);
            }
            }
            finally { JourneyRules.ForceDanger = null; }
            Assert.IsFalse(r.Em.HasComponent<OnJourney>(c), "back home");
            Assert.IsTrue(Journeys.Known(r.Em, colony, Regions.Of(points[0].xz)), "the region of point 1 is on the map");
            Assert.IsTrue(Journeys.Known(r.Em, colony, Regions.Of(points[1].xz)), "and of point 2");
        }

        // ------------------------------------------------------------------ 13: o save

        /// <summary>Aceite 13: ida e volta no save: o grupo no trecho 2 de 4, o grupo com os pontos
        /// mudados na estrada (replanejando), a linha com caminho guardado. (A ronda com miliciano
        /// convocado: RouteAssaultTests.Patrols_.)</summary>
        [Test]
        public void ARouteByPoints_GoesThroughTheSave_MidStretch_Replanning_AndKeptOnALine()
        {
            using var r = new RouteWorld("Rota · save");
            r.W.Village();
            var points = new List<int3> { r.Detour(170), r.Detour(220), r.Detour(270) };
            Entity a = r.W.Villager(r.W.Along(140), Profession.Worker, 51);
            Entity going = SendBy(r.Em, new List<Entity> { a }, r.W.FarFeet, points, out string why);
            Assert.AreNotEqual(Entity.Null, going, why);
            UntilPassed(r.W, going, new List<Entity> { a }, 1);
            r.W.Tick(4);
            Assert.AreEqual(1, Routes.Passed(r.Em, going), "in the stretch 2 of 4");
            Entity b = r.W.Villager(r.W.Along(141), Profession.Worker, 52);
            Entity changed = SendBy(r.Em, new List<Entity> { b }, r.W.FarFeet, points, out why);
            Assert.AreNotEqual(Entity.Null, changed, why);
            r.W.Tick(8);
            int3 moved = r.Detour(245);
            Assert.IsTrue(Routes.Change(r.Em, changed, new List<int3> { moved }, out why), why);
            Assert.IsTrue(r.Em.GetComponentData<TravelGroup>(changed).Replanning, "waiting for the new road");
            Entity town = r.Em.CreateEntity(typeof(Town), typeof(OutpostRoad));
            r.Em.SetComponentData(town, new Town { Name = "Vau Claro", Known = true, Location = r.W.FarFeet.xz, NextTrader = 1e9, NextDay = 1e9, VillageLots = -1 });
            Routes.Keep(r.Em, town, new List<int3> { r.Detour(100), r.Detour(200) });

            int idA = r.Em.GetComponentData<Villager>(a).Id, idB = r.Em.GetComponentData<Villager>(b).Id;
            List<TravelVia> viaA = ViaOf(r.Em, going);
            float progressA = r.Em.GetComponentData<TravelGroup>(going).Progress;
            int stepsA = r.Em.GetBuffer<TravelStep>(going).Length;
            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(r.Em)));

            using var back = new RouteWorld("Rota · save, carregado");
            GameSave.RestoreColony(back.Em, dto);
            Colony.SetClock(back.Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            EntityManager em = back.Em;
            Entity a2 = ColonyLog.Find(em, idA), b2 = ColonyLog.Find(em, idB);
            Entity going2 = em.GetComponentData<OnJourney>(a2).Group, changed2 = em.GetComponentData<OnJourney>(b2).Group;
            Assert.AreEqual(progressA, em.GetComponentData<TravelGroup>(going2).Progress, 1e-4f);
            Assert.AreEqual(stepsA, em.GetBuffer<TravelStep>(going2).Length);
            List<TravelVia> viaA2 = ViaOf(em, going2);
            Assert.AreEqual(viaA.Count, viaA2.Count);
            for (int k = 0; k < viaA.Count; k++)
            {
                Assert.AreEqual(viaA[k].Cell, viaA2[k].Cell, "the same points");
                Assert.AreEqual(viaA[k].Index, viaA2[k].Index, "where each falls");
            }
            Assert.AreEqual(1, Routes.Passed(em, going2), "still in the stretch 2");
            Assert.IsTrue(em.GetComponentData<TravelGroup>(changed2).Replanning, "still waiting for the new road");
            Entity town2 = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(Town)))
            using (var towns = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in towns) if (em.GetComponentData<Town>(e).Name.ToString() == "Vau Claro") town2 = e;
            Assert.AreNotEqual(Entity.Null, town2);
            var kept = new List<int3>();
            Routes.Kept(em, town2, kept);
            CollectionAssert.AreEqual(new List<int3> { r.Detour(100), r.Detour(200) }, kept, "the line keeps its route");

            for (int i = 0; i < 600 && Routes.Passed(em, going2) < 2; i++)
            {
                back.W.Rested(a2);
                back.W.Rested(b2);
                back.W.Tick();
            }
            Assert.AreEqual(2, Routes.Passed(em, going2), "and walks on to point 2");
            TravelGroup t = em.GetComponentData<TravelGroup>(changed2);
            Assert.IsFalse(t.Replanning, "the new road came");
            List<TravelVia> viaB = ViaOf(em, changed2);
            Assert.AreEqual(moved, viaB[viaB.Count - 1].Cell);
            Assert.AreEqual(moved, em.GetBuffer<TravelStep>(changed2)[viaB[viaB.Count - 1].Index].Cell, "by the point changed on the road");
        }

        // ------------------------------------------------------------------ 16

        /// <summary>Aceite 16: um grupo orc e uma caravana vizinha nunca têm pontos e planejam como hoje.</summary>
        [Test]
        public void OrcsAndNeighbours_NeverGetPoints()
        {
            using var r = new RouteWorld("Rota · orcs e vizinhos");
            r.W.Village();
            var points = new List<int3> { r.Detour(170), r.Detour(270) };
            Entity orc = r.W.Raids.Spawn(r.W.Along(200), RaiderKind.Raider);
            var today = new List<int3>();
            Assert.IsTrue(r.W.Travel.RouteOnFoot(r.W.Along(200), r.W.Along(140), today, climb: true));
            Entity band = SendBy(r.Em, new List<Entity> { orc }, r.W.Along(140), points, out string why, TravelFaction.Orcs, TravelErrand.None);
            Assert.AreNotEqual(Entity.Null, band, why);
            Assert.IsFalse(r.Em.HasBuffer<TravelVia>(band), "no points for orcs");
            CollectionAssert.AreEqual(today, RouteOf(r.Em, band), "planned as today");
            Entity folk = r.W.Villager(r.W.Along(150), Profession.Worker, 61);
            Assert.IsTrue(r.W.Travel.RouteOnFoot(r.W.Along(150), r.W.FarFeet, today, ladders: true));
            Entity caravan = SendBy(r.Em, new List<Entity> { folk }, r.W.FarFeet, points, out why, TravelFaction.Neighbour, TravelErrand.None);
            Assert.AreNotEqual(Entity.Null, caravan, why);
            Assert.IsFalse(r.Em.HasBuffer<TravelVia>(caravan), "nor for neighbours");
            CollectionAssert.AreEqual(today, RouteOf(r.Em, caravan));
        }
    }

    /// <summary>EXTRA-2, aceite 14 (o grupo desempenho): planejar 8 trechos de 300 blocos não segura o quadro.</summary>
    public class RoutePerformanceTests
    {
        [Test]
        public void EightStretchesOfThreeHundred_DoNotHoldTheFrame()
        {
            using var w = new TravelWorld("Rota · desempenho");
            w.Village();
            int3 near = w.Along(2), far = w.Along(298);
            var points = new List<int3> { far, near, far, near, far, near, far };

            // O custo da busca em si: a rota de 8 trechos planejada aqui e agora (PlanAtOnce).
            double viaMs = 0, freeMs = 0;
            for (int run = 0; run < 3; run++)
            {
                Entity v = w.Villager(w.Along(140), Profession.Worker, (uint)(70 + run));
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Entity group = Entity.Null;
                string why = null;
                Assert.IsTrue(Routes.With(w.Em, points, () => Hearth.Village.Travel.Send(w.Em, new List<Entity> { v }, w.Along(10), TravelFaction.Village, "medida", TravelErrand.None, out group, out why)), why);
                double ms = clock.Elapsed.TotalMilliseconds;
                viaMs = run == 0 ? ms : math.min(viaMs, ms);
                Assert.Greater(w.Em.GetBuffer<TravelStep>(group).Length, 7 * 290, "eight stretches of about 300");
                w.Em.DestroyEntity(group);
                w.Em.RemoveComponent<OnJourney>(v);
                Entity u = w.Villager(w.Along(140), Profession.Worker, (uint)(80 + run));
                clock.Restart();
                Assert.IsTrue(Hearth.Village.Travel.Send(w.Em, new List<Entity> { u }, w.Along(299), TravelFaction.Village, "medida", TravelErrand.None, out Entity plain, out why), why);
                ms = clock.Elapsed.TotalMilliseconds;
                freeMs = run == 0 ? ms : math.min(freeMs, ms);
                w.Em.DestroyEntity(plain);
                w.Em.RemoveComponent<OnJourney>(u);
            }

            // O quadro: com o plano em segundo plano, o pior quadro do TravelSystem.
            w.Travel.PlanAtOnce = false;
            double worstVia = double.MaxValue, worstFree = double.MaxValue;
            for (int run = 0; run < 3; run++)
            {
                worstFree = math.min(worstFree, Worst(w, null, w.Along(299), (uint)(90 + run)));
                worstVia = math.min(worstVia, Worst(w, points, w.Along(10), (uint)(95 + run)));
            }
            Debug.Log($"[Medida] EXTRA-2: rota de 8 trechos (~2 400 blocos) planejada em {viaMs:0.0} ms; a livre de 160 blocos em {freeMs:0.0} ms. "
                + $"Pior quadro do TravelSystem com o plano em segundo plano: {worstVia:0.00} ms com os pontos, {worstFree:0.00} ms sem.");
            Assert.Less(worstVia, worstFree + 1.0, "the points do not hold the frame");
        }

        /// <summary>Manda um grupo, espera o plano chegar (em segundo plano) e devolve o pior quadro.</summary>
        static double Worst(TravelWorld w, List<int3> points, int3 to, uint look)
        {
            Entity v = w.Villager(w.Along(140), Profession.Worker, look);
            w.Travel.WorstFrameMs = 0;
            Entity group = Entity.Null;
            string why = null;
            Assert.IsTrue(Routes.With(w.Em, points, () => Hearth.Village.Travel.Send(w.Em, new List<Entity> { v }, to, TravelFaction.Village, "medida", TravelErrand.None, out group, out why)), why);
            for (int i = 0; i < 4000 && w.Em.Exists(group) && w.Em.GetComponentData<TravelGroup>(group).State == TravelState.Planning; i++)
            {
                w.Rested(v);
                w.Tick();
                if (w.Em.GetComponentData<TravelGroup>(group).State == TravelState.Planning) System.Threading.Thread.Sleep(2);
            }
            Assert.AreNotEqual(TravelState.Planning, w.Em.GetComponentData<TravelGroup>(group).State, "planned");
            double worst = w.Travel.WorstFrameMs;
            w.Em.DestroyEntity(group);
            w.Em.RemoveComponent<OnJourney>(v);
            return worst;
        }
    }
}
