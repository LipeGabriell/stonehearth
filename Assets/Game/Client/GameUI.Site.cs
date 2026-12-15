using System.Collections.Generic;
using Hearth.Voxels;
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

        public void OpenSite(Entity site)
        {
            _site = site;
            OpenWindow("obra");
        }

        void SiteWindow()
        {
            EntityManager em = Em;
            if (_site == Entity.Null || !em.Exists(_site) || !em.HasComponent<ConstructionSite>(_site))
            {
                _windowTitle.text = "Obra";
                Add(Cozy.Text("Esta obra já não existe.", 13f, Cozy.InkSoft));
                return;
            }
            Entity site = _site;
            ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
            bool house = em.HasComponent<BuildingSpec>(site);
            BuildingSpec spec = house ? em.GetComponentData<BuildingSpec>(site) : default;
            string what = house ? (spec.Storeys >= 2 ? "Sobrado" : "Casa") + $" {spec.Room.Size.x}×{spec.Room.Size.y}" : "Construção";
            _windowTitle.text = s.Draft ? what + " · planta" : what;

            if (!s.Draft)
            {
                var progress = Cozy.Row(8);
                progress.style.alignItems = Align.Center;
                VisualElement bar = Cozy.Bar(Cozy.Sage, 200f);
                Cozy.Fill(bar, s.Total > 0 ? 1f - s.Remaining / (float)s.Total : 1f);
                progress.Add(bar);
                progress.Add(Cozy.Text(s.Describe(), 12f, s.Status == SiteStatus.Blocked ? Cozy.Terracotta : Cozy.InkSoft));
                Add(progress);
                if (s.Status == SiteStatus.Blocked && s.Reason != BlockReason.None)
                {
                    Unity.Mathematics.int3 v = s.ReasonVoxel;
                    Button there = Cozy.Button("Ir até lá", () => Rig?.MoveTo(new Vector3(v.x + 0.5f, v.y, v.z + 0.5f)), Cozy.CreamDark, 12f);
                    there.tooltip = "Leva a câmera ao ponto onde a obra parou (marcado em vermelho)";
                    Add(there);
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
                bill.Add(Cozy.Text(s.Draft ? "Custa" : "Falta", 12f, Cozy.InkSoft));
                foreach (var pair in _siteCost)
                {
                    bill.Add(Cozy.ItemIcon(pair.Key, 20f));
                    bill.Add(Cozy.Text(pair.Value.ToString(), 13f, stock.Get(pair.Key) >= pair.Value ? Cozy.Creme : Cozy.Terracotta, bold: true));
                }
                Add(bill);
            }

            // A blueprint not begun: its walls and roof can still change.
            if (house && s.Draft && ConstructionApi.Untouched(em, site))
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
                Add(Cozy.Text("Paredes de", 12f, Cozy.InkSoft));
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

                Add(Cozy.Text("Altura das paredes", 12f, Cozy.InkSoft));
                int[] heights = { 5, 6, 7, 8 };
                Add(Cozy.Seg(new[] { "5", "6", "7", "8" }, System.Array.IndexOf(heights, room.WallHeight),
                    i => { room.WallHeight = heights[i]; Replan(site, room, spec.Storeys); }, small: true));

                Add(Cozy.Text("Telhado", 12f, Cozy.InkSoft));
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
                buttons.Add(Cozy.Button(s.Draft ? "Construir" : "Pausar", () => { ConstructionApi.SetDraft(Em, site, !s.Draft); RenderWindow(); },
                    s.Draft ? Cozy.Honey : Cozy.CreamDark, 13f));
                buttons.Add(Cozy.Button(s.Draft ? "Descartar" : "Cancelar", () => { if (Em.Exists(site)) Em.DestroyEntity(site); _window.style.display = DisplayStyle.None; _windowKind = ""; }, Cozy.CreamDark, 13f));
            }
            if (house)
            {
                RoomSpec room = spec.Room;
                buttons.Add(Cozy.Button("Salvar planta", () =>
                {
                    string name = $"Casa {room.Size.x}×{room.Size.y}";
                    Blueprints.Write(Blueprints.FromRooms(name, new[] { room }));
                    if (ToolController.Instance != null) ToolController.Instance.Message = $"Planta “{name}” salva. Veja em Construir › Plantas.";
                }, Cozy.CreamDark, 13f));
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
                _windowTitle.text = "No chão";
                Add(Cozy.Text("Já foi recolhido.", 13f, Cozy.InkSoft));
                return;
            }
            Entity item = _groundItem;
            Hearth.Village.GroundItem g = em.GetComponentData<Hearth.Village.GroundItem>(item);
            _windowTitle.text = ItemCatalog.Name(g.Item);
            var line = Cozy.Row(8);
            line.style.alignItems = Align.Center;
            line.Add(Cozy.ItemIcon(g.Item, 28f));
            line.Add(Cozy.Txt($"{g.Count} no chão", 14f, Cozy.Creme));
            Add(line);
            if (Hearth.Village.Spoilage.PerDay(g.Item) > 0f)
            {
                float left = (1f - g.Spoil) / Hearth.Village.Spoilage.PerDay(g.Item);
                Add(Cozy.Txt($"Estraga em uns {Mathf.Max(0f, left):0.#} dias aqui fora", 11f, Cozy.CremeSuave));
            }
            bool asked = em.HasComponent<Hearth.Village.HaulFirst>(item);
            bool carrying = g.ReservedBy != Entity.Null && em.Exists(g.ReservedBy);
            var buttons = Cozy.Row(6);
            buttons.style.marginTop = 10;
            Button store = Cozy.Button(carrying ? "Alguém está levando" : asked ? "Na frente da fila" : "Guardar no estoque", () =>
            {
                if (!Em.HasComponent<Hearth.Village.HaulFirst>(item)) Em.AddComponent<Hearth.Village.HaulFirst>(item);
                RenderWindow();
            }, asked || carrying ? Cozy.CreamDark : Cozy.Honey, 13f);
            store.SetEnabled(!asked && !carrying);
            store.tooltip = "Um carregador leva antes de qualquer outra coisa";
            buttons.Add(store);
            Add(buttons);
        }

        void Replan(Entity site, RoomSpec room, int storeys)
        {
            PlanCheck check = ConstructionApi.ReplanRoom(Em, site, room, storeys, out Entity again);
            if (check.Ok) _site = again;
            else if (ToolController.Instance != null) ToolController.Instance.Message = "Não dá: " + check;
            Sounds.Ui(check.Ok ? "click" : "error", 0.35f);
            RenderWindow();
        }
    }
}
