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
            var places = new List<Entity> { Settlements.Village(em) };
            foreach (Entity post in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(post);
                if (p.Phase == OutpostPhase.Founded && p.Place != Entity.Null && em.Exists(p.Place)) places.Add(p.Place);
            }
            var columns = Cozy.Row(0);
            columns.style.alignItems = Align.FlexStart;
            VisualElement left = Cozy.Column(), right = Cozy.Column();
            left.style.flexGrow = 1;
            left.style.flexBasis = 0;
            left.style.minWidth = 0;
            columns.Add(left);
            if (places.Count > 1)
            {
                right.style.flexGrow = 1;
                right.style.flexBasis = 0;
                right.style.minWidth = 0;
                right.style.marginLeft = 20;
                columns.Add(right);
            }
            for (int i = 0; i < places.Count; i++)
            {
                VisualElement column = i == 0 ? left : right;
                VisualElement section = StuckSection(em, places[i]);
                if (column.childCount > 0) section.style.marginTop = 18;
                column.Add(section);
            }
            Add(columns);
        }

        VisualElement StuckSection(EntityManager em, Entity place)
        {
            string name = Settlements.Name(em, place);
            var lines = new List<Bottleneck>();
            foreach (Bottleneck b in _bottlenecks.Lines)
                if (b.Place == place && !_bottlenecks.IsSilenced(b.Key)) lines.Add(b);
            VisualElement section = Cozy.Section(name, "icons/flag", extra: lines.Count.ToString());
            VisualElement list = Cozy.Inset();
            foreach (Bottleneck b in lines) list.Add(StuckRow(b, list.childCount == 0));
            section.Add(list);
            if (lines.Count == 0)
            {
                Label none = Cozy.Txt($"Nada travando em {name}", 14f, Cozy.Creme);
                none.style.unityTextAlign = TextAnchor.MiddleCenter;
                none.style.marginTop = 40;
                none.style.marginBottom = 40;
                section.Add(none);
            }
            return section;
        }

        /// <summary>A line: its picture, what and where, "grave" for the worst, the moon that silences it.</summary>
        VisualElement StuckRow(Bottleneck b, bool first)
        {
            var row = Cozy.ListRow(first, 52);
            row.tooltip = "Ir até lá";
            VisualElement icon = b.Kind switch
            {
                BottleneckKind.NoFood => Cozy.ItemIcon(Item.Bread, 28f),
                BottleneckKind.NoBed => Cozy.ItemIcon(Item.Bed, 28f),
                BottleneckKind.NoPlace => Cozy.ItemIcon(b.Item, 28f),
                BottleneckKind.SiteStopped => Cozy.Icon("icons/house", Cozy.Telha, 28f),
                BottleneckKind.OrdersStopped => Cozy.Icon("icons/hammer", Cozy.Mel, 28f),
                BottleneckKind.Idle => Cozy.Icon("icons/people", Cozy.Ceu, 28f),
                BottleneckKind.CartStopped => Cozy.Icon("icons/pouch", Cozy.Mel, 28f),
                BottleneckKind.PenNoCouple => Cozy.Icon(KindIcon(b.Target != Entity.Null && Em.Exists(b.Target) && Em.HasComponent<Pen>(b.Target) ? Em.GetComponentData<Pen>(b.Target).Kind : AnimalKind.Sheep), Cozy.Creme, 28f),
                BottleneckKind.Freezing => Cozy.ItemIcon(Item.FurCoat, 28f), // H4-3 (provisório: o ícone do casaco)
                _ => Cozy.Icon("icons/folha", Cozy.Broto, 28f),
            };
            icon.style.marginRight = 12;
            row.Add(icon);
            var words = Cozy.Column();
            words.pickingMode = PickingMode.Ignore;
            words.Add(Cozy.Txt(b.Title, 14f, Cozy.Creme));
            Label where = Cozy.Txt(b.Detail, 11f, Cozy.CremeSuave);
            where.style.marginTop = 1;
            words.Add(where);
            row.Add(words);
            row.Add(Cozy.Grow());
            if (b.Grave)
            {
                VisualElement grave = Cozy.Chip("grave", Cozy.ChipKind.Alarm);
                grave.style.marginRight = 12;
                row.Add(grave);
            }
            string key = b.Key;
            Button quiet = Cozy.Btn("", () =>
            {
                _bottlenecks.Silence(key);
                RefreshStuck();
                RenderWindow();
            }, Cozy.BtnKind.Secondary, "icons/lua", small: true);
            quiet.tooltip = $"Silenciar por {BottleneckRules.SilenceDays:0} dias";
            // The moon silences; the rest of the line goes to the problem.
            quiet.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            row.Add(quiet);
            Color rest = new Color(0, 0, 0, 0), lit = new Color(Cozy.MadeiraClara.r, Cozy.MadeiraClara.g, Cozy.MadeiraClara.b, 0.35f);
            row.RegisterCallback<PointerEnterEvent>(_ => row.style.backgroundColor = lit);
            row.RegisterCallback<PointerLeaveEvent>(_ => row.style.backgroundColor = rest);
            Bottleneck line = b;
            row.RegisterCallback<ClickEvent>(_ =>
            {
                Sounds.Ui("select", 0.3f);
                GoToStuck(line);
            });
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
                    if (b.Place == Settlements.Village(em)) SelectTab("Estoque");
                    else
                    {
                        _outpostSelected = Outposts.OfPlace(em, b.Place);
                        OpenWindow("postos");
                    }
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
