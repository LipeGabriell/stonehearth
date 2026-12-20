using System.Collections.Generic;
using System.Text;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>What one route search on foot did (measures, BASE-2): found or not, and why.</summary>
    public struct RouteProbe
    {
        public bool Found;
        /// <summary>Route cells when found; cells of the route found too long for one (TooLong).</summary>
        public int Length;
        public int Expanded;
        /// <summary>CartRouteJob.StartFails, EndFails, Exhausted, OutOfBudget, TooLong (0 when found).</summary>
        public int Reason;
        /// <summary>The cell reached nearest the end, and how far it was from it (blocks, across).</summary>
        public int3 Nearest;
        public float Left;
        public double Milliseconds;
        /// <summary>What lies just past the nearest cell towards the end, side by side.</summary>
        public string Frontier;

        public string Why => Found ? "achou" :
            (Reason & CartRouteJob.StartFails) != 0 ? "início não fica de pé" :
            (Reason & CartRouteJob.EndFails) != 0 ? "destino não fica de pé" :
            (Reason & CartRouteJob.TooLong) != 0 ? $"rota maior que {CartRouteJob.MaxRoute} células ({Length})" :
            (Reason & CartRouteJob.OutOfBudget) != 0 ? "estourou o teto de nós" :
            (Reason & CartRouteJob.Exhausted) != 0 ? "esgotou o alcançável" : "?";
    }

    public partial class TravelSystem
    {
        /// <summary>The budget measured before 19/12 (CartRouteJob's for walks and legs), for comparison.</summary>
        public static int WalkBudget => 60000;

        /// <summary>
        /// One search on foot, measured (BASE-2 measures): without new ladders, or with them (within
        /// LadderDetour times the distance), with a budget of cells to expand (0: the usual).
        /// </summary>
        public RouteProbe Probe(int3 from, int3 to, bool ladders, int budget, List<int3> route)
        {
            var probe = new RouteProbe();
            route.Clear();
            if (!CanPlan) return probe;
            EntityManager.CompleteAllTrackedJobs();
            CartSurface surface = Surface();
            int most = ladders ? (int)math.ceil(TravelRules.LadderDetour * math.distance((float2)from.xz, (float2)to.xz)) + 1 : 0;
            var requests = new NativeArray<CartRouteRequest>(1, Allocator.TempJob);
            requests[0] = new CartRouteRequest { Start = from, End = to, Walk = true, Ladders = ladders, MostSteps = most, Budget = budget, Diagnose = true };
            using var paths = new NativeArray<int3>(CartRouteJob.MaxRoute, Allocator.TempJob);
            using var lengths = new NativeArray<int>(1, Allocator.TempJob);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            new CartRouteJob { Surface = surface, Requests = requests, Paths = paths, Lengths = lengths }.Schedule(1, 1).Complete();
            probe.Milliseconds = clock.Elapsed.TotalMilliseconds;
            requests.Dispose();
            probe.Found = lengths[0] > 0;
            if (probe.Found)
            {
                probe.Length = lengths[0];
                for (int i = 0; i < lengths[0]; i++) route.Add(paths[i]);
                return probe;
            }
            int3 tail = paths[CartRouteJob.MaxRoute - 1];
            probe.Expanded = tail.x;
            probe.Reason = tail.y;
            probe.Length = tail.z;
            probe.Nearest = paths[CartRouteJob.MaxRoute - 2];
            probe.Left = math.distance((float2)probe.Nearest.xz, (float2)to.xz);
            probe.Frontier = Frontier(surface, probe.Nearest, to);
            return probe;
        }

        /// <summary>What lies one step past a cell, on each side that leads nearer the end: the
        /// world's edge; loaded or not; the ground's height (generated top) and the step to it;
        /// water and its depth; the height a step or a ladder would reach.</summary>
        string Frontier(CartSurface surface, int3 at, int3 end)
        {
            var text = new StringBuilder();
            int2 extent = surface.Config.WorldSizeInColumns * surface.Config.SubchunkSize.xz;
            TerrainContext context = TerrainContext.For(surface.Config.Seed, surface.Map);
            int here = math.csum(math.abs(at.xz - end.xz));
            for (int d = 0; d < 4; d++)
            {
                int2 step = d == 0 ? new int2(1, 0) : d == 1 ? new int2(-1, 0) : d == 2 ? new int2(0, 1) : new int2(0, -1);
                int2 xz = at.xz + step;
                if (math.csum(math.abs(xz - end.xz)) >= here) continue;
                if (text.Length > 0) text.Append("; ");
                text.Append(step.x != 0 ? (step.x > 0 ? "+x" : "-x") : (step.y > 0 ? "+z" : "-z")).Append(": ");
                if (math.any(xz < 0) || math.any(xz >= extent)) { text.Append("borda do mundo"); continue; }
                TerrainColumn column = TerrainGenerator.Column(xz.x, xz.y, context);
                bool loaded = surface.Loaded.ContainsKey(VoxelMath.WorldToSubchunk(new int3(xz.x, at.y, xz.y), surface.Config.SubchunkSize));
                int rise = column.Surface + 1 - at.y;
                text.Append(loaded ? "carregado" : "não carregado").Append($", chão gerado {column.Surface + 1} (degrau {rise:+0;-0;0})");
                if (column.HasWater) text.Append($", água {column.WaterTop - column.Surface} de fundo");
                if (column.HasCave) text.Append(", caverna");
                if (math.abs(rise) > TravelRules.MostLadder) text.Append($", paredão acima de {TravelRules.MostLadder}");
                int foot = surface.FootHeight(xz, at.y, column);
                int ladder = surface.LadderHeight(xz, at.y, column);
                text.Append(foot == CartSurface.Blocked ? ", sem degrau" : $", degrau até {foot}");
                if (foot != CartSurface.Blocked && !surface.FootStep(at, new int3(xz.x, foot, xz.y))) text.Append(" (sem folga)");
                if (ladder != CartSurface.Blocked)
                {
                    int blocks = surface.LadderBlocks(at, new int3(xz.x, ladder, xz.y));
                    text.Append(blocks < 0 ? $", escada até {ladder} sem espaço" : $", escada até {ladder} ({blocks} blocos)");
                }
                else text.Append(", sem escada");
            }
            return text.Length == 0 ? "nenhum lado mais perto" : text.ToString();
        }
    }
}
