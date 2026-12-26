using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// EXTRA-4 na tela, no jogo de verdade: o minimapa nas duas escalas, recolhido e com ficha aberta, o mapa
    /// grande, os pinos em cada estado, Seguir e as escolhas de Chamar de volta. Cada teste confere o
    /// comportamento e deixa as capturas para olhar.
    /// </summary>
    public class MapScreenTests
    {
        RenderTexture _scene, _ui;
        static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;
        static GameUI Ui => GameUI.Instance;
        static VisualElement Root => GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
        static CameraRig Rig => Camera.main.GetComponent<CameraRig>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameSettings.MiniOpen = true;
            GameSettings.MiniFar = false;
            GameSettings.MapLayers = MapLayers.All;
            GameBootstrap.AutoStartSeed = null;
            if (_scene != null) _scene.Release();
            if (_ui != null) _ui.Release();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) UnityEngine.Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        IEnumerator Begin()
        {
            GameSettings.MiniOpen = true;
            GameSettings.MiniFar = false;
            GameSettings.MapLayers = MapLayers.All;
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Screen(1600, 900);
            DevControls.SetHour(10f);
            GuideState guide = Guides.Of(Em);
            guide.TutorialDismissed = true;
            Guides.Set(Em, guide);
            yield return Frames(20);
        }

        void Screen(int w, int h)
        {
            if (_scene != null) _scene.Release();
            if (_ui != null) _ui.Release();
            _scene = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            _ui = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            Ui.RenderTo(_ui);
        }

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        /// <summary>Até a pintura pôr em dia o que a câmera carregou por aqui.</summary>
        static IEnumerator Painted()
        {
            MapPaintSystem paint = Em.World.GetExistingSystemManaged<MapPaintSystem>();
            int quiet = 0;
            for (int i = 0; i < 1500 && quiet < 30; i++) { quiet = paint.Waiting == 0 ? quiet + 1 : 0; yield return null; }
            yield return new WaitForSecondsRealtime(0.7f);
        }

        static int3 Banner => Em.GetComponentData<ColonyBanner>(Colony.Ensure(Em)).Cell;

        static List<Entity> People()
        {
            var people = new List<Entity>();
            using var q = Em.CreateEntityQuery(typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all) if (!Em.GetComponentData<Villager>(v).IsTrader) people.Add(v);
            return people;
        }

        static void Rest()
        {
            foreach (Entity v in People())
            {
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = n.Energy = 1f;
                if (!Em.HasComponent<KnockedOut>(v)) n.Health = 1f;
                Em.SetComponentData(v, n);
            }
        }

        /// <summary>Um destino a que a carroça chega, a uns tantos blocos da vila, em qualquer rumo.</summary>
        static bool CartWay(int3 from, float least, out int3 to, List<int3> route)
        {
            TravelSystem travel = Em.World.GetExistingSystemManaged<TravelSystem>();
            TerrainContext context = VoxelWorldBootstrap.TerrainContextOf(Em);
            foreach (float far in new[] { 170f, 130f, 210f })
                for (int k = 0; k < 12; k++)
                {
                    float a = k * math.PI / 6f;
                    int2 xz = from.xz + (int2)(new float2(math.cos(a), math.sin(a)) * far);
                    TerrainColumn c = TerrainGenerator.Column(xz.x, xz.y, context);
                    if (c.HasWater) continue;
                    to = new int3(xz.x, c.Surface + 1, xz.y);
                    if (travel.CartRouteNow(from, to, route) && route.Count > least) return true;
                }
            to = default;
            return false;
        }

        /// <summary>Mais gente na vila, junto do estandarte.</summary>
        static void MorePeople(int count)
        {
            VoxelReader reader = VoxelReader.Create(Em);
            for (int i = 0; i < count; i++)
                if (Nav.TryStandNear(ref reader, Banner.xz + new int2(3 + i, 3), Banner.y, 6, out int3 at))
                    ColonySetup.SpawnVillager(Em, "Viajante " + (i + 1), at, Profession.Worker, (uint)(50 + i));
        }

        static void Progress(Entity g, float share)
        {
            TravelGroup t = Em.GetComponentData<TravelGroup>(g);
            t.Progress = (Em.GetBuffer<TravelStep>(g).Length - 1) * share;
            Em.SetComponentData(g, t);
        }

        static IEnumerator OnTheRoad(Entity g)
        {
            GameSpeed.Set(Em, 3f);
            for (int i = 0; i < 6000; i++)
            {
                bool all = Em.Exists(g) && Em.GetComponentData<TravelGroup>(g).State != TravelState.Planning;
                if (all) foreach (TravelMember m in Em.GetBuffer<TravelMember>(g)) all &= m.Stage == TravelStage.OnRoad;
                if (all) break;
                if (i % 60 == 0) Rest();
                yield return null;
            }
            Assert.IsTrue(Em.Exists(g), "the group stands");
            foreach (TravelMember m in Em.GetBuffer<TravelMember>(g)) Assert.AreEqual(TravelStage.OnRoad, m.Stage, "on the road");
            GameSpeed.Set(Em, 0f);
        }

        /// <summary>A carroça com um condutor na estrada, já a tanto do caminho, e o jogo em pausa.</summary>
        IEnumerator CartOut(float share, Entity[] into, int people = 1)
        {
            Em.World.GetExistingSystemManaged<TravelSystem>().PlanAtOnce = true;
            var route = new List<int3>();
            int3 from = Carts.ParkingSpot(Em);
            Assert.IsTrue(CartWay(from, 100f, out int3 to, route), "a cart road somewhere");
            Entity cart = Carts.Make(Em, from);
            Carts.Put(Em, cart, Item.Bread, 60);
            Carts.Put(Em, cart, Item.Log, 25);
            Assert.IsTrue(Carts.Go(Em, cart, to, People().GetRange(0, people), Entity.Null, TravelErrand.None, "a ponta", out Entity g, out string why), why);
            yield return OnTheRoad(g);
            Progress(g, share);
            into[0] = g;
            into[1] = cart;
        }

        IEnumerator Capture(string fileName)
        {
            yield return Frames(4);
            Texture2D scene = Read(_scene), ui = Read(_ui);
            Color[] a = scene.GetPixels(), b = ui.GetPixels();
            for (int i = 0; i < a.Length; i++) a[i] = Color.Lerp(a[i], new Color(b[i].r, b[i].g, b[i].b, 1f), b[i].a);
            scene.SetPixels(a);
            scene.Apply();
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, fileName), scene.EncodeToPNG());
            UnityEngine.Object.Destroy(scene);
            UnityEngine.Object.Destroy(ui);
        }

        static Texture2D Read(RenderTexture rt)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            RenderTexture.active = previous;
            return t;
        }

        static bool Shown(VisualElement e) => e != null && e.panel != null && e.resolvedStyle.display != DisplayStyle.None;

        static void Click(VisualElement e)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = e;
            e.SendEvent(submit);
        }

        static void ClickOn(VisualElement e)
        {
            using ClickEvent click = ClickEvent.GetPooled();
            click.target = e;
            e.SendEvent(click);
        }

        /// <summary>O minimapa inteiro na tela, sem cobrir nenhum estandarte nem a ficha.</summary>
        static void InPlace(string where)
        {
            Rect mini = Ui.Minimapa.worldBound, screen = Root.worldBound;
            Assert.GreaterOrEqual(mini.xMin, 0f, where);
            Assert.LessOrEqual(mini.xMax, screen.xMax + 0.5f, where);
            Assert.LessOrEqual(mini.yMax, screen.yMax + 0.5f, where);
            foreach (string id in new[] { "cidade", "moradores", "construir", "colocar", "colher", "zonas", "oficios", "defesa", "vizinhos", "diario" })
                Assert.IsFalse(Ui.EstandarteDe(id).worldBound.Overlaps(mini), $"{where}: over the banner {id}");
            VisualElement sheet = Root.Q("grupo-ficha");
            if (Shown(sheet)) Assert.IsFalse(sheet.worldBound.Overlaps(mini), $"{where}: over the sheet");
            Assert.IsFalse(Root.Q("relogio").worldBound.Overlaps(mini), $"{where}: over the clock");
        }

        // ------------------------------------------------------------------ os testes

        /// <summary>Aceite 1 e 2: o minimapa nas duas escalas, pintado só onde a câmera passou; X recolhe e abre, e a
        /// escolha sobrevive a fechar o jogo; um clique leva a câmera, dois abrem o mapa ali. Aceite 15: o custo.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Minimap_TwoScales_Folded_AndItsClicks()
        {
            yield return Begin();
            yield return Painted();
            MapPaintSystem paint = Em.World.GetExistingSystemManaged<MapPaintSystem>();
            Assert.AreNotEqual(0, paint.At(Banner.xz), "where the camera is, painted");
            Assert.AreEqual(0, paint.At(Banner.xz + new int2(400, 0)), "far away, covered");
            InPlace("1600");
            yield return Capture("mapa-mini-perto.png");
            Ui.MinimapaEscala(true);
            yield return Frames(6);
            yield return Capture("mapa-mini-longe.png");
            foreach ((int w, int h) in new[] { (1280, 720), (1920, 1080), (1280, 960) })
            {
                Screen(w, h);
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Frames(6);
                InPlace($"{w} × {h}");
                yield return Capture($"mapa-mini-{w}x{h}.png");
            }
            Screen(1600, 900);
            yield return new WaitForSecondsRealtime(0.8f);

            Ui.RecolherMinimapa();
            yield return Frames(6);
            Assert.IsFalse(Shown(Root.Q("minimapa-vista")), "folded");
            GameSettings.Reload();
            Assert.IsFalse(GameSettings.MiniOpen, "and it stays so when the game is opened again");
            Assert.IsTrue(GameSettings.MiniFar, "with its scale");
            yield return Capture("mapa-mini-recolhido.png");
            Ui.RecolherMinimapa();
            Ui.MinimapaEscala(false);
            yield return Frames(6);
            Assert.IsTrue(Shown(Root.Q("minimapa-vista")));
            Assert.AreEqual("X", KeyBindings.Label(GameAction.Minimap));

            // A câmera anda: o que ela desenha entra na pintura, e o trapézio gira com ela.
            Vector3 before = Rig.Focus;
            Ui.ClicarMinimapa(new Vector2(170f, 60f), 1);
            yield return Frames(4);
            Assert.AreEqual(before.x + 140f, Rig.Focus.x, 3f, "70 points to the right: 140 blocks east");
            Assert.AreEqual(before.z + 80f, Rig.Focus.z, 3f, "40 up: 80 north");
            Rig.SetView(20f, 40f, 90f);
            yield return Painted();
            Assert.AreNotEqual(0, paint.At((int2)math.floor(new float2(Rig.Focus.x, Rig.Focus.z))), "the camera went there: painted");
            yield return Capture("mapa-mini-andou.png");
            Ui.ClicarMinimapa(new Vector2(100f, 100f), 2);
            yield return Frames(8);
            Assert.IsNotNull(Root.Q("mapa-grande"), "two clicks: the big map");
            Assert.IsFalse(Shown(Root.Q("minimapa-vista")), "a window open: the minimap folds");
            Assert.IsTrue(GameSettings.MiniOpen, "without changing the choice");
            yield return Capture("mapa-grande-duplo-clique.png");
            Ui.CloseWindow();
            yield return Frames(4);
            Assert.IsTrue(Shown(Root.Q("minimapa-vista")), "closed: it opens again");

            // O custo por quadro, com a câmera parada e andando.
            yield return Frames(30);
            GameUI.MapaMs = 0;
            GameUI.MapaQuadros = 0;
            for (int i = 0; i < 300; i++) yield return null;
            double still = GameUI.MapaMs / GameUI.MapaQuadros;
            GameUI.MapaMs = 0;
            GameUI.MapaQuadros = 0;
            Vector3 at = Rig.Focus;
            for (int i = 0; i < 300; i++) { Rig.JumpTo(at + new Vector3(i * 0.5f, 0, 0)); yield return null; }
            Debug.Log($"[Medida] EXTRA-4: minimapa e pinos por quadro: {still:0.000} ms parado, {GameUI.MapaMs / GameUI.MapaQuadros:0.000} ms com a câmera andando");
            Assert.Less(still, 0.2, "ms a frame, on average");
            Assert.Less(GameUI.MapaMs / GameUI.MapaQuadros, 0.3, "with the camera moving all the time");
        }

        /// <summary>Aceite 3, 4, 6 e 11: a carroça na estrada com o pino, a rota e a ficha; Seguir até mexer na câmera; os
        /// pinos em cada estado; a carroça deixada fora; e o mapa grande nas duas vistas, com as camadas.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator GroupsOnTheMap_TheirPinsAndSheet_AndTheBigMap()
        {
            yield return Begin();
            // Um pouco do mundo visto em volta.
            foreach (int2 d in new[] { new int2(120, 0), new int2(0, 120), new int2(-120, 0), new int2(0, -120) })
            {
                Rig.JumpTo(new Vector3(Banner.x + d.x, Banner.y, Banner.z + d.y));
                yield return Painted();
            }
            var made = new Entity[2];
            yield return CartOut(0.45f, made, people: 2);
            Entity g = made[0], cart = made[1];
            int3 lead = Em.GetBuffer<TravelStep>(g)[(int)Em.GetComponentData<TravelGroup>(g).Progress].Cell;
            Rig.JumpTo(new Vector3(lead.x, lead.y, lead.z));
            yield return Painted();
            MapPin? pin = null;
            foreach (MapPin p in Ui.Marcas) if (p.Target == g) pin = p;
            Assert.IsTrue(pin.HasValue, "a pin for the cart");
            Assert.Less(math.distance(pin.Value.At.xz, ((float3)lead).xz), 8f);

            Ui.AbrirGrupo(g);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Frames(6);
            Assert.IsTrue(Shown(Root.Q("grupo-ficha")), "the group's sheet");
            InPlace("with the sheet open");
            Assert.Less(Ui.Minimapa.worldBound.yMax, Root.Q("grupo-ficha").worldBound.yMin + 1f, "above it");
            Assert.LessOrEqual(Root.Q("grupo-ficha").worldBound.yMax, Root.worldBound.yMax - GameUI.BaseLivre + 1f, "the sheet over the bar");
            yield return Capture("mapa-ficha-carroca.png");

            // Na ficha de quem viaja: ver o grupo e chamar de volta.
            Ui.OpenSheet(Em.GetComponentData<TravelCart>(g).Driver);
            yield return new WaitForSecondsRealtime(0.8f);
            Assert.IsNotNull(Root.Q("ver-grupo"), "the traveller's sheet leads to the group");
            Assert.IsTrue(Root.Q("ficha-chamar").enabledSelf, "and calls it back");
            yield return Capture("mapa-ficha-de-quem-viaja.png");
            Click(Root.Q<Button>("ver-grupo"));
            yield return new WaitForSecondsRealtime(0.8f);
            Assert.IsTrue(Shown(Root.Q("grupo-ficha")), "back at the group's sheet");

            // Seguir: a câmera vai com ele até o jogador a mover.
            Click(Root.Q<Button>("grupo-seguir"));
            Progress(g, 0.6f);
            yield return Frames(90);
            float3 now = MapPins.PlaceOf(Em, g, Em.GetComponentData<TravelGroup>(g));
            Assert.Less(math.distance(new float2(Rig.Focus.x, Rig.Focus.z), now.xz), 6f, "the camera is on it");
            Ui.ClicarMinimapa(new Vector2(20f, 20f), 1);
            yield return Frames(4);
            Assert.IsNull(Rig.Follow, "moved: it lets go");
            Ui.CloseWindow();
            Assert.IsFalse(Shown(Root.Q("grupo-ficha")), "Esc closes the sheet");

            // Os outros: um a pé em cada estado, em pontos da mesma rota.
            TravelSystem travel = Em.World.GetExistingSystemManaged<TravelSystem>();
            MorePeople(5);
            List<Entity> people = People().FindAll(v => !Em.HasComponent<OnJourney>(v));
            var road = new List<int3>();
            foreach (TravelStep s in Em.GetBuffer<TravelStep>(g)) road.Add(s.Cell);
            var states = new (float Share, string Word, Func<TravelGroup, TravelGroup> Change)[]
            {
                (0.15f, "dormindo", t => { t.Asleep = true; t.State = TravelState.Stopped; return t; }),
                (0.3f, "voltando", t => { t.Homeward = true; return t; }),
                (0.8f, "caminho cortado", t => { t.Blocked = true; t.State = TravelState.Stopped; return t; }),
                (0.95f, "comendo", t => { t.MealUntil = 1e9; t.State = TravelState.Stopped; return t; }),
            };
            var groups = new List<Entity>();
            for (int i = 0; i < states.Length && i < people.Count; i++)
            {
                Assert.IsTrue(Hearth.Village.Travel.Send(Em, new List<Entity> { people[i] }, road[road.Count - 1], TravelFaction.Village, "a ponta",
                    i == 1 ? TravelErrand.Expedition : i == 2 ? TravelErrand.Help : TravelErrand.None, out Entity one, out string why), why);
                groups.Add(one);
            }
            foreach (Entity one in groups) yield return OnTheRoad(one);
            Assert.AreEqual(states.Length, groups.Count, "people enough for the states");
            for (int i = 0; i < groups.Count; i++)
            {
                Progress(groups[i], states[i].Share);
                Em.SetComponentData(groups[i], states[i].Change(Em.GetComponentData<TravelGroup>(groups[i])));
            }
            Progress(g, 0.6f);
            // Uma carroça deixada no mato, um bando orc visto há pouco, uma vila vizinha conhecida, o trecho conhecido.
            Entity left = Carts.Make(Em, road[road.Count - 2] + new int3(30, 0, 25));
            Carts.Put(Em, left, Item.Stone, 14 * OutpostRules.StackSize);
            Ambushes.Know(Em, road[(int)(road.Count * 0.7f)], 0);
            using (var q = Em.CreateEntityQuery(typeof(Town)))
            using (var towns = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in towns) { Town t = Em.GetComponentData<Town>(e); t.Known = true; Em.SetComponentData(e, t); }
            RaidSystem raids = Em.World.GetExistingSystemManaged<RaidSystem>();
            Entity orc = raids.Spawn(road[road.Count - 1] + new int3(0, 0, 0), RaiderKind.Raider);
            MapSeen.Set(Em, Colony.Ensure(Em), new MapSeen { Cell = road[road.Count / 2] + new int3(25, 0, -20), At = Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds, People = 3 });

            Rig.JumpTo(new Vector3(road[road.Count / 2].x, road[road.Count / 2].y, road[road.Count / 2].z));
            Ui.MinimapaEscala(true);
            yield return Painted();
            yield return Capture("mapa-mini-pinos-longe.png");
            Ui.MinimapaEscala(false);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Capture("mapa-mini-pinos-perto.png");
            for (int i = 0; i < groups.Count; i++)
                foreach (MapPin p in Ui.Marcas) if (p.Target == groups[i]) Assert.AreEqual(states[i].Word, MapPins.StateName(p.State, p.Stop));

            // O mapa grande: a grade de regiões, a pintura aproximada, um grupo escolhido, e uma camada desligada.
            Ui.SelectTab("Mapa");
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Capture("mapa-grande-regioes.png");
            float2 middle = ((float3)road[road.Count / 2]).xz;
            Ui.MapaZoom(1, middle);
            Ui.MapaCentrar(middle);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Capture("mapa-grande-pintado.png");
            for (int i = 0; i < 4; i++) Ui.MapaZoom(1, middle);
            Ui.MapaCentrar(middle);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Capture("mapa-grande-perto.png");
            Ui.SendMessage("EscolherNoMapaPorTeste", g);
            yield return new WaitForSecondsRealtime(0.8f);
            Assert.IsNotNull(Root.Q("mapa-ficha"), "the pin's sheet beside the map");
            yield return Capture("mapa-grande-ficha.png");
            ClickOn(Root.Q("camada-Gente"));
            yield return new WaitForSecondsRealtime(0.8f);
            foreach (MapPin p in Ui.Marcas) Assert.AreNotEqual(PinKind.Group, p.Kind, "the layer is off");
            Assert.AreEqual(MapLayers.All & ~MapLayers.People, GameSettings.MapLayers, "kept with the settings");
            ClickOn(Root.Q("camada-Gente"));
            Ui.CloseWindow();

            Ui.AbrirGrupo(left);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Capture("mapa-ficha-carroca-parada.png");
        }

        /// <summary>Aceite 9, 10, 12 e 13 na tela: chamar de volta a caminho (o que se perde, a mesma rota e as horas), e em
        /// luta, com as duas opções e o que fica para trás em cada uma.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator CallingBack_OnTheWay_AndInAFight()
        {
            yield return Begin();
            var made = new Entity[2];
            MorePeople(3);
            yield return CartOut(0.6f, made, people: 4);
            Entity g = made[0];
            TravelSystem travel = Em.World.GetExistingSystemManaged<TravelSystem>();
            travel.PlanAtOnce = false;
            int3 lead = Em.GetBuffer<TravelStep>(g)[(int)Em.GetComponentData<TravelGroup>(g).Progress].Cell;
            Rig.JumpTo(new Vector3(lead.x, lead.y, lead.z));
            yield return Painted();
            Ui.AbrirGrupo(g, chamar: true);
            yield return Frames(3);
            Assert.IsNotNull(Root.Q("volta-mesma"), "the same road is ready at once");
            bool waited = Root.Q("volta-calculando") != null;
            if (waited) yield return Capture("mapa-volta-calculando.png");
            for (int i = 0; i < 3000 && Root.Q("volta-calculando") != null; i++) yield return null;
            Assert.IsNull(Root.Q("volta-calculando"), "the search ended");
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Capture("mapa-volta-a-caminho.png");
            Assert.IsNull(Root.Q("volta-depois"), "no fight: no choice about it");

            // A luta: um bando na mesma estrada, à frente.
            travel.PlanAtOnce = true;
            RaidSystem raids = Em.World.GetExistingSystemManaged<RaidSystem>();
            var road = new List<int3>();
            foreach (TravelStep s in Em.GetBuffer<TravelStep>(g)) road.Add(s.Cell);
            int near = math.min(road.Count - 1, (int)Em.GetComponentData<TravelGroup>(g).Progress + 24);
            var orcs = new List<Entity> { raids.Spawn(road[near], RaiderKind.Raider), raids.Spawn(road[math.min(near + 1, road.Count - 1)], RaiderKind.Raider) };
            foreach (Entity o in orcs)
            {
                Raider r = Em.GetComponentData<Raider>(o);
                r.Health = r.MaxHealth = 3000f;
                Em.SetComponentData(o, r);
            }
            Assert.IsTrue(Hearth.Village.Travel.Send(Em, orcs, road[0], TravelFaction.Orcs, "a vila", TravelErrand.Raid, out Entity band, out string why) && band != Entity.Null, why);
            GameSpeed.Set(Em, 1f);
            for (int i = 0; i < 6000; i++)
            {
                TravelGroup t = Em.GetComponentData<TravelGroup>(g);
                if (t.State == TravelState.Meeting && Em.Exists(t.Meeting) && Em.GetComponentData<TravelMeeting>(t.Meeting).Ready) break;
                if (i % 60 == 0) Rest();
                yield return null;
            }
            string Where(Entity e) => !Em.Exists(e) ? "acabou" : $"{Em.GetComponentData<TravelGroup>(e).State}, {Em.GetComponentData<TravelGroup>(e).Progress:0} de {Em.GetBuffer<TravelStep>(e).Length}, {Em.GetBuffer<TravelMember>(e)[0].Stage}, em {MapPins.CellOf(Em, e, Em.GetComponentData<TravelGroup>(e))}";
            Assert.AreEqual(TravelState.Meeting, Em.GetComponentData<TravelGroup>(g).State, $"in a fight (nós: {Where(g)}; orcs: {Where(band)})");
            yield return Frames(30);
            GameSpeed.Set(Em, 0f);
            Entity driver = Em.GetComponentData<TravelCart>(g).Driver;
            double now = Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;
            var members = new List<Entity>();
            foreach (TravelMember m in Em.GetBuffer<TravelMember>(g)) members.Add(m.Member);
            if (members.Contains(driver)) Defense.KnockDown(Em, driver, now);
            int down = 0;
            foreach (Entity v in members) if (v != driver && down < 2 && !Em.HasComponent<KnockedOut>(v)) { Defense.KnockDown(Em, v, now); down++; }
            Ui.AbrirGrupo(g, chamar: true);
            yield return new WaitForSecondsRealtime(0.8f);
            Assert.IsNotNull(Root.Q("volta-depois"), "two choices in a fight");
            Assert.IsNotNull(Root.Q("volta-ja"));
            string cost = string.Join(" ", Texts(Root.Q("volta-ja")));
            StringAssert.Contains("carroça fica", cost, "the driver is down");
            StringAssert.Contains("caído", cost);
            yield return Capture("mapa-volta-em-luta.png");

            // Depois da luta: o botão passa a dizer isso, e a outra escolha continua à mão.
            Click(Root.Q<Button>("volta-confirmar"));
            yield return new WaitForSecondsRealtime(0.8f);
            Assert.IsTrue(Recalls.AfterFight(Em, g));
            StringAssert.Contains("Volta depois da luta", string.Join(" ", Texts(Root.Q("grupo-chamar"))));
            yield return Capture("mapa-volta-depois-da-luta.png");
            Ui.CloseWindow();

            // Agora: largam a luta.
            Assert.IsTrue(Recalls.Order(Em, g, leaveFight: true));
            GameSpeed.Set(Em, 1f);
            yield return Frames(45);
            GameSpeed.Set(Em, 0f);
            Ui.AbrirGrupo(g);
            foreach (TravelMember m in Em.GetBuffer<TravelMember>(g))
                if (!Em.HasComponent<KnockedOut>(m.Member)) { float3 p = Em.GetComponentData<VillagerBody>(m.Member).Position; Rig.JumpTo(p); }
            Rig.SetView(45f, 45f, 22f);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Capture("mapa-largando-a-luta.png");
        }

        static List<string> Texts(VisualElement e)
        {
            var list = new List<string>();
            e.Query<Label>().ForEach(l => list.Add(l.text));
            return list;
        }
    }
}
