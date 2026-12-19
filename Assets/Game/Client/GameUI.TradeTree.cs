using System;
using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// The trade tree over the villager's sheet: a canvas to drag and zoom, the worker at the foot
    /// and every trade above the one it grows from.
    /// </summary>
    public partial class GameUI
    {
        const float TreeTileW = 124f, TreeTileH = 102f, TreeColumn = 138f, TreeRow = 176f, TreeMargin = 24f;
        const float TreeMinZoom = 0.4f, TreeMaxZoom = 1.6f, TreeStartZoom = 0.9f;

        /// <summary>Left to right among siblings. The fisher stands beside the farmer and the cook is
        /// the farmer's last, so the cook's two ways in do not cross other trades.</summary>
        static readonly Profession[] s_treeOrder =
        {
            Profession.Healer, Profession.Alchemist, Profession.Weaver, Profession.Bard, Profession.Carpenter, Profession.Smith, Profession.Mason,
            Profession.Farmer, Profession.Cook, Profession.Fisher,
            Profession.Trapper, Profession.Shepherd, Profession.Cartographer, Profession.Tanner,
            Profession.Guard, Profession.Archer, Profession.Knight, Profession.Slinger,
        };

        // Kept here because the window is rebuilt every second or so.
        Vector2 _treePan;
        float _treeZoom = TreeStartZoom;
        bool _treeFramed;
        /// <summary>The button is down on the canvas: the window waits to be drawn anew, or the press would be lost.</summary>
        bool _treeHeld;
        bool _treeDragged;
        Action _treeShowWhole;

        /// <summary>Captures: pick a trade in the open tree, and see all of it.</summary>
        void PickJob(Profession p) { _jobPick = p; RenderWindow(); }
        void ShowWholeTree() => _treeShowWhole?.Invoke();

        void CloseJobGrid()
        {
            _jobGrid = false;
            RenderWindow();
        }

        /// <summary>Where each trade's tile goes (its top left corner) and the size of the whole tree.</summary>
        static Dictionary<Profession, Vector2> TreeLayout(Func<Profession, bool> shown, out Vector2 size)
        {
            var children = new Dictionary<Profession, List<Profession>>();
            for (int i = 0; i < Professions.Count; i++)
            {
                var p = (Profession)i;
                if (p == Profession.Worker || !shown(p)) continue;
                Profession parent = Professions.Parent(p);
                if (!children.TryGetValue(parent, out List<Profession> list)) children[parent] = list = new List<Profession>();
                list.Add(p);
            }
            int Order(Profession p)
            {
                int at = Array.IndexOf(s_treeOrder, p);
                return at >= 0 ? at : s_treeOrder.Length + (int)p;
            }
            foreach (List<Profession> list in children.Values) list.Sort((a, b) => Order(a).CompareTo(Order(b)));

            var cells = new Dictionary<Profession, Vector2>();
            int leaves = 0, deepest = 0;
            float Place(Profession p, int depth)
            {
                deepest = Mathf.Max(deepest, depth);
                float x;
                if (children.TryGetValue(p, out List<Profession> above))
                {
                    float first = 0f, last = 0f;
                    for (int i = 0; i < above.Count; i++)
                    {
                        last = Place(above[i], depth + 1);
                        if (i == 0) first = last;
                    }
                    x = (first + last) * 0.5f;
                }
                else x = leaves++;
                cells[p] = new Vector2(x, depth);
                return x;
            }
            Place(Profession.Worker, 0);

            var at = new Dictionary<Profession, Vector2>();
            foreach (var cell in cells)
                at[cell.Key] = new Vector2(TreeMargin + cell.Value.x * TreeColumn, TreeMargin + (deepest - cell.Value.y) * TreeRow);
            size = new Vector2(TreeMargin * 2f + (leaves - 1) * TreeColumn + TreeTileW, TreeMargin * 2f + deepest * TreeRow + TreeTileH);
            return at;
        }

        /// <summary>The line from a trade up to one that grows from it. A second way in turns higher
        /// up: on the same rail it would seem to lead to the first parent's other trades too.</summary>
        static Vector2[] TreeLine(Vector2 parent, Vector2 child, bool second)
        {
            float px = parent.x + TreeTileW * 0.5f, cx = child.x + TreeTileW * 0.5f;
            float rail = parent.y - (second ? 34f : 18f);
            return new[] { new Vector2(px, parent.y), new Vector2(px, rail), new Vector2(cx, rail), new Vector2(cx, child.y + TreeTileH) };
        }

        static void StrokeTreeLine(Painter2D painter, Vector2[] points, Color color, float width, bool dashed)
        {
            const float dash = 10f, gap = 7f;
            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.lineCap = LineCap.Butt;
            painter.lineJoin = LineJoin.Miter;
            painter.BeginPath();
            if (!dashed)
            {
                painter.MoveTo(points[0]);
                for (int i = 1; i < points.Length; i++) painter.LineTo(points[i]);
                painter.Stroke();
                return;
            }
            float walked = 0f; // carried over the corners, so the rhythm does not restart there
            for (int i = 1; i < points.Length; i++)
            {
                Vector2 from = points[i - 1];
                float length = Vector2.Distance(from, points[i]);
                if (length < 0.01f) continue;
                Vector2 way = (points[i] - from) / length;
                for (float start = -(walked % (dash + gap)); start < length; start += dash + gap)
                {
                    float a = Mathf.Max(0f, start), b = Mathf.Min(length, start + dash);
                    if (b <= a) continue;
                    painter.MoveTo(from + way * a);
                    painter.LineTo(from + way * b);
                }
                walked += length;
            }
            painter.Stroke();
        }

        VisualElement JobGrid(EntityManager em, Entity v, in Villager villager)
        {
            Villager self = villager;
            ColonyStock stock = em.GetComponentData<ColonyStock>(Colony.Ensure(em));
            TradeExperience kept = em.HasComponent<TradeExperience>(v) ? em.GetComponentData<TradeExperience>(v) : default;
            string Missing(Profession p) =>
                p != self.Profession && Professions.Tool(p, out Item tool) && stock.Get(tool) <= 0 ? "falta " + ItemCatalog.Name(tool).ToLowerInvariant() + " no estoque" : null;
            string Rule(Profession p) => p == self.Profession ? null : Professions.Requirement(p, self, kept);

            var layer = new VisualElement();
            layer.style.position = Position.Absolute;
            layer.style.left = layer.style.right = layer.style.top = layer.style.bottom = 0;
            // A click beside the tree puts it away (not a drag of the canvas let go out here).
            layer.RegisterCallback<ClickEvent>(e => { if (e.target == layer && !_treeDragged) CloseJobGrid(); });
            layer.RegisterCallback<PointerDownEvent>(_ => _treeDragged = false, TrickleDown.TrickleDown);
            layer.RegisterCallback<PointerUpEvent>(_ => _treeHeld = false, TrickleDown.TrickleDown);

            var panel = Cozy.Column();
            panel.style.position = Position.Absolute;
            panel.style.left = panel.style.right = 20;
            panel.style.top = 58;
            panel.style.bottom = 16;
            panel.style.backgroundColor = Cozy.Madeira;
            Cozy.Border(panel, Cozy.Moldura, 4f, 8f);
            panel.style.overflow = Overflow.Hidden;
            panel.Add(TreeHead(villager.Name.ToString()));

            List<Profession> path = Professions.PathTo(_jobPick, self, kept);
            panel.Add(TreeCanvas(p => Professions.Selectable(p) && Deeds.Known(em, p), path, self, kept,
                (p, onPath) => TreeTile(p, onPath, self, Professions.ExperienceIn(p, self, kept), Rule(p), Missing(p))));
            panel.Add(TreeFoot(v, self, Professions.ExperienceIn(_jobPick, self, kept), Rule(_jobPick) ?? Missing(_jobPick)));
            layer.Add(panel);
            return layer;
        }

        VisualElement TreeHead(string who)
        {
            var head = Cozy.Row(0);
            head.style.marginBottom = 0;
            head.style.minHeight = 44;
            head.style.flexShrink = 0;
            head.style.backgroundColor = Cozy.Musgo;
            head.style.borderTopWidth = 3;
            head.style.borderTopColor = Cozy.MusgoClaro;
            head.style.borderBottomWidth = 4;
            head.style.borderBottomColor = Cozy.Moldura;
            head.style.paddingLeft = 14;
            head.style.paddingRight = 6;
            VisualElement icon = Cozy.Icon("icons/hammer", Cozy.Mel, 21f);
            icon.style.marginRight = 8;
            head.Add(icon);
            Label title = Cozy.Title($"Árvore de ofícios · {who}", 19f);
            title.style.flexGrow = 1;
            title.style.paddingTop = title.style.paddingBottom = 0;
            head.Add(title);
            Button close = Cozy.Btn("", CloseJobGrid, Cozy.BtnKind.Secondary, "icons/x", small: true, iconTint: Cozy.Creme);
            close.style.backgroundColor = Cozy.Moldura;
            close.tooltip = "Fechar árvore de ofícios";
            head.Add(close);
            return head;
        }

        VisualElement TreeTile(Profession prof, bool onPath, in Villager self, int xp, string rule, string missing)
        {
            bool current = self.Profession == prof;
            bool locked = rule != null || missing != null;
            VisualElement tile = Cozy.Tile(TreeTileW, TreeTileH, () => { if (!_treeDragged) PickJob(prof); },
                chosen: prof == _jobPick, off: locked && !onPath, fill: current ? Cozy.Musgo : Cozy.Barra);
            if (onPath) Cozy.Border(tile, Cozy.Mel, 2f);
            VisualElement icon = Cozy.ProfessionIcon(prof, 30f);
            icon.style.marginRight = 0;
            tile.Add(icon);
            Label name = Cozy.Heading(Professions.Name(prof), 14f, current ? Cozy.Mel : Cozy.Creme);
            name.style.whiteSpace = WhiteSpace.Normal;
            name.style.unityTextAlign = TextAnchor.MiddleCenter;
            name.style.marginTop = 3;
            tile.Add(name);
            if (xp > 0 || current)
                tile.Add(Cozy.Txt(current ? "Ofício atual" : Professions.LevelName(xp), 11f, Cozy.CremeSuave));
            float aptitude = self.Stats.Aptitude(prof);
            if (prof != Profession.Worker)
            {
                VisualElement meter = Cozy.Meter(aptitude / 100f, Cozy.Ceu, 5f, 76f);
                meter.style.marginTop = 5;
                meter.tooltip = $"Aptidão {Mathf.RoundToInt(aptitude)} de 100";
                tile.Add(meter);
            }
            if (locked)
            {
                VisualElement lockIcon = Cozy.Icon("icons/cadeado", Cozy.Creme, 14f);
                lockIcon.style.position = Position.Absolute;
                lockIcon.style.right = 3;
                lockIcon.style.top = 3;
                tile.Add(lockIcon);
            }
            tile.tooltip = Professions.Name(prof)
                           + (prof != Profession.Worker ? $" · aptidão {Mathf.RoundToInt(aptitude)}" : "")
                           + (xp > 0 ? $" · experiência {xp} ({Professions.LevelName(xp)})" : "")
                           + (current ? " · ofício atual" : "")
                           + (locked ? " · " + (rule ?? missing) : "");
            return tile;
        }

        VisualElement TreeCanvas(Func<Profession, bool> shown, List<Profession> path, Villager self, TradeExperience kept,
            Func<Profession, bool, VisualElement> tile)
        {
            Dictionary<Profession, Vector2> at = TreeLayout(shown, out Vector2 size);

            var canvas = new VisualElement();
            canvas.name = "trade-tree";
            canvas.style.flexGrow = 1;
            canvas.style.flexBasis = 0;
            canvas.style.overflow = Overflow.Hidden;
            canvas.style.backgroundColor = Cozy.Fundo;

            var tree = new VisualElement { pickingMode = PickingMode.Ignore };
            tree.style.position = Position.Absolute;
            tree.style.width = size.x;
            tree.style.height = size.y;
            tree.style.transformOrigin = new TransformOrigin(0, 0);
            canvas.Add(tree);

            var lines = new VisualElement { pickingMode = PickingMode.Ignore };
            lines.style.position = Position.Absolute;
            lines.style.left = lines.style.right = lines.style.top = lines.style.bottom = 0;
            lines.generateVisualContent += context =>
            {
                Painter2D painter = context.painter2D;
                foreach (var node in at)
                {
                    if (node.Key == Profession.Worker) continue;
                    StrokeTreeLine(painter, TreeLine(at[Professions.Parent(node.Key)], node.Value, false), Cozy.MadeiraClara, 3f, false);
                    if (Professions.AltParent(node.Key, out Profession alt) && at.ContainsKey(alt))
                        StrokeTreeLine(painter, TreeLine(at[alt], node.Value, true), Cozy.MadeiraClara, 3f, false);
                }
                for (int i = 1; i < path.Count; i++)
                {
                    Profession child = path[i];
                    Vector2[] line = TreeLine(at[path[i - 1]], at[child], path[i - 1] != Professions.Parent(child));
                    bool walked = self.Profession == child || Professions.ExperienceIn(child, self, kept) > 0;
                    if (!walked) StrokeTreeLine(painter, line, Cozy.Fundo, 5f, false);
                    StrokeTreeLine(painter, line, Cozy.Mel, 4f, !walked);
                }
            };
            tree.Add(lines);

            foreach (var node in at)
            {
                VisualElement t = tile(node.Key, path.Contains(node.Key));
                t.style.position = Position.Absolute;
                t.style.left = node.Value.x;
                t.style.top = node.Value.y;
                tree.Add(t);
                int level = Professions.ParentLevel(node.Key);
                if (level == 0) continue;
                var holder = Cozy.Row(0);
                holder.pickingMode = PickingMode.Ignore;
                holder.style.position = Position.Absolute;
                holder.style.left = node.Value.x;
                holder.style.top = node.Value.y + TreeTileH + 12f;
                holder.style.width = TreeTileW;
                holder.style.justifyContent = Justify.Center;
                Label needs = Cozy.Txt(level >= 2 ? "especialista" : "experiente", 11f, path.Contains(node.Key) ? Cozy.Mel : Cozy.CremeSuave);
                needs.pickingMode = PickingMode.Ignore;
                needs.style.backgroundColor = Cozy.Fundo;
                needs.style.paddingLeft = needs.style.paddingRight = 4;
                holder.Add(needs);
                tree.Add(holder);
            }

            void Apply()
            {
                tree.style.translate = new Translate(_treePan.x, _treePan.y);
                tree.style.scale = new Scale(new Vector3(_treeZoom, _treeZoom, 1f));
            }
            // The middle of the view never leaves the tree: it cannot be lost by dragging.
            void Clamp()
            {
                Vector2 view = canvas.layout.size;
                _treePan.x = Mathf.Clamp(_treePan.x, view.x * 0.5f - size.x * _treeZoom, view.x * 0.5f);
                _treePan.y = Mathf.Clamp(_treePan.y, view.y * 0.5f - size.y * _treeZoom, view.y * 0.5f);
            }
            void Zoom(float zoom, Vector2 around)
            {
                zoom = Mathf.Clamp(zoom, TreeMinZoom, TreeMaxZoom);
                _treePan = around - (around - _treePan) * (zoom / _treeZoom);
                _treeZoom = zoom;
                Clamp();
                Apply();
            }
            void Whole()
            {
                Vector2 view = canvas.layout.size;
                _treeZoom = Mathf.Clamp(Mathf.Min(view.x / size.x, view.y / size.y), TreeMinZoom, 1f);
                _treePan = (view - size * _treeZoom) * 0.5f;
                Apply();
            }
            _treeShowWhole = Whole;
            Apply();

            canvas.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                Vector2 view = canvas.layout.size;
                if (!_treeFramed && view.x > 0f && view.y > 0f)
                {
                    _treeFramed = true;
                    _treeZoom = Mathf.Clamp(view.y / size.y, TreeMinZoom, TreeStartZoom);
                    float middle = at.TryGetValue(_jobPick, out Vector2 pick) ? pick.x + TreeTileW * 0.5f : size.x * 0.5f;
                    _treePan = new Vector2(view.x * 0.5f - middle * _treeZoom, (view.y - size.y * _treeZoom) * 0.5f);
                }
                Clamp();
                Apply();
            });
            canvas.RegisterCallback<WheelEvent>(e =>
            {
                Zoom(_treeZoom * (e.delta.y > 0f ? 1f / 1.12f : 1.12f), canvas.WorldToLocal(e.mousePosition));
                e.StopPropagation();
            });

            Vector2 pressedAt = default, panAt = default;
            canvas.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                _treeHeld = true;
                pressedAt = e.position;
                panAt = _treePan;
            });
            canvas.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!_treeHeld) return;
                if ((e.pressedButtons & 1) == 0) { _treeHeld = false; return; }
                Vector2 moved = (Vector2)e.position - pressedAt;
                if (!_treeDragged)
                {
                    if (moved.sqrMagnitude < 36f) return;
                    _treeDragged = true;
                    canvas.CapturePointer(e.pointerId);
                }
                _treePan = panAt + moved;
                Clamp();
                Apply();
            });
            canvas.RegisterCallback<PointerUpEvent>(e =>
            {
                _treeHeld = false;
                if (canvas.HasPointerCapture(e.pointerId)) canvas.ReleasePointer(e.pointerId);
            });
            canvas.RegisterCallback<PointerCaptureOutEvent>(_ => _treeHeld = false);
            canvas.RegisterCallback<DetachFromPanelEvent>(_ => _treeHeld = false);

            var controls = Cozy.Row(0);
            controls.style.position = Position.Absolute;
            controls.style.right = 10;
            controls.style.bottom = 10;
            controls.style.marginBottom = 0;
            Button less = Cozy.Btn("−", () => Zoom(_treeZoom / 1.25f, canvas.layout.size * 0.5f), small: true);
            less.tooltip = "Afastar";
            controls.Add(less);
            Button more = Cozy.Btn("+", () => Zoom(_treeZoom * 1.25f, canvas.layout.size * 0.5f), small: true);
            more.tooltip = "Aproximar";
            controls.Add(more);
            Button whole = Cozy.Btn("Ver árvore inteira", Whole, small: true);
            whole.tooltip = "Arraste para mover a árvore e use a roda do mouse para ajustar o zoom.";
            controls.Add(whole);
            foreach (VisualElement b in controls.Children()) b.style.marginLeft = 6;
            canvas.Add(controls);
            return canvas;
        }

        /// <summary>What changing to the picked trade means, and the stamp that does it.</summary>
        VisualElement TreeFoot(Entity who, in Villager self, int xp, string closed)
        {
            Profession pick = _jobPick;
            string name = Professions.Name(pick);
            bool current = pick == self.Profession;
            string about;
            if (current) about = $"Ofício atual · {self.Experience} de experiência · {Professions.LevelName(self.Experience)}";
            else if (closed != null) about = Capital(closed) + ".";
            else if (xp > 0) about = $"Retoma {xp} de experiência no ofício · {Professions.LevelName(xp)}";
            else about = "Começa neste ofício com 0 de experiência.";

            var foot = Cozy.Row(0);
            foot.style.marginBottom = 0;
            foot.style.flexShrink = 0;
            foot.style.minHeight = 70;
            foot.style.paddingLeft = foot.style.paddingRight = 16;
            foot.style.borderTopWidth = 4;
            foot.style.borderTopColor = Cozy.Moldura;
            foot.style.backgroundColor = Cozy.Barra;
            var summary = Cozy.Column();
            summary.style.flexGrow = 1;
            summary.style.flexShrink = 1;
            summary.style.paddingTop = summary.style.paddingBottom = 8;
            summary.style.marginRight = 16;
            summary.Add(Cozy.Heading(name, 17f));
            summary.Add(Cozy.Txt(about, 13f, closed == null ? Cozy.Creme : Cozy.Telha, wrap: true));
            foot.Add(summary);
            if (!current)
            {
                if (Professions.Tool(pick, out Item tool) && Recipes.Making(tool) >= 0)
                {
                    var how = Cozy.Btn("Como fazer · " + ItemCatalog.Name(tool), () => ShowRecipeTree(Recipes.Making(tool), who, pick), small: true);
                    how.name = "trade-tool-guide";
                    how.style.marginRight = 10;
                    foot.Add(how);
                    if (Colony.Stock(Em).Get(tool) == 0)
                    {
                        int recipe = Recipes.Making(tool);
                        bool pending = ProductionApi.ToolOnOrder(Em, recipe);
                        var order = Cozy.Stamp(pending ? "Na fila" : "Encomendar", () =>
                        {
                            ProductionApi.RequestTool(Em, pick);
                            CloseJobGrid();
                        }, enabled: !pending);
                        order.name = "order-trade-tool";
                        order.tooltip = Professions.Name(Recipes.All[recipe].Profession) + " · " + ItemCatalog.Name(tool);
                        order.style.marginRight = 10;
                        foot.Add(order);
                    }
                }
                Button change = Cozy.Stamp("Trocar de ofício", () =>
                {
                    if (Em.Exists(who)) Em.SetComponentData(who, new ProfessionRequest { Wanted = pick, Pending = true });
                    CloseJobGrid();
                }, enabled: closed == null);
                change.tooltip = "A experiência em cada ofício é guardada para quando o morador voltar a ele.";
                foot.Add(change);
            }
            return foot;
        }
    }
}
