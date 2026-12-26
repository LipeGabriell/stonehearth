using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>
    /// O mundo de uma semente: se no primeiro sorteio falta alguma coisa que todo mundo tem de ter, sorteia outra vez (sempre
    /// na mesma ordem: a semente dá sempre o mesmo mundo). Fica o primeiro inteiro, ou o de menos faltas.
    /// </summary>
    public static class GeoDraft
    {
        public const int Most = 10;
        /// <summary>Quanto cada parte do último sorteio levou.</summary>
        public static string Times = "";

        public static GeoWorld Make(ulong seed, int side, Allocator allocator, out GeoBlocks blocks, out List<string> lacks, out int tries, int first = 1)
        {
            GeoWorld best = null;
            blocks = default;
            lacks = null;
            GeoType type = GeoPlan.TypeOf(seed);
            for (tries = first; ; tries++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                GeoWorld world = GeoWorld.Make(GeoPlan.Draw(seed, side, type, tries - 1), side, allocator);
                double relief = clock.Elapsed.TotalMilliseconds;
                GeoBlocks made = GeoBlocks.Bake(world, allocator);
                double baked = clock.Elapsed.TotalMilliseconds;
                List<string> now = Lacks(world, made);
                Times = $"relevo {relief:F0} ({world.Times}), blocos {baked - relief:F0}, conferência {clock.Elapsed.TotalMilliseconds - baked:F0} ms";
                if (best == null || now.Count < lacks.Count)
                {
                    best?.Dispose();
                    blocks.Dispose();
                    (best, blocks, lacks) = (world, made, now);
                }
                else { world.Dispose(); made.Dispose(); }
                if (lacks.Count == 0 || tries >= Most) return best;
            }
        }

        /// <summary>O que falta num mundo.</summary>
        public static List<string> Lacks(GeoWorld w, in GeoBlocks b)
        {
            List<string> list = GeoSense.Problems(w);
            list.AddRange(GeoSense.Problems(b, out _));
            GeoSense.Relief r = GeoSense.Measure(w, b);
            if (r.Falls == 0) list.Add("sem grande queda");
            else if (r.Near > GeoSense.FallNear) list.Add($"grande queda longe do berço: {r.Near:F1} raios");
            else if (!r.Walk) list.Add("grande queda sem caminho");
            if (r.HomeTables == 0) list.Add("berço sem platô");
            else if (r.HomeTall == 0) list.Add("berço sem platô de dois andares");
            if (r.Climbed < r.Tables) list.Add($"platôs sem subida: {r.Tables - r.Climbed}");
            if (r.Walked < GeoSense.WalkedLeast) list.Add($"terra sem caminho: {100 - r.Walked}%");
            return list;
        }
    }
}
