using System.Runtime.InteropServices;
using Hearth.Voxels;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    public struct TradeRoadEdit : IBufferElementData
    {
        public int3 Cell;
    }

    struct CartRouteRequest
    {
        public int3 Start, End;
        /// <summary>When End cannot be reached: the way to the cell found nearest it instead (never
        /// a way that gets no nearer).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Nearest;
        /// <summary>On foot (BASE-2): up and down MaxClimb, wading at most one block deep. With
        /// Nearest too: the way to the cell reached nearest End when End cannot be reached.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Walk;
        /// <summary>De carroça (H2-2): sobe e desce 1, degrau de 2 em terra natural só abrindo
        /// (CartRules.OpenSeconds), vau de 1 de fundo; o custo é o tempo (milissegundos), então
        /// a estrada dando volta ganha do campo em linha reta quando chega antes.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Cart;
        /// <summary>De carroça: milissegundos por passo que a estimativa usa (o passo mais rápido
        /// que existe no mundo: estrada, trilha ou chão).</summary>
        public int CartStepMs;
        /// <summary>De carroça, sem abrir degrau (as caravanas vizinhas não abrem caminho).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Shut;
        /// <summary>With Walk: an orc band's way (H1-1, PROVISIONAL), up and down walls of any
        /// height where a step will not do, each block climbed costing CampRules.ClimbWalkPerBlock
        /// blocks of walking.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Climb;
        /// <summary>On foot, and a wall too high to climb may be crossed by a new ladder (the
        /// group builds it, BASE-2): each new ladder block weighs as TravelRules.LadderBlockWeight
        /// steps, within MostSteps. Ladders already standing are always walked.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Ladders;
        /// <summary>The longest route allowed, in steps (0: no limit).</summary>
        public int MostSteps;
        /// <summary>Cells the search may expand (0: the usual budget).</summary>
        public int Budget;
        /// <summary>Measures (BASE-2): on failure, why, in the last two cells of the request's
        /// path slot (CartRouteJob.Diagnosis).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Diagnose;
    }

    struct CartSurface
    {
        public const int Blocked = int.MinValue;
        public VoxelWorldConfig Config;
        public WorldMap Map;
        public BlobAssetReference<BlockDefinitionsBlob> Blocks;
        public NativeHashMap<VoxelDeltaKey, ushort> Edits;
        public NativeHashMap<int3, Entity> Loaded;
        public NativeHashMap<VoxelDeltaKey, byte> WaterKept;

        // Read only where Loaded has the subchunk. A walk planned over several frames (BASE-2) gets an
        // empty Loaded and copies of the edits, so these are never read while other systems write.
        [NativeDisableContainerSafetyRestriction] public BufferLookup<VoxelCell> Cells;
        [NativeDisableContainerSafetyRestriction] public BufferLookup<WaterCell> Water;

        /// <summary>A carroça do posto (perfil antigo, H2-1): a altura de pé numa coluna perto de near.</summary>
        public int Height(int2 xz, int near)
        {
            if (math.any(xz < 0) || math.any(xz >= Config.WorldSizeInColumns * Config.SubchunkSize.xz)) return Blocked;
            return Height(xz, near, TerrainGenerator.Column(xz.x, xz.y, TerrainContext.For(Config.Seed, Map)));
        }

        public int Height(int2 xz, int near, in TerrainColumn column)
        {
            int floor = near == Blocked ? column.TopHeight - 2 : near - 2;
            int top = near == Blocked ? column.TopHeight + 5 : near;
            for (int y = floor; y <= top; y++)
            {
                int3 support = new int3(xz.x, y, xz.y);
                if (y < Config.MinY || y + 2 >= Config.MaxY || !Solid(support, column)) continue;
                if (Clear(support + new int3(0, 1, 0), column) && Clear(support + new int3(0, 2, 0), column)) return y + 1;
            }
            return Blocked;
        }

        public bool Standable(int3 feet)
        {
            if (!VoxelMath.IsVoxelInWorld(feet, Config) || feet.y <= Config.MinY || feet.y + 1 >= Config.MaxY) return false;
            TerrainColumn column = TerrainGenerator.Column(feet.x, feet.z, TerrainContext.For(Config.Seed, Map));
            return Solid(feet - new int3(0, 1, 0), column) && Clear(feet, column) && Clear(feet + new int3(0, 1, 0), column);
        }

        // ------------------------------------------------------------------ on foot (BASE-2)

        /// <summary>Can someone stand here on foot: solid ground under, the body's cells free of
        /// blocks, and water at most up to the ankles (the feet's cell only).</summary>
        public bool StandableOnFoot(int3 feet) =>
            StandableOnFoot(feet, TerrainGenerator.Column(feet.x, feet.z, TerrainContext.For(Config.Seed, Map)));

        public bool StandableOnFoot(int3 feet, in TerrainColumn column)
        {
            if (!VoxelMath.IsVoxelInWorld(feet, Config) || feet.y <= Config.MinY || feet.y + CharacterScale.BodyCells >= Config.MaxY) return false;
            if (!Solid(feet - new int3(0, 1, 0), column) || Solid(feet, column)) return false;
            for (int h = 1; h < CharacterScale.BodyCells; h++)
                if (!Clear(feet + new int3(0, h, 0), column)) return false;
            return true;
        }

        /// <summary>The feet's height on foot in a column: the standable one nearest a neighbour's
        /// (within MaxClimb), or near the generated top when there is no neighbour (Blocked).</summary>
        public int FootHeight(int2 xz, int near, in TerrainColumn column)
        {
            if (math.any(xz < 0) || math.any(xz >= Config.WorldSizeInColumns * Config.SubchunkSize.xz)) return Blocked;
            if (near == Blocked)
            {
                for (int y = column.TopHeight - 2; y <= column.TopHeight + 6; y++)
                    if (StandableOnFoot(new int3(xz.x, y, xz.y), column)) return y;
                return Blocked;
            }
            for (int d = 0; d <= CharacterScale.MaxClimb; d++)
            {
                if (StandableOnFoot(new int3(xz.x, near - d, xz.y), column)) return near - d;
                if (d > 0 && StandableOnFoot(new int3(xz.x, near + d, xz.y), column)) return near + d;
            }
            return Blocked;
        }

        public int FootHeight(int2 xz, int near)
        {
            if (math.any(xz < 0) || math.any(xz >= Config.WorldSizeInColumns * Config.SubchunkSize.xz)) return Blocked;
            return FootHeight(xz, near, TerrainGenerator.Column(xz.x, xz.y, TerrainContext.For(Config.Seed, Map)));
        }

        /// <summary>A step on foot between neighbouring cells: up or down at most MaxClimb, with
        /// headroom over the lower one for the climb.</summary>
        public bool FootStep(int3 from, int3 to, bool climb = false)
        {
            int3 low = from.y < to.y ? from : to;
            TerrainColumn column = TerrainGenerator.Column(low.x, low.z, TerrainContext.For(Config.Seed, Map));
            return FootStep(from, to, climb, column, column);
        }

        /// <summary>The same, with the two cells' generated columns at hand (the search keeps them:
        /// working a column out again for every step was most of a long search's time).</summary>
        public bool FootStep(int3 from, int3 to, bool climb, in TerrainColumn fromColumn, in TerrainColumn toColumn)
        {
            int h = math.abs(from.y - to.y);
            if (math.csum(math.abs(from.xz - to.xz)) != 1 || (h > CharacterScale.MaxClimb && !climb)) return false;
            int3 low = from.y < to.y ? from : to;
            TerrainColumn column = from.y < to.y ? fromColumn : toColumn;
            for (int k = 0; k < h; k++)
                if (Solid(low + new int3(0, CharacterScale.BodyCells + k, 0), column)) return false;
            return true;
        }

        /// <summary>The block at a voxel: loaded, else edited, else generated.</summary>
        public ushort BlockOf(int3 at) => BlockOf(at, TerrainGenerator.Column(at.x, at.z, TerrainContext.For(Config.Seed, Map)));

        public ushort BlockOf(int3 at, in TerrainColumn column)
        {
            var key = Key(at);
            if (Loaded.TryGetValue(key.Subchunk, out Entity e) && Cells.HasBuffer(e)) return Cells[e][key.LocalIndex].Block;
            if (Edits.TryGetValue(key, out ushort block)) return block;
            return TerrainGenerator.BlockAt(at.y, column, Config.MinY);
        }

        /// <summary>A feet height past a climb (more than MaxClimb up or down, at most
        /// TravelRules.MostLadder), the nearest first: where a ladder would lead.</summary>
        public int LadderHeight(int2 xz, int near, in TerrainColumn column)
        {
            if (column.HasWater) return Blocked; // deep water has no ladder
            // Ground not loaded: the generated top (with its edits) is the one to reach; loaded
            // ground may have been built on, so every height is looked at.
            if (!Loaded.ContainsKey(VoxelMath.WorldToSubchunk(new int3(xz.x, near, xz.y), Config.SubchunkSize)))
            {
                int top = column.Surface + 1, rise = math.abs(top - near);
                return rise > CharacterScale.MaxClimb && rise <= TravelRules.MostLadder && StandableOnFoot(new int3(xz.x, top, xz.y), column) ? top : Blocked;
            }
            for (int d = CharacterScale.MaxClimb + 1; d <= TravelRules.MostLadder; d++)
            {
                if (StandableOnFoot(new int3(xz.x, near + d, xz.y), column)) return near + d;
                if (StandableOnFoot(new int3(xz.x, near - d, xz.y), column)) return near - d;
            }
            return Blocked;
        }

        /// <summary>
        /// A ladder between neighbouring cells too far apart in height to climb: it stands in the
        /// lower cell's column from its feet up to the upper cell's feet (as a ladder the player
        /// puts up), with room for a body at the top. The blocks still to put there (0 when it is
        /// already standing), or -1 when there is no room for it.
        /// </summary>
        public int LadderBlocks(int3 from, int3 to)
        {
            int3 low = from.y < to.y ? from : to;
            TerrainColumn column = TerrainGenerator.Column(low.x, low.z, TerrainContext.For(Config.Seed, Map));
            return LadderBlocks(from, to, column, column);
        }

        public int LadderBlocks(int3 from, int3 to, in TerrainColumn fromColumn, in TerrainColumn toColumn)
        {
            if (math.csum(math.abs(from.xz - to.xz)) != 1 || math.abs(from.y - to.y) <= CharacterScale.MaxClimb) return -1;
            int3 low = from.y < to.y ? from : to, high = from.y < to.y ? to : from;
            TerrainColumn column = from.y < to.y ? fromColumn : toColumn;
            int missing = 0;
            for (int y = low.y; y < high.y + CharacterScale.BodyCells; y++)
            {
                int3 at = new int3(low.x, y, low.z);
                if (Solid(at, column)) return -1;
                if (y <= high.y && BlockOf(at, column) != BlockIds.Ladder) missing++;
            }
            return missing;
        }

        // ------------------------------------------------------------------ de carroça (H2-2)

        /// <summary>Que passo é, de carroça (CartRules): nenhum, plano, rampa de 1, vau, ou degrau de 2 a abrir.</summary>
        public const int CartNone = 0, CartLevel = 1, CartSlope = 2, CartFord = 3, CartOpen = 4;

        /// <summary>A altura dos pés da carroça numa coluna: a de pé mais perto de near, até 2 acima
        /// ou abaixo (o degrau de 2 só passa aberto: CartStep diz).</summary>
        public int CartHeight(int2 xz, int near, in TerrainColumn column)
        {
            if (math.any(xz < 0) || math.any(xz >= Config.WorldSizeInColumns * Config.SubchunkSize.xz)) return Blocked;
            for (int d = 0; d <= 2; d++)
            {
                if (StandableOnFoot(new int3(xz.x, near - d, xz.y), column)) return near - d;
                if (d > 0 && StandableOnFoot(new int3(xz.x, near + d, xz.y), column)) return near + d;
            }
            return Blocked;
        }

        public int CartStep(int3 from, int3 to)
        {
            TerrainContext terrain = TerrainContext.For(Config.Seed, Map);
            return CartStep(from, to, TerrainGenerator.Column(from.x, from.z, terrain), TerrainGenerator.Column(to.x, to.z, terrain));
        }

        /// <summary>O passo de carroça entre células vizinhas de pé: até 1 de desnível (com vão por
        /// cima da mais baixa), o degrau de 2 se o bloco de cima da borda é terra, areia ou cascalho
        /// natural (não posto por ninguém) e o chão abaixo dele segura; água só até o tornozelo (vau).</summary>
        public int CartStep(int3 from, int3 to, in TerrainColumn fromColumn, in TerrainColumn toColumn)
        {
            int h = math.abs(from.y - to.y);
            if (math.csum(math.abs(from.xz - to.xz)) != 1 || h > 2) return CartNone;
            if (!StandableOnFoot(to, toColumn)) return CartNone;
            // H4-4: a carroça não entra na lama (nem na poça sobre ela); sobre o passadiço, entra.
            if (CartRules.Bogs(BlockOf(to - new int3(0, 1, 0), toColumn))) return CartNone;
            int3 low = from.y < to.y ? from : to;
            TerrainColumn lowColumn = from.y < to.y ? fromColumn : toColumn;
            for (int k = 0; k < h; k++)
                if (Solid(low + new int3(0, CharacterScale.BodyCells + k, 0), lowColumn)) return CartNone;
            if (h == 2) return Openable(from.y > to.y ? from : to, from.y > to.y ? fromColumn : toColumn) ? CartOpen : CartNone;
            if (Wet(to, toColumn)) return CartFord;
            return h == 1 ? CartSlope : CartLevel;
        }

        /// <summary>O degrau de 2 desta célula alta pode ser rebaixado (o bloco sob os pés sai e o de
        /// baixo segura)?</summary>
        public bool Openable(int3 high, in TerrainColumn column)
        {
            int3 top = high - new int3(0, 1, 0);
            if (Edits.ContainsKey(Key(top))) return false; // posto ou mexido por alguém: a carroça não mexe
            return Soft(BlockOf(top, column)) && Solid(top - new int3(0, 1, 0), column);
        }

        /// <summary>Terra, areia ou cascalho: o que a pá do condutor corta.</summary>
        public static bool Soft(ushort block) => block == BlockIds.Dirt || block == BlockIds.Grass || block == BlockIds.GrassDark
            || block == BlockIds.ColdGrass || block == BlockIds.Moss || block == BlockIds.Sand || block == BlockIds.SandDark || block == BlockIds.Trail || block == BlockIds.Snow;

        public bool IsSolid(int3 at) => Solid(at, TerrainGenerator.Column(at.x, at.z, TerrainContext.For(Config.Seed, Map)));

        /// <summary>Água nos pés (vau).</summary>
        public bool Wet(int3 feet, in TerrainColumn column) => !Solid(feet, column) && !Clear(feet, column);

        public bool Wet(int3 feet) => Wet(feet, TerrainGenerator.Column(feet.x, feet.z, TerrainContext.For(Config.Seed, Map)));

        /// <summary>Segundos de um passo de carroça (CartRules), sem a parada de abrir o degrau.</summary>
        public float CartSeconds(int3 from, int3 to, int kind, in TerrainColumn toColumn)
        {
            float speed = kind switch
            {
                CartFord => CartRules.FordSpeed,
                CartSlope or CartOpen => CartRules.SlopeSpeed,
                _ => CartRules.FloorSpeed(BlockOf(to - new int3(0, 1, 0), toColumn)),
            };
            return 1f / speed;
        }

        public float CartSeconds(int3 from, int3 to, int kind) =>
            CartSeconds(from, to, kind, TerrainGenerator.Column(to.x, to.z, TerrainContext.For(Config.Seed, Map)));

        bool Clear(int3 at, in TerrainColumn column)
        {
            if (Solid(at, column)) return false;
            var key = Key(at);
            if (Loaded.TryGetValue(key.Subchunk, out Entity e) && Water.HasBuffer(e))
            {
                DynamicBuffer<WaterCell> water = Water[e];
                return key.LocalIndex >= water.Length || water[key.LocalIndex].Amount == 0;
            }
            if (WaterKept.TryGetValue(key, out byte amount)) return amount == 0;
            return TerrainGenerator.WaterAt(at.y, column) == 0;
        }

        bool Solid(int3 at, in TerrainColumn column)
        {
            var key = Key(at);
            ushort block;
            if (Loaded.TryGetValue(key.Subchunk, out Entity e) && Cells.HasBuffer(e))
                block = Cells[e][key.LocalIndex].Block;
            else if (!Edits.TryGetValue(key, out block))
                block = TerrainGenerator.BlockAt(at.y, column, Config.MinY);
            return block < Blocks.Value.Blocks.Length && Blocks.Value.Blocks[block].IsSolid && block != BlockIds.Scaffold;
        }

        VoxelDeltaKey Key(int3 at)
        {
            int3 sub = VoxelMath.WorldToSubchunk(at, Config.SubchunkSize);
            return new VoxelDeltaKey(sub, VoxelMath.LocalIndex(at - sub * Config.SubchunkSize, Config.SubchunkSize));
        }
    }

    // Compiled before its first use: a route planned on the main thread must not wait on the managed fallback.
    [BurstCompile(CompileSynchronously = true)]
    struct CartRouteJob : IJobParallelFor
    {
        public const int MaxRoute = 1024;
        const int SearchBudget = 10000;
        const int LegBudget = 60000;
        [ReadOnly] public CartSurface Surface;
        [ReadOnly] public NativeArray<CartRouteRequest> Requests;
        [NativeDisableParallelForRestriction] public NativeArray<int3> Paths;
        public NativeArray<int> Lengths;

        struct Node
        {
            public int3 Previous;
            public int Cost, Steps;
        }

        struct Candidate
        {
            public int3 At;
            public int Cost, Score;
        }

        public void Execute(int index)
        {
            CartRouteRequest req = Requests[index];
            CartSurface surface = Surface;
            using var path = new NativeList<int3>(256, Allocator.Temp);
            if (!Search(ref surface, req, path, out int expanded, out int reason, out int3 nearest))
            {
                Diagnosis(index, req, expanded, reason, nearest, 0);
                return;
            }
            int length = path.Length;
            if (length > MaxRoute)
            {
                // Too long for one route: a leg keeps its first MaxRoute cells.
                if (!req.Nearest)
                {
                    Diagnosis(index, req, expanded, TooLong, path[length - 1], length);
                    return;
                }
                length = MaxRoute;
            }
            Lengths[index] = length;
            int offset = index * MaxRoute;
            for (int i = 0; i < length; i++) Paths[offset + i] = path[i];
        }

        /// <summary>
        /// The search itself (any length of route): into path, start to end; for a Nearest request
        /// that cannot reach End, the way to the cell found nearest it. False with why (the
        /// Diagnosis reasons), how many cells were expanded and the cell reached nearest End.
        /// </summary>
        public static bool Search(ref CartSurface Surface, in CartRouteRequest req, NativeList<int3> path, out int expanded, out int reason, out int3 nearestCell)
        {
            path.Clear();
            expanded = 0;
            reason = 0;
            nearestCell = req.Start;
            if (req.Walk || req.Cart)
            {
                bool startStands = Surface.StandableOnFoot(req.Start), endStands = Surface.StandableOnFoot(req.End);
                if (!startStands || !endStands)
                {
                    reason = (startStands ? 0 : StartFails) | (endStands ? 0 : EndFails);
                    return false;
                }
            }
            else if (!Surface.Standable(req.Start) || !Surface.Standable(req.End))
            {
                reason = StartFails;
                return false;
            }
            int budget = req.Budget > 0 ? req.Budget : req.Nearest || req.Walk || req.Cart ? LegBudget : SearchBudget;
            // Room for the usual search up front; a long one (a walk's larger budget) grows it.
            using var allocatedNodes = new NativeHashMap<int3, Node>(math.min(budget, LegBudget) * 2, Allocator.Temp);
            var nodes = allocatedNodes;
            using var open = new NativeList<Candidate>(512, Allocator.Temp);
            using var columns = new NativeHashMap<int2,TerrainColumn>(1024,Allocator.Temp);
            var terrain = TerrainContext.For(Surface.Config.Seed,Surface.Map);
            int2 extent = Surface.Config.WorldSizeInColumns * Surface.Config.SubchunkSize.xz;
            nodes.Add(req.Start, new Node { Previous = req.Start });
            Push(open, new Candidate { At = req.Start, Score = Estimate(req, req.Start) });
            int found = 0;
            int3 nearest = req.Start;
            int nearestLeft = Estimate(req, req.Start);
            while (open.Length > 0 && found++ < budget)
            {
                Candidate current = Pop(open);
                if (nodes[current.At].Cost != current.Cost) continue;
                if (current.At.Equals(req.End))
                {
                    expanded = found;
                    BuildPath(current.At, req.Start, nodes, path);
                    return true;
                }
                int left = current.Score - current.Cost;
                if (left < nearestLeft)
                {
                    nearestLeft = left;
                    nearest = current.At;
                }
                if (!columns.TryGetValue(current.At.xz, out TerrainColumn here))
                {
                    here = TerrainGenerator.Column(current.At.x, current.At.z, terrain);
                    columns.TryAdd(current.At.xz, here);
                }
                for (int direction = 0; direction < 4; direction++)
                {
                    int sign = direction >= 2 ? -1 : 1;
                    int3 next = current.At + (direction % 2 == 0 ? new int3(sign, 0, 0) : new int3(0, 0, sign));
                    if (math.any(next.xz < 0) || math.any(next.xz >= extent)) continue;
                    if (!columns.TryGetValue(next.xz, out var column))
                    {
                        column = TerrainGenerator.Column(next.x,next.z,terrain);
                        columns.TryAdd(next.xz,column);
                    }
                    int newLadder = 0, cartCost = 0;
                    if (req.Cart)
                    {
                        next.y = Surface.CartHeight(next.xz, current.At.y, column);
                        if (next.y == CartSurface.Blocked) continue;
                        int kind = Surface.CartStep(current.At, next, here, column);
                        if (kind == CartSurface.CartNone || (kind == CartSurface.CartOpen && req.Shut)) continue;
                        int steps = nodes[current.At].Steps + 1;
                        if (req.MostSteps > 0 && steps + math.csum(math.abs(next.xz - req.End.xz)) > req.MostSteps) continue;
                        cartCost = (int)(1000f * Surface.CartSeconds(current.At, next, kind, column)) + (kind == CartSurface.CartOpen ? (int)(1000f * CartRules.OpenSeconds) : 0);
                    }
                    else if (req.Walk)
                    {
                        next.y = Surface.FootHeight(next.xz, current.At.y, column);
                        // Climbing (orcs, H1-1): no step up or down will do, so up or down the face to the column's top.
                        if (next.y == CartSurface.Blocked && req.Climb) next.y = Surface.FootHeight(next.xz, CartSurface.Blocked, column);
                        if (req.Climb)
                        {
                            if (next.y == CartSurface.Blocked || !Surface.FootStep(current.At, next, true, here, column)) continue;
                        }
                        else if (next.y == CartSurface.Blocked || !Surface.FootStep(current.At, next, false, here, column))
                        {
                            // Too high to climb (on foot, BASE-2): a ladder standing there, or (when allowed) one to build.
                            next.y = Surface.LadderHeight(next.xz, current.At.y, column);
                            if (next.y == CartSurface.Blocked) continue;
                            newLadder = Surface.LadderBlocks(current.At, next, here, column);
                            if (newLadder < 0 || (newLadder > 0 && !req.Ladders)) continue;
                        }
                        int steps = nodes[current.At].Steps + 1;
                        if (req.MostSteps > 0 && steps + math.csum(math.abs(next.xz - req.End.xz)) > req.MostSteps) continue;
                    }
                    else
                    {
                        next.y = Surface.Height(next.xz, current.At.y, column);
                        if (next.y == CartSurface.Blocked || !Outposts.CanCartStep(current.At, next)) continue;
                    }
                    int climb = math.abs(next.y - current.At.y);
                    int cost = req.Cart ? current.Cost + cartCost : current.Cost + 10 + (req.Walk ? 3 * climb : climb > 1 ? 15 + 6 * climb : 3 * climb);
                    int up = next.y - current.At.y;
                    if (req.Climb && up > CharacterScale.MaxClimb) cost += (int)(10 * CampRules.ClimbWalkPerBlock) * up;
                    if (newLadder > 0) cost += newLadder * 10 * TravelRules.LadderBlockWeight;
                    if (nodes.TryGetValue(next, out Node prior) && prior.Cost <= cost) continue;
                    nodes[next] = new Node { Previous = current.At, Cost = cost, Steps = nodes[current.At].Steps + 1 };
                    Push(open, new Candidate { At = next, Cost = cost, Score = cost + Estimate(req, next) });
                }
            }
            expanded = found;
            nearestCell = nearest;
            if (req.Nearest && !nearest.Equals(req.Start))
            {
                BuildPath(nearest, req.Start, nodes, path);
                return true;
            }
            reason = open.Length == 0 ? Exhausted : OutOfBudget;
            return false;
        }

        static void BuildPath(int3 end, int3 start, NativeHashMap<int3, Node> nodes, NativeList<int3> path)
        {
            path.Clear();
            for (int3 at = end; !at.Equals(start); at = nodes[at].Previous) path.Add(at);
            path.Add(start);
            for (int i = 0, j = path.Length - 1; i < j; i++, j--)
            {
                int3 swap = path[i];
                path[i] = path[j];
                path[j] = swap;
            }
        }

        /// <summary>Why a search failed (Diagnose): the start or end not standable, every reachable
        /// cell expanded, the budget spent, or the end reached by a route over MaxRoute cells.</summary>
        public const int StartFails = 1, EndFails = 2, Exhausted = 4, OutOfBudget = 8, TooLong = 16;

        /// <summary>Written in the request's path slot: (expanded, reason, cells of a route too long)
        /// in the last cell, and the cell reached nearest the end in the one before it.</summary>
        void Diagnosis(int index, in CartRouteRequest req, int expanded, int reason, int3 nearest, int length)
        {
            if (!req.Diagnose) return;
            int last = index * MaxRoute + MaxRoute - 1;
            Paths[last] = new int3(expanded, reason, length);
            Paths[last - 1] = nearest;
        }

        static int Estimate(int3 a, int3 b) => 15 * math.csum(math.abs(a.xz - b.xz)) + 3 * math.abs(a.y - b.y);

        /// <summary>De carroça, o tempo mínimo até lá (o passo mais rápido do mundo); senão a estimativa de sempre.</summary>
        static int Estimate(in CartRouteRequest req, int3 at) =>
            req.Cart ? req.CartStepMs * math.csum(math.abs(at.xz - req.End.xz)) : Estimate(at, req.End);

        static void Push(NativeList<Candidate> heap, Candidate item)
        {
            int i = heap.Length;
            heap.Add(item);
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (heap[parent].Score <= item.Score) break;
                heap[i] = heap[parent];
                i = parent;
            }
            heap[i] = item;
        }

        static Candidate Pop(NativeList<Candidate> heap)
        {
            Candidate best = heap[0];
            Candidate item = heap[heap.Length - 1];
            heap.RemoveAt(heap.Length - 1);
            int i = 0;
            while (i * 2 + 1 < heap.Length)
            {
                int child = i * 2 + 1;
                if (child + 1 < heap.Length && heap[child + 1].Score < heap[child].Score) child++;
                if (heap[child].Score >= item.Score) break;
                heap[i] = heap[child];
                i = child;
            }
            if (heap.Length > 0) heap[i] = item;
            return best;
        }
    }
}

