using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// The automatic search for a village's spot (tests and demos; the player chooses their own):
    /// near the middle of the world, the dry, flat temperate spot with the most trees around but
    /// none on it, away from cliffs. Every candidate is scored at once, in parallel under Burst,
    /// over a feature table made for the area (asked one by one on the main thread, the same
    /// search took three minutes).
    /// </summary>
    public static class HomeSearch
    {
        public const int Reach = 160, Step = 16;

        /// <summary>The spot (x, z): round the middle of the world, or of its cradle (BASE-4).</summary>
        public static int2 Find(int2 worldSize, in TerrainContext ctx)
        {
            int2 middle = worldSize / 2;
            if (WorldPlan.TryFind(ctx.Map.Plan, PlaceKind.Cradle, out PlanPlace cradle)) middle = (int2)math.round(cradle.Centre);
            int side = 2 * Reach / Step + 1, count = side * side;
            var spots = new NativeArray<int2>(count, Allocator.TempJob);
            var scores = new NativeArray<float>(count, Allocator.TempJob);
            for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
                spots[z * side + x] = middle + new int2(x * Step - Reach, z * Step - Reach);
            // Room round the candidates for what scoring looks at: 12 columns of flat ground, 7
            // grid cells of trees, and each tree's own questions about its ground.
            int margin = 12 + 8 * Flora.Grid + Flora.LookAround;
            TerrainContext sites = ctx.WithSites(middle - Reach - margin, middle + Reach + margin, Allocator.TempJob);
            new ScoreJob { Context = sites, Middle = middle, Spots = spots, Scores = scores }.Schedule(count, 4).Complete();
            int2 best = middle;
            float bestScore = float.MinValue;
            for (int i = 0; i < count; i++)
                if (scores[i] > bestScore) { bestScore = scores[i]; best = spots[i]; }
            best = Nudge(best, sites);
            sites.Sites.Dispose();
            spots.Dispose();
            scores.Dispose();
            return best;
        }

        [BurstCompile]
        struct ScoreJob : IJobParallelFor
        {
            [ReadOnly] public TerrainContext Context;
            public int2 Middle;
            [ReadOnly] public NativeArray<int2> Spots;
            [WriteOnly] public NativeArray<float> Scores;

            public void Execute(int i) => Scores[i] = Score(Spots[i], Middle, Context, out float s) ? s : float.MinValue;
        }

        /// <summary>How good a spot is: flat dry ground round it, woods around (not too close).</summary>
        public static bool Score(int2 p, int2 middle, in TerrainContext ctx, out float score)
        {
            score = 0f;
            TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
            if (c.HasWater || c.Rocky || c.Biome == Biome.Desert || c.Surface < WorldMap.SeaLevel + 2) return false;
            int flat = 0, trees = 0, close = 0;
            for (int sz = -12; sz <= 12; sz += 4)
            for (int sx = -12; sx <= 12; sx += 4)
            {
                TerrainColumn n = TerrainGenerator.Column(p.x + sx, p.y + sz, ctx);
                if (n.Surface == c.Surface && !n.HasWater) flat++;
            }
            if (flat < 40) return false; // at least most of the 7x7 samples flat
            // A clearing for the village with woods around it.
            for (int cz = -7; cz <= 7; cz++)
            for (int cx = -7; cx <= 7; cx++)
            {
                if (!Flora.TryTreeAlone(new int2(p.x / Flora.Grid + cx, p.y / Flora.Grid + cz), ctx, out _)) continue;
                if (math.max(math.abs(cx), math.abs(cz)) <= 3) close++;
                else trees++;
            }
            score = flat * 3f + math.min(trees, 25) - close * 4f - math.length((float2)(p - middle)) * 0.02f;
            return true;
        }

        /// <summary>Nudge onto a voxel without a tree or bush.</summary>
        static int2 Nudge(int2 best, in TerrainContext ctx)
        {
            for (int r = 0; r < 12; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int2 q = best + new int2(dx, dz);
                if (!Flora.TryTreeAlone(q / Flora.Grid, ctx, out TreeSite t) || math.cmax(math.abs(t.Base.xz - q)) > Flora.CrownRadius + 2)
                    return q;
            }
            return best;
        }
    }
}
