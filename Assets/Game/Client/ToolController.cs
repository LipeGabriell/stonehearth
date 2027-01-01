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
        MovePart,
        Ladder,
        /// <summary>Holding the banner at the start: click firm ground to found the village there.</summary>
        Banner,
        /// <summary>Drag a road: the top of the ground becomes gravel (quicker to walk on).</summary>
        Road,
        /// <summary>Click the ground to mark a spot for a sapling (an experienced farmer plants it).</summary>
        PlantTree,
        /// <summary>Build a saved blueprint: R turns it, a click plans it.</summary>
        Blueprint,
        /// <summary>Click a finished house's wall: a door there (or a window, with <see cref="ToolController.OpeningIsWindow"/>).</summary>
        AddOpening,
        /// <summary>Click a door or window: the wall is closed there.</summary>
        CloseOpening,
        /// <summary>Click where a wall starts, click where it ends: a straight wall between.</summary>
        Wall,
        /// <summary>Click a wall drawn with the wall tool: it is taken down and its material comes back.</summary>
        RemoveWall,
        /// <summary>Single blocks: clicks mark them (Ctrl+Z takes the last back), Enter orders them.</summary>
        Blocks,
        /// <summary>Drag the ground of a coop for hens.</summary>
        Coop,
        /// <summary>Drag the ground of a pasture for sheep.</summary>
        Pasture,
        HuntingArea,
        /// <summary>Click where a fence starts and where it ends: a straight fence of fence pieces.</summary>
        Fence,
        /// <summary>Click the ground: the fighters' rally point.</summary>
        Rally,
        PatrolRoute,
        /// <summary>EXTRA-2: click the ground for the next point of a group's route (the route sheet is open).</summary>
        TravelRoute,
        /// <summary>Drag over the tops of walls: a roof alone, in the chosen shape.</summary>
        Roof,
        /// <summary>Click the top of a block (a tower one built): an archer keeps watch there; click a post to take it away.</summary>
        Lookout,
        /// <summary>Click a sprocket, then another: an iron chain between them joins their axles.</summary>
        Chain,
        /// <summary>Click firm ground: the village's banner moves there.</summary>
        MoveBanner,
        /// <summary>Click where stairs start (R turns them): a flight up as high as the walls.</summary>
        Stairs,
        /// <summary>Click firm ground: the village's campfire moves there.</summary>
        MoveCampfire,
        /// <summary>Drag the herbalist's gathering ground.</summary>
        HerbArea,
        /// <summary>Drag an area: its ground becomes a floor of the chosen material.</summary>
        Floor,
        /// <summary>Drag a side of a house still on paper: it moves there (the house grows or shrinks).</summary>
        ResizeRoom,
        WolfPatrol,
        DirectVillager,
        PriorityHaul,
        /// <summary>Click the ground in range: the catapult drops its stones there.</summary>
        AimEngine,
        /// <summary>H2-1: the outpost's marker in hand: click where the post goes (or where a taken marker moves).</summary>
        OutpostMarker,
        /// <summary>H2-2: clique no pé e no topo de um desnível: uma rampa de carroça entre eles.</summary>
        Ramp,
        /// <summary>H2-2: clique numa margem e na outra: uma ponte de tábuas entre elas.</summary>
        Bridge,
        /// <summary>H3-1: a zona Lote: a planta escolhida no cursor, numa cidade; R gira.</summary>
        CityLot,
        /// <summary>H4-4: clique no começo e no fim: um passadiço sobre a lama e as poças do pântano.</summary>
        Boardwalk,
    }

    /// <summary>
    /// What the mouse does in the world: select villagers, drag zones (stockpile, field), mark
    /// trees, bushes and digs, plan houses and place objects. Right click or Esc goes back to
    /// selecting; R turns what is being placed.
    /// </summary>
    public partial class ToolController : MonoBehaviour
    {
        public static ToolController Instance;

        public Tool Current = Tool.Select;
        public PartKind PlaceKind = PartKind.Workbench;
        Entity _movingPart = Entity.Null;
        public byte Orientation;
        /// <summary>Storeys of new houses (1 or 2).</summary>
        public int HouseStoreys = 1;
        int3? _wallStart;
        int3? _fenceFrom;

        /// <summary>Most a fence rectangle spans (a pasture's 16 by 16 inside, its fence round it).</summary>
        const int FenceSpan = 18;

        /// <summary>Shift held with the fence: press where one corner goes, drag, let go at the other;
        /// a fence piece goes on every cell round the edge (planned: the villagers bring the logs).</summary>
        void FenceRectangle(Mouse m, int3 feet, bool overUi)
        {
            if (!_fenceFrom.HasValue)
            {
                DrawRect(feet - new int3(0, 1, 0), feet - new int3(0, 1, 0));
                Message = "Segure Shift e arraste: a cerca vai em volta do retângulo.";
                if (m.leftButton.wasPressedThisFrame && !overUi) _fenceFrom = feet;
                return;
            }
            int3 a = _fenceFrom.Value;
            (int3 lo, int3 hi) = FenceCorners(a, feet);
            // The ring of cells (drawn a block under the feet, as the other area tools are).
            DrawRect(new int3(lo.x, lo.y - 1, lo.z), new int3(hi.x, lo.y - 1, lo.z));
            DrawRect(new int3(lo.x, lo.y - 1, hi.z), new int3(hi.x, lo.y - 1, hi.z));
            DrawRect(new int3(lo.x, lo.y - 1, lo.z), new int3(lo.x, lo.y - 1, hi.z));
            DrawRect(new int3(hi.x, lo.y - 1, lo.z), new int3(hi.x, lo.y - 1, hi.z));
            Message = $"Cerca em volta de {hi.x - lo.x + 1} × {hi.z - lo.z + 1}: solte para planejar.";
            if (!m.leftButton.wasReleasedThisFrame) return;
            _fenceFrom = null;
            if (overUi) return;
            int placed = 0;
            foreach ((int3 cell, byte orientation) in FenceRing(lo, hi))
                if (MechanicsApi.TryPlace(Em, PartKind.Fence, cell, orientation, out _, built: false) == PlaceError.None) placed++;
            Message = placed > 0 ? $"Cerca de {placed} peças planejada. Para entrar, troque uma peça por um portão (Colocar › Criação). Depois, Zonas › Pasto ou Galinheiro e um clique dentro."
                                 : "Não coube cerca aqui.";
            Sounds.Ui(placed > 0 ? "place" : "error", 0.45f);
        }
        readonly System.Collections.Generic.List<int3> _pendingBlocks = new System.Collections.Generic.List<int3>();
        /// <summary>The block tool's material (Air takes blocks out).</summary>
        public ushort BlockMaterial = BlockIds.StoneBrick;
        /// <summary>A parede sob o cursor está só no papel.</summary>
        bool _openingOnPlan;
        /// <summary>The opening tool makes windows rather than doors.</summary>
        public bool OpeningIsWindow;
        public byte DoorStyle, WindowStyle;
        /// <summary>The door's leaf (PartStyles.Leaf) and, for furniture in hand, its tier (PartStyles).</summary>
        public byte DoorLeaf, PlaceStyle;
        /// <summary>H4-5: a porta e o portão de madeira ancestral.</summary>
        public bool AncientWood;
        public byte StyleInHand => PartStyles.HasTiers(PlaceKind) ? PlaceStyle : AncientWood && PlaceCatalog.AncientChoice(PlaceKind) ? PartStyles.Ancient(0) : (byte)0;
        /// <summary>O estilo da porta escolhida em Construir: o batente, a folha e a madeira.</summary>
        public byte DoorInHand => AncientWood ? PartStyles.Ancient(PartStyles.Door(DoorStyle, DoorLeaf)) : PartStyles.Door(DoorStyle, DoorLeaf);
        /// <summary>O cursor está dizendo por que a peça não pode (ou não serve) ali.</summary>
        bool _ruleShown;
        /// <summary>The blueprint the Blueprint tool builds.</summary>
        public Blueprint ChosenBlueprint;
        /// <summary>The crop new fields grow (and that a click on a field gives it).</summary>
        public Crop FieldCrop = Crop.Wheat;
        /// <summary>The walls' material for new houses (0: the cottage's own, planks).</summary>
        public ushort HouseWall;
        /// <summary>The roof of new houses, and the shape the roof tool lays.</summary>
        public RoofStyle HouseRoof = RoofStyle.Flat;
        /// <summary>What roofs are covered with: wooden shingles or straw thatch.</summary>
        public ushort HouseRoofBlock = BlockIds.RoofTiles;
        /// <summary>Floors (rooms and the floor tool): stone bricks, as the cottage has.</summary>
        public ushort FloorMaterial = BlockIds.StoneBrick;
        /// <summary>Wall height for rooms and walls (5 to 8; a door needs 5).</summary>
        public int HouseWallHeight = BuildPlanner.DoorHeight + 1;
        /// <summary>Sides new houses leave open (a bit per wall: 0 front, 1 right, 2 back, 3 left).</summary>
        public byte HouseOpenSides;
        public string Message = "";

        Camera _camera;
        bool _dragging;
        bool _mineFromTop;
        int3 _dragStart, _dragEnd;
        bool _hasHover;
        VoxelHit _hover;


        void Awake()
        {
            Instance = this;
            _camera = GetComponent<Camera>();
        }

        public void BeginMove(Entity part)
        {
            if (!Em.HasComponent<MechanicalPart>(part)) return;
            SetTool(Tool.MovePart);
            _movingPart = part;
            var p = Em.GetComponentData<MechanicalPart>(part);
            PlaceKind = p.Kind;
            Orientation = p.Orientation;
            Message = "Clique no destino. R gira. Esc cancela.";
        }

        /// <summary>EXTRA-10: a peça de parede vira as costas para a face sob o cursor.</summary>
        void TurnToWall(PartKind kind)
        {
            if (PartCatalog.OnWall(kind) && _hasHover && _hover.Normal.y == 0) Orientation = Hearth.Village.WallPieces.Facing(_hover.Normal);
        }


        public void SetTool(Tool tool)
        {
            if (Current == Tool.MovePart && tool != Tool.MovePart) _movingPart = Entity.Null;
            Current = tool;
            _dragging = false;
            _wallStart = null;
            _pendingBlocks.Clear();
            _chainFrom = Entity.Null;
            _fenceFrom = null;
            Message = "";
        }

        static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        /// <summary>What each tool does (no longer shown under the screen: the game shows no
        /// descriptive lines; kept for tooltips).</summary>
        public static string Help(Tool tool) => tool switch
        {
            Tool.Stockpile => "Arraste no chão para marcar um estoque.",
            Tool.Field => "Arraste na terra para marcar um campo (precisa de um fazendeiro).",
            Tool.Chop => "Arraste sobre árvores para marcá-las para corte (moradores autorizados).",
            Tool.Forage => "Arraste sobre arbustos de frutinhas para colhê-las.",
            Tool.Mine => "Arraste no chão ou na rocha para escavar 3 camadas (moradores autorizados).",
            Tool.House => "Arraste no chão o tamanho do cômodo (de 5 a 31). Os aldeões constroem.",
            Tool.Roof => "Clique no topo para cobrir o cômodo ou arraste para escolher a área.",
            Tool.ResizeRoom => "Arraste uma parede da planta para aumentar ou diminuir a casa.",
            Tool.Floor => "Arraste para nivelar o piso na altura do primeiro bloco.",
            Tool.HuntingArea => "Arraste a área onde o caçador pode abater animais selvagens.",
            Tool.HerbArea => "Arraste a área onde o herborista colhe ervas.",
            Tool.MoveCampfire => "Clique em chão firme para levar a fogueira para lá.",
            Tool.Stairs => "Clique onde a escada começa; R gira. Sobe até a altura das paredes.",
            Tool.Place => "Clique para colocar. R gira. Os aldeões trazem o material e montam.",
            Tool.MovePart => "Clique num objeto pronto e depois no local para onde quer levá-lo.",
            Tool.Ladder => "Clique num paredão, ou na beirada de cima, para pôr uma escada.",
            Tool.Banner => "Clique em chão firme para fundar a vila.",
            Tool.Road => "Arraste no chão para abrir uma estrada de cascalho (1 pedra por bloco). Anda-se mais rápido nela.",
            Tool.Ramp => "Clique no pé do desnível e depois no topo.",
            Tool.Bridge => "Clique numa margem e depois na outra.",
            Tool.Boardwalk => "Clique no começo e depois no fim do passadiço.",
            Tool.AimEngine => "Clique no chão, dentro do alcance, para marcar o alvo da catapulta.",
            Tool.PlantTree => "Clique no chão para marcar onde plantar uma muda (um fazendeiro praticante planta).",
            Tool.Blueprint => "Clique no chão para construir a planta. R gira.",
            Tool.AddOpening => "Clique na parede de uma casa (pronta ou em planta) para pôr uma porta ou janela ali.",
            Tool.CloseOpening => "Clique numa porta ou janela para fechar a parede ali.",
            Tool.Wall => "Clique onde a parede começa e em cada quina; botão direito termina.",
            Tool.RemoveWall => "Clique numa parede feita em linha para desmontá-la (o material volta).",
            Tool.Blocks => "Clique para marcar blocos (Ctrl+Z desfaz o último), Enter manda construir.",
            Tool.PatrolRoute => "Clique no chão para adicionar um ponto. Clique nele de novo para remover.",
            Tool.TravelRoute => "Clique no chão ou no mapa para o próximo ponto do caminho.",
            Tool.Rally => "Clique no chão para marcar o ponto de reunião dos guardas.",
            Tool.Chain => "Clique numa roda dentada e depois na outra para ligar os eixos com uma corrente.",
            Tool.MoveBanner => "Clique em chão firme para levar o estandarte para lá.",
            Tool.OutpostMarker => "Clique onde o marco do posto vai ficar.",
            Tool.CityLot => "Clique para marcar o lote. R gira.",
            Tool.Lookout => "Clique no alto da sua torre para marcar um posto de vigia (o arqueiro sobe por escada). Clique num posto para tirá-lo.",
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
            DrawStuckSites();
            if (World.DefaultGameObjectInjectionWorld != null) DrawPlannedFixtures();
            if (World.DefaultGameObjectInjectionWorld != null && (Current == Tool.HerbArea || Current == Tool.Forage))
            {
                // The herbalist's ground, while a gathering tool is in hand.
                Entity colony = Colony.Ensure(Em);
                if (Em.HasComponent<Hearth.Village.HerbArea>(colony))
                {
                    var area = Em.GetComponentData<Hearth.Village.HerbArea>(colony);
                    ZoneMarks.Rect(area.Min, area.Max, new Color32(120, 170, 90, 255));
                }
            }
            if (GameBootstrap.Choosing)
            {
                if (m != null) HoldBanner(m);
                return;
            }
            if (!GameBootstrap.Playing) return;
            if (k == null || m == null) return;
            if (GameUI.Instance != null && GameUI.Instance.DraggingDraft)
            {
                if (k.escapeKey.wasPressedThisFrame || m.rightButton.wasPressedThisFrame ||
                    (k.ctrlKey.isPressed && k.zKey.wasPressedThisFrame)) GameUI.Instance.CancelDraftDrag();
                return;
            }
            HoverVillager = GameUI.PointerOverUI || _camera == null ? Entity.Null : VillagerAt(m.position.ReadValue());

            // Esc closes an open window or submenu first, like any other game window.
            bool typing = Cozy.Typing;
            if (Current == Tool.PatrolRoute && !typing && (k.escapeKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame))
            {
                GameUI.Instance?.EndPatrol(k.enterKey.wasPressedThisFrame);
                return;
            }
            if (Current == Tool.TravelRoute && !typing && (k.escapeKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame))
            {
                GameUI.Instance?.EndWay(k.enterKey.wasPressedThisFrame); // EXTRA-2
                return;
            }
            if (!typing && k.escapeKey.wasPressedThisFrame && GameUI.Instance != null && !GameUI.Instance.Paused && GameUI.Instance.CloseWindow())
                return;
            if (GameUI.Instance != null && GameUI.Instance.Rebinding) return; // the keys card is listening
            if (!typing && k.escapeKey.wasPressedThisFrame && GameUI.Instance != null
                && (GameUI.Instance.Paused || (Current == Tool.Select && ColonyRenderSystem.Selected == Entity.Null)))
            {
                GameUI.Instance.TogglePause();
                return;
            }
            if (GameUI.Instance != null && GameUI.Instance.Paused) return;
            if (!typing && k.zKey.wasPressedThisFrame && k.ctrlKey.isPressed) { UndoDraft(); return; }
            // A right click cancels; a right drag turns the camera instead.
            if ((!typing && k.escapeKey.wasPressedThisFrame) || (m.rightButton.wasReleasedThisFrame && !CameraRig.RightDragEnded && !GameUI.PointerOverUI))
            {
                // A wall being drawn ends first (the tool stays in hand for the next one).
                if (GameUI.Instance != null && GameUI.Instance.CancelSpell()) { }
                else if ((Current == Tool.Wall || Current == Tool.Ramp || Current == Tool.Bridge || Current == Tool.Boardwalk) && _wallStart.HasValue) _wallStart = null;
                else if (Current != Tool.Select) SetTool(Tool.Select);
                else ColonyRenderSystem.Selected = Entity.Null;
            }
            if (KeyBindings.Pressed(GameAction.Rotate))
                Orientation = (byte)((Orientation + (PartCatalog.AllowsDiagonal(PlaceKind) ? 1 : 2)) & 7);

            if (_camera.TryGetComponent(out CameraRig rig)) TreeEntitySystem.Focus = (int3)math.floor((float3)rig.Focus);
            Ray ray = _camera.ScreenPointToRay(m.position.ReadValue());
            _hasHover = VoxelRaycast.Cast(Em, ray.origin, ray.direction, 400f, out _hover);
            if (Current == Tool.Roof)
            {
                if (_dragging && ray.direction.y < -0.0001f)
                {
                    float t = (_dragStart.y + 1 - ray.origin.y) / ray.direction.y;
                    if (t > 0 && t <= 400f)
                    {
                        int3 point = (int3)math.floor((float3)ray.GetPoint(t));
                        point.y = _dragStart.y;
                        _hover = new VoxelHit { Voxel = point, Normal = new int3(0, 1, 0), Distance = t };
                        _hasHover = true;
                    }
                }
                else if (ConstructionApi.PlannedTop(Em, ray.origin, ray.direction, _hasHover ? _hover.Distance : 400f, out var top))
                {
                    _hover = top;
                    _hasHover = true;
                }
            }
            bool overUi = GameUI.PointerOverUI;
            NoteUnderCursor(overUi); // o custo, quanto cabe ou por que não dá, antes do clique

            bool harvesting = Current == Tool.Chop || Current == Tool.Forage;
            if (overUi || (Current != Tool.Select && !harvesting)) ClearHover();
            else if (harvesting && !_dragging) OutlineHarvest();
            if (Current == Tool.Select)
            {
                bool aiming = GameUI.Instance != null && GameUI.Instance.SpellArmed;
                if (aiming && !overUi) GameUI.Instance.DrawSpellAim(Em, ray, _hasHover, _hover.Voxel + _hover.Normal);
                else if (!overUi) OutlineSelectable(ray);
                if (m.leftButton.wasPressedThisFrame && !overUi) Pick(m.position.ReadValue());
                return;
            }
            if (Current == Tool.MovePart)
            {
                if (m.leftButton.wasPressedThisFrame && !overUi && _hasHover)
                {
                    if (_movingPart == Entity.Null)
                    {
                        _movingPart = PartUnder(ray, kind => kind != PartKind.Door && kind != PartKind.Window && kind != PartKind.VillageHearth);
                        if (_movingPart != Entity.Null) BeginMove(_movingPart);
                        Message = _movingPart != Entity.Null ? "Objeto escolhido. Clique no novo local." : "Clique num objeto construído para movê-lo.";
                    }
                    else
                    {
                        int3 destination = _hover.Voxel + _hover.Normal;
                        PartKind movingKind = Em.GetComponentData<MechanicalPart>(_movingPart).Kind;
                        TurnToWall(movingKind);
                        string busy = Hearth.Village.StockpileOps.PartBusy(Em, _movingPart, false);
                        if (busy != null) { Message = busy; return; }
                        PlaceError moved = MechanicsApi.TryMove(Em, _movingPart, destination, Orientation);
                        Message = moved == PlaceError.None ? "Objeto movido." : moved switch
                        {
                            PlaceError.Blocked => "O novo local está bloqueado.",
                            PlaceError.Occupied => "O novo local já está ocupado.",
                            PlaceError.NotLoaded => "O novo local ainda não foi carregado.",
                            PlaceError.LinkedPart => "Desconecte a corrente antes de mover esta peça.",
                            PlaceError.NeedsWall or PlaceError.TooHigh or PlaceError.NeedsLava or PlaceError.LowCeiling => $"{Capital(PartCatalog.Name(movingKind))}: {PlaceCatalog.Why(moved, movingKind)}.",
                            _ => "Não foi possível mover o objeto."
                        };
                        if (moved == PlaceError.None) _movingPart = Entity.Null;
                    }
                    Sounds.Ui(_movingPart == Entity.Null ? "confirm" : "select", 0.4f);
                }
                return;
            }
            if (Current == Tool.OutpostMarker)
            {
                HoldMarker(m, overUi);
                return;
            }
            if (Current == Tool.CityLot)
            {
                HoldLot(m, overUi); // H3-1
                return;
            }
            if (Current == Tool.MoveBanner)
            {
                if (!_hasHover || overUi) return;
                int3 spot = _hover.Voxel + new int3(0, 1, 0);
                bool ok = GameBootstrap.CanPlant(Em, spot, out string why);
                string out_ = Banners.MoveBlocked(Em); // H1-4: not while the banner is out of its place
                if (out_ != null) { ok = false; why = Capital(out_) + "."; }
                ColonyRenderSystem.DrawBanner(spot, Time.time, ghost: true);
                if (m.leftButton.wasPressedThisFrame)
                {
                    if (ok)
                    {
                        Entity colony = Colony.Ensure(Em);
                        Em.SetComponentData(colony, new ColonyBanner { Cell = spot });
                        Message = "O estandarte agora fica aqui.";
                        SetTool(Tool.Select);
                    }
                    else Message = why;
                    Sounds.Ui(ok ? "place" : "error", 0.45f);
                }
                return;
            }
            if (Current == Tool.MoveCampfire)
            {
                if (!_hasHover || overUi) return;
                int3 spot = _hover.Voxel + new int3(0, 1, 0);
                bool ok = GameBootstrap.CanPlant(Em, spot, out string why);
                if (ok && Hearth.Village.VillageFires.Part(Em) != Entity.Null && Hearth.Village.VillageFires.SpotProblem(Em, spot) is string taken)
                {
                    ok = false;
                    why = Capital(taken) + ".";
                }
                ZoneMarks.Box(spot - new int3(1, 0, 1), spot + new int3(1, 0, 1), ok ? new Color32(240, 150, 60, 255) : new Color32(200, 70, 60, 255));
                if (m.leftButton.wasPressedThisFrame)
                {
                    if (ok) ok = Hearth.Village.VillageFires.Move(Em, spot, out why);
                    if (ok)
                    {
                        Message = "A fogueira agora fica aqui.";
                        SetTool(Tool.Select);
                    }
                    else Message = why;
                    Sounds.Ui(ok ? "place" : "error", 0.45f);
                }
                return;
            }
            if (Current == Tool.ResizeRoom)
            {
                ResizeRoomUpdate(m, overUi);
                return;
            }
            if (Current == Tool.Chain)
            {
                if (m.leftButton.wasPressedThisFrame && !overUi) LayChain(ray);
                return;
            }

            bool dragTool = Current == Tool.PriorityHaul || Current == Tool.Stockpile || Current == Tool.Field || Current == Tool.Chop || Current == Tool.Forage || Current == Tool.Mine || Current == Tool.Road || Current == Tool.Floor || Current == Tool.HerbArea
                            || Current == Tool.House || Current == Tool.Roof || MakesZone(Current);
            if (dragTool)
            {
                if (m.leftButton.wasPressedThisFrame && !overUi && _hasHover)
                {
                    _dragging = true;
                    _dragStart = _dragEnd = _hover.Voxel;
                    if (Current == Tool.Mine) _mineFromTop = _hover.Normal.y > 0;
                }
                if (_dragging && _hasHover)
                    _dragEnd = Current == Tool.Mine ? _hover.Voxel : new int3(_hover.Voxel.x, _dragStart.y, _hover.Voxel.z);
                bool zone = MakesZone(Current);
                if (_dragging && zone)
                {
                    int2 most = MaxSize(Current).Value - 1;
                    _dragEnd.xz = math.clamp(_dragEnd.xz, _dragStart.xz - most, _dragStart.xz + most);
                }
                if (_dragging)
                {
                    if (Current == Tool.Mine) ZoneMarks.Box(math.min(_dragStart, _dragEnd), math.max(_dragStart, _dragEnd), ToolColour());
                    else if (zone) PreviewZone(_dragStart, _dragEnd);
                    else if (Current == Tool.Roof && _dragStart.Equals(_dragEnd)
                        && ConstructionApi.RoofFootprint(Em, _dragStart, out var roofMin, out var roofMax)) DrawRect(roofMin, roofMax);
                    else DrawRect(_dragStart, _dragEnd);
                    if (Current == Tool.House) UpdateHousePreview(DraggedRoom());
                    if (m.leftButton.wasReleasedThisFrame)
                    {
                        _dragging = false;
                        ApplyRect(math.min(_dragStart, _dragEnd), math.max(_dragStart, _dragEnd));
                    }
                }
                else if (_hasHover && zone) PreviewZone(_hover.Voxel, _hover.Voxel);
                if (zone) return;
                if (_hasHover && Current == Tool.Roof &&
                    ConstructionApi.RoofFootprint(Em, _hover.Voxel, out var coverMin, out var coverMax)) DrawRect(coverMin, coverMax);
                else if (_hasHover) DrawRect(_hover.Voxel, _hover.Voxel);
                return;
            }

            if (!_hasHover) return;
            int3 feet = _hover.Voxel + _hover.Normal;
            switch (Current)
            {
                case Tool.AddOpening:
                {
                    int3 wall = _hover.Voxel;
                    // Walls still on paper are not in the world: the ray finds them in the plans.
                    _openingOnPlan = false;
                    if (!ConstructionApi.TryBuildingAt(Em, wall, out RoomSpec house) && !(_openingOnPlan = PlanWallUnder(ray, out wall, out house))) return;
                    var cells = new NativeList<int3>(16, Allocator.Temp);
                    if (BuildPlanner.OpeningAt(house, wall, !OpeningIsWindow, cells, out _))
                        foreach (int3 c in cells)
                            Cubes.Draw(Matrix4x4.TRS(new Vector3(c.x + 0.5f, c.y + 0.5f, c.z + 0.5f), Quaternion.identity, Vector3.one * 1.03f), new Color(0.9f, 0.75f, 0.4f, 0.5f), false);
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        History.Begin(Em);
                        PlanCheck check = ConstructionApi.SubmitOpening(Em, house, wall, !OpeningIsWindow, out _, OpeningIsWindow ? WindowStyle : DoorInHand);
                        History.End(Em);
                        Message = check.Ok ? (OpeningIsWindow ? "Janela planejada." : "Porta planejada.") : "Não cabe uma abertura aqui (perto demais do canto ou da borda).";
                        Sounds.Ui(check.Ok ? "confirm" : "error", 0.45f);
                    }
                    cells.Dispose();
                    break;
                }
                case Tool.Ramp:
                case Tool.Bridge:
                case Tool.Boardwalk:
                {
                    if (_hover.Normal.y != 1) return;
                    RoadWorkTool(m, feet, overUi);
                    break;
                }
                case Tool.Wall:
                {
                    if (_hover.Normal.y != 1) return;
                    if (_wallStart.HasValue)
                    {
                        int3 a = _wallStart.Value, b = new int3(feet.x, a.y, feet.z);
                        bool alongX = math.abs(b.x - a.x) >= math.abs(b.z - a.z);
                        b = alongX ? new int3(b.x, a.y, a.z) : new int3(a.x, a.y, b.z);
                        DrawRect(math.min(a, b) - new int3(0, 1, 0), math.max(a, b) - new int3(0, 1, 0));
                        if (m.leftButton.wasPressedThisFrame && !overUi)
                        {
                            ushort block = HouseWall != 0 ? HouseWall : BlockIds.Planks;
                            PlanCheck check = AsPlan(() => ConstructionApi.SubmitWall(Em, a, b, HouseWallHeight, block, out _));
                            Message = check.Ok ? "Clique na próxima quina. Botão direito encerra." : "Não dá para erguer a parede aqui: " + check;
                            Sounds.Ui(check.Ok ? "confirm" : "error", 0.45f);
                            // As in Stonehearth, the wall goes on from its end: one corner after another.
                            _wallStart = check.Ok ? b : null;
                        }
                    }
                    else
                    {
                        DrawRect(feet - new int3(0, 1, 0), feet - new int3(0, 1, 0));
                        if (m.leftButton.wasPressedThisFrame && !overUi) _wallStart = feet;
                    }
                    break;
                }
                case Tool.Blocks:
                {
                    bool removing = BlockMaterial == BlockIds.Air;
                    int3 cell = removing ? _hover.Voxel : _hover.Voxel + _hover.Normal;
                    DrawRect(cell - new int3(0, 1, 0), cell - new int3(0, 1, 0));
                    if (m.leftButton.wasPressedThisFrame && !overUi && !_pendingBlocks.Contains(cell)) _pendingBlocks.Add(cell);
                    foreach (int3 c in _pendingBlocks)
                        Cubes.Draw(Matrix4x4.TRS(new Vector3(c.x + 0.5f, c.y + 0.5f, c.z + 0.5f), Quaternion.identity, Vector3.one * (removing ? 1.04f : 0.96f)),
                            removing ? new Color(0.85f, 0.3f, 0.25f, 0.45f) : new Color(0.9f, 0.8f, 0.5f, 0.5f), false);
                    if (!Cozy.Typing && k.enterKey.wasPressedThisFrame && _pendingBlocks.Count > 0)
                    {
                        PlanCheck check = AsPlan(() => ConstructionApi.SubmitBlocks(Em, _pendingBlocks, BlockMaterial, out _));
                        Message = check.Ok ? $"{_pendingBlocks.Count} blocos planejados." : "Não dá: " + check;
                        Sounds.Ui(check.Ok ? "confirm" : "error", 0.45f);
                        if (check.Ok) _pendingBlocks.Clear();
                    }
                    break;
                }
                case Tool.Stairs:
                {
                    if (_hover.Normal.y != 1) return;
                    int3 forward = Directions.RotateOffset(new int3(0, 0, 1), (byte)(Orientation & 6));
                    int rise = HouseWallHeight + 1;
                    for (int i = 0; i < rise; i++)
                    {
                        int3 c = feet + forward * i + new int3(0, i, 0);
                        Cubes.Draw(Matrix4x4.TRS(new Vector3(c.x + 0.5f, c.y + 0.5f, c.z + 0.5f), Quaternion.identity, Vector3.one * 0.98f), new Color(0.45f, 0.7f, 1f, 0.45f), false);
                    }
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        PlanCheck check = AsPlan(() => ConstructionApi.SubmitStairs(Em, feet, forward, rise, FloorMaterial, out _));
                        Message = check.Ok ? $"Escada de {rise} degraus planejada. R gira." : "Não dá para fazer a escada aqui: " + check;
                        Sounds.Ui(check.Ok ? "confirm" : "error", 0.45f);
                    }
                    break;
                }
                case Tool.Lookout:
                {
                    if (_hover.Normal.y != 1) return;
                    DrawRect(feet - new int3(0, 1, 0), feet - new int3(0, 1, 0));
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        bool ok = Lookouts.Toggle(Em, feet, out bool added);
                        Message = !ok ? $"Já há {Lookouts.Most} postos de vigia." : added ? "Posto de vigia marcado: um arqueiro sobe para vigiar." : "Posto de vigia tirado.";
                        Sounds.Ui(ok ? "confirm" : "error", 0.4f);
                        SetTool(Tool.Select);
                    }
                    break;
                }
                case Tool.WolfPatrol:
                {
                    if (_hover.Normal.y != 1) break;
                    DrawRect(_hover.Voxel, _hover.Voxel);
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        if (WolfTraining.Patrol(Em, PatrolWolf, feet))
                        {
                            SetTool(Tool.Select);
                            Message = "Área de guarda alterada.";
                        }
                        else Message = "Sem caminho para o lobo. Escolha outro ponto.";
                    }
                    break;
                }
                case Tool.DirectVillager:
                {
                    if (_hover.Normal.y != 1) break;
                    DrawRect(_hover.Voxel, _hover.Voxel);
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        string refused = Em.Exists(DirectedVillager) ? DirectOrders.Refusal(Em, DirectedVillager, feet, ground: true) : null;
                        bool ok = refused == null && Em.World.GetExistingSystemManaged<VillagerSystem>()?.OrderMove(DirectedVillager, feet) == true;
                        SetTool(Tool.Select);
                        Message = refused != null ? "Não vai: " + refused + "." : ok ? "Destino marcado." : "Morador indisponível.";
                    }
                    break;
                }
                case Tool.AimEngine:
                {
                    if (!Em.Exists(AimedEngine) || !Em.HasComponent<MechanicalPart>(AimedEngine)) { SetTool(Tool.Select); break; }
                    if (_hover.Normal.y != 1) break;
                    MechanicalPart engine = Em.GetComponentData<MechanicalPart>(AimedEngine);
                    bool inRange = SiegeEngines.InRange(engine, feet, Engineers.Reach(Em, AimedEngine));
                    int r = Mathf.FloorToInt(SiegeEngines.AimRadius);
                    for (int dz = -r; dz <= r; dz++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (dx * dx + dz * dz > SiegeEngines.AimRadius * SiegeEngines.AimRadius) continue;
                        Cubes.Draw(Matrix4x4.TRS((float3)(feet + new int3(dx, 0, dz)) + new float3(0.5f, 0.06f, 0.5f), Quaternion.identity, new Vector3(0.92f, 0.1f, 0.92f)),
                            inRange ? Cozy.Honey : Cozy.Telha, false);
                    }
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        if (!inRange) { Message = "Fora do alcance da catapulta."; Sounds.Ui("error", 0.45f); break; }
                        EngineCrew crew = SiegeEngines.CrewOf(Em, AimedEngine);
                        crew.Aim = feet;
                        crew.HasAim = true;
                        SiegeEngines.SetCrew(Em, AimedEngine, crew);
                        SetTool(Tool.Select);
                        Message = "Alvo marcado.";
                        Sounds.Ui("confirm", 0.45f);
                    }
                    break;
                }
                case Tool.PatrolRoute:
                {
                    if (_hover.Normal.y != 1) return;
                    DrawRect(_hover.Voxel,_hover.Voxel);
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        var reader = VoxelReader.Create(Em);
                        if (!Nav.IsStandable(ref reader, feet)) { Message = "Escolha um ponto livre."; return; }
                        GameUI.Instance?.AddPatrolPoint(feet);
                    }
                    break;
                }
                case Tool.TravelRoute:
                {
                    // EXTRA-2: o chão clicado é o próximo ponto do caminho (a ficha acha o chão de pé perto).
                    if (_hover.Normal.y != 1) return;
                    DrawRect(_hover.Voxel, _hover.Voxel);
                    if (m.leftButton.wasPressedThisFrame && !overUi) GameUI.Instance?.AddWayPoint(feet);
                    break;
                }
                case Tool.Rally:
                {
                    if (_hover.Normal.y != 1) return;
                    DrawRect(feet - new int3(1, 1, 1), feet + new int3(1, -1, 1));
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        if (!Defense.SetRally(Em, feet, out Entity rallied, out string noRally))
                        {
                            Message = "Não dá para marcar aqui: " + noRally + ".";
                            Sounds.Ui("error", 0.4f);
                            break;
                        }
                        Message = $"Ponto de reunião de {Settlements.Name(Em, rallied)} marcado.";
                        Sounds.Ui("confirm", 0.4f);
                        SetTool(Tool.Select);
                    }
                    break;
                }
                case Tool.RemoveWall:
                {
                    if (!m.leftButton.wasPressedThisFrame || overUi) break;
                    if (!ConstructionApi.TryWallAt(Em, _hover.Voxel, out WallSegment wall, out _)) { Message = "Clique numa parede feita com a ferramenta Parede."; break; }
                    PlanCheck check = ConstructionApi.SubmitRemoveWall(Em, wall, out _);
                    Message = check.Ok ? "A parede vai ser desmontada; o material volta para o estoque."
                        : check.Problem == PlanProblem.Floating ? "Não dá para tirar esta parede, porque algo apoiado nela ficaria no ar." : "Não deu para desmontar: " + check;
                    Sounds.Ui(check.Ok ? "confirm" : "error", 0.45f);
                    break;
                }
                case Tool.CloseOpening:
                {
                    if (!m.leftButton.wasPressedThisFrame || overUi) break;
                    Entity part = MechanicsApi.PartAt(Em, _hover.Voxel);
                    if (part == Entity.Null || !Em.HasComponent<MechanicalPart>(part)) { Message = "Clique numa porta ou janela."; break; }
                    PartKind kind = Em.GetComponentData<MechanicalPart>(part).Kind;
                    if (kind != PartKind.Door && kind != PartKind.Window) { Message = "Clique numa porta ou janela."; break; }
                    ushort wallBlock = ConstructionApi.TryBuildingAt(Em, _hover.Voxel, out RoomSpec owner) ? owner.Wall : BlockIds.Planks;
                    PlanCheck check = ConstructionApi.SubmitCloseOpening(Em, part, wallBlock, out _);
                    Message = check.Ok ? "A parede vai ser fechada ali." : "Não deu para fechar: " + check;
                    Sounds.Ui(check.Ok ? "confirm" : "error", 0.45f);
                    break;
                }
                case Tool.Blueprint:
                {
                    if (_hover.Normal.y != 1 || ChosenBlueprint == null) return;
                    System.Collections.Generic.List<RoomSpec> rooms = Blueprints.Place(ChosenBlueprint, feet, Orientation / 2);
                    foreach (RoomSpec r in rooms)
                        DrawRect(r.Corner - new int3(0, 1, 0), r.Corner + new int3(r.Size.x - 1, -1, r.Size.y - 1));
                    if (rooms.Count > 0) UpdateHousePreview(rooms[0]);
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        string problem = null;
                        foreach (RoomSpec r in rooms)
                        {
                            RoomSpec room = r;
                            PlanCheck check = AsPlan(() => ConstructionApi.SubmitRoom(Em, room, out _, builders: 0));
                            if (!check.Ok) problem = check.ToString();
                        }
                        Message = problem == null ? $"Planta “{ChosenBlueprint.name}” planejada." : "Não dá para construir aqui: " + problem;
                        Sounds.Ui(problem == null ? "confirm" : "error", 0.45f);
                    }
                    break;
                }
                case Tool.PlantTree:
                {
                    if (_hover.Normal.y != 1) return;
                    DrawRect(feet - new int3(0, 1, 0), feet - new int3(0, 1, 0));
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        Entity colony = Colony.Ensure(Em);
                        if (!Em.HasBuffer<TreePlantOrder>(colony)) Em.AddBuffer<TreePlantOrder>(colony);
                        Em.GetBuffer<TreePlantOrder>(colony).Add(new TreePlantOrder { Spot = feet });
                        int saplings = Colony.Stock(Em).Get(Item.Sapling);
                        Message = saplings > 0 ? "Cova marcada: um fazendeiro praticante planta a muda." : "Cova marcada, mas não há mudas no estoque. Corte árvores para conseguir algumas.";
                        Sounds.Ui("confirm", 0.4f);
                    }
                    break;
                }
                case Tool.Place:
                {
                    // Fences: one a click, or with Shift held a whole rectangle dragged out (a pen to be).
                    bool shift = Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
                    if (PlaceKind == PartKind.Fence && (_fenceFrom.HasValue || shift))
                    {
                        FenceRectangle(m, feet, overUi);
                        break;
                    }
                    // Inside a house still on paper or going up: the furniture waits in its plan.
                    // (The upper floor of a two-storey house on paper is not in the world: the ray is
                    // tried against where its floor will be; PageDown cuts the view to the floor below.)
                    int3 spot = feet;
                    if (PartCatalog.CoinCost(PlaceKind) == 0 && FloorPlanUnder(ray, out int3 upper)) spot = upper;
                    // (Uma peça de parede espera a parede de pé.)
                    Entity planned = PartCatalog.CoinCost(PlaceKind) == 0 && !PartCatalog.OnWall(PlaceKind) ? RoomPlanAt(spot) : Entity.Null;
                    if (planned != Entity.Null)
                    {
                        PlaceError rule = MechanicsApi.Rule(Em, PlaceKind, spot, Orientation);
                        bool fits = rule == PlaceError.None && SiteFixture.Fits(Em, planned, PlaceKind, spot, Orientation);
                        ObjectArtRenderSystem.DrawPreview(PlaceKind, spot, Orientation, fits, StyleInHand);
                        if (!fits) ShowPlacementBounds(spot, false);
                        if (m.leftButton.wasPressedThisFrame && !overUi)
                        {
                            History.Begin(Em);
                            if (!Em.HasBuffer<SiteFixture>(planned)) Em.AddBuffer<SiteFixture>(planned);
                            DynamicBuffer<SiteFixture> fixtures = Em.GetBuffer<SiteFixture>(planned);
                            // A click on one already in the plan takes it out again.
                            int there = -1;
                            for (int i = 0; i < fixtures.Length; i++) if (fixtures[i].Anchor.Equals(spot)) there = i;
                            if (there >= 0)
                            {
                                PartKind was = fixtures[there].Kind;
                                fixtures.RemoveAt(there);
                                History.End(Em);
                                Message = $"Saiu do projeto: {PartCatalog.Name(was)}.";
                                Sounds.Ui("click", 0.4f);
                                break;
                            }
                            if (!fits)
                            {
                                History.End(Em);
                                Message = rule != PlaceError.None ? $"{Capital(PartCatalog.Name(PlaceKind))}: {PlaceCatalog.Why(rule, PlaceKind)}."
                                    : Em.GetComponentData<BuildingSpec>(planned).Room.WallHeight < PartCatalog.Headroom(PlaceKind) ? $"{Capital(PartCatalog.Name(PlaceKind))}: {PlaceCatalog.Why(PlaceError.LowCeiling, PlaceKind)}."
                                    : "Espaço ocupado. Clique na base de um móvel planejado para removê-lo.";
                                Sounds.Ui("error", 0.3f);
                                break;
                            }
                            fixtures.Add(new SiteFixture { Kind = PlaceKind, Anchor = spot, Orientation = Orientation, Style = StyleInHand });
                            History.End(Em);
                            Message = $"{Capital(PartCatalog.Name(PlaceKind))} no projeto. Os aldeões fazem e colocam quando a casa ficar pronta.";
                            Sounds.Ui("place", 0.45f);
                        }
                        break;
                    }
                    TurnToWall(PlaceKind);
                    PlaceError can = MechanicsApi.CanPlace(Em, PlaceKind, feet, Orientation);
                    ObjectArtRenderSystem.DrawPreview(PlaceKind, feet, Orientation, can == PlaceError.None, StyleInHand);
                    if (can != PlaceError.None) ShowPlacementBounds(feet, false);
                    // A regra da peça (lava, céu aberto, uma só, o território do dragão), dita antes do clique.
                    string rules = PlaceCatalog.IsRule(can) ? PlaceCatalog.Why(can, PlaceKind) : can == PlaceError.None ? PlaceCatalog.Warning(Em, PlaceKind, feet) : null;
                    if (rules != null) Message = $"{Capital(PartCatalog.Name(PlaceKind))}: {rules}.";
                    else if (_ruleShown) Message = "";
                    _ruleShown = rules != null;
                    if (LavaCursor.Burns(Em, PlaceKind, feet, Orientation, StyleInHand)) { LavaCursor.Mark(feet); Message = $"{Capital(PartCatalog.Name(PlaceKind))}: {LavaCursor.WillBurn}"; } // H4-6
                    if (m.leftButton.wasPressedThisFrame && !overUi)
                    {
                        bool placed;
                        if (PartCatalog.CoinCost(PlaceKind) > 0)
                        {
                            placed = Spending.PlaceBought(Em, PlaceKind, feet, Orientation, out _, out string why);
                            Message = placed ? $"Encomenda feita por {PartCatalog.CoinCost(PlaceKind)} moedas: {PartCatalog.Name(PlaceKind)}. Os aldeões trazem a pedra e montam."
                                             : "Não deu: " + why + ".";
                        }
                        else
                        {
                            PlaceError error = MechanicsApi.TryPlace(Em, PlaceKind, feet, Orientation, out _, built: false, style: StyleInHand);
                            placed = error == PlaceError.None;
                            Message = placed ? $"No projeto: {PartCatalog.Name(PlaceKind)}. Os aldeões trazem o material."
                                : $"Não dá aqui: {PlaceCatalog.Why(error, PlaceKind)}.";
                            _ruleShown = false;
                        }
                        Sounds.Ui(placed ? "place" : "error", 0.45f);
                    }
                    break;
                }
                case Tool.Ladder:
                {
                    // From the floor in front of the wall up to the wall's top, however far either is.
                    VoxelReader reader = VoxelReader.Create(Em);
                    int3 bottom = feet;
                    if (_hover.Normal.y != 0)
                    {
                        // Clicked on top, at the brink: the ladder goes down the drop beside it.
                        bool brink = false;
                        foreach (int3 side in new[] { new int3(1, 0, 0), new int3(-1, 0, 0), new int3(0, 0, 1), new int3(0, 0, -1) })
                        {
                            int3 beside = _hover.Voxel + side;
                            if (reader.IsSolid(beside) || reader.IsSolid(beside - new int3(0, 1, 0)) || reader.IsSolid(beside - new int3(0, 2, 0))) continue;
                            bottom = beside;
                            brink = true;
                            break;
                        }
                        if (!brink) return;
                    }
                    while (!reader.IsSolid(bottom - new int3(0, 1, 0)) && reader.IsLoaded(bottom - new int3(0, 1, 0))) bottom.y--;
                    int3 top = _hover.Voxel;
                    while (reader.IsSolid(top + new int3(0, 1, 0)) && reader.IsLoaded(top + new int3(0, 1, 0))) top.y++;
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

        /// <summary>The banner's spot chosen with a click (planted by "Fincar o estandarte").</summary>
        public int3? BannerChosen { get; private set; }
        /// <summary>The spot under the cursor while the banner is in hand, and why not there (null: it can go).</summary>
        public int3? BannerHover { get; private set; }
        public string BannerWhy { get; private set; }

        /// <summary>
        /// The start of the game (Berço A, 19/12): the player holds the banner. A ghost of it stands
        /// on the voxel under the mouse (on a green base where it can go, a red one where not); a
        /// click on firm ground in the village's lands chooses the spot (a mel base), and the
        /// window's "Fincar o estandarte" plants it there.
        /// </summary>
        void HoldBanner(Mouse m)
        {
            Current = Tool.Banner;
            if (BannerChosen.HasValue)
            {
                int3 chosen = BannerChosen.Value;
                Cubes.Draw(Matrix4x4.TRS((float3)chosen + new float3(0.5f, 0.04f, 0.5f), Quaternion.identity, new Vector3(1.1f, 0.08f, 1.1f)), Cozy.Mel, false);
                ColonyRenderSystem.DrawBanner(chosen, Time.time, ghost: true);
            }
            Ray ray = _camera.ScreenPointToRay(m.position.ReadValue());
            _hasHover = VoxelRaycast.Cast(Em, ray.origin, ray.direction, 400f, out _hover);
            if (!_hasHover || GameUI.PointerOverUI)
            {
                Message = "";
                BannerHover = null;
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
            BannerHover = feet;
            BannerWhy = ok ? null : why;
            Message = ok ? "Clique para escolher este lugar." : "Aqui não: " + why;
            if (!BannerChosen.HasValue || !BannerChosen.Value.Equals(feet))
            {
                Color c = ok ? Cozy.Sage : Cozy.Terracotta;
                Cubes.Draw(Matrix4x4.TRS((float3)feet + new float3(0.5f, 0.04f, 0.5f), Quaternion.identity, new Vector3(1.1f, 0.08f, 1.1f)), c, false);
                ColonyRenderSystem.DrawBanner(feet, Time.time, ghost: true);
            }
            if (m.leftButton.wasPressedThisFrame)
            {
                if (ok) BannerChosen = feet;
                Sounds.Ui(ok ? "select" : "error", 0.45f);
            }
        }

        /// <summary>Choose the banner's spot without the mouse (tests, captures).</summary>
        public void ChooseBannerSpot(int3? spot) => BannerChosen = spot;

        /// <summary>Plant the banner on the chosen spot ("Fincar o estandarte").</summary>
        public bool PlantChosenBanner()
        {
            if (!BannerChosen.HasValue || GameBootstrap.Instance == null) return false;
            bool planted = GameBootstrap.Instance.Plant(BannerChosen.Value);
            Sounds.Ui(planted ? "confirm" : "error", 0.45f);
            if (planted) BannerChosen = null;
            return planted;
        }

        // ------------------------------------------------------------------ the outpost's marker (H2-1)

        Entity _markerMoving;
        int3 _markerCell = new int3(int.MinValue);
        float _markerSince;
        bool _markerOk;
        /// <summary>The spot under the cursor while the marker is in hand, what is wrong there, and
        /// whether the cart's road was already looked for (the window's tag reads them).</summary>
        public int3? MarkerAt { get; private set; }
        public string MarkerWhy { get; private set; }
        public bool MarkerRouteKnown { get; private set; }
        /// <summary>The cart's road is looked for once the cursor rests on a spot this long (it is slow).</summary>
        const float MarkerRouteDelay = 0.3f;

        /// <summary>The marker in hand: for a new post (moving Null) or to move one whose spot was taken.</summary>
        public void BeginMarker(Entity moving)
        {
            SetTool(Tool.OutpostMarker);
            _markerMoving = moving;
            _markerCell = new int3(int.MinValue);
            MarkerAt = null;
        }

        void HoldMarker(Mouse m, bool overUi)
        {
            if (!_hasHover || overUi) { MarkerAt = null; Message = ""; return; }
            int3 feet = _hover.Voxel + _hover.Normal;
            if (!feet.Equals(_markerCell))
            {
                _markerCell = feet;
                _markerSince = Time.unscaledTime;
                MarkerRouteKnown = false;
                if (_hover.Normal.y != 1) { _markerOk = false; MarkerWhy = "aponte para o chão"; }
                else
                {
                    _markerOk = Outposts.CanPlace(Em, feet, out string why, route: false, moving: _markerMoving);
                    MarkerWhy = why;
                }
                if (_markerOk && _markerMoving != Entity.Null)
                {
                    Outpost p = Em.GetComponentData<Outpost>(_markerMoving);
                    if (math.distance((float2)feet.xz, p.Site.xz) > OutpostRules.MoveMarkerReach) { _markerOk = false; MarkerWhy = $"a até {OutpostRules.MoveMarkerReach:0} blocos do marco"; }
                }
            }
            if (_markerOk && !MarkerRouteKnown && _markerMoving == Entity.Null && Time.unscaledTime - _markerSince >= MarkerRouteDelay)
            {
                _markerOk = Outposts.CanPlace(Em, feet, out string why);
                MarkerWhy = why;
                MarkerRouteKnown = true;
            }
            MarkerAt = feet;
            bool ready = _markerOk && (MarkerRouteKnown || _markerMoving != Entity.Null);
            Color c = _markerOk ? Cozy.Sage : Cozy.Terracotta;
            Cubes.Draw(Matrix4x4.TRS((float3)feet + new float3(0.5f, 0.04f, 0.5f), Quaternion.identity, new Vector3(1.1f, 0.08f, 1.1f)), c, false);
            OutpostRenderSystem.DrawMarker(feet, ghost: true);
            Message = _markerOk ? "Clique para cravar o marco." : "Aqui não: " + MarkerWhy;
            if (!m.leftButton.wasPressedThisFrame) return;
            if (!ready) { Sounds.Ui("error", 0.45f); return; }
            Sounds.Ui("place", 0.45f);
            MarkerAt = null;
            if (_markerMoving != Entity.Null)
            {
                if (!Outposts.MoveMarker(Em, _markerMoving, feet, out string why)) { Message = why; return; }
                Message = "O marco vai ficar aqui.";
                _markerMoving = Entity.Null;
                SetTool(Tool.Select);
                return;
            }
            SetTool(Tool.Select);
            GameUI.Instance?.FoundAt(feet);
        }

        // ------------------------------------------------------------------ a zona Lote (H3-1)

        /// <summary>A planta do lote na mão: o cursor mostra onde ela fica e por que não pode.</summary>
        public void BeginLot(Blueprint blueprint)
        {
            ChosenBlueprint = blueprint;
            SetTool(Tool.CityLot);
        }

        void HoldLot(Mouse m, bool overUi)
        {
            // Os lotes que já existem, em mel.
            using (var q = Em.CreateEntityQuery(typeof(CityLot)))
            using (var lots = q.ToComponentDataArray<CityLot>(Allocator.Temp))
                foreach (CityLot lot in lots)
                    ZoneMarks.Box(new int3(lot.Min.x, lot.At.y, lot.Min.z), new int3(lot.Max.x, lot.At.y, lot.Max.z), Cozy.Mel, false);
            if (!_hasHover || overUi || _hover.Normal.y != 1 || ChosenBlueprint == null) return;
            int3 feet = _hover.Voxel + _hover.Normal;
            int quarters = Orientation / 2;
            bool ok = Cities.CanPlaceLot(Em, feet, ChosenBlueprint, quarters, out string why);
            Color colour = ok ? Cozy.Sage : Cozy.Terracotta;
            foreach (RoomSpec r in Blueprints.Place(ChosenBlueprint, feet, quarters))
                ZoneMarks.Box(r.Corner, r.Corner + new int3(r.Size.x - 1, 0, r.Size.y - 1), colour);
            Message = ok ? $"Lote para “{ChosenBlueprint.name}”." : "Aqui não: " + why;
            if (!m.leftButton.wasPressedThisFrame) return;
            if (!ok || Cities.AddLot(Em, feet, ChosenBlueprint, quarters, out why) == Entity.Null) { Message = "Aqui não: " + why; Sounds.Ui("error", 0.45f); return; }
            Sounds.Ui("place", 0.45f);
            Message = $"Lote marcado para “{ChosenBlueprint.name}”.";
        }

        /// <summary>The villager under the mouse (within 42 pixels of its middle), recomputed every
        /// frame: its name shows even when the others are hidden.</summary>
        public static Entity HoverVillager { get; private set; }


        /// <summary>The villager nearest a screen point, within 42 pixels; Null for none.</summary>
        Entity VillagerAt(Vector2 screen)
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
            return best;
        }

        void Pick(Vector2 screen)
        {
            Entity best = VillagerAt(screen);
            // EXTRA-13: o alvo de uma magia; um clique no dragão abre a ficha dele.
            if (GameUI.Instance != null && GameUI.Instance.TrySpellTarget(Em, _camera.ScreenPointToRay(screen), _hasHover, _hover.Voxel + _hover.Normal)) return;
            if (GameUI.Instance != null && best == Entity.Null && GameUI.CartUnder(Em, _camera.ScreenPointToRay(screen)) is Entity cart && cart != Entity.Null) { GameUI.Instance.AbrirCarroca(cart); return; } // EXTRA-8
            if (GameUI.Instance != null && best == Entity.Null && GameUI.IsDragonUnder(Em, _camera.ScreenPointToRay(screen))) { GameUI.Instance.OpenDragon(); return; }
            if (best == Entity.Null && GameUI.Instance != null)
            {
                if (_hasHover && VoxelReader.Create(Em).Block(_hover.Voxel) == BlockIds.Ladder)
                {
                    GameUI.Instance.OpenLadder(_hover.Voxel);
                    return;
                }
                // A building site or blueprint (its ghost): the building's window.
                // (Furniture inside it first: a bed, a chest, a door have windows of their own.)
                SiteBoundsUnder(_camera.ScreenPointToRay(screen), out _, out _, out Entity site);
                if (site != Entity.Null && PartUnder(_camera.ScreenPointToRay(screen), _ => true) == Entity.Null)
                {
                    if (Em.GetComponentData<ConstructionSite>(site).Status == SiteStatus.Complete) GameUI.Instance.OpenHouse(site);
                    else GameUI.Instance.OpenSite(site, _hitPlanCell);
                    return;
                }
                // The orc camp (its ground round the totem): its sheet beside it (H1-1, Acampamento A).
                if (_hasHover && GameUI.IsCampAt(Em, _hover.Voxel, out int campId))
                {
                    GameUI.Instance.OpenCamp(campId);
                    return;
                }
                // The banner: the village's window (its name, moving it). The fire: its own sheet (EXTRA-10).
                if (VillageSpotUnder(_camera.ScreenPointToRay(screen), out _, out _, out bool fire))
                {
                    if (fire) GameUI.Instance.OpenFire();
                    else GameUI.Instance.OpenVillage();
                    return;
                }
                // Something lying on the ground: its window (putting it away).
                if (HoverItem != Entity.Null && Em.Exists(HoverItem) && Em.HasComponent<Hearth.Village.GroundItem>(HoverItem))
                {
                    GameUI.Instance.OpenGroundItem(HoverItem);
                    return;
                }
                // A tree: its window (what it is, what it gives, felling it).
                if (Highlight.Tree.HasValue && _treeSite.Base.Equals(Highlight.Tree.Value))
                {
                    GameUI.Instance.OpenTree(TreeEntitySystem.Of(Em, _treeSite));
                    return;
                }
                // A berry bush or mushrooms: picking them.
                if (Highlight.Bush.HasValue)
                {
                    GameUI.Instance.OpenBush(Highlight.Bush.Value);
                    return;
                }
                // A pile of loose stones or a seen ore vein: digging it out.
                if (_group.Count > 0 && BlockGroupUnder())
                {
                    GameUI.Instance.OpenBlocks(new System.Collections.Generic.List<int3>(_group), _groupBlock);
                    return;
                }
                // An animal (in a pen, or a pet): its window.
                Entity animal = AnimalUnder(_camera.ScreenPointToRay(screen));
                if (animal != Entity.Null)
                {
                    GameUI.Instance.OpenAnimal(animal);
                    return;
                }
                if (Wildlife.Hover(_camera.ScreenPointToRay(screen), _hasHover ? _hover.Distance : 200f, out Entity wild))
                {
                    GameUI.Instance.OpenWildAnimal(wild);
                    return;
                }
                Entity part = PartUnder(_camera.ScreenPointToRay(screen), kind => kind != PartKind.Door && kind != PartKind.Window);
                if (part != Entity.Null)
                {
                    var kind = Em.GetComponentData<MechanicalPart>(part).Kind;
                    var ui = GameUI.Instance;
                    if (!MechanicsSystem.IsBuilt(Em, part)) ui.OpenInstallation(part);
                    else if (kind == PartKind.VillageHearth) ui.OpenFire();
                    else if (Recipes.IsStation(kind)) ui.OpenWorkshop(part);
                    else if (kind is PartKind.Chest or PartKind.Crate or PartKind.Strongbox) ui.OpenStorage(part);
                    else if (kind == PartKind.Bed) ui.OpenBed(part);
                    else if (SiegeEngines.Is(kind)) ui.OpenEngine(part);
                    else if (kind == PartKind.MarketStall) ui.OpenStall(part);
                    else if (PartCatalog.Configurable(kind)) ui.OpenGearbox(part);
                    else ui.OpenInstallation(part);
                    return;
                }
                Entity zone = ZoneUnder();
                if (zone != Entity.Null)
                {
                    if (Em.HasComponent<Stockpile>(zone)) GameUI.Instance.OpenStorage(zone);
                    else if (Em.HasComponent<Field>(zone)) GameUI.Instance.OpenField(zone);
                    else GameUI.Instance.OpenPen(zone, _hover.Voxel + new int3(0, 1, 0));
                    return;
                }
                // Ground a fence closes in (to make it a pasture or a coop).
                if (_hasHover && _hover.Normal.y == 1)
                {
                    int3 ground = _hover.Voxel + new int3(0, 1, 0);
                    if (Enclosures.Find(Em, ground, out _, out _) == Enclosures.Result.Closed) { GameUI.Instance.OpenPen(Entity.Null, ground); return; }
                }
            }
            if (best != Entity.Null && best != ColonyRenderSystem.Selected) Sounds.Ui("select", 0.4f);
            ColonyRenderSystem.Selected = best;
        }

        Entity _chainFrom;

        /// <summary>The chain tool: the first sprocket clicked, then the second one, and the chain goes on.</summary>
        void LayChain(Ray ray)
        {
            Entity sprocket = PartUnder(ray, kind => kind == PartKind.ChainSprocket);
            if (sprocket == Entity.Null)
            {
                Message = "Clique numa roda dentada.";
                return;
            }
            if (_chainFrom == Entity.Null || !Em.Exists(_chainFrom) || _chainFrom == sprocket)
            {
                _chainFrom = sprocket;
                Message = "Agora clique na outra roda dentada.";
                Sounds.Ui("select", 0.4f);
                return;
            }
            ChainError error = Chains.Link(Em, _chainFrom, sprocket);
            _chainFrom = Entity.Null;
            Message = error == ChainError.None ? "Corrente colocada: os dois eixos giram juntos." : "Não dá: " + Chains.Describe(error) + ".";
            Sounds.Ui(error == ChainError.None ? "confirm" : "error", 0.45f);
            if (error == ChainError.None) SetTool(Tool.Select);
        }

        static readonly Color OutlineColor = new Color(1f, 1f, 1f, 1f);

        /// <summary>What the mouse is over, outlined in white round its model (Highlight): the
        /// renderers outline these. One at a time: a villager, then an animal or pet, a placed
        /// object, a tree, a thing lying on the ground.</summary>
        public static Entity HoverAnimal { get; private set; }
        public static Entity HoverPart { get; private set; }
        public static Entity HoverItem { get; private set; }

        int3 _treeVoxel = new int3(int.MinValue);
        int3? _treeBase;
        TreeSite _treeSite;

        void ClearHover()
        {
            HoverAnimal = HoverPart = HoverItem = Entity.Null;
            Highlight.Tree = null;
            Highlight.Bush = null;
            ZoneMarks.Hovered = Entity.Null;
            Wildlife.ClearHover();
        }

        /// <summary>The tree whose log, leaves or fruit the mouse is on (its trunk corner), looked up again
        /// only when the voxel under the mouse changes.</summary>
        int3? TreeUnder()
        {
            if (!_hasHover) return null;
            VoxelReader reader = VoxelReader.Create(Em);
            ushort block = reader.Block(_hover.Voxel);
            if (block == BlockIds.AncientWood || block == BlockIds.AncientLeaves)
            {
                // H4-5: uma árvore ancestral: a ordem fica no pé do tronco (derrubar custa Favor; o diário avisa).
                TerrainContext actx = VoxelWorldBootstrap.TerrainContextOf(Em);
                int ground = TerrainGenerator.Column(_hover.Voxel.x, _hover.Voxel.z, actx).Surface;
                int tree = AncientGrove.TreeAt(actx.Map, _hover.Voxel, ground);
                if (tree < 0) return null;
                int3 foot = AncientGrove.Foot(actx.Map.AncientTrees[tree]);
                return reader.Block(foot) == BlockIds.AncientWood ? foot : (int3?)null;
            }
            if (block != BlockIds.Log && block != BlockIds.OakLeaves && block != BlockIds.PineLeaves && block != BlockIds.Fruit) return null;
            if (!_hover.Voxel.Equals(_treeVoxel))
            {
                _treeVoxel = _hover.Voxel;
                // (Trees whose region was not scanned yet have no entity: those the generator knows.)
                bool found = TreeEntitySystem.TryContaining(Em, _hover.Voxel, block, out _treeSite)
                             || (TreeLookupJob.Find(VoxelWorldBootstrap.TerrainContextOf(Em), _hover.Voxel, true, out _treeSite, block)
                                 && reader.Block(_treeSite.Base) == BlockIds.Log);
                _treeBase = found ? _treeSite.Base : (int3?)null;
            }
            return _treeBase;
        }

        /// <summary>The berry bush or mushroom clump under the mouse (they are not solid: the ray
        /// may stop on the ground under them).</summary>
        int3? BushUnder()
        {
            if (!_hasHover) return null;
            VoxelReader reader = VoxelReader.Create(Em);
            foreach (int3 v in new[] { _hover.Voxel, _hover.Voxel + new int3(0, 1, 0) })
            {
                ushort b = reader.Block(v);
                if (b == BlockIds.BerryBush || b == BlockIds.Mushroom || b == BlockIds.Snowflower) return v;
            }
            return null;
        }

        /// <summary>The loose rock or the seen ore vein under the mouse: its blocks, joined (a pile
        /// of loose stones, a vein), found again only when the voxel under the mouse changes.</summary>
        readonly System.Collections.Generic.List<int3> _group = new System.Collections.Generic.List<int3>();
        int3 _groupVoxel = new int3(int.MinValue);
        ushort _groupBlock;

        bool BlockGroupUnder()
        {
            if (!_hasHover) { _group.Clear(); return false; }
            if (_hover.Voxel.Equals(_groupVoxel)) return _group.Count > 0;
            _groupVoxel = _hover.Voxel;
            _group.Clear();
            EntityManager em = Em;
            VoxelReader reader = VoxelReader.Create(em);
            ushort block = reader.Block(_hover.Voxel);
            bool ore = BlockIds.IsOre(block);
            if (block != BlockIds.LooseStone && !ore) return false;
            if (ore)
            {
                // Ore shows only where someone has been (Exploration): none to click before.
                using var wq = em.CreateEntityQuery(typeof(VoxelWorldState));
                if (wq.IsEmpty) return false;
                var explored = wq.GetSingleton<VoxelWorldState>().Explored;
                if (!explored.IsCreated || !explored.Contains(Exploration.RegionOf(_hover.Voxel))) return false;
            }
            _groupBlock = block;
            var queue = new System.Collections.Generic.Queue<int3>();
            var seen = new System.Collections.Generic.HashSet<int3> { _hover.Voxel };
            queue.Enqueue(_hover.Voxel);
            while (queue.Count > 0 && _group.Count < 64)
            {
                int3 v = queue.Dequeue();
                _group.Add(v);
                for (int dy = -1; dy <= 1; dy++)
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int3 n = v + new int3(dx, dy, dz);
                    if (seen.Contains(n) || reader.Block(n) != block) continue;
                    seen.Add(n);
                    queue.Enqueue(n);
                }
            }
            return true;
        }

        /// <summary>With a harvesting tool: only what it works on is outlined (trees for felling,
        /// bushes for picking), so a click takes exactly that one.</summary>
        void OutlineHarvest()
        {
            ClearHover();
            if (Current == Tool.Chop) Highlight.Tree = TreeUnder();
            else Highlight.Bush = BushUnder();
        }

        /// <summary>Whatever is under the mouse: the outline goes round its model (a zone,
        /// which has none, is marked stronger).</summary>
        void OutlineSelectable(Ray ray)
        {
            ClearHover();
            if (HoverVillager != Entity.Null && Em.Exists(HoverVillager)) return;
            HoverAnimal = AnimalUnder(ray);
            if (HoverAnimal != Entity.Null) return;
            if (Wildlife.Hover(ray, _hasHover ? _hover.Distance : 200f, out _)) return;
            HoverPart = PartUnder(ray, _ => true);
            if (HoverPart != Entity.Null) return;
            if (_hasHover)
            {
                Highlight.Tree = TreeUnder();
                if (Highlight.Tree.HasValue) return;
                Highlight.Bush = BushUnder();
                if (Highlight.Bush.HasValue) return;
                if (BlockGroupUnder())
                {
                    foreach (int3 v in _group)
                        Highlight.Add(Cubes.Mesh, Matrix4x4.TRS(new Vector3(v.x + 0.5f, v.y + 0.5f, v.z + 0.5f), Quaternion.identity, Vector3.one));
                    return;
                }
                HoverItem = ItemAt(_hover.Voxel + new int3(0, 1, 0));
                if (HoverItem != Entity.Null) return;
            }
            // The banner or the campfire: a white box round it.
            if (VillageSpotUnder(ray, out Vector3 spotMin, out Vector3 spotMax, out _))
            {
                WireBox(spotMin, spotMax);
                return;
            }
            // A building site or blueprint: a white box round it.
            if (SiteBoundsUnder(ray, out Vector3 siteMin, out Vector3 siteMax, out _))
            {
                WireBox(siteMin, siteMax);
                return;
            }
            ZoneMarks.Hovered = ZoneUnder();
        }

        /// <summary>The twelve edges of a box, as thin white bars (no shadow).</summary>
        static void WireBox(Vector3 min, Vector3 max, float thickness = 0.08f)
        {
            Vector3 size = max - min, mid = (min + max) * 0.5f;
            for (int a = -1; a <= 1; a += 2)
            for (int b = -1; b <= 1; b += 2)
            {
                // Edges along x, y and z, at the four corners of the other two axes.
                Bar(new Vector3(mid.x, mid.y + a * size.y * 0.5f, mid.z + b * size.z * 0.5f), new Vector3(size.x + thickness, thickness, thickness));
                Bar(new Vector3(mid.x + a * size.x * 0.5f, mid.y, mid.z + b * size.z * 0.5f), new Vector3(thickness, size.y + thickness, thickness));
                Bar(new Vector3(mid.x + a * size.x * 0.5f, mid.y + b * size.y * 0.5f, mid.z), new Vector3(thickness, thickness, size.z + thickness));
            }
        }

        static void Bar(Vector3 centre, Vector3 size) => Cubes.DrawFlat(Matrix4x4.TRS(centre, Quaternion.identity, size), OutlineColor);

        /// <summary>A pen animal close to the ray (before the ground it hits). EXTRA-3: o mascote é bicho da fauna (Wildlife.Hover).</summary>
        Entity AnimalUnder(Ray ray)
        {
            EntityManager em = Em;
            float reach = _hasHover ? _hover.Distance + 0.5f : 200f, best = 0.55f;
            Entity found = Entity.Null;
            void Try(Entity e, float3 at, float lift)
            {
                Vector3 p = (Vector3)(at + new float3(0, lift, 0)) - ray.origin;
                float t = Vector3.Dot(p, ray.direction);
                if (t < 0f || t > reach) return;
                float d = Vector3.Cross(ray.direction, p).magnitude;
                if (d < best) { best = d; found = e; }
            }
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Animal)))
            using (var all = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity a in all) Try(a, em.GetComponentData<Hearth.Village.Animal>(a).Position, 0.35f);
            return found;
        }

        /// <summary>A thing lying on the ground in this cell.</summary>
        Entity ItemAt(int3 cell)
        {
            EntityManager em = Em;
            using var q = em.CreateEntityQuery(typeof(GroundItem));
            using var all = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in all)
                if (em.GetComponentData<GroundItem>(e).Cell.Equals(cell)) return e;
            return Entity.Null;
        }

        /// <summary>The first configurable part along a ray, before the ground it hits.</summary>
        Entity PartUnder(Ray ray) => PartUnder(ray, PartCatalog.Configurable);

        /// <summary>The stockpile, field or pen on the ground under the mouse, or Null.</summary>
        Entity ZoneUnder()
        {
            if (!_hasHover) return Entity.Null;
            int3 feet = _hover.Voxel + new int3(0, 1, 0);
            Entity zone = Zones.StockpileAt(Em, feet);
            if (zone == Entity.Null) zone = Zones.FieldAt(Em, feet);
            return zone != Entity.Null ? zone : Enclosures.PenAt(Em, feet);
        }

        static bool MakesZone(Tool tool) => tool == Tool.Stockpile || tool == Tool.Field || tool == Tool.Pasture || tool == Tool.Coop || tool == Tool.HuntingArea;

        /// <summary>The part of a dragged rectangle (ground voxels) that becomes the zone; for a pen,
        /// which takes all of it or nothing, what stands in its way in red.</summary>
        void ShowPlacementBounds(int3 anchor, bool valid)
        {
            using var cells = new NativeList<int3>(32, Allocator.Temp);
            PartCatalog.Footprint(PlaceKind, anchor, Orientation, cells);
            int3 low = anchor, high = anchor;
            foreach (int3 cell in cells)
            {
                low = math.min(low, cell);
                high = math.max(high, cell);
            }
            ZoneMarks.Box(low, high, valid ? Cozy.Sage : Cozy.Terracotta, strong: false);
        }

        void PreviewZone(int3 a, int3 b)
        {
            int3 min = math.min(a, b) + new int3(0, 1, 0);
            int2 size = math.abs(a.xz - b.xz) + 1;
            if (Current == Tool.HuntingArea)
            {
                DrawRect(a, b);
                return;
            }
            bool pen = Current == Tool.Pasture || Current == Tool.Coop;
            // Um clique dentro de uma cerca fechada pega o cercado inteiro.
            if (pen && a.Equals(b) && FencedUnderCursor(a, out int3 fencedMin, out int2 fenced)) { min = fencedMin; size = fenced; }
            ZoneMarks.Preview(min, size, Zones.Free(Em, min, size, overObjects: pen), ToolColour(), showRest: pen);
        }

        /// <summary>The first part of a kind along a ray, before the ground it hits.</summary>
        Entity PartUnder(Ray ray, System.Func<PartKind, bool> wanted)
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
                    && wanted(em.GetComponentData<MechanicalPart>(e).Kind))
                    return e;
            }
            return Entity.Null;
        }

        /// <summary>Largest area a dragging tool makes; null when it has no limit.</summary>
        public static int2? MaxSize(Tool tool) => tool switch
        {
            Tool.Stockpile => new int2(12, 12),
            Tool.Field => new int2(14, 14),
            Tool.Pasture or Tool.Coop => new int2(Pens.LongestSide, Pens.LongestSide),
            Tool.Road => new int2(40, 40),
            Tool.HerbArea or Tool.HuntingArea => new int2(48, 48),
            Tool.Floor => new int2(RoomSpec.MaxDrag, RoomSpec.MaxDrag),
            Tool.House => new int2(RoomSpec.MaxDrag, RoomSpec.MaxDrag),
            Tool.Roof => new int2(RoomSpec.MaxDrag + 2, RoomSpec.MaxDrag + 2),
            _ => null,
        };

        /// <summary>A dragging tool's rectangle while the mouse is held (for the size label).</summary>
        public bool Dragging => _dragging;
        public int2 DragSize => math.abs(_dragEnd.xz - _dragStart.xz) + 1;
        public int2? DragLimit => MaxSize(Current);
        /// <summary>The room's size while it is being dragged.</summary>
        public int2? HouseFootprint => Current == Tool.House && _dragging ? DraggedRoom().Size : (int2?)null;

        /// <summary>The room being dragged: the footprint from the drag, everything else from the
        /// menu's choices (walls, roof, open sides; the door on the first closed wall).</summary>
        RoomSpec DraggedRoom()
        {
            RoomSpec style = RoomSpec.Cottage(default);
            if (HouseWall != 0) style.Wall = HouseWall;
            style.WallHeight = HouseWallHeight;
            style.Roof = HouseRoofBlock;
            style.Floor = FloorMaterial;
            style.RoofStyle = HouseRoof;
            style.OpenSides = (byte)(HouseOpenSides & 15);
            style.DoorSide = -1;
            for (int side = 0; side < 4 && style.DoorSide < 0; side++)
                if (!style.IsOpen(side)) style.DoorSide = side;
            var up = new int3(0, 1, 0);
            return RoomSpec.FromDrag(_dragStart + up, _dragEnd + up, style);
        }

        void ZoneMade(Entity zone, string made, string why)
        {
            Message = zone != Entity.Null ? made : why;
            if (zone == Entity.Null) Sounds.Ui("error", 0.45f);
        }

        void ApplyRect(int3 min, int3 max)
        {
            Sounds.Ui("confirm", 0.4f);
            EntityManager em = Em;
            int2 size = max.xz - min.xz + 1;
            switch (Current)
            {
                case Tool.Stockpile:
                {
                    Entity pile = Zones.CreateStockpile(em, min + new int3(0, 1, 0), size);
                    if (pile != Entity.Null && StockKind.HasValue)
                    {
                        Stockpile s = em.GetComponentData<Stockpile>(pile);
                        ItemKind only = StockKind.Value;
                        GameUI.SetAccepts(ref s, item => ItemKinds.Of(item) == only);
                        em.SetComponentData(pile, s);
                    }
                    ZoneMade(pile, "Estoque criado.", "Aqui não há chão livre nesta altura.");
                    break;
                }
                case Tool.Pasture:
                case Tool.Coop:
                {
                    AnimalKind kind = PenKindInHand;
                    int3 at = min + new int3(0, 1, 0);
                    if (math.all(size == 1) && FencedUnderCursor(min, out int3 fencedMin, out int2 fenced)) { at = fencedMin; size = fenced; }
                    int least = HerdRules.SmallestSide(kind);
                    ZoneMade(Zones.CreatePen(em, at, size, kind), AnimalSheets.Of(kind).PenName + " criado.",
                        math.any(size < least) ? $"Pequeno demais: pelo menos {least} × {least}." : "Precisa de chão plano e livre na área toda.");
                    break;
                }
                case Tool.Field:
                {
                    Entity old = Zones.FieldAt(em, _dragStart + new int3(0, 1, 0));
                    if (old != Entity.Null)
                    {
                        Zones.SetCrop(em, old, FieldCrop);
                        Message = FieldCrop == Crop.Fallow ? "O campo fica em pousio." : $"O campo agora planta {Crops.Name(FieldCrop)}.";
                        break;
                    }
                    ZoneMade(Zones.CreateField(em, min + new int3(0, 1, 0), size, FieldCrop), $"Campo de {Crops.Name(FieldCrop)} marcado.", "Aqui não há chão livre nesta altura.");
                    break;
                }
                case Tool.PriorityHaul:
                {
                    int marked = WorkPriority.CollectArea(em, min.xz, max.xz);
                    Message = marked == 0 ? "Nenhuma pilha nova na área." : $"Coleta prioritária · {marked} pilha(s)";
                    break;
                }
                case Tool.Chop:
                case Tool.Forage:
                {
                    bool trees = Current == Tool.Chop;
                    VoxelReader reader = VoxelReader.Create(em);
                    DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(Colony.Ensure(em));
                    TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                    int marked = 0;
                    // A click (no drag) on the outlined tree or bush takes exactly that one.
                    int3? single = min.Equals(max) ? (trees ? Highlight.Tree : Highlight.Bush) : null;
                    if (single.HasValue)
                    {
                        bool known = false;
                        for (int i = 0; i < orders.Length; i++) known |= orders[i].Voxel.Equals(single.Value);
                        if (!known) orders.Add(new HarvestOrder { Kind = trees ? HarvestKind.Tree : HarvestKind.Bush, Voxel = single.Value });
                        Message = known ? "Já estava marcada." : trees ? "Árvore marcada para corte." : "Marcado para colher.";
                        // H4-5: a árvore ancestral custa Favor; com o pacto da guarda, quebra o pacto.
                        if (!known && trees && reader.Block(single.Value) == BlockIds.AncientWood)
                        {
                            bool pact = AncientForests.Has(em) && AncientForests.Of(em).PactGuard;
                            Message = pact ? $"Árvore ancestral: {ForestRules.FellAncient} de Favor e quebra o pacto da guarda ({ForestRules.BreakGuardPact})."
                                : $"Árvore ancestral marcada: {ForestRules.FellAncient} de Favor.";
                            ColonyLog.Post(em, Message, MessageKind.Danger, single.Value);
                        }
                        break;
                    }
                    if (trees)
                    {
                        // Scan candidate trees by their coarse feature grid, then test their
                        // bounds against the drag box. This avoids testing every voxel and
                        // repeatedly reconstructing the same tree while selecting a forest.
                        int2 c0 = (int2)math.floor((float2)(min.xz - Flora.CrownRadius) / Flora.Grid);
                        int2 c1 = (int2)math.floor((float2)(max.xz + Flora.CrownRadius) / Flora.Grid);
                        var alreadyMarked = new System.Collections.Generic.HashSet<int3>();
                        for (int i = 0; i < orders.Length; i++)
                            if (orders[i].Kind == HarvestKind.Tree) alreadyMarked.Add(orders[i].Voxel);
                        // The selection covers the entire vertical column in X/Z.
                        int3 low = new int3(min.x, int.MinValue, min.z);
                        int3 high = new int3(max.x, int.MaxValue, max.z);
                        foreach (TreeSite tree in TreeScanJob.Scan(ctx, c0, c1))
                        {
                            if (!Flora.Touches(tree, low, high) || !reader.IsLoaded(tree.Base) || reader.Block(tree.Base) != BlockIds.Log) continue;
                            if (!alreadyMarked.Add(tree.Base)) continue;
                            orders.Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = tree.Base });
                            marked++;
                        }
                        Message = $"{marked} árvores marcadas para corte.";
                        break;
                    }
                    for (int z = min.z; z <= max.z; z++)
                    for (int x = min.x; x <= max.x; x++)
                    for (int y = min.y - 6; y <= min.y + 14; y++)
                    {
                        var v = new int3(x, y, z);
                        ushort b = reader.Block(v);
                        bool hit = b == BlockIds.BerryBush || b == BlockIds.Mushroom || b == BlockIds.Fruit || b == BlockIds.Snowflower;
                        if (!hit) continue;
                        HarvestKind kind = HarvestKind.Bush;
                        if (b == BlockIds.Fruit)
                        {
                            if (!Flora.TryTreeContaining(v, ctx, out TreeSite fruitTree, BlockIds.Fruit)) continue;
                            v = fruitTree.Base;
                            kind = HarvestKind.Fruit;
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
                    // A top-face drag keeps the familiar three-block depth. On a cliff face,
                    // preserve the vertical drag and remove exactly the selected wall rectangle.
                    int3 digMin = _mineFromTop ? new int3(min.x, min.y - 2, min.z) : min;
                    PlanCheck check = ConstructionApi.SubmitDig(em, digMin, max, out _);
                    Message = check.Ok ? "Escavação marcada." : "Nada para escavar aqui.";
                    break;
                }
                case Tool.HuntingArea:
                {
                    Entity colony = Colony.Ensure(em);
                    var area = new HuntingArea { Min = min, Max = max };
                    if (em.HasComponent<HuntingArea>(colony)) area.SpareFemales = em.GetComponentData<HuntingArea>(colony).SpareFemales; // redesenhar não muda a escolha
                    if (em.HasComponent<HuntingArea>(colony)) em.SetComponentData(colony, area);
                    else em.AddComponentData(colony, area);
                    Message = "Área de caça marcada.";
                    break;
                }
                case Tool.HerbArea:
                {
                    Entity colony = Colony.Ensure(em);
                    var area = new Hearth.Village.HerbArea { Min = min, Max = max };
                    if (em.HasComponent<Hearth.Village.HerbArea>(colony)) em.SetComponentData(colony, area);
                    else em.AddComponentData(colony, area);
                    Message = "Canteiro do herborista marcado: ele colhe ervas ali primeiro.";
                    Sounds.Ui("confirm", 0.4f);
                    break;
                }
                case Tool.Floor:
                {
                    PlanCheck check = AsPlan(() => ConstructionApi.SubmitFloor(em, min, max, FloorMaterial, out _));
                    Message = check.Ok ? "Piso marcado." : "Não dá para fazer piso aqui: " + check;
                    if (!check.Ok) Sounds.Ui("error", 0.45f);
                    break;
                }
                case Tool.Road:
                {
                    // Fora de qualquer assentamento a estrada é obra de uma frente de obra (H2-2).
                    TravelSystem travel = World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<TravelSystem>();
                    var cells = new System.Collections.Generic.List<PlannedVoxel>();
                    if (travel != null && travel.PlanRoad(min, max, cells, out _) && !RoadWorks.Owned(em, cells))
                    {
                        bool ok = RoadWorks.Mark(em, RoadWorkKind.Road, min, max, cells, travel.StandNear(min), out _, out string why);
                        Message = ok ? "Estrada marcada fora da vila: vai uma frente de obra." : "Não dá para abrir estrada aqui: " + why;
                        break;
                    }
                    PlanCheck check = ConstructionApi.SubmitRoad(em, min, max, out _);
                    Message = check.Ok ? "Estrada marcada." : "Não dá para abrir estrada aqui: " + check;
                    break;
                }
                case Tool.House:
                {
                    RoomSpec spec = DraggedRoom();
                    PlanCheck check;
                    if (HouseStoreys >= 2 && !BuildPlanner.FitsStairs(spec))
                    {
                        Message = $"Um sobrado precisa de pelo menos {spec.WallHeight + 3} de comprimento para a escada.";
                        Sounds.Ui("error", 0.45f);
                        break;
                    }
                    check = AsPlan(() => HouseStoreys >= 2 ? ConstructionApi.SubmitTwoStoreys(em, spec, out _, builders: 0)
                                                           : ConstructionApi.SubmitRoom(em, spec, out _, builders: 0));
                    Message = check.Ok ? $"Cômodo de {spec.Size.x}×{spec.Size.y} marcado."
                                       : "Não dá para construir aqui: " + check;
                    if (!check.Ok) Sounds.Ui("error", 0.45f);
                    break;
                }
                case Tool.Roof:
                {
                    RoofStyle style = HouseRoof == RoofStyle.None ? RoofStyle.Gable : HouseRoof;
                    int3 start = _dragStart, end = _dragEnd;
                    if (start.Equals(end) && ConstructionApi.RoofFootprint(em, start, out var low, out var high))
                    { start = low; end = high; }
                    RoomSpec roof = RoomSpec.RoofOver(start, end, start.y, style, HouseRoofBlock, HouseWall != 0 ? HouseWall : BlockIds.Planks);
                    PlanCheck check = AsPlan(() => ConstructionApi.SubmitRoof(em, roof, out _, builders: 0));
                    Message = check.Ok ? $"Telhado de {roof.Size.x}×{roof.Size.y} planejado." : "Esse telhado ficaria solto: arraste sobre o topo das paredes. (" + check + ")";
                    if (!check.Ok) Sounds.Ui("error", 0.45f);
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ the house preview

        /// <summary>The bill of the house under the cursor and its problems, for the size label.</summary>
        public string PreviewText { get; private set; }
        /// <summary>O cômodo não fica de pé assim (sem apoio, longe demais) ou queima na lava.</summary>
        public bool PreviewBad => !_previewCheck.Ok;
        readonly PlanCost _previewCost = new PlanCost();
        NativeList<int3> _previewProblems;
        RoomSpec _previewed = new RoomSpec { Corner = new int3(int.MinValue) };
        PlanCheck _previewCheck;
        int _previewedStoreys;
        int PreviewStoreys => Current == Tool.House ? HouseStoreys : 1;

        /// <summary>Re-plan only when the house moved or changed; its floating voxels are drawn in red.</summary>
        void UpdateHousePreview(in RoomSpec spec)
        {
            if (!_previewProblems.IsCreated) _previewProblems = new NativeList<int3>(64, Allocator.Persistent);
            if (!spec.Corner.Equals(_previewed.Corner) || !spec.Size.Equals(_previewed.Size) || spec.Wall != _previewed.Wall || spec.DoorSide != _previewed.DoorSide
                || spec.RoofStyle != _previewed.RoofStyle || spec.OpenSides != _previewed.OpenSides || spec.WallHeight != _previewed.WallHeight
                || spec.Roof != _previewed.Roof || spec.Floor != _previewed.Floor || PreviewStoreys != _previewedStoreys)
            {
                _previewed = spec;
                _previewedStoreys = PreviewStoreys;
                if (_previewedStoreys == 2 && !BuildPlanner.FitsStairs(spec))
                {
                    _previewProblems.Clear();
                    _previewCheck = new PlanCheck { Problem = PlanProblem.Empty };
                    PreviewText = $"Precisa de {spec.WallHeight + 3} de comprimento para a escada";
                    return;
                }
                _previewCheck = _previewedStoreys == 2 ? ConstructionApi.PreviewTwoStoreys(Em, spec, _previewCost, _previewProblems)
                    : ConstructionApi.PreviewRoom(Em, spec, _previewCost, _previewProblems);
                string reason = _previewCheck.Problem switch
                {
                    PlanProblem.Floating => "\nNão dá: " + _previewCheck,
                    PlanProblem.NotLoaded => "\nNão dá: longe demais",
                    _ => "",
                };
                PreviewText = _previewCost.Describe() + reason
                    + (LavaCursor.Burns(Em, spec.Wall, spec.Corner, spec.Corner + new int3(spec.Size.x, spec.WallHeight, spec.Size.y)) ? " · " + LavaCursor.WillBurn : ""); // H4-6
            }
            int shown = 0;
            foreach (int3 p in _previewProblems)
            {
                if (shown++ > 400) break;
                Cubes.Draw(Matrix4x4.TRS(new Vector3(p.x + 0.5f, p.y + 0.5f, p.z + 0.5f), Quaternion.identity, Vector3.one * 1.02f), new Color(0.85f, 0.3f, 0.25f, 0.45f), false);
            }
        }

        void OnDestroy()
        {
            if (_previewProblems.IsCreated) _previewProblems.Dispose();
        }

        /// <summary>Outline a rectangle of voxels (top faces at y + 1) with thin honey-coloured bars.</summary>
        /// <summary>The ground a tool is marking (its cells' tops), in the tool's colour (ZoneMarks).</summary>
        static void DrawRect(int3 a, int3 b) => ZoneMarks.Rect(math.min(a, b), math.max(a, b), ToolColour());

        /// <summary>Each tool marks in its own colour, as Stonehearth's: zones in their zone's,
        /// felling and picking in honey, digging in rust, roads in gravel, building in sky blue.</summary>
        /// <summary>Planning mode (Stonehearth's): rooms, roofs, walls, blocks and blueprints are
        /// drawn as a blueprint first, and built only when the player presses Construir.</summary>
        public static bool PlanMode = true;

        /// <summary>The first wall voxel of a house (built or still a plan) along the ray, before it
        /// meets solid ground.</summary>
        bool PlanWallUnder(Ray ray, out int3 wall, out RoomSpec house)
        {
            VoxelReader reader = VoxelReader.Create(Em);
            for (float t = 0f; t < 300f; t += 0.2f)
            {
                Vector3 p = ray.GetPoint(t);
                int3 c = new int3(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y), Mathf.FloorToInt(p.z));
                if (reader.IsLoaded(c) && reader.IsSolid(c)) break;
                if (ConstructionApi.TryBuildingAt(Em, c, out house)
                    && (c.x == house.Corner.x || c.x == house.Corner.x + house.Size.x - 1 || c.z == house.Corner.z || c.z == house.Corner.z + house.Size.y - 1))
                {
                    wall = c;
                    return true;
                }
            }
            wall = default;
            house = default;
            return false;
        }

        readonly System.Collections.Generic.Dictionary<Entity, (uint version, Bounds box)> _siteBounds = new System.Collections.Generic.Dictionary<Entity, (uint, Bounds)>();

        /// <summary>The box round the nearest site (not a dig) the ray passes through, closer than
        /// the ground it hits.</summary>
        int3 _hitPlanCell;
        bool SiteBoundsUnder(Ray ray, out Vector3 min, out Vector3 max, out Entity site)
        {
            min = max = default;
            site = Entity.Null;
            EntityManager em = Em;
            float reach = _hasHover ? _hover.Distance + 1f : 300f, best = float.MaxValue;
            using var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
            using var all = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in all)
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(e);
                bool house = em.HasComponent<BuildingSpec>(e);
                if (s.Mining || s.Refund || (s.Status == SiteStatus.Complete && !house)) continue;
                if (house && s.Status == SiteStatus.Complete && !em.HasBuffer<ManualWall>(e))
                {
                    // A finished house: its footprint up to the ridge.
                    RoomSpec r = em.GetComponentData<BuildingSpec>(e).Room;
                    int storeys = math.max(1, em.GetComponentData<BuildingSpec>(e).Storeys);
                    var lo3 = new Vector3(r.Corner.x, r.Corner.y + 1, r.Corner.z);
                    var hi3 = new Vector3(r.Corner.x + r.Size.x, r.Corner.y + 1 + r.WallHeight * storeys + math.min(r.Size.x, r.Size.y) / 2 + 1, r.Corner.z + r.Size.y);
                    var hb = new Bounds();
                    hb.SetMinMax(lo3, hi3);
                    if (!hb.IntersectRay(ray, out float hd) || hd > reach || hd >= best) continue;
                    best = hd;
                    site = e;
                    min = hb.min;
                    max = hb.max;
                    continue;
                }
                if (!_siteBounds.TryGetValue(e, out var entry) || entry.version != s.Version)
                {
                    var lo = new int3(int.MaxValue);
                    var hi = new int3(int.MinValue);
                    foreach (BuildTask t in em.GetBuffer<BuildTask>(e, true))
                    {
                        if (t.Block == BlockIds.Air) continue;
                        lo = math.min(lo, t.Voxel);
                        hi = math.max(hi, t.Voxel);
                    }
                    var box = new Bounds();
                    if (lo.x <= hi.x) box.SetMinMax(new Vector3(lo.x, lo.y, lo.z), new Vector3(hi.x + 1, hi.y + 1, hi.z + 1));
                    entry = (s.Version, box);
                    _siteBounds[e] = entry;
                }
                if (entry.box.size == Vector3.zero || !entry.box.IntersectRay(ray, out float d) || d > reach || d >= best) continue;
                foreach (var task in em.GetBuffer<BuildTask>(e, true))
                {
                    if (task.Block == BlockIds.Air || task.Voxel.y > ViewSlice.Level || BuildingView.Hides(task.Voxel)) continue;
                    var cell = new Bounds((float3)task.Voxel + .5f, Vector3.one);
                    if (!cell.IntersectRay(ray, out float distance) || distance > reach || distance >= best) continue;
                    best = distance;
                    _hitPlanCell = task.Voxel;
                    site = e;
                    min = cell.min;
                    max = cell.max;
                }
            }
            return best < float.MaxValue;
        }

        /// <summary>The banner or the campfire close to the ray (before the ground it hits): its box.</summary>
        bool VillageSpotUnder(Ray ray, out Vector3 min, out Vector3 max, out bool isFire)
        {
            min = max = default;
            isFire = false;
            using var q = Em.CreateEntityQuery(typeof(ColonyBanner));
            if (q.IsEmpty) return false;
            int3 b = q.GetSingleton<ColonyBanner>().Cell;
            float3 fire = Hearth.Village.VillageSpots.Campfire(Em);
            float reach = _hasHover ? _hover.Distance + 1f : 300f;
            var bannerBox = new Bounds();
            bannerBox.SetMinMax(new Vector3(b.x, b.y, b.z), new Vector3(b.x + 1, b.y + 4, b.z + 1));
            var fireBox = new Bounds();
            bool stone = Hearth.Village.VillageFires.Level(Em) >= Hearth.Village.FireRules.Stone;
            float half = stone ? 1.4f : 1f;
            fireBox.SetMinMax(new Vector3(fire.x - half, fire.y, fire.z - half), new Vector3(fire.x + half, fire.y + (stone ? 1.8f : 1.2f), fire.z + half));
            float best = float.MaxValue;
            foreach (Bounds box in new[] { bannerBox, fireBox })
                if (box.IntersectRay(ray, out float d) && d <= reach && d < best)
                {
                    best = d;
                    min = box.min;
                    max = box.max;
                    isFire = box == fireBox;
                }
            return best < float.MaxValue;
        }

        /// <summary>The house blueprint being resized.</summary>
        public Entity PatrolWolf;
        public Entity DirectedVillager;
        /// <summary>The catapult whose mark is being set (Tool.AimEngine).</summary>
        public Entity AimedEngine;
        public Entity ResizeSite;
        int _resizeSide = -1;

        void ResizeRoomUpdate(Mouse m, bool overUi)
        {
            if (!Em.Exists(ResizeSite) || !Em.HasComponent<BuildingSpec>(ResizeSite)) { SetTool(Tool.Select); return; }
            BuildingSpec spec = Em.GetComponentData<BuildingSpec>(ResizeSite);
            RoomSpec room = spec.Room;
            if (!_hasHover) return;
            int3 at = _hover.Voxel;
            if (m.leftButton.wasPressedThisFrame && !overUi)
            {
                _resizeSide = NearestSide(room, at);
                _dragging = _resizeSide >= 0;
                if (!_dragging) Message = "Arraste a partir de uma das paredes.";
            }
            RoomSpec shown = _dragging ? Resized(room, _resizeSide, at) : room;
            DrawRect(shown.Corner - new int3(0, 1, 0), shown.Corner + new int3(shown.Size.x - 1, -1, shown.Size.y - 1));
            if (!_dragging || !m.leftButton.wasReleasedThisFrame) return;
            _dragging = false;
            if (shown.Corner.Equals(room.Corner) && shown.Size.Equals(room.Size)) return;
            History.Begin(Em);
            PlanCheck check = ConstructionApi.ReplanRoom(Em, ResizeSite, shown, spec.Storeys, out Entity again);
            History.End(Em);
            if (check.Ok) ResizeSite = again;
            Message = check.Ok ? $"Agora {shown.Size.x}×{shown.Size.y}." : "Não dá: " + check;
            Sounds.Ui(check.Ok ? "confirm" : "error", 0.45f);
        }

        /// <summary>The side of the room nearest a cell (0 -z, 1 +x, 2 +z, 3 -x), within two cells; -1 for none.</summary>
        static int NearestSide(in RoomSpec room, int3 at)
        {
            int x0 = room.Corner.x, z0 = room.Corner.z, x1 = x0 + room.Size.x - 1, z1 = z0 + room.Size.y - 1;
            bool inX = at.x >= x0 - 2 && at.x <= x1 + 2, inZ = at.z >= z0 - 2 && at.z <= z1 + 2;
            int best = -1, bestD = 3;
            void Try(int side, bool along, int d) { if (along && d < bestD) { bestD = d; best = side; } }
            Try(0, inX, math.abs(at.z - z0));
            Try(1, inZ, math.abs(at.x - x1));
            Try(2, inX, math.abs(at.z - z1));
            Try(3, inZ, math.abs(at.x - x0));
            return best;
        }

        /// <summary>The room with one side moved to a cell, kept between MinDrag and MaxDrag.</summary>
        static RoomSpec Resized(RoomSpec room, int side, int3 at)
        {
            int x0 = room.Corner.x, z0 = room.Corner.z, x1 = x0 + room.Size.x - 1, z1 = z0 + room.Size.y - 1;
            int lo = RoomSpec.MinDrag - 1, hi = RoomSpec.MaxDrag - 1;
            switch (side)
            {
                case 0: z0 = math.clamp(at.z, z1 - hi, z1 - lo); break;
                case 1: x1 = math.clamp(at.x, x0 + lo, x0 + hi); break;
                case 2: z1 = math.clamp(at.z, z0 + lo, z0 + hi); break;
                case 3: x0 = math.clamp(at.x, x1 - hi, x1 - lo); break;
            }
            room.Corner = new int3(x0, room.Corner.y, z0);
            room.Size = new int2(x1 - x0 + 1, z1 - z0 + 1);
            return room;
        }

        /// <summary>Where each stuck site stopped: a red block pulsing there, so the player sees what to fix.</summary>
        void DrawStuckSites()
        {
            if (World.DefaultGameObjectInjectionWorld == null) return;
            using var q = Em.CreateEntityQuery(typeof(ConstructionSite));
            using var all = q.ToComponentDataArray<ConstructionSite>(Unity.Collections.Allocator.Temp);
            float pulse = 0.35f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f);
            foreach (ConstructionSite s in all)
            {
                if (s.Paused || s.Draft || s.Status != SiteStatus.Blocked || s.Reason == BlockReason.None) continue;
                int3 v = s.ReasonVoxel;
                if (ViewSlice.HidesThingAt(v.y)) continue;
                Cubes.Draw(Matrix4x4.TRS(new Vector3(v.x + 0.5f, v.y + 0.5f, v.z + 0.5f), Quaternion.identity, Vector3.one * 1.06f), new Color(0.95f, 0.25f, 0.2f, pulse), false);
            }
        }

        /// <summary>The unfinished house whose ground floor this cell is on (inside its walls), if any.</summary>
        Entity RoomPlanAt(int3 cell)
        {
            using var q = Em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildingSpec));
            using var all = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in all)
            {
                if (Em.GetComponentData<ConstructionSite>(e).Status == SiteStatus.Complete) continue;
                BuildingSpec b = Em.GetComponentData<BuildingSpec>(e);
                RoomSpec r = b.Room;
                bool level = cell.y == r.Corner.y + 1 || (b.Storeys >= 2 && cell.y == UpperFeet(r));
                if (level && cell.x > r.Corner.x && cell.x < r.Corner.x + r.Size.x - 1 && cell.z > r.Corner.z && cell.z < r.Corner.z + r.Size.y - 1)
                    return e;
            }
            return Entity.Null;
        }

        /// <summary>Where one stands on the upper floor of a two-storey house.</summary>
        static int UpperFeet(in RoomSpec ground) => BuildPlanner.UpperOf(ground).Corner.y + 1;

        /// <summary>The cell on the (planned) upper floor of an unfinished two-storey house the ray
        /// reaches before anything solid, unless the view is cut below that floor.</summary>
        bool FloorPlanUnder(Ray ray, out int3 cell)
        {
            cell = default;
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float reach = _hasHover ? _hover.Distance + 0.05f : float.MaxValue, best = float.MaxValue;
            using var q = Em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildingSpec));
            using var all = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in all)
            {
                BuildingSpec b = Em.GetComponentData<BuildingSpec>(e);
                if (Em.GetComponentData<ConstructionSite>(e).Status == SiteStatus.Complete) continue;
                RoomSpec r = b.Room;
                int feetY = b.Storeys >= 2 && (!ViewSlice.Active || ViewSlice.Level >= UpperFeet(r) - 1)
                    ? UpperFeet(r) : r.Corner.y + 1;
                if (ViewSlice.Active && ViewSlice.Level < feetY - 1) continue;
                float t = (feetY - ray.origin.y) / ray.direction.y;
                if (t <= 0f || t > reach || t >= best) continue;
                Vector3 p = ray.GetPoint(t);
                var c = new int3(Mathf.FloorToInt(p.x), feetY, Mathf.FloorToInt(p.z));
                if (c.x <= r.Corner.x || c.x >= r.Corner.x + r.Size.x - 1 || c.z <= r.Corner.z || c.z >= r.Corner.z + r.Size.y - 1) continue;
                best = t;
                cell = c;
            }
            return best < float.MaxValue;
        }

        /// <summary>Furniture waiting in house plans, drawn see-through where it will stand.</summary>
        void DrawPlannedFixtures()
        {
            using var q = Em.CreateEntityQuery(typeof(SiteFixture));
            using var all = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in all)
                foreach (SiteFixture f in Em.GetBuffer<SiteFixture>(e))
                {
                    int3 anchor = f.Anchor + (GameUI.Instance != null ? GameUI.Instance.DraftOffset(e) : int3.zero);
                    if (!ViewSlice.HidesThingAt(anchor.y)) ObjectArtRenderSystem.DrawPreview(f.Kind, anchor, f.Orientation, true);
                }
        }

        public readonly DraftHistory History = new();

        public void UndoDraft()
        {
            _wallStart = null;
            _dragging = false;
            if (_pendingBlocks.Count > 0) { _pendingBlocks.RemoveAt(_pendingBlocks.Count - 1); return; }
            bool ok = History.Undo(Em);
            Message = ok ? "Alteração desfeita." : "Nada para desfazer.";
            if (ok) GameUI.Instance?.AfterDraftUndo();
        }

        readonly System.Collections.Generic.List<PlannedVoxel> _workCells = new System.Collections.Generic.List<PlannedVoxel>();

        /// <summary>
        /// Rampa e ponte (H2-2): o primeiro clique marca o pé (ou uma margem), o segundo o topo (ou a
        /// outra margem). Entre os dois, a prévia da obra (os blocos a cortar e a pôr) e o custo; a
        /// ponte recusada (vão, níveis) diz o motivo no cursor.
        /// </summary>
        void RoadWorkTool(Mouse m, int3 feet, bool overUi)
        {
            TravelSystem travel = World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<TravelSystem>();
            if (travel == null) return;
            if (!_wallStart.HasValue)
            {
                DrawRect(feet - new int3(0, 1, 0), feet - new int3(0, 1, 0));
                Message = Current == Tool.Ramp ? "Clique no pé do desnível." : Current == Tool.Boardwalk ? "Clique no começo do passadiço." : "Clique numa margem.";
                if (m.leftButton.wasPressedThisFrame && !overUi) _wallStart = feet;
                return;
            }
            int3 a = _wallStart.Value;
            bool ramp = Current == Tool.Ramp, boardwalk = Current == Tool.Boardwalk;
            bool ok = ramp ? travel.PlanRamp(a, feet, _workCells, out string why)
                : boardwalk ? travel.PlanBoardwalk(a, feet, _workCells, out why) // H4-4
                : travel.PlanBridge(a, feet, _workCells, out why);
            foreach (PlannedVoxel v in _workCells)
                Cubes.Draw(Matrix4x4.TRS(new Vector3(v.Voxel.x + 0.5f, v.Voxel.y + 0.5f, v.Voxel.z + 0.5f), Quaternion.identity, Vector3.one * 1.03f),
                    v.Block == BlockIds.Air ? new Color(0.9f, 0.4f, 0.3f, 0.35f) : new Color(0.9f, 0.75f, 0.4f, 0.5f), false);
            PlanCost cost = RoadWorks.Cost(_workCells);
            cost.Have(Colony.Stock(Em));
            Message = ok ? (cost.Lines.Count > 0 ? cost.Describe() : "sem custo") + (RoadWorks.Owned(Em, _workCells) ? "" : " · fora da vila: frente de obra")
                : "Não dá: " + why;
            if (!m.leftButton.wasPressedThisFrame || overUi) return;
            if (!ok) { Sounds.Ui("error", 0.45f); return; }
            History.Begin(Em);
            bool marked = RoadWorks.Mark(Em, ramp ? RoadWorkKind.Ramp : boardwalk ? RoadWorkKind.Boardwalk : RoadWorkKind.Bridge, a, feet, _workCells, travel.StandNear(a), out _, out string fail);
            History.End(Em);
            Message = marked ? (ramp ? "Rampa marcada." : boardwalk ? "Passadiço marcado." : "Ponte marcada.") : "Não dá: " + fail;
            Sounds.Ui(marked ? "confirm" : "error", 0.45f);
            _wallStart = null;
        }

        PlanCheck AsPlan(System.Func<PlanCheck> submit)
        {
            History.Begin(Em);
            ConstructionApi.Drafting = PlanMode;
            try { return submit(); }
            finally
            {
                ConstructionApi.Drafting = false;
                History.End(Em);
                GameUI.Instance?.RefreshBuildMenu();
            }
        }

        static Color ToolColour() => (Instance != null ? Instance.Current : Tool.Select) switch
        {
            Tool.Stockpile => ZoneMarks.Stockpile,
            Tool.Field => ZoneMarks.Field,
            Tool.Pasture or Tool.Coop or Tool.Fence => ZoneMarks.Pasture,
            Tool.Mine => new Color32(200, 110, 60, 255),
            Tool.Road => new Color32(176, 166, 146, 255),
            Tool.House or Tool.Roof or Tool.Wall or Tool.Blocks or Tool.Ladder or Tool.AddOpening or Tool.CloseOpening or Tool.RemoveWall or Tool.ResizeRoom or Tool.Floor or Tool.Stairs
                => new Color32(110, 170, 225, 255),
            _ => new Color32(232, 196, 96, 255),
        };
    }
}
