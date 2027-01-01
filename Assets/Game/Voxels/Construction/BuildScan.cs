using Hearth.Village;
using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels.Construction
{
    /// <summary>Uma obra em números: o que falta, na etapa mais cedo por fazer.</summary>
    public struct SiteCount
    {
        public int Remaining;
        public BuildStage Stage;
        /// <summary>Quantos faltam nessa etapa.</summary>
        public int InStage;
        /// <summary>A altura do bloco mais alto por fazer.</summary>
        public int Top;
        /// <summary>A caixa do plano inteiro, feito ou não.</summary>
        public int3 Lo, Hi;
        /// <summary>Degraus de escada por pôr (um número: o Burst não deixa passar bool daqui para fora).</summary>
        public int Ladders;
    }

    /// <summary>
    /// As varreduras de bloco que a escolha de obra, o andaime e a revelação de caverna repetem centenas de
    /// vezes, compiladas pelo Burst. Cada uma dá exatamente a resposta, e na mesma ordem, da conta comum.
    /// </summary>
    [BurstCompile]
    public static class BuildScan
    {
        /// <summary>De onde, de pé, se alcança um bloco (ConstructionSystem.StandSpots, sem edições por vir).</summary>
        [BurstCompile(DisableSafetyChecks = true)]
        public static void StandSpots(ref VoxelReader w, ref NativeHashMap<int3, BuildStage> plan, in int3 target, ref NativeList<int3> spots)
        {
            spots.Clear();
            AddStandSpots(ref w, ref plan, target, ref spots);
        }

        static void AddStandSpots(ref VoxelReader w, ref NativeHashMap<int3, BuildStage> plan, int3 target, ref NativeList<int3> spots)
        {
            if (w.Block(target + new int3(0, 1, 0)) == BlockIds.Ladder) spots.Add(target + new int3(0, 1, 0));
            const int r = CharacterScale.ReachRadius;
            bool planned = plan.IsCreated;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            for (int feet = target.y + 1; feet >= target.y - CharacterScale.Reach; feet--)
            {
                if (dx == 0 && dz == 0 && target.y >= feet - 1 && target.y < feet + CharacterScale.BodyCells) continue;
                var at = new int3(target.x + dx, feet, target.z + dz);
                int3 under = at - new int3(0, 1, 0);
                if (!w.IsSolid(under)) continue;
                if (planned && plan.TryGetValue(under, out BuildStage stage) && (stage == BuildStage.Walls || stage == BuildStage.Mechanisms)) continue;
                bool clear = true;
                for (int h = 0; h < CharacterScale.BodyCells && clear; h++) clear = !w.IsSolid(at + new int3(0, h, 0));
                if (clear) spots.Add(at);
            }
        }

        /// <summary>
        /// Os próximos blocos da etapa que dá para pôr agora, a partir da tarefa <paramref name="next"/>: ainda por fazer,
        /// com apoio, fora de tronco de árvore e com onde ficar de pé. Os lugares de todos vão juntos em
        /// <paramref name="spots"/>, e <paramref name="ends"/> diz onde acaba a parte de cada um.
        /// </summary>
        [BurstCompile(DisableSafetyChecks = true)]
        public static void FindOpen(ref VoxelReader w, ref NativeHashMap<int3, BuildStage> plan, ref NativeArray<BuildTask> tasks, byte stage, byte digging, int max,
            ref int next, ref int tree, ref int aloft, ref NativeList<int> found, ref NativeList<int> ends, ref NativeList<int3> spots)
        {
            found.Clear();
            ends.Clear();
            spots.Clear();
            for (; next < tasks.Length && found.Length < max; next++)
            {
                BuildTask task = tasks[next];
                if (task.Done || (byte)task.Stage != stage) continue;
                ushort here = w.Block(task.Voxel);
                if (Satisfied(ref w, task, here, digging != 0)) continue;
                // A standing trunk is not built over: the woodcutter fells the tree first (its
                // leaves and fruit may be built over: they go when it falls, the building stays).
                if (task.Block != BlockIds.Air && here == BlockIds.Log) { tree = next; continue; }
                if (task.Block != BlockIds.Air && !Supported(ref w, task.Voxel, task.Block)) continue;
                int before = spots.Length;
                AddStandSpots(ref w, ref plan, task.Voxel, ref spots);
                if (spots.Length == before) { if (aloft < 0) aloft = next; continue; }
                found.Add(next);
                ends.Add(spots.Length);
            }
        }

        static bool Supported(ref VoxelReader w, int3 voxel, ushort block)
        {
            // A ladder stands on the rung below it or hangs from the one above (built down into a pit).
            if (block == BlockIds.Ladder && (w.Block(voxel - new int3(0, 1, 0)) == BlockIds.Ladder || w.Block(voxel + new int3(0, 1, 0)) == BlockIds.Ladder)) return true;
            return w.IsStructural(voxel - new int3(0, 1, 0)) || w.IsStructural(voxel + new int3(1, 0, 0)) || w.IsStructural(voxel - new int3(1, 0, 0))
                || w.IsStructural(voxel + new int3(0, 0, 1)) || w.IsStructural(voxel - new int3(0, 0, 1)) || w.IsStructural(voxel + new int3(0, 1, 0));
        }

        [BurstCompile(DisableSafetyChecks = true)]
        public static void Count(ref NativeArray<BuildTask> tasks, out SiteCount count)
        {
            count = new SiteCount { Top = int.MinValue, Stage = BuildStage.Roof };
            if (tasks.Length == 0) return;
            count.Lo = count.Hi = tasks[0].Voxel;
            for (int i = 0; i < tasks.Length; i++)
            {
                BuildTask t = tasks[i];
                count.Lo = math.min(count.Lo, t.Voxel);
                count.Hi = math.max(count.Hi, t.Voxel);
                if (t.Done) continue;
                count.Remaining++;
                count.Top = math.max(count.Top, t.Voxel.y);
                if (t.Block == BlockIds.Ladder) count.Ladders++;
                if (t.Stage < count.Stage) { count.Stage = t.Stage; count.InStage = 0; }
                if (t.Stage == count.Stage) count.InStage++;
            }
        }

        /// <summary>O plano contra o mundo, tarefa por tarefa; <paramref name="changed"/>: quantas mudaram.</summary>
        [BurstCompile(DisableSafetyChecks = true)]
        public static void Check(ref VoxelReader w, ref NativeArray<BuildTask> tasks, byte digging, out int changed)
        {
            changed = 0;
            for (int i = 0; i < tasks.Length; i++)
            {
                BuildTask t = tasks[i];
                if (!Recheck(ref w, ref t, w.Block(t.Voxel), digging != 0)) continue;
                tasks[i] = t;
                changed++;
            }
        }

        /// <summary>Uma tarefa contra o bloco que está lá; verdadeiro se ela mudou.</summary>
        internal static bool Recheck(ref VoxelReader w, ref BuildTask t, ushort here, bool digging)
        {
            bool satisfied = Satisfied(ref w, t, here, digging);
            if (satisfied == t.Done) return false;
            // A block it laid (or found there) is gone: a tree it counted on was felled, someone dug it
            // out. It is work to do again, or what stands on it would wait for support for ever.
            if (t.Done && (t.Block == BlockIds.Air || !w.IsLoaded(t.Voxel))) return false;
            t.Done = satisfied;
            return true;
        }

        /// <summary>O bloco que está lá já serve para a tarefa?</summary>
        internal static bool Satisfied(ref VoxelReader w, in BuildTask task, ushort here, bool digging)
        {
            bool solid = w.IsSolidBlock(here);
            if (task.Block == BlockIds.Air)
                return (!solid && here != BlockIds.Ladder) || (!digging && task.Stage == BuildStage.Foundation && !ConstructionApi.Diggable(here));
            return here == task.Block || (solid && here != BlockIds.Scaffold && !ConstructionApi.Diggable(here)
                && !ConstructionSystem.Resurfaces(task.Block) && !ConstructionSystem.IsTreeBlock(here));
        }

        /// <summary>As células que se alcançam a pé a partir de algumas, das mais perto às mais longe (Nav.Flood).</summary>
        [BurstCompile(DisableSafetyChecks = true)]
        public static void Flood(ref VoxelReader w, ref NativeList<int3> starts, int max, ref NativeList<int3> region)
        {
            region.Clear();
            using var seen = new NativeHashSet<int3>(max * 4, Allocator.Temp);
            var queue = new NativeList<int3>(max * 4, Allocator.Temp);
            var steps = new NativeList<NavStep>(64, Allocator.Temp);
            var goals = new NativeArray<int3>(0, Allocator.Temp);
            for (int i = 0; i < starts.Length; i++) if (seen.Add(starts[i])) queue.Add(starts[i]);
            for (int next = 0; next < queue.Length && region.Length < max; next++)
            {
                int3 p = queue[next];
                region.Add(p);
                NavCore.Neighbours(ref w, p, ref steps, goals);
                for (int i = 0; i < steps.Length; i++) if (seen.Add(steps[i].Cell)) queue.Add(steps[i].Cell);
            }
            queue.Dispose();
            steps.Dispose();
            goals.Dispose();
        }

        /// <summary>As regiões que se veem de um ponto, andando pelo vazio até tantos passos (Exploration.Reveal).</summary>
        [BurstCompile(DisableSafetyChecks = true)]
        public static void SeenRegions(ref VoxelReader w, in int3 from, int sight, ref NativeHashSet<int3> regions)
        {
            regions.Clear();
            var seen = new NativeHashSet<int3>(1024, Allocator.Temp);
            var cells = new NativeList<int3>(1024, Allocator.Temp);
            var depth = new NativeList<int>(1024, Allocator.Temp);
            seen.Add(from);
            cells.Add(from);
            depth.Add(0);
            for (int next = 0; next < cells.Length; next++)
            {
                int3 cell = cells[next];
                regions.Add(Exploration.RegionOf(cell));
                if (depth[next] >= sight) continue;
                for (int k = 0; k < 6; k++)
                {
                    int3 n = cell + Exploration.Neighbour(k);
                    if (!seen.Add(n) || !w.IsLoaded(n)) continue;
                    if (w.IsSolidBlock(w.Block(n))) { regions.Add(Exploration.RegionOf(n)); continue; } // the wall itself is seen
                    cells.Add(n);
                    depth.Add(depth[next] + 1);
                }
            }
            seen.Dispose();
            cells.Dispose();
            depth.Dispose();
        }
    }
}
