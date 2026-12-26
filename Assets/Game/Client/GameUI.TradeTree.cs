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
    /// The trade tree in place of the villager's sheet (interface lote 5): a canvas to drag and zoom, the worker at the foot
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
            Profession.Healer, Profession.Alchemist, Profession.Druid, Profession.Weaver, Profession.Bard, Profession.Carpenter, Profession.Smith, Profession.Mason,
            Profession.Farmer, Profession.Cook, Profession.Fisher,
            Profession.Trapper, Profession.Shepherd, Profession.Cartographer, Profession.Tanner,
            Profession.Guard, Profession.Archer, Profession.Knight,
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

        /// <summary>A árvore de ofícios no lugar da ficha (pranchas profissao-bloqueada e profissao-liberada):
        /// o caminho até o escolhido à esquerda, e à direita o que ele pede e o botão de trocar.</summary>
        void JobGrid(EntityManager em, Entity v, in Villager villager)
        {
            Villager self = villager;
            _headOwn = true;
            ColonyStock stock = em.GetComponentData<ColonyStock>(Colony.Ensure(em));
            TradeExperience kept = em.HasComponent<TradeExperience>(v) ? em.GetComponentData<TradeExperience>(v) : default;
            string Missing(Profession p) =>
                p != self.Profession && Professions.Tool(p, out Item tool) && stock.Get(tool) <= 0 ? "falta " + ItemCatalog.Name(tool).ToLowerInvariant() + " no estoque" : null;
            string Rule(Profession p) => p == self.Profession ? null : Professions.Requirement(p, self, kept);

            Add(TreeHead(em, v, villager));
            float h = _hud.layout.height;
            if (float.IsNaN(h) || h <= 0f) h = 900f;
            var row = Cozy.Row(0);
            row.style.marginTop = 12;
            row.style.marginBottom = 0;
            row.style.height = Mathf.Max(360f, h - TopoLivre - BaseLivre - 14f - 70f - 12f - 46f);
            row.style.alignItems = Align.Stretch;
            VisualElement view = Cozy.Cartao(3f);
            view.style.flexGrow = 1;
            view.style.flexShrink = 1;
            view.style.flexBasis = 0;
            view.style.marginRight = 14;
            Label way = Cozy.Txt("Caminho até " + Professions.Name(_jobPick).ToLowerInvariant(), 15f, Cozy.Hex(0xEECA92));
            way.style.marginLeft = 12;
            way.style.marginTop = 6;
            way.style.marginBottom = 4;
            view.Add(way);
            List<Profession> path = Professions.PathTo(_jobPick, self, kept);
            view.Add(TreeCanvas(p => Professions.Selectable(p) && Deeds.Known(em, p), path, self, kept,
                (p, onPath) => TreeTile(p, onPath, self, Professions.ExperienceIn(p, self, kept), Rule(p), Missing(p))));
            row.Add(view);
            row.Add(TreePick(v, self, kept, Professions.ExperienceIn(_jobPick, self, kept), Rule(_jobPick), Missing(_jobPick)));
            Add(row);

            var levels = Cozy.Row(0);
            levels.name = "arvore-niveis";
            levels.style.marginTop = 8;
            levels.style.marginBottom = -6;
            for (int l = 0; l <= TradeLevels.Master; l++)
            {
                if (l > 0)
                {
                    VisualElement arrow = Cozy.Simbolo(Cozy.Sinal.Direita, Cozy.CremeSuave, 9f);
                    arrow.style.marginLeft = arrow.style.marginRight = 12;
                    levels.Add(arrow);
                }
                levels.Add(Cozy.Txt(Capital(TradeLevels.Name(l)), 15f, l == Professions.Level(self.Experience) && self.Profession != Profession.Worker ? Cozy.Mel : Cozy.CremeSuave));
            }
            Add(levels);
        }

        VisualElement TreeHead(EntityManager em, Entity v, in Villager villager)
        {
            var band = Cozy.Row(0);
            band.style.marginBottom = 0;
            band.style.marginLeft = band.style.marginRight = -16;
            band.style.marginTop = -14;
            band.style.height = 70;
            band.style.flexShrink = 0;
            band.style.paddingLeft = band.style.paddingRight = 14;
            band.style.backgroundColor = Cozy.Hex(0x30241F);
            band.style.borderBottomWidth = 3;
            band.style.borderBottomColor = Cozy.Hex(0x231D19);
            VisualElement bust = Portraits.Element(villager.VisualLook, villager.Profession, 52f);
            bust.style.marginRight = 13;
            band.Add(bust);
            var who = Cozy.Column();
            who.style.flexGrow = 1;
            who.style.flexShrink = 1;
            who.style.minWidth = 0;
            who.Add(Cozy.Curto(Cozy.Heading(Lives.FullName(em, v), 23f)));
            who.Add(Cozy.Txt(villager.Profession == Profession.Worker ? Professions.Name(villager.Profession) : $"{Professions.Name(villager.Profession)} · {Capital(Professions.LevelName(villager.Experience))}", 15f, Cozy.CremeSuave));
            band.Add(who);
            Button back = Cozy.BotaoGuia("Voltar à ficha", CloseJobGrid, antes: Cozy.Sinal.Esquerda, altura: 38f);
            back.name = "arvore-voltar";
            back.style.marginRight = 9;
            band.Add(back);
            band.Add(SheetClose());
            return band;
        }

        VisualElement TreeTile(Profession prof, bool onPath, in Villager self, int xp, string rule, string missing)
        {
            bool current = self.Profession == prof;
            bool locked = rule != null || missing != null;
            VisualElement tile = Cozy.Tile(TreeTileW, TreeTileH, () => { if (!_treeDragged) PickJob(prof); },
                chosen: prof == _jobPick, off: locked && !onPath, fill: onPath ? Cozy.Hex(0x64482B) : Cozy.Hex(0x49352A));
            tile.name = "oficio-" + prof;
            if (onPath) Cozy.Border(tile, Cozy.Selecao, 3f);
            VisualElement icon = Cozy.ProfessionIcon(prof, 36f);
            icon.style.marginRight = 0;
            tile.Add(icon);
            Label name = Cozy.Txt(Professions.Name(prof), Professions.Name(prof).Length > 14 ? 13f : 15f, onPath || !locked ? Cozy.Creme : Cozy.CremeSuave);
            name.style.unityTextAlign = TextAnchor.MiddleCenter;
            name.style.marginTop = 2;
            tile.Add(name);
            tile.Add(Cozy.Txt(prof == Profession.Worker ? "Ofício inicial" : xp > 0 || current ? Capital(Professions.LevelName(xp)) : rule != null ? "Bloqueado" : missing != null ? "Sem ferramenta" : "Disponível", 13f, current ? Cozy.Mel : Cozy.CremeSuave));
            float aptitude = self.Stats.Aptitude(prof);
            if (prof != Profession.Worker)
            {
                VisualElement meter = Cozy.Medida(aptitude / 100f, SheetBlue, 5f);
                meter.style.width = 84;
                meter.style.marginTop = 4;
                tile.Add(meter);
            }
            tile.tooltip = Professions.Name(prof)
                           + (prof != Profession.Worker ? $" · aptidão {Mathf.RoundToInt(aptitude)}" : "")
                           + (xp > 0 ? $" · {xp} XP" : "")
                           + (current ? " · ofício de agora" : "")
                           + (locked ? "\n" + Capital(rule ?? missing) : "");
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
                    StrokeTreeLine(painter, TreeLine(at[Professions.Parent(node.Key)], node.Value, false), Cozy.Hex(0x7D5B40), 4f, false);
                    if (Professions.AltParent(node.Key, out Profession alt) && at.ContainsKey(alt))
                        StrokeTreeLine(painter, TreeLine(at[alt], node.Value, true), Cozy.Hex(0x7D5B40), 4f, false);
                }
                for (int i = 1; i < path.Count; i++)
                {
                    Profession child = path[i];
                    Vector2[] line = TreeLine(at[path[i - 1]], at[child], path[i - 1] != Professions.Parent(child));
                    bool walked = self.Profession == child || Professions.ExperienceIn(child, self, kept) > 0;
                    if (!walked) StrokeTreeLine(painter, line, Cozy.Fundo, 6f, false);
                    StrokeTreeLine(painter, line, Cozy.Selecao, 5f, !walked);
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
                Label needs = Cozy.Txt(Capital(TradeLevels.Name(level)) + (Professions.AltParent(node.Key, out _) ? ", um ou outro" : ""), 13f, path.Contains(node.Key) ? Cozy.Mel : Cozy.CremeSuave);
                needs.pickingMode = PickingMode.Ignore;
                needs.style.backgroundColor = Cozy.PlacaFundo;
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
            Button less = Cozy.BotaoGuia("−", () => Zoom(_treeZoom / 1.25f, canvas.layout.size * 0.5f), altura: 38f);
            less.tooltip = "Afastar";
            controls.Add(less);
            Button more = Cozy.BotaoGuia("+", () => Zoom(_treeZoom * 1.25f, canvas.layout.size * 0.5f), altura: 38f);
            more.tooltip = "Aproximar";
            controls.Add(more);
            Button whole = Cozy.BotaoGuia("Ver árvore inteira", Whole, altura: 38f);
            whole.tooltip = "Arraste para mover a árvore e use a roda do mouse para ajustar o zoom.";
            controls.Add(whole);
            foreach (VisualElement b in controls.Children()) b.style.marginLeft = 6;
            canvas.Add(controls);
            return canvas;
        }

        /// <summary>O ofício escolhido: como começa, o que pede (a experiência e a ferramenta), o que faz e o
        /// botão que troca, com o motivo quando não dá.</summary>
        VisualElement TreePick(Entity who, Villager self, TradeExperience kept, int xp, string rule, string missing)
        {
            Profession pick = _jobPick;
            string name = Professions.Name(pick), lower = name.ToLowerInvariant();
            bool current = pick == self.Profession;
            VisualElement card = Cozy.Cartao(15f);
            card.name = "oficio-escolhido";
            card.style.width = 372;
            card.style.flexShrink = 0;
            var list = InnerScroll("oficio-pede");
            list.style.flexGrow = 1;
            list.style.flexShrink = 1;
            list.contentContainer.style.paddingRight = 6;
            var head = Cozy.Row(0);
            head.style.marginBottom = 9;
            VisualElement icon = Cozy.ProfessionIcon(pick, 50f);
            icon.style.marginRight = 13;
            head.Add(icon);
            var title = Cozy.Column();
            title.style.flexShrink = 1;
            title.Add(Cozy.Heading(name, 22f));
            title.Add(Cozy.Txt(current ? "O ofício de agora" : xp > 0 ? $"Volta como {Professions.LevelName(xp)}, com {xp} XP" : pick == Profession.Worker ? "Só carrega, constrói, minera e corta" : "Começa como aprendiz", 15f, Cozy.CremeSuave, wrap: true));
            head.Add(title);
            list.Add(head);

            int level = Professions.ParentLevel(pick);
            if (level > 0)
            {
                Profession parent = Professions.Parent(pick);
                bool two = Professions.AltParent(pick, out Profession alt);
                Profession best = two && Professions.ExperienceIn(alt, self, kept) > Professions.ExperienceIn(parent, self, kept) ? alt : parent;
                int have = Professions.ExperienceIn(best, self, kept), need = TradeLevels.XpAt(level);
                VisualElement box = Cozy.Column();
                box.name = "oficio-experiencia";
                box.style.backgroundColor = Cozy.PocoFundo;
                box.style.paddingLeft = box.style.paddingRight = 12;
                box.style.paddingTop = 8;
                box.style.paddingBottom = 10;
                box.style.marginBottom = 9;
                box.Add(Cozy.Txt("Experiência necessária", 14f, Cozy.Hex(0xEECA92)));
                box.Add(Cozy.Txt(two ? $"{Professions.Name(parent)} ou {Professions.Name(alt).ToLowerInvariant()}" : Professions.Name(parent), 16f));
                box.Add(Cozy.Txt($"{Capital(TradeLevels.Name(level))} · nível {level + 1}", 14f, Cozy.CremeSuave));
                var steps = Cozy.Row(0);
                steps.style.marginTop = 6;
                steps.style.marginBottom = 5;
                int reached = have > 0 || self.Profession == best ? Professions.Level(have) + 1 : 0;
                for (int i = 0; i <= TradeLevels.Master; i++)
                {
                    VisualElement step = Cozy.Medida(i < reached ? 1f : 0f, Cozy.MedidaMel, 9f);
                    step.style.flexGrow = 1;
                    step.style.flexBasis = 0;
                    step.style.marginRight = i < TradeLevels.Master ? 5 : 0;
                    steps.Add(step);
                }
                box.Add(steps);
                var points = Cozy.Row(0);
                points.style.marginBottom = 0;
                Label of = Cozy.Txt(Professions.Name(best), 16f);
                of.style.flexGrow = 1;
                points.Add(of);
                points.Add(Cozy.Txt($"{Mathf.Min(have, need)} / {need} XP", 16f, have >= need ? Cozy.Ganho : Cozy.Falta));
                box.Add(points);
                list.Add(box);
            }
            if (Professions.Tool(pick, out Item tool))
            {
                int have = Colony.Stock(Em).Get(tool), recipe = Recipes.Making(tool);
                var right = Cozy.Row(0);
                right.style.marginBottom = 0;
                if (!current) right.Add(Cozy.Txt($"{Mathf.Min(1, have)} / 1", 16f, have > 0 ? Cozy.Ganho : Cozy.Falta));
                list.Add(Cozy.Entrada(Cozy.ItemIcon(tool, 38f), ItemCatalog.Name(tool), current ? "Em uso" : have > 0 ? "No estoque" : "Falta no estoque", right, !current && have == 0 ? Cozy.Falta : (Color?)null));
                if (!current && recipe >= 0)
                {
                    var ways = Cozy.Row(0);
                    ways.style.marginTop = 7;
                    ways.style.marginBottom = 0;
                    Button how = Cozy.BotaoGuia("Como fazer", () => ShowRecipeTree(recipe, who, pick), altura: 34f, tamanho: 15f);
                    how.name = "trade-tool-guide";
                    if (have > 0) { how.style.marginLeft = 10; right.Add(how); }
                    else { how.style.marginRight = 8; ways.Add(how); }
                    if (have == 0)
                    {
                        bool pending = ProductionApi.ToolOnOrder(Em, recipe);
                        Button order = Cozy.BotaoGuia(pending ? "Na fila" : "Encomendar", () =>
                        {
                            ProductionApi.RequestTool(Em, pick);
                            CloseJobGrid();
                        }, altura: 34f, tamanho: 15f, ligado: !pending);
                        order.name = "order-trade-tool";
                        order.tooltip = $"Quem faz: {Professions.Name(Recipes.All[recipe].Profession).ToLowerInvariant()}";
                        ways.Add(order);
                    }
                    if (ways.childCount > 0) list.Add(ways);
                }
            }
            // O que o ofício faz: as peças das receitas dele.
            var makes = new List<int>();
            for (int i = 0; i < Recipes.All.Length; i++) if (Recipes.All[i].Profession == pick) makes.Add(i);
            if (makes.Count > 0)
            {
                Label t = Cozy.Heading("Receitas", 17f);
                t.style.marginTop = 10;
                t.style.marginBottom = 4;
                list.Add(t);
                var row = Cozy.Row(0);
                row.style.marginBottom = 0;
                row.style.flexWrap = Wrap.Wrap;
                const int most = 12;
                for (int i = 0; i < makes.Count && i < most; i++)
                {
                    VisualElement one = Cozy.ItemIcon(Recipes.All[makes[i]].Out, 38f);
                    one.style.marginRight = 8;
                    one.style.marginBottom = 4;
                    one.tooltip = Recipes.All[makes[i]].Name;
                    one.pickingMode = PickingMode.Position;
                    row.Add(one);
                }
                if (makes.Count > most) row.Add(Cozy.Txt($"+{makes.Count - most}", 15f, Cozy.CremeSuave));
                list.Add(row);
            }
            card.Add(list);
            if (current) return card;

            if (self.Profession != Profession.Worker)
            {
                Label keeps = Cozy.Txt($"{self.Name} guarda a experiência de {Professions.Name(self.Profession).ToLowerInvariant()}.", 14f, Cozy.CremeSuave, wrap: true);
                keeps.style.marginTop = 8;
                keeps.style.flexShrink = 0;
                card.Add(keeps);
            }
            string closed = rule ?? missing;
            Label state = Cozy.Txt(closed != null ? Capital(closed) : "Requisitos cumpridos", 16f, closed != null ? Cozy.Falta : Cozy.Ganho, wrap: true);
            state.name = "oficio-motivo";
            state.style.marginTop = 6;
            state.style.marginBottom = 8;
            state.style.flexShrink = 0;
            card.Add(state);
            Button change = Cozy.BotaoGuia("Trocar para " + lower, () =>
            {
                if (Em.Exists(who)) Em.SetComponentData(who, new ProfessionRequest { Wanted = pick, Pending = true });
                CloseJobGrid();
            }, Cozy.BotaoTipo.Confirmar, altura: 44f, ligado: closed == null);
            change.name = "trocar-oficio";
            change.style.flexShrink = 0;
            card.Add(change);
            return card;
        }
    }
}
