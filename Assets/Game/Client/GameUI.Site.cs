using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Village;
using Hearth.Voxels.Mechanics;
using Hearth.Voxels.Construction;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A building site's window (a click on its ghost), as Stonehearth's building editor: how far
    /// it is and what it still takes; on a blueprint not yet begun, its walls (material and
    /// height) and roof can still be changed; it can be ordered built, paused back to a plan,
    /// cancelled or kept as a blueprint.
    /// </summary>
    public partial class GameUI
    {
        Entity _site;
        /// <summary>The wall the material picker is for (-1: all).</summary>
        int _wallSide = -1;
        readonly Dictionary<Item, int> _siteCost = new Dictionary<Item, int>();

        int _manualIndex = -1;
        public void OpenSite(Entity site, Unity.Mathematics.int3? hit = null)
        {
            _manualIndex = hit.HasValue ? ConstructionApi.WallIndex(Em, site, hit.Value) : -1;
            _site = site;
            OpenWindow("obra");
        }

        Unity.Mathematics.int3 _ladderCell;
        public void OpenLadder(Unity.Mathematics.int3 cell)
        {
            _ladderCell = cell;
            OpenWindow("escada");
        }

        void LadderWindow()
        {
            ObjectIdentity("Escada", SheetIcon("items/hammer"), "Acesso vertical");
            Add(Cozy.Button("Desmontar escada", () =>
            {
                var result = ConstructionApi.RemoveLadder(Em, _ladderCell, out Entity site);
                if (result.Ok) OpenSite(site);
                else CloseWindow();
            }, Cozy.Terracotta, 13));
        }

        Entity _installation;

        public void OpenInstallation(Entity e)
        {
            _installation = e;
            OpenWindow("instalar");
        }

        Button PriorityButton(Entity target, string label)
        {
            bool urgent = Em.HasComponent<WorkFirst>(target);
            return Cozy.Btn(urgent ? "Retirar prioridade" : label, () =>
            {
                WorkPriority.Mark(Em, target, !urgent);
                RenderWindow();
            }, urgent ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, "icons/urgente", small: true);
        }

        void PartActions(Entity part)
        {
            if (!Em.HasComponent<MechanicalPart>(part)) return;
            bool ready = MechanicsSystem.IsBuilt(Em, part);
            var actions = Cozy.Row(4);
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.marginBottom = 8;
            void Remove(bool store)
            {
                var error = StockpileOps.RemovePart(Em, part, store);
                if (error == null) CloseWindow();
                ToolController.Instance.Message = error ?? (store ? "Objeto guardado." : "Objeto removido.");
            }
            // H2-6: a máquina de cerco não se move: desmonta-se e monta-se de novo.
            if (!Hearth.Village.SiegeEngines.Is(Em.GetComponentData<MechanicalPart>(part).Kind))
                actions.Add(Cozy.Button("Mover", () => { CloseWindow(); ToolController.Instance.BeginMove(part); }, Cozy.CreamDark, 12));
            var item = ObjectCosts.For(Em.GetComponentData<MechanicalPart>(part).Kind).Cost1;
            if (ready && StockpileOps.Stores(item))
                actions.Add(Cozy.Button("Guardar", () => Remove(true), Cozy.Honey, 12));
            string asked = $"excluir:{part.Index}:{part.Version}";
            if (Kept(asked, false))
            {
                actions.Clear();
                actions.Add(Cozy.Button(ready ? "Excluir sem recuperar" : "Confirmar cancelamento", () => Remove(false), Cozy.Terracotta, 12));
                actions.Add(Cozy.Button("Voltar", () => { Keep(asked, false); RenderWindow(); }, Cozy.CreamDark, 12));
            }
            else actions.Add(Cozy.Button(ready ? "Excluir" : "Cancelar instalação", () => { Keep(asked, true); RenderWindow(); }, Cozy.Terracotta, 12));
            Add(actions);
        }

        void InstallationWindow()
        {
            if (!Em.HasComponent<MechanicalPart>(_installation)) { CloseWindow(); return; }
            var part = Em.GetComponentData<MechanicalPart>(_installation);
            var build = Em.HasComponent<ObjectBuild>(_installation) ? Em.GetComponentData<ObjectBuild>(_installation) : new ObjectBuild { Built = true };
            ObjectIdentity(Capital(PartCatalog.Name(part.Kind)), SheetIcon(PlaceIcon(part.Kind)), build.Built ? "Pronto" : "Aguardando instalação");
            PartActions(_installation);
            if (build.Built) return;
            void Need(Item item, int left)
            {
                if (left <= 0) return;
                int recipe = Recipes.Making(item);
                string trade = recipe >= 0 ? " · " + Professions.Name(Recipes.All[recipe].Profession) : "";
                Add(Cozy.Txt($"{left} × {ItemCatalog.Name(item)}" + trade, 13f, Cozy.Creme));
            }
            if (part.Kind == PartKind.Workbench && build.Have1 == 0)
                Add(Cozy.Txt("Use uma bancada do estoque ou peça a um carpinteiro para montá-la com uma tora.", 13f, Cozy.Creme));
            else if (part.Kind == PartKind.MasonBench && build.Have1 == 0)
                Add(Cozy.Txt("O artesão de pedra monta a bancada com uma pedra.", 13f, Cozy.Creme));
            else Need(build.Cost1, build.Need1 - build.Have1);
            Need(build.Cost2, build.Need2 - build.Have2);
            Add(PriorityButton(_installation, "Priorizar instalação"));
        }

        void SiteWindow()
        {
            EntityManager em = Em;
            if (_site == Entity.Null || !em.Exists(_site) || !em.HasComponent<ConstructionSite>(_site))
            {
                ObjectIdentity("Obra", SheetIcon("icons/planta"), "Obra removida");
                return;
            }
            Entity site = _site;
            ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
            bool house = em.HasComponent<BuildingSpec>(site);
            BuildingSpec spec = house ? em.GetComponentData<BuildingSpec>(site) : default;
            string what = house ? (spec.Storeys >= 2 ? "Sobrado" : "Casa") + $" {spec.Room.Size.x}×{spec.Room.Size.y}"
                : s.Mining ? "Escavação" : s.Refund ? "Desmontagem" : "Construção";
            if (em.HasBuffer<ManualWall>(site))
            {
                int walls = em.GetBuffer<ManualWall>(site).Length;
                bool floor = false, roof = false;
                foreach (BuildTask t in em.GetBuffer<BuildTask>(site, true))
                {
                    floor |= t.Stage == BuildStage.Foundation;
                    roof |= t.Stage == BuildStage.Roof;
                }
                var parts = new List<string>();
                if (floor) parts.Add("Piso");
                if (walls > 0) parts.Add(walls == 1 ? "1 parede" : $"{walls} paredes");
                if (roof) parts.Add("Telhado");
                if (parts.Count > 0) what = string.Join(" · ", parts);
            }
            bool blocked = !s.Paused && !s.Draft && s.Status == SiteStatus.Blocked;
            string state = s.Paused ? "Pausada" : s.Draft ? "Planta" : blocked ? "Obra parada" : s.Status == SiteStatus.Complete ? "Concluída" : "Em andamento";
            ObjectIdentity(what, SheetIcon(house ? "icons/house" : "icons/hammer"), state, danger: blocked);

            _windowTitle.text = s.Draft ? "Editar projeto" : "Obra";
            WindowIcon("icons/hammer");
            if (s.Draft && !s.Refund && !s.Mining) DraftControls();

            if (s.Status != SiteStatus.Complete) Add(PriorityButton(site, "Priorizar obra"));
            if (!s.Draft)
            {
                var progress = Cozy.Row(8);
                progress.style.alignItems = Align.Center;
                VisualElement bar = Cozy.Bar(Cozy.Sage, 200f);
                Cozy.Fill(bar, s.Total > 0 ? 1f - s.Remaining / (float)s.Total : 1f);
                progress.Add(bar);
                progress.Add(Cozy.Txt($"{s.Total - s.Remaining}/{s.Total}", 12f, Cozy.Creme));
                Add(progress);
                if (blocked && s.Reason != BlockReason.None)
                {
                    Add(Cozy.Txt(Capital(ConstructionSite.ReasonText(s.Reason)), 13f, Cozy.CremeSuave));
                    Unity.Mathematics.int3 v = s.ReasonVoxel;
                    Button there = Cozy.Btn("Ver bloqueio no mapa", () => Rig?.MoveTo(new Vector3(v.x + 0.5f, v.y, v.z + 0.5f)),
                        Cozy.BtnKind.Ghost, "icons/olho", small: true);
                    there.style.alignSelf = Align.FlexStart;
                    Add(there);
                }
                else if (!s.Mining && !s.Refund && s.Status == SiteStatus.Building)
                {
                    string stage = s.Stage switch
                    {
                        BuildStage.Foundation => "Fundação",
                        BuildStage.Walls => "Paredes",
                        BuildStage.Mechanisms => "Mecanismos",
                        _ => "Telhado",
                    };
                    Add(Cozy.Txt(stage, 13f, Cozy.CremeSuave));
                }
            }

            // What is still to come, against the stock.
            ConstructionApi.SiteCost(em, site, _siteCost);
            if (_siteCost.Count > 0)
            {
                ColonyStock stock = Colony.Stock(em);
                var bill = Cozy.Row(6);
                bill.style.alignItems = Align.Center;
                bill.style.marginTop = 6;
                bill.Add(Cozy.Txt(s.Draft ? "Materiais" : "Materiais restantes", 12f, Cozy.CremeSuave));
                foreach (var pair in _siteCost)
                {
                    var material = Cozy.ItemIcon(pair.Key, 20f);
                    material.style.marginLeft = 8;
                    material.style.marginRight = 4;
                    bill.Add(material);
                    int available = stock.Get(pair.Key);
                    bill.Add(Cozy.Text(available < pair.Value ? $"{available}/{pair.Value}" : pair.Value.ToString(), 13f, available >= pair.Value ? Cozy.Creme : Cozy.Terracotta, bold: true));
                }
                Add(bill);
            }

            // A blueprint not begun: its walls and roof can still change.
            if (s.Draft && em.HasBuffer<ManualWall>(site) && ConstructionApi.Untouched(em, site))
            {
                if (house)
                {
                    var room = spec.Room;
                    var styles = new[] { RoofStyle.Gable, RoofStyle.Hip, RoofStyle.Flat, RoofStyle.None };
                    void Cover(RoofStyle style, ushort material)
                    {
                        var tools = ToolController.Instance;
                        tools.History.Begin(Em);
                        if (!ConstructionApi.EditCover(Em, site, style, material)) tools.Message = "Sem espaço para essa cobertura.";
                        tools.History.End(Em);
                        RenderWindow();
                    }
                    Add(Cozy.Txt("Telhado", 13f, Cozy.Creme));
                    Add(Cozy.Seg(new[] { "Duas águas", "Quatro águas", "Plano", "Sem" }, System.Array.IndexOf(styles, room.RoofStyle),
                        i => Cover(styles[i], room.Roof), small: true));
                    if (room.RoofStyle != RoofStyle.None)
                        Add(Cozy.Seg(new[] { "Madeira", "Sapê" }, room.Roof == BlockIds.Thatch ? 1 : 0,
                            i => Cover(room.RoofStyle, i == 1 ? BlockIds.Thatch : BlockIds.RoofTiles), small: true));
                }
                var segments = em.GetBuffer<ManualWall>(site, true);
                if (_manualIndex >= 0 && _manualIndex < segments.Length)
                {
                    var wall = segments[_manualIndex].Segment;
                    void Change(int height, ushort material)
                    {
                        var tools = ToolController.Instance;
                        tools.History.Begin(Em);
                        bool done = ConstructionApi.EditWall(Em, site, _manualIndex, height, material);
                        tools.History.End(Em);
                        if (!done) tools.Message = "A alteração não cabe neste espaço.";
                        RenderWindow();
                    }
                    Add(Cozy.Txt(house ? "Altura do cômodo" : "Altura da parede", 13f, Cozy.Creme));
                    Add(Cozy.Seg(new[] { "4", "5", "6", "7", "8", "9", "10", "11", "12" }, wall.Height - 4,
                        i => Change(i + 4, wall.Block), small: true));
                    Add(Cozy.Txt("Material desta parede", 13f, Cozy.Creme));
                    Add(MaterialGrid(new[] { ("Madeira", BlockIds.Planks, Item.Log), ("Pedra", BlockIds.StoneBrick, Item.StoneBrick),
                        ("Barro", BlockIds.ClayBrick, Item.ClayBrick), ("Arenito", BlockIds.SandstoneBrick, Item.Sandstone),
                        ("Enxaimel", BlockIds.Plaster, Item.Clay) }, wall.Block, Colony.Stock(em), b => Change(wall.Height, b)));
                }
                else if (segments.Length > 0) Add(Cozy.Txt("Clique numa parede para editar.", 13f, Cozy.CremeSuave));
            }
            if (house && !em.HasBuffer<ManualWall>(site) && s.Draft && ConstructionApi.Untouched(em, site))
            {
                RoomSpec room = spec.Room;
                Button resize = Cozy.Button("Mudar tamanho", () =>
                {
                    if (ToolController.Instance == null) return;
                    ToolController.Instance.ResizeSite = site;
                    ToolController.Instance.SetTool(Tool.ResizeRoom);
                    _window.style.display = DisplayStyle.None;
                    _windowKind = "";
                }, Cozy.CreamDark, 12f);
                resize.tooltip = "Arraste uma das paredes para aumentar ou diminuir a casa";
                Add(resize);
                Add(Cozy.Txt("Material das paredes", 12f, Cozy.CremeSuave));
                (string name, ushort block, Item picture)[] walls =
                {
                    ("Madeira", BlockIds.Planks, Item.Log), ("Tijolo de pedra", BlockIds.StoneBrick, Item.StoneBrick), ("Pedra escura", BlockIds.StoneBrickDark, Item.DarkStone),
                    ("Arenito", BlockIds.SandstoneBrick, Item.Sandstone), ("Tijolo de barro", BlockIds.ClayBrick, Item.ClayBrick),
                    ("Enxaimel", BlockIds.Plaster, Item.Clay), ("Sapê", BlockIds.Thatch, Item.Grain),
                };
                // Which wall the material goes on: all of them, or one.
                Add(Cozy.Seg(new[] { "Todas", "Frente", "Direita", "Fundos", "Esquerda" }, _wallSide + 1,
                    i => { _wallSide = i - 1; RenderWindow(); }, small: true));
                Add(MaterialGrid(walls, _wallSide < 0 ? room.Wall : room.WallOf(_wallSide), Colony.Stock(em), b =>
                {
                    if (_wallSide < 0) { room.Wall = b; room.Wall1 = room.Wall2 = room.Wall3 = 0; }
                    else
                    {
                        // Each wall keeps what it has; the one chosen takes the new material.
                        ushort w1 = room.WallOf(1), w2 = room.WallOf(2), w3 = room.WallOf(3);
                        if (_wallSide == 0) room.Wall = b;
                        room.Wall1 = _wallSide == 1 ? b : w1;
                        room.Wall2 = _wallSide == 2 ? b : w2;
                        room.Wall3 = _wallSide == 3 ? b : w3;
                    }
                    Replan(site, room, spec.Storeys);
                }));

                Add(Cozy.Txt("Altura das paredes", 12f, Cozy.CremeSuave));
                int[] heights = { 5, 6, 7, 8 };
                Add(Cozy.Seg(new[] { "5", "6", "7", "8" }, System.Array.IndexOf(heights, room.WallHeight),
                    i => { room.WallHeight = heights[i]; Replan(site, room, spec.Storeys); }, small: true));

                Add(Cozy.Txt("Telhado", 12f, Cozy.CremeSuave));
                RoofStyle[] styles = { RoofStyle.Gable, RoofStyle.Hip, RoofStyle.Flat, RoofStyle.None };
                Add(Cozy.Seg(new[] { "Duas águas", "Quatro águas", "Plano", "Nenhum" }, System.Array.IndexOf(styles, room.RoofStyle),
                    i => { room.RoofStyle = styles[i]; Replan(site, room, spec.Storeys); }, small: true));
                ushort[] covers = { BlockIds.RoofTiles, BlockIds.Thatch };
                Add(Cozy.Seg(new[] { "Telhas de madeira", "Sapê (trigo)" }, System.Array.IndexOf(covers, room.Roof),
                    i => { room.Roof = covers[i]; Replan(site, room, spec.Storeys); }, small: true));
            }

            var buttons = Cozy.Row(6);
            buttons.style.marginTop = 10;
            if (s.Status != SiteStatus.Complete)
            {
                buttons.Add(Cozy.Btn(s.Paused ? "Retomar" : s.Draft ? "Construir" : "Pausar", () => { ConstructionApi.SetPaused(Em, site, !s.Draft && !s.Paused); RenderWindow(); },
                    s.Draft || s.Paused ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, s.Draft || s.Paused ? "icons/hammer" : "icons/pausa", small: true));
                buttons.Add(Cozy.Btn(s.Draft ? "Descartar" : "Cancelar", () => { if (Em.Exists(site)) Em.DestroyEntity(site); CloseWindow(); },
                    Cozy.BtnKind.Ghost, small: true));
            }
            if (house)
            {
                RoomSpec room = spec.Room;
                buttons.Add(Cozy.Btn("Salvar planta", () =>
                {
                    string name = $"Casa {room.Size.x}×{room.Size.y}";
                    Blueprints.Write(Blueprints.FromRooms(name, new[] { room }));
                    if (ToolController.Instance != null) ToolController.Instance.Message = $"Planta “{name}” salva. Veja em Construir › Plantas.";
                }, Cozy.BtnKind.Secondary, "icons/disquete", small: true));
            }
            Add(buttons);
        }

        Entity _groundItem;

        public void OpenGroundItem(Entity item)
        {
            _groundItem = item;
            OpenWindow("chao");
        }

        /// <summary>Something lying on the ground (a click on it): what and how many, how fresh,
        /// and putting it away first.</summary>
        void GroundItemWindow()
        {
            EntityManager em = Em;
            if (_groundItem == Entity.Null || !em.Exists(_groundItem) || !em.HasComponent<Hearth.Village.GroundItem>(_groundItem))
            {
                ObjectIdentity("Item no chão", SheetIcon("icons/pouch"), "Recolhido");
                return;
            }
            Entity item = _groundItem;
            Hearth.Village.GroundItem g = em.GetComponentData<Hearth.Village.GroundItem>(item);
            bool asked = em.HasComponent<Hearth.Village.HaulFirst>(item);
            bool carrying = g.ReservedBy != Entity.Null && em.Exists(g.ReservedBy);
            ObjectIdentity(Capital(ItemCatalog.Name(g.Item)), SheetItem(g.Item),
                carrying ? "Em coleta" : asked ? "Coleta priorizada" : "No chão");
            Add(Cozy.Txt(g.Count == 1 ? "1 unidade" : $"{g.Count} unidades", 14f, Cozy.Creme));
            if (Hearth.Village.Spoilage.PerDay(g.Item) > 0f)
            {
                float left = (1f - g.Spoil) / Hearth.Village.Spoilage.PerDay(g.Item);
                Add(Cozy.Txt($"Estraga em cerca de {Mathf.Max(0f, left):0.#} dias", 12f, Cozy.CremeSuave));
            }
            if (carrying) return;
            var buttons = Cozy.Row(6);
            buttons.style.marginTop = 10;
            Button store = Cozy.Btn(asked ? "Retirar prioridade" : "Priorizar coleta", () =>
            {
                WorkPriority.Mark(Em, item, !asked);
                RenderWindow();
            }, Cozy.BtnKind.Primary, "icons/urgente", small: true);
            buttons.Add(store);
            Add(buttons);
        }

        public void AfterDraftUndo()
        {
            if (_windowKind == "obra")
            {
                if (Em.Exists(_site)) RenderWindow();
                else CloseWindow();
            }
            RefreshBuildMenu();
        }

        void Replan(Entity site, RoomSpec room, int storeys)
        {
            ToolController.Instance?.History.Begin(Em);
            PlanCheck check = ConstructionApi.ReplanRoom(Em, site, room, storeys, out Entity again);
            ToolController.Instance?.History.End(Em);
            if (Em.Exists(again)) _site = again;
            else if (ToolController.Instance != null) ToolController.Instance.Message = "Não dá: " + check;
            Sounds.Ui(check.Ok ? "click" : "error", 0.35f);
            RenderWindow();
        }
    }
}
