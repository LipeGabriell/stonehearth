using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Hearth.Client
{
    public enum Tool
    {
        Select,
        Stockpile,
        Field,
        Chop,
        Forage,
        Mine,
        House,
        Place,
        Ladder,
        /// <summary>Holding the banner at the start: click firm ground to found the village there.</summary>
        Banner,
    }

    /// <summary>
    /// What the mouse does in the world: select villagers, drag zones (stockpile, field), mark
    /// trees, bushes and digs, plan houses and place objects. Right click or Esc goes back to
    /// selecting; R turns what is being placed.
    /// </summary>
    public class ToolController : MonoBehaviour
    {
        public static ToolController Instance;

        public Tool Current = Tool.Select;
        public PartKind PlaceKind = PartKind.Workbench;
        public byte Orientation;
        public int HouseSize = 1;
        public string Message = "";

        Camera _camera;
        bool _dragging;
        int3 _dragStart, _dragEnd;
        bool _hasHover;
        VoxelHit _hover;

        public static readonly int2[] HouseSizes = { new int2(7, 6), new int2(9, 7), new int2(12, 9) };

        void Awake()
        {
            Instance = this;
            _camera = GetComponent<Camera>();
        }

        public void SetTool(Tool tool)
        {
            Current = tool;
            _dragging = false;
            Message = Help(tool);
        }

        public static string Help(Tool tool) => tool switch
        {
            Tool.Stockpile => "Arraste no chão para marcar um estoque.",
            Tool.Field => "Arraste na terra para marcar um campo (precisa de um fazendeiro).",
            Tool.Chop => "Arraste sobre árvores para marcá-las para corte (precisa de um lenhador).",
            Tool.Forage => "Arraste sobre arbustos de frutinhas para colhê-las.",
            Tool.Mine => "Arraste no chão ou na rocha para escavar 3 camadas (precisa de um minerador).",
            Tool.House => "Clique no chão para planejar uma casa. Os aldeões constroem.",
            Tool.Place => "Clique para colocar. R gira. Os aldeões trazem o material e montam.",
            Tool.Ladder => "Clique na face de um paredão para pôr uma escada.",
            Tool.Banner => "Clique em chão firme para fincar o estandarte.",
            _ => "Clique num aldeão para ver seus detalhes.",
        };

        static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        /// <summary>The voxel under the mouse this frame, if any (the region panel reads it).</summary>
        public bool HasHover => _hasHover;
        public int3 HoverVoxel => _hover.Voxel;

        void Update()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            Keyboard k = Keyboard.current;
            Mouse m = Mouse.current;
            if (GameBootstrap.Choosing)
            {
                if (m != null) HoldBanner(m);
                return;
            }
            if (!GameBootstrap.Playing) return;
            if (k == null || m == null) return;

            // Esc closes an open window or submenu first, like any other game window.
            if (k.escapeKey.wasPressedThisFrame && GameUI.Instance != null && !GameUI.Instance.Paused && GameUI.Instance.CloseWindow())
                return;
            if (k.escapeKey.wasPressedThisFrame && GameUI.Instance != null
                && (GameUI.Instance.Paused || (Current == Tool.Select && ColonyRenderSystem.Selected == Entity.Null)))
            {
                GameUI.Instance.TogglePause();
                return;
            }
            if (GameUI.Instance != null && GameUI.Instance.Paused) return;
            // A right click cancels; a right drag turns the camera instead.
            if (k.escapeKey.wasPressedThisFrame || (m.rightButton.wasReleasedThisFrame && !CameraRig.RightDragEnded && !GameUI.PointerOverUI))
            {
                if (Current != Tool.Select) SetTool(Tool.Select);
                else ColonyRenderSystem.Selected = Entity.Null;
            }
            if (k.rKey.wasPressedThisFrame)
                Orientation = (byte)((Orientation + (PartCatalog.AllowsDiagonal(PlaceKind) ? 1 : 2)) & 7);

            Ray ray = _camera.ScreenPointToRay(m.position.ReadValue());
            _hasHover = VoxelRaycast.Cast(Em, ray.origin, ray.direction, 400f, out _hover);
            bool overUi = GameUI.PointerOverUI;

            if (Current == Tool.Select)
            {
                if (m.leftButton.wasPressedThisFrame && !overUi) Pick(m.position.ReadValue());
                return;
            }

            bool dragTool = Current == Tool.Stockpile || Current == Tool.Field || Current == Tool.Chop || Current == Tool.Forage || Current == Tool.Mine;
            if (dragTool)
            {
                if (m.leftButton.wasPressedThisFrame && !overUi && _hasHover)
                {
                    _dragging = true;
                    _dragStart = _dragEnd = _hover.Voxel;
                }
                if (_dragging && _hasHover) _dragEnd = new int3(_hover.Voxel.x, _dragStart.y, _hover.Voxel.z);
                if (_dragging)
                {
                    DrawRect(_dragStart, _dragEnd);
                    if (m.leftButton.wasReleasedThisFrame)
                    {
                        _dragging = false;
                        ApplyRect(math.min(_dragStart, _dragEnd), math.max(_dragStart, _dragEnd));
                    }
                }
                else if (_hasHover) DrawRect(_hover.Voxel, _hover.Voxel);
                return;
            }

            if (!_hasHover) return;
            int3 feet = _hover.Voxel + _hover.Normal;
            switch (Current)
            {
                case Tool.House:
                {
                    if (_hover.Normal.y != 1) return;
                    int2 size = HouseSizes[math.clamp(HouseSize, 0, 2)];
                    int3 corner = feet - new int3(size.x / 2, 0, size.y / 2);
                    DrawRect(corner - new int3(0, 1, 0), corner + new int3(size.x - 1, -1, size.y - 1));
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        RoomSpec spec = RoomSpec.Cottage(corner);
                        spec.Size = size; // walls of the house's own height (six blocks: the door is four)
                        PlanCheck check = ConstructionApi.SubmitRoom(Em, spec, out _, builders: 0);
                        Message = check.Ok ? "Casa planejada: os aldeões trazem o material e constroem." : "Não dá para construir aqui: " + check;
                        Sounds.Ui(check.Ok ? "confirm" : "error", 0.45f);
                    }
                    break;
                }
                case Tool.Place:
                {
                    var cells = new NativeList<int3>(32, Allocator.Temp);
                    PartCatalog.Footprint(PlaceKind, feet, Orientation, cells);
                    PlaceError can = MechanicsApi.CanPlace(Em, PlaceKind, feet, Orientation);
                    Color c = can == PlaceError.None ? Cozy.Sage : Cozy.Terracotta;
                    foreach (int3 cell in cells)
                        Cubes.Draw(Matrix4x4.TRS((float3)cell + 0.5f, Quaternion.identity, new Vector3(0.9f, 0.9f, 0.9f) * 0.98f), new Color(c.r, c.g, c.b, 1f), false);
                    cells.Dispose();
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        PlaceError error = MechanicsApi.TryPlace(Em, PlaceKind, feet, Orientation, out _, built: false);
                        Message = error == PlaceError.None
                            ? $"{PartCatalog.Name(PlaceKind)} planejada: os aldeões trazem o material."
                            : "Não cabe aqui (" + error + ").";
                        Sounds.Ui(error == PlaceError.None ? "place" : "error", 0.45f);
                    }
                    break;
                }
                case Tool.Ladder:
                {
                    if (_hover.Normal.y != 0) return;
                    // From the floor in front of the wall up to the wall's top.
                    VoxelReader reader = VoxelReader.Create(Em);
                    int3 bottom = feet;
                    while (!reader.IsSolid(bottom - new int3(0, 1, 0)) && bottom.y > _hover.Voxel.y - 30) bottom.y--;
                    int3 top = _hover.Voxel;
                    while (reader.IsSolid(top + new int3(0, 1, 0)) && top.y < _hover.Voxel.y + 30) top.y++;
                    int height = top.y - bottom.y + 2;
                    for (int y = 0; y < height; y++)
                        Cubes.Draw(Matrix4x4.TRS((float3)(bottom + new int3(0, y, 0)) + 0.5f, Quaternion.identity, new Vector3(0.8f, 0.9f, 0.8f)), Cozy.Honey, false);
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        PlanCheck check = ConstructionApi.SubmitLadder(Em, bottom, height, out _);
                        Message = check.Ok ? "Escada planejada." : "Não dá para pôr escada aqui: " + check;
                        Sounds.Ui(check.Ok ? "confirm" : "error", 0.45f);
                    }
                    break;
                }
            }
        }

        /// <summary>
        /// The start of the game: the player holds the banner. A ghost of it stands on the voxel
        /// under the mouse (on a green base where it can go, a red one where not) and a click on
        /// firm ground plants it there.
        /// </summary>
        void HoldBanner(Mouse m)
        {
            Current = Tool.Banner;
            Ray ray = _camera.ScreenPointToRay(m.position.ReadValue());
            _hasHover = VoxelRaycast.Cast(Em, ray.origin, ray.direction, 400f, out _hover);
            if (!_hasHover || GameUI.PointerOverUI)
            {
                Message = Help(Tool.Banner);
                return;
            }
            int3 feet = _hover.Voxel + _hover.Normal;
            string why;
            bool ok;
            if (_hover.Normal.y != 1)
            {
                ok = false;
                why = "Aponte para o chão, não para um paredão.";
            }
            else ok = GameBootstrap.CanPlant(Em, feet, out why);
            Message = ok ? "Chão firme: clique para fincar o estandarte aqui. Os moradores chegam em volta dele." : "Aqui não: " + why;
            Color c = ok ? Cozy.Sage : Cozy.Terracotta;
            Cubes.Draw(Matrix4x4.TRS((float3)feet + new float3(0.5f, 0.04f, 0.5f), Quaternion.identity, new Vector3(1.1f, 0.08f, 1.1f)), c, false);
            ColonyRenderSystem.DrawBanner(feet, Time.time, ghost: true);
            if (m.leftButton.wasPressedThisFrame)
            {
                bool planted = ok && GameBootstrap.Instance != null && GameBootstrap.Instance.Plant(feet);
                Sounds.Ui(planted ? "confirm" : "error", 0.45f);
            }
        }

        void Pick(Vector2 screen)
        {
            EntityManager em = Em;
            using var query = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerBody));
            using var all = query.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestDistance = 42f;
            foreach (Entity v in all)
            {
                Vector3 p = em.GetComponentData<VillagerBody>(v).Position + new float3(0, CharacterScale.Height * 0.5f, 0);
                Vector3 s = _camera.WorldToScreenPoint(p);
                if (s.z < 0) continue;
                float d = Vector2.Distance(screen, s);
                if (d < bestDistance) { bestDistance = d; best = v; }
            }
            if (best == Entity.Null && GameUI.Instance != null)
            {
                // No villager there: a configurable part (a gearbox) under the cursor opens its window.
                Entity part = PartUnder(_camera.ScreenPointToRay(screen));
                if (part != Entity.Null)
                {
                    GameUI.Instance.OpenGearbox(part);
                    return;
                }
            }
            if (best != Entity.Null && best != ColonyRenderSystem.Selected) Sounds.Ui("select", 0.4f);
            ColonyRenderSystem.Selected = best;
        }

        /// <summary>The first configurable part along a ray, before the ground it hits.</summary>
        Entity PartUnder(Ray ray)
        {
            EntityManager em = Em;
            using (var q = em.CreateEntityQuery(typeof(MechanicsState)))
                if (q.IsEmpty) return Entity.Null;
            MechanicsState state = MechanicsApi.State(em);
            float reach = _hasHover ? _hover.Distance + 1f : 200f;
            int3 last = new int3(int.MinValue);
            for (float t = 0f; t < reach; t += 0.08f)
            {
                int3 cell = (int3)math.floor((float3)(ray.origin + ray.direction * t));
                if (cell.Equals(last)) continue;
                last = cell;
                if (cell.y > ViewSlice.Level) continue;
                if (state.Occupancy.TryGetValue(cell, out Entity e) && em.Exists(e)
                    && PartCatalog.Configurable(em.GetComponentData<MechanicalPart>(e).Kind))
                    return e;
            }
            return Entity.Null;
        }

        void ApplyRect(int3 min, int3 max)
        {
            Sounds.Ui("confirm", 0.4f);
            EntityManager em = Em;
            int2 size = max.xz - min.xz + 1;
            switch (Current)
            {
                case Tool.Stockpile:
                    size = math.min(size, new int2(12, 12));
                    StockpileOps.Create(em, new int3(min.x, min.y + 1, min.z), size);
                    Message = $"Estoque de {size.x}×{size.y} criado.";
                    break;
                case Tool.Field:
                {
                    size = math.min(size, new int2(14, 14));
                    Entity f = em.CreateEntity(typeof(Field), typeof(FieldCell));
                    em.SetName(f, "Field");
                    em.SetComponentData(f, new Field { Min = min, Size = size });
                    DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(f);
                    cells.ResizeUninitialized(size.x * size.y);
                    for (int i = 0; i < cells.Length; i++) cells[i] = default;
                    Message = $"Campo de {size.x}×{size.y} marcado.";
                    break;
                }
                case Tool.Chop:
                case Tool.Forage:
                {
                    bool trees = Current == Tool.Chop;
                    VoxelReader reader = VoxelReader.Create(em);
                    DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(Colony.Ensure(em));
                    TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                    var found = new System.Collections.Generic.List<TreeSite>();
                    int marked = 0;
                    for (int z = min.z; z <= max.z; z++)
                    for (int x = min.x; x <= max.x; x++)
                    for (int y = min.y - 6; y <= min.y + 14; y++)
                    {
                        var v = new int3(x, y, z);
                        ushort b = reader.Block(v);
                        bool hit = trees ? b == BlockIds.Log && reader.Block(v - new int3(0, 1, 0)) != BlockIds.Log : b == BlockIds.BerryBush || b == BlockIds.Fruit;
                        if (!hit) continue;
                        HarvestKind kind = trees ? HarvestKind.Tree : HarvestKind.Bush;
                        if (b == BlockIds.Fruit)
                        {
                            // A fruit: the fruit tree it hangs on, marked once at its trunk's corner.
                            bool seenTree = false;
                            foreach (TreeSite t in found)
                                if (Flora.TreeBlock(t, v) == BlockIds.Fruit) { v = t.Base; seenTree = true; break; }
                            if (!seenTree)
                            {
                                if (!Flora.TryTreeContaining(v, ctx, out TreeSite fruitTree, BlockIds.Fruit)) continue;
                                found.Add(fruitTree);
                                v = fruitTree.Base;
                            }
                            kind = HarvestKind.Fruit;
                        }
                        // A tree (its trunk, roots, branches) is marked once, at its trunk's corner.
                        if (trees)
                        {
                            bool seen = false;
                            foreach (TreeSite t in found)
                                if (Flora.TreeBlock(t, v) == BlockIds.Log) { v = t.Base; seen = true; break; }
                            if (!seen && Flora.TryTreeContaining(v, ctx, out TreeSite site))
                            {
                                found.Add(site);
                                v = site.Base;
                            }
                        }
                        bool known = false;
                        for (int i = 0; i < orders.Length; i++) known |= orders[i].Voxel.Equals(v);
                        if (known) continue;
                        orders.Add(new HarvestOrder { Kind = kind, Voxel = v });
                        marked++;
                    }
                    Message = trees ? $"{marked} árvores marcadas para corte." : $"{marked} arbustos e árvores de fruta marcados.";
                    break;
                }
                case Tool.Mine:
                {
                    PlanCheck check = ConstructionApi.SubmitDig(em, new int3(min.x, min.y - 2, min.z), new int3(max.x, min.y, max.z), out _);
                    Message = check.Ok ? "Escavação marcada." : "Nada para escavar aqui.";
                    break;
                }
            }
        }

        /// <summary>Outline a rectangle of voxels (top faces at y + 1) with thin honey-coloured bars.</summary>
        static void DrawRect(int3 a, int3 b)
        {
            int3 min = math.min(a, b), max = math.max(a, b);
            float y = min.y + 1.04f;
            float x0 = min.x, x1 = max.x + 1, z0 = min.z, z1 = max.z + 1;
            Color c = Cozy.Honey;
            Cubes.Draw(Matrix4x4.TRS(new Vector3((x0 + x1) / 2, y, z0), Quaternion.identity, new Vector3(x1 - x0 + 0.1f, 0.08f, 0.1f)), c, false);
            Cubes.Draw(Matrix4x4.TRS(new Vector3((x0 + x1) / 2, y, z1), Quaternion.identity, new Vector3(x1 - x0 + 0.1f, 0.08f, 0.1f)), c, false);
            Cubes.Draw(Matrix4x4.TRS(new Vector3(x0, y, (z0 + z1) / 2), Quaternion.identity, new Vector3(0.1f, 0.08f, z1 - z0 + 0.1f)), c, false);
            Cubes.Draw(Matrix4x4.TRS(new Vector3(x1, y, (z0 + z1) / 2), Quaternion.identity, new Vector3(0.1f, 0.08f, z1 - z0 + 0.1f)), c, false);
        }
    }
}
