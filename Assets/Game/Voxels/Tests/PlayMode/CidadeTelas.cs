using System.Collections;
using System.Collections.Generic;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Interface lote 3, a janela Cidade (pranchas cidade-geral, cidade-travando, cidade-estoque, prefeito,
    /// vizinhos-lista, vizinhos-tratado, diario-dias e diario-livro) no jogo de verdade: as capturas, sem
    /// texto cortado nem sobreposto; o que cada escolha faz; e o HUD atrás de uma janela.
    /// </summary>
    public class CidadeTelas : TelasBase
    {
        static readonly (int W, int H)[] Sizes = { (1600, 900), (1280, 720), (1920, 1080) };

        IEnumerator Tab(string tab)
        {
            GameUI.Instance.CloseWindow();
            GameUI.Instance.SelectTab(tab);
            yield return Frames(6);
        }

        Entity FirstTown()
        {
            using var q = _em.CreateEntityQuery(typeof(Town));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (_em.GetComponentData<Town>(e).Known) return e;
            return Entity.Null;
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Telas()
        {
            yield return StartVillage();
            var wrong = new List<string>();

            // O começo: quatro moradores, nada feito, ninguém conhecido.
            yield return Tab("Geral");
            yield return Shot("cidade-geral-comeco-1600", wrong);
            yield return Tab("Diário");
            yield return Shot("cidade-diario-comeco-1600", wrong, scrolls: true);
            yield return Tab("Travando");
            yield return Shot("cidade-travando-comeco-1600", wrong);

            // Uma vila de vinte, com estoque, obra, notícias, mortos e vizinhos.
            Bench("vila aldeoes=20 comida=86 tora=46 pedra=40");
            foreach (string item in new[] { "IronBar n=19", "Sword n=3", "HerbalTea n=12", "HealingPotion n=2", "Cloth n=6", "Bed n=2", "Grain n=30", "Leather n=4", "Relic n=1", "CrystalLamp n=1" }) Bench("dar item=" + item);
            Bench("revelar");
            yield return Frames(20);
            int3 banner = Object.FindAnyObjectByType<GameBootstrap>().Banner;
            RoomSpec house = RoomSpec.Cottage(banner + new int3(6, 0, 6));
            ConstructionApi.SubmitRoom(_em, house, out Entity _, builders: 0);
            ProductionApi.AddOrder(_em, RecipeOf(Item.Bread), OrderMode.Once, 2);
            Bench("matar quem=3");
            Entity colony = Colony.Ensure(_em);
            WorldTime time = _em.GetComponentData<WorldTime>(colony);
            for (int back = 2; back >= 0; back--)
            {
                _em.SetComponentData(colony, new WorldTime { Seconds = time.Seconds + (2 - back) * (double)WorldTime.DayLength });
                ColonyLog.Post(_em, "Pedido pronto: Machado ×2.", MessageKind.Work);
                ColonyLog.Post(_em, "O mercador de Pedravale chegou ao estandarte.", MessageKind.Trade, banner);
                ColonyLog.Post(_em, "Meta cumprida: Primeira casa. A vila ganhou 20 moedas.", MessageKind.Goal);
                ColonyLog.Post(_em, "Lobos rondam o cercado das ovelhas perto do moinho do riacho, e o pastor ainda não voltou para casa.", MessageKind.Danger, banner);
            }
            yield return Frames(20);

            foreach ((int w, int h) in Sizes)
            {
                Screen(w, h);
                yield return Frames(6);
                yield return Tab("Geral");
                yield return Shot($"cidade-geral-{w}", wrong);
                yield return Tab("Estoque");
                yield return Shot($"cidade-estoque-{w}", wrong);
                yield return Tab("Metas");
                yield return Shot($"cidade-metas-{w}", wrong);
                yield return Tab("Diário");
                yield return Shot($"cidade-diario-{w}", wrong, scrolls: true);
                yield return Press("diario-livro");
                yield return Shot($"cidade-livro-{w}", wrong);
                yield return Press("diario-dias");
                yield return Tab("Vizinhos");
                yield return Shot($"cidade-vizinhos-{w}", wrong, scrolls: true);
                yield return Press("vizinhos-diplomacia");
                yield return Shot($"cidade-diplomacia-{w}", wrong, scrolls: true);
                yield return Press("vizinhos-vilas");
            }
            Screen(1600, 900);
            yield return Frames(6);

            // As partes da Geral; o rumo, a postura e o governo para escolher e já escolhidos.
            yield return Tab("Geral");
            yield return Press("cidade-parte-Treasury");
            yield return Shot("cidade-tesouro-1600", wrong);
            yield return Press("cidade-parte-Posts");
            yield return Shot("cidade-postos-vazio-1600", wrong);
            Bench("nivel n=1");
            ColonyPaths paths = TownPaths.Of(_em);
            paths.Pending = 1;
            TownPaths.Set(_em, paths);
            yield return Press("cidade-parte-Summary");
            yield return Shot("cidade-geral-escolha-1600", wrong, scrolls: true);
            yield return Press("rumo-escolher");
            yield return Shot("cidade-rumo-escolher-1600", wrong, scrolls: true);
            yield return Press("escolher-" + TownPath.Cozy);
            Assert.IsTrue(TownPaths.Has(_em, TownPath.Cozy), "o caminho escolhido na tela");
            yield return Press("escolher-" + TownStances.Name(TownStance.Merchant));
            Assert.AreEqual(TownStance.Merchant, TownStances.Of(_em), "a postura escolhida na tela");
            yield return Shot("cidade-rumo-1600", wrong, scrolls: true);
            Bench("nivel n=3");
            yield return Tab("Geral");
            yield return Press("cidade-parte-Government");
            yield return Shot("cidade-governo-escolher-1600", wrong, scrolls: true);
            foreach (string g in new[] { "reinado", "republica", "federacao", "conselho" })
            {
                // Cada um escolhido do zero (a reforma só vale depois de 30 dias).
                ColonyPaths none = TownPaths.Of(_em);
                none.Government = TownGovernment.None;
                TownPaths.Set(_em, none);
                Bench("governo tipo=" + g);
                Call("RenderWindow");
                yield return Frames(4);
                yield return Shot($"cidade-governo-{g}-1600", wrong, scrolls: true);
            }

            // Uma cidade e um posto: os lugares da Geral, do estoque e do Travando.
            Bench($"posto em={banner.x - 170},{banner.y},{banner.z} moradores=2");
            Bench($"cidade em={banner.x + 170},{banner.y},{banner.z} moradores=5");
            yield return Frames(20);
            foreach (string tab in new[] { "Geral", "Estoque", "Travando" })
            {
                yield return Tab(tab);
                if (tab == "Geral") Click(_root.Q("cidade-obras").Query<Button>().Last(), "ver o último lugar");
                yield return Frames(4);
                yield return Shot($"cidade-lugares-{tab}-1600".ToLowerInvariant(), wrong, scrolls: true);
            }
            foreach (Entity post in Outposts.All(_em))
            {
                bool city = Cities.IsCity(_em, post);
                Entity place = _em.GetComponentData<Outpost>(post).Place;
                yield return Tab("Geral");
                yield return Press("lugar-" + place.Index);
                yield return Shot(city ? "cidade-prefeito-1600" : "cidade-carta-1600", wrong, scrolls: true);
                if (!city) continue;
                yield return Press("diretriz-" + CityDirective.Produce);
                Assert.AreEqual(CityDirective.Produce, Cities.Get(_em, post).Directive, "a diretriz escolhida na tela");
                yield return Press("trocar-prefeito");
                yield return Shot("cidade-prefeito-trocar-1600", wrong, scrolls: true);
            }
            yield return Tab("Geral");
            yield return Press("cidade-parte-Posts");
            yield return Shot("cidade-postos-1600", wrong);

            // O mercador na vila: comprar e vender.
            Entity town = FirstTown();
            Assert.AreNotEqual(Entity.Null, town, "uma vila conhecida");
            Bench("relacao vila=1 valor=0.6");
            Entity trader = _em.CreateEntity(typeof(TraderVisit), typeof(VillagerTask));
            _em.SetComponentData(trader, new TraderVisit { Arrived = true, LeaveAt = double.MaxValue });
            Town t = _em.GetComponentData<Town>(town);
            t.Trader = trader;
            t.RequestItem = Item.Bread;
            t.RequestCount = 6;
            t.RequestReward = 24;
            t.RequestUntil = double.MaxValue;
            _em.SetComponentData(town, t);
            Set("_townChosen", town);
            yield return Tab("Vizinhos");
            yield return Shot("cidade-vizinhos-pedido-1600", wrong, scrolls: true);
            yield return Press("vizinhos-negociar");
            yield return Shot("cidade-mercado-1600", wrong);
            Assert.IsNotNull(_root.Q("trade-buy-" + Item.Bread));
            _em.DestroyEntity(trader);
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }

        /// <summary>O HUD atrás da janela: nenhum cartão cortado, nenhuma notícia dos dois lados, e tudo volta.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator OHudAtrasDaJanela()
        {
            yield return StartVillage();
            VisualElement notices = _root.Q("avisos"), alerts = _root.Q("alertas");
            int3 banner = Object.FindAnyObjectByType<GameBootstrap>().Banner;
            Call("SetSpeed", 1f);
            ColonyLog.Post(_em, "Bento terminou a primeira cama.", MessageKind.Work);
            const string attack = "Orcs atacam o portão leste!";
            ColonyLog.Attack(_em, attack, banner);
            yield return Frames(12);
            int Times(VisualElement where)
            {
                int n = 0;
                where?.Query<Label>().ForEach(l => { if (l.text == attack) n++; });
                return n;
            }
            VisualElement danger = Get<VisualElement>("_dangerCard");
            Assert.AreEqual(1, Times(danger), "o ataque para o jogo com o cartão do meio");
            Assert.AreEqual(0, Times(alerts), "com ele aberto, o alerta não repete");
            Assert.AreEqual(0, Times(notices), "nem a coluna da esquerda");
            yield return Capture("hud-ataque-um-lugar-so");
            danger.RemoveFromHierarchy();
            Call("SetSpeed", 0f);
            yield return Frames(12);
            Assert.AreEqual(1, Times(alerts), "fechado o cartão, o ataque fica no alerta sob o relógio");
            Assert.AreEqual(0, Times(notices), "e não vira também um cartão à esquerda");
            yield return Capture("hud-ataque-alerta");

            GameUI.Instance.SelectTab("Geral");
            yield return Frames(20);
            VisualElement window = Get<VisualElement>("_window");
            Assert.IsTrue(GameUI.Instance.Tucked(notices), "a coluna da esquerda se recolheu");
            foreach (VisualElement e in new[] { notices, alerts, _root.Q("cartao-do-aldeao") })
                if (e.resolvedStyle.display != DisplayStyle.None && e.worldBound.width > 1f)
                    Assert.IsFalse(e.worldBound.Overlaps(window.worldBound), $"{e.name} cortado atrás da janela");
            Assert.IsNotNull(_root.Q("avisos-esperando"), "o contador do que espera");
            Assert.AreEqual(DisplayStyle.Flex, _root.Q("avisos-esperando").resolvedStyle.display);
            yield return Capture("hud-atras-da-janela");
            Click(_root.Q("avisos-esperando"), "os avisos que esperam");
            yield return Frames(20);
            Assert.IsFalse(GameUI.Instance.WindowOpen, "o clique fecha a janela");
            Assert.IsFalse(GameUI.Instance.Tucked(notices), "e os cartões voltam");
            Assert.Greater(notices.worldBound.xMin, 0f);
            Assert.AreEqual(DisplayStyle.None, _root.Q("avisos-esperando").resolvedStyle.display);

            // Escolher alguém traz o cartão dele no HUD: com a ficha aberta, ele se recolhe no mesmo quadro.
            using (var q = _em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp)) GameUI.Instance.OpenSheet(all[0]);
            VisualElement card = _root.Q("cartao-do-aldeao");
            int seen = 0;
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                if (card.resolvedStyle.display == DisplayStyle.None || !(card.worldBound.width > 1f)) continue;
                seen++;
                if (i > 1) Assert.IsFalse(card.worldBound.Overlaps(window.worldBound), $"o cartão da pessoa cortado atrás da ficha ({i})");
            }
            Assert.Greater(seen, 0, "o cartão existe, recolhido");
            yield return Capture("hud-atras-da-ficha");
            GameUI.Instance.CloseWindow();
            yield return Frames(6);
            Assert.IsFalse(GameUI.Instance.Tucked(card));
            Assert.Greater(card.worldBound.xMin, 0f, "e volta quando ela fecha");
        }

        /// <summary>
        /// T-025 (H3-5, aceite 1): "Falta comida" de um posto, clicada na aba Travando, abre o estoque daquele
        /// posto, na comida. E a vista das duas linhas novas: carga esperando e item acabando.
        /// </summary>
        [UnityTest, Timeout(1800000)]
        public IEnumerator TravandoLevaAoEstoqueDoPosto()
        {
            yield return StartVillage();
            var wrong = new List<string>();
            int3 banner = Object.FindAnyObjectByType<GameBootstrap>().Banner;
            Bench($"posto em={banner.x - 170},{banner.y},{banner.z} moradores=2");
            Bench("dar item=Coal n=6");
            yield return Frames(20);
            Entity place = Entity.Null;
            foreach (Entity post in Outposts.All(_em)) place = _em.GetComponentData<Outpost>(post).Place;
            Assert.AreNotEqual(Entity.Null, place);
            using (var q = _em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in Settlements.PilesOf(_em, piles, place))
                    foreach (Item food in ItemCatalog.Foods) StockpileOps.Withdraw(_em.GetBuffer<StockpileSlot>(p), food, 999);

            // Na vila: uma carga no chão há 15 horas, e o carvão gasto a 6 por dia nos últimos três.
            Entity colony = Colony.Ensure(_em);
            WorldTime time = _em.GetComponentData<WorldTime>(colony);
            time.Seconds += 4 * (double)WorldTime.DayLength;
            _em.SetComponentData(colony, time);
            Entity load = StockpileOps.Drop(_em, Item.Stone, 4, banner + new int3(3, 0, 3));
            GroundItem g = _em.GetComponentData<GroundItem>(load);
            g.WaitingSince = time.Seconds - 15.2 * WorldTime.DayLength / 24.0;
            _em.SetComponentData(load, g);
            DynamicBuffer<StockFlow> rows = _em.GetBuffer<StockFlow>(colony);
            for (int day = time.Day - 2; day <= time.Day; day++) rows.Add(new StockFlow { Day = day, Item = Item.Coal, Cause = FlowCause.Recipe, Out = 6 });
            yield return Frames(6);

            yield return Tab("Travando");
            int village = colony.Index;
            Assert.IsNotNull(_root.Q($"travando-{BottleneckKind.WaitingLoad}-{village}"), "a carga esperando");
            Assert.IsNotNull(_root.Q($"travando-{BottleneckKind.RunningOut}-{village}"), "o carvão acabando");
            yield return Shot("cidade-travando-linhas-1600", wrong, scrolls: true);

            VisualElement line = _root.Q($"travando-{BottleneckKind.NoFood}-{place.Index}");
            Assert.IsNotNull(line, "falta comida no posto");
            Click(line.Q<Button>("travando-ir"), "ver o estoque");
            yield return Frames(20);
            VisualElement card = _root.Q("estoque-" + place.Index);
            Assert.IsNotNull(card, "a aba Estoque, com o quadro do posto");
            VisualElement window = Get<VisualElement>("_windowBody");
            Assert.IsTrue(card.worldBound.Overlaps(window.worldBound), "à vista");
            Assert.AreEqual((int)ItemKinds.Of(Item.Bread) + 1, Get<int>("_stockCat"), "na comida");
            yield return Shot("cidade-travando-estoque-posto-1600", wrong, scrolls: true);
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }
    }
}
