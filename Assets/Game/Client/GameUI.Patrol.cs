using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    public partial class GameUI
    {
        VisualElement _routeOverlay, _routeCard, _routeLine;
        readonly List<PatrolPoint> _route = new();
        readonly List<VisualElement> _routePins = new();
        readonly List<Vector2> _projected = new();
        readonly Dictionary<Entity,int> _duty = new();
        int _group, _movePin = -1, _shift;
        bool _movingPins;
        byte _policy;

        void OpenPatrolMap(int group)
        {
            CloseSubmenu();
            PickTool(Tool.PatrolRoute);
            _group = group;
            _route.Clear();
            _duty.Clear();
            _movePin = -1;
            _movingPins = false;
            _shift = 1;
            foreach (var p in Patrols.Points(Em)) if (p.Group == group) _route.Add(p);
            _policy = _route.Count > 0 && _route[0].Policy > 0 ? _route[0].Policy : (byte)2;
            using var q = Em.CreateEntityQuery(typeof(Villager));
            using var people = q.ToEntityArray(Allocator.Temp);
            foreach (var e in people)
            {
                var v = Em.GetComponentData<Villager>(e);
                if (v.PatrolGroup == group && Patrols.Eligible(Em, e)) // EXTRA-2: o miliciano convocado também
                    _duty[e] = v.AlwaysDuty ? 2 : v.NightDuty ? 1 : 0;
            }
            foreach (int duty in _duty.Values) { _shift = duty; break; }
            BuildPatrolMap();
        }

        public void EndPatrol(bool save)
        {
            if (_routeOverlay == null) return;
            if (save)
            {
                var points = Patrols.Points(Em);
                for (int i = points.Length - 1; i >= 0; i--)
                    if (points[i].Group == _group) points.RemoveAt(i);
                foreach (var p in _route)
                    points.Add(new PatrolPoint { Cell = p.Cell, Watch = p.Watch, Policy = _policy, Group = _group });
                using var q = Em.CreateEntityQuery(typeof(Villager));
                using var people = q.ToEntityArray(Allocator.Temp);
                foreach (var e in people)
                {
                    if (_route.Count > 0 && _duty.TryGetValue(e,out int duty))
                        Patrols.Assign(Em,e,_group,duty == 1,duty == 2);
                    else if (Em.GetComponentData<Villager>(e).PatrolGroup == _group) Patrols.Assign(Em,e,0,false);
                }
            }
            _routeOverlay.RemoveFromHierarchy();
            _routeOverlay = null;
            if (ToolController.Instance.Current == Tool.PatrolRoute) PickTool(Tool.Select);
        }

        public void AddPatrolPoint(int3 feet)
        {
            if (_routeOverlay == null || _route.Exists(p => p.Cell.Equals(feet))) return;
            var point = new PatrolPoint { Cell = feet, Group = _group };
            if (_movePin >= 0)
            {
                point.Watch = _route[_movePin].Watch;
                _route[_movePin] = point;
                _movePin = -1;
            }
            else _route.Add(point);
            BuildPatrolMap();
        }

        void BuildPatrolMap()
        {
            _routeOverlay?.RemoveFromHierarchy();
            var layer = _routeOverlay = new VisualElement { pickingMode = PickingMode.Ignore };
            layer.style.position = Position.Absolute;
            layer.style.left = layer.style.right = layer.style.top = layer.style.bottom = 0;
            _hud.Add(layer);
            _routeLine = new VisualElement { pickingMode = PickingMode.Ignore };
            _routeLine.style.position = Position.Absolute;
            _routeLine.style.left = _routeLine.style.right = _routeLine.style.top = _routeLine.style.bottom = 0;
            _routeLine.generateVisualContent += PaintRoute;
            layer.Add(_routeLine);
            _routePins.Clear();
            for (int i=0; i<_route.Count; i++)
            {
                int index = i;
                var pin = Cozy.Button(_route[i].Watch ? "◆" : (i+1).ToString(), () =>
                {
                    if (_movingPins) _movePin = index;
                    else { var p = _route[index]; p.Watch = !p.Watch; _route[index] = p; }
                    BuildPatrolMap();
                }, _movePin == i ? Cozy.Sage : Cozy.Honey,12);
                pin.style.position = Position.Absolute;
                pin.style.width = pin.style.height = 28;
                pin.style.paddingLeft = pin.style.paddingRight = 0;
                pin.tooltip = _movingPins ? "Escolha o novo local no chão." : "Alternar parada de vigia";
                layer.Add(pin);
                _routePins.Add(pin);
            }
            var help = HudPanel(Cozy.Row(6),12,8);
            help.name = "patrol-header";
            help.style.position = Position.Absolute;
            help.style.top = 56;
            help.style.alignSelf = Align.Center;
            help.Add(Cozy.Txt("Traçando ronda",14,Cozy.Mel));
            help[0].style.marginRight = 14;
            help.Add(Cozy.Txt(_movePin >= 0 ? "Clique no novo local do ponto." :
                "Chão · novo ponto     Ponto · vigia     Enter · concluir     Esc · cancelar",12,Cozy.Creme));
            layer.Add(help);

            var left = HudPanel(Cozy.Column(),10,10);
            left.style.position = Position.Absolute;
            left.style.left = 16;
            left.style.top = 260;
            left.style.width = 202;
            left.Add(Cozy.SectionHead("Guardas livres"));
            var free = new ScrollView(ScrollViewMode.Vertical);
            free.style.maxHeight = 290;
            Cozy.StyleScroll(free);
            left.Add(free);
            layer.Add(left);

            var card = _routeCard = Cozy.Panel(Cozy.Column(),12);
            card.style.position = Position.Absolute;
            card.style.width = 338;
            card.style.backgroundColor = Cozy.Hex(0xD7BF94);
            var ink = Cozy.Moldura;
            var title = Cozy.Row(5);
            title.Add(Cozy.Txt($"Ronda {_group}",16,ink));
            title[0].style.flexGrow = 1;
            title.Add(Cozy.Txt(_route.Count == 1 ? "1 ponto" : $"{_route.Count} pontos",12,ink));
            card.Add(title);
            var crew = Cozy.Row(4);
            crew.style.flexWrap = Wrap.Wrap;
            var roster = new ScrollView(ScrollViewMode.Vertical);
            roster.style.maxHeight = 135;
            roster.Add(crew);
            card.Add(roster);
            bool day = false, night = false;
            using var q = Em.CreateEntityQuery(typeof(Villager));
            using var people = q.ToEntityArray(Allocator.Temp);
            foreach (var e in people)
            {
                var v = Em.GetComponentData<Villager>(e);
                if (!Patrols.Eligible(Em, e)) continue; // EXTRA-2: lutador de ofício ou miliciano convocado
                bool assigned = _duty.TryGetValue(e,out int duty);
                if (!assigned && v.PatrolGroup != 0 && v.PatrolGroup != _group) continue;
                var tile = assigned ? Cozy.Column() : Cozy.Row(5);
                tile.style.paddingTop = tile.style.paddingBottom = 4;
                tile.style.marginRight = 9;
                tile.style.marginBottom = 4;
                if (assigned) tile.style.minWidth = 54;
                else tile.style.backgroundColor = Cozy.Moldura;
                tile.style.alignItems = Align.Center;
                var face = Portraits.Element(v.VisualLook,v.Profession,36f);
                if (!assigned) face.style.marginRight = 8;
                face.pickingMode = PickingMode.Ignore;
                tile.Add(face);
                tile.Add(Cozy.Txt(v.Name.ToString(),12,assigned ? ink : Cozy.Creme));
                if (!Professions.Fights(v.Profession)) tile.Add(Cozy.Txt("Milícia",10,assigned ? ink : Cozy.Mel)); // EXTRA-2
                if (assigned)
                {
                    day |= duty != 1;
                    night |= duty != 0;
                    tile.Add(Cozy.Txt(duty == 2 ? "Sempre" : duty == 1 ? "Noite" : "Dia",10,ink));
                    tile.tooltip = "Clique para liberar";
                    tile.RegisterCallback<ClickEvent>(_ => { _duty.Remove(e); BuildPatrolMap(); });
                    crew.Add(tile);
                }
                else
                {
                    tile.tooltip = "Clique ou arraste até a ronda";
                    Vector2 origin = default;
                    VisualElement ghost = null;
                    tile.RegisterCallback<PointerDownEvent>(evt =>
                    {
                        if (evt.button != 0) return;
                        origin = evt.position;
                        tile.CapturePointer(evt.pointerId);
                    });
                    tile.RegisterCallback<PointerMoveEvent>(evt =>
                    {
                        if (!tile.HasPointerCapture(evt.pointerId) || Vector2.Distance(origin,evt.position) < 5) return;
                        if (ghost == null)
                        {
                            ghost = Portraits.Element(v.VisualLook,v.Profession,44f);
                            ghost.pickingMode = PickingMode.Ignore;
                            ghost.style.position = Position.Absolute;
                            layer.Add(ghost);
                        }
                        ghost.style.left = evt.position.x - 22;
                        ghost.style.top = evt.position.y - 22;
                    });
                    tile.RegisterCallback<PointerUpEvent>(evt =>
                    {
                        if (!tile.HasPointerCapture(evt.pointerId)) return;
                        tile.ReleasePointer(evt.pointerId);
                        ghost?.RemoveFromHierarchy();
                        ghost = null;
                        if (Vector2.Distance(origin,evt.position) > 6 && !card.worldBound.Contains(evt.position)) return;
                        _duty[e] = _shift;
                        BuildPatrolMap();
                    });
                    free.Add(tile);
                }
            }
            if (free.contentContainer.childCount == 0) free.Add(Cozy.Txt("Nenhum disponível",12,Cozy.CremeSuave));
            if (crew.childCount == 0) crew.Add(Cozy.Txt("Adicione um guarda pela lista à esquerda.",12,ink,wrap:true));
            bool mixed = false;
            foreach (int duty in _duty.Values) mixed |= duty != _shift;
            card.Add(Cozy.Seg(new[]{"Dia","Noite","Sempre"},mixed ? -1 : _shift,i =>
            {
                _shift = i;
                foreach (var member in new List<Entity>(_duty.Keys)) _duty[member] = i;
                BuildPatrolMap();
            },small:true));
            card.Add(Cozy.Seg(new[]{"Atacar","Avisar e segurar","Recuar"},_policy-1,i =>
            {
                _policy = (byte)(i+1);
                BuildPatrolMap();
            },small:true));
            card.Add(Cozy.Txt(day && night ? "Cobertura de dia e à noite" : night ? "Noite coberta · dia livre" :
                day ? "Dia coberto · noite livre" : "Sem cobertura",12,ink));
            var edit = Cozy.Row(4);
            edit.style.marginTop = 6;
            edit.Add(Cozy.Button(_movingPins ? "Parar de mover" : "Mover pontos",() =>
            { _movingPins = !_movingPins; _movePin = -1; BuildPatrolMap(); },Cozy.CreamDark,11));
            edit.Add(Cozy.Button("Desfazer ponto",() =>
            {
                if (_route.Count > 0) _route.RemoveAt(_route.Count-1);
                _movePin = -1;
                BuildPatrolMap();
            },Cozy.CreamDark,11));
            edit.Add(Cozy.Button("Apagar",() => { _route.Clear(); _duty.Clear(); _movePin = -1; BuildPatrolMap(); },Cozy.Telha,11));
            card.Add(edit);
            layer.Add(card);

            var bar = HudPanel(Cozy.Row(5),8,6);
            bar.style.position = Position.Absolute;
            bar.style.bottom = 96;
            bar.style.alignSelf = Align.Center;
            void Switch(int group) { EndPatrol(true); OpenPatrolMap(group); }
            bar.Add(Cozy.Button("◀",()=> Switch(math.max(1,_group-1)),Cozy.CreamDark,12));
            bar.Add(Cozy.Txt($"Ronda {_group}",13,Cozy.Mel));
            bar[1].style.marginLeft = bar[1].style.marginRight = 7;
            bar.Add(Cozy.Button("▶",()=> Switch(_group+1),Cozy.CreamDark,12));
            bar.Add(Cozy.Button("Nova ronda",() =>
            {
                int last = _group;
                foreach (var p in Patrols.Points(Em)) last = math.max(p.Group,last);
                Switch(last+1);
            },Cozy.Sage,12));
            bar.Add(Cozy.Button("Concluir",()=> EndPatrol(true),Cozy.Honey,12));
            bar.Add(Cozy.Button("Cancelar",()=> EndPatrol(false),Cozy.CreamDark,12));
            layer.Add(bar);
            UpdatePatrolMap();
        }

        void UpdatePatrolMap()
        {
            if (_routeOverlay == null) return;
            if (ToolController.Instance.Current != Tool.PatrolRoute || WindowOpen ||
                _submenu.style.display == DisplayStyle.Flex) { EndPatrol(false); return; }
            if (!_camera) return;
            var area = _hud.contentRect;
            _projected.Clear();
            float right = 225, middle = 0;
            for (int i=0;i<_route.Count;i++)
            {
                var view = _camera.WorldToViewportPoint((Vector3)(float3)_route[i].Cell + new Vector3(.5f,.1f,.5f));
                var pt = new Vector2(view.x*area.width,(1-view.y)*area.height);
                _routePins[i].style.display = view.z > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (view.z <= 0) continue;
                _routePins[i].style.left = pt.x - 14;
                _routePins[i].style.top = pt.y - 14;
                _projected.Add(pt);
                right = Mathf.Max(right,pt.x);
                middle += pt.y;
            }
            _routeCard.style.left = Mathf.Clamp(_projected.Count == 0 ? area.width - 350 : right+28,228,area.width-354);
            _routeCard.style.top = Mathf.Clamp(_projected.Count == 0 ? 180 : middle/_projected.Count - 96,106,Mathf.Max(106,area.height-476));
            _routeLine.MarkDirtyRepaint();
        }

        void PaintRoute(MeshGenerationContext context)
        {
            if (_projected.Count < 2) return;
            var painter = context.painter2D;
            painter.strokeColor = Cozy.Mel;
            painter.lineWidth = 3;
            painter.BeginPath();
            for (int i=0; i<(_projected.Count == 2 ? 1 : _projected.Count); i++)
            {
                var a = _projected[i];
                var b = _projected[(i+1)%_projected.Count];
                var delta = b-a;
                float length = delta.magnitude;
                if (length < 1) continue;
                for (float step=0; step<length && step<4096; step+=14)
                {
                    painter.MoveTo(a + delta*(step/length));
                    painter.LineTo(a + delta*(Mathf.Min(length,step+8)/length));
                }
            }
            painter.Stroke();
        }
    }
}
