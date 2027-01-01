using Hearth.Voxels;
using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>One step a villager can take from a feet voxel, and what it costs.</summary>
    public struct NavStep
    {
        public int3 Cell;
        public float Cost;
    }

    /// <summary>
    /// The walking rules and the path search, written so Burst can compile them (no managed objects,
    /// only the VoxelReader and native lists). Nav is the friendly face: it keeps the scratch lists
    /// and hands plain C# lists back to the game. Both the managed helpers (Flood, HasWayOut, the
    /// walkability checks) and the Burst search run this same code, so they never disagree.
    /// </summary>
    [BurstCompile]
    public static class NavCore
    {
        public const int MaxClimb = CharacterScale.MaxClimb;
        public const int Body = CharacterScale.BodyCells;
        public const float FastestFloor = 0.7f;

        public struct Node
        {
            public float G;
            public int3 Came;
        }

        public struct Open
        {
            public float F;
            public float G;
            public int3 Cell;
        }

        static int2 Step(int s) => s switch
        {
            0 => new int2(1, 0),
            1 => new int2(-1, 0),
            2 => new int2(0, 1),
            3 => new int2(0, -1),
            4 => new int2(1, 1),
            5 => new int2(1, -1),
            6 => new int2(-1, 1),
            _ => new int2(-1, -1),
        };

        // ------------------------------------------------------------------ the rules

        public static bool Solid(ref VoxelReader w, int3 v) => w.IsSolid(v);

        /// <summary>Room for the body in a column of voxels: no solid block and no placed object.</summary>
        public static bool Clear(ref VoxelReader w, int3 feet, int cells)
        {
            for (int h = 0; h < cells; h++)
            {
                int3 v = feet + new int3(0, h, 0);
                if (w.IsSolid(v) || w.HasObject(v)) return false;
            }
            return true;
        }

        public static bool ClearOfBlocks(ref VoxelReader w, int3 feet, int cells)
        {
            for (int h = 0; h < cells; h++)
                if (w.IsSolid(feet + new int3(0, h, 0))) return false;
            return true;
        }

        public static bool IsLadder(ref VoxelReader w, int3 v) => w.Block(v) == BlockIds.Ladder;

        public static bool IsStandable(ref VoxelReader w, int3 feet)
        {
            if (!w.IsLoaded(feet)) return false;
            if (!ClearOfBlocks(ref w, feet, Body)) return false;
            if (w.IsLava(feet)) return false; // H4-6: célula com lava é chão proibido
            if (w.IsFireWall(feet)) return false; // H4-6: o muro de chamas barra os orcs
            // 22/12: o orc não anda pelo fundo da água funda (faz uma passagem: RaidSystem.Besiege).
            if (w.Barred && w.Water(feet + new int3(0, 1, 0)) > 0) return false;
            int3 below = feet - new int3(0, 1, 0);
            return w.IsSolid(below) || IsLadder(ref w, feet) || IsLadder(ref w, below);
        }

        public static bool InObject(ref VoxelReader w, int3 feet)
        {
            for (int h = 0; h < Body; h++)
                if (w.HasObject(feet + new int3(0, h, 0))) return true;
            return false;
        }

        /// <summary>Um bloco de verdade onde ficaria o corpo. O andaime não conta: é uma armação aberta, e
        /// quem sobe ou desce por fora dela passa por dentro da coluna.</summary>
        public static bool WalledUp(ref VoxelReader w, int3 feet)
        {
            for (int h = 0; h < Body; h++)
                if (w.IsStructural(feet + new int3(0, h, 0))) return true;
            return false;
        }

        public static bool IsWalkable(ref VoxelReader w, int3 feet) => IsStandable(ref w, feet) && !InObject(ref w, feet);

        static bool IsGoal(int3 cell, NativeArray<int3> goals)
        {
            for (int g = 0; g < goals.Length; g++)
                if (goals[g].Equals(cell)) return true;
            return false;
        }

        /// <summary>Walkable, or a goal the villager steps onto although an object is there (a chair,
        /// a bed). Looking backwards from the goals, the start counts too (it may be in a chair).</summary>
        static bool CanEnter(ref VoxelReader w, int3 cell, NativeArray<int3> goals, bool backwards, int3 start)
        {
            if (backwards && cell.Equals(start)) return true;
            if (!IsStandable(ref w, cell)) return false;
            return !InObject(ref w, cell) || IsGoal(cell, goals);
        }

        // ---- one search's memory of cells: each is worked out once, however many neighbours ask.
        // Bits: 1 feet known, 2 standable, 4 in an object; 8 voxel known, 16 blocked (solid or object).

        static byte FeetFlags(ref VoxelReader w, int3 c, ref NativeHashMap<int3, byte> memo)
        {
            memo.TryGetValue(c, out byte f);
            if ((f & 1) != 0) return f;
            f |= 1;
            if (IsStandable(ref w, c)) f |= 2;
            if (InObject(ref w, c)) f |= 4;
            memo[c] = f;
            return f;
        }

        static bool Blocked(ref VoxelReader w, int3 v, ref NativeHashMap<int3, byte> memo)
        {
            memo.TryGetValue(v, out byte f);
            if ((f & 8) == 0)
            {
                f |= 8;
                if (w.IsSolid(v) || w.HasObject(v)) f |= 16;
                memo[v] = f;
            }
            return (f & 16) != 0;
        }

        static bool ClearM(ref VoxelReader w, int3 feet, int cells, ref NativeHashMap<int3, byte> memo)
        {
            if (!memo.IsCreated) return Clear(ref w, feet, cells);
            for (int h = 0; h < cells; h++)
                if (Blocked(ref w, feet + new int3(0, h, 0), ref memo)) return false;
            return true;
        }

        static bool CanEnterM(ref VoxelReader w, int3 cell, NativeArray<int3> goals, bool backwards, int3 start, ref NativeHashMap<int3, byte> memo)
        {
            if (!memo.IsCreated) return CanEnter(ref w, cell, goals, backwards, start);
            if (backwards && cell.Equals(start)) return true;
            byte f = FeetFlags(ref w, cell, ref memo);
            if ((f & 2) == 0) return false;
            return (f & 4) == 0 || IsGoal(cell, goals);
        }

        public static float FloorFactor(ushort floor) => floor switch
        {
            BlockIds.Road or BlockIds.StoneBrick or BlockIds.StoneBrickDark or BlockIds.SandstoneBrick or BlockIds.ClayBrick or BlockIds.Planks or BlockIds.BridgeDeck => FastestFloor,
            // Trilha pisada (H2-2): metade do ganho da estrada (CartRules.TrailFloor).
            BlockIds.Trail => (1f + FastestFloor) * 0.5f,
            BlockIds.Sand or BlockIds.SandDark or BlockIds.Farmland => 1.2f,
            // H4-4: na lama o passo cai a 60% (o passadiço é tábua: como a estrada).
            BlockIds.Mud or BlockIds.CorruptMud => 1f / Hearth.Voxels.SwampRules.MudWalk,
            BlockIds.Boardwalk => FastestFloor,
            _ => 1f,
        };

        /// <summary>H4-4: o passo dentro da célula dos pés (o chão já contado): água de 1 bloco sobre a
        /// lama do pântano, ×0,5; a teia, ×0,3. 1 fora disso.</summary>
        public static float CellFactor(ref VoxelReader w, int3 feet, ushort floor)
        {
            if (w.Block(feet) == BlockIds.Web) return 1f / Hearth.Voxels.SwampRules.WebWalk;
            if ((floor == BlockIds.Mud || floor == BlockIds.CorruptMud) && w.Water(feet) > 0)
                return Hearth.Voxels.SwampRules.MudWalk / Hearth.Voxels.SwampRules.WaterWalk;
            return 1f;
        }

        /// <summary>
        /// The steps out of a feet voxel: the eight columns around (level first, then up or down
        /// one, then two; never squeezing diagonally past a corner), ladders straight up and down,
        /// scaffold columns climbed from their foot to their top and back.
        /// Backwards (looking from the goals for who could reach them) every step that could lead
        /// here is given, and more: every height in a column, ladders and scaffolds both ways. So
        /// if a search backwards runs out of places without meeting the start, the start truly
        /// cannot get there.
        /// </summary>
        public static void Neighbours(ref VoxelReader w, int3 p, ref NativeList<NavStep> result, NativeArray<int3> goals, bool backwards = false, int3 start = default)
        {
            NativeHashMap<int3, byte> none = default;
            Neighbours(ref w, p, ref result, goals, backwards, start, ref none);
        }

        static void Neighbours(ref VoxelReader w, int3 p, ref NativeList<NavStep> result, NativeArray<int3> goals, bool backwards, int3 start, ref NativeHashMap<int3, byte> memo)
            => Neighbours(ref w, p, ref result, goals, backwards, start, ref memo, false);

        /// <summary>The same, remembering cells in `memo` (a search's own) when it is given; with
        /// `terrain`, placed objects are ignored (the islands: only blocks keep people apart).</summary>
        static void Neighbours(ref VoxelReader w, int3 p, ref NativeList<NavStep> result, NativeArray<int3> goals, bool backwards, int3 start, ref NativeHashMap<int3, byte> memo, bool terrain)
        {
            result.Clear();
            for (int s = 0; s < 8; s++)
            {
                int2 d = Step(s);
                bool diagonal = d.x != 0 && d.y != 0;
                for (int k = 0; k <= 2 * MaxClimb; k++)
                {
                    // Try level first, then +1, -1, +2, -2.
                    int dy = k == 0 ? 0 : (k & 1) == 1 ? (k + 1) / 2 : -(k / 2);
                    if (diagonal && dy != 0) continue;
                    var q = new int3(p.x + d.x, p.y + dy, p.z + d.y);
                    if (terrain ? !IsStandable(ref w, q) : !CanEnterM(ref w, q, goals, backwards, start, ref memo)) continue;
                    // Room for the head while stepping up or down.
                    if (dy > 0 && !(terrain ? ClearOfBlocks(ref w, p + new int3(0, Body, 0), dy) : ClearM(ref w, p + new int3(0, Body, 0), dy, ref memo))) continue;
                    if (dy < 0 && !(terrain ? ClearOfBlocks(ref w, q + new int3(0, Body, 0), -dy) : ClearM(ref w, q + new int3(0, Body, 0), -dy, ref memo))) continue;
                    if (diagonal)
                    {
                        if (!(terrain ? ClearOfBlocks(ref w, new int3(p.x + d.x, p.y, p.z), Body) : ClearM(ref w, new int3(p.x + d.x, p.y, p.z), Body, ref memo))) continue;
                        if (!(terrain ? ClearOfBlocks(ref w, new int3(p.x, p.y, p.z + d.y), Body) : ClearM(ref w, new int3(p.x, p.y, p.z + d.y), Body, ref memo))) continue;
                    }
                    result.Add(new NavStep { Cell = q, Cost = (diagonal ? 1.414f : 1f) * FloorFactor(w.Block(q - new int3(0, 1, 0))) + math.abs(dy) * 0.6f });
                    if (!backwards) break;
                }
            }

            // Ladders: straight up and down.
            if (backwards)
            {
                if (IsLadder(ref w, p) || IsLadder(ref w, p - new int3(0, 1, 0))) result.Add(new NavStep { Cell = p - new int3(0, 1, 0), Cost = 1.5f });
                if (IsLadder(ref w, p)) result.Add(new NavStep { Cell = p + new int3(0, 1, 0), Cost = 1.5f });
            }
            else
            {
                if (IsLadder(ref w, p) || IsLadder(ref w, p + new int3(0, 1, 0)))
                {
                    var up = p + new int3(0, 1, 0);
                    if ((terrain ? IsStandable(ref w, up) : IsWalkable(ref w, up)) || (IsLadder(ref w, up) && (terrain ? ClearOfBlocks(ref w, up, Body) : Clear(ref w, up, Body))))
                        result.Add(new NavStep { Cell = up, Cost = 1.5f });
                }
                if (IsLadder(ref w, p - new int3(0, 1, 0)))
                {
                    var down = p - new int3(0, 1, 0);
                    if (terrain ? ClearOfBlocks(ref w, down, Body) : Clear(ref w, down, Body))
                        result.Add(new NavStep { Cell = down, Cost = 1.5f });
                }
            }

            // Scaffolding: from beside a scaffold column at its foot, climb to its top; from its top, climb down.
            for (int s = 0; s < 4; s++)
            {
                int2 d = Step(s);
                var side = new int3(p.x + d.x, p.y, p.z + d.y);
                if (w.Block(side) == BlockIds.Scaffold && (backwards || w.IsSolid(side - new int3(0, 1, 0))))
                {
                    int top = side.y;
                    while (w.Block(new int3(side.x, top + 1, side.z)) == BlockIds.Scaffold) top++;
                    var onTop = new int3(side.x, top + 1, side.z);
                    bool can = terrain ? IsStandable(ref w, onTop) : backwards ? CanEnter(ref w, onTop, goals, true, start) : IsWalkable(ref w, onTop);
                    if (top - side.y >= MaxClimb && can)
                        result.Add(new NavStep { Cell = onTop, Cost = 1f + (top - side.y) * 1.2f });
                }
            }
            if (w.Block(p - new int3(0, 1, 0)) == BlockIds.Scaffold)
            {
                int foot = p.y - 1;
                while (w.Block(new int3(p.x, foot - 1, p.z)) == BlockIds.Scaffold) foot--;
                // A ledge can serve as a landing along the column in either direction.
                int highest = p.y - 1 - MaxClimb;
                if (p.y - foot > MaxClimb)
                {
                    for (int y = foot; y <= highest; y++)
                    for (int s = 0; s < 4; s++)
                    {
                        int2 d = Step(s);
                        var beside = new int3(p.x + d.x, y, p.z + d.y);
                        bool can = terrain ? IsStandable(ref w, beside) : backwards ? CanEnter(ref w, beside, goals, true, start) : IsWalkable(ref w, beside);
                        if (can) result.Add(new NavStep { Cell = beside, Cost = 1f + (p.y - y) * 1.2f });
                    }
                }
            }
        }

        /// <summary>O que falta, no mínimo, até o destino mais perto. Com muitos destinos (os lugares em volta de uma
        /// árvore), até a caixa que os cerca: nunca é mais que a distância a um deles, e a busca vai direto para lá.</summary>
        static float Heuristic(int3 p, NativeArray<int3> goals, in int3 lo, in int3 hi)
        {
            if (goals.Length > 8) return Away(math.max(math.max(lo - p, p - hi), 0));
            float best = float.MaxValue;
            for (int g = 0; g < goals.Length; g++) best = math.min(best, Away(math.abs(goals[g] - p)));
            return best;
        }

        static float Away(int3 d) => math.max(d.x, d.z) + 0.414f * math.min(d.x, d.z) + d.y * 0.6f;

        // ------------------------------------------------------------------ islands

        /// <summary>
        /// One subchunk column of ground for the islands: its standing cells (one pass down each
        /// column, then the exact check), flood-filled into regions by the terrain-only steps
        /// both ways (every cell it reaches and every cell that reaches it), and the steps that
        /// leave the column (to join regions across columns).
        /// </summary>
        [BurstCompile(DisableSafetyChecks = true)]
        public static void FloodColumn(ref VoxelReader w, in int2 column, in int2 size, int lowest, int highest,
            ref NativeList<int3> cells, ref NativeList<int> region, ref NativeList<int3> linkFrom, ref NativeList<int3> linkTo,
            ref NativeHashMap<int3, int> index, ref NativeList<NavStep> steps, ref NativeList<int> queue, out int regions)
        {
            cells.Clear(); region.Clear(); linkFrom.Clear(); linkTo.Clear(); index.Clear(); queue.Clear();
            regions = 0;
            int x0 = column.x * size.x, z0 = column.y * size.y;
            for (int z = 0; z < size.y; z++)
            for (int x = 0; x < size.x; x++)
            {
                // Down the column: a cell over something solid with room above, or by a ladder. Each block is
                // read once: the one below is the next one's own.
                int air = Body; // above the loaded part counts as open
                ushort block = w.Block(new int3(x0 + x, highest + Body, z0 + z));
                for (int y = highest + Body; y >= lowest; y--)
                {
                    var c = new int3(x0 + x, y, z0 + z);
                    ushort below = w.Block(c - new int3(0, 1, 0));
                    bool solid = w.IsSolidBlock(block);
                    if (y <= highest && (block == BlockIds.Ladder || (!solid && air >= Body - 1 && (below == BlockIds.Ladder || w.IsSolidBlock(below))))
                        && IsStandable(ref w, c) && index.TryAdd(c, cells.Length))
                    {
                        cells.Add(c);
                        region.Add(-1);
                    }
                    air = solid ? 0 : air + 1;
                    block = below;
                }
            }
            NativeArray<int3> none = default;
            NativeHashMap<int3, byte> noMemo = default;
            int3 nowhere = new int3(int.MinValue);
            for (int i = 0; i < cells.Length; i++)
            {
                if (region[i] >= 0) continue;
                int r = regions++;
                region[i] = r;
                queue.Clear();
                queue.Add(i);
                for (int head = 0; head < queue.Length; head++)
                {
                    int3 c = cells[queue[head]];
                    for (int pass = 0; pass < 2; pass++)
                    {
                        Neighbours(ref w, c, ref steps, none, pass == 1, nowhere, ref noMemo, true);
                        for (int s = 0; s < steps.Length; s++)
                        {
                            int3 n = steps[s].Cell;
                            if (index.TryGetValue(n, out int j))
                            {
                                if (region[j] < 0) { region[j] = r; queue.Add(j); }
                            }
                            else if ((n.x < x0 || n.x >= x0 + size.x || n.z < z0 || n.z >= z0 + size.y) && !LinkedBefore(ref linkFrom, ref linkTo, c, n))
                            {
                                linkFrom.Add(c);
                                linkTo.Add(n);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>The same step out was noted a moment ago (the two passes find it twice): the
        /// last few are enough to look at, as a cell's steps come together.</summary>
        static bool LinkedBefore(ref NativeList<int3> from, ref NativeList<int3> to, int3 c, int3 n)
        {
            for (int k = from.Length - 1; k >= 0 && k >= from.Length - 24; k--)
                if (from[k].Equals(c) && to[k].Equals(n)) return true;
            return false;
        }

        static int Find(ref NativeHashMap<int, int> parent, int a)
        {
            int root = a;
            while (parent.TryGetValue(root, out int p) && p != root) root = p;
            while (parent.TryGetValue(a, out int p) && p != root) { parent[a] = root; a = p; }
            return root;
        }

        /// <summary>The column a region number belongs to (see NavIslands.RegionBase).</summary>
        public static int2 RegionColumn(int region)
        {
            int c = region / 4096;
            return new int2(c & 1023, (c >> 10) & 1023);
        }

        /// <summary>
        /// A column was labelled again: its old region edges go, and the edges between its new
        /// regions and the neighbours' are worked out from the steps out of it and the
        /// neighbours' steps into it (each pair of regions once).
        /// </summary>
        [BurstCompile(DisableSafetyChecks = true)]
        public static void LinkColumn(ref NativeHashMap<int3, int> cellRegion, ref NativeParallelMultiHashMap<int2, int3x2> columnLinks,
            in int2 column, ref NativeParallelHashSet<int2> edges)
        {
            using (var all = edges.ToNativeArray(Allocator.Temp))
                foreach (int2 e in all)
                    if (RegionColumn(e.x).Equals(column) || RegionColumn(e.y).Equals(column)) edges.Remove(e);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int2 from = column + new int2(dx, dz);
                if (!columnLinks.TryGetFirstValue(from, out int3x2 link, out var it)) continue;
                do
                {
                    if (!cellRegion.TryGetValue(link.c0, out int a) || !cellRegion.TryGetValue(link.c1, out int b) || a == b) continue;
                    // From the column itself every step out; from a neighbour only its steps into the column.
                    if (!(dx == 0 && dz == 0) && !RegionColumn(b).Equals(column)) continue;
                    edges.Add(new int2(math.min(a, b), math.max(a, b)));
                }
                while (columnLinks.TryGetNextValue(out link, ref it));
            }
        }

        /// <summary>The islands: every region joined along the region edges (union-find), each
        /// given its island's number.</summary>
        [BurstCompile(DisableSafetyChecks = true)]
        public static void LabelIslands(ref NativeList<int> regions, ref NativeParallelHashSet<int2> edges, ref NativeHashMap<int, int> island)
        {
            island.Clear();
            for (int i = 0; i < regions.Length; i++) island.TryAdd(regions[i], regions[i]);
            using (var all = edges.ToNativeArray(Allocator.Temp))
                foreach (int2 e in all)
                {
                    if (!island.ContainsKey(e.x) || !island.ContainsKey(e.y)) continue;
                    int ra = Find(ref island, e.x), rb = Find(ref island, e.y);
                    if (ra != rb) island[math.max(ra, rb)] = math.min(ra, rb);
                }
            for (int i = 0; i < regions.Length; i++) island[regions[i]] = Find(ref island, regions[i]);
        }

        // ------------------------------------------------------------------ the search

        static void Push(ref NativeList<Open> heap, Open item)
        {
            heap.Add(item);
            int i = heap.Length - 1;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (heap[parent].F <= item.F) break;
                heap[i] = heap[parent];
                i = parent;
            }
            heap[i] = item;
        }

        static Open Pop(ref NativeList<Open> heap)
        {
            Open top = heap[0];
            Open last = heap[heap.Length - 1];
            heap.RemoveAt(heap.Length - 1);
            if (heap.Length == 0) return top;
            int i = 0;
            while (true)
            {
                int child = 2 * i + 1;
                if (child >= heap.Length) break;
                if (child + 1 < heap.Length && heap[child + 1].F < heap[child].F) child++;
                if (heap[child].F >= last.F) break;
                heap[i] = heap[child];
                i = child;
            }
            heap[i] = last;
            return top;
        }

        static bool CouldStandOn(ref VoxelReader w, int3 goal) =>
            IsStandable(ref w, goal) || IsLadder(ref w, goal) || IsLadder(ref w, goal - new int3(0, 1, 0));

        /// <summary>
        /// Um passo da busca de trás para a frente, a partir dos destinos. Ela anda junto com a da frente e serve só
        /// para dizer "não há caminho": se acaba o que ver sem encostar no que a da frente já viu, os destinos estão
        /// num bolsão fechado (um telhado sem subida, minério dentro da rocha). Encostou: dali o bolsão não é fechado
        /// (todo passo da frente também é dado para trás), e ela para.
        /// </summary>
        static void LookBack(ref VoxelReader w, int3 start, NativeArray<int3> goals, ref NativeList<NavStep> steps,
            ref NativeHashSet<int3> seen, ref NativeList<int3> queue, ref int head, ref NativeHashMap<int3, byte> memo,
            ref NativeHashMap<int3, Node> nodes, ref bool looking)
        {
            int3 c = queue[head++];
            Neighbours(ref w, c, ref steps, goals, true, start, ref memo);
            for (int i = 0; i < steps.Length; i++)
            {
                int3 n = steps[i].Cell;
                if (nodes.ContainsKey(n)) { looking = false; return; }
                if (seen.Add(n)) queue.Add(n);
            }
        }

        /// <summary>
        /// A* from a feet voxel to the nearest of the goals (the path leaves out the start and ends
        /// on a goal). 1 if found, 0 if not within maxExpansions. A queued place that a cheaper way
        /// has reached since is skipped, not searched again. Alongside it, a look backwards from the
        /// goals (LookBack): two places for each of the search's while it is short, up to `probe`, then
        /// one for every four, so a "no" costs about the smaller of the two sides and a "yes" little more
        /// than itself.
        /// `capped` says the search stopped at the budget (rather than running out of places).
        /// </summary>
        [BurstCompile(DisableSafetyChecks = true)] // plain lists walked by index; checks only slow the editor
        public static int Search(ref VoxelReader w, in int3 start, ref NativeList<int3> goalList, ref NativeList<int3> path,
            ref NativeHashMap<int3, Node> nodes, ref NativeList<Open> heap, ref NativeList<NavStep> steps,
            ref NativeHashSet<int3> seen, ref NativeList<int3> queue, ref NativeHashMap<int3, byte> memo, int maxExpansions, int probe,
            out int expansions, out int capped)
        {
            path.Clear();
            expansions = 0;
            capped = 0;
            NativeArray<int3> goals = goalList.AsArray();
            if (goals.Length == 0) return 0;
            for (int g = 0; g < goals.Length; g++)
                if (goals[g].Equals(start)) return 1;
            // Um destino que virou parede, ou perdeu o chão, não se alcança: sem nenhum que preste, nem se procura.
            bool any = false;
            for (int g = 0; g < goals.Length && !any; g++) any = CouldStandOn(ref w, goals[g]);
            if (!any) return 0;

            int looked = 0;
            bool looking = probe > 0;
            memo.Clear();
            seen.Clear();
            queue.Clear();
            if (looking)
                for (int g = 0; g < goals.Length; g++)
                    if (seen.Add(goals[g])) queue.Add(goals[g]);

            int3 lo = goals[0], hi = lo;
            for (int g = 1; g < goals.Length; g++) { lo = math.min(lo, goals[g]); hi = math.max(hi, goals[g]); }
            nodes.Clear();
            heap.Clear();
            nodes[start] = new Node { G = 0f, Came = start };
            float weight = w.Roads ? FastestFloor : 1f;
            Push(ref heap, new Open { F = Heuristic(start, goals, lo, hi) * weight, G = 0f, Cell = start });
            int n = 0;
            while (heap.Length > 0)
            {
                if (n >= maxExpansions) { capped = 1; break; }
                while (looking && looked < math.min(2 * n + 2, probe + n / 4))
                {
                    if (looked == queue.Length) { expansions = n + looked; return 0; } // viu o bolsão inteiro
                    LookBack(ref w, start, goals, ref steps, ref seen, ref queue, ref looked, ref memo, ref nodes, ref looking);
                }
                Open top = Pop(ref heap);
                Node here = nodes[top.Cell];
                if (top.G > here.G) continue; // a cheaper way here was found after this was queued
                n++;
                if (IsGoal(top.Cell, goals))
                {
                    int3 c = top.Cell;
                    while (!c.Equals(start))
                    {
                        path.Add(c);
                        c = nodes[c].Came;
                    }
                    for (int i = 0, j = path.Length - 1; i < j; i++, j--)
                    {
                        int3 swap = path[i];
                        path[i] = path[j];
                        path[j] = swap;
                    }
                    expansions = n + looked;
                    return 1;
                }
                Neighbours(ref w, top.Cell, ref steps, goals, false, default, ref memo);
                for (int i = 0; i < steps.Length; i++)
                {
                    NavStep s = steps[i];
                    float cost = here.G + s.Cost;
                    if (nodes.TryGetValue(s.Cell, out Node known) && known.G <= cost) continue;
                    nodes[s.Cell] = new Node { G = cost, Came = top.Cell };
                    if (looking && seen.Contains(s.Cell)) looking = false;
                    Push(ref heap, new Open { F = cost + Heuristic(s.Cell, goals, lo, hi) * weight, G = cost, Cell = s.Cell });
                }
            }
            expansions = n + looked;
            return 0;
        }
    }
}
