using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>
    /// O mundo novo faz sentido? As mesmas vizinhanças proibidas de WorldSense e a coerência da água, medidas na grade
    /// fina. Só mede (testes e, na escolha entre rascunhos, a nota).
    /// </summary>
    public static class GeoSense
    {
        static bool Is(GeoWorld w, int i, LandKind kind)
        {
            if (w.Biome[i] == (byte)GeoBiome.Sea) return false;
            var place = (GeoPlace)w.Place[i];
            bool dry = w.Water[i] <= w.Height[i], cone = place == GeoPlace.Volcano || place == GeoPlace.Crater || place == GeoPlace.Ash;
            return kind switch
            {
                LandKind.Cold => dry && !cone && w.Biome[i] == (byte)GeoBiome.Cold,
                LandKind.Snow => dry && !cone && w.Biome[i] == (byte)GeoBiome.Cold && w.Height[i] > SnowFrom,
                LandKind.Desert => dry && !cone && w.Biome[i] == (byte)GeoBiome.Desert && place == GeoPlace.None,
                LandKind.Volcano => cone,
                LandKind.Swamp => place == GeoPlace.Swamp,
                LandKind.AncientForest => place == GeoPlace.Forest,
                _ => place == GeoPlace.Massif,
            };
        }

        /// <summary>A neve eterna começa a tantos blocos do mar (e só onde é Frio).</summary>
        public const float SnowFrom = 78f;

        /// <summary>Tudo o que está fora do lugar, uma linha por item.</summary>
        public static List<string> Problems(GeoWorld w)
        {
            var list = new List<string>();
            WorldSize size = WorldSizes.OfVoxels((int)w.Plan.Side);
            int n = w.Height.Length;
            var far = new NativeArray<float>(n, Allocator.Temp);
            for (int b = 0; b <= (int)LandKind.Massif; b++)
            {
                bool any = false;
                for (int i = 0; i < n; i++)
                {
                    bool here = Is(w, i, (LandKind)b);
                    any |= here;
                    far[i] = here ? 0f : 1e6f;
                }
                if (!any && b != (int)LandKind.Snow) list.Add($"falta: {(LandKind)b}");
                ClimateJob.Spread(far, w.Size, w.Cell);
                foreach (WorldSense.Rule rule in WorldSense.Rules)
                {
                    if ((int)rule.B != b) continue;
                    float best = 1e6f;
                    for (int i = 0; i < n; i++) if (far[i] < best && Is(w, i, rule.A)) best = far[i];
                    if (best < rule.Least(size)) list.Add($"{rule.Name}: a {best:F0} blocos (mínimo {rule.Least(size)})");
                }
            }
            int climbs = 0, lost = 0, low = 0, rivers = 0, wet = 0, dry = 0, over = 0;
            var into = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                bool desert = Is(w, i, LandKind.Desert);
                if (desert) dry++;
                if (w.Line[i] == 0) continue;
                int d = w.Down[i];
                bool sea = d >= 0 && w.Biome[d] == (byte)GeoBiome.Sea;
                if (d < 0 || (!sea && w.Line[d] == 0)) lost++;
                else if (!sea && w.Water[d] > w.Water[i] + 0.01f) climbs++;
                if (w.Line[i] == 2) { rivers++; if (w.Water[i] < 10f && w.River[i] > 0f) low++; }
                var place = (GeoPlace)w.Place[i];
                if (place == GeoPlace.Crater || (place == GeoPlace.Volcano && d >= 0 && w.Place[d] == (byte)GeoPlace.Crater)) over++;
            }
            for (int i = 0; i < n; i++) far[i] = w.Biome[i] != (byte)GeoBiome.Sea && w.Water[i] > w.Height[i] ? 0f : 1e6f;
            ClimateJob.Spread(far, w.Size, w.Cell);
            for (int i = 0; i < n; i++) if (far[i] < SenseRules.DesertWater && Is(w, i, LandKind.Desert)) wet++;
            int lakes = 0;
            for (int i = 0; i < n; i++) if (w.Biome[i] != (byte)GeoBiome.Sea && w.Water[i] > w.Height[i] && w.River[i] <= 0f) lakes++;
            if (lakes * 100 > n * 2) list.Add($"lagos demais (% do mundo): {lakes * 100 / n}");
            if (climbs > 0) list.Add($"trechos de rio que sobem: {climbs}");
            if (lost > 0) list.Add($"rios sem foz: {lost}");
            if (low > 0) list.Add($"nascentes em terra baixa: {low}");
            if (over > 0) list.Add($"rio na cratera: {over}");
            if (rivers < 3) list.Add($"rios de menos: {rivers}");
            if (dry > 0 && wet * 100 / dry > 5) list.Add($"deserto na beira da água (%): {wet * 100 / dry}");
            if (dry * w.Cell * w.Cell < 60000f) list.Add($"deserto pequeno: {dry * w.Cell * w.Cell:F0}");
            far.Dispose();
            return list;
        }
    }
}
