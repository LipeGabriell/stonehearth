using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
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
    /// Interface lote 2, a família Ofícios (pranchas oficios-menu, oficios-auto, oficios-escolha,
    /// oficios-mestre e oficios-fila) no jogo de verdade: as capturas nas três resoluções, sem texto
    /// cortado nem sobreposto, e o comportamento dos pedidos pela tela.
    /// </summary>
    public class OficiosTelas
    {
        RenderTexture _scene, _ui;
        bool _bench;
        EntityManager _em;
        VisualElement _root;
        Entity _master, _novice;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            DebugBench.Enabled = _bench;
            GameBootstrap.AutoStartSeed = null;
            Time.captureFramerate = 0;
            if (_scene != null) _scene.Release();
            if (_ui != null) _ui.Release();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        // ------------------------------------------------------------------ preparo

        void Screen(int w, int h)
        {
            if (_scene != null) _scene.Release();
            if (_ui != null) _ui.Release();
            _scene = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            _ui = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
        }

        static readonly BindingFlags Inside = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        static void Call(string method, params object[] with) => typeof(GameUI).GetMethod(method, Inside).Invoke(GameUI.Instance, with);
        static void Set(string field, object value) => typeof(GameUI).GetField(field, Inside).SetValue(GameUI.Instance, value);
        static T Get<T>(string field) => (T)typeof(GameUI).GetField(field, Inside).GetValue(GameUI.Instance);
        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        void Bench(string line)
        {
            BenchResult r = DebugBench.Run(_em, line, Object.FindAnyObjectByType<GameBootstrap>().Banner);
            Assert.IsTrue(r.Ok, line + ": " + r.Text);
        }

        static int RecipeOf(Item item) => Recipes.Making(item);

        IEnumerator Village()
        {
            _bench = DebugBench.Enabled;
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "o jogo começou");
            DebugBench.Enabled = true;
            _em = World.DefaultGameObjectInjectionWorld.EntityManager;
            _root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            Screen(1600, 900);
            DevControls.SetHour(9.7f);
            Call("SetSpeed", 0f);
            yield return Frames(10);
            using (var q = _em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
            {
                Assert.GreaterOrEqual(all.Length, 2);
                _master = all[0];
                _novice = all[1];
                for (int i = 2; i < all.Length; i++) Trade(all[i], Profession.Worker, 0);
            }
            Trade(_master, Profession.Smith, TradeLevels.MasterAt + 100);
            Trade(_novice, Profession.Smith, TradeLevels.PractitionerAt + 50);
        }

        void Trade(Entity v, Profession p, int xp)
        {
            var who = _em.GetComponentData<Hearth.Village.Villager>(v);
            who.Profession = p;
            who.Experience = xp;
            _em.SetComponentData(v, who);
        }

        int IdOf(Entity v) => _em.GetComponentData<Hearth.Village.Villager>(v).Id;

        /// <summary>Uma peça pronta no primeiro lugar livre perto do estandarte.</summary>
        Entity Station(PartKind kind, int3 from)
        {
            for (int r = 0; r < 14; r++)
                for (int x = -r; x <= r; x++)
                    for (int z = -r; z <= r; z++)
                    {
                        if (math.max(math.abs(x), math.abs(z)) != r) continue;
                        if (MechanicsApi.TryPlace(_em, kind, from + new int3(x, 0, z), 0, out Entity e, built: true, check: false) == PlaceError.None) return e;
                    }
            Assert.Fail("sem lugar para " + kind);
            return Entity.Null;
        }

        IEnumerator Smithy()
        {
            int3 banner = Object.FindAnyObjectByType<GameBootstrap>().Banner;
            Entity anvil = Station(PartKind.Anvil, banner + new int3(8, 0, 4));
            Station(PartKind.Forge, _em.GetComponentData<MechanicalPart>(anvil).Anchor + new int3(3, 0, 0));
            Station(PartKind.Smelter, banner + new int3(-9, 0, 4));
            yield return Frames(6);
            Assert.IsTrue(Recipes.AnvilWithForge(_em), "a bigorna com a forja perto");
        }

        ProductionOrder Order(Entity e) => _em.GetComponentData<ProductionOrder>(e);

        List<Entity> Orders()
        {
            List<Entity> list = ProductionApi.InOrder(_em);
            list.RemoveAll(e => Order(e).Automatic);
            return list;
        }

        // ------------------------------------------------------------------ a tela

        static void Click(VisualElement e, string what)
        {
            Assert.IsNotNull(e, what);
            Assert.IsTrue(e.enabledInHierarchy, what + " está apagado");
            Assert.Greater(e.worldBound.width, 1f, what + " não está na tela");
            if (e is Button)
            {
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = e;
                e.SendEvent(submit);
                return;
            }
            using var click = ClickEvent.GetPooled();
            click.target = e;
            e.SendEvent(click);
        }

        IEnumerator Press(string name)
        {
            // A janela se refaz sozinha: espera o elemento novo ter lugar na tela.
            for (int i = 0; i < 20 && !(_root.Q(name)?.worldBound.width > 1f); i++) yield return null;
            Click(_root.Q(name), name);
            yield return Frames(5);
        }

        static void Pointer(VisualElement at, EventType kind, Vector2 where)
        {
            var source = new Event { type = kind, button = 0, mousePosition = where, clickCount = 1 };
            using EventBase e = kind == EventType.MouseDown ? PointerDownEvent.GetPooled(source)
                : kind == EventType.MouseUp ? PointerUpEvent.GetPooled(source) : (EventBase)PointerMoveEvent.GetPooled(source);
            e.target = at;
            at.SendEvent(e);
        }

        string TextOf(string name)
        {
            VisualElement e = _root.Q(name);
            Assert.IsNotNull(e, name);
            TextElement t = e as TextElement;
            if (t != null && !string.IsNullOrEmpty(t.text)) return t.text;
            var all = new List<string>();
            e.Query<TextElement>().ForEach(l => { if (!string.IsNullOrEmpty(l.text)) all.Add(l.text); });
            return string.Join("|", all);
        }

        /// <summary>Texto cortado, fora da janela, ou um por cima do outro, no que se vê da janela aberta.</summary>
        void NothingCut(string screen, List<string> wrong)
        {
            VisualElement window = Get<VisualElement>("_window");
            VisualElement list = _root.Q("artesao-lista") ?? _root.Q("lista-receitas") ?? _root.Q("estacao-lista");
            var seen = new List<(string Text, Rect At, bool InList)>();
            window.Query<TextElement>().ForEach(l =>
            {
                if (string.IsNullOrEmpty(l.text) || l.resolvedStyle.display == DisplayStyle.None || l.resolvedStyle.visibility == Visibility.Hidden) return;
                for (VisualElement up = l; up != null && up != window; up = up.hierarchy.parent) if (up.resolvedStyle.display == DisplayStyle.None) return;
                Rect at = l.worldBound;
                if (at.width < 1f || at.height < 1f) { wrong.Add($"{screen}: \"{l.text}\" sem espaço"); return; }
                // Fora do que a rolagem mostra: não se vê.
                Rect seenAt = at;
                for (ScrollView s = l.GetFirstAncestorOfType<ScrollView>(); s != null; s = s.GetFirstAncestorOfType<ScrollView>())
                {
                    Rect port = s.contentViewport.worldBound;
                    if (at.yMax <= port.yMin + 1f || at.yMin >= port.yMax - 1f) return;
                    seenAt = Rect.MinMaxRect(at.xMin, Mathf.Max(seenAt.yMin, port.yMin), at.xMax, Mathf.Min(seenAt.yMax, port.yMax)); // só a parte que se vê
                }
                if (l.resolvedStyle.whiteSpace == WhiteSpace.NoWrap)
                {
                    Vector2 size = l.MeasureTextSize(l.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                    if (size.x > l.contentRect.width + 1.5f) wrong.Add($"{screen}: \"{l.text}\" cortado ({l.contentRect.width:0} de {size.x:0})");
                }
                Rect frame = window.worldBound;
                if (at.xMin < frame.xMin - 1f || at.xMax > frame.xMax + 1f || at.yMax > frame.yMax + 1f) wrong.Add($"{screen}: \"{l.text}\" fora da janela");
                seen.Add((l.text, seenAt, list != null && list.Contains(l)));
            });
            for (int i = 0; i < seen.Count; i++)
                for (int j = i + 1; j < seen.Count; j++)
                {
                    if (seen[i].InList != seen[j].InList) continue; // a lista aberta fica por cima, de propósito
                    float w = math.min(seen[i].At.xMax, seen[j].At.xMax) - math.max(seen[i].At.xMin, seen[j].At.xMin);
                    float h = math.min(seen[i].At.yMax, seen[j].At.yMax) - math.max(seen[i].At.yMin, seen[j].At.yMin);
                    if (w > 2f && h > 6f) wrong.Add($"{screen}: \"{seen[i].Text}\" sobre \"{seen[j].Text}\"");
                }
            // O pedido cabe sem rolar.
            ScrollView orderCard = _root.Q<ScrollView>("rolagem-pedido");
            if (orderCard != null && orderCard.contentContainer.layout.height > orderCard.contentViewport.layout.height + 1.5f)
                wrong.Add($"{screen}: o pedido rola ({orderCard.contentContainer.layout.height:0} em {orderCard.contentViewport.layout.height:0})");
            Rect all = window.worldBound;
            if (all.yMin < GameUI.TopoLivre - 2f) wrong.Add($"{screen}: a janela entra no HUD de cima ({all.yMin:0})");
            Rect bar = _root.Q("bar-cidade").worldBound;
            if (all.yMax > bar.yMin + 1f) wrong.Add($"{screen}: a janela cobre a barra ({all.yMax:0} e {bar.yMin:0})");
            var body = Get<ScrollView>("_windowBody");
            if (body.contentContainer.layout.height > body.contentViewport.layout.height + 1.5f)
                wrong.Add($"{screen}: a janela inteira rola ({body.contentContainer.layout.height:0} em {body.contentViewport.layout.height:0})");
        }

        static Texture2D Read(RenderTexture from)
        {
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = from;
            var image = new Texture2D(from.width, from.height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0);
            image.Apply();
            RenderTexture.active = before;
            return image;
        }

        IEnumerator Capture(string name)
        {
            yield return Frames(5);
            Texture2D scene = Read(_scene), ui = Read(_ui);
            Color[] a = scene.GetPixels(), b = ui.GetPixels();
            for (int i = 0; i < a.Length; i++) a[i] = Color.Lerp(a[i], new Color(b[i].r, b[i].g, b[i].b, 1f), b[i].a);
            scene.SetPixels(a);
            scene.Apply();
            string dir = System.Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), scene.EncodeToPNG());
            Object.Destroy(scene);
            Object.Destroy(ui);
        }

        IEnumerator Shot(string name, List<string> wrong)
        {
            yield return Frames(6);
            NothingCut(name, wrong);
            yield return Capture(name);
        }

        void OpenTrade(Profession trade, Item recipe)
        {
            Set("_stationFilter", null);
            Set("_craftFilter", (Profession?)trade);
            Set("_recipeSearch", "");
            Call("SelectOrderRecipe", RecipeOf(recipe));
            GameUI.Instance.OpenWindow("oficina", "Receitas");
        }

        /// <summary>Alguém com um lote na mão, na fase dada (o relógio está parado).</summary>
        void InHand(Entity who, Entity order, Entity station, byte step, float left)
        {
            _em.SetComponentData(who, new VillagerTask { Kind = TaskKind.Craft, Entity = station, Index = Order(order).Recipe, Step = step, Timer = left, Target = _em.GetComponentData<MechanicalPart>(station).Anchor });
            _em.SetComponentData(who, new CraftBag { Order = order });
        }

        Entity AnyStation(PartKind kind)
        {
            using var q = _em.CreateEntityQuery(typeof(MechanicalPart));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (_em.GetComponentData<MechanicalPart>(e).Kind == kind) return e;
            return Entity.Null;
        }

        // ------------------------------------------------------------------ as capturas

        [UnityTest, Timeout(1800000)]
        public IEnumerator Telas()
        {
            yield return Village();
            var wrong = new List<string>();

            // Sem profissional nem oficina: o alquimista não existe aqui.
            OpenTrade(Profession.Weaver, Item.Cloth);
            yield return Shot("oficios-vazio-1600", wrong);
            Assert.IsNotNull(_root.Q("sem-artesao"), "diz que não há tecelão");
            Assert.IsNotNull(_root.Q("artesao-quem"), "e leva a quem pode ser");
            Assert.IsNotNull(_root.Q("recipe-blocked"), "e o que impede");
            Assert.IsNotNull(_root.Q("fila-vazia"), "sem pedidos");
            yield return Press("gerenciar-fila");
            yield return Shot("oficios-fila-vazia-1600", wrong);

            yield return Smithy();
            Bench("dar item=IronBar n=9");
            yield return Frames(20);
            // O material da prancha: duas toras e nenhum minério de ferro.
            Bench("tirar item=Log n=999");
            Bench("dar item=Log n=2");
            yield return Frames(20);
            Entity helmet = ProductionApi.AddOrder(_em, RecipeOf(Item.Helmet), OrderMode.Once, 2);
            Entity axe = ProductionApi.AddOrder(_em, RecipeOf(Item.IronAxe), OrderMode.Once, 1);
            ProductionApi.AddOrder(_em, RecipeOf(Item.Shield), OrderMode.Once, 3);
            Entity chain = ProductionApi.AddOrder(_em, RecipeOf(Item.Chain), OrderMode.Once, 4);
            ProductionApi.SetPaused(_em, chain, true);
            Entity bars = ProductionApi.AddOrder(_em, RecipeOf(Item.IronBar), OrderMode.KeepStock, 12);
            ProductionOrder o = Order(helmet);
            o.Made = 1; o.Assigned = 1;
            _em.SetComponentData(helmet, o);
            o = Order(axe);
            o.Assigned = 1;
            _em.SetComponentData(axe, o);
            o = Order(bars);
            o.Blocked = "esperando minério de ferro";
            _em.SetComponentData(bars, o);
            Entity anvil = AnyStation(PartKind.Anvil);
            float shape = Recipes.All[RecipeOf(Item.Helmet)].Seconds * Smithing.ShapeShare;
            InHand(_master, helmet, anvil, 5, shape * 0.42f);
            InHand(_novice, axe, anvil, 7, 1f);
            Pieces.Add(_em, Settlements.Village(_em), Pieces.Made(_em.GetComponentData<Hearth.Village.Villager>(_master), Item.Helmet, CraftQuality.Epic));

            foreach ((int w, int h) in new[] { (1600, 900), (1280, 720), (1920, 1080) })
            {
                Screen(w, h);
                GameUI.Instance.CloseWindow();
                yield return Frames(8);
                Call("OpenSubmenu", "oficios");
                yield return Frames(6);
                yield return Capture($"oficios-menu-{w}");
                yield return Press("trade-pick-" + Profession.Smith);
                OpenTrade(Profession.Smith, Item.Sword);
                Set("_orderMode", OrderMode.Once);
                Set("_orderAmount", 3);
                Set("_orderArtisan", 0);
                yield return Shot($"oficios-auto-{w}", wrong);
                yield return Press("artesao-escolher");
                yield return Shot($"oficios-escolha-{w}", wrong);
                yield return Press("artesao-" + IdOf(_master));
                yield return Shot($"oficios-mestre-{w}", wrong);
                Set("_queueSelected", helmet);
                yield return Press("gerenciar-fila");
                yield return Shot($"oficios-fila-{w}", wrong);
                yield return Press("artesao-escolher");
                yield return Shot($"oficios-fila-escolha-{w}", wrong);
                GameUI.Instance.CloseWindow();
                Call("ShowEquipmentGuide", Item.Sword);
                yield return Shot($"oficios-como-fazer-{w}", wrong);
            }

            // Os outros estados, em 1600 × 900.
            Screen(1600, 900);
            yield return Frames(6);
            GameUI.Instance.CloseWindow();
            GameUI.Instance.OpenWorkshop(anvil);
            yield return Shot("oficios-estacao-1600", wrong);
            yield return Press("estacao-uso");
            yield return Shot("oficios-estacao-uso-1600", wrong);
            yield return Press("estacao-de-" + IdOf(_master));
            Assert.AreEqual(IdOf(_master), _em.GetComponentData<MechanicalPart>(anvil).OwnerId, "a bigorna fica com o mestre");
            Recipes.AssignStation(_em, anvil, 0);
            GameUI.Instance.CloseWindow();
            // O nome de oficina mais comprido.
            Entity mason = Station(PartKind.MasonBench, _em.GetComponentData<MechanicalPart>(anvil).Anchor + new int3(-6, 0, 0));
            yield return Frames(4);
            GameUI.Instance.OpenWorkshop(mason);
            yield return Shot("oficios-estacao-cantaria-1600", wrong);
            GameUI.Instance.CloseWindow();
            OpenTrade(Profession.Smith, Item.Sword);
            Set("_recipeSearch", "zzz");
            Call("RenderWindow");
            yield return Shot("oficios-busca-vazia-1600", wrong);
            Assert.IsNotNull(_root.Q("receitas-vazio"));
            Set("_recipeSearch", "");
            Call("RenderWindow");
            yield return Frames(4);
            yield return Press("recipe-filter");
            yield return Shot("oficios-filtro-1600", wrong);
            yield return Press("receitas-com-material");
            Assert.IsNull(_root.Q("recipe-" + Item.Smelter));
            Assert.IsNull(_root.Q("recipe-" + Item.BlackSword), "sem aço negro no estoque");
            Assert.IsNotNull(_root.Q("recipe-" + Item.Sword), "com o ferro e a tora");
            Set("_recipesStocked", false);
            // Uma receita de cada ofício que fabrica, e as de nome comprido e três ingredientes.
            Trade(_novice, Profession.Alchemist, 0);
            foreach ((Profession trade, Item item) in new[] { (Profession.Carpenter, Item.Saw), (Profession.Mason, Item.MasonBench), (Profession.Cook, Item.Flour), (Profession.Cook, Item.Bread),
                         (Profession.Tanner, Item.SalamanderSuit), (Profession.Engineer, Item.Cart), (Profession.Alchemist, Item.HealingPotion), (Profession.Alchemist, Item.Antidote) })
            {
                OpenTrade(trade, item);
                Set("_orderAmount", 12);
                Call("RenderWindow");
                yield return Shot($"oficios-{trade}-{item}".ToLowerInvariant() + "-1600", wrong);
            }
            // A fila de todas as oficinas, vinda do painel Travando.
            Set("_craftFilter", null);
            Set("_ordersBlocked", true);
            GameUI.Instance.OpenWindow("oficina", "Pedidos");
            yield return Shot("oficios-parados-1600", wrong);
            Assert.IsNotNull(_root.Q("oficinas-abas"));

            // A ficha: o ofício e o nível inteiros.
            foreach ((Profession trade, int xp) in new[] { (Profession.Carpenter, 0), (Profession.Mason, TradeLevels.SpecialistAt) })
            {
                Trade(_novice, trade, xp);
                GameUI.Instance.CloseWindow();
                GameUI.Instance.OpenSheet(_novice);
                Call("ShowSheetTab", "Agora");
                yield return Frames(10);
                VisualElement tile = _root.Q("ficha-oficio");
                Assert.IsNotNull(tile, "o quadro do ofício na ficha");
                tile.Query<Label>().ForEach(l =>
                {
                    if (l.worldBound.yMax > tile.worldBound.yMax - 3f || l.worldBound.xMax > tile.worldBound.xMax - 2f || l.worldBound.xMin < tile.worldBound.xMin + 2f)
                        wrong.Add($"ficha: \"{l.text}\" passa do quadro ({l.worldBound} em {tile.worldBound})");
                });
                foreach (Button b in tile.parent.Query<Button>().ToList())
                    b.Query<Label>().ForEach(l => { if (l.worldBound.xMax > b.worldBound.xMax || l.worldBound.yMax > b.worldBound.yMax) wrong.Add($"ficha: \"{l.text}\" passa do botão"); });
                yield return Capture($"ficha-oficio-{trade}".ToLowerInvariant());
            }
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }

        // ------------------------------------------------------------------ o comportamento

        [UnityTest, Timeout(1200000)]
        public IEnumerator PedidosPelaTela()
        {
            yield return Village();
            yield return Smithy();
            Bench("dar item=IronBar n=9");
            yield return Frames(20);
            Bench("tirar item=Log n=999");
            Bench("dar item=Log n=2");
            yield return Frames(20);

            // Automático, com a quantidade mudada; o que falta aparece como parcial.
            OpenTrade(Profession.Smith, Item.Sword);
            yield return Frames(5);
            Assert.AreEqual("Automático", TextOf("artesao-nome"));
            Assert.IsNotNull(_root.Q("chances") ?? _root.Q("chances-faixa"), "a chance de cada qualidade");
            yield return Press("recipe-more");
            yield return Press("recipe-more");
            StringAssert.Contains("Pedir 3 espadas", TextOf("add-production-order"));
            StringAssert.Contains("9 / 9", TextOf("ingrediente-" + Item.IronBar));
            StringAssert.Contains("2 / 3", TextOf("ingrediente-" + Item.Log));
            StringAssert.Contains("1 tora", TextOf("recipe-short"));
            Label wood = _root.Q("ingrediente-" + Item.Log).Query<Label>().Where(l => l.text == "2 / 3").First();
            Assert.AreEqual((Color32)Cozy.Falta, (Color32)wood.resolvedStyle.color, "o que falta em vermelho");
            yield return Press("recipe-less");
            yield return Press("recipe-more");
            // A escolha não se perde quando a janela se refaz.
            for (int i = 0; i < 4; i++) { Call("RenderWindow"); yield return null; }
            yield return Frames(4);
            StringAssert.Contains("Pedir 3 espadas", TextOf("add-production-order"));
            yield return Press("add-production-order");
            List<Entity> orders = Orders();
            Assert.AreEqual(1, orders.Count);
            Entity auto = orders[0];
            Assert.AreEqual(3, Order(auto).Amount);
            Assert.AreEqual(0, Order(auto).ArtisanId, "Automático");
            Assert.AreEqual(OrderMode.Once, Order(auto).Mode);

            // Reservado: só o mestre tem nível para a espada; o praticante aparece, apagado, e não se escolhe.
            yield return Press("artesao-escolher");
            Assert.IsNotNull(_root.Q("artesao-lista"));
            Call("RenderWindow");
            yield return Frames(4);
            Assert.IsNotNull(_root.Q("artesao-lista"), "a lista continua aberta quando a janela se refaz");
            StringAssert.Contains("8% épica", TextOf("artesao-" + IdOf(_master)));
            StringAssert.Contains("Pede experiente", TextOf("artesao-" + IdOf(_novice)));
            yield return Press("artesao-" + IdOf(_novice));
            Assert.AreEqual(0, Get<int>("_orderArtisan"), "sem o nível, não se escolhe");
            yield return Press("artesao-" + IdOf(_master));
            Assert.IsNull(_root.Q("artesao-lista"), "a escolha fecha a lista");
            StringAssert.Contains("Épica 8%", TextOf("chances"));
            yield return Press("add-production-order");
            orders = Orders();
            Assert.AreEqual(2, orders.Count);
            Entity reserved = orders[1];
            Assert.AreEqual(IdOf(_master), Order(reserved).ArtisanId, "reservado ao mestre");

            // Manter e Repetir.
            yield return Press("order-mode-" + OrderMode.KeepStock);
            StringAssert.Contains("Manter 3 espadas", TextOf("add-production-order"));
            yield return Press("add-production-order");
            yield return Press("order-mode-" + OrderMode.Repeat);
            Assert.IsNull(_root.Q("recipe-amount"), "repetir não tem quantidade");
            yield return Press("add-production-order");
            orders = Orders();
            CollectionAssert.AreEqual(new[] { OrderMode.Once, OrderMode.Once, OrderMode.KeepStock, OrderMode.Repeat }, orders.ConvertAll(e => Order(e).Mode));
            Entity keep = orders[2], repeat = orders[3];

            // A fila: escolher, mudar a quantidade, trocar o artesão.
            yield return Press("fila-" + auto.Index);
            Assert.AreEqual(auto, Get<Entity>("_queueSelected"), "a linha abre a fila nela");
            Assert.AreEqual("3", TextOf("pedido-quantidade"));
            yield return Press("pedido-mais");
            Assert.AreEqual(4, Order(auto).Amount);
            yield return Press("pedido-menos");
            yield return Press("pedido-menos");
            yield return Press("pedido-menos");
            Assert.AreEqual(1, Order(auto).Amount);
            Assert.IsFalse(_root.Q("pedido-menos").enabledSelf, "não desce de um");
            yield return Press("artesao-escolher");
            yield return Press("artesao-" + IdOf(_master));
            Assert.AreEqual(IdOf(_master), Order(auto).ArtisanId, "reservado depois de pedido");
            yield return Press("artesao-escolher");
            yield return Press("artesao-auto");
            Assert.AreEqual(0, Order(auto).ArtisanId, "e de volta a Automático");

            // Reordenar arrastando: o último para o primeiro lugar, e o primeiro para o fim.
            yield return Drag(repeat, _root.Q("pedido-" + auto.Index).worldBound.yMin + 3f);
            CollectionAssert.AreEqual(new[] { repeat, auto, reserved, keep }, Orders(), "arrastado para o começo");
            yield return Drag(repeat, _root.Q("pedido-" + keep.Index).worldBound.yMax - 3f);
            CollectionAssert.AreEqual(new[] { auto, reserved, keep, repeat }, Orders(), "arrastado para o fim");
            yield return Drag(auto, _root.Q("pedido-" + keep.Index).worldBound.yMin + 3f);
            CollectionAssert.AreEqual(new[] { reserved, auto, keep, repeat }, Orders(), "arrastado para o meio");
            // Um pedido de outra oficina no meio não atrapalha a ordem mostrada.
            Entity elsewhere = ProductionApi.AddOrder(_em, RecipeOf(Item.Bread), OrderMode.Once, 1);
            yield return Press("pedido-" + keep.Index);
            yield return Press("pedido-topo");
            CollectionAssert.AreEqual(new[] { keep, reserved, auto, repeat, elsewhere }, Orders(), "para o começo pelo botão");
            Assert.IsNull(_root.Q("pedido-" + elsewhere.Index), "o da cozinha não está na ferraria");
            yield return Press("pedido-urgente");
            Assert.IsTrue(Order(keep).Urgent);

            // Pausar um, a fila toda, e retomar.
            yield return Press("pedido-pausar-" + auto.Index);
            Assert.IsTrue(Order(auto).Paused);
            yield return Press("fila-pausar");
            foreach (Entity e in new[] { keep, reserved, auto, repeat }) Assert.IsTrue(Order(e).Paused, "a fila toda pausada");
            Assert.IsFalse(Order(elsewhere).Paused, "a da cozinha não");
            yield return Press("fila-pausar");
            foreach (Entity e in new[] { keep, reserved, auto, repeat }) Assert.IsFalse(Order(e).Paused, "e retomada");

            // Cancelar.
            yield return Press("pedido-cancelar-" + reserved.Index);
            Assert.IsFalse(_em.Exists(reserved), "cancelado");
            CollectionAssert.AreEqual(new[] { keep, auto, repeat, elsewhere }, Orders());

            // Sem o artesão reservado: o pedido diz quem falta e ninguém o substitui.
            OrderArtisans.Reserve(_em, auto, IdOf(_master));
            Trade(_master, Profession.Worker, 0);
            yield return Press("pedido-" + auto.Index);
            Assert.AreEqual(IdOf(_master), Order(auto).ArtisanId, "continua reservado");
            StringAssert.Contains(_em.GetComponentData<Hearth.Village.Villager>(_master).Name.ToString(), TextOf("artesao-nome"));

            // Sem ninguém do ofício: ainda dá para pedir, com o motivo à vista.
            Trade(_novice, Profession.Worker, 0);
            yield return Press("voltar-receitas");
            Assert.IsNotNull(_root.Q("sem-artesao"));
            StringAssert.Contains("erreiro", TextOf("recipe-blocked"));
            Assert.IsNotNull(_root.Q("artesao-quem"));
            Assert.IsTrue(_root.Q("add-production-order").enabledSelf, "pede-se antes de haver ferreiro");
        }

        IEnumerator Drag(Entity order, float toY)
        {
            VisualElement grip = _root.Q("pedido-" + order.Index)?.Q("fila-pegador");
            Assert.IsNotNull(grip, "o pegador");
            Vector2 from = grip.worldBound.center;
            Pointer(grip, EventType.MouseDown, from);
            Pointer(grip, EventType.MouseDrag, new Vector2(from.x, (from.y + toY) * 0.5f));
            Pointer(grip, EventType.MouseDrag, new Vector2(from.x, toY));
            yield return null;
            Pointer(grip, EventType.MouseUp, new Vector2(from.x, toY));
            yield return Frames(5);
        }
    }
}
