using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// H3-5 A, "O que está travando" (Gargalos B chosen on 19/12): a tab of the town window with
    /// the lines grouped by place (the village on the left, the outposts on the right), each one
    /// going where the problem is on a click and silenced for 3 days by its moon; and a button by
    /// the clock with how many there are.
    /// </summary>
    public partial class GameUI
    {
        readonly Bottlenecks _bottlenecks = new Bottlenecks();
        VisualElement _stuckButton;
        Label _stuckCount;
        bool _stuckFresh;

        /// <summary>Tests and captures: the panel's lines as they are now.</summary>
        public Bottlenecks Stuck => _bottlenecks;

        /// <summary>The button by the clock: the warning sign and how many lines there are.</summary>
        VisualElement BuildStuckButton()
        {
            _stuckButton = HudPanel(Cozy.Row(0), 12f, 6f);
            _stuckButton.style.alignItems = Align.Center;
            _stuckButton.style.minHeight = 36;
            _stuckButton.tooltip = "O que está travando";
            _stuckButton.RegisterCallback<ClickEvent>(_ =>
            {
                Sounds.Ui("click", 0.3f);
                ToggleWindow("cidade", "Travando");
            });
            _stuckButton.Add(Cozy.Icon("icons/aviso", Cozy.Mel, 24f));
            _stuckCount = Cozy.Txt("", 11f, Cozy.Creme);
            _stuckCount.style.minWidth = 20;
            _stuckCount.style.height = 20;
            _stuckCount.style.marginLeft = 8;
            _stuckCount.style.paddingLeft = _stuckCount.style.paddingRight = 5;
            _stuckCount.style.unityTextAlign = TextAnchor.MiddleCenter;
            _stuckCount.style.backgroundColor = Cozy.Alarme;
            Cozy.Border(_stuckCount, Cozy.Moldura, 2f);
            _stuckCount.pickingMode = PickingMode.Ignore;
            _stuckButton.Add(_stuckCount);
            return _stuckButton;
        }

        /// <summary>A few times a second: the lines worked out again once an hour of the game; the count.</summary>
        void RefreshStuck()
        {
            if (_stuckButton == null) return;
            _bottlenecks.Refresh(Em);
            int n = _bottlenecks.Count;
            _stuckCount.text = n.ToString();
            _stuckCount.style.display = n > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>The town window's "Travando" tab.</summary>
        void StuckTab()
        {
            EntityManager em = Em;
            // Opening the tab works the lines out at once; after that, once an hour.
            _bottlenecks.Refresh(em, force: !_stuckFresh);
            _stuckFresh = true;
            List<Entity> places = TownPlaces(em);
            var cards = Cozy.Row(0);
            cards.name = "travando-lugares";
            cards.style.marginBottom = 0;
            cards.style.flexWrap = Wrap.Wrap;
            cards.style.alignItems = Align.FlexStart;
            for (int i = 0; i < places.Count; i++)
            {
                VisualElement card = StuckSection(em, places[i]);
                card.style.width = places.Count == 1 ? Length.Percent(100) : Length.Percent(49.5f);
                card.style.marginRight = places.Count > 1 && i % 2 == 0 ? Length.Percent(1) : new Length(0);
                card.style.marginBottom = 11;
                cards.Add(card);
            }
            Add(cards);
            var foot = Cozy.Row(0);
            foot.style.marginBottom = 0;
            var when = new WorldTime { Seconds = _bottlenecks.WorkedAt };
            foot.Add(Cozy.Txt($"Atualizado às {(int)when.Hour:00}:{(int)((when.Hour - (int)when.Hour) * 60f) / 10 * 10:00}", 15f, Cozy.CremeSuave));
            foot.Add(Cozy.Grow());
            Button again = Cozy.BotaoGuia("Atualizar", () => { _stuckFresh = false; RefreshStuck(); RenderWindow(); }, altura: 36f);
            again.name = "travando-atualizar";
            foot.Add(again);
            Add(foot);
        }

        VisualElement StuckSection(EntityManager em, Entity place)
        {
            var lines = new List<Bottleneck>();
            foreach (Bottleneck b in _bottlenecks.Lines)
                if (b.Place == place && !_bottlenecks.IsSilenced(b.Key)) lines.Add(b);
            VisualElement card = Section(Settlements.Name(em, place), lines.Count == 0 ? null : lines.Count == 1 ? "1 pendência" : $"{lines.Count} pendências");
            foreach (Bottleneck b in lines) card.Add(StuckRow(b));
            if (lines.Count == 0)
            {
                Label none = Cozy.Txt("Nada travando", 17f, Cozy.Ganho);
                none.style.marginTop = none.style.marginBottom = 8;
                card.Add(none);
            }
            return card;
        }

        static string StuckGo(BottleneckKind kind) => kind switch
        {
            BottleneckKind.NoFood or BottleneckKind.RunningOut => "Ver estoque",
            BottleneckKind.NoBed => "Ver morador",
            BottleneckKind.SiteStopped => "Ver obra",
            BottleneckKind.OrdersStopped => "Ver pedidos",
            BottleneckKind.Idle => "Ver moradores",
            BottleneckKind.CartStopped or BottleneckKind.CartWorn => "Ver carroça",
            BottleneckKind.PenNoCouple or BottleneckKind.PastureEnding => "Ver cercado",
            _ => "Ir até lá",
        };

        /// <summary>A line: its picture, what and why, the button that goes there, the moon that silences it.</summary>
        VisualElement StuckRow(Bottleneck b)
        {
            VisualElement icon = b.Kind switch
            {
                BottleneckKind.NoFood => Cozy.Icone("bread", 34f),
                BottleneckKind.NoBed => Cozy.ItemIcon(Item.Bed, 34f),
                BottleneckKind.NoPlace or BottleneckKind.WaitingLoad or BottleneckKind.RunningOut => Cozy.ItemIcon(b.Item, 34f),
                BottleneckKind.SiteStopped => Cozy.Icone("house", 34f),
                BottleneckKind.OrdersStopped => Cozy.Icone("hammer", 34f),
                BottleneckKind.Idle => Cozy.Icone("people", 34f),
                BottleneckKind.CartStopped or BottleneckKind.CartWorn => Cozy.Icon("icons/pouch", Cozy.Mel, 32f),
                BottleneckKind.PenNoCouple => Cozy.Icon(KindIcon(b.Target != Entity.Null && Em.Exists(b.Target) && Em.HasComponent<Pen>(b.Target) ? Em.GetComponentData<Pen>(b.Target).Kind : AnimalKind.Sheep), Cozy.Creme, 32f),
                BottleneckKind.AnimalTied => Cozy.Icon(KindIcon(Em.Exists(b.Target) && Em.HasComponent<Animal>(b.Target) ? Em.GetComponentData<Animal>(b.Target).Kind : AnimalKind.Sheep), Cozy.Creme, 32f),
                BottleneckKind.Freezing => Cozy.ItemIcon(Item.FurCoat, 34f), // H4-3 (provisório: o ícone do casaco)
                _ => Cozy.Icone("wheat", 34f),
            };
            var right = Cozy.Row(0);
            right.style.marginBottom = 0;
            if (b.Grave)
            {
                Label grave = Cozy.Txt("Grave", 15f, Cozy.Falta);
                grave.style.marginRight = 10;
                right.Add(grave);
            }
            Bottleneck line = b;
            // EXTRA-7: o cercado sem casal leva direto a quem vende.
            if (b.Kind == BottleneckKind.PenNoCouple && Em.Exists(b.Target) && Em.HasComponent<Pen>(b.Target)
                && AnimalTrade.Seller(Em, Em.GetComponentData<Pen>(b.Target).Kind, out Entity seller) == SellerState.Known)
            {
                Button buy = Cozy.BotaoGuia("Comprar", () => OpenAnimalMarket(seller), altura: 34f, tamanho: 15f);
                buy.name = "travando-comprar";
                buy.style.marginRight = 6;
                right.Add(buy);
            }
            Button go = Cozy.BotaoGuia(StuckGo(b.Kind), () => GoToStuck(line), altura: 34f, tamanho: 15f);
            go.name = "travando-ir";
            right.Add(go);
            string key = b.Key;
            Button quiet = Cozy.BotaoGuia("", () =>
            {
                _bottlenecks.Silence(key);
                RefreshStuck();
                RenderWindow();
            }, altura: 34f);
            quiet.name = "travando-silenciar";
            quiet.Add(Cozy.Icon("icons/lua", Cozy.Creme, 20f));
            quiet.tooltip = $"Silenciar por {BottleneckRules.SilenceDays:0} dias";
            quiet.style.marginLeft = 6;
            right.Add(quiet);
            // O lugar já está na faixa do quadro.
            string detail = b.Detail ?? "", place = Em.Exists(b.Place) ? Settlements.Name(Em, b.Place) : "";
            if (place.Length > 0 && detail.StartsWith(place)) detail = detail.Substring(place.Length).TrimStart(' ', '·');
            VisualElement row = Cozy.Entrada(icon, b.Title, Capital(detail), right, b.Grave ? Cozy.Falta : (Color?)null, 6f);
            row.name = "travando-" + b.Kind + "-" + b.Place.Index;
            row.Query<Label>().ForEach(l => { if (l.parent != right) l.style.whiteSpace = WhiteSpace.Normal; });
            return row;
        }

        /// <summary>Where a line takes the player: the screen that sorts it out, or the camera to the spot.</summary>
        void GoToStuck(Bottleneck b)
        {
            EntityManager em = Em;
            void Look(int3 at)
            {
                Rig?.ToSurface();
                Rig?.MoveTo(new Vector3(at.x + 0.5f, at.y, at.z + 0.5f));
            }
            switch (b.Kind)
            {
                case BottleneckKind.NoFood:
                case BottleneckKind.RunningOut:
                    OpenStock(b.Place, b.Item);
                    return;
                case BottleneckKind.OrdersStopped:
                    _ordersBlocked = true;
                    _craftFilter = null;
                    _stationFilter = null;
                    OpenWindow("oficina", "Pedidos");
                    return;
                case BottleneckKind.Idle:
                    OpenWindow("moradores");
                    return;
                case BottleneckKind.CartWorn: AbrirCarroca(b.Target); return;
                case BottleneckKind.CartStopped:
                    // Falta rampa ou ponte: direto ao lugar, com a ferramenta na mão (como o alerta).
                    if (b.Target != Entity.Null && em.Exists(b.Target) && em.HasComponent<Outpost>(b.Target)
                        && BarrierOf(em, em.GetComponentData<Outpost>(b.Target).Cart, out CartBarrier barrier)) { GoToBarrier(barrier.Cell, barrier.Bridge); return; }
                    _outpostSelected = b.Target;
                    OpenWindow("postos");
                    return;
                case BottleneckKind.SiteStopped when b.Target != Entity.Null && em.Exists(b.Target):
                    if (b.HasSpot) Look(b.Spot);
                    OpenSite(b.Target);
                    return;
                case BottleneckKind.PenNoCouple or BottleneckKind.PastureEnding when b.Target != Entity.Null && em.Exists(b.Target):
                    Look(b.Spot);
                    OpenPen(b.Target, b.Spot);
                    return;
                case BottleneckKind.NoBed when b.Target != Entity.Null && em.Exists(b.Target):
                    ColonyRenderSystem.Selected = b.Target;
                    break;
            }
            if (b.HasSpot) Look(b.Spot);
            CloseWindow();
        }
    }
}
