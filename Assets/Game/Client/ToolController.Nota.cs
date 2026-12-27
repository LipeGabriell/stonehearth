using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// O que o cursor diz antes do clique (interface lotes 6 a 8): o custo do que vai ser marcado, quanto cabe
    /// na zona, ou por que não dá ali. Só conta e confere, com os mesmos planos da ordem; quem marca é a
    /// ferramenta. Refeito só quando a área, o lugar ou a escolha mudam.
    /// </summary>
    public partial class ToolController
    {
        /// <summary>A nota junto do cursor ("" para nenhuma) e se ela diz que ali não dá.</summary>
        public string Note { get; private set; } = "";
        public bool NoteBad { get; private set; }

        /// <summary>O bicho do pasto que vai ser marcado (Zonas › Pasto › Ovelhas ou Gado).</summary>
        public AnimalKind PastureKind = AnimalKind.Sheep;
        /// <summary>O que o estoque novo aceita (null: tudo).</summary>
        public ItemKind? StockKind;

        public AnimalKind PenKindInHand => Current == Tool.Coop ? AnimalKind.Hen : PastureKind;

        readonly PlanCost _noteCost = new PlanCost();
        (Tool, int3, int3, int, int) _noteKey;
        float _noteUntil;

        void SayNote(string text, bool bad = false) { Note = text ?? ""; NoteBad = bad; }

        /// <summary>O cercado que um clique (sem arrastar) da ferramenta de pasto pega: o chão fechado pela cerca.</summary>
        bool FencedUnderCursor(int3 ground, out int3 min, out int2 size)
        {
            min = default; size = default;
            return (Current == Tool.Pasture || Current == Tool.Coop) && Zones.FencedGround(Em, ground + new int3(0, 1, 0), out min, out size);
        }

        void NoteUnderCursor(bool overUi)
        {
            if (Current == Tool.Select || !_hasHover || overUi && !_dragging) { SayNote(""); _noteKey = default; return; }
            int3 a = _dragging ? _dragStart : _hover.Voxel, b = _dragging ? _dragEnd : _hover.Voxel + _hover.Normal;
            if (_wallStart.HasValue) a = _wallStart.Value;
            else if (_fenceFrom.HasValue) a = _fenceFrom.Value;
            int choice = math.hash(new int4((int)PlaceKind * 256 + StyleInHand, Orientation * 1000 + (int)FieldCrop * 10 + (int)PastureKind, HouseWall * 7 + FloorMaterial * 31 + BlockMaterial * 131, HouseWallHeight * 64 + (int)HouseRoof + HouseRoofBlock * 97)).GetHashCode();
            int more = _pendingBlocks.Count * 4 + (_dragging ? 1 : 0) + (_fenceFrom.HasValue ? 2 : 0) + (OpeningIsWindow ? 100000 : 0) + DoorInHand * 200000;
            var key = (Current, a, b, choice, more);
            // O mundo também muda (o estoque, alguém no caminho): a mesma nota vale meio segundo.
            if (key.Equals(_noteKey) && Time.unscaledTime < _noteUntil) return;
            _noteKey = key;
            _noteUntil = Time.unscaledTime + 0.5f;
            SayNote("");
            MakeNote(a, b);
        }

        /// <summary>O custo contado, ou o motivo.</summary>
        void NoteCost(PlanCheck check, string extra = null)
        {
            if (!check.Ok) { SayNote("Não dá: " + check, true); return; }
            string cost = _noteCost.Lines.Count > 0 ? _noteCost.Describe() : "Sem custo";
            SayNote(extra != null ? cost + "\n" + extra : cost);
        }

        static string Counted(int n, string one, string many) => n == 1 ? "1 " + one : $"{n} {many}";

        /// <summary>"8 ovelhas", "5 cabeças de gado", "16 galinhas".</summary>
        public static string Heads(AnimalKind kind, int n) => kind switch
        {
            AnimalKind.Hen => Counted(n, "galinha", "galinhas"),
            AnimalKind.Cattle => Counted(n, "bovino", "bovinos"),
            AnimalKind.Goat => Counted(n, "cabra", "cabras"),
            _ => Counted(n, "ovelha", "ovelhas"),
        };

        public static int PenCap(AnimalKind kind, int2 size) => new Pen { Kind = kind, Size = size }.Cap;

        void MakeNote(int3 a, int3 b)
        {
            EntityManager em = Em;
            int3 up = new int3(0, 1, 0);
            int3 lo = math.min(a, b), hi = math.max(a, b);
            switch (Current)
            {
                case Tool.Pasture:
                case Tool.Coop:
                {
                    AnimalKind kind = PenKindInHand;
                    int least = HerdRules.SmallestSide(kind);
                    if (!_dragging || a.Equals(b))
                    {
                        int3 ground = _dragging ? a : _hover.Voxel;
                        if (FencedUnderCursor(ground, out _, out int2 fenced))
                        {
                            if (math.any(fenced < least)) SayNote($"Cercado de {fenced.x} × {fenced.y}: precisa de {least} × {least} ou mais", true);
                            else SayNote($"Cercado de {fenced.x} × {fenced.y}, até {Heads(kind, PenCap(kind, fenced))}");
                        }
                        else if (_hover.Normal.y != 1 || !Zones.Free(em, ground + up, new int2(1), overObjects: true)[0]) SayNote("Precisa de chão plano e livre", true);
                        return;
                    }
                    int2 size = DragSize;
                    switch (Zones.PenProblem(em, lo + up, size, kind))
                    {
                        case Zones.PenError.TooSmall: SayNote($"Precisa de {least} × {least} ou mais", true); break;
                        case Zones.PenError.Taken: SayNote("Precisa de chão plano e livre na área toda", true); break;
                        default: SayNote("Até " + Heads(kind, PenCap(kind, size))); break;
                    }
                    return;
                }
                case Tool.Stockpile:
                case Tool.Field:
                {
                    int3 min = _dragging ? lo : _hover.Voxel;
                    int free = 0;
                    foreach (bool f in Zones.Free(em, min + up, _dragging ? DragSize : new int2(1))) if (f) free++;
                    if (free == 0)
                    {
                        // Um campo já arado troca de cultura com um clique.
                        if (Current == Tool.Field && !_dragging && Zones.FieldAt(em, min + up) != Entity.Null) SayNote($"Clique para plantar {Crops.Name(FieldCrop)} neste campo");
                        else SayNote("Sem chão plano e livre", true);
                    }
                    else if (_dragging)
                        SayNote(Current == Tool.Stockpile ? $"{Counted(free, "quadrado", "quadrados")}, cabem {free * Stockpile.SlotCapacity} itens" : $"{Counted(free, "quadrado", "quadrados")} de {Crops.Name(FieldCrop)}");
                    return;
                }
                case Tool.House:
                    return; // a prévia do cômodo tem a conta dela (PreviewText)
                case Tool.Floor:
                case Tool.Road:
                {
                    if (!_dragging) { a = b = lo = hi = _hover.Voxel; }
                    bool road = Current == Tool.Road;
                    PlanCheck check = ConstructionApi.PreviewFloor(em, lo, hi, road ? BlockIds.Road : FloorMaterial, _noteCost);
                    NoteCost(check);
                    return;
                }
                case Tool.Roof:
                {
                    RoofStyle style = HouseRoof == RoofStyle.None ? RoofStyle.Gable : HouseRoof;
                    int3 start = _dragging ? a : _hover.Voxel, end = _dragging ? b : _hover.Voxel;
                    if (start.Equals(end) && ConstructionApi.RoofFootprint(em, start, out int3 low, out int3 high)) { start = low; end = high; }
                    PlanCheck check = ConstructionApi.PreviewRoof(em, RoomSpec.RoofOver(start, end, start.y, style, HouseRoofBlock, HouseWall != 0 ? HouseWall : BlockIds.Planks), _noteCost);
                    if (!check.Ok) SayNote("Precisa cobrir o topo das paredes", true); else NoteCost(check);
                    return;
                }
                case Tool.Wall:
                {
                    if (!_wallStart.HasValue) { if (_hover.Normal.y != 1) SayNote("Comece no chão", true); return; }
                    int3 end = new int3(b.x, a.y, b.z);
                    bool alongX = math.abs(end.x - a.x) >= math.abs(end.z - a.z);
                    end = alongX ? new int3(end.x, a.y, a.z) : new int3(a.x, a.y, end.z);
                    int length = math.max(math.abs(end.x - a.x), math.abs(end.z - a.z)) + 1;
                    PlanCheck check = ConstructionApi.PreviewWall(em, a, end, HouseWallHeight, HouseWall != 0 ? HouseWall : BlockIds.Planks, _noteCost);
                    NoteCost(check, $"{length} de comprimento, {HouseWallHeight} de altura");
                    return;
                }
                case Tool.Stairs:
                {
                    if (_hover.Normal.y != 1) { SayNote("Comece no chão", true); return; }
                    int3 forward = Directions.RotateOffset(new int3(0, 0, 1), (byte)(Orientation & 6));
                    NoteCost(ConstructionApi.PreviewStairs(em, b, forward, HouseWallHeight + 1, FloorMaterial, _noteCost));
                    return;
                }
                case Tool.Blocks:
                {
                    if (BlockMaterial == BlockIds.Air) { if (_pendingBlocks.Count > 0) SayNote($"{Counted(_pendingBlocks.Count, "bloco", "blocos")} a tirar"); return; }
                    var cells = new List<int3>(_pendingBlocks);
                    if (!cells.Contains(b)) cells.Add(b);
                    NoteCost(ConstructionApi.PreviewBlocks(em, cells, BlockMaterial, _noteCost));
                    return;
                }
                case Tool.AddOpening:
                {
                    // (As paredes ainda no papel são achadas pela própria ferramenta, que as acende.)
                    if (!ConstructionApi.TryBuildingAt(em, _hover.Voxel, out RoomSpec house))
                    {
                        if (!_openingOnPlan) SayNote("Aponte para uma parede", true);
                        else SayNote(OpeningCost());
                        return;
                    }
                    var spot = new NativeList<int3>(16, Allocator.Temp);
                    bool fits = BuildPlanner.OpeningAt(house, _hover.Voxel, !OpeningIsWindow, spot, out _);
                    spot.Dispose();
                    if (fits) SayNote(OpeningCost()); else SayNote("Perto demais do canto ou da borda", true);
                    return;
                }
                case Tool.RemoveWall:
                    if (!ConstructionApi.TryWallAt(em, _hover.Voxel, out _, out _)) SayNote("Só paredes feitas com a ferramenta Parede", true);
                    return;
                case Tool.PlantTree:
                {
                    if (_hover.Normal.y != 1) { SayNote("Precisa de chão", true); return; }
                    int saplings = Colony.Stock(em).Get(Item.Sapling);
                    SayNote(saplings > 0 ? $"1 muda (tem {saplings})" : "Sem mudas no estoque", saplings == 0);
                    return;
                }
                case Tool.Place:
                    if (_fenceFrom.HasValue) FenceNote(a, b); else PlaceNote(em, b);
                    return;
            }
        }

        string OpeningCost()
        {
            ObjectBuild bill = ObjectCosts.For(OpeningIsWindow ? PartKind.Window : PartKind.Door, OpeningIsWindow ? WindowStyle : DoorInHand);
            return Bill(bill, 1, 0);
        }

        /// <summary>"6 pedras (tem 4) · 2 carvões (tem 9)", como a conta das obras.</summary>
        static string Bill(in ObjectBuild bill, int times, int coins)
        {
            ColonyStock stock = Colony.Stock(Em);
            var cost = new PlanCost();
            if (bill.Need1 > 0) cost.Add(bill.Cost1, bill.Need1 * times);
            if (bill.Need2 > 0) cost.Add(bill.Cost2, bill.Need2 * times);
            cost.Have(stock);
            string text = cost.Lines.Count > 0 ? cost.Describe() : "";
            if (coins > 0) text += (text.Length > 0 ? " · " : "") + $"{coins} moedas (tem {Em.GetComponentData<Treasury>(Colony.Ensure(Em)).Coins})";
            return text;
        }

        void PlaceNote(EntityManager em, int3 feet)
        {
            string blocked = PlaceCatalog.Blocked(em, PlaceKind);
            if (blocked != null) { SayNote(Capital(blocked), true); return; }
            if (RoomPlanAt(feet) == Entity.Null)
            {
                PlaceError can = MechanicsApi.CanPlace(em, PlaceKind, feet, Orientation);
                if (can != PlaceError.None) { SayNote(Capital(PlaceCatalog.Why(can, PlaceKind)), true); return; }
                string warning = PlaceCatalog.Warning(em, PlaceKind, feet);
                if (warning != null) { SayNote(Capital(warning), true); return; }
            }
            SayNote(Bill(ObjectCosts.For(PlaceKind, StyleInHand), 1, PartCatalog.CoinCost(PlaceKind)));
        }

        /// <summary>O retângulo de cerca: quantas peças cabem, o que custam e o pasto que ele fecha.</summary>
        void FenceNote(int3 a, int3 b)
        {
            (int3 lo, int3 hi) = FenceCorners(a, b);
            int fits = 0, no = 0;
            foreach ((int3 cell, byte orientation) in FenceRing(lo, hi))
                if (MechanicsApi.CanPlace(Em, PartKind.Fence, cell, orientation) == PlaceError.None) fits++; else no++;
            if (fits == 0) { SayNote("Não cabe cerca aqui", true); return; }
            int2 inside = hi.xz - lo.xz - 1;
            string text = Bill(ObjectCosts.For(PartKind.Fence), fits, 0);
            if (math.all(inside >= Pens.SmallestSide)) text += $"\nDentro, {inside.x} × {inside.y}: até {Heads(AnimalKind.Sheep, PenCap(AnimalKind.Sheep, inside))}" + (math.all(inside >= HerdRules.SmallestSide(AnimalKind.Cattle)) ? $" ou {Heads(AnimalKind.Cattle, PenCap(AnimalKind.Cattle, inside))}" : "");
            if (no > 0) text += $"\n{Counted(no, "peça não cabe", "peças não cabem")}: a cerca fica aberta ali";
            SayNote(text, no > 0);
        }

        (int3 lo, int3 hi) FenceCorners(int3 a, int3 feet)
        {
            int3 b = new int3(math.clamp(feet.x, a.x - FenceSpan + 1, a.x + FenceSpan - 1), a.y, math.clamp(feet.z, a.z - FenceSpan + 1, a.z + FenceSpan - 1));
            return (math.min(a, b), math.max(a, b));
        }

        /// <summary>As peças em volta do retângulo, cada uma no chão dali (um degrau acima ou abaixo do primeiro canto).</summary>
        static List<(int3 Cell, byte Orientation)> FenceRing(int3 lo, int3 hi)
        {
            VoxelReader reader = VoxelReader.Create(Em);
            var ring = new List<(int3, byte)>();
            void Put(int x, int z, byte orientation)
            {
                int y = lo.y;
                for (int dy = 2; dy >= -3; dy--)
                {
                    var c = new int3(x, lo.y + dy, z);
                    if (!reader.IsSolid(c) && reader.IsSolid(c - new int3(0, 1, 0))) { y = c.y; break; }
                }
                ring.Add((new int3(x, y, z), orientation));
            }
            for (int x = lo.x; x <= hi.x; x++) { Put(x, lo.z, 0); if (hi.z != lo.z) Put(x, hi.z, 0); }
            for (int z = lo.z + 1; z < hi.z; z++) { Put(lo.x, z, 2); if (hi.x != lo.x) Put(hi.x, z, 2); }
            return ring;
        }
    }
}
