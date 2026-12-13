using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// Damming a river. The rivers' water is generated still (no current is simulated); what a dam
    /// changes is worked out where it happens: when an edit closes a river's channel from bank to
    /// bank at its water's level, a spring rises upstream at the dam's crest, the river arriving:
    /// its water falls into the bed, fills it and climbs to the crest, spreading over whatever lies
    /// lower (a reservoir). Dug open again, the spring goes and the water held runs off.
    /// A block that does not close the channel (a pier) changes nothing.
    /// </summary>
    public static class RiverDams
    {
        /// <summary>Units a dam's spring adds a step: six voxels' worth a second at 8 steps.</summary>
        public const byte Inflow = 48;

        /// <summary>Tests: what the last edits made of it.</summary>
        public static string Last = "";
        static void Note(int3 v, string what) => Last = $"{v}: {what}";

        static bool FindSpring(float2 at, float2 up, int top, in TerrainContext ctx, out int2 spot, out TerrainColumn source)
        {
            spot = default;
            source = default;
            var seen = new NativeHashSet<int2>(128, Allocator.Temp);
            var queue = new NativeQueue<int2>(Allocator.Temp);
            for (int s = -3; s <= 3; s++)
            {
                var start = (int2)math.floor(at - up * 2f + new float2(-up.y, up.x) * s);
                if (seen.Add(start)) queue.Enqueue(start);
            }
            bool found = false;
            int looked = 0;
            while (queue.TryDequeue(out int2 c) && !found && looked++ < 400)
            {
                TerrainColumn qc = TerrainGenerator.Column(c.x, c.y, ctx);
                if (!qc.HasWater || qc.WaterTop < top || qc.WaterTop > top + 14) continue;
                // Only on this side of the dam.
                if (math.dot(new float2(c) + 0.5f - at, up) > -1f) continue;
                if (math.distance(new float2(c) + 0.5f, at) >= 8f) { spot = c; source = qc; found = true; break; }
                for (int d = 0; d < 4; d++)
                {
                    int2 n = c + (d == 0 ? new int2(1, 0) : d == 1 ? new int2(-1, 0) : d == 2 ? new int2(0, 1) : new int2(0, -1));
                    if (seen.Add(n)) queue.Enqueue(n);
                }
            }
            seen.Dispose();
            queue.Dispose();
            return found;
        }

        public static void AfterEdit(EntityManager em, int3 v, ushort block, NativeList<WaterSpring> springs, NativeParallelHashSet<int3> active)
        {
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData)))
                if (q.IsEmpty) return;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            ref readonly WorldMap map = ref ctx.Map;
            float2 at = new float2(v.x, v.z) + 0.5f;
            // The river here: the nearest segment whose water reaches the voxel.
            int river = -1;
            float nearest = float.MaxValue;
            int2 cell = WorldMap.CellOf(at);
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int2 c = cell + new int2(dx, dz);
                if (!map.InBounds(c)) continue;
                int i = map.Index(c);
                if (!map.IsRiver(i)) continue;
                TerrainGenerator.RiverSegment(map, i, ctx.SeedOffset, out float2 a, out float2 b);
                float2 ab = b - a;
                float t = math.saturate(math.dot(at - a, ab) / math.max(math.lengthsq(ab), 1e-4f));
                float d = math.distance(at, a + ab * t);
                if (d < map.RiverHalfWidth(i) + 2.5f && d < nearest) { nearest = d; river = i; }
            }
            if (river < 0) { Note(v, "no river"); return; }
            TerrainColumn here = TerrainGenerator.Column(v.x, v.z, ctx);
            if (!here.HasWater || here.WaterTop <= WorldMap.SeaWaterTop) { Note(v, "no river water here"); return; }
            int top = here.WaterTop;
            if (v.y <= here.Surface || v.y > top + 12) return;

            TerrainGenerator.RiverSegment(map, river, ctx.SeedOffset, out float2 sa, out float2 sb);
            float2 dir = math.normalizesafe(sb - sa), side = new float2(-dir.y, dir.x);
            // Across the channel: every column of the river's water closed at its surface?
            VoxelReader reader = VoxelReader.Create(em);
            bool closed = true;
            int crest = int.MaxValue, wet = 0;
            for (int s = -10; s <= 10 && closed; s++)
            {
                var q = (int2)math.floor(at + side * s);
                TerrainColumn qc = TerrainGenerator.Column(q.x, q.y, ctx);
                if (!qc.HasWater || qc.WaterTop != top) continue; // a bank
                wet++;
                var surface = new int3(q.x, top, q.y);
                if (!reader.IsLoaded(surface) || !reader.IsSolid(surface)) { closed = false; break; }
                int y = top;
                while (y < top + 16 && reader.IsSolid(new int3(q.x, y + 1, q.y))) y++;
                crest = math.min(crest, y);
            }

            // The spring: following the water from the dam (through the columns of the river's
            // water, its own level or higher), upstream first, the first column at least eight
            // away; failing that, the other side (an arm of a river may run any way).
            if (!FindSpring(at, dir, top, ctx, out int2 spot, out TerrainColumn source)
                && !FindSpring(at, -dir, top, ctx, out spot, out source))
            {
                Note(v, "no water up the river");
                return;
            }

            // Its dam spring (above the river's own surface there), if there is one.
            int mine = -1;
            for (int i = 0; i < springs.Length; i++)
                if (springs[i].Voxel.x == spot.x && springs[i].Voxel.z == spot.y && springs[i].Voxel.y > source.WaterTop) mine = i;

            Note(v, $"closed {closed}, {wet} wet columns, crest {crest}, spring at {spot}");
            if (closed && wet > 0 && block != BlockIds.Air)
            {
                var spring = new WaterSpring { Voxel = new int3(spot.x, math.max(crest, source.WaterTop + 1), spot.y), RatePerStep = Inflow };
                if (mine >= 0) springs[mine] = spring;
                else springs.Add(spring);
                WaterAccess.Wake(active, spring.Voxel);
            }
            else if (!closed && block == BlockIds.Air && mine >= 0)
            {
                // Dug open: the river no longer piles up behind it.
                springs.RemoveAtSwapBack(mine);
            }
        }
    }
}
