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
    public class OficiosTelas : TelasBase
    {
        Entity _master, _novice;

        IEnumerator Village()
        {
            yield return StartVillage();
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

        // ------------------------------------------------------------------ preparo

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
                         (Profession.Tanner, Item.SalamanderSuit), (Profession.Engineer, Item.Cart), (Profession.Alchemist, Item.HealingPotion), (Profession.Alchemist, Item.Antidote), (Profession.Alchemist, Item.BladePoison) })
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
