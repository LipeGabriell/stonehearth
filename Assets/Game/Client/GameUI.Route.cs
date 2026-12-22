using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// EXTRA-2, a ficha do caminho (prancha Caminho-B, com as peças do guia): o mapa do conhecido à
    /// esquerda com a linha dos pontos, cada trecho pintado pelo chão que domina nele, e a rota livre
    /// pontilhada; a ficha lateral à direita com os trechos (chão e passo, o que falta, escada,
    /// trecho conhecido), o total e a diferença para a rota livre. Os pontos vão no mapa ou no mundo
    /// (a ferramenta é a da ronda: chão põe ponto, mover, desfazer, apagar, Enter conclui, Esc
    /// cancela). O caminho concluído fica com a ordem (a tela que manda o grupo usa-o); na linha da
    /// carroça, fica guardado nela; num grupo na estrada, muda o caminho dele.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>Para quem o caminho é traçado.</summary>
        sealed class WayOrder
        {
            public string Key, Title;
            public int3 From, To;
            public bool Cart;
            /// <summary>A linha fixa da carroça (posto, vila vizinha): concluir guarda o caminho nela.</summary>
            public Entity Line;
            /// <summary>Um grupo já na estrada: concluir muda os pontos dele.</summary>
            public Entity Group;
            /// <summary>Reabre a tela que pediu o caminho.</summary>
            public System.Action After;
            /// <summary>A janela que estava aberta quando a ficha abriu, para voltar a ela.</summary>
            public System.Action Back;
        }

        /// <summary>Os caminhos concluídos para as ordens ainda não dadas, por chave ("ataque", "ajuda"...).</summary>
        readonly Dictionary<string, List<int3>> _wayDrafts = new Dictionary<string, List<int3>>();
        /// <summary>As ordens (por chave) com a volta mais rápida escolhida em vez da volta pelos mesmos pontos.</summary>
        readonly HashSet<string> _wayFast = new HashSet<string>();
        bool _wayBackFast;
        WayOrder _way;
        readonly List<int3> _wayPoints = new List<int3>();
        VisualElement _wayLayer, _wayMap, _wayLine;
        Label _wayHint;
        ScrollView _wayBody;
        readonly List<VisualElement> _wayMapPins = new List<VisualElement>(), _wayWorldPins = new List<VisualElement>();
        readonly TravelSystem.RoutePreview _waySeen = new TravelSystem.RoutePreview();
        int _wayTicket;
        bool _wayWaiting, _wayMoving;
        int _wayMove = -1;
        // O enquadramento do mapa: o canto (mínimo) em blocos e blocos por pixel.
        float2 _wayOrigin;
        float _wayScale = 1f;

        /// <summary>Os pontos concluídos para uma ordem (null: rota livre).</summary>
        IReadOnlyList<int3> WayDraft(string key) => _wayDrafts.TryGetValue(key, out List<int3> l) && l.Count > 0 ? l : null;

        /// <summary>Dá a ordem com o caminho concluído para ela (sem caminho, a rota livre).</summary>
        T WithWay<T>(string key, System.Func<T> send) => Routes.With(Em, WayDraft(key), send, _wayFast.Contains(key));

        /// <summary>O botão "Traçar caminho" das telas que mandam um grupo; com caminho, quantos pontos e o "Usar o caminho livre".</summary>
        VisualElement WayButton(string key, string title, int3 from, int3 to, bool cart, System.Action after, Entity line = default, Entity group = default, string label = "Traçar caminho")
        {
            var row = Cozy.Row(4);
            row.style.marginTop = 4;
            int saved = 0;
            if (line != Entity.Null && Em.Exists(line) && Em.HasBuffer<RouteSaved>(line)) saved = Em.GetBuffer<RouteSaved>(line).Length;
            else if (group != Entity.Null && Em.Exists(group) && Em.HasBuffer<TravelVia>(group)) saved = Em.GetBuffer<TravelVia>(group).Length;
            else if (WayDraft(key) != null) saved = WayDraft(key).Count;
            var order = new WayOrder { Key = key, Title = title, From = from, To = to, Cart = cart, Line = line, Group = group, After = after };
            Button b = Cozy.Btn(saved > 0 ? $"Caminho · {saved} {(saved == 1 ? "ponto" : "pontos")}" : label, () => OpenWay(order),
                Cozy.BtnKind.Secondary, "icons/mapa", small: true);
            b.name = "tracar-caminho";
            row.Add(b);
            if (saved > 0)
            {
                Button free = Cozy.Btn("Usar o caminho livre", () =>
                {
                    if (line != Entity.Null) Routes.Forget(Em, line);
                    else if (group != Entity.Null) Routes.Change(Em, group, null, out _);
                    else _wayDrafts.Remove(key);
                    after?.Invoke();
                }, Cozy.BtnKind.Ghost, small: true);
                row.Add(free);
            }
            return row;
        }

        // ------------------------------------------------------------------ abrir e fechar

        void OpenWay(WayOrder order)
        {
            string kind = _windowKind, tab = _windowTab;
            bool window = WindowOpen;
            CloseSubmenu();
            if (window) CloseWindow();
            if (_way != null) { _way.After = _way.Back = null; EndWay(false); } // outra ficha aberta: fecha sem reabrir a tela dela
            _way = order;
            order.Back = window ? () => OpenWindow(kind, tab) : (System.Action)null;
            _wayPoints.Clear();
            if (order.Line != Entity.Null) Routes.Kept(Em, order.Line, _wayPoints);
            else if (order.Group != Entity.Null && Em.Exists(order.Group) && Em.HasBuffer<TravelVia>(order.Group))
            {
                // Na estrada: só os pontos que faltam (os passados ficam no grupo).
                int tail = TravelSystem.TailOf(Em, order.Group);
                foreach (TravelVia v in Em.GetBuffer<TravelVia>(order.Group)) if (v.Index < 0 || v.Index > tail) _wayPoints.Add(v.Cell);
            }
            else if (WayDraft(order.Key) != null) _wayPoints.AddRange(WayDraft(order.Key));
            Entity marked = order.Line != Entity.Null ? order.Line : order.Group;
            _wayBackFast = marked != Entity.Null ? Em.Exists(marked) && Em.HasComponent<RouteFastReturn>(marked) : _wayFast.Contains(order.Key);
            _wayMove = -1;
            _wayMoving = false;
            PickTool(Tool.TravelRoute);
            BuildWay();
            ReplanWay();
        }

        /// <summary>Testes e capturas: abre a ficha do caminho de uma linha de carroça (ou de uma ordem) com estes pontos.</summary>
        public void OpenWayForTests(string title, int3 from, int3 to, bool cart, Entity line, IReadOnlyList<int3> points)
        {
            OpenWay(new WayOrder { Key = "teste", Title = title, From = from, To = to, Cart = cart, Line = line });
            _wayPoints.Clear();
            if (points != null) _wayPoints.AddRange(points);
            BuildWay();
            ReplanWay();
        }

        /// <summary>Fecha a ficha: com keep, o caminho fica com a ordem (ou na linha, ou no grupo).</summary>
        public void EndWay(bool keep)
        {
            if (_way == null) return;
            WayOrder order = _way;
            if (keep)
            {
                if (order.Line != Entity.Null) Routes.Keep(Em, order.Line, _wayPoints, _wayBackFast && _wayPoints.Count > 0);
                else if (order.Group != Entity.Null)
                {
                    if (!Routes.Change(Em, order.Group, _wayPoints, out string why)) { if (ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + why + "."; }
                    else Routes.FastReturn(Em, order.Group, _wayBackFast && _wayPoints.Count > 0);
                }
                else if (_wayPoints.Count > 0)
                {
                    _wayDrafts[order.Key] = new List<int3>(_wayPoints);
                    if (_wayBackFast) _wayFast.Add(order.Key);
                    else _wayFast.Remove(order.Key);
                }
                else _wayDrafts.Remove(order.Key);
            }
            _way = null;
            TravelSys()?.DropPreview();
            _wayLayer?.RemoveFromHierarchy();
            _wayLayer = null;
            if (ToolController.Instance != null && ToolController.Instance.Current == Tool.TravelRoute) PickTool(Tool.Select);
            order.Back?.Invoke();
            order.After?.Invoke();
        }

        TravelSystem TravelSys() => Em.World.GetExistingSystemManaged<TravelSystem>();

        /// <summary>Um ponto novo (o chão clicado no mundo ou no mapa), ou o ponto sendo movido.</summary>
        public void AddWayPoint(int3 at)
        {
            if (_way == null) return;
            ToolController tools = ToolController.Instance;
            if (_wayMove < 0 && _wayPoints.Count >= RouteRules.MaxPoints) { Refuse($"no máximo {RouteRules.MaxPoints} pontos"); return; }
            if (!Routes.Drawn(Em, at)) { Refuse("fora do mapa conhecido"); return; }
            int3? previous = _wayMove >= 0 ? (_wayMove > 0 ? _wayPoints[_wayMove - 1] : (int3?)null) : _wayPoints.Count > 0 ? _wayPoints[_wayPoints.Count - 1] : (int3?)null;
            if (!Routes.Snap(Em, at, previous, out int3 feet, out string why)) { Refuse(why); return; }
            if (_wayMove >= 0) { _wayPoints[_wayMove] = feet; _wayMove = -1; }
            else _wayPoints.Add(feet);
            if (tools != null) tools.Message = null;
            Sounds.Ui("click", 0.3f);
            BuildWay();
            ReplanWay();

            void Refuse(string reason)
            {
                if (tools != null) tools.Message = Capital(reason) + ".";
                Sounds.Ui("error", 0.45f);
            }
        }

        void ReplanWay()
        {
            if (_way == null) return;
            TravelSystem travel = TravelSys();
            _wayTicket = travel != null ? travel.Preview(_way.From, _way.To, _wayPoints, _way.Cart) : 0;
            _wayWaiting = _wayTicket != 0;
            BuildWaySheet();
        }

        // ------------------------------------------------------------------ o desenho

        void BuildWay()
        {
            _wayLayer?.RemoveFromHierarchy();
            var layer = _wayLayer = new VisualElement { pickingMode = PickingMode.Ignore, name = "caminho" };
            layer.style.position = Position.Absolute;
            layer.style.left = layer.style.right = layer.style.top = layer.style.bottom = 0;
            _hud.Add(layer);

            // A linha e os pinos no mundo, como na ronda.
            _wayLine = new VisualElement { pickingMode = PickingMode.Ignore };
            _wayLine.style.position = Position.Absolute;
            _wayLine.style.left = _wayLine.style.right = _wayLine.style.top = _wayLine.style.bottom = 0;
            _wayLine.generateVisualContent += PaintWayInWorld;
            layer.Add(_wayLine);
            _wayWorldPins.Clear();
            for (int i = 0; i < _wayPoints.Count; i++)
            {
                VisualElement pin = WayPin(i, 26f);
                layer.Add(pin);
                _wayWorldPins.Add(pin);
            }

            // O mapa do conhecido, à esquerda da ficha.
            var frame = Cozy.Moldura4(Cozy.Column());
            frame.name = "caminho-mapa";
            frame.style.position = Position.Absolute;
            frame.style.left = 8;
            frame.style.top = TopoLivre + 4;
            frame.style.bottom = BaseLivre + 2;
            frame.style.right = Cozy.LarguraFichaLateral + 40;
            frame.style.paddingLeft = frame.style.paddingRight = frame.style.paddingTop = frame.style.paddingBottom = 7;
            frame.pickingMode = PickingMode.Position;
            _wayMap = new VisualElement { name = "caminho-desenho" };
            _wayMap.style.flexGrow = 1;
            _wayMap.style.overflow = Overflow.Hidden;
            _wayMap.style.backgroundColor = Cozy.Hex(0x4A6B3B);
            _wayMap.generateVisualContent += PaintWayMap;
            _wayMap.RegisterCallback<GeometryChangedEvent>(_ => PlaceMapPins());
            _wayMap.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                float2 xz = MapToWorld(e.localPosition);
                int2 c = (int2)math.floor(xz);
                int y = TerrainGenerator.SurfaceHeight(c.x, c.y, VoxelWorldBootstrap.TerrainContextOf(Em)) + 1;
                VoxelReader reader = VoxelReader.Create(Em);
                if (reader.IsLoaded(new int3(c.x, y, c.y)) && Nav.TryStandNear(ref reader, c, y, 12, out int3 near)) y = near.y;
                AddWayPoint(new int3(c.x, y, c.y));
                e.StopPropagation();
            });
            frame.Add(_wayMap);
            _wayMapPins.Clear();
            for (int i = 0; i < _wayPoints.Count; i++)
            {
                VisualElement pin = WayPin(i, 24f);
                _wayMap.Add(pin);
                _wayMapPins.Add(pin);
            }
            foreach ((int3 at, string name) in new[] { (_way.From, "Saída"), (_way.To, _way.Title) })
            {
                Label tag = Cozy.Txt(name, 12f, Cozy.Creme);
                tag.style.position = Position.Absolute;
                tag.style.backgroundColor = Cozy.CabecalhoFundo;
                Cozy.Border(tag, Cozy.Mel, 2f);
                tag.style.paddingLeft = tag.style.paddingRight = 5;
                tag.userData = at;
                tag.pickingMode = PickingMode.Ignore;
                _wayMap.Add(tag);
                _wayMapPins.Add(tag);
            }
            _wayHint = Cozy.Txt("", 13f, Cozy.Creme);
            _wayHint.style.position = Position.Absolute;
            _wayHint.style.left = 8;
            _wayHint.style.bottom = 6;
            _wayHint.pickingMode = PickingMode.Ignore;
            _wayMap.Add(_wayHint);
            layer.Add(frame);

            // A ficha lateral.
            VisualElement sheet = Cozy.FichaLateral($"Caminho · {_way.Title}", "flag", () => EndWay(false), out _wayBody, out _);
            sheet.name = "caminho-ficha";
            layer.Add(sheet);
            FrameWay();
            BuildWaySheet();
        }

        /// <summary>O pino numerado (o da ronda): clicado movendo, ele é o que vai mudar de lugar.</summary>
        VisualElement WayPin(int i, float size)
        {
            int index = i;
            Button pin = Cozy.Button((i + 1).ToString(), () =>
            {
                if (!_wayMoving) return;
                _wayMove = index;
                BuildWay();
            }, _wayMove == i ? Cozy.Sage : Cozy.Honey, 12);
            pin.style.position = Position.Absolute;
            pin.style.width = pin.style.height = size;
            pin.style.paddingLeft = pin.style.paddingRight = pin.style.paddingTop = pin.style.paddingBottom = 0;
            pin.style.marginLeft = pin.style.marginTop = 0;
            pin.userData = _wayPoints[i];
            pin.tooltip = _wayMoving ? "Escolha este ponto e clique no novo lugar" : null;
            return pin;
        }

        /// <summary>O enquadramento: a saída, o destino, os pontos e a rota livre, com folga, quadrado.</summary>
        void FrameWay()
        {
            float2 lo = math.min(_way.From.xz, _way.To.xz), hi = math.max(_way.From.xz, _way.To.xz);
            foreach (int3 p in _wayPoints) { lo = math.min(lo, p.xz); hi = math.max(hi, p.xz); }
            foreach (int3 p in _waySeen.Free) { lo = math.min(lo, p.xz); hi = math.max(hi, p.xz); }
            float2 size = hi - lo;
            float side = math.max(64f, math.cmax(size)) * 1.3f;
            float2 middle = (lo + hi) * 0.5f;
            _wayOrigin = middle - side * 0.5f;
            Rect r = _wayMap?.contentRect ?? default;
            float px = float.IsNaN(r.width) || r.width <= 0f ? 600f : math.min(r.width, r.height);
            _wayScale = side / math.max(1f, px);
        }

        /// <summary>Blocos para pixels do mapa (o norte, +z, para cima), centrado no retângulo.</summary>
        Vector2 WorldToMap(float2 xz)
        {
            Rect r = _wayMap.contentRect;
            float side = math.min(r.width, r.height);
            float ox = (r.width - side) * 0.5f, oy = (r.height - side) * 0.5f;
            float2 local = (xz - _wayOrigin) / _wayScale;
            return new Vector2(ox + local.x, oy + side - local.y);
        }

        float2 MapToWorld(Vector2 p)
        {
            Rect r = _wayMap.contentRect;
            float side = math.min(r.width, r.height);
            float ox = (r.width - side) * 0.5f, oy = (r.height - side) * 0.5f;
            return _wayOrigin + new float2(p.x - ox, side - (p.y - oy)) * _wayScale;
        }

        void PlaceMapPins()
        {
            if (_wayMap == null || _way == null) return;
            FrameWay();
            foreach (VisualElement pin in _wayMapPins)
            {
                if (!(pin.userData is int3 at)) continue;
                Vector2 p = WorldToMap(((float3)at).xz + 0.5f);
                float w = float.IsNaN(pin.resolvedStyle.width) || pin.resolvedStyle.width <= 0f ? 24f : pin.resolvedStyle.width;
                float h = float.IsNaN(pin.resolvedStyle.height) || pin.resolvedStyle.height <= 0f ? 24f : pin.resolvedStyle.height;
                bool tag = pin is Label;
                pin.style.left = p.x - (tag ? 0f : w * 0.5f);
                pin.style.top = p.y - (tag ? h + 14f : h * 0.5f);
            }
            _wayMap.MarkDirtyRepaint();
        }

        static Color WayInk(int ground) => ground == 2 ? Cozy.Hex(0xF2C04E) : ground == 1 ? Cozy.Hex(0xD9A35B) : Cozy.Hex(0xE8D6A8);

        void PaintWayMap(MeshGenerationContext ctx)
        {
            if (_way == null) return;
            Rect r = _wayMap.contentRect;
            if (float.IsNaN(r.width) || r.width <= 0f) return;
            Painter2D p = ctx.painter2D;
            // As regiões: a conhecida mais clara, a não vista escura (o mapa só desenha o conhecido).
            Entity colony = Colony.Ensure(Em);
            int2 home = Em.HasComponent<ColonyBanner>(colony) ? Regions.Of(Em.GetComponentData<ColonyBanner>(colony).Cell.xz) : new int2(-99);
            float2 a = MapToWorld(new Vector2(0, r.height)), b = MapToWorld(new Vector2(r.width, 0));
            int2 r0 = Regions.Of((int2)math.floor(math.min(a, b))), r1 = Regions.Of((int2)math.floor(math.max(a, b)));
            for (int z = r0.y; z <= r1.y; z++)
            for (int x = r0.x; x <= r1.x; x++)
            {
                int2 region = new int2(x, z);
                bool known = region.Equals(home) || Journeys.Known(Em, colony, region);
                Vector2 c0 = WorldToMap(region * Regions.Size), c1 = WorldToMap(region * Regions.Size + Regions.Size);
                p.fillColor = known ? Cozy.Hex((x + z & 1) == 0 ? 0x557A43 : 0x4F7440) : Cozy.Hex(0x2C3527);
                p.BeginPath();
                p.MoveTo(new Vector2(c0.x, c1.y));
                p.LineTo(new Vector2(c1.x, c1.y));
                p.LineTo(new Vector2(c1.x, c0.y));
                p.LineTo(new Vector2(c0.x, c0.y));
                p.ClosePath();
                p.Fill();
            }
            // O chão carregado agora também se vê (e aceita ponto), mesmo fora das regiões conhecidas.
            using (var q = Em.CreateEntityQuery(ComponentType.ReadOnly<VoxelWorldState>()))
            using (var configs = Em.CreateEntityQuery(ComponentType.ReadOnly<VoxelWorldConfig>()))
                if (!q.IsEmpty && !configs.IsEmpty)
                {
                    int2 size = configs.GetSingleton<VoxelWorldConfig>().SubchunkSize.xz;
                    var drawn = new HashSet<int2>();
                    p.fillColor = Cozy.Hex(0x4F7440);
                    foreach (var pair in q.GetSingleton<VoxelWorldState>().LoadedSubchunks)
                    {
                        int2 column = pair.Key.xz, region = Regions.Of(column * size);
                        if (!drawn.Add(column) || region.Equals(home) || Journeys.Known(Em, colony, region)) continue;
                        Vector2 c0 = WorldToMap(column * size), c1 = WorldToMap(column * size + size);
                        p.BeginPath();
                        p.MoveTo(new Vector2(c0.x, c1.y));
                        p.LineTo(new Vector2(c1.x, c1.y));
                        p.LineTo(new Vector2(c1.x, c0.y));
                        p.LineTo(new Vector2(c0.x, c0.y));
                        p.ClosePath();
                        p.Fill();
                    }
                }
            // A rota livre, pontilhada.
            if (_waySeen.Free.Count > 1 && !_wayWaiting)
            {
                p.fillColor = Cozy.Hex(0xE9DDBD);
                for (int i = 0; i < _waySeen.Free.Count; i += 6)
                {
                    Vector2 q = WorldToMap(((float3)_waySeen.Free[i]).xz + 0.5f);
                    p.BeginPath();
                    p.MoveTo(q + new Vector2(-1.5f, -1.5f));
                    p.LineTo(q + new Vector2(1.5f, -1.5f));
                    p.LineTo(q + new Vector2(1.5f, 1.5f));
                    p.LineTo(q + new Vector2(-1.5f, 1.5f));
                    p.ClosePath();
                    p.Fill();
                }
            }
            // Os trechos: reto de ponto a ponto, na cor do chão; sem passagem, tracejado em terracota.
            var stops = new List<int3> { _way.From };
            stops.AddRange(_wayPoints);
            stops.Add(_way.To);
            for (int k = 0; k + 1 < stops.Count; k++)
            {
                bool seen = !_wayWaiting && k < _waySeen.Stretches.Count;
                RouteStretch s = seen ? _waySeen.Stretches[k] : default;
                bool failed = seen && s.Found == 0;
                Vector2 u = WorldToMap(((float3)stops[k]).xz + 0.5f), v = WorldToMap(((float3)stops[k + 1]).xz + 0.5f);
                p.strokeColor = failed ? Cozy.Falta : seen ? WayInk(s.Ground) : Cozy.Hex(0xC9B993);
                p.lineWidth = 5f;
                p.BeginPath();
                if (failed || !seen)
                {
                    Vector2 d = v - u;
                    float length = d.magnitude;
                    for (float step = 0f; step < length && step < 4096f; step += 16f)
                    {
                        p.MoveTo(u + d * (step / length));
                        p.LineTo(u + d * (Mathf.Min(length, step + 9f) / length));
                    }
                }
                else
                {
                    p.MoveTo(u);
                    p.LineTo(v);
                }
                p.Stroke();
            }
        }

        void PaintWayInWorld(MeshGenerationContext ctx)
        {
            if (_way == null || !_camera || _wayWorldPins.Count < 2) return;
            Painter2D p = ctx.painter2D;
            p.strokeColor = Cozy.Mel;
            p.lineWidth = 3;
            p.BeginPath();
            for (int i = 0; i + 1 < _wayWorldPins.Count; i++)
            {
                VisualElement a = _wayWorldPins[i], b = _wayWorldPins[i + 1];
                if (a.style.display == DisplayStyle.None || b.style.display == DisplayStyle.None) continue;
                Vector2 u = new Vector2(a.style.left.value.value + 13, a.style.top.value.value + 13), v = new Vector2(b.style.left.value.value + 13, b.style.top.value.value + 13);
                Vector2 d = v - u;
                float length = d.magnitude;
                for (float step = 0f; step < length && step < 4096f; step += 14f)
                {
                    p.MoveTo(u + d * (step / length));
                    p.LineTo(u + d * (Mathf.Min(length, step + 8f) / length));
                }
            }
            p.Stroke();
        }

        // ------------------------------------------------------------------ a ficha

        /// <summary>Um rótulo de trecho: o chão e o passo, o que falta, a escada, o trecho conhecido.</summary>
        static VisualElement WayChip(string text, bool bad = false, bool honey = false) =>
            Cozy.Chip(text, bad ? Cozy.ChipKind.Alarm : honey ? Cozy.ChipKind.Honey : Cozy.ChipKind.Plain);

        /// <summary>O espaço entre os rótulos e botões de uma fileira (também entre linhas, quando ela quebra).</summary>
        static void Spread(VisualElement row)
        {
            foreach (VisualElement e in row.Children())
            {
                e.style.marginLeft = 0;
                e.style.marginRight = 6;
                e.style.marginTop = e.style.marginBottom = 3;
            }
        }

        void BuildWaySheet()
        {
            if (_wayBody == null || _way == null) return;
            _wayBody.Clear();
            bool cart = _way.Cart;
            int n = _wayPoints.Count;
            _wayBody.Add(Cozy.RotuloGrupo("Pontos"));
            var table = new Cozy.Tabela(new[] { "", "Trecho", "" }, new[] { 30f, 0f, 0f });
            table.style.marginTop = 6;
            for (int k = 0; k <= n; k++)
            {
                var chips = Cozy.Row(4);
                chips.style.flexWrap = Wrap.Wrap;
                chips.style.justifyContent = Justify.FlexEnd;
                chips.style.flexGrow = 1;
                bool seen = !_wayWaiting && k < _waySeen.Stretches.Count;
                if (!seen) chips.Add(WayChip("planejando…"));
                else
                {
                    RouteStretch s = _waySeen.Stretches[k];
                    if (s.Found == 0) chips.Add(WayChip(Routes.Why(s, cart), bad: true));
                    else
                    {
                        string ground = s.Ground == 2 ? "estrada" : s.Ground == 1 ? "trilha" : "campo";
                        float speed = s.Ground == 2 ? CartRules.RoadSpeed : s.Ground == 1 ? CartRules.TrailSpeed : CartRules.NaturalSpeed;
                        chips.Add(WayChip(cart ? $"{ground} · {speed:0.0}" : $"{ground} · {Routes.Hours(s.Seconds)}"));
                        if (s.Logs > 0) chips.Add(WayChip($"escada · {s.Logs} {(s.Logs == 1 ? "tora" : "toras")}", honey: true));
                        if (s.Fords > 0) chips.Add(WayChip("vau"));
                        if (k < _waySeen.Known.Count && _waySeen.Known[k]) chips.Add(WayChip("trecho conhecido", bad: true));
                    }
                }
                Label number = Cozy.Txt(k < n ? (k + 1).ToString() : "◆", 16f, Cozy.Mel);
                string name = k < n ? Routes.StretchName(k, n) : n == 0 ? "saída–destino" : Routes.StretchName(k, n);
                Spread(chips);
                VisualElement line = table.Linha(number, Cozy.Txt(name, 15f, Cozy.Creme), chips);
                line.name = $"trecho-{k}";
            }
            _wayBody.Add(table);

            // O total, a diferença para a rota livre, as toras e o que não passa.
            var totals = Cozy.Row(6);
            totals.style.flexWrap = Wrap.Wrap;
            totals.style.marginTop = 10;
            if (_wayWaiting) totals.Add(WayChip("planejando…"));
            else
            {
                if (_waySeen.Failed == 0)
                {
                    // Com um trecho sem passagem não há total: a soma seria só de parte do caminho.
                    totals.Add(WayChip($"{_waySeen.Blocks:0} blocos"));
                    totals.Add(Cozy.Chip(Routes.Hours(_waySeen.Seconds), Cozy.ChipKind.Plain, "icons/hourglass"));
                }
                if (_waySeen.FreeFound && n > 0 && _waySeen.Failed == 0)
                {
                    float diff = _waySeen.Seconds - _waySeen.FreeSeconds;
                    bool far = _waySeen.Seconds > RouteRules.DetourWarn * _waySeen.FreeSeconds;
                    VisualElement chip = WayChip((diff >= 0f ? "+" : "−") + Routes.Hours(math.abs(diff)) + " que a livre", bad: far);
                    chip.name = "caminho-diferenca";
                    totals.Add(chip);
                }
                if (_waySeen.Logs > 0)
                {
                    int stock = Colony.Stock(Em).Get(Item.Log);
                    totals.Add(Cozy.LinhaCusto(Item.Log, _waySeen.Logs, stock));
                }
                if (_waySeen.Failed > 0)
                    totals.Add(WayChip($"{_waySeen.Failed} {(_waySeen.Failed == 1 ? "trecho sem passagem" : "trechos sem passagem")}", bad: true));
            }
            Spread(totals);
            _wayBody.Add(totals);

            // De carroça, o trecho sem passagem com o que falta e o Construir (a frente de obra de H2-2).
            if (!_wayWaiting && cart)
                for (int k = 0; k < _waySeen.Stretches.Count; k++)
                {
                    RouteStretch s = _waySeen.Stretches[k];
                    if (s.Found != 0 || s.NoGround) continue;
                    bool bridge = s.Gap > 0;
                    var card = Cozy.Cartao(10f);
                    card.style.flexDirection = FlexDirection.Row;
                    card.style.alignItems = Align.Center;
                    card.style.marginTop = 8;
                    Cozy.Border(card, Cozy.Falta, 3f);
                    Label what = Cozy.Txt($"{(bridge ? "Ponte" : "Rampa")} no trecho {Routes.StretchName(k, n)}", 15f, Cozy.Creme);
                    what.style.flexGrow = 1;
                    card.Add(what);
                    int3 at = s.Nearest;
                    card.Add(Cozy.Btn("Construir", () =>
                    {
                        _way.After = _way.Back = null; // vai ao lugar da obra, sem reabrir a tela
                        EndWay(true);
                        Rig?.JumpTo(new Vector3(at.x + 0.5f, at.y, at.z + 0.5f));
                        PickTool(bridge ? Tool.Bridge : Tool.Ramp);
                    }, Cozy.BtnKind.Primary, "icons/hammer", small: true));
                    _wayBody.Add(card);
                    break;
                }

            // A volta: pelos mesmos pontos ou a mais rápida que houver, com as horas de cada uma.
            if (!_wayWaiting && n > 0 && _waySeen.Failed == 0 && _waySeen.FreeFound)
            {
                Label back = Cozy.RotuloGrupo("Volta");
                back.style.marginTop = 10;
                back.style.marginBottom = 4;
                _wayBody.Add(back);
                VisualElement choice = Cozy.Seletor(new[] { $"Mesmos pontos · {Routes.Hours(_waySeen.Seconds)}", $"Mais rápida · {Routes.Hours(_waySeen.FreeSeconds)}" },
                    _wayBackFast ? 1 : 0, i => { _wayBackFast = i == 1; BuildWaySheet(); });
                choice.name = "caminho-volta";
                _wayBody.Add(choice);
            }

            // Editar os pontos.
            var edit = Cozy.Row(4);
            edit.style.marginTop = 12;
            edit.style.flexWrap = Wrap.Wrap;
            edit.Add(Cozy.Btn(_wayMoving ? "Parar de mover" : "Mover pontos", () => { _wayMoving = !_wayMoving; _wayMove = -1; BuildWay(); }, Cozy.BtnKind.Secondary, small: true));
            edit.Add(Cozy.Btn("Desfazer ponto", () =>
            {
                if (_wayPoints.Count == 0) return;
                _wayPoints.RemoveAt(_wayPoints.Count - 1);
                _wayMove = -1;
                BuildWay();
                ReplanWay();
            }, Cozy.BtnKind.Secondary, small: true));
            edit.Add(Cozy.Btn("Apagar", () => { _wayPoints.Clear(); _wayMove = -1; BuildWay(); ReplanWay(); }, Cozy.BtnKind.Danger, small: true));
            Spread(edit);
            _wayBody.Add(edit);

            // Concluir (Enter), a rota livre, cancelar (Esc).
            var actions = Cozy.Row(4);
            actions.style.marginTop = 8;
            actions.style.flexWrap = Wrap.Wrap;
            string done = _way.Line != Entity.Null ? "Guardar caminho" : _way.Group != Entity.Null ? "Mudar caminho" : "Concluir";
            Button keep = Cozy.Btn(done, () => EndWay(true), Cozy.BtnKind.Primary);
            keep.name = "caminho-concluir";
            if (_wayWaiting) { keep.SetEnabled(false); keep.tooltip = "planejando…"; }
            else if (_waySeen.Failed > 0) { keep.SetEnabled(false); keep.tooltip = $"{_waySeen.Failed} {(_waySeen.Failed == 1 ? "trecho sem passagem" : "trechos sem passagem")}"; }
            actions.Add(keep);
            string freeText = "Usar o caminho livre";
            if (!_wayWaiting && _waySeen.FreeFound && n > 0 && _waySeen.Failed == 0)
            {
                float diff = _waySeen.FreeSeconds - _waySeen.Seconds;
                freeText += $" · {(diff >= 0f ? "+" : "−")}{Routes.Hours(math.abs(diff))}";
            }
            Button free = Cozy.Btn(freeText, () => { _wayPoints.Clear(); EndWay(true); }, Cozy.BtnKind.Secondary);
            free.name = "caminho-livre";
            if (!_wayWaiting && _waySeen.FreeKnown) free.tooltip = "passa por trecho conhecido";
            actions.Add(free);
            actions.Add(Cozy.Btn("Cancelar", () => EndWay(false), Cozy.BtnKind.Ghost));
            Spread(actions);
            _wayBody.Add(actions);
            if (_wayHint != null)
                _wayHint.text = _wayMove >= 0 ? "Clique no novo lugar do ponto." : "Chão: novo ponto  |  Enter: concluir  |  Esc: cancelar";
        }

        /// <summary>A cada quadro: o plano que chegou, os pinos no mundo, e fecha se outra ferramenta ou janela abriu.</summary>
        void UpdateWay()
        {
            if (_wayLayer == null || _way == null) return;
            if (ToolController.Instance == null || ToolController.Instance.Current != Tool.TravelRoute || WindowOpen)
            {
                // Outra ferramenta ou janela: a ficha sai sem reabrir a tela de antes por cima.
                _way.After = _way.Back = null;
                EndWay(false);
                return;
            }
            if (_wayWaiting)
            {
                TravelSystem travel = TravelSys();
                RouteAnswer answer = travel != null ? travel.PreviewResult(_wayTicket, _waySeen) : RouteAnswer.None;
                if (answer != RouteAnswer.Waiting)
                {
                    _wayWaiting = false;
                    BuildWaySheet();
                    PlaceMapPins();
                }
            }
            if (!_camera) return;
            Rect area = _hud.contentRect;
            for (int i = 0; i < _wayWorldPins.Count && i < _wayPoints.Count; i++)
            {
                Vector3 view = _camera.WorldToViewportPoint((Vector3)(float3)_wayPoints[i] + new Vector3(.5f, .1f, .5f));
                bool shown = view.z > 0 && view.x > 0 && view.x < 1 && view.y > 0 && view.y < 1;
                _wayWorldPins[i].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                _wayWorldPins[i].style.left = view.x * area.width - 13;
                _wayWorldPins[i].style.top = (1 - view.y) * area.height - 13;
            }
            _wayLine.MarkDirtyRepaint();
        }
    }
}
